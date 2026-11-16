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

    public float CurrentPeripheralAttenuation{get; private set;}
    public float CurrentNotificationDistraction{get; private set;}
    public int CurrentNotificationCount{get; private set;}

    // Aiuti all'utente (letti da SupportAssistController)
    public float CurrentTargetSaliency { get; private set; }
    public float CurrentReticleScale { get; private set; } = 1f;
    public float CurrentTrajectoryGuide { get; private set; }

    public AttentionProfile CurrentProfile { get; private set; } = AttentionProfile.Standard;

    Volume focusVolume;
    DepthOfField depthOfField;

    Volume peripheralVolume;
    Vignette vignette;

    // Interruttori dell'operatore (DistractorControlPanel): accendono/spengono l'effetto senza
    // toccare la policy. Un Volume disattivato non contribuisce piu' all'immagine.
    public bool BlurEnabled
    {
        get { return focusVolume == null || focusVolume.enabled; }
        set { if (focusVolume != null) focusVolume.enabled = value; }
    }

    // Sospende la sfocatura senza toccare policy e log (CurrentBlurWeight resta il valore
    // deciso dalla policy). Usato da SessionManager mentre e' visibile il pannello di fine
    // sessione: il Canvas World Space e' trasparente e non scrive la profondita', quindi il
    // Depth of Field lo sfocherebbe insieme alla scena che sta dietro.
    public bool BlurSuspended
    {
        get { return blurSuspended; }
        set
        {
            blurSuspended = value;
            ApplyBlurWeight();
        }
    }
    bool blurSuspended;

    void ApplyBlurWeight()
    {
        if (focusVolume != null) focusVolume.weight = blurSuspended ? 0f : CurrentBlurWeight;
    }

    public bool VignetteEnabled
    {
        get { return peripheralVolume == null || peripheralVolume.enabled; }
        set { if (peripheralVolume != null) peripheralVolume.enabled = value; }
    }
    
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
        SetupPeripheralVolume();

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
        CurrentPeripheralAttenuation = Mathf.Clamp01(output.peripheralAttenuation);
        CurrentNotificationDistraction = Mathf.Clamp01(output.notificationDistraction);
        CurrentNotificationCount = Mathf.Max(0,output.notificationCount);
        CurrentTargetSaliency = Mathf.Clamp01(output.targetSaliency);
        CurrentReticleScale = Mathf.Max(0f, output.reticleScale);
        CurrentTrajectoryGuide = Mathf.Clamp01(output.trajectoryGuide);

        ApplyBlurWeight();
        if(vignette != null)
        {
            vignette.intensity.value = CurrentPeripheralAttenuation;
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
        void SetupPeripheralVolume()
    {
        GameObject volumeGO = new GameObject("Peripheral Attenuation Volume");
        volumeGO.transform.SetParent(transform, false);

        peripheralVolume = volumeGO.AddComponent<Volume>();
        peripheralVolume.isGlobal = true;
        peripheralVolume.priority = 11f;
        peripheralVolume.weight = 1f;

        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "PeripheralAttenuationProfile";
        vignette = profile.Add<Vignette>(true);

        vignette.color.overrideState = true;
        vignette.color.value = Color.black;

        vignette.smoothness.overrideState = true;
        vignette.smoothness.value = 0.6f;

        vignette.rounded.overrideState = true;
        vignette.rounded.value = true;

        vignette.intensity.overrideState = true;
        vignette.intensity.value = 0f;

        peripheralVolume.profile = profile;
    }
}
