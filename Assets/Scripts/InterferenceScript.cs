using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

// =====================================================================================
// InterferenceScript  -  sequenza di interferenza RIPRODUCIBILE (modalita' Test)
// =====================================================================================
// Due file, uno per condizione (stesso formato):
//   - Test (interferenza VARIABILE):  TestSequences/interferenza_test_01.csv - livello e profilo
//     cambiano nel tempo, sempre allo stesso modo;
//   - Baseline (interferenza FISSA):  TestSequences/baseline.csv - una sola riga, livello e
//     profilo costanti per tutta la sessione (la "condizione non adattiva di riferimento" della
//     traccia).
// In entrambe:
//   - lo stato dell'utente (focus, carico cognitivo, confidence) arriva dal SERVER, come in
//     Adattiva (AttentionDataReader): viene misurato e registrato nei log;
//   - i DISTRATTORI invece seguono questa sequenza scritta, identica a ogni esecuzione:
//       * Level (0..1) prende il posto di attentionLevel nel calcolo dei parametri dell'output
//         (intensita' dei distrattori, notifiche, sfocatura, vignettatura, aiuti);
//       * Profile (Support/Standard/Challenge) cambia il profilo in istanti prestabiliti
//         (cella vuota = profilo invariato);
//       * il SEME rende identiche le scelte "casuali" dei distrattori (posizioni, colori,
//         durate, suoni...), tramite InterferenceClock.
//
// File: StreamingAssets/TestSequences/interferenza_test_01.csv
//   # seed=20261111                 (riga di commento facoltativa con il seme)
//   Time_s,Level,Profile
//   0,0.30,Standard
//   30,0.70,
//   ...
// Level e' interpolato linearmente tra le righe; il profilo vale dalla sua riga in poi.
// Creato da PlayerStateController; avviato/fermato da SetMode (Test).
// =====================================================================================
public class InterferenceScript : MonoBehaviour
{
    public static InterferenceScript Instance { get; private set; }

    [Header("Sequenze (in StreamingAssets)")]
    [Tooltip("Modalita' Test: interferenza variabile nel tempo.")]
    public string testFileName = "TestSequences/interferenza_test_01.csv";
    [Tooltip("Modalita' Baseline: interferenza e profilo costanti.")]
    public string baselineFileName = "TestSequences/baseline.csv";
    [Tooltip("Seme usato se il file non contiene una riga '# seed=...'.")]
    public int defaultSeed = 12345;
    [Tooltip("true = alla fine della sequenza ricomincia da capo; false = resta sull'ultima riga.")]
    public bool loop = true;

    [Header("Stato (sola lettura)")]
    [SerializeField] bool loaded;
    [SerializeField] bool running;
    [SerializeField] int seed;
    [SerializeField] float elapsed;
    [SerializeField] float currentLevel;
    [SerializeField] string currentProfileName = "-";
    [SerializeField] string scriptFileName = "";
    [SerializeField] bool isBaseline;

    public bool IsRunning => running && loaded;
    public int Seed => seed;
    public float Elapsed => elapsed;
    public float CurrentLevel => currentLevel;
    public bool HasScriptedProfile { get; private set; }
    public AttentionProfile CurrentScriptedProfile { get; private set; }
    public float Duration => rows.Count > 0 ? rows[rows.Count - 1].time : 0f;
    public string FileName => scriptFileName;
    public bool IsBaseline => isBaseline;

    struct Row
    {
        public float time;
        public float level;
        public bool hasProfile;
        public AttentionProfile profile;
    }
    readonly List<Row> rows = new List<Row>();

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // baseline = true -> baseline.csv (interferenza fissa); false -> sequenza di Test (variabile).
    public void StartScript(bool baseline)
    {
        string file = baseline ? baselineFileName : testFileName;
        isBaseline = baseline;
        if (!loaded || file != scriptFileName)
        {
            scriptFileName = file;
            Load();
        }
        if (!loaded)
        {
            running = false;
            return;
        }

        running = true;
        elapsed = 0f;
        Evaluate(0f);
        InterferenceClock.Restart(seed, true);
        Debug.Log($"[InterferenceScript] {(baseline ? "Baseline" : "Test")} avviato: sequenza '{scriptFileName}', seme {seed}, durata {Duration:F0} s{(loop ? " (in loop)" : "")}");
    }

