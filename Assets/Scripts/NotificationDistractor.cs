using UnityEngine;
using UnityEngine.UI;

public class NotificationDistractor : MonoBehaviour
{
    [Header("Pool di notifiche(il numero visibile è deciso dalla policy)")]
    public int maxNotifications = 6;
    public Vector2 iconSize = new Vector2(64f,64f);
    [Range(0.02f,0.45f)] public float screenMargin = 0.08f;
    [Range(0f,0.5f)] public float centerExclusionRadius = 0.22f;

    public Color[] palette = new Color[]
    {
        new Color(1f,0.25f,0.2f),
        new Color(0.2f, 0.6f, 1f),
        new Color(1f, 0.85f, 0.15f),
        new Color(0.7f, 0.25f, 1f),
        new Color(0.2f, 0.9f, 0.5f),
        new Color(1f, 0.5f, 0.05f),
    };
    [Header("Frequenza di lampeggio (guidata da CurrentNotificationDistraction)")]
    public float minFlickerSpeed = 0.3f;
    public float maxFlickerSpeed = 3.5f;

    [Header("Riposizionamento periodico")]
    public float minRepositionInterval = 2.5f;
    public float maxRepositionInterval = 6f;

    [Header("Visore (Canvas World Space davanti agli occhi)")]
    [Tooltip("Distanza dagli occhi del pannello invisibile su cui compaiono le notifiche, in metri.")]
    public float vrDistance = 1.5f;
    [Tooltip("Ampiezza orizzontale (in gradi) dell'area in cui possono comparire le notifiche nel visore. Il Quest Pro vede circa 106 gradi: con 70 le notifiche restano dentro il campo visivo, verso i bordi.")]
    [Range(30f, 100f)] public float vrHorizontalFieldDegrees = 70f;

