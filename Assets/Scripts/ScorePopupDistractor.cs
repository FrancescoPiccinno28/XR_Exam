using UnityEngine;
using UnityEngine.UI;

// Distrattore: dopo ogni tiro il punteggio ("+8") compare al centro della vista, si ingrandisce e svanisce.
// Si attiva solo con intensita' >= minIntensityToShow (di fatto in Standard e Challenge con attenzione alta).
// Canvas Overlay sul monitor, World Space davanti agli occhi nel visore.
public class ScorePopupDistractor : MonoBehaviour
{
    [Header("Quando compare")]
    [Tooltip("Intensita' minima (attentionLevel x profilo) perche' il popup compaia.")]
    [Range(0f, 1f)] public float minIntensityToShow = 0.6f;

    [Header("Animazione")]
    [Tooltip("Durata totale: crescita + dissolvenza (secondi).")]
    public float duration = 1.4f;
    public float startScale = 0.5f;
    public float endScale = 1.8f;
    [Tooltip("Frazione della durata in cui la scritta resta piena, prima di iniziare a dissolversi.")]
    [Range(0f, 1f)] public float holdFraction = 0.35f;
    public int fontSize = 120;

    [Header("Visore")]
    [Tooltip("Distanza dagli occhi della scritta nel visore (metri).")]
    public float vrDistance = 2f;
    [Tooltip("Ampiezza orizzontale (gradi) del 'foglio' su cui viene disegnata la scritta nel visore.")]
    public float vrHorizontalFieldDegrees = 60f;

    static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);

    // Stato del popup e del canvas
    Canvas canvas;
    Text popupText;
    Outline popupOutline;
    ScoreManager subscribedTo;
    bool canvasModeInitialized;
    bool canvasIsWorldSpace;   // true = modalita' visore
    float elapsed = -1f; // < 0 = nessun popup in corso
    Color popupColor;

    // Generatore proprio del distrattore: con il seme di InterferenceClock le scelte sono riproducibili.
    System.Random rng = new System.Random();

    // Crea il canvas e si registra per i riavvii della sequenza.
    void Start()
    {
        BuildCanvas();
        RestartSequence();
        InterferenceClock.OnRestart += RestartSequence;
    }

    // Inizio del test: nuovo generatore dal seme (stessi colori, tiro dopo tiro).
    void RestartSequence()
    {
        rng = InterferenceClock.CreateRandom("ScorePopup");
    }

    void OnEnable()
    {
        TrySubscribe();
    }

    // Spento dal pannello dell'operatore: il popup sparisce e non ne compaiono altri.
    void OnDisable()
    {
        if (subscribedTo != null)
        {
            subscribedTo.OnShotScored -= HandleShot;
            subscribedTo = null;
        }
        elapsed = -1f;
        if (canvas != null) canvas.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        InterferenceClock.OnRestart -= RestartSequence;
        if (canvas != null) Destroy(canvas.gameObject);
    }

    // Si iscrive all'evento dei tiri di ScoreManager.
    void TrySubscribe()
    {
        if (subscribedTo != null || ScoreManager.Instance == null) return;
        subscribedTo = ScoreManager.Instance;
        subscribedTo.OnShotScored += HandleShot;
    }

    // Tiro registrato: avvia un popup se l'intensita' lo prevede.
    void HandleShot(int score, bool hitTarget)
    {
        if (ParameterDispatcher.Instance == null || canvas == null) return;
        float intensity = ParameterDispatcher.Instance.CurrentDistractionIntensity;
        if (intensity < minIntensityToShow) return;

        // Colore casuale ma vivace e leggibile.
        popupColor = Color.HSVToRGB(rng.Value(), rng.Range(0.75f, 1f), 1f);
        popupText.text = "+" + score;
        elapsed = 0f;
        canvas.gameObject.SetActive(true);
    }

    // Anima il popup in corso: dimensione e trasparenza.
    void Update()
    {
        TrySubscribe(); // ScoreManager potrebbe essere pronto solo dopo questo componente
        UpdateCanvasMode();

        if (elapsed < 0f || popupText == null) return;

        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / duration);

        // Crescita rapida all'inizio, poi piu' lenta.
        float grow = 1f - (1f - t) * (1f - t);
        popupText.rectTransform.localScale = Vector3.one * Mathf.Lerp(startScale, endScale, grow);

        // Pieno fino a holdFraction, poi si dissolve.
        float alpha = t < holdFraction ? 1f : 1f - Mathf.InverseLerp(holdFraction, 1f, t);
        Color c = popupColor;
        c.a = alpha;
        popupText.color = c;
        popupOutline.effectColor = new Color(0f, 0f, 0f, 0.7f * alpha);

        if (t >= 1f)
        {
            elapsed = -1f;
            canvas.gameObject.SetActive(false);
        }
    }

    // ---------------- Costruzione e modalita' desktop/visore ----------------

    // Canvas con il testo del popup, nascosto finche' non serve.
    void BuildCanvas()
    {
        GameObject canvasGO = new GameObject("ScorePopupCanvas", typeof(RectTransform));
        canvasGO.transform.SetParent(transform, false);

        canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = ReferenceResolution;
        scaler.dynamicPixelsPerUnit = 2f; // testo nitido anche in World Space

        GameObject textGO = new GameObject("ScorePopupText", typeof(RectTransform));
        textGO.transform.SetParent(canvasGO.transform, false);
        RectTransform rect = textGO.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(600f, 220f);

        popupText = textGO.AddComponent<Text>();
        popupText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        popupText.fontSize = fontSize;
        popupText.fontStyle = FontStyle.Bold;
        popupText.alignment = TextAnchor.MiddleCenter;
        popupText.horizontalOverflow = HorizontalWrapMode.Overflow;
        popupText.verticalOverflow = VerticalWrapMode.Overflow;
        popupText.raycastTarget = false;

        popupOutline = textGO.AddComponent<Outline>();
        popupOutline.effectDistance = new Vector2(3f, -3f);

        canvasGO.SetActive(false); // compare solo durante un popup
    }

    // Passa tra Overlay (monitor) e World Space davanti alla camera (visore).
    void UpdateCanvasMode()
    {
        if (canvas == null) return;

        bool vr = UnityEngine.XR.XRSettings.isDeviceActive;
        if (canvasModeInitialized && vr == canvasIsWorldSpace) return;

        RectTransform canvasRect = (RectTransform)canvas.transform;
        if (vr)
        {
            Camera cam = Camera.main;
            if (cam == null) return; // si riprova al prossimo frame

            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = cam;
            canvasRect.SetParent(cam.transform, false);
            float width = 2f * vrDistance * Mathf.Tan(vrHorizontalFieldDegrees * 0.5f * Mathf.Deg2Rad);
            canvasRect.sizeDelta = ReferenceResolution;
            canvasRect.localScale = Vector3.one * (width / ReferenceResolution.x);
            canvasRect.localPosition = new Vector3(0f, 0f, vrDistance);
            canvasRect.localRotation = Quaternion.identity;
        }
        else
        {
            canvasRect.SetParent(transform, false);
            canvasRect.localScale = Vector3.one;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        }

        canvasIsWorldSpace = vr;
        canvasModeInitialized = true;
    }
}
