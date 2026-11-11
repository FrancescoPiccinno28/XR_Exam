using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// Step 15 — Logging.
// Scrive tre file nella cartella Logs/ accanto ad Assets/ (in Editor) o accanto ai dati della build:
//   ArcheryShotLog.txt      log leggibile, riscritto a ogni tiro / cambio modalita'
//   ArcheryShotLog.csv      una riga per tiro
//   ProfileTransitions.csv  una riga per ogni cambio di profilo (Support/Standard/Challenge)
// Numeri sempre con il punto decimale (InvariantCulture), CSV con escaping RFC 4180.
public class ShotLogger : MonoBehaviour
{
    public static ShotLogger Instance { get; private set; }

    [Header("Logging")]
    public int logEveryNShots = 5;
    public int detailedLogHistoryCount = 10;

    [Header("Stato (sola lettura)")]
    public int totalShots;
    public float currentAccuracyDistance;
    public float currentPrecisionSpread;

    string logFilePath;
    readonly List<ShotRecord> shotHistory = new List<ShotRecord>();
    readonly List<ShotRecord> hitHistory = new List<ShotRecord>();

    const string ShotCsvHeader = "ShotNumber,TimestampLocal,Condition,Profile,Focus,CognitiveLoad,Confidence,AttentionLevel,BlurWeight,DistractionIntensity,PeripheralAttenuation,NotificationDistraction,NotificationCount,ProfileTransitionsSoFar,PrepTimeSeconds,HitTarget,Score,Outcome,DistanceFromCenter,LocalX,LocalY,InterferenceSeed,InterferenceTimeSeconds,InterferenceLevel";
    const string TransitionsCsvHeader = "TransitionNumber,TimestampLocal,Condition,FromProfile,ToProfile";

    string csvShotLogPath;
    string csvTransitionsLogPath;
    AttentionProfile lastKnownProfile;
    bool subscribedToProfile;

    public string LogDirectory { get; private set; }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        LogDirectory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs"));
        Directory.CreateDirectory(LogDirectory);

        logFilePath = Path.Combine(LogDirectory, "ArcheryShotLog.txt");
        Debug.Log($"[ShotLogger] Log dettagliato scritto in: {logFilePath}");

        csvShotLogPath = Path.Combine(LogDirectory, "ArcheryShotLog.csv");
        csvTransitionsLogPath = Path.Combine(LogDirectory, "ProfileTransitions.csv");
        WriteCsvHeader(csvShotLogPath, ShotCsvHeader);
        WriteCsvHeader(csvTransitionsLogPath, TransitionsCsvHeader);
        Debug.Log($"[ShotLogger] Log CSV scritti in: {csvShotLogPath} , {csvTransitionsLogPath}");

