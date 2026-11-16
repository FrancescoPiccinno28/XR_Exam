# Adaptive Focus Trainer — Configurazione della sessione e formato dei log

Questo documento descrive il file di configurazione della sessione e **ogni colonna** dei file di log prodotti dall'applicazione.

## 1. Configurazione della sessione

**File:** `Assets/StreamingAssets/SessionConfig.json`

In una build il file si trova in `<NomeApp>_Data/StreamingAssets/SessionConfig.json`.

Di norma i valori si inseriscono **all'avvio dell'app**, nella schermata iniziale sul monitor (riquadro *Dati della sessione*, a sinistra): i campi sono precompilati dal file e, quando l'operatore sceglie la modalità, il file viene riscritto con i valori confermati. Da quel momento restano fissi per tutte le sessioni della stessa esecuzione (dopo *NUOVA SESSIONE* sono mostrati in sola lettura); per cambiarli si riavvia l'app. Il file si può comunque modificare anche a mano, senza ricompilare.

Se nella stessa esecuzione si ripetono più sessioni con un `sessionId` indicato, le cartelle successive diventano `Session_<sessionId>_2`, `_3`, … e il `SessionId` nei log prende lo stesso suffisso.

```json
{
    "participantId": "P01",
    "sessionId": "",
    "shotsPerSession": 10,
    "notes": "prima prova, partecipante destrimano"
}
```

| Campo | Tipo | Significato |
|---|---|---|
| `participantId` | testo | Codice del partecipante. Compare in ogni riga dei log ed è il nome della cartella che raccoglie tutte le sue sessioni. Vuoto → `P00`. |
| `sessionId` | testo | Codice della sessione. **Vuoto** → numerazione automatica per quel partecipante (`Session1`, `Session2`, …), usata anche come ID nei log. Se indicato, la cartella si chiama `Session_<sessionId>`; se esiste già, viene aggiunto `_2`, `_3`, … per non mescolare i log. |
| `shotsPerSession` | intero | Numero di tiri della sessione. **> 0**: dopo l'ultimo tiro registrato la sessione si chiude, l'arco si blocca e compare il pannello "Sessione completata". **0 o negativo** (es. `-1`): nessun limite, e la sessione si chiude quando si chiude l'app o si ferma il Play. |
| `notes` | testo | Note libere, copiate nel `SessionInfo.json` e nell'evento `SessionStart`. |

Note sul file:

- Il JSON non ammette commenti. Usa le virgolette doppie e nessuna virgola dopo l'ultimo campo.
- Se il file manca viene ricreato con i valori predefiniti.
- Se il file non è un JSON valido si usano i valori predefiniti e in Console compare un errore.

## 2. Dove vengono salvati i file

Ogni partecipante ha una sua cartella, creata la prima volta e riusata nelle sessioni successive. Al suo interno ogni sessione ha una cartella nuova, che contiene tutti i log di quella sessione. Nessun file viene mai sovrascritto.

```
Logs/Sessions/
├── P01/
│   ├── Session1/
│   │   ├── 2026-11-11_09-45-12_Shots.csv
│   │   ├── 2026-11-11_09-45-12_Events.csv
│   │   ├── 2026-11-11_09-45-12_ProfileTransitions.csv
│   │   ├── 2026-11-11_09-45-12_Summary.txt
│   │   └── 2026-11-11_09-45-12_SessionInfo.json
│   └── Session2/
│       └── ...
└── P02/
    └── Session1/
        └── ...
```

| Ambiente | Posizione di `Logs/Sessions/` |
|---|---|
| Editor Unity | `<cartella del progetto>/Logs/Sessions/` (accanto ad `Assets/`) |
| Build Windows | `<cartella dell'eseguibile>/Logs/Sessions/` |
| Build macOS | `<NomeApp>.app/Contents/Logs/Sessions/` |

- **Cartella del partecipante:** `Logs/Sessions/<participantId>/`.
- **Cartella della sessione:**
  - `Session<N>` con numerazione automatica (N = numero più alto già presente + 1);
  - oppure `Session_<sessionId>`, se `sessionId` è indicato in `SessionConfig.json`.
