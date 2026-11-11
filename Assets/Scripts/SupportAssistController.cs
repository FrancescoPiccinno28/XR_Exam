using UnityEngine;
using UnityEngine.Rendering;

// =====================================================================================
// SupportAssistController  -  gli AIUTI del profilo Support (STAGE 4, XR Output)
// =====================================================================================
// Traccia: "Support = maggiore guida", "Challenge = minore assistenza". Qui vengono applicati
// tre parametri di assistenza, tutti decisi dalla policy (AdaptivePolicyManager) e letti SOLO
// da ParameterDispatcher, come per i distrattori:
//
//   1) BERSAGLIO PIU' VISIBILE  (CurrentTargetSaliency, 0..1)
//      Contorno dorato pulsante attorno al bersaglio, alone morbido e anello sul centro.
//      Attivo solo in Support; piu' l'attenzione e' bassa, piu' e' evidente.
//
//   2) MIRINO CHE AIUTA  (CurrentReticleScale)
//      Anello con 4 tacche nel punto in cui punti (laser nel visore, mouse da desktop).
//      Grande in Support, normale in Standard, piccolo in Challenge. In Support cambia anche
//      colore in base a dove arriverebbe la freccia se la rilasci adesso:
//      verde = 8-10 punti, giallo = 5-7, rosso = 1-4 o fuori bersaglio.
//
//   3) AIUTO VISIVO PER LA DIREZIONE  (CurrentTrajectoryGuide, 0..1)
//      Solo in Support: la traiettoria prevista della freccia (con gravita' e carica
//      attuale), un cerchio azzurro dove arrivera' e una freccia sul bersaglio che indica
//      in che direzione correggere per arrivare al centro.
//
// Tutti i segni sul bersaglio sono PIATTI e appoggiati sulla sua superficie: nel visore
// appaiono nello stesso punto a entrambi gli occhi (vedi AimDebugVisuals). Nessun oggetto ha
// collider: frecce, laser e punteggio non cambiano.
// I cambi di profilo sono graduali (dissolvenza di circa mezzo secondo).
// Creato da PlayerStateController (interruttore enableSupportAssist).
// =====================================================================================
public class SupportAssistController : MonoBehaviour
{
    [Header("Riferimenti (se vuoti vengono trovati da soli)")]
    public Transform targetFace;

    [Header("1) Bersaglio piu' visibile")]
    public bool enableTargetHighlight = true;
    public Color highlightColor = new Color(1f, 0.82f, 0.2f);
    [Tooltip("Luminosita' del contorno (>1 = bagliore, se il Bloom e' attivo).")]
    public float highlightGlow = 2.5f;
    [Tooltip("Spessore del contorno, in metri.")]
    public float highlightWidth = 0.05f;
    [Tooltip("Spessore dell'alone esterno, in metri.")]
    public float haloWidth = 0.22f;
    [Tooltip("Distanza del contorno dal bordo del bersaglio, in metri.")]
    public float highlightMargin = 0.04f;
    [Tooltip("Pulsazioni al secondo.")]
    public float pulseFrequency = 0.8f;
    [Tooltip("Anello luminoso anche attorno al centro (zona da 10 punti).")]
    public bool highlightBullseye = true;

    [Header("2) Mirino")]
    public bool enableAimReticle = true;
    [Tooltip("Raggio del mirino a dimensione normale (profilo Standard), in metri.")]
    public float baseReticleRadius = 0.07f;
    public float reticleLineWidth = 0.012f;
    public Color reticleNeutralColor = new Color(1f, 1f, 1f, 0.9f);
    public Color reticleGoodColor = new Color(0.2f, 1f, 0.35f, 0.95f);
    public Color reticleMediumColor = new Color(1f, 0.85f, 0.15f, 0.95f);
    public Color reticlePoorColor = new Color(1f, 0.25f, 0.2f, 0.95f);

    [Header("3) Guida della direzione")]
    public bool enableTrajectoryGuide = true;
    public Color guideColor = new Color(0.25f, 0.85f, 1f, 0.75f);
    public float trajectoryWidth = 0.012f;
    [Tooltip("La traiettoria non viene disegnata nei primi metri (eviterebbe di coprire la vista vicino al controller).")]
    public float hideFirstMeters = 1.5f;
    [Range(8, 80)] public int trajectorySegments = 40;
    [Tooltip("Raggio del cerchio sul punto d'impatto previsto, in metri.")]
    public float impactMarkerRadius = 0.05f;
    [Tooltip("La freccia di correzione compare solo se l'impatto previsto dista dal centro piu' di cosi' (metri).")]
    public float minCorrectionDistance = 0.04f;
    public float correctionArrowWidth = 0.035f;

