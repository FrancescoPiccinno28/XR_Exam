using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

public class PlayerStateController : MonoBehaviour
{
    public static PlayerStateController Instance { get; private set; }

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
    public bool enablePerhiperalLights = true;

    public bool enableMovingDistractors = true;
    public bool enableNotificationDistractor = true;

    void SetupDistractors()
    {
        if (enablePerhiperalLights)
        {
            GameObject lightsGO = new GameObject("Peripheral Light Distractors");
            lightsGO.transform.SetParent(transform, false);
            lightsGO.AddComponent<PeripheralLightDistractor>();
        }

        if (enableMovingDistractors)
        {
            GameObject movingGO = new GameObject("Parhiperal Light Distractors");
            movingGO.transform.SetParent(transform,false);
            movingGO.AddComponent<MovingDistractorSpawner>();
        }
        if (enableNotificationDistractor)
        {
            GameObject notificationGO= new GameObject("Notification Distractor");
            notificationGO.transform.SetParent(transform, false);
            notificationGO.AddComponent<NotificationDistractor>();
        }
     
    }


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
        // Sincronizza subito il provider manuale con i valori di default degli slider.
        PushManualState();

        // NUOVO: finche' non esiste una vera selezione di modalita' (Step 11), il provider
        // attivo della policy e' sempre quello manuale.
        if (AdaptivePolicyManager.Instance != null)
        {
            AdaptivePolicyManager.Instance.SetActiveProvider(ManualUserStateProvider.Instance);
            // Specchio di sola visualizzazione dell'output della policy: usato da debug/
            // Inspector e, allo Step 15, da ShotLogger per registrare attentionLevel nel CSV.
            AdaptivePolicyManager.Instance.OnAdaptiveOutputUpdated += OnAdaptiveOutputUpdated;
        }
    }

    void OnAdaptiveOutputUpdated(AdaptiveOutput output)
    {
        attentionLevel = output.attentionLevel;
    }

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
    }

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

    void OnFocusChanged(float value) { focusLevel = value; PushManualState(); }
    void OnCognitiveLoadChanged(float value) { cognitiveLoad = value; PushManualState(); }
    void OnConfidenceChanged(float value) { confidence = value; PushManualState(); }

    void PushManualState()
    {
        if (ManualUserStateProvider.Instance != null)
        {
            ManualUserStateProvider.Instance.SetState(focusLevel, cognitiveLoad, confidence);
        }
    }
}