- **Nome dei file:** `<AAAA-MM-GG_hh-mm-ss>_<Tipo>`, con data e ora di inizio della sessione.

| Tipo | Contenuto |
|---|---|
| `_Shots.csv` | Una riga per **tentativo** (tiro). |
| `_Events.csv` | Una riga per **evento** della sessione. |
| `_ProfileTransitions.csv` | Una riga per ogni **cambio di profilo** (Support / Standard / Challenge). |
| `_Summary.txt` | Riepilogo leggibile: ultimi tiri, medie, accuratezza e precisione. Viene aggiornato a ogni tiro e alla fine. |
| `_SessionInfo.json` | **Configurazione adottata**: contenuto di SessionConfig, condizione e profilo iniziali, distrattori abilitati, seme della sequenza di interferenza, parametri della policy. A fine sessione si aggiungono durata, motivo della chiusura, numero di tiri e punteggio. |

La cartella `Logs/` è esclusa da git (`.gitignore`).

## 3. Convenzioni comuni a tutti i CSV

- Codifica UTF-8, separatore `,`, una riga di intestazione.
- Numeri sempre con il **punto decimale** e 3 decimali, indipendentemente dalla lingua del sistema.
- I campi di testo che contengono virgole, virgolette o a capo sono racchiusi tra virgolette (RFC 4180).
- `TimestampLocal` usa il formato `AAAA-MM-GG hh:mm:ss.mmm`, ora locale del computer.
- `SessionTimeSeconds` indica i secondi trascorsi dall'inizio della sessione: è la colonna da usare per allineare i tre file.
- `N/D` significa "non disponibile". Una cella **vuota** significa "non applicabile in questa condizione".
- `Condition` vale `Manuale`, `Adattiva`, `Test` o `Baseline`:
  - **Manuale**: lo stato dell'utente è impostato dall'operatore con gli slider, e la scena reagisce. Serve per dimostrare e collaudare il mapping stato → profilo → parametri.
  - **Adattiva**: lo stato arriva dal server e il profilo si auto-adatta. È la condizione *adaptive* della traccia.
  - **Test**: lo stato arriva dal server (solo misurato), mentre distrattori e profilo seguono una sequenza **variabile** nel tempo ma riproducibile (`interferenza_test_01.csv`).
  - **Baseline**: lo stato arriva dal server (solo misurato), mentre distrattori e profilo sono **costanti** per tutta la sessione (`baseline.csv`). È la condizione *baseline* (non adattiva di riferimento) della traccia.

## 4. `_Shots.csv` — una riga per tentativo

La riga viene scritta quando la freccia colpisce qualcosa. Se la freccia non colpisce nulla, la riga viene scritta dopo 6 s di volo, come tiro fuori bersaglio: così il file contiene **tutti** i tentativi. I valori di stato e parametri sono quelli dell'istante della registrazione. La stabilità della mira si riferisce invece all'istante del rilascio.