    [Header("Strumenti di taratura")]
    [Tooltip("All'avvio spegne i dischi rosso/blu di AimDebugVisuals: mostrerebbero la previsione in TUTTI i profili, annullando la differenza tra Support e gli altri. Si possono riaccendere dal pannello di taratura.")]
    public bool hideDebugAimMarkersOnStart = true;

    [Header("Transizioni")]
    [Tooltip("Velocita' delle dissolvenze tra profili (unita' al secondo).")]
    public float fadeSpeed = 2f;

    [Header("Stato (sola lettura)")]
    [SerializeField] float saliency;
    [SerializeField] float reticleScale = 1f;
    [SerializeField] float guide;
    [SerializeField] int predictedScore;

    const int CircleSegments = 64;
    const float TargetLocalRadius = 0.5f; // il bersaglio e' un quad 1x1: raggio 0.5 in coordinate locali (come in ArrowController)

    ArrowAimController aim;

    LineRenderer highlightRing, haloRing, bullseyeRing;
    LineRenderer reticleRing;
    readonly LineRenderer[] reticleTicks = new LineRenderer[4];
    LineRenderer trajectoryLine, impactRing, correctionArrow;

    void Start()
    {
        aim = ArrowAimController.Instance != null ? ArrowAimController.Instance : FindAnyObjectByType<ArrowAimController>();

        if (targetFace == null && aim != null) targetFace = aim.targetFace;
        if (targetFace == null)
        {
            GameObject face = GameObject.FindWithTag("TargetFace");
            if (face != null) targetFace = face.transform;
        }

        if (hideDebugAimMarkersOnStart && aim != null)
        {
            aim.showAimMarker = false;
            aim.showPredictedImpactMarker = false;
        }

        // L'ordine di disegno (renderQueue) evita sfarfallii tra segni sovrapposti:
        // alone < contorno < traiettoria < cerchio d'impatto < mirino.
        haloRing = CreateLine("Highlight_Alone", true, true, 0);
        highlightRing = CreateLine("Highlight_Contorno", true, true, 1);
        bullseyeRing = CreateLine("Highlight_Centro", true, true, 1);
        correctionArrow = CreateLine("Guida_FrecciaCorrezione", false, true, 2);
        trajectoryLine = CreateLine("Guida_Traiettoria", false, false, 2);
        impactRing = CreateLine("Guida_ImpattoPrevisto", true, true, 3);
        reticleRing = CreateLine("Mirino_Anello", true, true, 4);
        for (int i = 0; i < reticleTicks.Length; i++)
        {
            reticleTicks[i] = CreateLine("Mirino_Tacca_" + i, false, true, 4);
        }

        // Smussa i valori iniziali per evitare una dissolvenza all'avvio.
        if (ParameterDispatcher.Instance != null)
        {
            saliency = ParameterDispatcher.Instance.CurrentTargetSaliency;
            reticleScale = ParameterDispatcher.Instance.CurrentReticleScale;
            guide = ParameterDispatcher.Instance.CurrentTrajectoryGuide;
        }
    }

    void OnDisable()
    {
        HideAll();
    }

    void OnDestroy()
    {
        foreach (LineRenderer lr in AllLines())
        {
            if (lr == null) continue;
            if (lr.sharedMaterial != null) Destroy(lr.sharedMaterial);
        }
    }

