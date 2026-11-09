using System;
using System.Collections.Concurrent;
using System.Globalization;
using UnityEngine;

// =====================================================================================
// AttentionDataReader  -  provider della modalita' ADATTIVA: riceve i dati dall'esterno
// =====================================================================================
// L'app NON genera piu' i dati di attenzione: li riceve da un software esterno (un'azienda
// terza, o per ora il simulatore Node.js in ExternalAttentionClient/), che ogni 2 secondi
// invia con HTTP un campione JSON gia' mediato (vedi AttentionDataSample).
//
//   software esterno --POST JSON--> AttentionHttpServer --> (validazione) --> coda
//        --> thread principale di Unity --> UserState --> AdaptivePolicyManager --> ...
//
// Per il resto dell'app non cambia nulla: e' sempre un IUserStateProvider, con lo stesso
// evento OnStateUpdated e lo stesso CurrentState di prima.
//
// Perche' una coda: il server riceve le richieste su un thread separato, ma la policy, gli
// slider e i distrattori possono essere toccati solo dal thread principale di Unity. Il
// server mette i campioni validi in una coda, e Update() li applica.
//
// Override dell'operatore (Step 14): quando in Adattiva si spostano gli slider,
// ForceOverride applica subito quei valori e li consegna al client nella risposta alla sua
// prossima richiesta ("operatorOverride"), cosi' il client riparte da li'. Un fornitore reale
// puo' anche ignorare quel campo.
// =====================================================================================
public class AttentionDataReader : MonoBehaviour, IUserStateProvider
{
    public static AttentionDataReader Instance { get; private set; }

    [Header("Server dei dati di attenzione (solo su questo computer)")]
    [Tooltip("Porta su cui l'app aspetta i dati: http://127.0.0.1:<porta>/attention")]
    public int port = 8765;
    [Tooltip("Percorso a cui il client invia i campioni.")]
    public string samplePath = "/attention";
    [Tooltip("Secondi senza dati dopo cui il collegamento e' considerato perso: avviso in Console e si mantiene l'ultimo stato.")]
    public float dataTimeoutSeconds = 6f;

    [Header("Stato (sola lettura)")]
    public bool serverRunning;
    public bool receivingData;
    public int samplesReceived;
    public int samplesRejected;
    public long lastSequence = -1;
    public string lastSourceId = "";
    public float secondsSinceLastSample = -1f;
    public float latestFocus;
    public float latestCognitiveLoad;
    public float latestConfidence;
    public string lastRejectReason = "";

    public event Action<UserState> OnStateUpdated;
    public UserState CurrentState { get; private set; }

    AttentionHttpServer server;
    readonly ConcurrentQueue<AttentionDataSample> pendingSamples = new ConcurrentQueue<AttentionDataSample>();

    // Dati condivisi tra il thread del server e il thread principale: sempre sotto lock.
    readonly object sharedLock = new object();
    int sharedReceived;
    int sharedRejected;
    long sharedLastSequence = -1;
    string sharedLastRejectReason = "";
    DateTime sharedLastSampleUtc = DateTime.MinValue;
    bool hasPendingOverride;
    float overrideFocus;
    float overrideCognitiveLoad;
    float overrideConfidence;

    // Solo thread principale.
    float lastSampleTime = -1f;
    float inUseSince = -1f;
    bool waitingWarningShown;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap()
    {
        GameObject go = new GameObject("AttentionDataReader (server dati di attenzione)");
        DontDestroyOnLoad(go);
        go.AddComponent<AttentionDataReader>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        CurrentState = UserState.Now(0f, 0f, 1f);

        server = new AttentionHttpServer(port, samplePath, HandleSample, HandleStatus,
                                         message => Debug.LogWarning(message));
        if (server.Start(out string error))
        {
            serverRunning = true;
            Debug.Log($"[AttentionDataReader] In ascolto su {server.BaseUrl}{samplePath.TrimStart('/')} " +
                      $"(stato: {server.BaseUrl}status). Avvia il client: ExternalAttentionClient -> node simulator.js");
        }
        else
        {
            Debug.LogError($"[AttentionDataReader] Impossibile avviare il server sulla porta {port}: {error}. " +
                           "La modalita' Adattiva non ricevera' dati (la porta e' gia' usata da un altro programma?).");
        }
    }

    void OnDestroy()
    {
        StopServer();
        if (Instance == this) Instance = null;
    }

    void OnApplicationQuit()
    {
        StopServer();
    }

    void StopServer()
    {
        if (server != null)
        {
            server.Stop(); // libera la porta: il prossimo Play non trova "porta gia' in uso"
            server = null;
        }
        serverRunning = false;
    }

    // ---------------- Thread principale ----------------

