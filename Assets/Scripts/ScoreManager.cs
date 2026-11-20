using UnityEngine;
using UnityEngine.UI;

// Punteggio dei tiri: aggiorna l'interfaccia e passa ogni tiro allo ShotLogger.
public class ScoreManager : MonoBehaviour
{
    public static ScoreManager Instance { get; private set; }

    // Ad ogni tiro registrato: punteggio del colpo e se ha preso il bersaglio (usato da ScorePopupDistractor).
    public event System.Action<int, bool> OnShotScored;

    public Text lastShotText;
    public Text totalScoreText;
    public Text controlsLegendText;

    [Tooltip("Se i campi sopra non sono assegnati, crea automaticamente un Canvas con punteggio e legenda dei tasti.")]
    public bool autoCreateUI = true;

    [TextArea]
    public string controlsLegend = "SPAZIO: tieni premuto per caricare il tiro\nrilascia per scoccare la freccia";

    private int totalScore;
    public int TotalScore => totalScore;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        if (autoCreateUI && (lastShotText == null || totalScoreText == null || controlsLegendText == null))
        {
            BuildUI();
        }

        EnsureShotLogger();
    }

    // Crea lo ShotLogger come figlio, se non c'e' gia'.
    void EnsureShotLogger()
    {
        if (GetComponentInChildren<ShotLogger>() == null)
        {
            GameObject loggerGO = new GameObject("ShotLogger");
            loggerGO.transform.SetParent(transform, false);
            loggerGO.AddComponent<ShotLogger>();
        }
    }

    // Canvas sul monitor: punteggio totale e ultimo tiro in alto a sinistra, legenda in basso.
    void BuildUI()
    {
        GameObject canvasGO = new GameObject("ScoreCanvas", typeof(RectTransform));
        canvasGO.transform.SetParent(transform, false);

        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        canvasGO.AddComponent<GraphicRaycaster>();

        totalScoreText = CreateLabel(canvasGO.transform, "TotalScoreText",
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(20f, -20f), new Vector2(420f, 50f), TextAnchor.UpperLeft, 32,
            "Punteggio totale: 0");

        lastShotText = CreateLabel(canvasGO.transform, "LastShotText",
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(20f, -120f), new Vector2(420f, 50f), TextAnchor.UpperLeft, 24, // sotto le due righe punteggio/tiri
            "");

        // Legenda in basso a sinistra, a 20 px dai bordi.
        controlsLegendText = CreateLabel(canvasGO.transform, "ControlsLegendText",
            new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
            new Vector2(20f, 20f), new Vector2(440f, 90f), TextAnchor.LowerLeft, 22,
            controlsLegend);
    }

    // Crea un testo ancorato sul canvas.
    Text CreateLabel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
        Vector2 anchoredPos, Vector2 size, TextAnchor alignment, int fontSize, string initialText)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = size;

        Text text = go.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = Color.white;
        text.text = initialText;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;

        Outline outline = go.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);

        return text;
    }

    // Chiamato da ArrowController all'impatto (o al tiro perso): aggiorna i testi e registra il tiro.
    public void RegisterHit(int score, bool hitTarget, float distanceFromCenter, float localX, float localY, float prepTime,
                            float aimStabilityCm = -1f)
    {
        totalScore += score;

        if (lastShotText != null)
        {
            lastShotText.text = score switch
            {
                10 => "CENTRO PERFETTO! 10 punti!",
                0 => "Fuori bersaglio",
                _ => $"Ultimo tiro: {score} punti"
            };
        }

        if (totalScoreText != null)
        {
            totalScoreText.text = $"Punteggio totale: {totalScore}";
        }

        Debug.Log($"[Archery] Colpo: {score} punti (totale {totalScore})");

        // Registra il tiro nei log
        if (ShotLogger.Instance != null)
        {
            ShotLogger.Instance.RegisterShot(score, hitTarget, distanceFromCenter, localX, localY, prepTime, aimStabilityCm);
        }

        OnShotScored?.Invoke(score, hitTarget);
        UpdateShotCounterText();
    }

    // "Punteggio totale: X" e, se la sessione ha un numero di tiri prefissato, "Tiri: n/N".
    public void UpdateShotCounterText()
    {
        if (totalScoreText == null) return;
        string text = $"Punteggio totale: {totalScore}";
        SessionManager session = SessionManager.Instance;
        if (session != null && session.HasShotLimit)
        {
            text += $"\nTiri: {session.ShotsLogged}/{session.ShotLimit}";
        }
        totalScoreText.text = text;
    }

    // Nuova sessione (SessionManager.PrepareNewSession): punteggio e testi azzerati.
    public void ResetScore()
    {
        totalScore = 0;
        if (lastShotText != null) lastShotText.text = "";
        UpdateShotCounterText();
    }
}
