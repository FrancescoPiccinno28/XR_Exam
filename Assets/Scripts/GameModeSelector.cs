using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit.UI;

// Schermata iniziale dell'operatore (solo monitor): a sinistra i dati della sessione, inseriti
// solo al primo avvio e poi in sola lettura; a destra tipo di sfida e modalita', che avvia la sessione.


public class GameModeSelector : MonoBehaviour
{
    public static bool GameStarted{get; private set;}
    public static GameModeSelector Instance { get; private set; }

    GameObject menuCanvasGO;
    AttentionProfile pendingChallengeType= AttentionProfile.Standard; // sfida scelta, applicata all'avvio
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

    // true mentre l'operatore scrive in un campo: le scorciatoie da tastiera vanno ignorate.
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

    // Colori dell'interfaccia
    static readonly Color CardColor = new Color(0.13f, 0.14f, 0.17f, 1f);
    static readonly Color DividerColor = new Color(1f, 1f, 1f, 0.15f);
    static readonly Color AccentColor = new Color(0.55f, 0.75f, 1f);
    static readonly Color MutedTextColor = new Color(0.72f, 0.74f, 0.78f);
    static readonly Color ErrorColor = new Color(1f, 0.45f, 0.4f);

    static readonly Color SelectedColor = new Color(0.2f, 0.75f, 0.35f, 0.95f);
    static readonly Color UnselectedColor = new Color(0.3f, 0.3f, 0.3f, 0.85f);

    // Creato dopo il caricamento della scena.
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

    // Riapre la schermata per una nuova sessione (pulsante NUOVA SESSIONE): l'arco resta bloccato fino alla scelta.
    public static void ShowMenuAgain()
    {
        if (Instance == null) return;
        GameStarted = false;
        if (Instance.menuCanvasGO == null) Instance.BuildMenu();
    }
    // Costruisce la schermata: sfondo scuro e una scheda centrata a due colonne.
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
        overlayImage.color = new Color(0f,0f,0f,0.93f);

        // Scheda centrata larga 1140 px: resta lontana dal pannello dei distrattori a sinistra.
        GameObject card = new GameObject("MenuCard", typeof(RectTransform));
        card.transform.SetParent(menuCanvasGO.transform, false);
        RectTransform cardRect = card.GetComponent<RectTransform>();
        cardRect.anchorMin = cardRect.anchorMax = cardRect.pivot = new Vector2(0.5f, 0.5f);
        cardRect.sizeDelta = new Vector2(1140f, 800f);
        cardRect.anchoredPosition = Vector2.zero;
        card.AddComponent<Image>().color = CardColor;

        Text header = CreateLabel(cardRect, "Header", new Vector2(0f, 355f), new Vector2(1080f, 50f), 30,
            "Adaptive Focus Trainer  -  nuova sessione");
        header.fontStyle = FontStyle.Bold;
        Text subHeader = CreateLabel(cardRect, "SubHeader", new Vector2(0f, 318f), new Vector2(1080f, 26f), 16,
            "Schermata dell'operatore (non visibile nel visore)");
        subHeader.color = MutedTextColor;

        CreateRect(cardRect, "HeaderLine", new Vector2(0f, 295f), new Vector2(1080f, 2f), DividerColor);
        CreateRect(cardRect, "ColumnDivider", new Vector2(0f, -55f), new Vector2(2f, 650f), DividerColor);

        RectTransform left = CreateColumn(cardRect, "SessionColumn", -285f);
        RectTransform right = CreateColumn(cardRect, "ModeColumn", 285f);

        BuildSessionPanel(left);

        CreateSectionTitle(right, "2.  Tipo di sfida e modalita'");

        Text challengeLabel = CreateLabel(right, "ChallengeLabel", new Vector2(0f, 200f), new Vector2(480f, 26f), 17,
            "Tipo di sfida (in Test e Baseline lo decide il file della sequenza)");
        challengeLabel.color = MutedTextColor;

        supportButtonBg = CreateSmallToggleButton(right, "SupportButton", new Vector2(-165f, 150f),
            "Support", () => SelectChallengeType(AttentionProfile.Support));
        standardButtonBg = CreateSmallToggleButton(right, "StandardButton", new Vector2(0f, 150f),
            "Standard", () => SelectChallengeType(AttentionProfile.Standard));
        challengeButtonBg = CreateSmallToggleButton(right, "ChallengeButton", new Vector2(165f, 150f),
            "Challenge", () => SelectChallengeType(AttentionProfile.Challenge));
        UpdateChallengeButtonHighlight();

