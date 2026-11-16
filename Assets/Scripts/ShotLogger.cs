using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// =====================================================================================
// ShotLogger  -  log dei tiri, delle transizioni di profilo e riepilogo (Step 15, esteso)
// =====================================================================================
// Scrive, per OGNI SESSIONE, nella cartella della sessione scelta da SessionManager
// (Logs/Sessions/<participantId>/Session<N>/), file con data e ora di inizio nel nome:
//   <data_ora>_Shots.csv               una riga per tiro
//   <data_ora>_ProfileTransitions.csv  una riga per cambio di profilo
//   <data_ora>_Summary.txt             riepilogo leggibile
// (il log degli eventi, _Events.csv, lo scrive SessionManager).
// Numeri sempre con il punto decimale (InvariantCulture), CSV con escaping RFC 4180.
// Significato di ogni colonna: Documentazione/Formato_Log_e_Configurazione.md
// =====================================================================================
public class ShotLogger : MonoBehaviour
{
    public static ShotLogger Instance { get; private set; }

    public const string ShotCsvHeader =
        "SessionId,ParticipantId,ShotNumber,TimestampLocal,SessionTimeSeconds,Condition,Profile," +
        "Focus,CognitiveLoad,Confidence,AttentionLevel," +
        "BlurWeight,DistractionIntensity,PeripheralAttenuation,NotificationDistraction,NotificationCount," +
        "TargetSaliency,ReticleScale,TrajectoryGuide,ActiveDistractors,TargetOpacity," +
        "ProfileTransitionsSoFar,PrepTimeSeconds,AimStabilityCm," +
        "HitTarget,Score,Outcome,DistanceFromCenter,LocalX,LocalY," +
        "InterferenceSeed,InterferenceTimeSeconds,InterferenceLevel";

    public const string TransitionsCsvHeader =
        "SessionId,ParticipantId,TransitionNumber,TimestampLocal,SessionTimeSeconds,Condition,FromProfile,ToProfile,Reason";

    [Header("Logging")]
    public int logEveryNShots = 5;
    public int detailedLogHistoryCount = 10;

    [Header("Stato (sola lettura)")]
    public int totalShots;
    public float currentAccuracyDistance;
    public float currentPrecisionSpread;

    readonly List<ShotRecord> shotHistory = new List<ShotRecord>();
    readonly List<ShotRecord> hitHistory = new List<ShotRecord>();

    string summaryPath;
    string shotsCsvPath;
    string transitionsCsvPath;
    int transitionNumber;
    AttentionProfile lastKnownProfile;
    bool subscribedToProfile;
    bool subscribedToSession;
    bool filesReady;

