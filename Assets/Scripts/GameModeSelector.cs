using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit.UI;

// Schermata iniziale sul MONITOR (Screen Space Overlay: nel visore non si vede), usata
// dall'operatore:
//   - a sinistra i DATI DELLA SESSIONE (ID partecipante, ID sessione, tiri, note): si
//     inseriscono solo al primo avvio dell'app, precompilati da SessionConfig.json e salvati li'
//     alla conferma; nelle sessioni successive della stessa esecuzione sono mostrati in sola
//     lettura (per cambiarli si riavvia l'app);
//   - a destra il tipo di sfida e la modalita': premendo una modalita' la sessione inizia.


public class GameModeSelector : MonoBehaviour
{
    public static bool GameStarted{get; private set;}
    public static GameModeSelector Instance { get; private set; }

    GameObject menuCanvasGO;
    AttentionProfile pendingChallengeType= AttentionProfile.Standard;
    Image supportButtonBg;
    Image standardButtonBg;
    Image challengeButtonBg;

    // Campi dei dati di sessione (solo al primo avvio).
    InputField participantField;
    InputField sessionIdField;
    InputField shotsField;
    InputField notesField;
    Text sessionErrorText;

    static Font UiFont => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

    // true mentre l'operatore sta scrivendo in un campo di testo: le scorciatoie da tastiera
    // (es. T del pannello di taratura) vanno ignorate.
    public static bool IsTypingInField
    {
        get
        {
            EventSystem es = EventSystem.current;
            if (es == null || es.currentSelectedGameObject == null) return false;
            InputField field = es.currentSelectedGameObject.GetComponent<InputField>();
            return field != null && field.isFocused;
        }
    }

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
        EnsureEventSystem();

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
        panelRect.anchoredPosition = new Vector2(250f, 0f); // a destra: a sinistra i dati di sessione

        BuildSessionPanel();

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

    // ---------------- Dati della sessione ----------------

    void BuildSessionPanel()
    {
        participantField = sessionIdField = shotsField = notesField = null;
        sessionErrorText = null;

        GameObject panel = new GameObject("SessionDataPanel", typeof(RectTransform));
        panel.transform.SetParent(menuCanvasGO.transform, false);
        RectTransform rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(460f, 620f);
        rect.anchoredPosition = new Vector2(-470f, -95f);
        panel.AddComponent<Image>().color = new Color(0.16f, 0.16f, 0.18f, 0.95f);

        CreateLabel(rect, "SessionTitle", new Vector2(0f, 270f), new Vector2(420f, 40f), 26, "Dati della sessione");

        SessionManager session = SessionManager.Instance;
        SessionConfig config = session != null && session.Config != null ? session.Config : SessionConfig.Load();

        if (session != null && session.StartupConfigConfirmed)
        {
            // Sessioni successive della stessa esecuzione: solo riepilogo.
            string shots = config.HasShotLimit ? config.shotsPerSession.ToString(CultureInfo.InvariantCulture) : "nessun limite";
            Text summary = CreateLabel(rect, "SessionSummary", new Vector2(0f, 40f), new Vector2(400f, 360f), 20,
                $"ID partecipante:  {config.participantId}\n\n" +
                $"ID sessione:  {(string.IsNullOrEmpty(config.sessionId) ? "automatico" : config.sessionId)}\n\n" +
                $"Tiri per sessione:  {shots}\n\n" +
                $"Note:  {(string.IsNullOrEmpty(config.notes) ? "-" : config.notes)}");
            summary.alignment = TextAnchor.UpperLeft;
            Text hint = CreateLabel(rect, "SessionHint", new Vector2(0f, -250f), new Vector2(420f, 70f), 16,
                "Impostati all'avvio dell'applicazione e validi per tutte le sessioni di questa esecuzione. " +
                "Per cambiarli chiudi e riavvia l'applicazione.");
            hint.color = new Color(0.8f, 0.8f, 0.8f);
            return;
        }

        CreateFieldLabel(rect, new Vector2(0f, 215f), "ID partecipante (obbligatorio)");
        participantField = CreateInputField(rect, "ParticipantId", new Vector2(0f, 178f), 44f,
            config.participantId, "es. P01", InputField.ContentType.Standard, false, 40);

        CreateFieldLabel(rect, new Vector2(0f, 125f), "ID sessione (vuoto = numerazione automatica)");
        sessionIdField = CreateInputField(rect, "SessionId", new Vector2(0f, 88f), 44f,
            config.sessionId, "automatico (Session1, Session2, ...)", InputField.ContentType.Standard, false, 40);

        CreateFieldLabel(rect, new Vector2(0f, 35f), "Tiri per sessione (0 o vuoto = nessun limite)");
        shotsField = CreateInputField(rect, "ShotsPerSession", new Vector2(0f, -2f), 44f,
            config.HasShotLimit ? config.shotsPerSession.ToString(CultureInfo.InvariantCulture) : "",
            "nessun limite", InputField.ContentType.IntegerNumber, false, 5);

        CreateFieldLabel(rect, new Vector2(0f, -55f), "Note (facoltative)");
        notesField = CreateInputField(rect, "Notes", new Vector2(0f, -125f), 110f,
            config.notes, "testo libero, copiato nel SessionInfo.json", InputField.ContentType.Standard, true, 500);

        Text info = CreateLabel(rect, "SessionInfo", new Vector2(0f, -220f), new Vector2(420f, 50f), 15,
            "Salvati in SessionConfig.json quando scegli la modalita'. Valgono per tutte le sessioni " +
            "di questa esecuzione.");
        info.color = new Color(0.8f, 0.8f, 0.8f);

        sessionErrorText = CreateLabel(rect, "SessionError", new Vector2(0f, -275f), new Vector2(420f, 50f), 17, "");
        sessionErrorText.color = new Color(1f, 0.45f, 0.4f);
    }

