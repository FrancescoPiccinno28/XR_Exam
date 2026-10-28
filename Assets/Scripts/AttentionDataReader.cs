using UnityEngine;
using System;
using System.Collections.Generic;
using System.IO;

public class AttentionDataReader : MonoBehaviour, IUserStateProvider
{
    public static AttentionDataReader Instance{get; private set;}

    [Header("Lettura dal file (provider esterno/simulato)")]
    public float pollIntervalSeconds=0.1f;
    public float averagingWindowSeconds= 2f;

    [Header("Stato(sola lettura)")]
    public float latestFocusSample;
    public float latestCognitiveLoadSample;
    public float latestConfidenceSample;
    public float averageFocusLast2s;
    public float averageCognitiveLoadLast2s;
    public float averageConfidenceLast2s;
    
    public event Action<UserState> OnStateUpdated;
    public UserState CurrentState {get; private set;}

    string filePath;
    readonly List<float> focusSamples= new List<float>();
    readonly List<float> cognitiveSamples= new List<float>();
    readonly List<float> confidenceSamples = new List<float>();
    float windowTimer;
  
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boostrap()
    {
        GameObject go = new GameObject("AttendionDataReader (lettore file esterno)");
        DontDestroyOnLoad(go);
        go.AddComponent<AttentionDataReader>();
    }

    void Awake()
    {
        if(Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        CurrentState = UserState.Now(0f,0f,1f);
        filePath = Path.Combine(Application.dataPath, "..", "Data", "AttentionDataStream.json");
        InvokeRepeating(nameof(PollFile),0f,pollIntervalSeconds);
    }

    void PollFile()
    {
        if (!File.Exists(filePath)) return;


        try
        {
            string json =File.ReadAllText(filePath);
            AttentionDataSample sample = JsonUtility.FromJson<AttentionDataSample>(json);
            if(sample == null) return;

            latestFocusSample = sample.focus;
            latestCognitiveLoadSample = sample.cognitiveLoad;
            latestConfidenceSample = sample.confidence;
            focusSamples.Add(latestFocusSample);
            cognitiveSamples.Add(latestCognitiveLoadSample);
            confidenceSamples.Add(latestConfidenceSample);

        }
        catch
        {
            // file preso a metà scrittura: si salta lettura, si riprova dopo
        }
    }
    void Update()
    {
        windowTimer +=Time.deltaTime;
        if(windowTimer < averagingWindowSeconds) return;
        windowTimer = 0f;

        if(focusSamples.Count == 0) return;
        averageFocusLast2s = Average(focusSamples);
        averageCognitiveLoadLast2s = Average(cognitiveSamples);
        averageConfidenceLast2s = Average(confidenceSamples);

        focusSamples.Clear();
        cognitiveSamples.Clear();
        confidenceSamples.Clear();

        CurrentState = UserState.Now(averageFocusLast2s, averageCognitiveLoadLast2s, averageConfidenceLast2s);
        OnStateUpdated?.Invoke(CurrentState);
    }
    float Average(List<float> values)
    {
        float sum = 0f;
        foreach(float v in values ) sum +=v;
        return sum/values.Count;
    }

    public void ForceOverride(float focus, float cognitiveLoad, float confidence)
    {
        if (AttentionDataGenerator.Instance != null)
        {
            AttentionDataGenerator.Instance.RebaseFrom(focus,cognitiveLoad,confidence);
            focusSamples.Clear();
            cognitiveSamples.Clear();
            confidenceSamples.Clear();
            windowTimer = 0f;
            
            CurrentState = UserState.Now(focus,cognitiveLoad,confidence);
            OnStateUpdated?.Invoke(CurrentState);
        }
    }
}

