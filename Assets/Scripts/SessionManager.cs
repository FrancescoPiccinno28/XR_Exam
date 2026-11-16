using System;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

// =====================================================================================
// SessionManager  -  inizio/fine della sessione, limite di tiri, log degli eventi
// =====================================================================================
// I dati della sessione (partecipante, ID sessione, numero di tiri, note) si inseriscono UNA
// VOLTA all'avvio dell'app, nella schermata iniziale sul monitor (ApplyStartupConfig), e valgono
// per tutte le sessioni di quell'esecuzione; per cambiarli si riavvia l'app.
//
// Una SESSIONE inizia quando l'operatore sceglie la modalita' nella schermata iniziale
// (GameModeSelector) e finisce:
//   - quando e' stato registrato l'ultimo tiro, se SessionConfig.shotsPerSession > 0;
//   - quando si chiude l'app (o si ferma il Play), se il numero di tiri e' illimitato.
//
// Ogni sessione ha la SUA cartella (nessun file viene sovrascritto), accanto ad Assets (in una
// build: accanto ai dati dell'app):
//   Logs/Sessions/<participantId>/Session<N>/          N = 1, 2, 3... per quel partecipante
//   Logs/Sessions/<participantId>/Session_<sessionId>/ se sessionId e' indicato in SessionConfig
// e dentro, con data e ora di inizio nel nome:
//   <data_ora>_Events.csv              questo script: eventi della sessione
//   <data_ora>_Shots.csv               ShotLogger: una riga per tiro
//   <data_ora>_ProfileTransitions.csv  ShotLogger: cambi di profilo
//   <data_ora>_Summary.txt             ShotLogger: riepilogo leggibile
//   <data_ora>_SessionInfo.json        questo script: configurazione adottata
//
// Eventi registrati (colonna EventType): SessionStart, SessionEnd, ConditionChanged,
// ProfileChanged, DistractorToggled, OperatorOverride, ManualStateSet, AttentionDataStarted,
// AttentionDataLost, AttentionDataResumed, AttentionDataNotReceived.
// Il significato di ogni colonna e' in Documentazione/Formato_Log_e_Configurazione.md.
// =====================================================================================
public class SessionManager : MonoBehaviour
{
    public static SessionManager Instance { get; private set; }

    public const string EventsCsvHeader =
        "EventNumber,SessionId,ParticipantId,TimestampLocal,SessionTimeSeconds,Condition,Profile,EventType,Details";

    [Header("Fine sessione")]
    [Tooltip("Se un tiro non viene registrato (freccia persa), dopo questi secondi dall'ultimo tiro la sessione si chiude comunque.")]
    public float lastShotTimeoutSeconds = 10f;

    [Header("Stato (sola lettura)")]
    [SerializeField] bool active;
    [SerializeField] bool ended;
    [SerializeField] string sessionId = "";
    [SerializeField] string participantId = "";
    [SerializeField] int shotsFired;
    [SerializeField] int shotsLogged;
    [SerializeField] int eventCount;

    public SessionConfig Config { get; private set; }
    public bool IsActive => active;
    public bool HasEnded => ended;
    public string SessionId => sessionId;
    public string ParticipantId => participantId;
    public int ShotsFired => shotsFired;
    public int ShotsLogged => shotsLogged;
    public bool HasShotLimit => Config != null && Config.HasShotLimit;
    public int ShotLimit => HasShotLimit ? Config.shotsPerSession : -1;
    public string LogDirectory { get; private set; }
    public string FilePrefix { get; private set; }
    public string EventsCsvPath { get; private set; }
    public string SessionInfoPath { get; private set; }
    public int ProfileTransitionsAtStart { get; private set; }

    // Secondi dall'inizio della sessione (0 se non e' ancora iniziata).
    public float SessionTime => active || ended ? Time.unscaledTime - startUnscaledTime : 0f;

    // true finche' si possono ancora scoccare frecce in questa sessione.
    public bool CanShoot => !ended && (!HasShotLimit || shotsFired < Config.shotsPerSession);

    public event Action OnSessionStarted;
    public event Action<string> OnSessionEnded; // motivo

    float startUnscaledTime;
    float lastFireUnscaledTime;
    DateTime startLocalTime;
    SessionInfo info;

    // Profilo
    bool subscribedToPolicy;
    AttentionProfile lastProfile;

    // Monitor dei dati di attenzione dal server
    bool monitorInitialized;
    bool lastReceiving;
    bool everReceived;
    bool notReceivedLogged;
    float monitorStartTime;
    float lastSampleUnscaledTime;

