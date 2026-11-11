using System;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

// =====================================================================================
// SessionManager  -  inizio/fine della sessione, limite di tiri, log degli eventi
// =====================================================================================
// Una SESSIONE inizia quando l'operatore sceglie la modalita' nella schermata iniziale
// (GameModeSelector) e finisce:
//   - quando e' stato registrato l'ultimo tiro, se SessionConfig.shotsPerSession > 0;
//   - quando si chiude l'app (o si ferma il Play), se il numero di tiri e' illimitato.
//
// Ogni sessione ha i SUOI file, con data e ora nel nome (nessun file viene sovrascritto), in
// Logs/Sessions/ accanto ad Assets (in una build: accanto ai dati dell'app):
//   <data_ora>_<partecipante>_Events.csv              questo script: eventi della sessione
//   <data_ora>_<partecipante>_Shots.csv               ShotLogger: una riga per tiro
//   <data_ora>_<partecipante>_ProfileTransitions.csv  ShotLogger: cambi di profilo
//   <data_ora>_<partecipante>_Summary.txt             ShotLogger: riepilogo leggibile
//   <data_ora>_<partecipante>_SessionInfo.json        questo script: configurazione adottata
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

    public void StartSession()
    {
        if (active || ended) return;

        Config = SessionConfig.Load(); // riletto adesso: valgono le modifiche fatte prima di iniziare
        startLocalTime = DateTime.Now;
        startUnscaledTime = Time.unscaledTime;
        participantId = Config.participantId;
        sessionId = string.IsNullOrEmpty(Config.sessionId)
            ? "S" + startLocalTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
            : Config.sessionId;

        LogDirectory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "Sessions"));
        Directory.CreateDirectory(LogDirectory);

        string stamp = startLocalTime.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
        FilePrefix = stamp + "_" + CsvUtil.SafeFileName(participantId)
                     + (string.IsNullOrEmpty(Config.sessionId) ? "" : "_" + CsvUtil.SafeFileName(Config.sessionId));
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

    // ---------------- Pannello di fine sessione ----------------

    void ShowEndPanel(int totalScore)
    {
        if (endCanvasGO != null) return;

        endCanvasGO = new GameObject("SessionEndCanvas", typeof(RectTransform));
        DontDestroyOnLoad(endCanvasGO);
        Canvas canvas = endCanvasGO.AddComponent<Canvas>();
        canvas.sortingOrder = 200;

        bool vr = UnityEngine.XR.XRSettings.isDeviceActive && Camera.main != null;
        RectTransform rootRect = endCanvasGO.GetComponent<RectTransform>();
        if (vr)
        {
            // Nel visore un Canvas Screen Space non si vede: pannello in World Space davanti agli occhi.
            canvas.renderMode = RenderMode.WorldSpace;
            Transform cam = Camera.main.transform;
            endCanvasGO.transform.SetParent(cam, false);
            rootRect.sizeDelta = new Vector2(900f, 420f);
            endCanvasGO.transform.localPosition = new Vector3(0f, 0f, 2f);
            endCanvasGO.transform.localRotation = Quaternion.identity;
            endCanvasGO.transform.localScale = Vector3.one * 0.0015f;
        }
        else
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = endCanvasGO.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
        }

        GameObject panel = new GameObject("Panel", typeof(RectTransform));
        panel.transform.SetParent(endCanvasGO.transform, false);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(900f, 420f);
        Image bg = panel.AddComponent<Image>();
        bg.color = new Color(0.05f, 0.07f, 0.12f, 0.92f);
        bg.raycastTarget = false;

        GameObject textGO = new GameObject("Text", typeof(RectTransform));
        textGO.transform.SetParent(panel.transform, false);
        RectTransform textRect = textGO.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(30f, 30f);
        textRect.offsetMax = new Vector2(-30f, -30f);
        Text text = textGO.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 44;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.raycastTarget = false;
        text.text = $"SESSIONE COMPLETATA\n\n{shotsLogged} tiri  -  punteggio {totalScore}\n\n" +
                    "<size=28>I dati sono stati salvati. Grazie!</size>";
        text.supportRichText = true;
    }
}
