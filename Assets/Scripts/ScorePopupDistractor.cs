using UnityEngine;
using UnityEngine.UI;

// =====================================================================================
// ScorePopupDistractor  -  il punteggio del colpo appare al centro della vista
// =====================================================================================
// Quando una freccia colpisce, al centro della vista compare il suo punteggio ("+8") in un
// colore casuale: la scritta si ingrandisce gradualmente e poi si dissolve.
//
// Come gli altri distrattori legge i comandi SOLO da ParameterDispatcher, ma si attiva solo nei
// gradi piu' alti: il popup compare se CurrentDistractionIntensity (attentionLevel x profilo)
// e' almeno minIntensityToShow (0.6 di default). In pratica:
//   Challenge (x1.6) -> da attentionLevel 0.375 in su;
//   Standard  (x1.0) -> da attentionLevel 0.6 in su;
//   Support   (x0.4) -> mai (al massimo arriva a 0.4).
//
// Sa quando c'e' un colpo grazie all'evento ScoreManager.OnShotScored.
//
// Visibile sia sul monitor sia nel visore: da desktop usa un Canvas Screen Space Overlay; con il
// visore attivo lo stesso Canvas diventa World Space, agganciato davanti agli occhi (un Canvas
// Overlay nel visore non si vedrebbe).
// =====================================================================================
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

    Canvas canvas;
    Text popupText;
    Outline popupOutline;
    ScoreManager subscribedTo;
    bool canvasModeInitialized;
    bool canvasIsWorldSpace;
    float elapsed = -1f; // < 0 = nessun popup in corso
    Color popupColor;

    // Generatore casuale PROPRIO di questo distrattore (vedi InterferenceClock): in modalita'
    // Test riparte sempre dallo stesso seme, quindi le scelte "casuali" sono riproducibili.
    System.Random rng = new System.Random();

    void Start()
    {
        BuildCanvas();
        RestartSequence();
        InterferenceClock.OnRestart += RestartSequence;
    }

    // Inizio del test (o avvio): nuovo generatore dal seme (i colori dei popup si ripetono
    // uguali, tiro dopo tiro).
    void RestartSequence()
    {
        rng = InterferenceClock.CreateRandom("ScorePopup");
    }

    void OnEnable()
    {
        TrySubscribe();
    }

    // Interruttore dell'operatore (DistractorControlPanel): disattivando il componente il popup in
    // corso sparisce e non ne compaiono altri.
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

    void TrySubscribe()
    {
        if (subscribedTo != null || ScoreManager.Instance == null) return;
        subscribedTo = ScoreManager.Instance;
        subscribedTo.OnShotScored += HandleShot;
    }

    void HandleShot(int score, bool hitTarget)
    {
        if (ParameterDispatcher.Instance == null || canvas == null) return;
        float intensity = ParameterDispatcher.Instance.CurrentDistractionIntensity;
        if (intensity < minIntensityToShow) return;

        // Colore casuale ma sempre vivace e leggibile (saturazione e luminosita' alte).
        popupColor = Color.HSVToRGB(rng.Value(), rng.Range(0.75f, 1f), 1f);
        popupText.text = "+" + score;
        elapsed = 0f;
        canvas.gameObject.SetActive(true);
    }

    void Update()
    {
        TrySubscribe(); // ScoreManager potrebbe essere pronto solo dopo questo componente
        UpdateCanvasMode();

        if (elapsed < 0f || popupText == null) return;

        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / duration);

        // Crescita graduale (rapida all'inizio, poi rallenta) per tutta la durata.
        float grow = 1f - (1f - t) * (1f - t);
        popupText.rectTransform.localScale = Vector3.one * Mathf.Lerp(startScale, endScale, grow);

        // Piena fino a holdFraction, poi si dissolve fino a sparire.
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