    public string LogDirectory => SessionManager.Instance != null ? SessionManager.Instance.LogDirectory : "";

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        TrySubscribe();
    }

    void Start()
    {
        TrySubscribe();
    }

    void TrySubscribe()
    {
        if (!subscribedToProfile && AdaptivePolicyManager.Instance != null)
        {
            AdaptivePolicyManager.Instance.OnProfileChanged += HandleProfileChanged;
            subscribedToProfile = true;
        }
        if (!subscribedToSession && SessionManager.Instance != null)
        {
            SessionManager.Instance.OnSessionStarted += OpenSessionFiles;
            SessionManager.Instance.OnSessionEnded += HandleSessionEnded;
            subscribedToSession = true;
            if (SessionManager.Instance.IsActive) OpenSessionFiles(); // sessione gia' iniziata
        }
    }

    void OnDestroy()
    {
        if (subscribedToProfile && AdaptivePolicyManager.Instance != null)
        {
            AdaptivePolicyManager.Instance.OnProfileChanged -= HandleProfileChanged;
        }
        if (subscribedToSession && SessionManager.Instance != null)
        {
            SessionManager.Instance.OnSessionStarted -= OpenSessionFiles;
            SessionManager.Instance.OnSessionEnded -= HandleSessionEnded;
        }
        if (Instance == this) Instance = null;
    }

    // ---------------- Inizio / fine sessione ----------------

    void OpenSessionFiles()
    {
        SessionManager session = SessionManager.Instance;
        if (session == null) return;

        string dir = session.LogDirectory;
        string prefix = session.FilePrefix;
        shotsCsvPath = Path.Combine(dir, prefix + "_Shots.csv");
        transitionsCsvPath = Path.Combine(dir, prefix + "_ProfileTransitions.csv");
        summaryPath = Path.Combine(dir, prefix + "_Summary.txt");

        CsvUtil.WriteHeader(shotsCsvPath, ShotCsvHeader);
        CsvUtil.WriteHeader(transitionsCsvPath, TransitionsCsvHeader);

        totalShots = 0;
        transitionNumber = 0;
        shotHistory.Clear();
        hitHistory.Clear();
        UpdateAccuracyAndPrecision();
        lastKnownProfile = AdaptivePolicyManager.Instance != null ? AdaptivePolicyManager.Instance.CurrentProfile : AttentionProfile.Standard;
        filesReady = true;

        WriteDetailedLogFile();
        Debug.Log($"[ShotLogger] Log della sessione in: {dir} (file {prefix}_*)");
    }

    void HandleSessionEnded(string reason)
    {
        WriteDetailedLogFile(reason);
        // I file di questa sessione sono chiusi: niente piu' scritture (altrimenti, ad esempio,
        // il cambio di modalita' all'avvio della sessione successiva riscriverebbe questo
        // riepilogo con i dati della nuova sessione).
        filesReady = false;
    }

    // ---------------- Tiri ----------------

    public void RegisterShot(int score, bool hitTarget, float distanceFromCenter, float localX, float localY, float prepTime,
                             float aimStabilityCm = -1f)
    {
        SessionManager session = SessionManager.Instance;
        if (!filesReady || session == null || !session.IsActive)
        {
            Debug.LogWarning("[ShotLogger] Tiro ignorato: nessuna sessione attiva.");
            return;
        }

        totalShots++;

        PlayerStateController psc = PlayerStateController.Instance;
        ShotRecord record = new ShotRecord
        {
            shotNumber = totalShots,
            timestamp = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture),
            prepTime = prepTime,
            score = score,
            hitTarget = hitTarget,
            distanceFromCenter = distanceFromCenter,
            localX = localX,
            localY = localY,
            outcome = BuildOutcomeText(score, hitTarget, distanceFromCenter),
            focusLevel = psc != null ? psc.focusLevel : 0f,
            cognitiveLoad = psc != null ? psc.cognitiveLoad : 0f,
        };

        shotHistory.Add(record);
        if (hitTarget) hitHistory.Add(record);

        AppendShotCsvRow(record, aimStabilityCm);
        UpdateAccuracyAndPrecision();

        if (totalShots % Mathf.Max(1, logEveryNShots) == 0)
        {
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[ShotLogger] Dopo {0} tiri -> Accuratezza: {1:F3} | Precisione: {2:F3}",
                totalShots, currentAccuracyDistance, currentPrecisionSpread));
        }

        WriteDetailedLogFile();
        session.NotifyShotLogged(); // puo' chiudere la sessione se era l'ultimo tiro
    }

    public void RefreshLog()
    {
        WriteDetailedLogFile();
    }

    string BuildOutcomeText(int score, bool hitTarget, float distanceFromCenter)
    {
        if (!hitTarget) return "Fuori bersaglio";
        if (score <= 0) return "A bersaglio, fuori dagli anelli";
        if (score >= 10) return "CENTRO PERFETTO! 10 punti";
        return $"{score} punti";
    }

    void AppendShotCsvRow(ShotRecord record, float aimStabilityCm)
    {
        SessionManager session = SessionManager.Instance;
        PlayerStateController psc = PlayerStateController.Instance;
        ParameterDispatcher d = ParameterDispatcher.Instance;
        AdaptivePolicyManager policy = AdaptivePolicyManager.Instance;
        InterferenceScript script = InterferenceScript.Instance;
        bool scripted = script != null && script.IsRunning;

        string condition = psc != null ? SessionManager.ConditionName(psc.currentMode) : "N/D";
        int transitionsSoFar = policy != null ? policy.ProfileTransitionCount - session.ProfileTransitionsAtStart : 0;

        CsvUtil.AppendRow(shotsCsvPath,
            CsvUtil.Escape(session.SessionId),
            CsvUtil.Escape(session.ParticipantId),
            CsvUtil.I(record.shotNumber),
            CsvUtil.Escape(CsvUtil.Now()),
            CsvUtil.F(session.SessionTime),
            CsvUtil.Escape(condition),
            CsvUtil.Escape(d != null ? d.CurrentProfile.ToString() : "N/D"),
            CsvUtil.F(record.focusLevel),
            CsvUtil.F(record.cognitiveLoad),
            CsvUtil.F(psc != null ? psc.confidence : 0f),
            CsvUtil.F(psc != null ? psc.attentionLevel : 0f),
            CsvUtil.F(d != null ? d.CurrentBlurWeight : 0f),
            CsvUtil.F(d != null ? d.CurrentDistractionIntensity : 0f),
            CsvUtil.F(d != null ? d.CurrentPeripheralAttenuation : 0f),
            CsvUtil.F(d != null ? d.CurrentNotificationDistraction : 0f),
            CsvUtil.I(d != null ? d.CurrentNotificationCount : 0),
            CsvUtil.F(d != null ? d.CurrentTargetSaliency : 0f),
            CsvUtil.F(d != null ? d.CurrentReticleScale : 1f),
            CsvUtil.F(d != null ? d.CurrentTrajectoryGuide : 0f),
            CsvUtil.Escape(psc != null ? psc.GetActiveDistractors() : ""),
            CsvUtil.F(psc != null ? psc.CurrentTargetOpacity : 1f),
            CsvUtil.I(transitionsSoFar),
            CsvUtil.F(record.prepTime),
            aimStabilityCm >= 0f ? CsvUtil.F(aimStabilityCm) : "N/D",
            record.hitTarget.ToString(CultureInfo.InvariantCulture),
            CsvUtil.I(record.score),
            CsvUtil.Escape(record.outcome),
            record.hitTarget ? CsvUtil.F(record.distanceFromCenter) : "N/D",
            record.hitTarget ? CsvUtil.F(record.localX) : "N/D",
            record.hitTarget ? CsvUtil.F(record.localY) : "N/D",
            scripted ? CsvUtil.I(script.Seed) : "",
            scripted ? CsvUtil.F(script.Elapsed) : "",
            scripted ? CsvUtil.F(script.CurrentLevel) : "");
    }

    // ---------------- Transizioni di profilo ----------------

    void HandleProfileChanged(AttentionProfile newProfile)
    {
        SessionManager session = SessionManager.Instance;
        if (!filesReady || session == null || !session.IsActive)
        {
            lastKnownProfile = newProfile;
            return;
        }

        transitionNumber++;
        string condition = PlayerStateController.Instance != null
            ? SessionManager.ConditionName(PlayerStateController.Instance.currentMode) : "N/D";
        string reason = AdaptivePolicyManager.Instance != null ? AdaptivePolicyManager.Instance.LastProfileChangeReason : "";

        CsvUtil.AppendRow(transitionsCsvPath,
            CsvUtil.Escape(session.SessionId),
            CsvUtil.Escape(session.ParticipantId),
            CsvUtil.I(transitionNumber),
            CsvUtil.Escape(CsvUtil.Now()),
            CsvUtil.F(session.SessionTime),
            CsvUtil.Escape(condition),
            CsvUtil.Escape(lastKnownProfile.ToString()),
            CsvUtil.Escape(newProfile.ToString()),
            CsvUtil.Escape(reason));
        lastKnownProfile = newProfile;
    }

    // ---------------- Metriche ----------------

    void UpdateAccuracyAndPrecision()
    {
        if (hitHistory.Count == 0)
        {
            currentAccuracyDistance = 0f;
            currentPrecisionSpread = 0f;
            return;
        }

        float sumDist = 0f, sumX = 0f, sumY = 0f;
        foreach (ShotRecord s in hitHistory)
        {
            sumDist += s.distanceFromCenter;
            sumX += s.localX;
            sumY += s.localY;
        }
        currentAccuracyDistance = sumDist / hitHistory.Count;

        float meanX = sumX / hitHistory.Count;
        float meanY = sumY / hitHistory.Count;
        float sumSqDevFromCentroid = 0f;
        foreach (ShotRecord s in hitHistory)
        {
            float dx = s.localX - meanX;
            float dy = s.localY - meanY;
            sumSqDevFromCentroid += dx * dx + dy * dy;
        }
        currentPrecisionSpread = Mathf.Sqrt(sumSqDevFromCentroid / hitHistory.Count);
    }

    float AverageOf(Func<ShotRecord, float> selector)
    {
        if (shotHistory.Count == 0) return 0f;
        float sum = 0f;
        foreach (ShotRecord s in shotHistory) sum += selector(s);
        return sum / shotHistory.Count;
    }

    // ---------------- Riepilogo leggibile ----------------

    void WriteDetailedLogFile(string endReason = null)
    {
        if (!filesReady || string.IsNullOrEmpty(summaryPath)) return;
        SessionManager session = SessionManager.Instance;

        // Anche nel .txt vogliamo il punto decimale qualunque sia la lingua del sistema.
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== Archery Test - Riepilogo della sessione ===");
            sb.AppendLine($"Aggiornato: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            if (session != null)
            {
                sb.AppendLine($"Sessione: {session.SessionId}   Partecipante: {session.ParticipantId}");
                sb.AppendLine($"Tiri previsti: {(session.HasShotLimit ? session.ShotLimit.ToString() : "illimitati")}   " +
                              $"Durata finora: {session.SessionTime:F1} s");
                if (endReason != null) sb.AppendLine($"SESSIONE TERMINATA ({endReason})");
            }
            sb.AppendLine($"Tiri registrati: {totalShots} (a bersaglio: {hitHistory.Count})");
            sb.AppendLine();

            if (PlayerStateController.Instance != null)
            {
                PlayerStateController.ModeUsageStats modeStats = PlayerStateController.Instance.GetModeUsageStats();
                sb.AppendLine("--- Utilizzo modalita' (dall'avvio dell'app) ---");
                sb.AppendLine($"Modalita' Manuale: {modeStats.manualActivations} attivazioni, {modeStats.manualSeconds:F1} s totali");
                sb.AppendLine($"Modalita' Adattiva: {modeStats.adaptiveActivations} attivazioni, {modeStats.adaptiveSeconds:F1} s totali");
                sb.AppendLine($"Modalita' Test (interferenza variabile): {modeStats.testActivations} attivazioni, {modeStats.testSeconds:F1} s totali");
                sb.AppendLine($"Modalita' Baseline (interferenza fissa): {modeStats.baselineActivations} attivazioni, {modeStats.baselineSeconds:F1} s totali");
                InterferenceScript script = InterferenceScript.Instance;
                if (script != null && script.IsRunning)
                {
                    sb.AppendLine($"{(script.IsBaseline ? "Baseline" : "Test")} in corso: sequenza '{script.FileName}', seme {script.Seed}, t = {script.Elapsed:F1} s");
                }
                sb.AppendLine($"Distrattori abilitati ora: {PlayerStateController.Instance.GetActiveDistractors()}");
                sb.AppendLine();
            }

            sb.AppendLine($"--- Ultimi {Mathf.Min(detailedLogHistoryCount, shotHistory.Count)} tiri ---");
            sb.AppendLine("N.\tOra\tPrep.(s)\tEsito\tDistanza dal centro\tFocus\tCarico cognitivo");
            int startIndex = Mathf.Max(0, shotHistory.Count - detailedLogHistoryCount);
            for (int i = startIndex; i < shotHistory.Count; i++)
            {
                ShotRecord s = shotHistory[i];
                string distStr = s.hitTarget ? s.distanceFromCenter.ToString("F3") : "N/D";
                sb.AppendLine($"{s.shotNumber}\t{s.timestamp}\t{s.prepTime:F2}\t{s.outcome}\t{distStr}\t{s.focusLevel:F2}\t{s.cognitiveLoad:F2}");
            }
            sb.AppendLine();

            sb.AppendLine("--- Metriche e medie complessive ---");
            sb.AppendLine($"Accuratezza (distanza media dal centro, solo tiri a bersaglio): {currentAccuracyDistance:F3}");
            sb.AppendLine($"Precisione (dispersione dei colpi attorno al loro centro di gruppo): {currentPrecisionSpread:F3}");
            sb.AppendLine($"Tempo di preparazione medio: {AverageOf(s => s.prepTime):F2} s");
            sb.AppendLine($"Punteggio medio: {AverageOf(s => (float)s.score):F2}");
            sb.AppendLine($"Focus medio: {AverageOf(s => s.focusLevel):F2}");
            sb.AppendLine($"Carico cognitivo medio: {AverageOf(s => s.cognitiveLoad):F2}");

            File.WriteAllText(summaryPath, sb.ToString());
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[ShotLogger] Impossibile scrivere il riepilogo: {e.Message}");
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }
}
