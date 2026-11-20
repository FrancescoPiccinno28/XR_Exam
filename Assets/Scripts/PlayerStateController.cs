using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

// Controllo della modalita' (Manuale, Adattiva, Test, Baseline) e interfaccia dell'operatore:
// slider dello stato, pulsanti Modalita' e Sfida. Crea anche distrattori, aiuti e sequenza di interferenza.
public class PlayerStateController : MonoBehaviour
{
    public static PlayerStateController Instance { get; private set; }

    public enum AttentionMode
    {
        Manual,     // stato dagli slider dell'operatore
        Adaptive,   // stato dal server, profilo auto-adattivo
        Test,       // interferenza variabile e riproducibile (interferenza_test_01.csv)
        Baseline    // interferenza e profilo costanti (baseline.csv): condizione non adattiva di riferimento
    }
    // Numero di attivazioni e tempo trascorso in ogni modalita', per il riepilogo dei log.
    public struct ModeUsageStats
    {
        public int manualActivations;
        public int adaptiveActivations;
        public int testActivations;
        public int baselineActivations;
        public float manualSeconds;
        public float adaptiveSeconds;
        public float testSeconds;
        public float baselineSeconds;
    }

    [Header("Modalità")]
    public AttentionMode currentMode = AttentionMode.Manual;

    AttentionMode?mirroredProvider; // modalita' di cui gli slider stanno mostrando i valori
    Text modeStatusText;
    Text challengeStatusText;
    [Header("Utilizzo modalita' (sola lettura)")]
    // Statistiche di utilizzo delle modalita'
    public int manualActivations;
    public int adaptiveActivations;
    public int testActivations;
    public int baselineActivations;
    public float manualTotalSeconds;
    public float adaptiveTotalSeconds;
    public float testTotalSeconds;
    public float baselineTotalSeconds;
    float modeSessionStartTime;
    bool modeTrackingActive;

    Slider focusSlider;
    Slider cognitiveLoadSlider;
    Slider confidenceSlider;

    [Header("Stato utente (input degli slider)")]
    [Range(0f, 1f)] public float focusLevel;
    [Range(0f, 1f)] public float cognitiveLoad;
    [Range(0f, 1f)] public float confidence = 1f;

    [Header("Livello di attenzione (specchio, calcolato da AdaptivePolicyManager)")]
    [Range(0f, 1f)] public float attentionLevel;

    public bool autoCreateUI = true;

    [Header("Distrattori (leggono i comandi da ParameterDispatcher)")]
    [Tooltip("Stato INIZIALE di ogni distrattore. Durante la partita l'operatore li accende e spegne dal pannello 'Distrattori attivi' a sinistra dello schermo.")]
    public bool enablePeripheralLights = true;
    public bool enableMovingDistractors = true;
    public bool enableNotificationDistractor = true;
    public bool enableBackdropColorDistractor = true;
    public bool enableTargetFadeDistractor = true;
    public bool enableAudioDistractor = true;
    public bool enableScorePopupDistractor = true;

    [Tooltip("Aiuti del profilo Support: bersaglio evidenziato, mirino, guida della traiettoria.")]
    public bool enableSupportAssist = true;

    PeripheralLightDistractor peripheralLights;
    MovingDistractorSpawner movingSpawner;
    NotificationDistractor notificationDistractor;
    BackdropColorDistractor backdropColorDistractor;
    TargetFadeDistractor targetFadeDistractor;
    AudioDistractor audioDistractor;
    ScorePopupDistractor scorePopupDistractor;

