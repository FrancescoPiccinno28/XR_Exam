using UnityEngine;
using UnityEngine.Rendering;

// Distrattore: il bersaglio diventa a tratti semitrasparente.
// Ciclo: solido -> sbiadisce -> trasparente -> torna solido, con durate casuali.
// L'intensita' decide quanto scende l'opacita' (fino a minAlpha). I materiali opachi vengono
// sostituiti da copie trasparenti solo durante l'effetto; collider e punteggio non cambiano.
public class TargetFadeDistractor : MonoBehaviour
{
    [Header("Riferimenti")]
    [Tooltip("Radice del bersaglio (corpo + faccia). Se vuoto: la radice dell'oggetto con tag TargetFace.")]
    public Transform targetRoot;

    [Header("Durate casuali (secondi, minimo-massimo)")]
    public Vector2 solidHoldSeconds = new Vector2(2f, 10f);
    public Vector2 transparentHoldSeconds = new Vector2(2f, 5f);
    public Vector2 fadeSeconds = new Vector2(1f, 2.5f);

    [Header("Trasparenza")]
    [Tooltip("Opacita' minima raggiunta con intensita' massima (0 = invisibile, 1 = solido).")]
    [Range(0f, 1f)] public float minAlpha = 0.2f;

    enum Phase { Solid, FadingOut, Transparent, FadingIn }

    [Header("Stato (sola lettura)")]
    [SerializeField] Phase phase = Phase.Solid;
    [SerializeField] float currentAlpha = 1f; // opacita' applicata

    // Opacita' attuale del bersaglio (1 = solido): registrata nel log dei tiri.
    public float CurrentOpacity => currentAlpha;

    Renderer[] renderers;
    Material[][] originalMaterials;   // materiali originali, per renderer
    Material[][] fadeMaterials;       // copie trasparenti
    Color[][] baseColors;
    bool usingFadeMaterials;

    // Generatore proprio del distrattore: con il seme di InterferenceClock le scelte sono riproducibili.
    System.Random rng = new System.Random();

    float phaseDuration; // durata della fase corrente
    float phaseTime;     // tempo trascorso nella fase
    float fadeAmount; // 0 = solido, 1 = trasparenza piena

    // Trova il bersaglio e prepara le copie trasparenti dei materiali.
    void Start()
    {
        if (targetRoot == null)
        {
            GameObject face = GameObject.FindWithTag("TargetFace");
            if (face != null) targetRoot = face.transform.root;
        }
        if (targetRoot == null)
        {
            Debug.LogWarning("[TargetFadeDistractor] Bersaglio non trovato (tag TargetFace): distrattore disattivato.");
            enabled = false;
            return;
        }

        renderers = targetRoot.GetComponentsInChildren<MeshRenderer>();
        originalMaterials = new Material[renderers.Length][];
        fadeMaterials = new Material[renderers.Length][];
        baseColors = new Color[renderers.Length][];

        for (int r = 0; r < renderers.Length; r++)
        {
            Material[] originals = renderers[r].sharedMaterials;
            originalMaterials[r] = originals;
            fadeMaterials[r] = new Material[originals.Length];
            baseColors[r] = new Color[originals.Length];
            for (int m = 0; m < originals.Length; m++)
            {
                if (originals[m] == null) continue;
                fadeMaterials[r][m] = MakeTransparentCopy(originals[m]);
                baseColors[r][m] = originals[m].HasProperty("_BaseColor") ? originals[m].GetColor("_BaseColor") : Color.white;
            }
        }

        RestartSequence();
        InterferenceClock.OnRestart += RestartSequence;
    }

    // Inizio del test: nuovo generatore dal seme, bersaglio solido, ciclo da capo.
    void RestartSequence()
    {
        rng = InterferenceClock.CreateRandom("TargetFade");
        if (renderers == null) return;
        fadeAmount = 0f;
        ApplyAlpha(1f);
        EnterPhase(Phase.Solid);
    }