        CreateButton(right, "ManualButton", new Vector2(0f, 45f),
            "Modalita' Manuale\n(focus/carico cognitivo con gli slider)",
            () => StartGame(PlayerStateController.AttentionMode.Manual));

        CreateButton(right, "AdaptiveButton", new Vector2(0f, -50f),
            "Modalita' Adattiva\n(focus/carico cognitivo generati automaticamente)",
            () => StartGame(PlayerStateController.AttentionMode.Adaptive));

        CreateButton(right, "TestSequenceButton", new Vector2(0f, -145f),
            "Test (interferenza variabile)\n(attenzione dal server, distrattori da una sequenza riproducibile)",
            () => StartGame(PlayerStateController.AttentionMode.Test));

        CreateButton(right, "BaselineButton", new Vector2(0f, -240f),
            "Baseline (interferenza fissa)\n(attenzione dal server, distrattori e profilo costanti)",
            () => StartGame(PlayerStateController.AttentionMode.Baseline));

        Text startHint = CreateLabel(right, "StartHint", new Vector2(0f, -310f), new Vector2(480f, 26f), 15,
            "Premendo una modalita' la sessione inizia e partono i log.");
        startHint.color = MutedTextColor;

    }

    // ---------------- Dati della sessione ----------------

    // Colonna dei dati di sessione (coordinate relative al centro della colonna).
    void BuildSessionPanel(RectTransform column)
    {
        participantField = sessionIdField = shotsField = notesField = null;
        sessionErrorText = null;

        CreateSectionTitle(column, "1.  Dati della sessione");

        SessionManager session = SessionManager.Instance;
        SessionConfig config = session != null && session.Config != null ? session.Config : SessionConfig.Load();

        if (session != null && session.StartupConfigConfirmed)
        {
            // Sessioni successive della stessa esecuzione: solo riepilogo.
            string shots = config.HasShotLimit ? config.shotsPerSession.ToString(CultureInfo.InvariantCulture) : "nessun limite";
            CreateSummaryRow(column, 195f, "ID partecipante", config.participantId);
            CreateSummaryRow(column, 145f, "ID sessione", string.IsNullOrEmpty(config.sessionId) ? "automatico" : config.sessionId);
            CreateSummaryRow(column, 95f, "Tiri per sessione", shots);
            CreateSummaryRow(column, 45f, "Note", string.IsNullOrEmpty(config.notes) ? "-" : config.notes);

            Text hint = CreateLabel(column, "SessionHint", new Vector2(0f, -60f), new Vector2(460f, 70f), 16,
                "Impostati all'avvio dell'applicazione e validi per tutte le sessioni di questa " +
                "esecuzione. Per cambiarli chiudi e riavvia l'applicazione.");
            hint.color = MutedTextColor;
            return;
        }

        CreateFieldLabel(column, new Vector2(0f, 200f), "ID partecipante  (P seguito da un numero, es. P01)");
        participantField = CreateInputField(column, "ParticipantId", new Vector2(0f, 163f), 44f,
            config.participantId, "P01", InputField.ContentType.Standard, false, 12);
        // Mentre si scrive: solo "P" in prima posizione, poi solo cifre.
        participantField.onValidateInput = (text, index, c) =>
            index == 0 ? (c == 'P' || c == 'p' ? 'P' : '\0') : (char.IsDigit(c) ? c : '\0');

        CreateFieldLabel(column, new Vector2(0f, 112f), "ID sessione  (vuoto = numerazione automatica)");
        sessionIdField = CreateInputField(column, "SessionId", new Vector2(0f, 75f), 44f,
            config.sessionId, "automatico (Session1, Session2, ...)", InputField.ContentType.Standard, false, 40);

        CreateFieldLabel(column, new Vector2(0f, 24f), "Tiri per sessione  (0 o vuoto = nessun limite)");
        shotsField = CreateInputField(column, "ShotsPerSession", new Vector2(0f, -13f), 44f,
            config.HasShotLimit ? config.shotsPerSession.ToString(CultureInfo.InvariantCulture) : "",
            "nessun limite", InputField.ContentType.IntegerNumber, false, 5);

        CreateFieldLabel(column, new Vector2(0f, -64f), "Note  (facoltative)");
        notesField = CreateInputField(column, "Notes", new Vector2(0f, -135f), 110f,
            config.notes, "testo libero, copiato nel SessionInfo.json", InputField.ContentType.Standard, true, 500);

        Text info = CreateLabel(column, "SessionInfo", new Vector2(0f, -225f), new Vector2(460f, 44f), 15,
            "Salvati in SessionConfig.json quando scegli la modalita'. Valgono per tutte le " +
            "sessioni di questa esecuzione.");
        info.color = MutedTextColor;

        sessionErrorText = CreateLabel(column, "SessionError", new Vector2(0f, -285f), new Vector2(460f, 50f), 17, "");
        sessionErrorText.color = ErrorColor;
        sessionErrorText.fontStyle = FontStyle.Bold;
    }

    // ---------------- Elementi grafici di supporto ----------------

    // Contenitore di una colonna della scheda.
    RectTransform CreateColumn(RectTransform card, string name, float x)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(card, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(520f, 800f);
        rect.anchoredPosition = new Vector2(x, 0f);
        return rect;
    }

    // Titolo di sezione della colonna.
    void CreateSectionTitle(RectTransform column, string text)
    {
        Text title = CreateLabel(column, "SectionTitle", new Vector2(0f, 255f), new Vector2(440f, 34f), 22, text);
        title.fontStyle = FontStyle.Bold;
        title.alignment = TextAnchor.MiddleLeft;
        title.color = AccentColor;
    }

    // Riga "etichetta: valore" del riepilogo in sola lettura.
    void CreateSummaryRow(RectTransform column, float y, string label, string value)
    {
        Text l = CreateLabel(column, "SummaryLabel", new Vector2(-120f, y), new Vector2(220f, 40f), 18, label);
        l.alignment = TextAnchor.MiddleLeft;
        l.color = MutedTextColor;
        Text v = CreateLabel(column, "SummaryValue", new Vector2(110f, y), new Vector2(240f, 40f), 19, value);
        v.alignment = TextAnchor.MiddleLeft;
        v.fontStyle = FontStyle.Bold;
        v.horizontalOverflow = HorizontalWrapMode.Wrap;
        v.verticalOverflow = VerticalWrapMode.Truncate;
    }

    // Rettangolo pieno (linee di separazione).
    void CreateRect(Transform parent, string name, Vector2 anchoredPos, Vector2 size, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = size;
        Image image = go.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
    }

    // Valida i campi; se corretti li passa a SessionManager, che li salva su file.
    bool TryConfirmSessionData()
    {
        if (participantField == null) return true; // campi non mostrati: dati gia' confermati

        string participant = participantField.text.Trim();
        if (participant.Length == 0)
        {
            ShowSessionError("Inserisci l'ID del partecipante (es. P01).");
            return false;
        }
        if (!SessionConfig.IsValidParticipantId(participant))
        {
            ShowSessionError("ID partecipante non valido: deve essere P seguito da un numero (es. P01). " +
                             "La sessione non parte finche' non e' corretto.");
            return false;
        }
        participant = participant.ToUpperInvariant();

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

    // Messaggio di errore sotto i campi.
    void ShowSessionError(string message)
    {
        if (sessionErrorText != null) sessionErrorText.text = message;
    }

    // Etichetta sopra un campo.
    void CreateFieldLabel(Transform parent, Vector2 anchoredPos, string text)
    {
        Text label = CreateLabel(parent, "Label", anchoredPos, new Vector2(440f, 26f), 17, text);
        label.alignment = TextAnchor.MiddleLeft;
        label.color = new Color(0.9f, 0.9f, 0.92f);
    }

    // Campo di testo con segnaposto.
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
        rect.sizeDelta = new Vector2(440f, height);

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

    // Testo interno di un campo (valore o segnaposto).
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

    // Senza EventSystem la UI non riceve click e testo; XRUIInputModule gestisce mouse, tastiera e laser.
    static void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
    }

    // Sfida scelta con i pulsanti Support / Standard / Challenge.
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
    // Avvio della modalita' scelta: conferma dati, imposta profilo e modalita', avvia la sessione.
    void StartGame(PlayerStateController.AttentionMode mode)
    {
        // Al primo avvio i dati della sessione devono essere validi.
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

        // Da qui inizia la sessione e partono i log.
        if (SessionManager.Instance != null)
        {
            SessionManager.Instance.StartSession();
        }

        if (menuCanvasGO != null)
        {
            Destroy(menuCanvasGO);
        }
    }

    // Testo centrato in un rettangolo.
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

        // Pulsante grande di una modalita'.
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

    // Pulsante piccolo per la scelta della sfida.
    Image CreateSmallToggleButton(Transform parent, string name, Vector2 anchoredPos, string label, UnityAction onClick)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = new Vector2(150f, 50f);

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