    // Pannello di fine sessione
    GameObject endCanvasGO;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap()
    {
        GameObject go = new GameObject("SessionManager");
        DontDestroyOnLoad(go);
        go.AddComponent<SessionManager>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        Config = SessionConfig.Load();
        participantId = Config.participantId;
    }

    // Scorciatoia: SessionManager.Log("Tipo", "dettagli") da qualunque script.
    public static void Log(string eventType, string details)
    {
        if (Instance != null) Instance.LogEvent(eventType, details);
    }

    // ---------------- Inizio / fine ----------------

    // true dopo che l'operatore ha confermato i dati della sessione nella schermata iniziale:
    // da quel momento restano fissi per tutto il resto dell'esecuzione.
    public bool StartupConfigConfirmed { get; private set; }

    // Chiamato dalla schermata iniziale (solo al primo avvio): adotta i dati inseriti
    // dall'operatore e li salva in SessionConfig.json (cosi' al prossimo avvio sono gia' compilati).
    public void ApplyStartupConfig(SessionConfig config)
    {
        if (active || StartupConfigConfirmed || config == null) return;

        config.Normalize();
        Config = config;
        participantId = Config.participantId;
        StartupConfigConfirmed = true;

        if (config.Save(out string error))
        {
            Debug.Log($"[SessionManager] Dati della sessione confermati e salvati in {SessionConfig.FilePath}");
        }
        else
        {
            Debug.LogWarning($"[SessionManager] Dati della sessione confermati ma non salvati in {SessionConfig.FilePath} ({error}): valgono comunque per questa esecuzione.");
        }
    }

