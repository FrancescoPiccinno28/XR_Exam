using UnityEngine;

using System;
using System.Globalization;
using System.Collections.Generic;
using System.IO;

// Sorgente dello stato da file CSV (tempo, focus, carico, confidence).
// Presente ma non usata dalle modalita' attuali.
public class TestSequenceUserStateProvider : MonoBehaviour, IUserStateProvider
{
    public static TestSequenceUserStateProvider Instance{get; private set;}
    [Header("Sequenza di test(CSV riproducibile, in StreamingAssets)")]
    public string sequenceFileName = "TestSequences/sequenza_test_01.csv";
    public bool loop = true;

    public event Action<UserState> OnStateUpdated;
    public UserState CurrentState{get; private set;}

    [Header("Stato(sola lettura)")]
    public bool sequenceLoaded;
    public int totalSamples;
    public int currentSampleIndex = -1;
    public float playbackElapsedSeconds;

    // Un campione della sequenza: istante (s dall'inizio) e valori dello stato.
    struct TestSample
    {
        public float timeOffsetSeconds;
        public float focus;
        public float cognitiveLoad;
        public float confidence;
    }
    readonly List<TestSample> samples= new List<TestSample>();
    // Creato all'avvio, prima della scena, e mantenuto tra le scene.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap()
    {
        GameObject go = new GameObject("TestSequenceUserStateProvider (provider sequenza di test riproducibile)");
        DontDestroyOnLoad(go);
        go.AddComponent<TestSequenceUserStateProvider>();   
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        CurrentState = UserState.Now(0f,0f,1f);
        LoadSequence();
    }

     // Legge i campioni da StreamingAssets/<sequenceFileName>.
     void LoadSequence()
    {
        string path = Path.Combine(Application.streamingAssetsPath, sequenceFileName);
        samples.Clear();
        sequenceLoaded = false;
        currentSampleIndex = -1;
        playbackElapsedSeconds = 0f;

        if (!File.Exists(path))
        {
            Debug.LogWarning($"[TestSequenceUserStateProvider] File sequenza non trovato: {path}");
            return;
        }

        try
        {
            string[] lines = File.ReadAllLines(path);
            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                if (line.StartsWith("TimeOffsetSeconds", StringComparison.OrdinalIgnoreCase)) continue;

                string[] parts = line.Split(',');
                if (parts.Length < 4) continue;

                samples.Add(new TestSample
                {
                    timeOffsetSeconds = float.Parse(parts[0], CultureInfo.InvariantCulture),
                    focus = float.Parse(parts[1], CultureInfo.InvariantCulture),
                    cognitiveLoad = float.Parse(parts[2], CultureInfo.InvariantCulture),
                    confidence = float.Parse(parts[3], CultureInfo.InvariantCulture),
                });
            }

            totalSamples = samples.Count;
            sequenceLoaded = totalSamples > 0;
            Debug.Log($"[TestSequenceUserStateProvider] Sequenza caricata: {totalSamples} campioni da {path}");

            if (sequenceLoaded)
            {
                ApplySample(0);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[TestSequenceUserStateProvider] Errore lettura sequenza: {e.Message}");
        }
    }
    // Applica i campioni quando arriva il loro istante; a fine file riparte se loop.
    void Update()
    {
        if(!sequenceLoaded || samples.Count == 0) return;
        playbackElapsedSeconds += Time.deltaTime;

        int nextIndex = currentSampleIndex +1;
        if(nextIndex >= samples.Count)
        {
            if(!loop) return;
            playbackElapsedSeconds =0f;
            ApplySample(0);
            return;
        }
        if(playbackElapsedSeconds >= samples[nextIndex].timeOffsetSeconds)
        {
            ApplySample(nextIndex);
        }
    }
    // Rende corrente il campione index e avvisa la policy.
    void ApplySample(int index)
    {
        currentSampleIndex = index;
        TestSample s = samples[index];
        CurrentState = UserState.Now(s.focus,s.cognitiveLoad,s.confidence);
        OnStateUpdated?.Invoke(CurrentState);
    }
    // Riparte dal primo campione.
    public void RestartSequence()
    {
        playbackElapsedSeconds = 0f;
        if(samples.Count >0) ApplySample(0);
    }
}
