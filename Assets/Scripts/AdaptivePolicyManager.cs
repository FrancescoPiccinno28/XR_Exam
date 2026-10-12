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

    public AttentionProfile CurrentProfile { get; private set; } = AttentionProfile.Standard;
    public int ProfileTransitionCount { get; private set; }
    public float LastProfileTransitionTime { get; private set; }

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

        float distractionMultiplier = GetDistractionMultiplier(CurrentProfile);
        float distractionIntensity = Mathf.Clamp01(attentionLevel * distractionMultiplier);

        AdaptiveOutput output = new AdaptiveOutput
        {
            profile = CurrentProfile,
            attentionLevel = attentionLevel,
            blurWeight = attentionLevel,
            distractionIntensity = distractionIntensity,
            peripheralAttenuation = 0f,
            notificationDistraction = 0f,
            notificationCount = 0,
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
}