    public void StartSession()
    {
        if (active || ended) return;

        // Config: quello confermato all'avvio (o, se manca, quello letto dal file in Awake).
        // Non viene riletto: i dati restano gli stessi per tutte le sessioni di questa esecuzione.
        startLocalTime = DateTime.Now;
        startUnscaledTime = Time.unscaledTime;
        participantId = Config.participantId;
        // Cartelle: Logs/Sessions/<participantId>/ (creata se non esiste) e, dentro, una nuova
        // cartella per questa sessione.
        string sessionsRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "Sessions"));
        string participantDir = Path.Combine(sessionsRoot, CsvUtil.SafeFileName(participantId));
        Directory.CreateDirectory(participantDir);

        string sessionFolderName = ChooseSessionFolderName(participantDir, Config.sessionId);
        LogDirectory = Path.Combine(participantDir, sessionFolderName);
        Directory.CreateDirectory(LogDirectory);

        // ID della sessione nei log: quello indicato in SessionConfig (con il suffisso _2, _3...
        // se la stessa esecuzione ne avvia piu' d'una), altrimenti il nome della cartella
        // (Session1, Session2, ...).
        sessionId = string.IsNullOrEmpty(Config.sessionId) ? sessionFolderName : sessionFolderName.Substring("Session_".Length);

        FilePrefix = startLocalTime.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
        EventsCsvPath = Path.Combine(LogDirectory, FilePrefix + "_Events.csv");
        SessionInfoPath = Path.Combine(LogDirectory, FilePrefix + "_SessionInfo.json");

        CsvUtil.WriteHeader(EventsCsvPath, EventsCsvHeader);

        ProfileTransitionsAtStart = AdaptivePolicyManager.Instance != null ? AdaptivePolicyManager.Instance.ProfileTransitionCount : 0;
        shotsFired = 0;
        shotsLogged = 0;
        eventCount = 0;
        monitorInitialized = false;
        everReceived = false;
        notReceivedLogged = false;
        active = true;

        TrySubscribeToPolicy();
        if (AdaptivePolicyManager.Instance != null) lastProfile = AdaptivePolicyManager.Instance.CurrentProfile;

        info = BuildSessionInfo();
        WriteSessionInfo();

        string details = $"shotsPerSession={(HasShotLimit ? CsvUtil.I(Config.shotsPerSession) : "illimitati")}";
        InterferenceScript script = InterferenceScript.Instance;
        if (script != null && script.IsRunning)
        {
            details += $"; interferenceFile={script.FileName}; interferenceSeed={script.Seed}";
        }
        if (!string.IsNullOrEmpty(Config.notes)) details += "; notes=" + Config.notes;
        LogEvent("SessionStart", details);

        Debug.Log($"[Sessione] Iniziata: {sessionId}, partecipante {participantId}, " +
                  $"{(HasShotLimit ? Config.shotsPerSession + " tiri" : "tiri illimitati")}. Log in {LogDirectory}");

        OnSessionStarted?.Invoke();
        if (ScoreManager.Instance != null) ScoreManager.Instance.UpdateShotCounterText(); // mostra "Tiri: 0/N"
    }

    // Nome della cartella della sessione dentro la cartella del partecipante:
    //   sessionId vuoto      -> Session<N>, con N = (numero piu' alto gia' presente) + 1
    //   sessionId indicato   -> Session_<sessionId>; se esiste gia' (sessione ripetuta con lo
    //                           stesso codice) -> Session_<sessionId>_2, _3, ... per non mescolare i log.
    static string ChooseSessionFolderName(string participantDir, string configuredSessionId)
    {
        if (string.IsNullOrEmpty(configuredSessionId))
        {
            int highest = 0;
            foreach (string dir in Directory.GetDirectories(participantDir, "Session*"))
            {
                string name = Path.GetFileName(dir);
                if (int.TryParse(name.Substring("Session".Length), NumberStyles.None, CultureInfo.InvariantCulture, out int n))
                {
                    highest = Mathf.Max(highest, n);
                }
            }
            return "Session" + (highest + 1).ToString(CultureInfo.InvariantCulture);
        }

        string baseName = "Session_" + CsvUtil.SafeFileName(configuredSessionId);
        string candidate = baseName;
        int suffix = 2;
        while (Directory.Exists(Path.Combine(participantDir, candidate)))
        {
            candidate = baseName + "_" + suffix.ToString(CultureInfo.InvariantCulture);
            suffix++;
        }
        return candidate;
    }

    public void EndSession(string reason)
    {
        if (!active) return;

        int totalScore = ScoreManager.Instance != null ? ScoreManager.Instance.TotalScore : 0;
        LogEvent("SessionEnd", $"reason={reason}; shots={shotsLogged}; totalScore={totalScore}; durationSeconds={CsvUtil.F(SessionTime)}");

        if (info != null)
        {
            info.endTimeLocal = CsvUtil.Now();
            info.endReason = reason;
            info.shotsLogged = shotsLogged;
            info.totalScore = totalScore;
            info.durationSeconds = SessionTime;
            WriteSessionInfo();
        }

        active = false;
        ended = true;
        Debug.Log($"[Sessione] Terminata ({reason}): {shotsLogged} tiri, punteggio {totalScore}.");
        OnSessionEnded?.Invoke(reason);

        if (reason == "ShotLimitReached") ShowEndPanel(totalScore);
    }

    void OnApplicationQuit()
    {
        EndSession("AppClosed");
    }

    // ---------------- Tiri ----------------

    // Chiamato da BowShooter nell'istante in cui la freccia parte.
    public void RegisterShotFired()
    {
        if (!active && !ended) StartSession(); // sicurezza: sessione mai avviata dal menu
        shotsFired++;
        lastFireUnscaledTime = Time.unscaledTime;
    }

    // Chiamato da ShotLogger quando il tiro e' stato scritto nel CSV.
    public void NotifyShotLogged()
    {
        if (!active) return;
        shotsLogged++;
        if (HasShotLimit && shotsLogged >= Config.shotsPerSession)
        {
            EndSession("ShotLimitReached");
        }
    }

    // ---------------- Eventi ----------------

    public void LogEvent(string eventType, string details)
    {
        if (!active) return;
        eventCount++;

        string condition = "N/D";
        if (PlayerStateController.Instance != null) condition = ConditionName(PlayerStateController.Instance.currentMode);
        string profile = AdaptivePolicyManager.Instance != null ? AdaptivePolicyManager.Instance.CurrentProfile.ToString() : "N/D";

        CsvUtil.AppendRow(EventsCsvPath,
            CsvUtil.I(eventCount),
            CsvUtil.Escape(sessionId),
            CsvUtil.Escape(participantId),
            CsvUtil.Escape(CsvUtil.Now()),
            CsvUtil.F(SessionTime),
            CsvUtil.Escape(condition),
            CsvUtil.Escape(profile),
            CsvUtil.Escape(eventType),
            CsvUtil.Escape(details));
    }

    public static string ConditionName(PlayerStateController.AttentionMode mode)
    {
        switch (mode)
        {
            case PlayerStateController.AttentionMode.Manual: return "Manuale";
            case PlayerStateController.AttentionMode.Adaptive: return "Adattiva";
            case PlayerStateController.AttentionMode.Baseline: return "Baseline";
            default: return "Test";
        }
    }

    void TrySubscribeToPolicy()
    {
        if (subscribedToPolicy || AdaptivePolicyManager.Instance == null) return;
        AdaptivePolicyManager.Instance.OnProfileChanged += HandleProfileChanged;
        subscribedToPolicy = true;
    }

    void HandleProfileChanged(AttentionProfile newProfile)
    {
        string reason = AdaptivePolicyManager.Instance != null ? AdaptivePolicyManager.Instance.LastProfileChangeReason : "";
        LogEvent("ProfileChanged", $"from={lastProfile}; to={newProfile}; reason={reason}");
        lastProfile = newProfile;
    }

    void OnDestroy()
    {
        if (subscribedToPolicy && AdaptivePolicyManager.Instance != null)
        {
            AdaptivePolicyManager.Instance.OnProfileChanged -= HandleProfileChanged;
        }
        if (Instance == this) Instance = null;
    }

    // ---------------- Controlli continui ----------------

    void Update()
    {
        if (!active) return;
        TrySubscribeToPolicy();
        MonitorAttentionData();

        // Sicurezza: limite raggiunto ma l'ultimo tiro non e' mai stato registrato.
        if (HasShotLimit && shotsFired >= Config.shotsPerSession &&
            Time.unscaledTime - lastFireUnscaledTime > lastShotTimeoutSeconds)
        {
            EndSession("ShotLimitReached");
        }
    }

    // Dati di attenzione dal server: registra quando si interrompono e quando riprendono.
    // Conta solo nelle modalita' che usano il server (Adattiva e Test).
    void MonitorAttentionData()
    {
        AttentionDataReader reader = AttentionDataReader.Instance;
        bool usesServer = PlayerStateController.Instance != null &&
                          PlayerStateController.Instance.currentMode != PlayerStateController.AttentionMode.Manual;
        if (reader == null || !usesServer)
        {
            monitorInitialized = false;
            return;
        }

        bool receiving = reader.receivingData;
        if (!monitorInitialized)
        {
            monitorInitialized = true;
            lastReceiving = receiving;
            monitorStartTime = Time.unscaledTime;
            if (receiving) everReceived = true;
            return;
        }

        if (receiving != lastReceiving)
        {
            if (receiving)
            {
                if (everReceived)
                {
                    float gap = Time.unscaledTime - lastSampleUnscaledTime;
                    LogEvent("AttentionDataResumed", $"source={reader.lastSourceId}; gapSeconds={CsvUtil.F(gap)}");
                }
                else
                {
                    LogEvent("AttentionDataStarted", $"source={reader.lastSourceId}");
                }
                everReceived = true;
            }
            else
            {
                float ago = Mathf.Max(0f, reader.secondsSinceLastSample);
                lastSampleUnscaledTime = Time.unscaledTime - ago;
                LogEvent("AttentionDataLost", $"secondsSinceLastSample={CsvUtil.F(ago)}; timeoutSeconds={CsvUtil.F(reader.dataTimeoutSeconds)}");
            }
            lastReceiving = receiving;
        }

        if (!everReceived && !receiving && !notReceivedLogged &&
            Time.unscaledTime - monitorStartTime > reader.dataTimeoutSeconds)
        {
            notReceivedLogged = true;
            LogEvent("AttentionDataNotReceived",
                $"nessun dato dal server dopo {CsvUtil.F(reader.dataTimeoutSeconds)} s (client avviato?); serverRunning={reader.serverRunning}");
        }
    }

    // ---------------- Configurazione adottata (SessionInfo.json) ----------------

    [Serializable]
    class PolicyInfo
    {
        public float cognitiveLoadWeight;
        public float supportDistractionMultiplier, standardDistractionMultiplier, challengeDistractionMultiplier;
        public float supportPeripheralAttenuation;
        public float supportRiseThreshold, supportFallThreshold, challengeRiseThreshold, challengeFallThreshold;
        public float minDwellSeconds;
        public float supportMinTargetSaliency, supportReticleScale, standardReticleScale, challengeReticleScale;
        public bool supportTrajectoryGuide;
    }

    [Serializable]
    class SessionInfo
    {
        public string sessionId;
        public string participantId;
        public int shotsPerSession;
        public string notes;
        public string configFile;
        public string startTimeLocal;
        public string startCondition;
        public string startProfile;
        public string activeDistractorsAtStart;
        public string interferenceFile;
        public int interferenceSeed;
        public string unityVersion;
        public string platform;
        public bool xrDeviceActive;
        public PolicyInfo policy;
        // Compilati alla fine della sessione
        public string endTimeLocal;
        public string endReason;
        public int shotsLogged;
        public int totalScore;
        public float durationSeconds;
    }

    SessionInfo BuildSessionInfo()
    {
        SessionInfo s = new SessionInfo
        {
            sessionId = sessionId,
            participantId = participantId,
            shotsPerSession = Config.shotsPerSession,
            notes = Config.notes,
            configFile = SessionConfig.FilePath,
            startTimeLocal = CsvUtil.Now(),
            startCondition = PlayerStateController.Instance != null ? ConditionName(PlayerStateController.Instance.currentMode) : "N/D",
            startProfile = AdaptivePolicyManager.Instance != null ? AdaptivePolicyManager.Instance.CurrentProfile.ToString() : "N/D",
            activeDistractorsAtStart = PlayerStateController.Instance != null ? PlayerStateController.Instance.GetActiveDistractors() : "",
            unityVersion = Application.unityVersion,
            platform = Application.platform.ToString(),
            xrDeviceActive = UnityEngine.XR.XRSettings.isDeviceActive,
        };

        InterferenceScript script = InterferenceScript.Instance;
        if (script != null && script.IsRunning)
        {
            s.interferenceFile = script.FileName;
            s.interferenceSeed = script.Seed;
        }

        AdaptivePolicyManager p = AdaptivePolicyManager.Instance;
        if (p != null)
        {
            s.policy = new PolicyInfo
            {
                cognitiveLoadWeight = p.cognitiveLoadWeight,
                supportDistractionMultiplier = p.supportDistractionMultiplier,
                standardDistractionMultiplier = p.standardDistractionMultiplier,
                challengeDistractionMultiplier = p.challengeDistractionMultiplier,
                supportPeripheralAttenuation = p.supportPeripheralAttenuation,
                supportRiseThreshold = p.supportRiseThreshold,
                supportFallThreshold = p.supportFallThreshold,
                challengeRiseThreshold = p.challengeRiseThreshold,
                challengeFallThreshold = p.challengeFallThreshold,
                minDwellSeconds = p.minDwellSeconds,
                supportMinTargetSaliency = p.supportMinTargetSaliency,
                supportReticleScale = p.supportReticleScale,
                standardReticleScale = p.standardReticleScale,
                challengeReticleScale = p.challengeReticleScale,
                supportTrajectoryGuide = p.supportTrajectoryGuide,
            };
        }
        return s;
    }

    void WriteSessionInfo()
    {
        if (info == null || string.IsNullOrEmpty(SessionInfoPath)) return;
        try
        {
            File.WriteAllText(SessionInfoPath, JsonUtility.ToJson(info, true));
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Sessione] Impossibile scrivere {SessionInfoPath}: {e.Message}");
        }
    }

    // ---------------- Pannello di fine sessione e nuova sessione ----------------
    //
    // Sul monitor (operatore): messaggio + pulsante "NUOVA SESSIONE".
    // Nel visore (partecipante): solo il messaggio, davanti agli occhi.
    // Il pulsante riporta alla schermata iniziale (scelta di modalita' e sfida): la nuova
    // sessione parte da li', con file di log nuovi ma con gli stessi dati di sessione
    // (partecipante, numero di tiri...) confermati all'avvio dell'app.

    GameObject vrEndCanvasGO;

    void ShowEndPanel(int totalScore)
    {
        if (endCanvasGO != null) return;

        // Il messaggio di fine sessione deve restare leggibile: niente sfocatura finche' e' visibile.
        if (ParameterDispatcher.Instance != null) ParameterDispatcher.Instance.BlurSuspended = true;

        string message = $"SESSIONE COMPLETATA\n\n{shotsLogged} tiri  -  punteggio {totalScore}\n\n" +
                         "<size=28>I dati sono stati salvati. Grazie!</size>";

        // 1) Monitor: Screen Space Overlay con pulsante.
        endCanvasGO = new GameObject("SessionEndCanvas", typeof(RectTransform));
        Canvas canvas = endCanvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 900;
        CanvasScaler scaler = endCanvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        endCanvasGO.AddComponent<GraphicRaycaster>();

        RectTransform panel = CreateEndPanel(endCanvasGO.transform, message, 520f);
        CreateNewSessionButton(panel);

        // 2) Visore: un Canvas Screen Space non si vede, quindi messaggio in World Space davanti agli occhi.
        if (UnityEngine.XR.XRSettings.isDeviceActive && Camera.main != null)
        {
            vrEndCanvasGO = new GameObject("SessionEndCanvas (visore)", typeof(RectTransform));
            Canvas vrCanvas = vrEndCanvasGO.AddComponent<Canvas>();
            vrCanvas.renderMode = RenderMode.WorldSpace;
            vrCanvas.sortingOrder = 900;
            vrEndCanvasGO.transform.SetParent(Camera.main.transform, false);
            vrEndCanvasGO.GetComponent<RectTransform>().sizeDelta = new Vector2(900f, 420f);
            vrEndCanvasGO.transform.localPosition = new Vector3(0f, 0f, 2f);
            vrEndCanvasGO.transform.localRotation = Quaternion.identity;
            vrEndCanvasGO.transform.localScale = Vector3.one * 0.0015f;
            CreateEndPanel(vrEndCanvasGO.transform, message, 420f);
        }
    }

    RectTransform CreateEndPanel(Transform parent, string message, float height)
    {
        GameObject panel = new GameObject("Panel", typeof(RectTransform));
        panel.transform.SetParent(parent, false);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(900f, height);
        Image bg = panel.AddComponent<Image>();
        bg.color = new Color(0.05f, 0.07f, 0.12f, 0.92f);

        GameObject textGO = new GameObject("Text", typeof(RectTransform));
        textGO.transform.SetParent(panel.transform, false);
        RectTransform textRect = textGO.GetComponent<RectTransform>();
        textRect.anchorMin = new Vector2(0f, 1f);
        textRect.anchorMax = new Vector2(1f, 1f);
        textRect.pivot = new Vector2(0.5f, 1f);
        textRect.anchoredPosition = new Vector2(0f, -30f);
        textRect.sizeDelta = new Vector2(-60f, 360f);
        Text text = textGO.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 44;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.raycastTarget = false;
        text.supportRichText = true;
        text.text = message;
        return panelRect;
    }

    void CreateNewSessionButton(RectTransform panel)
    {
        GameObject go = new GameObject("NewSessionButton", typeof(RectTransform));
        go.transform.SetParent(panel, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, 30f);
        rect.sizeDelta = new Vector2(420f, 80f);

        Image bg = go.AddComponent<Image>();
        bg.color = new Color(0.2f, 0.75f, 0.35f, 0.95f);
        Button button = go.AddComponent<Button>();
        button.targetGraphic = bg;
        button.navigation = new Navigation { mode = Navigation.Mode.None }; // SPAZIO (tiro) non lo "ripreme"
        button.onClick.AddListener(PrepareNewSession);

        GameObject labelGO = new GameObject("Label", typeof(RectTransform));
        labelGO.transform.SetParent(go.transform, false);
        RectTransform labelRect = labelGO.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.sizeDelta = Vector2.zero;
        Text label = labelGO.AddComponent<Text>();
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 30;
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.text = "NUOVA SESSIONE";
    }

    // Prepara una nuova sessione senza riavviare l'app: toglie il pannello, azzera punteggio e
    // segni sul bersaglio e riapre la schermata iniziale. La sessione vera e propria (con i suoi
    // file di log) inizia quando l'operatore sceglie di nuovo la modalita' (StartSession).
    public void PrepareNewSession()
    {
        if (active) return; // c'e' gia' una sessione in corso

        if (endCanvasGO != null) Destroy(endCanvasGO);
        if (vrEndCanvasGO != null) Destroy(vrEndCanvasGO);
        endCanvasGO = null;
        vrEndCanvasGO = null;
        if (ParameterDispatcher.Instance != null) ParameterDispatcher.Instance.BlurSuspended = false;

        ended = false;
        shotsFired = 0;
        shotsLogged = 0;
        info = null;

        if (ScoreManager.Instance != null) ScoreManager.Instance.ResetScore();
        if (AimDebugVisuals.Instance != null) AimDebugVisuals.Instance.ClearImpactMarkers();
        foreach (ArrowController arrow in FindObjectsByType<ArrowController>())
        {
            Destroy(arrow.gameObject); // frecce ancora conficcate nel bersaglio
        }

        GameModeSelector.ShowMenuAgain();
        Debug.Log("[Sessione] Pronta una nuova sessione: scegli la modalita' nella schermata iniziale.");
    }
}