    void Update()
    {
        // 1) Applica i campioni arrivati dal client.
        while (pendingSamples.TryDequeue(out AttentionDataSample sample))
        {
            latestFocus = sample.focus;
            latestCognitiveLoad = sample.cognitiveLoad;
            latestConfidence = sample.confidence;
            lastSourceId = sample.sourceId ?? "";
            lastSampleTime = Time.unscaledTime;

            if (!receivingData)
            {
                receivingData = true;
                waitingWarningShown = false;
                Debug.Log($"[AttentionDataReader] Dati in arrivo da '{lastSourceId}'.");
            }

            CurrentState = UserState.Now(sample.focus, sample.cognitiveLoad, sample.confidence);
            OnStateUpdated?.Invoke(CurrentState);
        }

        // 2) Copia i contatori condivisi nei campi visibili nell'Inspector.
        lock (sharedLock)
        {
            samplesReceived = sharedReceived;
            samplesRejected = sharedRejected;
            lastSequence = sharedLastSequence;
            lastRejectReason = sharedLastRejectReason;
        }
        secondsSinceLastSample = lastSampleTime < 0f ? -1f : Time.unscaledTime - lastSampleTime;

        // 3) Dati che non arrivano. Si avvisa solo se qualcuno li sta usando (OnStateUpdated ha
        //    iscritti solo quando questo e' il provider attivo, cioe' in modalita' Adattiva).
        bool inUse = OnStateUpdated != null;
        if (!inUse)
        {
            inUseSince = -1f;
            return;
        }
        if (inUseSince < 0f) inUseSince = Time.unscaledTime;

        if (receivingData && secondsSinceLastSample > dataTimeoutSeconds)
        {
            receivingData = false;
            waitingWarningShown = true;
            Debug.LogWarning($"[AttentionDataReader] Nessun dato dal client da {dataTimeoutSeconds:0} s: " +
                             "mantengo l'ultimo stato. Il client e' ancora attivo?");
        }
        else if (!receivingData && !waitingWarningShown && serverRunning &&
                 Time.unscaledTime - inUseSince > dataTimeoutSeconds)
        {
            waitingWarningShown = true;
            Debug.LogWarning("[AttentionDataReader] Modalita' Adattiva attiva ma nessun dato ricevuto. " +
                             "Avvia il client: cartella ExternalAttentionClient -> node simulator.js");
        }
    }

    // Chiamato da PlayerStateController quando, in modalita' Adattiva, l'operatore sposta gli
    // slider: i valori valgono subito, e vengono consegnati al client nella prossima risposta.
    public void ForceOverride(float focus, float cognitiveLoad, float confidence)
    {
        focus = Mathf.Clamp01(focus);
        cognitiveLoad = Mathf.Clamp01(cognitiveLoad);
        confidence = Mathf.Clamp01(confidence);

        lock (sharedLock)
        {
            hasPendingOverride = true;
            overrideFocus = focus;
            overrideCognitiveLoad = cognitiveLoad;
            overrideConfidence = confidence;
        }

        // Campioni gia' arrivati ma non ancora applicati sono precedenti all'override: si scartano.
        while (pendingSamples.TryDequeue(out AttentionDataSample discarded)) { }

        latestFocus = focus;
        latestCognitiveLoad = cognitiveLoad;
        latestConfidence = confidence;
        CurrentState = UserState.Now(focus, cognitiveLoad, confidence);
        OnStateUpdated?.Invoke(CurrentState);
    }

    // ---------------- Thread del server (niente oggetti Unity qui) ----------------

    AttentionHttpServer.Reply HandleSample(string body)
    {
        AttentionDataSample sample = null;
        try
        {
            sample = JsonUtility.FromJson<AttentionDataSample>(body);
        }
        catch (Exception)
        {
            // JSON malformato: TryValidate lo segnala come errore
        }

        if (!AttentionDataSample.TryValidate(body ?? "", sample, out string error))
        {
            lock (sharedLock)
            {
                sharedRejected++;
                sharedLastRejectReason = error;
            }
            return new AttentionHttpServer.Reply(400, AttentionHttpServer.ErrorJson(error));
        }

        lock (sharedLock)
        {
            sharedReceived++;
            sharedLastSequence = sample.sequence;
            sharedLastSampleUtc = DateTime.UtcNow;

            if (hasPendingOverride)
            {
                // Il client ha calcolato questo campione PRIMA di sapere dell'override: non lo
                // applichiamo, e gli diciamo da quali valori ripartire.
                hasPendingOverride = false;
                string json = "{\"status\":\"ok\",\"sampleApplied\":false,\"operatorOverride\":{" +
                              "\"focus\":" + Num(overrideFocus) +
                              ",\"cognitiveLoad\":" + Num(overrideCognitiveLoad) +
                              ",\"confidence\":" + Num(overrideConfidence) + "}}";
                return new AttentionHttpServer.Reply(200, json);
            }
        }

        pendingSamples.Enqueue(sample);
        return new AttentionHttpServer.Reply(200, "{\"status\":\"ok\",\"sampleApplied\":true}");
    }

    AttentionHttpServer.Reply HandleStatus()
    {
        lock (sharedLock)
        {
            double age = sharedLastSampleUtc == DateTime.MinValue
                ? -1.0
                : (DateTime.UtcNow - sharedLastSampleUtc).TotalSeconds;

            string json = "{\"status\":\"ok\"" +
                          ",\"service\":\"ArcheryExam - ricevitore dati di attenzione\"" +
                          ",\"schemaVersion\":" + AttentionDataSample.SupportedSchemaVersion +
                          ",\"samplePath\":\"" + AttentionHttpServer.Escape(samplePath) + "\"" +
                          ",\"samplesReceived\":" + sharedReceived +
                          ",\"samplesRejected\":" + sharedRejected +
                          ",\"lastSequence\":" + sharedLastSequence +
                          ",\"secondsSinceLastSample\":" + age.ToString("0.0", CultureInfo.InvariantCulture) +
                          ",\"overridePending\":" + (hasPendingOverride ? "true" : "false") + "}";
            return new AttentionHttpServer.Reply(200, json);
        }
    }

    // Numeri sempre con il punto decimale, anche su un computer in italiano (che userebbe la virgola).
    static string Num(float value)
    {
        return value.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
