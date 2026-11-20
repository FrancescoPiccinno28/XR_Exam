using System;
using System.Collections.Concurrent;
using System.Globalization;
using UnityEngine;

// Sorgente dello stato in Adattiva, Test e Baseline: riceve i campioni JSON dal client esterno
// tramite AttentionHttpServer e li passa alla policy come IUserStateProvider.
// Gestisce anche la forzatura dei valori da parte dell'operatore (ForceOverride).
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

    // Valori mostrati nell'Inspector, aggiornati in Update.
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
    // Campioni validi in attesa: li riempie il thread del server, li svuota Update.
    readonly ConcurrentQueue<AttentionDataSample> pendingSamples = new ConcurrentQueue<AttentionDataSample>();

    // Condivisi tra thread del server e thread principale: accesso solo sotto lock.
    readonly object sharedLock = new object();
    int sharedReceived;
    int sharedRejected;
    long sharedLastSequence = -1;
    string sharedLastRejectReason = "";
    DateTime sharedLastSampleUtc = DateTime.MinValue;
    // Valori forzati dall'operatore, da inviare al client nella prossima risposta.
    bool hasPendingOverride;
    float overrideFocus;
    float overrideCognitiveLoad;
    float overrideConfidence;

    // Solo thread principale.
    float lastSampleTime = -1f;
    float inUseSince = -1f;      // da quando la policy usa questa sorgente (-1 = non in uso)
    bool waitingWarningShown;    // evita di ripetere l'avviso "nessun dato"

    // Creato all'avvio, prima della scena, e mantenuto tra le scene.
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

        // Avvia il server HTTP locale; se la porta è occupata l'Adattiva resta senza dati.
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
            server.Stop(); // libera la porta per il Play successivo
            server = null;
        }
        serverRunning = false;
    }

    // ---------------- Thread principale ----------------

    void Update()
    {
        // 1) Applica i campioni arrivati e avvisa la policy.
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

        // 2) Copia i contatori condivisi nei campi dell'Inspector.
        lock (sharedLock)
        {
            samplesReceived = sharedReceived;
            samplesRejected = sharedRejected;
            lastSequence = sharedLastSequence;
            lastRejectReason = sharedLastRejectReason;
        }
        secondsSinceLastSample = lastSampleTime < 0f ? -1f : Time.unscaledTime - lastSampleTime;

        // 3) Avvisi se i dati non arrivano, solo quando questa e' la sorgente attiva
        //    (cioe' quando OnStateUpdated ha iscritti).
        bool inUse = OnStateUpdated != null;
        if (!inUse)
        {
            inUseSince = -1f;
            return;
        }
        if (inUseSince < 0f) inUseSince = Time.unscaledTime;

        // Dati interrotti: si mantiene l'ultimo stato.
        if (receivingData && secondsSinceLastSample > dataTimeoutSeconds)
        {
            receivingData = false;
            waitingWarningShown = true;
            Debug.LogWarning($"[AttentionDataReader] Nessun dato dal client da {dataTimeoutSeconds:0} s: " +
                             "mantengo l'ultimo stato. Il client e' ancora attivo?");
        }
        // Dati mai arrivati da quando la sorgente e' in uso.
        else if (!receivingData && !waitingWarningShown && serverRunning &&
                 Time.unscaledTime - inUseSince > dataTimeoutSeconds)
        {
            waitingWarningShown = true;
            Debug.LogWarning("[AttentionDataReader] Modalita' Adattiva attiva ma nessun dato ricevuto. " +
                             "Avvia il client: cartella ExternalAttentionClient -> node simulator.js");
        }
    }

    // Slider spostati dall'operatore in Adattiva: i valori valgono subito
    // e vengono comunicati al client nella prossima risposta.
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

        // I campioni ancora in coda sono precedenti alla forzatura: si scartano.
        while (pendingSamples.TryDequeue(out AttentionDataSample discarded)) { }

        latestFocus = focus;
        latestCognitiveLoad = cognitiveLoad;
        latestConfidence = confidence;
        CurrentState = UserState.Now(focus, cognitiveLoad, confidence);
        OnStateUpdated?.Invoke(CurrentState);
    }

    // ---------------- Thread del server (niente oggetti Unity qui) ----------------

    // POST /attention: valida il campione e lo mette in coda. Risponde 400 se non valido.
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
                // Campione calcolato prima della forzatura: non si applica e
                // si comunica al client da quali valori ripartire.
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

    // GET /status: contatori e stato del collegamento, utili per verificare il client.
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

    // Numero con il punto decimale, indipendentemente dalla lingua del sistema.
    static string Num(float value)
    {
        return value.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