    // Avanza il ciclo delle fasi e applica l'opacita'.
    void Update()
    {
        if (renderers == null) return;

        phaseTime += Time.deltaTime;
        float progress = phaseDuration > 0f ? Mathf.Clamp01(phaseTime / phaseDuration) : 1f;

        switch (phase)
        {
            case Phase.Solid:
                fadeAmount = 0f;
                if (progress >= 1f) EnterPhase(Phase.FadingOut);
                break;
            case Phase.FadingOut:
                fadeAmount = Mathf.SmoothStep(0f, 1f, progress); // partenza e arrivo morbidi
                if (progress >= 1f) EnterPhase(Phase.Transparent);
                break;
            case Phase.Transparent:
                fadeAmount = 1f;
                if (progress >= 1f) EnterPhase(Phase.FadingIn);
                break;
            case Phase.FadingIn:
                fadeAmount = 1f - Mathf.SmoothStep(0f, 1f, progress);
                if (progress >= 1f) EnterPhase(Phase.Solid);
                break;
        }

        // Opacita' minima in base all'intensita'.
        float intensity = ParameterDispatcher.Instance != null
            ? Mathf.Clamp01(ParameterDispatcher.Instance.CurrentDistractionIntensity)
            : 0f;
        float lowestAlpha = Mathf.Lerp(1f, minAlpha, intensity);
        ApplyAlpha(Mathf.Lerp(1f, lowestAlpha, fadeAmount));
    }

    // Passa alla fase successiva con una durata casuale.
    void EnterPhase(Phase next)
    {
        phase = next;
        phaseTime = 0f;
        switch (next)
        {
            case Phase.Solid: phaseDuration = RandomIn(solidHoldSeconds); break;
            case Phase.Transparent: phaseDuration = RandomIn(transparentHoldSeconds); break;
            default: phaseDuration = RandomIn(fadeSeconds); break;
        }
    }

    // Valore casuale nell'intervallo (x, y).
    float RandomIn(Vector2 range)
    {
        return rng.Range(Mathf.Min(range.x, range.y), Mathf.Max(range.x, range.y));
    }

    // Applica l'opacita'; usa le copie trasparenti solo se alpha < 1.
    void ApplyAlpha(float alpha)
    {
        currentAlpha = alpha;
        bool needsFade = alpha < 0.999f;

        if (needsFade != usingFadeMaterials)
        {
            usingFadeMaterials = needsFade;
            for (int r = 0; r < renderers.Length; r++)
            {
                if (renderers[r] != null) renderers[r].sharedMaterials = needsFade ? fadeMaterials[r] : originalMaterials[r];
            }
        }
        if (!needsFade) return;

        for (int r = 0; r < renderers.Length; r++)
        {
            for (int m = 0; m < fadeMaterials[r].Length; m++)
            {
                Material mat = fadeMaterials[r][m];
                if (mat == null || !mat.HasProperty("_BaseColor")) continue;
                Color c = baseColors[r][m];
                c.a *= alpha;
                mat.SetColor("_BaseColor", c);
            }
        }
    }

    // Copia del materiale URP Lit con Surface Type = Transparent (fusione alpha).
    static Material MakeTransparentCopy(Material source)
    {
        Material m = new Material(source) { name = source.name + " (trasparente)" };
        m.SetFloat("_Surface", 1f);   // 1 = Transparent
        m.SetFloat("_Blend", 0f);     // 0 = Alpha
        m.SetFloat("_AlphaClip", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHATEST_ON");
        m.renderQueue = (int)RenderQueue.Transparent;
        return m;
    }

    // Spento dal pannello dell'operatore: torna subito solido.
    void OnDisable()
    {
        if (renderers == null) return;
        fadeAmount = 0f;
        ApplyAlpha(1f);
        EnterPhase(Phase.Solid);
    }

    // Ripristina i materiali originali e libera le copie.
    void OnDestroy()
    {
        InterferenceClock.OnRestart -= RestartSequence;
        if (renderers == null) return;
        ApplyAlpha(1f); // rimette i materiali originali
        foreach (Material[] set in fadeMaterials)
        {
            foreach (Material mat in set)
            {
                if (mat != null) Destroy(mat);
            }
        }
    }
}