    // LateUpdate: ArrowAimController (Update) ha gia' calcolato punto mirato e impatto previsto.
    void LateUpdate()
    {
        if (aim == null || targetFace == null || !aim.HasTargetPlane)
        {
            HideAll();
            return;
        }

        ParameterDispatcher d = ParameterDispatcher.Instance;
        float targetSaliency = d != null ? d.CurrentTargetSaliency : 0f;
        float targetReticleScale = d != null ? d.CurrentReticleScale : 1f;
        float targetGuide = d != null ? d.CurrentTrajectoryGuide : 0f;

        float step = fadeSpeed * Time.deltaTime;
        saliency = Mathf.MoveTowards(saliency, targetSaliency, step);
        reticleScale = Mathf.MoveTowards(reticleScale, targetReticleScale, step * 2f);
        guide = Mathf.MoveTowards(guide, targetGuide, step);

        Vector3 n = aim.TargetPlaneNormal;                       // verso chi tira
        Vector3 center = ProjectOnTargetPlane(targetFace.position);
        Vector3 right = Vector3.ProjectOnPlane(targetFace.right, n).normalized;
        Vector3 up = Vector3.ProjectOnPlane(targetFace.up, n).normalized;
        float radiusX = TargetLocalRadius * targetFace.lossyScale.x;
        float radiusY = TargetLocalRadius * targetFace.lossyScale.y;
        float targetRadius = Mathf.Min(radiusX, radiusY);

        predictedScore = aim.HasPredictedImpact ? ScoreAt(aim.PredictedImpact) : 0;

        UpdateTargetHighlight(center, right, up, n, radiusX, radiusY);
        UpdateReticle(right, up, n);
        UpdateTrajectoryGuide(center, right, up, n, targetRadius);
    }

    // ---------------- 1) Bersaglio piu' visibile ----------------

    void UpdateTargetHighlight(Vector3 center, Vector3 right, Vector3 up, Vector3 n, float radiusX, float radiusY)
    {
        bool show = enableTargetHighlight && saliency > 0.01f;
        SetVisible(haloRing, show);
        SetVisible(highlightRing, show);
        SetVisible(bullseyeRing, show && highlightBullseye);
        if (!show) return;

        // Pulsazione morbida tra 0.55 e 1.
        float pulse = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(Time.time * pulseFrequency * 2f * Mathf.PI));

        Color core = highlightColor * highlightGlow;
        core.a = Mathf.Clamp01(saliency * (0.5f + 0.5f * pulse));
        DrawEllipse(highlightRing, center + n * 0.008f, right, up, n,
                    radiusX + highlightMargin, radiusY + highlightMargin, highlightWidth * (0.6f + 0.4f * saliency), core);

        Color halo = highlightColor;
        halo.a = Mathf.Clamp01(0.35f * saliency * pulse);
        DrawEllipse(haloRing, center + n * 0.006f, right, up, n,
                    radiusX + highlightMargin + haloWidth * 0.5f, radiusY + highlightMargin + haloWidth * 0.5f,
                    haloWidth * saliency, halo);