        TrySubscribeToProfile();
        WriteDetailedLogFile();
    }

    void Start()
    {
        // Sicurezza: se in Awake AdaptivePolicyManager non esisteva ancora, ci riproviamo qui.
        TrySubscribeToProfile();
    }

    void TrySubscribeToProfile()
    {
        if (subscribedToProfile || AdaptivePolicyManager.Instance == null) return;
        lastKnownProfile = AdaptivePolicyManager.Instance.CurrentProfile;
        AdaptivePolicyManager.Instance.OnProfileChanged += HandleProfileChanged;
        subscribedToProfile = true;
    }

    void OnDestroy()
    {
        if (subscribedToProfile && AdaptivePolicyManager.Instance != null)
        {
            AdaptivePolicyManager.Instance.OnProfileChanged -= HandleProfileChanged;
        }
        if (Instance == this) Instance = null;
    }

    public void RegisterShot(int score, bool hitTarget, float distanceFromCenter, float localX, float localY, float prepTime)
    {
        totalShots++;

        float focus = PlayerStateController.Instance != null ? PlayerStateController.Instance.focusLevel : 0f;
        float cognitiveLoad = PlayerStateController.Instance != null ? PlayerStateController.Instance.cognitiveLoad : 0f;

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
            outcome = BuildOutcomeText(score, hitTarget),
            focusLevel = focus,
            cognitiveLoad = cognitiveLoad,
        };

        shotHistory.Add(record);
        if (hitTarget) hitHistory.Add(record);

        AppendShotCsvRow(record);
        UpdateAccuracyAndPrecision();

        if (totalShots % Mathf.Max(1, logEveryNShots) == 0)
        {
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[ShotLogger] Dopo {0} tiri -> Accuratezza: {1:F3} | Precisione: {2:F3}",
                totalShots, currentAccuracyDistance, currentPrecisionSpread));
        }

        WriteDetailedLogFile();
    }

    public void RefreshLog()
    {
        WriteDetailedLogFile();
    }

    string BuildOutcomeText(int score, bool hitTarget)
    {
        if (!hitTarget) return "Fuori bersaglio";
        if (score <= 0) return "A bersaglio, fuori dagli anelli";
        if (score >= 10) return "CENTRO PERFETTO! 10 punti";
        return $"{score} punti";
    }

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

    void WriteDetailedLogFile()
    {
        if (string.IsNullOrEmpty(logFilePath)) return;

        // Anche nel .txt vogliamo il punto decimale qualunque sia la lingua del sistema:
        // durante la costruzione del testo usiamo temporaneamente InvariantCulture.
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== Archery Test - Log dettagliato ===");
            sb.AppendLine($"Aggiornato: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Tiri totali: {totalShots} (a bersaglio: {hitHistory.Count})");
            sb.AppendLine();

            if (PlayerStateController.Instance != null)
            {
                PlayerStateController.ModeUsageStats modeStats = PlayerStateController.Instance.GetModeUsageStats();
                sb.AppendLine("--- Utilizzo modalita' ---");
                sb.AppendLine($"Modalita' Manuale: {modeStats.manualActivations} attivazioni, {modeStats.manualSeconds:F1} s totali");
                sb.AppendLine($"Modalita' Adattiva: {modeStats.adaptiveActivations} attivazioni, {modeStats.adaptiveSeconds:F1} s totali");
                sb.AppendLine($"Modalita' Test (interferenza riproducibile): {modeStats.testActivations} attivazioni, {modeStats.testSeconds:F1} s totali");
                InterferenceScript script = InterferenceScript.Instance;
                if (script != null && script.IsRunning)
                {
                    sb.AppendLine($"Test in corso: sequenza '{script.FileName}', seme {script.Seed}, t = {script.Elapsed:F1} s");
                }
                sb.AppendLine();
            }

            sb.AppendLine($"--- Ultimi {Mathf.Min(detailedLogHistoryCount, shotHistory.Count)} tiri ---");
            sb.AppendLine("N.\tTimestamp\tPrep.(s)\tEsito\tDistanza dal centro\tFocus\tCarico cognitivo");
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

            File.WriteAllText(logFilePath, sb.ToString());
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[ShotLogger] Impossibile scrivere il file di log: {e.Message}");
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    static string F(float value)
    {
        return value.ToString("F3", CultureInfo.InvariantCulture);
    }

    static string CsvEscape(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        bool needsQuoting = value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0;
        if (!needsQuoting) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    void WriteCsvHeader(string path, string header)
    {
        try
        {
            File.WriteAllText(path, header + "\n");
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[ShotLogger] Impossibile inizializzare il file CSV {path}: {e.Message}");
        }
    }

    void AppendCsvLine(string path, string line)
    {
        try
        {
            File.AppendAllText(path, line + "\n");
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[ShotLogger] Impossibile scrivere sul file CSV {path}: {e.Message}");
        }
    }

    string CurrentCondition()
    {
        if (PlayerStateController.Instance == null) return "N/D";
        switch (PlayerStateController.Instance.currentMode)
        {
            case PlayerStateController.AttentionMode.Manual: return "Manuale";
            case PlayerStateController.AttentionMode.Adaptive: return "Adattiva";
            default: return "Test";
        }
    }

    void AppendShotCsvRow(ShotRecord record)
    {
        string condition = CurrentCondition();
        string profile = "N/D";
        float blurWeight = 0f, distractionIntensity = 0f, peripheralAttenuation = 0f, notificationDistraction = 0f;
        int notificationCount = 0;

        if (ParameterDispatcher.Instance != null)
        {
            profile = ParameterDispatcher.Instance.CurrentProfile.ToString();
            blurWeight = ParameterDispatcher.Instance.CurrentBlurWeight;
            distractionIntensity = ParameterDispatcher.Instance.CurrentDistractionIntensity;
            peripheralAttenuation = ParameterDispatcher.Instance.CurrentPeripheralAttenuation;
            notificationDistraction = ParameterDispatcher.Instance.CurrentNotificationDistraction;
            notificationCount = ParameterDispatcher.Instance.CurrentNotificationCount;
        }

        float confidence = 0f, attentionLevel = 0f;
        if (PlayerStateController.Instance != null)
        {
            confidence = PlayerStateController.Instance.confidence;
            attentionLevel = PlayerStateController.Instance.attentionLevel;
        }

        int transitionsSoFar = AdaptivePolicyManager.Instance != null ? AdaptivePolicyManager.Instance.ProfileTransitionCount : 0;

        // Modalita' Test: seme e istante della sequenza di interferenza riproducibile (vuoti
        // nelle altre modalita'). Due sessioni con lo stesso seme hanno gli stessi distrattori.
        InterferenceScript script = InterferenceScript.Instance;
        bool scripted = script != null && script.IsRunning;

        string[] fields =
        {
            record.shotNumber.ToString(CultureInfo.InvariantCulture),
            CsvEscape(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)),
            CsvEscape(condition),
            CsvEscape(profile),
            F(record.focusLevel),
            F(record.cognitiveLoad),
            F(confidence),
            F(attentionLevel),
            F(blurWeight),
            F(distractionIntensity),
            F(peripheralAttenuation),
            F(notificationDistraction),
            notificationCount.ToString(CultureInfo.InvariantCulture),
            transitionsSoFar.ToString(CultureInfo.InvariantCulture),
            F(record.prepTime),
            record.hitTarget.ToString(CultureInfo.InvariantCulture),
            record.score.ToString(CultureInfo.InvariantCulture),
            CsvEscape(record.outcome),
            record.hitTarget ? F(record.distanceFromCenter) : "N/D",
            F(record.localX),
            F(record.localY),
            scripted ? script.Seed.ToString(CultureInfo.InvariantCulture) : "",
            scripted ? F(script.Elapsed) : "",
            scripted ? F(script.CurrentLevel) : "",
        };

        AppendCsvLine(csvShotLogPath, string.Join(",", fields));
    }

    void HandleProfileChanged(AttentionProfile newProfile)
    {
        int transitionNumber = AdaptivePolicyManager.Instance != null ? AdaptivePolicyManager.Instance.ProfileTransitionCount : 0;
        string condition = CurrentCondition();

        string[] fields =
        {
            transitionNumber.ToString(CultureInfo.InvariantCulture),
            CsvEscape(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)),
            CsvEscape(condition),
            CsvEscape(lastKnownProfile.ToString()),
            CsvEscape(newProfile.ToString()),
        };

        AppendCsvLine(csvTransitionsLogPath, string.Join(",", fields));
        lastKnownProfile = newProfile;
    }
}