    public void StopScript()
    {
        if (!running) return;
        running = false;
        InterferenceClock.EndReproducible();
        Debug.Log("[InterferenceScript] Test terminato: i distrattori tornano a seguire l'attenzione.");
    }

    void Update()
    {
        if (!IsRunning) return;
        elapsed = InterferenceClock.Time;
        Evaluate(elapsed);
    }

    void Evaluate(float t)
    {
        if (rows.Count == 0) return;

        float duration = Duration;
        if (loop && duration > 0f) t = Mathf.Repeat(t, duration);
        t = Mathf.Clamp(t, 0f, duration);

        // Riga corrente = ultima con time <= t.
        int index = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].time <= t) index = i;
            else break;
        }

        Row a = rows[index];
        Row b = index + 1 < rows.Count ? rows[index + 1] : a;
        float span = b.time - a.time;
        float k = span > 0f ? (t - a.time) / span : 0f;
        currentLevel = Mathf.Clamp01(Mathf.Lerp(a.level, b.level, k));

        // Profilo: l'ultimo indicato fino a questa riga (le celle vuote lo lasciano invariato).
        HasScriptedProfile = false;
        for (int i = index; i >= 0; i--)
        {
            if (!rows[i].hasProfile) continue;
            HasScriptedProfile = true;
            CurrentScriptedProfile = rows[i].profile;
            break;
        }
        currentProfileName = HasScriptedProfile ? CurrentScriptedProfile.ToString() : "-";
    }

    void Load()
    {
        rows.Clear();
        loaded = false;
        seed = defaultSeed;

        string path = Path.Combine(Application.streamingAssetsPath, scriptFileName);
        if (!File.Exists(path))
        {
            Debug.LogWarning($"[InterferenceScript] File non trovato: {path}. La modalita' Test non potra' rendere riproducibili i distrattori.");
            return;
        }

        string[] lines = File.ReadAllLines(path);
        bool headerSkipped = false;
        for (int n = 0; n < lines.Length; n++)
        {
            string line = lines[n].Trim();
            if (line.Length == 0) continue;

            if (line.StartsWith("#"))
            {
                string comment = line.TrimStart('#').Trim();
                if (comment.StartsWith("seed=") &&
                    int.TryParse(comment.Substring(5).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedSeed))
                {
                    seed = parsedSeed;
                }
                continue;
            }

            string[] cells = line.Split(',');
            if (!headerSkipped && !float.TryParse(cells[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            {
                headerSkipped = true; // riga di intestazione (Time_s,Level,Profile)
                continue;
            }

            if (cells.Length < 2 ||
                !float.TryParse(cells[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float time) ||
                !float.TryParse(cells[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float level))
            {
                Debug.LogWarning($"[InterferenceScript] Riga {n + 1} ignorata (formato atteso: Time_s,Level,Profile): {line}");
                continue;
            }

            Row row = new Row { time = Mathf.Max(0f, time), level = Mathf.Clamp01(level) };
            if (cells.Length >= 3)
            {
                string profileText = cells[2].Trim();
                if (profileText.Length > 0)
                {
                    if (System.Enum.TryParse(profileText, true, out AttentionProfile profile))
                    {
                        row.hasProfile = true;
                        row.profile = profile;
                    }
                    else
                    {
                        Debug.LogWarning($"[InterferenceScript] Riga {n + 1}: profilo '{profileText}' sconosciuto (usa Support, Standard o Challenge).");
                    }
                }
            }
            rows.Add(row);
        }

        rows.Sort((x, y) => x.time.CompareTo(y.time));
        loaded = rows.Count > 0;
        if (loaded)
        {
            Debug.Log($"[InterferenceScript] Sequenza caricata: {rows.Count} righe, durata {Duration:F0} s, seme {seed}.");
        }
        else
        {
            Debug.LogWarning($"[InterferenceScript] Nessuna riga valida in {path}.");
        }
    }
}