        if (highlightBullseye)
        {
            // Zona da 10 punti: raggio = 1/10 del bersaglio.
            Color bull = highlightColor * highlightGlow;
            bull.a = Mathf.Clamp01(saliency * pulse);
            DrawEllipse(bullseyeRing, center + n * 0.009f, right, up, n,
                        radiusX * 0.1f, radiusY * 0.1f, highlightWidth * 0.4f, bull);
        }
    }

    // ---------------- 2) Mirino ----------------

    void UpdateReticle(Vector3 right, Vector3 up, Vector3 n)
    {
        bool show = enableAimReticle && aim.HasAimPoint && reticleScale > 0.05f;
        SetVisible(reticleRing, show);
        foreach (LineRenderer tick in reticleTicks) SetVisible(tick, show);
        if (!show) return;

        // Colore: neutro, oppure (in Support, insieme alla guida) indica la qualita' del tiro.
        Color feedback = predictedScore >= 8 ? reticleGoodColor
                       : predictedScore >= 5 ? reticleMediumColor
                       : reticlePoorColor;
        Color color = Color.Lerp(reticleNeutralColor, feedback, guide);

        float radius = baseReticleRadius * reticleScale;
        float width = reticleLineWidth * Mathf.Lerp(1f, reticleScale, 0.5f);
        Vector3 c = ProjectOnTargetPlane(aim.AimPoint) + n * 0.014f;

        DrawEllipse(reticleRing, c, right, up, n, radius, radius, width, color);

        Vector3[] dirs = { right, -right, up, -up };
        for (int i = 0; i < 4; i++)
        {
            LineRenderer tick = reticleTicks[i];
            OrientFlat(tick, n);
            tick.positionCount = 2;
            tick.SetPosition(0, c + dirs[i] * radius * 1.2f);
            tick.SetPosition(1, c + dirs[i] * radius * 1.7f);
            tick.startWidth = tick.endWidth = width;
            SetColor(tick, color);
        }
    }

    // ---------------- 3) Guida della direzione ----------------

    void UpdateTrajectoryGuide(Vector3 center, Vector3 right, Vector3 up, Vector3 n, float targetRadius)
    {
        bool show = enableTrajectoryGuide && guide > 0.01f && aim.HasPredictedImpact && aim.arrowSpawnPoint != null;
        if (!show)
        {
            SetVisible(trajectoryLine, false);
            SetVisible(impactRing, false);
            SetVisible(correctionArrow, false);
            return;
        }

        Color color = guideColor;
        color.a *= guide;

        // a) Traiettoria prevista: stessa fisica di ArrowController (velocita' iniziale +
        //    gravita' effettiva), dalla punta della freccia fino al piano del bersaglio.
        Vector3 forward = aim.arrowSpawnPoint.forward;
        Vector3 p0 = aim.arrowSpawnPoint.position + forward * aim.ArrowTipOffset;
        Vector3 v0 = forward * aim.CurrentLaunchSpeed;
        Vector3 g = ArrowAimController.EffectiveGravity;
        if (TryTimeToPlane(p0, v0, g, out float tHit) && aim.CurrentLaunchSpeed > 0.01f)
        {
            float tStart = Mathf.Min(hideFirstMeters / aim.CurrentLaunchSpeed, tHit * 0.9f);
            trajectoryLine.positionCount = trajectorySegments + 1;
            for (int i = 0; i <= trajectorySegments; i++)
            {
                float t = Mathf.Lerp(tStart, tHit, i / (float)trajectorySegments);
                trajectoryLine.SetPosition(i, p0 + v0 * t + 0.5f * g * t * t);
            }
            trajectoryLine.startWidth = trajectoryWidth * 0.4f;
            trajectoryLine.endWidth = trajectoryWidth;
            SetColor(trajectoryLine, color);
            SetVisible(trajectoryLine, true);
        }
        else
        {
            SetVisible(trajectoryLine, false);
        }

        // b) Cerchio dove arrivera' la freccia.
        Vector3 impact = ProjectOnTargetPlane(aim.PredictedImpact);
        Color impactColor = color;
        impactColor.a = Mathf.Clamp01(color.a + 0.2f);
        DrawEllipse(impactRing, impact + n * 0.012f, right, up, n,
                    impactMarkerRadius, impactMarkerRadius, reticleLineWidth, impactColor);
        SetVisible(impactRing, true);

        // c) Freccia di correzione: dal punto d'impatto previsto verso il centro (a punta
        //    verso il centro). Solo se l'impatto e' vicino al bersaglio e non gia' al centro.
        Vector3 toCenter = center - impact;
        float distance = toCenter.magnitude;
        float stopShort = targetRadius * 0.1f; // si ferma sul bordo della zona da 10 punti
        bool showArrow = distance > Mathf.Max(minCorrectionDistance, stopShort + 0.01f) && distance < targetRadius * 2.5f;
        SetVisible(correctionArrow, showArrow);
        if (showArrow)
        {
            Vector3 dir = toCenter / distance;
            OrientFlat(correctionArrow, n);
            correctionArrow.positionCount = 2;
            correctionArrow.SetPosition(0, impact + dir * (impactMarkerRadius * 1.1f) + n * 0.011f);
            correctionArrow.SetPosition(1, center - dir * stopShort + n * 0.011f);
            correctionArrow.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.05f));
            correctionArrow.widthMultiplier = correctionArrowWidth;
            SetColor(correctionArrow, color);
        }
    }

    // ---------------- Geometria ----------------

    Vector3 ProjectOnTargetPlane(Vector3 point)
    {
        Vector3 n = aim.TargetPlaneNormal;
        return point - n * Vector3.Dot(point - aim.TargetPlanePoint, n);
    }

    // Punteggio che otterrebbe una freccia in quel punto: stessa formula di ArrowController.
    int ScoreAt(Vector3 worldPoint)
    {
        Vector3 local = targetFace.InverseTransformPoint(worldPoint);
        float radiusFraction = Mathf.Sqrt(local.x * local.x + local.y * local.y) / TargetLocalRadius;
        if (radiusFraction >= 1f) return 0;
        return Mathf.Clamp(Mathf.FloorToInt(10f * (1f - radiusFraction)), 0, 9) + 1;
    }

    // Istante in cui la traiettoria incrocia il piano del bersaglio (come TryPredictImpact).
    bool TryTimeToPlane(Vector3 p0, Vector3 v0, Vector3 g, out float t)
    {
        Vector3 n = aim.TargetPlaneNormal;
        float a = 0.5f * Vector3.Dot(g, n);
        float b = Vector3.Dot(v0, n);
        float c = Vector3.Dot(p0 - aim.TargetPlanePoint, n);
        t = 0f;

        if (Mathf.Abs(a) < 1e-6f)
        {
            if (Mathf.Abs(b) < 1e-6f) return false;
            t = -c / b;
        }
        else
        {
            float discriminant = b * b - 4f * a * c;
            if (discriminant < 0f) return false;
            float sq = Mathf.Sqrt(discriminant);
            float t1 = (-b + sq) / (2f * a);
            float t2 = (-b - sq) / (2f * a);
            float tMin = Mathf.Min(t1, t2);
            float tMax = Mathf.Max(t1, t2);
            t = tMin > 0f ? tMin : tMax;
        }
        return t > 0f && t <= 10f;
    }

    void DrawEllipse(LineRenderer lr, Vector3 center, Vector3 right, Vector3 up, Vector3 n,
                     float radiusX, float radiusY, float width, Color color)
    {
        OrientFlat(lr, n);
        lr.positionCount = CircleSegments;
        for (int i = 0; i < CircleSegments; i++)
        {
            float angle = i * 2f * Mathf.PI / CircleSegments;
            lr.SetPosition(i, center + right * (Mathf.Cos(angle) * radiusX) + up * (Mathf.Sin(angle) * radiusY));
        }
        lr.widthMultiplier = 1f;
        lr.startWidth = lr.endWidth = Mathf.Max(0.001f, width);
        SetColor(lr, color);
    }

    // Le linee "piatte" giacciono nel piano del bersaglio: l'asse Z del loro Transform
    // deve coincidere con la normale del bersaglio (LineAlignment.TransformZ).
    static void OrientFlat(LineRenderer lr, Vector3 n)
    {
        lr.transform.rotation = Quaternion.LookRotation(n, Vector3.up);
    }

    // ---------------- Creazione oggetti ----------------

    LineRenderer CreateLine(string objectName, bool loop, bool flat, int drawOrder)
    {
        GameObject go = new GameObject(objectName);
        go.transform.SetParent(transform, false);
        go.layer = 2; // Ignore Raycast

        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.loop = loop;
        lr.alignment = flat ? LineAlignment.TransformZ : LineAlignment.View;
        lr.numCornerVertices = 2;
        lr.numCapVertices = flat ? 0 : 3;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.textureMode = LineTextureMode.Stretch;
        lr.sharedMaterial = CreateTransparentUnlitMaterial(objectName, drawOrder);
        lr.enabled = false;
        return lr;
    }

    // URP Unlit trasparente creato a runtime (stessa tecnica di TargetFadeDistractor).
    // Ogni linea ha il suo materiale: il colore si cambia senza toccare le altre.
    static Material CreateTransparentUnlitMaterial(string materialName, int drawOrder)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");

        Material m = new Material(shader) { name = materialName + "_Mat" };
        m.SetFloat("_Surface", 1f);   // Transparent
        m.SetFloat("_Blend", 0f);     // Alpha
        m.SetFloat("_AlphaClip", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", 0f);      // visibile da entrambi i lati
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHATEST_ON");
        m.renderQueue = (int)RenderQueue.Transparent + 10 + drawOrder;
        return m;
    }

    static void SetColor(LineRenderer lr, Color color)
    {
        Material m = lr.sharedMaterial;
        if (m == null) return;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        lr.startColor = lr.endColor = color; // usato solo dallo shader di riserva
    }

    static void SetVisible(LineRenderer lr, bool visible)
    {
        if (lr != null && lr.enabled != visible) lr.enabled = visible;
    }

    LineRenderer[] AllLines()
    {
        return new[] { haloRing, highlightRing, bullseyeRing, reticleRing, reticleTicks[0], reticleTicks[1],
                       reticleTicks[2], reticleTicks[3], trajectoryLine, impactRing, correctionArrow };
    }

    void HideAll()
    {
        foreach (LineRenderer lr in AllLines()) SetVisible(lr, false);
    }
}
