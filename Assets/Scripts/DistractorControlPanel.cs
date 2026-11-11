using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

// =====================================================================================
// DistractorControlPanel  -  scheda dell'operatore per scegliere i distrattori attivi
// =====================================================================================
// Pannello a sinistra dello schermo, con una spunta per ogni tipo di distrattore. Serve a chi
// sta al computer mentre un'altra persona indossa il visore: il pannello e' in "Screen Space -
// Overlay", quindi compare sul monitor (anche durante l'uso del visore, nella finestra Game) ma
// NON dentro il visore.
//
// Il pannello decide solo SE un distrattore e' acceso. Quanto e' forte e con che ritmo continua
// a deciderlo la policy (attentionLevel + profilo), come prima. Togliere la spunta:
//  - a un distrattore (luci, oggetti, notifiche, sfondo): ne disattiva il componente, che nel
//    suo OnDisable() spegne l'effetto;
//  - a sfocatura o vignettatura: spegne il relativo Volume in ParameterDispatcher.
//
// Viene creato da PlayerStateController (SetupDistractors), che gli passa i distrattori con Init().
// =====================================================================================
public class DistractorControlPanel : MonoBehaviour
{
    const float PanelWidth = 330f;
    const float Margin = 14f;
    const float RowHeight = 30f;

    PeripheralLightDistractor peripheralLights;
    MovingDistractorSpawner movingSpawner;
    NotificationDistractor notifications;
    BackdropColorDistractor backdropColor;
    TargetFadeDistractor targetFade;
    AudioDistractor audioDistractor;
    ScorePopupDistractor scorePopup;

    GameObject canvasGO;
    RectTransform panelRect;
    Font font;
    float cursorY;
    readonly List<Action> refreshers = new List<Action>();
    readonly List<Action<bool>> setters = new List<Action<bool>>();

    public void Init(PeripheralLightDistractor peripheralLights, MovingDistractorSpawner movingSpawner,
                     NotificationDistractor notifications, BackdropColorDistractor backdropColor,
                     TargetFadeDistractor targetFade, AudioDistractor audioDistractor,
                     ScorePopupDistractor scorePopup)
    {
        this.peripheralLights = peripheralLights;
        this.movingSpawner = movingSpawner;
        this.notifications = notifications;
        this.backdropColor = backdropColor;
        this.targetFade = targetFade;
        this.audioDistractor = audioDistractor;
        this.scorePopup = scorePopup;
    }