| Colonna | Unità / valori | Significato |
|---|---|---|
| `SessionId` | testo | Codice della sessione. |
| `ParticipantId` | testo | Codice del partecipante. |
| `ShotNumber` | 1, 2, … | Numero progressivo del tentativo nella sessione. |
| `TimestampLocal` | data/ora | Istante della registrazione del tiro. |
| `SessionTimeSeconds` | s | Secondi dall'inizio della sessione. |
| `Condition` | Manuale / Adattiva / Test / Baseline | Condizione attiva. |
| `Profile` | Support / Standard / Challenge | Profilo adattivo attivo. |
| `Focus` | 0–1 | Focalizzazione (slider in Manuale, server in Adattiva, Test e Baseline). |
| `CognitiveLoad` | 0–1 | Carico cognitivo. |
| `Confidence` | 0–1 | Affidabilità della stima dello stato. |
| `AttentionLevel` | 0–1 | Indice di attenzione **misurato**: `clamp01(Focus − CognitiveLoad × 0.5) × Confidence`. |
| `BlurWeight` | 0–1 | Peso della sfocatura del bersaglio (post-processing Depth of Field). |
| `DistractionIntensity` | 0–1 | Intensità dei distrattori = livello guida × moltiplicatore del profilo (Support 0.4, Standard 1.0, Challenge 1.6), limitata a 1. Il livello guida è `AttentionLevel` in Manuale e Adattiva, `InterferenceLevel` in Test e Baseline. |
| `PeripheralAttenuation` | 0–1 | Intensità della vignettatura periferica (solo in Support). |
| `NotificationDistraction` | 0–1 | Intensità del lampeggio delle notifiche (Standard e Challenge). |
| `NotificationCount` | intero | Numero di notifiche visibili. |
| `TargetSaliency` | 0–1 | Evidenza del bersaglio (contorno luminoso, solo Support). |
| `ReticleScale` | × | Dimensione del mirino rispetto a quella normale (Support 1.8, Standard 1.0, Challenge 0.6). |
| `TrajectoryGuide` | 0 / 1 | Guida della traiettoria attiva (solo Support). |
| `ActiveDistractors` | elenco | Distrattori **abilitati dal pannello dell'operatore**, separati da `\|`. Valori possibili: `Blur`, `MovingObjects`, `PillarLights`, `Notifications`, `BackdropColor`, `TargetFade`, `Audio`, `ScorePopup`, `Vignette`; `None` se nessuno. Un distrattore abilitato può avere intensità 0: l'intensità effettiva è nelle colonne precedenti. |
| `TargetOpacity` | 0–1 | Opacità del bersaglio in quell'istante (1 = solido; meno di 1 se il distrattore TargetFade lo rende trasparente). |
| `ProfileTransitionsSoFar` | intero | Cambi di profilo avvenuti dall'inizio della sessione. |
| `PrepTimeSeconds` | s | **Tempo di preparazione**: da quando si preme il grilletto (o SPAZIO) a quando lo si rilascia. |
| `AimStabilityCm` | cm | **Stabilità della mira**: dispersione (radice della media dei quadrati) del punto mirato sul piano del bersaglio nell'ultimo secondo prima del rilascio. Più è bassa, più la mira era ferma. `N/D` se il puntatore non era sul piano del bersaglio. |
| `HitTarget` | True / False | La freccia ha colpito la faccia del bersaglio. |
| `Score` | 0–10 | Punteggio (10 = centro; 0 = fuori bersaglio). |
| `Outcome` | testo | Esito leggibile (es. `7 punti`, `Fuori bersaglio`). |
| `DistanceFromCenter` | unità del bersaglio | Distanza dell'impatto dal centro, in coordinate locali del bersaglio: 0 = centro, 0.5 = bordo. Per i metri, moltiplicare per la scala dell'oggetto TargetFace. `N/D` se il bersaglio è mancato. |
| `LocalX`, `LocalY` | unità del bersaglio | Posizione dell'impatto sul bersaglio (X verso destra, Y verso l'alto, origine al centro). `N/D` se mancato. |
| `InterferenceSeed` | intero | Solo in Test e Baseline: seme della sequenza di interferenza. Due sessioni con lo stesso seme hanno gli stessi distrattori. |
| `InterferenceTimeSeconds` | s | Solo in Test e Baseline: istante della sequenza di interferenza. |
| `InterferenceLevel` | 0–1 | Solo in Test e Baseline: livello di interferenza scritto nella sequenza in quell'istante. |

**Metriche derivate**, calcolate nel `_Summary.txt` e ricalcolabili dal CSV:

- **Accuratezza**: media di `DistanceFromCenter` sui tiri a bersaglio.
- **Precisione**: dispersione degli impatti (`LocalX`, `LocalY`) attorno al loro punto medio.

## 5. `_Events.csv` — una riga per evento