    // Legge i campi: se validi li passa a SessionManager (che li salva su file) e restituisce true.
    bool TryConfirmSessionData()
    {
        if (participantField == null) return true; // campi non mostrati: dati gia' confermati

        string participant = participantField.text.Trim();
        if (participant.Length == 0)
        {
            ShowSessionError("Inserisci l'ID del partecipante.");
            return false;
        }

        int shots = -1;
        string shotsText = shotsField.text.Trim();
        if (shotsText.Length > 0 && !int.TryParse(shotsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out shots))
        {
            ShowSessionError("Tiri per sessione: inserisci un numero intero (0 o vuoto = nessun limite).");
            return false;
        }

        SessionConfig config = new SessionConfig
        {
            participantId = participant,
            sessionId = sessionIdField.text.Trim(),
            shotsPerSession = shots,
            notes = notesField.text.Trim(),
        };

        if (SessionManager.Instance != null) SessionManager.Instance.ApplyStartupConfig(config);
        return true;
    }

    void ShowSessionError(string message)
    {
        if (sessionErrorText != null) sessionErrorText.text = message;
    }

    void CreateFieldLabel(Transform parent, Vector2 anchoredPos, string text)
    {
        Text label = CreateLabel(parent, "Label", anchoredPos, new Vector2(400f, 26f), 17, text);
        label.alignment = TextAnchor.MiddleLeft;
    }

    InputField CreateInputField(Transform parent, string name, Vector2 anchoredPos, float height, string value,
                                string placeholder, InputField.ContentType contentType, bool multiLine, int maxChars)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = new Vector2(400f, height);

        Image bg = go.AddComponent<Image>();
        bg.color = new Color(0.95f, 0.95f, 0.95f, 1f);

        InputField field = go.AddComponent<InputField>();
        field.targetGraphic = bg;

        Text text = CreateFieldText(go.transform, "Text", new Color(0.1f, 0.1f, 0.1f), FontStyle.Normal, multiLine);
        Text hint = CreateFieldText(go.transform, "Placeholder", new Color(0.1f, 0.1f, 0.1f, 0.45f), FontStyle.Italic, multiLine);
        hint.text = placeholder;

        field.textComponent = text;
        field.placeholder = hint;
        field.contentType = contentType;
        field.lineType = multiLine ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine;
        field.characterLimit = maxChars;
        field.text = value ?? "";
        return field;
    }

    Text CreateFieldText(Transform parent, string name, Color color, FontStyle style, bool multiLine)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(10f, 6f);
        rect.offsetMax = new Vector2(-10f, -6f);

        Text text = go.AddComponent<Text>();
        text.font = UiFont;
        text.fontSize = 19;
        text.fontStyle = style;
        text.color = color;
        text.supportRichText = false;
        text.alignment = multiLine ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
        text.horizontalOverflow = multiLine ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        return text;
    }

    // Senza EventSystem la UI non riceve ne' click ne' testo. XRUIInputModule gestisce mouse,
    // tastiera e laser dei controller (lo stesso che crea AimTuningPanel se manca).
    static void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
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
        // Primo avvio: i dati della sessione devono essere validi prima di iniziare.
        if (!TryConfirmSessionData()) return;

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
