# Protocollo dati di attenzione — ArcheryExam (versione 1)

L'app **ArcheryExam** (Unity) non genera da sola i dati di attenzione della modalità
**Adattiva**: li riceve da un software esterno. Questo documento è il contratto che quel
software deve rispettare. `simulator.js`, in questa cartella, ne è un'implementazione di prova.

## Ruoli

| Ruolo | Chi | Cosa fa |
|---|---|---|
| **Server** | L'app Unity (`AttentionDataReader`) | Resta in ascolto, valida i dati, li usa |
| **Client** | Il fornitore esterno (per ora `simulator.js`) | Misura o genera i dati e li invia |

Per ora il collegamento è **solo locale**: client e app sullo stesso computer.

## Invio di un campione

```
POST http://127.0.0.1:8765/attention
Content-Type: application/json
```

Usare `127.0.0.1`, non `localhost`.

```json
{
  "schemaVersion": 1,
  "sourceId": "simulatore-01",
  "sequence": 42,
  "timestampMs": 1731150000000,
  "windowSeconds": 2.0,
  "focus": 0.62,
  "cognitiveLoad": 0.31,
  "confidence": 0.88
}
```

| Campo | Tipo | Obbligatorio | Significato |
|---|---|---|---|
| `schemaVersion` | intero | sì | Versione del contratto: deve essere `1` |
| `focus` | numero 0–1 | sì | Concentrazione media nella finestra |
| `cognitiveLoad` | numero 0–1 | sì | Carico cognitivo medio nella finestra |
| `confidence` | numero 0–1 | sì | Affidabilità della misura (1 = massima) |
| `sequence` | intero | consigliato | Contatore crescente dei campioni (diagnostica) |
| `timestampMs` | intero | consigliato | Istante del campione, millisecondi Unix UTC |
| `sourceId` | testo | consigliato | Chi sta inviando |
| `windowSeconds` | numero | consigliato | Durata della finestra della media |

Lo schema formale è in `attention-sample.schema.json`.

**Frequenza.** Un campione ogni **2 secondi**, con valori **già mediati** su quei 2 secondi:
l'app li usa così come arrivano, senza ricalcolare medie. I numeri usano il punto come
separatore decimale (`0.62`, non `0,62`).

## Risposte

| Codice | Quando | Corpo |
|---|---|---|
| 200 | Campione accettato | `{"status":"ok","sampleApplied":true}` |
| 200 | Accettato, ma l'operatore ha appena forzato i valori | `{"status":"ok","sampleApplied":false,"operatorOverride":{"focus":…,"cognitiveLoad":…,"confidence":…}}` |
| 400 | JSON non valido, campo obbligatorio mancante, valore fuori da 0–1, `schemaVersion` diversa da 1 | `{"status":"error","message":"…"}` |
| 404 | Percorso sbagliato | `{"status":"error","message":"…"}` |
| 405 | Metodo sbagliato (es. GET su `/attention`) | `{"status":"error","message":"…"}` |

**`operatorOverride`.** In modalità Adattiva lo sperimentatore può spostare gli slider
nell'app per forzare dei valori. L'app li applica subito e li comunica nella risposta
successiva. Il campione appena ricevuto non viene applicato (`sampleApplied: false`),
perché è stato calcolato prima dell'override. Un fornitore che misura dati reali può
ignorare il campo; il simulatore invece riparte da quei valori.

## Stato del server

```
GET http://127.0.0.1:8765/status
```

Risponde con il numero di campioni ricevuti e rifiutati, l'ultima `sequence` e i secondi
trascorsi dall'ultimo campione (`-1` se non ne è ancora arrivato nessuno).

Se per 6 secondi non arrivano campioni, l'app scrive un avviso in Console e continua con
gli ultimi valori ricevuti.

## Prove a mano (curl)

Mac (Terminale):

```bash
curl http://127.0.0.1:8765/status
curl -X POST http://127.0.0.1:8765/attention -H "Content-Type: application/json" \
  -d '{"schemaVersion":1,"focus":0.9,"cognitiveLoad":0.1,"confidence":1}'
```

Windows (Prompt dei comandi; le virgolette interne vanno precedute da `\`):

```
curl -X POST http://127.0.0.1:8765/attention -H "Content-Type: application/json" -d "{\"schemaVersion\":1,\"focus\":0.9,\"cognitiveLoad\":0.1,\"confidence\":1}"
```

## Avvio del simulatore

Serve Node.js 16 o successivo (`node -v`). Nessun pacchetto da installare.

```
cd ExternalAttentionClient
node simulator.js
```

Opzioni: `--url=…`, `--tick=100` (ms tra due passi del random walk), `--window=2000` (ms tra
due invii), `--source=…`, `--max-step=0.015`, `--max-confidence-step=0.006`.
