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

    [Header("Aiuti per profilo (Support = piu' guida, Challenge = meno assistenza)")]
    [Tooltip("Evidenza minima del bersaglio in Support (con attenzione alta). Con attenzione bassa sale fino a 1.")]
    [Range(0f, 1f)] public float supportMinTargetSaliency = 0.5f;
    [Tooltip("Dimensione del mirino rispetto a quella normale, per profilo.")]
    public float supportReticleScale = 1.8f;
    public float standardReticleScale = 1.0f;
    public float challengeReticleScale = 0.6f;
    [Tooltip("In Support mostra traiettoria prevista, punto d'impatto e freccia di correzione verso il centro.")]
    public bool supportTrajectoryGuide = true;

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

        // Output iniziale (prima che arrivi il primo stato): mirino a dimensione normale,
        // nessun aiuto attivo.
        CurrentOutput = new AdaptiveOutput
        {
            profile = CurrentProfile,
            reticleScale = standardReticleScale,
        };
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

    // Motivo dell'ultimo cambio di profilo ("operatore", "auto-adattamento", "sequenza di test",
    // "baseline"):
    // letto da chi ascolta OnProfileChanged (log degli eventi e delle transizioni).
    public string LastProfileChangeReason { get; private set; } = "";

    void ChangeProfile(AttentionProfile profile, string reason)
    {
        LastProfileChangeReason = reason;
        CurrentProfile = profile;
        ProfileTransitionCount++;
        LastProfileTransitionTime = Time.time;
        OnProfileChanged?.Invoke(CurrentProfile);
    }

    public void SetProfile(AttentionProfile profile)
    {
        if (profile == CurrentProfile) return;

        ChangeProfile(profile, "operatore");
        lastAutoSwitchTime = Time.time;
        Debug.Log($"[AdaptivePolicyManager] Cambio profilo (scelto dall'operatore) -> {CurrentProfile}");
        if (activeProvider != null)
        {
            HandleStateUpdated(activeProvider.CurrentState);
        }
        else
        {
            PublishOutput();
        }
    }

    float ComputeAttentionLevel(UserState state)
    {
        float rawLevel = Mathf.Clamp01(state.focus - state.cognitiveLoad * cognitiveLoadWeight);
        return rawLevel * Mathf.Clamp01(state.confidence);
    }

    // Ultimo attentionLevel MISURATO (dal provider attivo). In modalita' Test viene solo
    // registrato: i parametri dell'output seguono invece la sequenza scritta (InterferenceScript).
    float lastAttentionLevel;
    float nextScriptedPublishTime;

    void HandleStateUpdated(UserState state)
    {
        lastAttentionLevel = ComputeAttentionLevel(state);

        EvaluateAutoProfile(lastAttentionLevel);

        PublishOutput();
    }

    // Modalita' Test e Baseline: la sequenza di interferenza cambia nel tempo anche se il server
    // non manda nulla, quindi l'output va ricalcolato con regolarita' (20 volte al secondo).
    void Update()
    {
        InterferenceScript script = InterferenceScript.Instance;
        if (script == null || !script.IsRunning) return;

        ApplyScriptedProfile(script);

        if (Time.time >= nextScriptedPublishTime)
        {
            nextScriptedPublishTime = Time.time + 0.05f;
            PublishOutput();
        }
    }

    // Test e Baseline: il profilo e' quello scritto nel file della sequenza.
    void ApplyScriptedProfile(InterferenceScript script)
    {
        if (!script.HasScriptedProfile || script.CurrentScriptedProfile == CurrentProfile) return;
        string reason = script.IsBaseline ? "baseline" : "sequenza di test";
        ChangeProfile(script.CurrentScriptedProfile, reason);
        Debug.Log($"[AdaptivePolicyManager] Cambio profilo ({reason}, t={script.Elapsed:F1}s) -> {CurrentProfile}");
    }

    void PublishOutput()
    {
        float attentionLevel = lastAttentionLevel;

        // Livello che GUIDA i parametri dell'output: quello misurato, oppure in Test quello
        // scritto nella sequenza riproducibile.
        InterferenceScript script = InterferenceScript.Instance;
        bool scripted = script != null && script.IsRunning;
        if (scripted) ApplyScriptedProfile(script); // il profilo del file vale gia' dal primo output
        float driveLevel = scripted ? script.CurrentLevel : attentionLevel;

        float distractionMultiplier = GetDistractionMultiplier(CurrentProfile);
        float distractionIntensity = Mathf.Clamp01(driveLevel * distractionMultiplier);

        float peripheralAttenuation = 0f;
        float notificationDistraction = 0f;
        int notificationCount = 0;
        if(CurrentProfile == AttentionProfile.Support)
        {
            peripheralAttenuation = supportPeripheralAttenuation *(1f-driveLevel);
        }
        else
        {
            float notificationMultiplier = (CurrentProfile == AttentionProfile.Challenge)
            ? challengeNotificationMultiplier
            : standardNotificationMultiplier;
            notificationDistraction = Mathf.Clamp01(driveLevel*notificationMultiplier);

            int maxForProfile = (CurrentProfile == AttentionProfile.Challenge) ? maxNotificationsChallenge:maxNotificationsStandard;
            notificationCount = Mathf.RoundToInt(maxForProfile * distractionIntensity);

        }

        // Aiuti all'utente: dipendono dal profilo (e, in Support, anche da quanto e' bassa
        // l'attenzione: meno attenzione = bersaglio piu' evidente).
        float targetSaliency = 0f;
        float reticleScale = standardReticleScale;
        float trajectoryGuide = 0f;
        switch (CurrentProfile)
        {
            case AttentionProfile.Support:
                targetSaliency = Mathf.Lerp(supportMinTargetSaliency, 1f, 1f - driveLevel);
                reticleScale = supportReticleScale;
                trajectoryGuide = supportTrajectoryGuide ? 1f : 0f;
                break;
            case AttentionProfile.Challenge:
                reticleScale = challengeReticleScale;
                break;
        }

        AdaptiveOutput output = new AdaptiveOutput
        {
            profile = CurrentProfile,
            attentionLevel = attentionLevel,
            blurWeight = driveLevel,
            distractionIntensity = distractionIntensity,
            peripheralAttenuation = peripheralAttenuation,
            notificationDistraction = notificationDistraction,
            notificationCount = notificationCount,
            targetSaliency = targetSaliency,
            reticleScale = reticleScale,
            trajectoryGuide = trajectoryGuide,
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
        if (enabled)
        {
            lastAutoSwitchTime = Time.time;
        }
    }

    void EvaluateAutoProfile(float attentionLevel)
    {
        if(!autoAdaptProfile) return;
        if(Time.time -lastAutoSwitchTime < minDwellSeconds) return;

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
            ChangeProfile(candidate, "auto-adattamento");
            lastAutoSwitchTime = Time.time;
            Debug.Log($"[AdaptivePolicyManager] Cambio profilo (auto-adattamento, attentionLevel={attentionLevel:F2}) -> {CurrentProfile}");

        }
    }
}