    // Un Canvas "Screen Space - Overlay" viene disegnato solo sullo schermo del monitor: il
    // visore non lo mostra. Per questo, quando il visore e' attivo, lo stesso Canvas viene
    // trasformato in World Space e agganciato alla camera (sempre davanti agli occhi).
    static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);
    Canvas canvas;
    bool canvasModeInitialized;
    bool canvasIsWorldSpace;

    Image[] icons;
    Text[] marks;
    float[] phaseOffsets;
    float[] nextRepositionTime;

    // Generatore casuale PROPRIO di questo distrattore (vedi InterferenceClock): in modalita'
    // Test riparte sempre dallo stesso seme, quindi le scelte "casuali" sono riproducibili.
    System.Random rng = new System.Random();

    void Start()
    {
        BuildPool();
        RestartSequence();
        InterferenceClock.OnRestart += RestartSequence;
    }

    // Inizio del test (o avvio): nuovo generatore dal seme; posizioni, sfasamenti e istanti
    // dei salti di posizione di tutte le icone ricalcolati.
    void RestartSequence()
    {
        rng = InterferenceClock.CreateRandom("Notifications");
        if (icons == null) return;
        for (int i = 0; i < icons.Length; i++)
        {
            if (icons[i] == null) continue;
            Vector2 anchor = RandomEdgePosition();
            RectTransform rect = icons[i].rectTransform;
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            phaseOffsets[i] = rng.Range(0f, Mathf.PI * 2f);
            nextRepositionTime[i] = InterferenceClock.Time + rng.Range(minRepositionInterval, maxRepositionInterval);
        }
    }

    // Nel visore il Canvas e' figlio della camera, non piu' di questo oggetto: va distrutto a mano.
    // Interruttore dell'operatore (DistractorControlPanel): disattivando il componente le
    // notifiche spariscono (il Canvas puo' stare sotto la camera, quindi va nascosto a mano).
    void OnEnable()
    {
        if (canvas != null) canvas.gameObject.SetActive(true);
    }

    void OnDisable()
    {
        if (canvas != null) canvas.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        InterferenceClock.OnRestart -= RestartSequence;
        if (canvas != null) Destroy(canvas.gameObject);
    }

    void BuildPool()
    {
        GameObject canvasGO = new GameObject("NotificationDistractorCanvas", typeof(RectTransform));
        canvasGO.transform.SetParent(transform, false);

        canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = ReferenceResolution;
        scaler.dynamicPixelsPerUnit = 2f; // testo "!" piu' nitido quando il Canvas e' in World Space

        icons = new Image[maxNotifications];
        marks = new Text[maxNotifications];
        phaseOffsets = new float[maxNotifications];
        nextRepositionTime = new float[maxNotifications];

        for (int i = 0; i < maxNotifications; i++)
        {
            GameObject iconGO = new GameObject($"NotificationIcon_{i}", typeof(RectTransform));
            iconGO.transform.SetParent(canvasGO.transform, false);
            RectTransform rect = iconGO.GetComponent<RectTransform>();
            Vector2 anchor = RandomEdgePosition();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = iconSize;

            Image icon = iconGO.AddComponent<Image>();
            Color baseColor = palette[i % palette.Length];
            icon.color = new Color(baseColor.r, baseColor.g, baseColor.b, 0f);

            GameObject textGO = new GameObject("Mark", typeof(RectTransform));
            textGO.transform.SetParent(iconGO.transform, false);
            RectTransform textRect = textGO.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.sizeDelta = Vector2.zero;
            Text mark = textGO.AddComponent<Text>();
            mark.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            mark.fontSize = 30;
            mark.fontStyle = FontStyle.Bold;
            mark.alignment = TextAnchor.MiddleCenter;
            mark.color = new Color(1f, 1f, 1f, 0f);
            mark.text = "!";

            icons[i] = icon;
            marks[i] = mark;
            // Sfasamento diverso per ogni icona, cosi' non lampeggiano tutte in sincrono.
            phaseOffsets[i] = rng.Range(0f, Mathf.PI * 2f);
            nextRepositionTime[i] = InterferenceClock.Time + rng.Range(minRepositionInterval, maxRepositionInterval);
        }
    }

    Vector2 RandomEdgePosition()
    {
        Vector2 pos;
        int attempts = 0;
        do
        {
            pos = new Vector2(
                rng.Range(screenMargin,1f-screenMargin),
                rng.Range(screenMargin,1f-screenMargin));
            attempts++;
         } while (Vector2.Distance(pos, new Vector2(0.5f, 0.5f)) < centerExclusionRadius && attempts < 20);
         
         return pos;
    }

    // Sceglie dove disegnare le notifiche: sul monitor (desktop) o davanti agli occhi (visore).
    // Controllato ad ogni frame perche' con Quest Link il visore puo' attivarsi un istante
    // dopo l'avvio della scena.
    void UpdateCanvasMode()
    {
        if (canvas == null) return;

        bool vr = UnityEngine.XR.XRSettings.isDeviceActive;
        if (canvasModeInitialized && vr == canvasIsWorldSpace) return;

        RectTransform canvasRect = (RectTransform)canvas.transform;

        if (vr)
        {
            Camera cam = Camera.main;
            if (cam == null) return; // camera non ancora pronta: si riprova al prossimo frame

            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = cam;
            canvasRect.SetParent(cam.transform, false);

            // Stesso layout in "pixel" del desktop (1920x1080), scalato in modo che la
            // larghezza copra vrHorizontalFieldDegrees alla distanza vrDistance. Le icone
            // usano ancore normalizzate (0..1), quindi finiscono nelle stesse posizioni
            // relative, bordi compresi.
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

    void Update()
    {
        UpdateCanvasMode();

        if (icons == null || ParameterDispatcher.Instance == null) return;

        int activeCount = Mathf.Clamp(ParameterDispatcher.Instance.CurrentNotificationCount, 0, icons.Length);
        float intensity = ParameterDispatcher.Instance.CurrentNotificationDistraction;

        for (int i = 0; i < icons.Length; i++)
        {
            if (icons[i] == null) continue;

            // Ogni tanto, indipendentemente dalle altre icone, questa salta in una nuova
            // posizione casuale (che sia visibile o meno in questo momento).
            if (InterferenceClock.Time >= nextRepositionTime[i])
            {
                Vector2 anchor = RandomEdgePosition();
                RectTransform rect = icons[i].rectTransform;
                rect.anchorMin = anchor;
                rect.anchorMax = anchor;
                nextRepositionTime[i] = InterferenceClock.Time + rng.Range(minRepositionInterval, maxRepositionInterval);
            }

            bool active = i < activeCount && intensity > 0.001f;
            if (!active)
            {
                SetAlpha(i, 0f);
                continue;
            }

            float flickerSpeed = Mathf.Lerp(minFlickerSpeed, maxFlickerSpeed, intensity);
            // Onda "a impulso" (non un semplice seno) cosi' ogni icona compare/scompare di
            // netto, come una notifica, invece di pulsare morbidamente come le luci periferiche.
            // Lo sfasamento per icona evita che lampeggino tutte insieme.
            float wave = Mathf.PingPong(InterferenceClock.Time * flickerSpeed + phaseOffsets[i], 1f);
            float alpha = wave > 0.5f ? intensity : 0f;
            SetAlpha(i, alpha);
        }
    }
    void SetAlpha(int index,float alpha)
    {
        Color c = icons[index].color;
        icons[index].color = new Color(c.r,c.g,c.b,alpha);
        if(marks[index] != null)
        {
            marks[index].color = new Color(1f,1f,1f,alpha);
        }
    }
}
