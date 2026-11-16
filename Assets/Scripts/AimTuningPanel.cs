using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

// =====================================================================================
// AimTuningPanel  -  pannello di taratura TEMPORANEO (da rimuovere a taratura finita)
// =====================================================================================
// Un pannello nel mondo 3D, a sinistra davanti a chi tira, con slider e interruttori
// collegati DIRETTAMENTE ai campi di ArrowAimController e BowShooter: muovi uno slider e
// il prossimo tiro usa gia' il nuovo valore. Mostra anche il riepilogo dell'ultimo tiro
// (scarti in cm calcolati da AimDebugVisuals).
//
// Come si usa:
//   - VISORE:  punta il pannello col laser della mano SINISTRA e usa il grilletto
//              sinistro (il grilletto destro resta per tirare). Tasto X = mostra/nascondi.
//   - DESKTOP: mouse; tasto T = mostra/nascondi.
//   - "Stampa valori in Console": scrive i valori attuali, da ricopiare nell'Inspector
//     dopo il Play (le modifiche fatte in Play mode non vengono salvate da Unity).
//
// Per rimuoverlo a taratura finita: cancella questo file e la riga
// "gameObject.AddComponent<AimTuningPanel>()" in ArrowAimController.Start().
// =====================================================================================
public class AimTuningPanel : MonoBehaviour
{
    const float PanelWidth = 760f;
    const float Margin = 24f;
    const float WorldScale = 0.001f; // 1 unita' UI = 1 mm

    ArrowAimController aim;
    Font font;
    GameObject canvasGO;
    RectTransform panelRect;
    Text readoutText;
    InputAction toggleAction;
    float cursorY;
    readonly List<Action> refreshers = new List<Action>();

    void Start()
    {
        aim = GetComponent<ArrowAimController>();
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        EnsureEventSystem();
        BuildPanel();
        // Nascosto da subito se showTuningPanel e' false (evita un frame di pannello visibile).
        if (canvasGO != null) canvasGO.SetActive(aim != null && aim.showTuningPanel);

        toggleAction = new InputAction("ToggleAimTuningPanel", InputActionType.Button);
        toggleAction.AddBinding("<Keyboard>/t");
        toggleAction.AddBinding("<XRController>{LeftHand}/primaryButton");
        toggleAction.Enable();
    }

    void OnDestroy()
    {
        if (toggleAction != null)
        {
            toggleAction.Disable();
            toggleAction.Dispose();
        }
        if (canvasGO != null) Destroy(canvasGO);
    }

    void Update()
    {
        if (aim == null || canvasGO == null) return;

        if (toggleAction != null && toggleAction.WasPressedThisFrame() && !GameModeSelector.IsTypingInField)
        {
            aim.showTuningPanel = !aim.showTuningPanel;
        }

        if (canvasGO.activeSelf != aim.showTuningPanel) canvasGO.SetActive(aim.showTuningPanel);
        if (!canvasGO.activeSelf) return;

        foreach (Action refresh in refreshers) refresh();

        if (readoutText != null && AimDebugVisuals.Instance != null)
        {
            readoutText.text = AimDebugVisuals.Instance.LastShotSummary;
        }

        // Dopo un click su pulsanti/interruttori li deseleziona: altrimenti la barra
        // spaziatrice (che da desktop tira) li "premerebbe" di nuovo.
        EventSystem es = EventSystem.current;
        if (es != null && es.currentSelectedGameObject != null
            && es.currentSelectedGameObject.transform.IsChildOf(canvasGO.transform)
            && es.currentSelectedGameObject.GetComponent<Slider>() == null)
        {
            es.SetSelectedGameObject(null);
        }
    }

