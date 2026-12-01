# Adaptive Focus Trainer (ArcheryExam) — VR archery with attention-aware adaptation

A **Unity** virtual-reality archery application, developed for the *Extended Reality* course at the University of Salento. The app adapts the training session to the user's **attention level**: it receives attention data in real time from an external software component over a **local HTTP/JSON protocol**, switches between difficulty profiles and logs every session for later analysis.

Built with **Unity 6** (6000.4), **C#**, the **XR Interaction Toolkit** and **OpenXR**. The external client simulator is written in **Node.js**.

---

## How it works

1. **Session setup.** On start, the operator enters the participant and session data on the monitor and picks a challenge and a mode.
2. **Attention data.** In *Adaptive* mode the app runs a small HTTP server on `127.0.0.1` and receives one sample every 2 seconds (`focus`, `cognitiveLoad`, `confidence`, all in 0–1) from an external client.
3. **Adaptive policy.** The app computes an attention level

   `attentionLevel = clamp01(focus − weight × cognitiveLoad) × confidence`

   and selects one of three profiles, with hysteresis thresholds so that it does not oscillate:
   - **Support** — more guidance (e.g. aim assistance, vignetting) and fewer distractors;
   - **Standard** — neutral configuration;
   - **Challenge** — less assistance and more interference.
4. **Distractors.** Audio, notifications, peripheral lights, moving objects, backdrop colour changes, target fading and score pop-ups, controlled by the active profile or by the operator.
5. **Logging.** Every shot, event and profile change is written to CSV files, one folder per participant and session.

### Modes

| Mode | Source of the user state |
| --- | --- |
| **Manual** | Sliders controlled by the operator |
| **Adaptive** | Live samples from the external client; the profile adapts automatically |
| **Test** | Variable but reproducible interference read from a CSV sequence |
| **Baseline** | Constant interference and profile: the non-adaptive reference condition |

---

## Attention data protocol

The full contract is in [`ExternalAttentionClient/PROTOCOLLO.md`](ExternalAttentionClient/PROTOCOLLO.md) (in Italian) and the JSON Schema is in [`ExternalAttentionClient/attention-sample.schema.json`](ExternalAttentionClient/attention-sample.schema.json).

| Endpoint | Method | Purpose |
| --- | --- | --- |
| `http://127.0.0.1:8765/attention` | `POST` | Send one attention sample (JSON) |
| `http://127.0.0.1:8765/status` | `GET` | Number of accepted/rejected samples, last sequence number, seconds since the last sample |

Example sample:

```json
{
  "schemaVersion": 1,
  "sourceId": "simulator-01",
  "sequence": 42,
  "timestampMs": 1731150000000,
  "windowSeconds": 2.0,
  "focus": 0.62,
  "cognitiveLoad": 0.31,
  "confidence": 0.88
}
```

Key design points:

- **Versioned schema** (`schemaVersion`) and **input validation**: invalid JSON, missing fields or values outside 0–1 are rejected with `400`; wrong paths and methods return `404` and `405`.
- **Operator override**: if the experimenter forces values from the app, the next response tells the client (`sampleApplied: false` plus the forced values), so the simulator can continue from them.
- **Timeout handling**: if no sample arrives for 6 seconds, the app logs a warning and keeps the last values.
- The server runs on a **background thread** and binds to `127.0.0.1` rather than `localhost`, to avoid IPv6 resolution issues.

---

## Getting started

### Unity app

1. Open the project with **Unity 6000.4.2f1** (or a compatible Unity 6 version).
2. Open the scene `Assets/Scenes/SampleScene.unity`.
3. Session settings are in `Assets/StreamingAssets/SessionConfig.json`; they can also be entered from the start screen.

### External client simulator

Requires **Node.js 16+**, no packages to install:

```bash
cd ExternalAttentionClient
node simulator.js
```

Options: `--url=…`, `--tick=100` (ms between random-walk steps), `--window=2000` (ms between samples), `--source=…`, `--max-step=0.015`, `--max-confidence-step=0.006`.

Quick manual test with curl:

```bash
curl http://127.0.0.1:8765/status
curl -X POST http://127.0.0.1:8765/attention -H "Content-Type: application/json" \
  -d '{"schemaVersion":1,"focus":0.9,"cognitiveLoad":0.1,"confidence":1}'
```

---

## Logs

Each session creates a folder `Logs/Sessions/<participantId>/Session<N>/` with:

| File | Content |
| --- | --- |
| `_Shots.csv` | One row per shot (score, hit, distance from centre, preparation time, active profile…) |
| `_Events.csv` | One row per session event |
| `_ProfileTransitions.csv` | One row per profile change, with its reason (operator, auto-adaptation, test sequence, baseline) |
| `_Summary.txt` | Human-readable session summary |
| `_SessionInfo.json` | Configuration used for the session |

Every column is documented in [`Documentazione/Formato_Log_e_Configurazione.md`](Documentazione/Formato_Log_e_Configurazione.md) (in Italian).

---

## Project structure

```
Assets/
├── Scripts/                 Game logic, adaptive policy, HTTP server, distractors, logging
├── Scenes/ · Prefabs/       Scenes and reusable objects
├── StreamingAssets/         Session configuration (SessionConfig.json) and TestSequences/
└── XR/ · XRI/               XR Interaction Toolkit and OpenXR settings
ExternalAttentionClient/     Node.js simulator, protocol description and JSON Schema
Documentazione/              Log format and configuration reference
```
