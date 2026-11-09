#!/usr/bin/env node
'use strict';

// =====================================================================================
// Simulatore del fornitore esterno dei dati di attenzione
// =====================================================================================
// Fa la parte dell'azienda terza: genera focus / carico cognitivo / confidenza nel tempo e
// li invia all'app Unity (il server) secondo il contratto descritto in PROTOCOLLO.md.
//
// Logica di generazione (la stessa che prima stava dentro l'app, in AttentionDataGenerator
// e AttentionDataReader):
//   - ogni 100 ms: un passo di "random walk" (variazione casuale piccola) su ogni valore;
//   - ogni 2 s: media dei campioni raccolti, inviata all'app con POST JSON.
//
// Uso:   node simulator.js
// Opzioni (facoltative):
//   --url=http://127.0.0.1:8765/attention   indirizzo del server (l'app Unity in Play)
//   --tick=100                              ms tra due passi del random walk
//   --window=2000                           ms tra due invii (finestra della media)
//   --source=simulatore-01                  identificativo di chi invia
//   --max-step=0.015                        passo massimo per focus e carico cognitivo
//   --max-confidence-step=0.006             passo massimo per la confidenza
//
// Nessuna dipendenza da installare: usa solo moduli inclusi in Node.js.
// =====================================================================================

const http = require('http');

const options = parseArgs(process.argv.slice(2));
const SERVER_URL = new URL(options.url || 'http://127.0.0.1:8765/attention');
const TICK_MS = Number(options.tick || 100);
const WINDOW_MS = Number(options.window || 2000);
const SOURCE_ID = options.source || 'simulatore-01';
const MAX_STEP = Number(options['max-step'] || 0.015);
const MAX_CONFIDENCE_STEP = Number(options['max-confidence-step'] || 0.006);
const SCHEMA_VERSION = 1;

// Stato del random walk (valori iniziali come in AttentionDataGenerator).
let focus = Math.random();
let cognitiveLoad = Math.random();
let confidence = 0.6 + Math.random() * 0.4;

// Campioni della finestra corrente.
let windowSamples = [];
let sequence = 0;
let requestInFlight = false;
let serverReachable = null; // null = non ancora provato

// ---------------- Generazione ----------------

function clamp01(v) {
  return Math.min(1, Math.max(0, v));
}

function randomWalkStep(current, maxStep) {
  return clamp01(current + (Math.random() * 2 - 1) * maxStep);
}

function tick() {
  focus = randomWalkStep(focus, MAX_STEP);
  cognitiveLoad = randomWalkStep(cognitiveLoad, MAX_STEP);
  confidence = randomWalkStep(confidence, MAX_CONFIDENCE_STEP);
  windowSamples.push({ focus, cognitiveLoad, confidence });
}

function average(key) {
  return windowSamples.reduce((sum, s) => sum + s[key], 0) / windowSamples.length;
}

// ---------------- Invio ----------------

function sendAverage() {
  if (requestInFlight || windowSamples.length === 0) return;

  const payload = {
    schemaVersion: SCHEMA_VERSION,
    sourceId: SOURCE_ID,
    sequence: ++sequence,
    timestampMs: Date.now(),
    windowSeconds: WINDOW_MS / 1000,
    focus: round4(average('focus')),
    cognitiveLoad: round4(average('cognitiveLoad')),
    confidence: round4(average('confidence')),
  };
  windowSamples = [];

  const body = JSON.stringify(payload);
  requestInFlight = true;

  const req = http.request(
    {
      hostname: SERVER_URL.hostname,
      port: SERVER_URL.port,
      path: SERVER_URL.pathname,
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'Content-Length': Buffer.byteLength(body) },
      timeout: 1500,
    },
    (res) => {
      let text = '';
      res.setEncoding('utf8');
      res.on('data', (chunk) => (text += chunk));
      res.on('end', () => {
        requestInFlight = false;
        setReachable(true);
        handleResponse(res.statusCode, text, payload);
      });
    }
  );

  req.on('timeout', () => req.destroy(new Error('nessuna risposta entro 1,5 s')));
  req.on('error', (err) => {
    requestInFlight = false;
    setReachable(false, err);
  });
  req.end(body);
}

function handleResponse(statusCode, text, payload) {
  let reply = {};
  try {
    reply = JSON.parse(text);
  } catch (e) {
    // risposta non JSON: la mostriamo cosi' com'e'
  }

  if (statusCode !== 200) {
    console.log(`${time()} #${payload.sequence} RIFIUTATO (${statusCode}): ${reply.message || text}`);
    return;
  }

  console.log(
    `${time()} #${payload.sequence} inviato  focus=${payload.focus.toFixed(2)}  ` +
      `carico=${payload.cognitiveLoad.toFixed(2)}  confidenza=${payload.confidence.toFixed(2)}` +
      (reply.sampleApplied === false ? '  (non applicato: override in corso)' : '')
  );

  // L'operatore ha spostato gli slider nell'app (modalita' Adattiva): si riparte da li'.
  const o = reply.operatorOverride;
  if (o) {
    focus = clamp01(Number(o.focus));
    cognitiveLoad = clamp01(Number(o.cognitiveLoad));
    confidence = clamp01(Number(o.confidence));
    windowSamples = [];
    console.log(
      `${time()} override dall'operatore: riparto da focus=${focus.toFixed(2)}  ` +
        `carico=${cognitiveLoad.toFixed(2)}  confidenza=${confidence.toFixed(2)}`
    );
  }
}

function setReachable(reachable, err) {
  if (reachable === serverReachable) return; // stampa solo i cambi di stato
  serverReachable = reachable;
  if (reachable) {
    console.log(`${time()} collegato al server ${SERVER_URL.href}`);
  } else {
    console.log(
      `${time()} server non raggiungibile (${err ? err.message : 'errore'}): ` +
        `l'app Unity e' in Play? Riprovo ogni ${WINDOW_MS / 1000} s...`
    );
  }
}

// ---------------- Utility ----------------

function round4(v) {
  return Math.round(v * 10000) / 10000;
}

function time() {
  return `[${new Date().toLocaleTimeString('it-IT')}]`;
}

function parseArgs(argv) {
  const result = {};
  for (const arg of argv) {
    const m = /^--([^=]+)=(.*)$/.exec(arg);
    if (m) result[m[1]] = m[2];
  }
  return result;
}

// ---------------- Avvio ----------------

console.log(`Simulatore dati di attenzione -> ${SERVER_URL.href}`);
console.log(`Random walk ogni ${TICK_MS} ms, invio della media ogni ${WINDOW_MS} ms. Ctrl+C per fermare.`);
setInterval(tick, TICK_MS);
setInterval(sendAverage, WINDOW_MS);

process.on('SIGINT', () => {
  console.log('\nSimulatore fermato.');
  process.exit(0);
});
