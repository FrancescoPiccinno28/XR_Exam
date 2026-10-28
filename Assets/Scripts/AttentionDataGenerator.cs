using UnityEngine;
using System;
using System.IO;
public class AttentionDataGenerator : MonoBehaviour
{
    
    public static AttentionDataGenerator Instance { get; private set; }
    
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap()
    {
        GameObject go = new GameObject("AttentionDataGenerator (provider simulato, esterno)");
        DontDestroyOnLoad(go);
        go.AddComponent<AttentionDataGenerator>();
    }   

    [Header("Random walk (simula un provider esterno)")]
    public float sampleIntervalSeconds = 0.1f;
    [Tooltip("Passo massimo  di variazione per campione di focus/carico cognitivo: piu' basso = variazione piu' graduale.")]
    public float maxStepPerSample = 0.015f;
    public float maxConfidenceStepPerSample =0.006f;

    float focusValue;
    float cognitiveValue;
    float confidenceValue;
    string filePath;

    void Awake()
    {

        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        

        focusValue = UnityEngine.Random.value;
        cognitiveValue = UnityEngine.Random.value;
        confidenceValue = UnityEngine.Random.Range(0.6f,1f);

       
        string dir = Path.Combine(Application.dataPath, "..", "Data");
        Directory.CreateDirectory(dir);
        filePath = Path.Combine(dir, "AttentionDataStream.json");

        Debug.Log($"[AttentionDataGenerator] Avviato (simulato). Scrive i campioni in: {filePath}");

        InvokeRepeating(nameof(Tick), 0f, sampleIntervalSeconds);
    }

    void Tick()
    {
        focusValue = RandomWalkStep(focusValue,maxStepPerSample);
        cognitiveValue = RandomWalkStep(cognitiveValue,maxStepPerSample);
        confidenceValue = RandomWalkStep(confidenceValue,maxConfidenceStepPerSample);
        WriteSample();
    }
    float RandomWalkStep(float current,float maxStep)
    {
        float step = UnityEngine.Random.Range(-maxStep,maxStep);
        return Mathf.Clamp01(current + step);

    }
    void WriteSample()
    {
        AttentionDataSample sample = new AttentionDataSample
        {
            focus = focusValue,
            cognitiveLoad = cognitiveValue,
            confidence = confidenceValue,
            unixTimeMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
     };
        try
        {
            File.WriteAllText(filePath,JsonUtility.ToJson(sample));

        }
        catch(Exception e)
        {
            Debug.LogWarning($"[AttentionDataGenerator] Scrittura campione fallita: {e.Message}");

        }
    }

    public void RebaseFrom(float focus, float cognitiveLoad, float confidence)
    {
        focusValue = Mathf.Clamp01(focus);
        cognitiveValue = Mathf.Clamp01(cognitiveLoad);
        confidenceValue = Mathf.Clamp01(confidence);
    }

}