    // Crea sempre tutti i distrattori: le spunte enable... decidono solo se partono accesi.
    // L'operatore puo' poi accenderli e spegnerli dal pannello durante la sessione.
    void SetupDistractors()
    {
        // Sequenza di interferenza (Test e Baseline).
        if (GetComponent<InterferenceScript>() == null) gameObject.AddComponent<InterferenceScript>();

        peripheralLights = CreateDistractor<PeripheralLightDistractor>("Peripheral Light Distractors", enablePeripheralLights);
        movingSpawner = CreateDistractor<MovingDistractorSpawner>("Moving Distractor Spawner", enableMovingDistractors);
        notificationDistractor = CreateDistractor<NotificationDistractor>("Notification Distractor", enableNotificationDistractor);
        backdropColorDistractor = CreateDistractor<BackdropColorDistractor>("Backdrop Color Distractor", enableBackdropColorDistractor);
        targetFadeDistractor = CreateDistractor<TargetFadeDistractor>("Target Fade Distractor", enableTargetFadeDistractor);
        audioDistractor = CreateDistractor<AudioDistractor>("Audio Distractor", enableAudioDistractor);
        scorePopupDistractor = CreateDistractor<ScorePopupDistractor>("Score Popup Distractor", enableScorePopupDistractor);
        CreateDistractor<SupportAssistController>("Support Assist", enableSupportAssist); // aiuti, creati come i distrattori

        if (autoCreateUI)
        {
            DistractorControlPanel panel = gameObject.AddComponent<DistractorControlPanel>();
            panel.Init(peripheralLights, movingSpawner, notificationDistractor, backdropColorDistractor, targetFadeDistractor,
                       audioDistractor, scorePopupDistractor);
        }
    }

    // Crea un oggetto figlio con il componente T, acceso o spento.
    T CreateDistractor<T>(string objectName, bool startEnabled) where T : Behaviour
    {
        GameObject go = new GameObject(objectName);
        go.transform.SetParent(transform, false);
        T distractor = go.AddComponent<T>();
        distractor.enabled = startEnabled;
        return distractor;
    }


    // Interfaccia, distrattori e modalita' iniziale (Manuale).
    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        if (autoCreateUI)
        {
            BuildUI();
        }

        SetupDistractors();

        // Aggiorna il pulsante "Sfida" quando cambia il profilo.
        if (AdaptivePolicyManager.Instance != null)
        {
            AdaptivePolicyManager.Instance.OnProfileChanged += OnProfileChanged;
        }

        // Modalita' Manuale da subito, cosi' la policy ha uno stato coerente prima della scelta nel menu.
        SetMode(currentMode);