    void Start()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        EnsureEventSystem();
        BuildPanel();
    }

    void OnDestroy()
    {
        if (canvasGO != null) Destroy(canvasGO);
    }

    void Update()
    {
        // Le spunte riflettono sempre lo stato reale (anche se cambiato da Inspector o da codice).
        foreach (Action refresh in refreshers) refresh();

        // Dopo un click deseleziona il controllo: altrimenti la barra spaziatrice (che da desktop
        // tira) lo "premerebbe" di nuovo.
        EventSystem es = EventSystem.current;
        if (es != null && es.currentSelectedGameObject != null && canvasGO != null
            && es.currentSelectedGameObject.transform.IsChildOf(canvasGO.transform))
        {
            es.SetSelectedGameObject(null);
        }
    }

    // ---------------- Costruzione ----------------

    void BuildPanel()
    {
        canvasGO = new GameObject("DistractorControlCanvas", typeof(RectTransform));
        canvasGO.transform.SetParent(transform, false);

        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20; // sopra gli altri pannelli, sotto il menu iniziale (1000)

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        canvasGO.AddComponent<GraphicRaycaster>();

        GameObject panel = new GameObject("DistractorPanel", typeof(RectTransform));
        panel.transform.SetParent(canvasGO.transform, false);
        panelRect = panel.GetComponent<RectTransform>();
        // A sinistra, a meta' altezza: libero sia dal punteggio (in alto) sia dalla legenda (in basso).
        panelRect.anchorMin = panelRect.anchorMax = new Vector2(0f, 0.5f);
        panelRect.pivot = new Vector2(0f, 0.5f);
        panelRect.anchoredPosition = new Vector2(20f, 0f);

        Image background = panel.AddComponent<Image>();
        background.color = new Color(0.08f, 0.08f, 0.1f, 0.85f);

        cursorY = -Margin;
        AddText("DISTRATTORI ATTIVI", 20, FontStyle.Bold, Color.white, 26f);
        AddText("Pannello dell'operatore: non visibile nel visore", 14, FontStyle.Italic,
                new Color(0.75f, 0.75f, 0.8f), 20f);
        cursorY -= 6f;

        AddToggle("Sfocatura del bersaglio", "Blur",
            () => ParameterDispatcher.Instance == null || ParameterDispatcher.Instance.BlurEnabled,
            v => { if (ParameterDispatcher.Instance != null) ParameterDispatcher.Instance.BlurEnabled = v; });
        AddComponentToggle("Oggetti in movimento", "MovingObjects", movingSpawner);
        AddComponentToggle("Luci sui pali", "PillarLights", peripheralLights);
        AddComponentToggle("Notifiche lampeggianti", "Notifications", notifications);
        AddComponentToggle("Sfondo che cambia colore", "BackdropColor", backdropColor);
        AddComponentToggle("Bersaglio a tratti trasparente", "TargetFade", targetFade);
        AddComponentToggle("Suoni di disturbo", "Audio", audioDistractor);
        AddComponentToggle("Punteggio al centro (solo intensita' alta)", "ScorePopup", scorePopup);
        AddToggle("Vignettatura (aiuto, profilo Support)", "Vignette",
            () => ParameterDispatcher.Instance == null || ParameterDispatcher.Instance.VignetteEnabled,
            v => { if (ParameterDispatcher.Instance != null) ParameterDispatcher.Instance.VignetteEnabled = v; });

        cursorY -= 8f;
        AddButtons(("Tutti attivi", () => SetAll(true)), ("Nessuno", () => SetAll(false)));

        panelRect.sizeDelta = new Vector2(PanelWidth, -cursorY + Margin);
    }

    // code = nome breve usato nei log (Events.csv, colonna ActiveDistractors di Shots.csv).
    void AddComponentToggle(string label, string code, Behaviour distractor)
    {
        if (distractor == null) return; // distrattore non presente: nessuna riga
        AddToggle(label, code, () => distractor.enabled, v => distractor.enabled = v);
    }

    void SetAll(bool value)
    {
        foreach (Action<bool> set in setters) set(value);
    }

    // ---------------- Righe ----------------

    RectTransform NewRow(string name, float height)
    {
        GameObject row = new GameObject(name, typeof(RectTransform));
        row.transform.SetParent(panelRect, false);
        RectTransform rect = row.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(Margin, cursorY);
        rect.sizeDelta = new Vector2(PanelWidth - 2f * Margin, height);
        cursorY -= height + 4f;
        return rect;
    }

    void AddText(string content, int size, FontStyle style, Color color, float height)
    {
        RectTransform row = NewRow("Testo", height);
        Text text = row.gameObject.AddComponent<Text>();
        ConfigureText(text, content, size, color);
        text.fontStyle = style;
        text.alignment = TextAnchor.MiddleLeft;
    }

    void AddToggle(string label, string code, Func<bool> get, Action<bool> set)
    {
        RectTransform row = NewRow("Toggle " + label, RowHeight);

        GameObject toggleGO = DefaultControls.CreateToggle(new DefaultControls.Resources());
        toggleGO.transform.SetParent(row, false);
        RectTransform toggleRect = (RectTransform)toggleGO.transform;
        toggleRect.anchorMin = Vector2.zero;
        toggleRect.anchorMax = Vector2.one;
        toggleRect.offsetMin = Vector2.zero;
        toggleRect.offsetMax = Vector2.zero;

        RectTransform box = (RectTransform)toggleGO.transform.Find("Background");
        box.anchorMin = box.anchorMax = new Vector2(0f, 0.5f);
        box.pivot = new Vector2(0f, 0.5f);
        box.anchoredPosition = Vector2.zero;
        box.sizeDelta = new Vector2(22f, 22f);
        box.GetComponent<Image>().color = new Color(0.3f, 0.3f, 0.35f);

        RectTransform check = (RectTransform)box.Find("Checkmark");
        check.anchorMin = Vector2.zero;
        check.anchorMax = Vector2.one;
        check.anchoredPosition = Vector2.zero;
        check.sizeDelta = new Vector2(-6f, -6f);
        check.GetComponent<Image>().color = new Color(0.3f, 0.9f, 0.4f);

        Text labelText = toggleGO.transform.Find("Label").GetComponent<Text>();
        ConfigureText(labelText, label, 17, Color.white);
        labelText.alignment = TextAnchor.MiddleLeft;
        labelText.raycastTarget = true; // si puo' cliccare anche sulla scritta
        RectTransform labelRect = labelText.rectTransform;
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(32f, 0f);
        labelRect.offsetMax = Vector2.zero;

        Toggle toggle = toggleGO.GetComponent<Toggle>();
        toggle.navigation = new Navigation { mode = Navigation.Mode.None };
        toggle.SetIsOnWithoutNotify(get());
        toggle.onValueChanged.AddListener(v =>
        {
            set(v);
            Debug.Log($"[Distrattori] {label}: {(v ? "ATTIVO" : "spento")}");
            SessionManager.Log("DistractorToggled", $"distractor={code}; state={(v ? "on" : "off")}");
        });

        setters.Add(v => { if (get() != v) toggle.isOn = v; }); // passa da onValueChanged: applica e registra
        refreshers.Add(() =>
        {
            bool current = get();
            if (toggle.isOn != current) toggle.SetIsOnWithoutNotify(current);
        });
    }

    void AddButtons(params (string label, Action onClick)[] buttons)
    {
        RectTransform row = NewRow("Pulsanti", 32f);
        float spacing = 10f;
        float width = (PanelWidth - 2f * Margin - spacing * (buttons.Length - 1)) / buttons.Length;

        for (int i = 0; i < buttons.Length; i++)
        {
            GameObject buttonGO = DefaultControls.CreateButton(new DefaultControls.Resources());
            buttonGO.transform.SetParent(row, false);
            RectTransform rect = (RectTransform)buttonGO.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(i * (width + spacing), 0f);
            rect.sizeDelta = new Vector2(width, 32f);
            buttonGO.GetComponent<Image>().color = new Color(0.25f, 0.45f, 0.75f);

            Text text = buttonGO.GetComponentInChildren<Text>();
            ConfigureText(text, buttons[i].label, 16, Color.white);
            text.alignment = TextAnchor.MiddleCenter;

            Button button = buttonGO.GetComponent<Button>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            Action onClick = buttons[i].onClick;
            button.onClick.AddListener(() => onClick());
        }
    }

    // ---------------- Utility ----------------

    void ConfigureText(Text text, string content, int size, Color color)
    {
        text.font = font;
        text.text = content;
        text.fontSize = size;
        text.color = color;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
    }

    // La scena non ha un EventSystem: senza, la UI non riceve i click del mouse.
    // (Se esiste gia', ad esempio creato dal pannello di taratura della mira, si usa quello.)
    void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem (DistractorControlPanel)", typeof(EventSystem), typeof(XRUIInputModule));
    }
}
