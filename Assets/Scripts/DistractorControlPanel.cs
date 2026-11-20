using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

// Pannello dell'operatore (solo monitor) con una spunta per ogni distrattore.
// Decide solo se un distrattore e' acceso: l'intensita' resta alla policy.
// Spegnere un distrattore ne disattiva il componente; sfocatura e vignettatura spengono il Volume.
// Creato da PlayerStateController, che gli passa i distrattori con Init().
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
    readonly List<Action> refreshers = new List<Action>();     // aggiornano le spunte dallo stato reale
    readonly List<Action<bool>> setters = new List<Action<bool>>(); // usati da "Tutti attivi" / "Nessuno"

    // Riceve i distrattori creati da PlayerStateController.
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
        // Le spunte riflettono lo stato reale dei distrattori.
        foreach (Action refresh in refreshers) refresh();

        // Dopo un click deseleziona il controllo, altrimenti SPAZIO (tiro da desktop) lo ripremerebbe.
        EventSystem es = EventSystem.current;
        if (es != null && es.currentSelectedGameObject != null && canvasGO != null
            && es.currentSelectedGameObject.transform.IsChildOf(canvasGO.transform))
        {
            es.SetSelectedGameObject(null);
        }
    }

    // ---------------- Costruzione ----------------

    // Canvas Overlay con titolo, una riga per distrattore e i pulsanti finali.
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
        // A sinistra, a meta' altezza, lontano da punteggio e legenda.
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

    // Riga per un distrattore-componente. code = nome usato nei log.
    void AddComponentToggle(string label, string code, Behaviour distractor)
    {
        if (distractor == null) return; // distrattore non presente: nessuna riga
        AddToggle(label, code, () => distractor.enabled, v => distractor.enabled = v);
    }

    // Accende o spegne tutti i distrattori.
    void SetAll(bool value)
    {
        foreach (Action<bool> set in setters) set(value);
    }

    // ---------------- Righe ----------------

    // Nuova riga sotto la precedente.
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

    // Riga con spunta: ogni cambio viene applicato e registrato in Events.csv.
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

    // Pulsanti affiancati sulla stessa riga.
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

    // Senza EventSystem la UI non riceve i click (se esiste gia' si usa quello).
    void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem (DistractorControlPanel)", typeof(EventSystem), typeof(XRUIInputModule));
    }
}