        if (AdaptivePolicyManager.Instance != null)
        {
            // Copia dell'output della policy, visibile nell'Inspector.
            AdaptivePolicyManager.Instance.OnAdaptiveOutputUpdated += OnAdaptiveOutputUpdated;
        }
    }
    // Cambia modalita': sorgente dello stato, auto-adattamento, sequenza di interferenza, slider e log.
    public void SetMode(AttentionMode mode)
    {
        AttentionMode previousMode = currentMode;
        float now = Time.time;
        // Chiude il conteggio del tempo della modalita' precedente
        if (modeTrackingActive)
        {
            float elapsed = now -modeSessionStartTime;
            switch (currentMode)
            {
                case AttentionMode.Manual: manualTotalSeconds += elapsed; break;
                case AttentionMode.Adaptive: adaptiveTotalSeconds += elapsed; break;
                case AttentionMode.Test: testTotalSeconds += elapsed; break;
                case AttentionMode.Baseline: baselineTotalSeconds += elapsed; break;
            }
        }
        modeTrackingActive = true;
        modeSessionStartTime = now;

        switch (mode)
        {
            case AttentionMode.Manual: manualActivations++; break;
            case AttentionMode.Adaptive: adaptiveActivations++; break;
            case AttentionMode.Test: testActivations++; break;
            case AttentionMode.Baseline: baselineActivations++; break;
        }

        currentMode = mode;


        bool slidersInteractable = (mode == AttentionMode.Manual || mode == AttentionMode.Adaptive);
        if(focusSlider != null) focusSlider.interactable = slidersInteractable;
        if(cognitiveLoadSlider != null) cognitiveLoadSlider.interactable = slidersInteractable;
        if(confidenceSlider != null) confidenceSlider.interactable = slidersInteractable;


        // Test e Baseline: avvia la sequenza (variabile o costante); fuori da queste la ferma.
        // Va fatto prima di SetActiveProvider, che ricalcola subito l'output.
        if (InterferenceScript.Instance != null)
        {
            if (mode == AttentionMode.Test) InterferenceScript.Instance.StartScript(false);
            else if (mode == AttentionMode.Baseline) InterferenceScript.Instance.StartScript(true);
            else InterferenceScript.Instance.StopScript();
        }

        if(AdaptivePolicyManager.Instance != null)
        {

            AdaptivePolicyManager.Instance.SetAutoAdapt(mode == AttentionMode.Adaptive);

            IUserStateProvider provider;
            switch (mode)
            {
                case AttentionMode.Manual: provider = ManualUserStateProvider.Instance ; break;
                // Test e Baseline: stato dal server, solo misurato; i distrattori seguono la sequenza.
                default: provider = AttentionDataReader.Instance; break;
            }
            AdaptivePolicyManager.Instance.SetActiveProvider(provider);
        }
        UnsubscribeDisplayMirror();
        
        if(mode == AttentionMode.Manual)
        {
            PushManualState();
        }else if(mode != AttentionMode.Manual && AttentionDataReader.Instance != null)
        {
            // Adattiva, Test e Baseline: gli slider mostrano i valori ricevuti dal server.
            AttentionDataReader.Instance.OnStateUpdated += OnAdaptiveStateUpdated;
            mirroredProvider = mode;
        }

        UpdateModeStatusText();
        UpdateChallengeStatusText();

        // Cambio di condizione nel log degli eventi.
        if (mode != previousMode)
        {
            string details = $"from={SessionManager.ConditionName(previousMode)}; to={SessionManager.ConditionName(mode)}";
            if ((mode == AttentionMode.Test || mode == AttentionMode.Baseline) && InterferenceScript.Instance != null && InterferenceScript.Instance.IsRunning)
            {
                details += $"; interferenceFile={InterferenceScript.Instance.FileName}; interferenceSeed={InterferenceScript.Instance.Seed}";
            }
            SessionManager.Log("ConditionChanged", details);
        }

        // Aggiorna il riepilogo dei log (statistiche delle modalita')
        if (ShotLogger.Instance != null)
        {
            ShotLogger.Instance.RefreshLog();
        }
    }
    

    
    // Smette di copiare negli slider i valori del server.
    void UnsubscribeDisplayMirror()
    {
        if (mirroredProvider.HasValue && mirroredProvider.Value != AttentionMode.Manual && AttentionDataReader.Instance != null)
        {
        AttentionDataReader.Instance.OnStateUpdated -= OnAdaptiveStateUpdated;
        }
        mirroredProvider = null;
    }

    // Statistiche correnti, compresa la modalita' in corso.
    public ModeUsageStats GetModeUsageStats()
    {
        ModeUsageStats stats = new ModeUsageStats
        {
            manualActivations = manualActivations,
            adaptiveActivations= adaptiveActivations,
            testActivations = testActivations,
            manualSeconds = manualTotalSeconds,
            adaptiveSeconds= adaptiveTotalSeconds,
            testSeconds = testTotalSeconds,
            baselineActivations = baselineActivations,
            baselineSeconds = baselineTotalSeconds,
        };
        if (modeTrackingActive)
        {
            float liveElapsed = Time.time -modeSessionStartTime;
            switch (currentMode)
            {
                case AttentionMode.Manual: stats.manualSeconds += liveElapsed; break;
                case AttentionMode.Adaptive: stats.adaptiveSeconds += liveElapsed; break;
                case AttentionMode.Test: stats.testSeconds += liveElapsed; break;
                case AttentionMode.Baseline: stats.baselineSeconds += liveElapsed; break;
            }
        }
        return stats;
    }

    // Pulsante Modalita': Manuale -> Adattiva -> Test -> Baseline -> Manuale.
    void ToggleMode()
    {
        AttentionMode next;
        switch (currentMode)
        {
            case AttentionMode.Manual: next = AttentionMode.Adaptive; break;
            case AttentionMode.Adaptive: next = AttentionMode.Test; break;
            case AttentionMode.Test: next = AttentionMode.Baseline; break;
            default: next = AttentionMode.Manual; break;
        }
        SetMode(next);
    }

    void UpdateModeStatusText()
    {
        if(modeStatusText == null) return;
        string modeName;
        switch (currentMode)
        {
            case AttentionMode.Manual: modeName = "Manuale"; break;
            case AttentionMode.Adaptive: modeName = "Adattiva"; break;
            case AttentionMode.Test: modeName = "Test (interferenza variabile)"; break;
            default: modeName = "Baseline (interferenza fissa)"; break;
            
        }
        modeStatusText.text = $"Modalita': {modeName}\n(clic per cambiare)";
    }


    // Valori dal server: aggiornano gli slider senza generare eventi.
    void OnAdaptiveStateUpdated(UserState state)
    {
        focusLevel = state.focus;
        cognitiveLoad= state.cognitiveLoad;
        confidence = state.confidence;
        if (focusSlider != null) focusSlider.SetValueWithoutNotify(focusLevel);
        if (cognitiveLoadSlider != null) cognitiveLoadSlider.SetValueWithoutNotify(cognitiveLoad);
        if (confidenceSlider != null) confidenceSlider.SetValueWithoutNotify(confidence);
    }
    void OnAdaptiveOutputUpdated(AdaptiveOutput output)
    {
        attentionLevel = output.attentionLevel;
    }
    
    // Pulsante Sfida: Support -> Standard -> Challenge -> Support.
    void ToggleChallengeType(){

        if (AdaptivePolicyManager.Instance == null) return;

        // In Test e Baseline il profilo lo decide il file: il pulsante non fa nulla.
        InterferenceScript script = InterferenceScript.Instance;
        if (script != null && script.IsRunning && script.HasScriptedProfile)
        {
            Debug.Log("[Sfida] In " + (script.IsBaseline ? "Baseline" : "Test") + " il profilo e' deciso dal file della sequenza.");
            return;
        }

        AttentionProfile current = AdaptivePolicyManager.Instance.CurrentProfile;
        AttentionProfile next;
        if (current == AttentionProfile.Support) next = AttentionProfile.Standard;
        else if (current == AttentionProfile.Standard) next = AttentionProfile.Challenge;
        else next = AttentionProfile.Support;

        AdaptivePolicyManager.Instance.SetProfile(next);

        // Aggiorna il riepilogo dei log dopo il cambio di sfida
        if (ShotLogger.Instance != null)
        {
            ShotLogger.Instance.RefreshLog();
        }
    }


    void OnProfileChanged(AttentionProfile profile)
        {
            UpdateChallengeStatusText();

        }

    void UpdateChallengeStatusText()
  {
        if (challengeStatusText == null || AdaptivePolicyManager.Instance == null) return;
        string suffix = (currentMode == AttentionMode.Adaptive)
            ? "(auto-adattamento attivo, clic per un cambio manuale temporaneo)"
            : (currentMode == AttentionMode.Baseline)
                ? "(Baseline: profilo e distrattori fissi, dal file baseline.csv)"
            : (currentMode == AttentionMode.Test && InterferenceScript.Instance != null && InterferenceScript.Instance.IsRunning)
                ? "(Test: profilo e distrattori seguono la sequenza riproducibile)"
                : "(clic per cambiare)";
        challengeStatusText.text = $"Sfida: {AdaptivePolicyManager.Instance.CurrentProfile}\n{suffix}";
    }

    // Canvas sul monitor: slider dello stato in alto, pulsanti Modalita' e Sfida in alto a destra.
    void BuildUI()
    {
        GameObject canvasGO = new GameObject("PlayerStateCanvas", typeof(RectTransform));
        canvasGO.transform.SetParent(transform, false);

        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        canvasGO.AddComponent<GraphicRaycaster>();

        GameObject panel = new GameObject("TopPanel", typeof(RectTransform));
        panel.transform.SetParent(canvasGO.transform, false);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 1f);
        panelRect.anchorMax = new Vector2(0.5f, 1f);
        panelRect.pivot = new Vector2(0.5f, 1f);
        panelRect.anchoredPosition = new Vector2(0f, -20f);
        panelRect.sizeDelta = new Vector2(460f, 150f);

        focusSlider = CreateLabeledSlider(panelRect, "FocusSlider", "Focus", new Vector2(0f, -5f), focusLevel, OnFocusChanged);
        cognitiveLoadSlider = CreateLabeledSlider(panelRect, "CognitiveLoadSlider", "Carico cognitivo", new Vector2(0f, -55f), cognitiveLoad, OnCognitiveLoadChanged);
        confidenceSlider = CreateLabeledSlider(panelRect, "ConfidenceSlider", "Confidenza", new Vector2(0f, -105f), confidence, OnConfidenceChanged);

        BuildModeTogglePanel(canvasGO.transform);
        BuildChallengeTogglePanel(canvasGO.transform);
    }

    void BuildModeTogglePanel(Transform canvasTransform)
    {
        GameObject modePanel= new GameObject("ModeTogglePanel", typeof(RectTransform));
        modePanel.transform.SetParent(canvasTransform, false);
        RectTransform modePanelRect = modePanel.GetComponent<RectTransform>();
        modePanelRect.anchorMin = new Vector2(1f, 1f);
        modePanelRect.anchorMax = new Vector2(1f, 1f);
        modePanelRect.pivot = new Vector2(1f, 1f);
        modePanelRect.anchoredPosition = new Vector2(-20f,
        -20f);
        modePanelRect.sizeDelta = new Vector2(300f, 70f);

        Image modeBg= modePanel.AddComponent<Image>();
        modeBg.color = new Color(0.15f, 0.15f, 0.15f, 0.85f);

        Button modeButton = modePanel.AddComponent<Button>();
        modeButton.targetGraphic = modeBg;
        modeButton.onClick.AddListener(ToggleMode);

        GameObject modeTextGO= new GameObject("Label", typeof(RectTransform));
        modeTextGO.transform.SetParent(modePanel.transform, false);
        RectTransform modeTextRect = modeTextGO.GetComponent<RectTransform>();
        modeTextRect.anchorMin = Vector2.zero;
        modeTextRect.anchorMax = Vector2.one;
        modeTextRect.sizeDelta = Vector2.zero;
        modeStatusText = modeTextGO.AddComponent<Text>();
        modeStatusText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        modeStatusText.fontSize = 16;
        modeStatusText.alignment = TextAnchor.MiddleCenter;
        modeStatusText.color = Color.white;

        UpdateModeStatusText();
    }

    void BuildChallengeTogglePanel(Transform canvasTransform)
    {
        GameObject challengePanel = new GameObject("ChallengeTogglePanel", typeof(RectTransform));
        challengePanel.transform.SetParent(canvasTransform, false);
        RectTransform challengePanelRect= challengePanel.GetComponent<RectTransform>();
        challengePanelRect.anchorMin = new Vector2(1f, 1f);
        challengePanelRect.anchorMax = new Vector2(1f, 1f);
        challengePanelRect.pivot = new Vector2(1f, 1f);
        challengePanelRect.anchoredPosition = new Vector2(-20f,
        -100f);
        challengePanelRect.sizeDelta = new Vector2(300f, 70f);

        Image challengeBg= challengePanel.AddComponent<Image>();
        challengeBg.color = new Color(0.15f, 0.15f, 0.15f, 0.85f);

        Button challengeButton= challengePanel.AddComponent<Button>();
        challengeButton.targetGraphic = challengeBg;
        challengeButton.onClick.AddListener(ToggleChallengeType);

        GameObject challengeTextGO= new GameObject("Label", typeof(RectTransform));
        challengeTextGO.transform.SetParent(challengePanel.transform, false);
        RectTransform challengeTextRect= challengeTextGO.GetComponent<RectTransform>();
        challengeTextRect.anchorMin = Vector2.zero;
        challengeTextRect.anchorMax = Vector2.one;
        challengeTextRect.sizeDelta = Vector2.zero;
        challengeStatusText= challengeTextGO.AddComponent<Text>();
        challengeStatusText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        challengeStatusText.fontSize = 16;
        challengeStatusText.alignment = TextAnchor.MiddleCenter;
        challengeStatusText.color = Color.white;
        
        UpdateChallengeStatusText();
    }
    // Slider con etichetta e valore.
    Slider CreateLabeledSlider(Transform parent, string name, string label, Vector2 anchoredPos, float initialValue, UnityAction<float> onChanged)
    {
        GameObject container = new GameObject(name, typeof(RectTransform));
        container.transform.SetParent(parent, false);

        RectTransform containerRect = container.GetComponent<RectTransform>();
        containerRect.anchorMin = new Vector2(0.5f, 1f);
        containerRect.anchorMax = new Vector2(0.5f, 1f);
        containerRect.pivot = new Vector2(0.5f, 1f);
        containerRect.anchoredPosition = anchoredPos;
        containerRect.sizeDelta = new Vector2(440f, 45f);

        GameObject labelGO = new GameObject("Label", typeof(RectTransform));
        labelGO.transform.SetParent(container.transform, false);
        RectTransform labelRect = labelGO.GetComponent<RectTransform>();
        labelRect.anchorMin = new Vector2(0f, 0.5f);
        labelRect.anchorMax = new Vector2(0f, 0.5f);
        labelRect.pivot = new Vector2(0f, 0.5f);
        labelRect.anchoredPosition = Vector2.zero;
        labelRect.sizeDelta = new Vector2(150f, 30f);

        Text labelText = labelGO.AddComponent<Text>();
        labelText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        labelText.fontSize = 18;
        labelText.alignment = TextAnchor.MiddleLeft;
        labelText.color = Color.white;
        labelText.text = label;

        Outline labelOutline = labelGO.AddComponent<Outline>();
        labelOutline.effectColor = new Color(0f, 0f, 0f, 0.8f);
        labelOutline.effectDistance = new Vector2(1.2f, -1.2f);

        GameObject sliderGO = new GameObject("Slider", typeof(RectTransform));
        sliderGO.transform.SetParent(container.transform, false);
        RectTransform sliderRect = sliderGO.GetComponent<RectTransform>();
        sliderRect.anchorMin = new Vector2(0f, 0.5f);
        sliderRect.anchorMax = new Vector2(0f, 0.5f);
        sliderRect.pivot = new Vector2(0f, 0.5f);
        sliderRect.anchoredPosition = new Vector2(160f, 0f);
        sliderRect.sizeDelta = new Vector2(260f, 20f);

        GameObject bgGO = new GameObject("Background", typeof(RectTransform));
        bgGO.transform.SetParent(sliderGO.transform, false);
        RectTransform bgRect = bgGO.GetComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.sizeDelta = Vector2.zero;
        Image bgImage = bgGO.AddComponent<Image>();
        bgImage.color = new Color(1f, 1f, 1f, 0.25f);

        GameObject fillAreaGO = new GameObject("Fill Area", typeof(RectTransform));
        fillAreaGO.transform.SetParent(sliderGO.transform, false);
        RectTransform fillAreaRect = fillAreaGO.GetComponent<RectTransform>();
        fillAreaRect.anchorMin = new Vector2(0f, 0.25f);
        fillAreaRect.anchorMax = new Vector2(1f, 0.75f);
        fillAreaRect.sizeDelta = new Vector2(-20f, 0f);
        fillAreaRect.anchoredPosition = Vector2.zero;

        GameObject fillGO = new GameObject("Fill", typeof(RectTransform));
        fillGO.transform.SetParent(fillAreaGO.transform, false);
        RectTransform fillRect = fillGO.GetComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = new Vector2(0f, 1f);
        fillRect.sizeDelta = Vector2.zero;
        Image fillImage = fillGO.AddComponent<Image>();
        fillImage.color = new Color(0.3f, 0.7f, 1f, 0.95f);

        GameObject handleAreaGO = new GameObject("Handle Slide Area", typeof(RectTransform));
        handleAreaGO.transform.SetParent(sliderGO.transform, false);
        RectTransform handleAreaRect = handleAreaGO.GetComponent<RectTransform>();
        handleAreaRect.anchorMin = Vector2.zero;
        handleAreaRect.anchorMax = Vector2.one;
        handleAreaRect.sizeDelta = new Vector2(-20f, 0f);
        handleAreaRect.anchoredPosition = Vector2.zero;

        GameObject handleGO = new GameObject("Handle", typeof(RectTransform));
        handleGO.transform.SetParent(handleAreaGO.transform, false);
        RectTransform handleRect = handleGO.GetComponent<RectTransform>();
        handleRect.sizeDelta = new Vector2(20f, 28f);
        Image handleImage = handleGO.AddComponent<Image>();
        handleImage.color = Color.white;

        Slider slider = sliderGO.AddComponent<Slider>();
        slider.targetGraphic = handleImage;
        slider.fillRect = fillRect;
        slider.handleRect = handleRect;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.value = initialValue;
        slider.onValueChanged.AddListener(onChanged);

        return slider;
    }

    void OnFocusChanged(float value) { focusLevel = value; PushManualState(); MarkOperatorEdit(); }
    void OnCognitiveLoadChanged(float value) { cognitiveLoad = value; PushManualState(); MarkOperatorEdit(); }
    void OnConfidenceChanged(float value) { confidence = value; PushManualState(); MarkOperatorEdit(); }

    // ---------------- Log delle azioni dell'operatore sugli slider ----------------
    // Un trascinamento produce molti valori: nel log si scrive un solo evento quando l'operatore si ferma
    // per operatorEditSettleSeconds (Adattiva -> OperatorOverride, Manuale -> ManualStateSet).
    [Header("Log degli eventi")]
    [Tooltip("Secondi di pausa dopo l'ultimo movimento di uno slider prima di registrare l'evento.")]
    public float operatorEditSettleSeconds = 0.6f;

    bool operatorEditPending;
    float lastOperatorEditTime;

    // Segna una modifica in corso (non in Test e Baseline, dove gli slider sono bloccati).
    void MarkOperatorEdit()
    {
        if (currentMode == AttentionMode.Test || currentMode == AttentionMode.Baseline) return; // solo visualizzazione
        operatorEditPending = true;
        lastOperatorEditTime = Time.unscaledTime;
    }

    // Scrive l'evento quando lo slider e' fermo da abbastanza tempo.
    void Update()
    {
        if (operatorEditPending && Time.unscaledTime - lastOperatorEditTime >= operatorEditSettleSeconds)
        {
            operatorEditPending = false;
            string type = currentMode == AttentionMode.Adaptive ? "OperatorOverride" : "ManualStateSet";
            SessionManager.Log(type, $"focus={CsvUtil.F(focusLevel)}; cognitiveLoad={CsvUtil.F(cognitiveLoad)}; confidence={CsvUtil.F(confidence)}");
        }
    }

    // ---------------- Stato dei distrattori (per i log) ----------------

    // Distrattori accesi, separati da "|" (es. "Blur|MovingObjects|Audio"); "None" se nessuno.
    public string GetActiveDistractors()
    {
        System.Collections.Generic.List<string> list = new System.Collections.Generic.List<string>();
        ParameterDispatcher d = ParameterDispatcher.Instance;
        if (d != null && d.BlurEnabled) list.Add("Blur");
        if (movingSpawner != null && movingSpawner.enabled) list.Add("MovingObjects");
        if (peripheralLights != null && peripheralLights.enabled) list.Add("PillarLights");
        if (notificationDistractor != null && notificationDistractor.enabled) list.Add("Notifications");
        if (backdropColorDistractor != null && backdropColorDistractor.enabled) list.Add("BackdropColor");
        if (targetFadeDistractor != null && targetFadeDistractor.enabled) list.Add("TargetFade");
        if (audioDistractor != null && audioDistractor.enabled) list.Add("Audio");
        if (scorePopupDistractor != null && scorePopupDistractor.enabled) list.Add("ScorePopup");
        if (d != null && d.VignetteEnabled) list.Add("Vignette");
        return list.Count > 0 ? string.Join("|", list) : "None";
    }

    // Opacita' attuale del bersaglio (1 = solido).
    public float CurrentTargetOpacity =>
        targetFadeDistractor != null && targetFadeDistractor.enabled ? targetFadeDistractor.CurrentOpacity : 1f;

    // Invia i valori degli slider alla sorgente della modalita' corrente.
    void PushManualState()
    {
        if (currentMode == AttentionMode.Adaptive)
        {
            // Adattiva: forzatura dei valori, comunicata anche al client.
            if (AttentionDataReader.Instance != null)
            {
                AttentionDataReader.Instance.ForceOverride(focusLevel, cognitiveLoad, confidence);
            }
        }
        else if (ManualUserStateProvider.Instance != null)
        {
            ManualUserStateProvider.Instance.SetState(focusLevel, cognitiveLoad, confidence);
        }
    }
}