    // La scena non ha un EventSystem: senza, la UI non riceve click. XRUIInputModule gestisce
    // sia i laser dei controller sia il mouse.
    void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem (AimTuningPanel)", typeof(EventSystem), typeof(XRUIInputModule));
    }

    // ---------------- Costruzione ----------------

    void BuildPanel()
    {
        canvasGO = new GameObject("AimTuningPanel", typeof(RectTransform));
        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;
        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 4f; // testo nitido nonostante la scala piccola
        canvasGO.AddComponent<GraphicRaycaster>();             // mouse (desktop)
        canvasGO.AddComponent<TrackedDeviceGraphicRaycaster>(); // laser (visore)

        panelRect = canvasGO.GetComponent<RectTransform>();
        panelRect.localScale = Vector3.one * WorldScale;

        Image background = NewChild<Image>("Sfondo", canvasGO.transform);
        Stretch(background.rectTransform);
        background.color = new Color(0.05f, 0.05f, 0.08f, 0.88f);

        cursorY = -Margin;
        AddText("TARATURA MIRA", 34, FontStyle.Bold, Color.white, 44);
        AddText("Visore: laser e grilletto SINISTRO, tasto X nasconde.  Desktop: mouse, tasto T.", 20, FontStyle.Italic, new Color(0.75f, 0.75f, 0.8f), 30);

        readoutText = AddText("", 20, FontStyle.Normal, new Color(1f, 0.92f, 0.55f), 215);

        AddHeader("PUNTO DI SPARO (rispetto al controller destro)");
        AddSlider("Spostamento X, destra +", -0.3f, 0.3f, "0.000 m", () => aim.spawnOffsetX, v => aim.spawnOffsetX = v);
        AddSlider("Spostamento Y, su +", -0.3f, 0.3f, "0.000 m", () => aim.spawnOffsetY, v => aim.spawnOffsetY = v);
        AddSlider("Spostamento Z, avanti +", -0.3f, 0.5f, "0.000 m", () => aim.spawnOffsetZ, v => aim.spawnOffsetZ = v);

        AddHeader("MIRA");
        AddToggle("Segui il laser come e' disegnato (stabilizzato)", () => aim.useStabilizedLaser, v => aim.useStabilizedLaser = v);
        AddSlider("Correzione orizzontale, destra +", -10f, 10f, "0.0 gradi", () => aim.manualYawOffsetDeg, v => aim.manualYawOffsetDeg = v);
        AddSlider("Correzione verticale, su +", -10f, 10f, "0.0 gradi", () => aim.manualPitchOffsetDeg, v => aim.manualPitchOffsetDeg = v);
        AddToggle("Compensa la gravita' (tiro balistico, niente caduta)", () => aim.compensateGravity, v => aim.compensateGravity = v);

        AddHeader("FRECCIA");
        AddSlider("Gravita' (0 = nessuna, 1 = reale)", 0f, 1f, "0.00", () => aim.arrowGravityScale, v => aim.arrowGravityScale = v);
        if (aim.bowShooter != null)
        {
            BowShooter bow = aim.bowShooter;
            AddSlider("Velocita' minima (tiro breve)", 10f, 120f, "0 m/s", () => bow.minLaunchSpeed, v => bow.minLaunchSpeed = v);
            AddSlider("Velocita' massima (carica piena)", 10f, 120f, "0 m/s", () => bow.maxLaunchSpeed, v => bow.maxLaunchSpeed = v);
        }
        AddToggle("Ignora collisioni col corpo del giocatore", () => aim.ignorePlayerRigCollisions, v => aim.ignorePlayerRigCollisions = v);
        AddToggle("Freccia orientata lungo la traiettoria", () => aim.alignArrowToVelocity, v => aim.alignArrowToVelocity = v);
        AddToggle("Scia azzurra dietro la freccia", () => aim.showArrowTrail, v => aim.showArrowTrail = v);

        AddHeader("SEGNI SUL BERSAGLIO");
        AddToggle("Rosso: punto mirato", () => aim.showAimMarker, v => aim.showAimMarker = v);
        AddToggle("Blu: impatto previsto", () => aim.showPredictedImpactMarker, v => aim.showPredictedImpactMarker = v);
        AddToggle("Giallo: impatti reali", () => aim.showImpactMarkers, v => aim.showImpactMarkers = v);
        AddSlider("Dimensione segni", 0.01f, 0.2f, "0.00 m", () => aim.markerSize, v => aim.markerSize = v);

        AddButtons(
            ("Cancella segni", () => { if (AimDebugVisuals.Instance != null) AimDebugVisuals.Instance.ClearImpactMarkers(); }),
            ("Ripristina valori", () => aim.ResetTuningToDefaults()),
            ("Stampa valori in Console", () => Debug.Log(aim.DescribeTuning())));

        panelRect.sizeDelta = new Vector2(PanelWidth, -cursorY + Margin);
        PositionPanel();
    }

    // A sinistra davanti a chi tira (a ~30 gradi), rivolto verso di lui, lontano dalla linea di tiro.
    void PositionPanel()
    {
        Transform rig = aim.arrowSpawnPoint != null ? aim.arrowSpawnPoint.root : null;
        Vector3 origin = rig != null ? rig.position : Vector3.zero;

        Vector3 forward = Vector3.forward;
        if (aim.targetFace != null)
        {
            forward = aim.targetFace.position - origin;
            forward.y = 0f;
        }
        else if (rig != null)
        {
            forward = rig.forward;
            forward.y = 0f;
        }
        forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);

        Vector3 panelPosition = origin + forward * 1.6f - right * 0.9f + Vector3.up * 1.3f;
        Vector3 viewer = origin + Vector3.up * 1.5f;

        Vector3 facing = panelPosition - viewer; // un Canvas World Space si legge guardando lungo il suo +Z
        facing.y = 0f;
        canvasGO.transform.SetPositionAndRotation(panelPosition, Quaternion.LookRotation(facing.normalized, Vector3.up));
    }

    // ---------------- Righe del pannello ----------------

    RectTransform NewRow(string name, float height)
    {
        GameObject row = new GameObject(name, typeof(RectTransform));
        row.transform.SetParent(canvasGO.transform, false);
        RectTransform rect = row.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(Margin, cursorY);
        rect.sizeDelta = new Vector2(PanelWidth - 2f * Margin, height);
        cursorY -= height + 6f;
        return rect;
    }

    Text AddText(string content, int size, FontStyle style, Color color, float height)
    {
        RectTransform row = NewRow("Testo", height);
        Text text = row.gameObject.AddComponent<Text>();
        ConfigureText(text, content, size, color);
        text.fontStyle = style;
        text.alignment = TextAnchor.UpperLeft;
        return text;
    }

    void AddHeader(string title)
    {
        cursorY -= 8f;
        AddText(title, 24, FontStyle.Bold, new Color(0.45f, 0.8f, 1f), 30);
    }

    void AddSlider(string label, float min, float max, string format, Func<float> get, Action<float> set)
    {
        RectTransform row = NewRow("Slider " + label, 58f);

        Text labelText = NewChild<Text>("Etichetta", row);
        ConfigureText(labelText, "", 22, Color.white);
        RectTransform labelRect = labelText.rectTransform;
        labelRect.anchorMin = new Vector2(0f, 1f);
        labelRect.anchorMax = new Vector2(1f, 1f);
        labelRect.pivot = new Vector2(0f, 1f);
        labelRect.anchoredPosition = Vector2.zero;
        labelRect.sizeDelta = new Vector2(0f, 28f);

        GameObject sliderGO = DefaultControls.CreateSlider(new DefaultControls.Resources());
        sliderGO.transform.SetParent(row, false);
        RectTransform sliderRect = sliderGO.GetComponent<RectTransform>();
        sliderRect.anchorMin = new Vector2(0f, 0f);
        sliderRect.anchorMax = new Vector2(1f, 0f);
        sliderRect.pivot = new Vector2(0.5f, 0f);
        sliderRect.anchoredPosition = new Vector2(0f, 2f);
        sliderRect.sizeDelta = new Vector2(-20f, 24f);

        ColorChild(sliderGO.transform, "Background", new Color(0.3f, 0.3f, 0.35f));
        ColorChild(sliderGO.transform, "Fill Area/Fill", new Color(0.2f, 0.6f, 1f));
        ColorChild(sliderGO.transform, "Handle Slide Area/Handle", Color.white);
        Transform handle = sliderGO.transform.Find("Handle Slide Area/Handle");
        if (handle != null) ((RectTransform)handle).sizeDelta = new Vector2(26f, 0f);

        Slider slider = sliderGO.GetComponent<Slider>();
        slider.navigation = new Navigation { mode = Navigation.Mode.None };
        slider.minValue = min;
        slider.maxValue = max;
        slider.SetValueWithoutNotify(get());
        slider.onValueChanged.AddListener(v => set(v));

        refreshers.Add(() =>
        {
            float current = get();
            if (!Mathf.Approximately(slider.value, current)) slider.SetValueWithoutNotify(current);
            labelText.text = $"{label}:  {current.ToString(format)}";
        });
    }

    void AddToggle(string label, Func<bool> get, Action<bool> set)
    {
        RectTransform row = NewRow("Toggle " + label, 34f);

        GameObject toggleGO = DefaultControls.CreateToggle(new DefaultControls.Resources());
        toggleGO.transform.SetParent(row, false);
        Stretch((RectTransform)toggleGO.transform);

        RectTransform box = (RectTransform)toggleGO.transform.Find("Background");
        box.anchorMin = box.anchorMax = new Vector2(0f, 0.5f);
        box.pivot = new Vector2(0f, 0.5f);
        box.anchoredPosition = Vector2.zero;
        box.sizeDelta = new Vector2(28f, 28f);
        box.GetComponent<Image>().color = new Color(0.3f, 0.3f, 0.35f);

        RectTransform check = (RectTransform)box.Find("Checkmark");
        check.anchorMin = Vector2.zero;
        check.anchorMax = Vector2.one;
        check.sizeDelta = new Vector2(-8f, -8f);
        check.anchoredPosition = Vector2.zero;
        check.GetComponent<Image>().color = new Color(0.3f, 0.9f, 0.4f);

        Text labelText = toggleGO.transform.Find("Label").GetComponent<Text>();
        ConfigureText(labelText, label, 22, Color.white);
        labelText.alignment = TextAnchor.MiddleLeft;
        labelText.raycastTarget = true; // cliccando la scritta si cambia l'interruttore (piu' facile col laser)
        RectTransform labelRect = labelText.rectTransform;
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(40f, 0f);
        labelRect.offsetMax = Vector2.zero;

        Toggle toggle = toggleGO.GetComponent<Toggle>();
        toggle.navigation = new Navigation { mode = Navigation.Mode.None };
        toggle.SetIsOnWithoutNotify(get());
        toggle.onValueChanged.AddListener(v => set(v));

        refreshers.Add(() =>
        {
            bool current = get();
            if (toggle.isOn != current) toggle.SetIsOnWithoutNotify(current);
        });
    }

    void AddButtons(params (string label, Action onClick)[] buttons)
    {
        cursorY -= 10f;
        RectTransform row = NewRow("Pulsanti", 46f);
        float width = (PanelWidth - 2f * Margin - 12f * (buttons.Length - 1)) / buttons.Length;

        for (int i = 0; i < buttons.Length; i++)
        {
            GameObject buttonGO = DefaultControls.CreateButton(new DefaultControls.Resources());
            buttonGO.transform.SetParent(row, false);
            RectTransform rect = (RectTransform)buttonGO.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(i * (width + 12f), 0f);
            rect.sizeDelta = new Vector2(width, 46f);
            buttonGO.GetComponent<Image>().color = new Color(0.25f, 0.45f, 0.75f);

            Text text = buttonGO.GetComponentInChildren<Text>();
            ConfigureText(text, buttons[i].label, 20, Color.white);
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
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.raycastTarget = false;
    }

    static T NewChild<T>(string name, Transform parent) where T : Component
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.AddComponent<T>();
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    static void ColorChild(Transform root, string path, Color color)
    {
        Transform child = root.Find(path);
        if (child != null)
        {
            Image image = child.GetComponent<Image>();
            if (image != null) image.color = color;
        }
    }
}