| Colonna | Significato |
|---|---|
| `EventNumber` | Numero progressivo dell'evento. |
| `SessionId`, `ParticipantId` | Come sopra. |
| `TimestampLocal`, `SessionTimeSeconds` | Istante dell'evento. |
| `Condition`, `Profile` | Condizione e profilo **dopo** l'evento. |
| `EventType` | Tipo di evento (tabella sotto). |
| `Details` | Dettagli in forma `chiave=valore; chiave=valore`. |

| `EventType` | Quando | `Details` |
|---|---|---|
| `SessionStart` | L'operatore sceglie la modalità e inizia la sessione. | `shotsPerSession`, ed eventualmente `interferenceFile`, `interferenceSeed`, `notes`. |
| `SessionEnd` | Tiri esauriti o app chiusa. | `reason` (`ShotLimitReached` / `AppClosed`), `shots`, `totalScore`, `durationSeconds`. |
| `ConditionChanged` | Cambio di modalità durante la sessione (pulsante in alto a destra). | `from`, `to`, e in Test e Baseline `interferenceFile` e `interferenceSeed`. |
| `ProfileChanged` | Cambio di profilo. | `from`, `to`, `reason` (`operatore`, `auto-adattamento`, `sequenza di test`, `baseline`). |
| `DistractorToggled` | L'operatore accende o spegne un distrattore dal pannello. | `distractor` (stessi codici di `ActiveDistractors`), `state` (`on` / `off`). |
| `OperatorOverride` | In Adattiva l'operatore forza i valori con gli slider. Viene scritto un solo evento quando smette di muoverli. | `focus`, `cognitiveLoad`, `confidence` finali. |
| `ManualStateSet` | In Manuale l'operatore imposta lo stato con gli slider. Un solo evento a fine movimento. | `focus`, `cognitiveLoad`, `confidence`. |
| `AttentionDataStarted` | Arriva il primo dato dal server (Adattiva, Test o Baseline). | `source` (sourceId del client). |
| `AttentionDataLost` | Dal server non arrivano dati da più di 6 s. | `secondsSinceLastSample`, `timeoutSeconds`. |
| `AttentionDataResumed` | I dati ricominciano ad arrivare. | `source`, `gapSeconds` (durata dell'interruzione). |
| `AttentionDataNotReceived` | Adattiva, Test o Baseline attiva, ma nessun dato ricevuto entro 6 s. | Messaggio e `serverRunning`. |

## 6. `_ProfileTransitions.csv` — una riga per cambio di profilo

| Colonna | Significato |
|---|---|
| `SessionId`, `ParticipantId` | Come sopra. |
| `TransitionNumber` | Numero progressivo del cambio nella sessione. |
| `TimestampLocal`, `SessionTimeSeconds` | Istante del cambio. |
| `Condition` | Condizione attiva. |
| `FromProfile`, `ToProfile` | Profilo precedente e nuovo. |
| `Reason` | `operatore` (pulsante "Sfida"), `auto-adattamento` (policy con isteresi e tempo minimo di permanenza, in Adattiva), `sequenza di test` (file di interferenza, in Test), `baseline` (profilo fisso del file baseline.csv, applicato all'inizio della Baseline). |

## 7. Altri file di configurazione

- `Assets/StreamingAssets/TestSequences/interferenza_test_01.csv` — sequenza di interferenza riproducibile della modalità Test. Colonne:
  - `Time_s`: secondi dall'inizio del test;
  - `Level`: livello 0–1, interpolato tra le righe;
  - `Profile`: profilo; vuoto = invariato.

  Il seme si indica con una riga di commento `# seed=...`.
- `Assets/StreamingAssets/TestSequences/baseline.csv` — interferenza della modalità Baseline: stesso formato, **una sola riga** (livello e profilo costanti per tutta la sessione; predefinito `0,0.50,Standard`) e il suo seme. In Baseline gli slider e il pulsante "Sfida" sono bloccati: il profilo lo decide il file.
- `ExternalAttentionClient/PROTOCOLLO.md` — formato dei dati di attenzione inviati dal client al server.
