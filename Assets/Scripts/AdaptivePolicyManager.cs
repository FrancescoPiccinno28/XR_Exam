using System;
using UnityEngine;

// Policy adattiva: dallo stato dell'utente calcola attentionLevel, profilo e parametri
// dell'output, e li pubblica con OnAdaptiveOutputUpdated (letto da ParameterDispatcher).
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

    // Vignettatura (solo Support) e notifiche (solo Standard e Challenge).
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

    // Isteresi: per ogni confine si sale con la soglia "Rise" e si scende con la "Fall".
    [Header("Auto-adattamento del progilo (solo in modalità Adattiva)")]
    public bool autoAdaptProfile;
    [Range(0f, 1f)] public float supportRiseThreshold= 0.35f;
    [Range(0f, 1f)] public float supportFallThreshold= 0.25f;
    [Range(0f, 1f)] public float challengeRiseThreshold= 0.65f;
    [Range(0f, 1f)] public float challengeFallThreshold= 0.55f;
    public float minDwellSeconds = 3f; // tempo minimo tra due cambi automatici

    float lastAutoSwitchTime = -Mathf.Infinity;

    IUserStateProvider activeProvider; // sorgente dello stato in uso (slider o server)

    // Creato all'avvio, prima della scena, e mantenuto tra le scene.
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

        // Output iniziale, prima del primo stato: mirino normale e nessun aiuto.
        CurrentOutput = new AdaptiveOutput
        {
            profile = CurrentProfile,
            reticleScale = standardReticleScale,
        };
    }

    // Cambia la sorgente dello stato (chiamato da PlayerStateController al cambio di modalità).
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

    // Motivo dell'ultimo cambio: "operatore", "auto-adattamento", "sequenza di test" o "baseline".
    // Lo leggono i log quando ricevono OnProfileChanged.
    public string LastProfileChangeReason { get; private set; } = "";

    void ChangeProfile(AttentionProfile profile, string reason)
    {
        LastProfileChangeReason = reason;
        CurrentProfile = profile;
        ProfileTransitionCount++;
        LastProfileTransitionTime = Time.time;
        OnProfileChanged?.Invoke(CurrentProfile);
    }

    // Profilo scelto dall'operatore: riavvia anche il tempo minimo di permanenza.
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

    // attentionLevel = clamp01(focus - peso * carico) * confidence
    float ComputeAttentionLevel(UserState state)
    {
        float rawLevel = Mathf.Clamp01(state.focus - state.cognitiveLoad * cognitiveLoadWeight);
        return rawLevel * Mathf.Clamp01(state.confidence);
    }

    // Ultimo attentionLevel misurato. In Test e Baseline viene solo registrato.
    float lastAttentionLevel;
    float nextScriptedPublishTime;

    // Nuovo stato dalla sorgente: ricalcola indice, profilo e output.
    void HandleStateUpdated(UserState state)
    {
        lastAttentionLevel = ComputeAttentionLevel(state);

        EvaluateAutoProfile(lastAttentionLevel);

        PublishOutput();
    }

    // Test e Baseline: la sequenza cambia nel tempo anche senza nuovi stati,
    // quindi l'output si ricalcola 20 volte al secondo.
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

    // Test e Baseline: impone il profilo scritto nel file della sequenza.
    void ApplyScriptedProfile(InterferenceScript script)
    {
        if (!script.HasScriptedProfile || script.CurrentScriptedProfile == CurrentProfile) return;
        string reason = script.IsBaseline ? "baseline" : "sequenza di test";
        ChangeProfile(script.CurrentScriptedProfile, reason);
        Debug.Log($"[AdaptivePolicyManager] Cambio profilo ({reason}, t={script.Elapsed:F1}s) -> {CurrentProfile}");
    }

    // Calcola tutti i parametri dell'output e li pubblica.
    void PublishOutput()
    {
        float attentionLevel = lastAttentionLevel;

        // driveLevel: livello che guida i parametri. attentionLevel misurato, oppure
        // il Level del file in Test e Baseline.
        InterferenceScript script = InterferenceScript.Instance;
        bool scripted = script != null && script.IsRunning;
        if (scripted) ApplyScriptedProfile(script); // il profilo del file vale gia' dal primo output
        float driveLevel = scripted ? script.CurrentLevel : attentionLevel;

        float distractionMultiplier = GetDistractionMultiplier(CurrentProfile);
        float distractionIntensity = Mathf.Clamp01(driveLevel * distractionMultiplier);

        // Support: vignettatura piu' forte con attenzione bassa, nessuna notifica.
        // Standard e Challenge: notifiche, in numero proporzionale all'intensita'.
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

        // Aiuti: solo in Support (bersaglio piu' evidente con attenzione bassa);
        // in Challenge il mirino e' ridotto.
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

    // Attiva l'auto-adattamento (modalità Adattiva); il primo cambio arriva dopo minDwellSeconds.
    public void SetAutoAdapt(bool enabled)
    {
       autoAdaptProfile = enabled;
        if (enabled)
        {
            lastAutoSwitchTime = Time.time;
        }
    }

    // Isteresi a doppia soglia + tempo minimo di permanenza.
    // Si passa un solo profilo alla volta (Support <-> Standard <-> Challenge).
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
