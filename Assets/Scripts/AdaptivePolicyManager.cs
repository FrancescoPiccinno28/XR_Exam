using System;
using UnityEngine;

// STAGE 2 della pipeline (State Provider -> Policy Manager -> Parameter Dispatcher -> XR
// Output): ascolta il provider attivo (per ora sempre ManualUserStateProvider, collegato "a
// mano" in PlayerStateController.Awake) e calcola un attentionLevel. Il profilo
// (Support/Standard/Challenge) e' scelto esplicitamente con SetProfile(...): nessuna
// automazione ancora - arriva allo Step 12.
public class AdaptivePolicyManager : MonoBehaviour
{
    public static AdaptivePolicyManager Instance { get; private set; }

    public event Action<AdaptiveOutput> OnAdaptiveOutputUpdated;
    public AdaptiveOutput CurrentOutput { get; private set; }

    public event Action<AttentionProfile> OnProfileChanged;

    [Header("Combinazione stato utente -> attentionLevel")]
    [Range(0f, 1f)] public float cognitiveLoadWeight = 0.5f;

    [Header("Moltiplicatore distrattori per profilo")]
    public float supportDistractionMultiplier = 0.4f;

    public float standardDistractionMultiplier = 1.0f;
    public float challengeDistractionMultiplier = 1.6f;

    [Header("Terzo parametro per profilo")]
    public float supportPeripheralAttenuation = 0.5f;
    public float standardNotificationMultiplier = 0.6f;
    public float challengeNotificationMultiplier = 1.2f;
    public int maxNotificationsStandard = 2;
    public int maxNotificationsChallenge = 5;

    public AttentionProfile CurrentProfile { get; private set; } = AttentionProfile.Standard;
    public int ProfileTransitionCount { get; private set; }
    public float LastProfileTransitionTime { get; private set; }

    [Header("Auto-adattamento del progilo (solo in modalità Adattiva)")]
    public bool autoAdaptProfile;
    [Range(0f, 1f)] public float supportRiseThreshold= 0.35f;
    [Range(0f, 1f)] public float supportFallThreshold= 0.25f;
    [Range(0f, 1f)] public float challengeRiseThreshold= 0.65f;
    [Range(0f, 1f)] public float challengeFallThreshold= 0.55f;
    public float minDwellSeconds = 3f;

    float lastAutoSwitchTime = -Mathf.Infinity;

    IUserStateProvider activeProvider;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap()
    {
        GameObject go = new GameObject("AdaptivePolicyManager");
        DontDestroyOnLoad(go);
        go.AddComponent<AdaptivePolicyManager>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    public void SetActiveProvider(IUserStateProvider provider)
    {
        if (activeProvider != null)
        {
            activeProvider.OnStateUpdated -= HandleStateUpdated;
        }
        activeProvider = provider;
        if (activeProvider != null)
        {
            activeProvider.OnStateUpdated += HandleStateUpdated;
            HandleStateUpdated(activeProvider.CurrentState);
        }
    }

    void ChangeProfile(AttentionProfile profile)
    {
        CurrentProfile = profile;
        ProfileTransitionCount++;
        LastProfileTransitionTime = Time.time;
        OnProfileChanged?.Invoke(CurrentProfile);
    }

    public void SetProfile(AttentionProfile profile)
    {
        if (profile == CurrentProfile) return;

        ChangeProfile(profile);
        lastAutoSwitchTime = lastAutoSwitchTime.time;
        Debug.Log($"[AdaptivePolicyManager] Cambio profilo (scelto dall'operatore) -> {CurrentProfile}");
        if (activeProvider != null)
        {
            HandleStateUpdated(activeProvider.CurrentState);
        }
    }

    float ComputeAttentionLevel(UserState state)
    {
        float rawLevel = Mathf.Clamp01(state.focus - state.cognitiveLoad * cognitiveLoadWeight);
        return rawLevel * Mathf.Clamp01(state.confidence);
    }

    void HandleStateUpdated(UserState state)
    {
        float attentionLevel = ComputeAttentionLevel(state);

        EvaluateAutoProfile(attentionLevel);

        float distractionMultiplier = GetDistractionMultiplier(CurrentProfile);
        float distractionIntensity = Mathf.Clamp01(attentionLevel * distractionMultiplier);

        float peripheralAttenuation = 0f;
        float notificationDistraction = 0f;
        int notificationCount = 0;
        if(CurrentProfile == AttentionProfile.Support)
        {
            peripheralAttenuation = supportPeripheralAttenuation *(1f-attentionLevel);
        }
        else
        {
            float notificationMultiplier = (CurrentProfile == AttentionProfile.Challenge)
            ? challengeNotificationMultiplier
            : standardNotificationMultiplier;
            notificationDistraction = Mathf.Clamp01(attentionLevel*notificationMultiplier);

            int maxForProfile = (CurrentProfile == AttentionProfile.Challenge) ? maxNotificationsChallenge:maxNotificationsStandard;
            notificationCount = Mathf.RoundToInt(maxForProfile * distractionIntensity);

        }

        AdaptiveOutput output = new AdaptiveOutput
        {
            profile = CurrentProfile,
            attentionLevel = attentionLevel,
            blurWeight = attentionLevel,
            distractionIntensity = distractionIntensity,
            peripheralAttenuation = peripheralAttenuation,
            notificationDistraction = notificationDistraction,
            notificationCount = notificationCount,
        };

        CurrentOutput = output;
        OnAdaptiveOutputUpdated?.Invoke(output);
    }

    float GetDistractionMultiplier(AttentionProfile profile)
    {
        switch (profile)
        {
            case AttentionProfile.Support: return supportDistractionMultiplier;
            case AttentionProfile.Challenge: return challengeDistractionMultiplier;
            default: return standardDistractionMultiplier;
        }
    }

    public void SetAutoAdapt(bool enabled)
    {
       autoAdaptProfile = enabled;
        if (enables)
        {
            lastAutoSwitchTime = Time.time;
        }
    }

    void EvaluateAutoProfile(float attentionLevel)
    {
        if(!autoAdaptProfile) return;
        if(lastAutoSwitchTime.time -lastAutoSwitchTime < minDwellSeconds) return;

        AttentionProfile candidate = CurrentProfile;
        switch (CurrentProfile)
        {
            case AttentionProfile.Support:
                if (attentionLevel >= supportRiseThreshold) candidate = AttentionProfile.Standard;
                break;
            case AttentionProfile.Standard:
                if (attentionLevel >= challengeRiseThreshold) candidate = AttentionProfile.Challenge;
                else if (attentionLevel <= supportFallThreshold) candidate = AttentionProfile.Support;
                break;
            case AttentionProfile.Challenge:
                if (attentionLevel <= challengeFallThreshold) candidate = AttentionProfile.Standard;
                break;
        }

        if(candidate != CurrentProfile)
        {
            ChangeProfile(candidate);
            lastAutoSwitchTime = Time.time;
            Debug.Log($"[AdaptivePolicyManager] Cambio profilo (auto-adattamento, attentionLevel={attentionLevel:F2}) -> {CurrentProfile}");

        }
    }
}
