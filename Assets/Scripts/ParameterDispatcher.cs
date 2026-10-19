using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class ParameterDispatcher : MonoBehaviour
{
    public static ParameterDispatcher Instance { get;private set; }

    [Header("Afocatura del bersaglio (Depth of Field)")]
    public float blurStartDistance = 10f;

    public float blurEndDistance = 17f;
    public float maxBlurRadius = 1.2f;
    
    public float CurrentBlurWeight { get; private set; }
    public float CurrentDistractionIntensity { get; private set; }
    public AttentionProfile CurrentProfile { get; private set; } = AttentionProfile.Standard;

    Volume focusVolume;
    DepthOfField depthOfField;
    
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        GameObject go = new GameObject("ParameterDispatcher");
        DontDestroyOnLoad(go);
        go.AddComponent<ParameterDispatcher>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        EnsurePostProcessingOnMainCamera();
        SetupFocusVolume();
        if (AdaptivePolicyManager.Instance != null)
        {
            AdaptivePolicyManager.Instance.OnAdaptiveOutputUpdated += Apply;
            //sincronizza con l'ultimo output già calcolato
            Apply(AdaptivePolicyManager.Instance.CurrentOutput);
        }
    }

    void Apply(AdaptiveOutput output)
    {
        CurrentProfile = output.profile;
        CurrentBlurWeight = output.blurWeight;
        CurrentDistractionIntensity = output.distractionIntensity;
        if (focusVolume != null)
        {
            focusVolume.weight = CurrentBlurWeight;
        }
    }
    

    void EnsurePostProcessingOnMainCamera()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        UniversalAdditionalCameraData camData = cam.GetUniversalAdditionalCameraData();
        if (camData != null)
        {
            camData.renderPostProcessing = true;
        }
    }

    void SetupFocusVolume()
    {
        GameObject volumeGO = new GameObject("Focus Blur Volume");
        volumeGO.transform.SetParent(transform, false);

        focusVolume = volumeGO.AddComponent<Volume>();
        focusVolume.isGlobal = true;
        focusVolume.priority = 10f;
        focusVolume.weight = 0f;
        
        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "FocusBlurProfile";
        depthOfField=profile.Add<DepthOfField>(true);
        
        depthOfField.mode.overrideState = true;
        depthOfField.mode.value = DepthOfFieldMode.Gaussian;
        depthOfField.gaussianStart.overrideState = true;
        depthOfField.gaussianStart.value = blurStartDistance;
        depthOfField.gaussianEnd.overrideState = true;
        depthOfField.gaussianEnd.value = blurEndDistance;
        depthOfField.gaussianMaxRadius.overrideState = true;
        depthOfField.gaussianMaxRadius.value = maxBlurRadius;
        depthOfField.highQualitySampling.overrideState = true;
        depthOfField.highQualitySampling.value = false;
        
        focusVolume.profile = profile;
    }
}
