using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;


public class GameModeSelector : MonoBehaviour
{
    public static bool GameStarted{get; private set;}
    public static GameModeSelector Instance { get; private set; }

    GameObject menuCanvasGO;
    AttentionProfile pendingChallengeType= AttentionProfile.Standard;
    Image supportButtonBg;
    Image standardButtonBg;
    Image challengeButtonBg;

    static readonly Color SelectedColor = new Color(0.2f, 0.75f, 0.35f, 0.95f);
    static readonly Color UnselectedColor = new Color(0.3f, 0.3f, 0.3f, 0.85f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
    GameObject go= new GameObject("GameModeSelector");
    go.AddComponent<GameModeSelector>();
    }

    void Awake()
    {
        Instance = this;
        GameStarted = false;
        BuildMenu();
    }

    // Riapre la schermata iniziale per una nuova sessione (pulsante "NUOVA SESSIONE" a fine
    // sessione): l'arco resta bloccato finche' non si sceglie di nuovo la modalita'.
    public static void ShowMenuAgain()
    {
        if (Instance == null) return;
        GameStarted = false;
        if (Instance.menuCanvasGO == null) Instance.BuildMenu();
    }
    void BuildMenu()
    {
        menuCanvasGO = new GameObject("GameModeSelectorCanvas", typeof(RectTransform));
        Canvas canvas = menuCanvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;

        CanvasScaler scaler = menuCanvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        menuCanvasGO.AddComponent<GraphicRaycaster>();

        GameObject overlay= new GameObject("Overlay", typeof(RectTransform));
        overlay.transform.SetParent(menuCanvasGO.transform, false);
        RectTransform overlayRect= overlay.GetComponent<RectTransform>();
        overlayRect.anchorMin = Vector2.zero;
        overlayRect.anchorMax = Vector2.one;
        overlayRect.sizeDelta = Vector2.zero;
        Image overlayImage= overlay.AddComponent<Image>();
        overlayImage.color = new Color(0f,0f,0f,0.85f);

        GameObject panel= new GameObject("Panel", typeof(RectTransform));
        panel.transform.SetParent(menuCanvasGO.transform, false);
        RectTransform panelRect= panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(600f, 580f);

        CreateLabel(panelRect, "Title", new Vector2(0f, 190f), new Vector2(560f, 60f), 30,
            "Scegli la modalita' di test");

        CreateLabel(panelRect, "ChallengeLabel", new Vector2(0f, 120f), new Vector2(560f, 30f), 18,
            "Tipo di sfida (in Test e Baseline lo decide il file della sequenza)");


        supportButtonBg = CreateSmallToggleButton(panelRect, "SupportButton", new Vector2(-190f, 65f),
            "Support", () => SelectChallengeType(AttentionProfile.Support));
        standardButtonBg = CreateSmallToggleButton(panelRect, "StandardButton", new Vector2(0f, 65f),
            "Standard", () => SelectChallengeType(AttentionProfile.Standard));
        challengeButtonBg = CreateSmallToggleButton(panelRect, "ChallengeButton", new Vector2(190f, 65f),
            "Challenge", () => SelectChallengeType(AttentionProfile.Challenge));
        UpdateChallengeButtonHighlight();

        CreateButton(panelRect, "ManualButton", new Vector2(0f, -40f),
            "Modalita' Manuale\n(focus/carico cognitivo con gli slider)",
            () => StartGame(PlayerStateController.AttentionMode.Manual));

        CreateButton(panelRect, "AdaptiveButton", new Vector2(0f, -150f),
            "Modalita' Adattiva\n(focus/carico cognitivo generati automaticamente)",
            () => StartGame(PlayerStateController.AttentionMode.Adaptive));

        CreateButton(panelRect, "TestSequenceButton", new Vector2(0f, -260f),
            "Test (interferenza variabile)\n(attenzione dal server, distrattori da una sequenza riproducibile)",
            () => StartGame(PlayerStateController.AttentionMode.Test));

        CreateButton(panelRect, "BaselineButton", new Vector2(0f, -370f),
            "Baseline (interferenza fissa)\n(attenzione dal server, distrattori e profilo costanti)",
            () => StartGame(PlayerStateController.AttentionMode.Baseline));

    }

    void SelectChallengeType(AttentionProfile profile)
    {
        pendingChallengeType = profile;
        UpdateChallengeButtonHighlight();
    }
    void UpdateChallengeButtonHighlight()
    {
        if (supportButtonBg != null) supportButtonBg.color = (pendingChallengeType == AttentionProfile.Support) ? SelectedColor : UnselectedColor;
        if (standardButtonBg != null) standardButtonBg.color = (pendingChallengeType == AttentionProfile.Standard) ? SelectedColor : UnselectedColor;
        if (challengeButtonBg != null) challengeButtonBg.color = (pendingChallengeType == AttentionProfile.Challenge) ? SelectedColor : UnselectedColor;
    }
    void StartGame(PlayerStateController.AttentionMode mode)
    {
         if (AdaptivePolicyManager.Instance != null)
        {
            AdaptivePolicyManager.Instance.SetProfile(pendingChallengeType);
        }

        if (PlayerStateController.Instance != null)
        {
            PlayerStateController.Instance.SetMode(mode);
        }

        GameStarted = true;

        // La sessione (e i suoi file di log) inizia qui, con condizione e profilo gia' impostati.
        if (SessionManager.Instance != null)
        {
            SessionManager.Instance.StartSession();
        }

        if (menuCanvasGO != null)
        {
            Destroy(menuCanvasGO);
        }
    }

    Text CreateLabel(Transform parent, string name, Vector2 anchoredPos, Vector2 size, int fontSize, string text)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = size;

        Text label = go.AddComponent<Text>();
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = fontSize;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.text = text;
        return label;
    }

        Button CreateButton(Transform parent, string name, Vector2 anchoredPos, string label, UnityAction onClick)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = new Vector2(460f, 80f);

        Image bg = go.AddComponent<Image>();
        bg.color = new Color(0.2f, 0.45f, 0.85f, 0.95f);

        Button button = go.AddComponent<Button>();
        button.targetGraphic = bg;
        button.onClick.AddListener(onClick);

        GameObject textGO = new GameObject("Label", typeof(RectTransform));
        textGO.transform.SetParent(go.transform, false);
        RectTransform textRect = textGO.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.sizeDelta = Vector2.zero;
        Text text = textGO.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 20;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.text = label;

        return button;
    }

    Image CreateSmallToggleButton(Transform parent, string name, Vector2 anchoredPos, string label, UnityAction onClick)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = new Vector2(170f, 55f);

        Image bg = go.AddComponent<Image>();
        bg.color = UnselectedColor;

        Button button = go.AddComponent<Button>();
        button.targetGraphic = bg;
        button.onClick.AddListener(onClick);

        GameObject textGO = new GameObject("Label", typeof(RectTransform));
        textGO.transform.SetParent(go.transform, false);
        RectTransform textRect = textGO.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.sizeDelta = Vector2.zero;
        Text text = textGO.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 18;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.text = label;

        return bg;
    }

}
