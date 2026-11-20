using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Distrattore: luci colorate pulsanti in cima ai pali (Stage/Pillar_*) attorno al bersaglio.
// L'intensita' decide luminosita' e velocita' di pulsazione. Per ogni palo: una luce puntiforme e una
// lampada visibile con colore HDR; un Volume di Bloom dedicato crea l'alone attorno alle lampade.
public class PeripheralLightDistractor : MonoBehaviour
{
    [Header("Posizionamento (in cima ai pali)")]
    [Tooltip("I pali su cui mettere le luci vengono cercati per nome: tutti gli oggetti il cui nome inizia con questo testo.")]
    public string pillarNamePrefix = "Pillar";
    [Tooltip("Diametro della lampada visibile in cima a ogni palo (metri).")]
    public float lampSize = 0.5f;
    [Tooltip("Raggio d'azione di ogni luce (metri): con 10 illumina bersaglio, pedana e pannello di fondo.")]
    public float lightRange = 10f;

    [Header("Intensità e pulsazione (guidate da attentionLevel e profilo)")]
    public float minIntensity = 0f;
    public float maxIntensity = 60f;
    public float minFlickerSpeed = 0.5f;
    public float maxFlickerSpeed = 4f;

    public Color[] colors = new Color[]
    {
        new Color(1f, 0.25f, 0.2f),
        new Color(0.2f, 0.6f, 1f),
        new Color(1f, 0.9f, 0.2f),
        new Color(0.6f, 0.2f, 1f),
    };

    [Tooltip("Colore della lampada quando e' spenta.")]
    public Color lampOffColor = new Color(0.12f, 0.12f, 0.12f);

    [Header("Alone luminoso (Bloom)")]
    [Tooltip("Luminosita' HDR della lampada a piena intensita' (1 = colore normale, piu' alto = piu' alone).")]
    public float lampGlowIntensity = 8f;
    [Tooltip("Forza del Bloom (quanto e' intenso l'alone). Il Bloom della scena e' 0.25.")]
    public float bloomIntensity = 1.5f;
    [Tooltip("Soglia di luminosita' oltre cui un pixel genera alone: sopra 1, cosi' brillano solo le lampade e non il resto della scena.")]
    public float bloomThreshold = 1.1f;
    [Tooltip("Quanto si allarga l'alone (0-1).")]
    [Range(0f, 1f)] public float bloomScatter = 0.75f;

    Light[] lights;
    Material[] lampMaterials;
    float[] phaseOffsets; // sfasamento di ogni luce, cosi' non pulsano in sincrono

    // Generatore proprio del distrattore: con il seme di InterferenceClock le scelte sono riproducibili.
    System.Random rng = new System.Random();

    Volume bloomVolume;

    // Crea luci, lampade e Bloom e si registra per i riavvii della sequenza.
    void Start()
    {
        BuildLights();
        SetupBloomVolume();
        RestartSequence();
        InterferenceClock.OnRestart += RestartSequence;
    }

    void OnDestroy()
    {
        InterferenceClock.OnRestart -= RestartSequence;
    }

    // Inizio del test: nuovo generatore dal seme e sfasamenti ricalcolati.
    void RestartSequence()
    {
        rng = InterferenceClock.CreateRandom("PeripheralLights");
        if (phaseOffsets == null) return;
        for (int i = 0; i < phaseOffsets.Length; i++)
        {
            phaseOffsets[i] = rng.Range(0f, Mathf.PI * 2f);
        }
    }

    // Acceso/spento dal pannello dell'operatore: spegnendo, luci, lampade e alone si spengono.
    void OnEnable()
    {
        if (bloomVolume != null) bloomVolume.enabled = true;
    }

    void OnDisable()
    {
        if (bloomVolume != null) bloomVolume.enabled = false;
        if (lights == null) return;
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i] != null) lights[i].intensity = 0f;
            if (lampMaterials[i] != null) lampMaterials[i].color = lampOffColor;
        }
    }

    // Volume globale con solo il Bloom, a priorita' 20: prevale sul Bloom debole della scena.
    void SetupBloomVolume()
    {
        GameObject volumeGO = new GameObject("Pillar Lights Bloom Volume");
        volumeGO.transform.SetParent(transform, false);

        Volume volume = volumeGO.AddComponent<Volume>();
        bloomVolume = volume;
        volume.isGlobal = true;
        volume.priority = 20f;
        volume.weight = 1f;

        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "PillarLightsBloomProfile";
        Bloom bloom = profile.Add<Bloom>(true);
        bloom.intensity.overrideState = true;
        bloom.intensity.value = bloomIntensity;
        bloom.threshold.overrideState = true;
        bloom.threshold.value = bloomThreshold;
        bloom.scatter.overrideState = true;
        bloom.scatter.value = bloomScatter;

        volume.profile = profile;
    }

    // Una lampada e una luce in cima a ogni palo, con colori dalla palette.
    void BuildLights()
    {
        List<Transform> pillars = FindPillars();
        if (pillars.Count == 0)
        {
            Debug.LogWarning($"[PeripheralLightDistractor] Nessun palo trovato (nome che inizia con '{pillarNamePrefix}'): luci disattivate.");
            return;
        }

        lights = new Light[pillars.Count];
        lampMaterials = new Material[pillars.Count];
        phaseOffsets = new float[pillars.Count];
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");

        for (int i = 0; i < pillars.Count; i++)
        {
            // Cima del palo: punto piu' alto dei suoi bounds.
            Renderer pillarRenderer = pillars[i].GetComponent<Renderer>();
            Vector3 top = pillarRenderer != null
                ? new Vector3(pillarRenderer.bounds.center.x, pillarRenderer.bounds.max.y, pillarRenderer.bounds.center.z)
                : pillars[i].position;
            Vector3 lampPosition = top + Vector3.up * (lampSize * 0.5f);
            Color color = colors[i % colors.Length];

            // Lampada visibile, senza collider.
            GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            lamp.name = $"PillarLamp_{i}";
            lamp.layer = 2; // Ignore Raycast
            Destroy(lamp.GetComponent<Collider>());
            lamp.transform.SetParent(transform, true);
            lamp.transform.position = lampPosition;
            lamp.transform.localScale = Vector3.one * lampSize;
            Renderer lampRenderer = lamp.GetComponent<Renderer>();
            lampRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (unlit != null) lampRenderer.material = new Material(unlit);
            lampMaterials[i] = lampRenderer.material;
            lampMaterials[i].color = lampOffColor;

            // Luce puntiforme nello stesso punto.
            GameObject go = new GameObject($"PillarLight_{i}");
            go.transform.SetParent(transform, true);
            go.transform.position = lampPosition;

            Light lightComp = go.AddComponent<Light>();
            lightComp.type = LightType.Point;
            lightComp.range = lightRange;
            lightComp.color = color;
            lightComp.intensity = 0f;
            lightComp.shadows = LightShadows.None;

            lights[i] = lightComp;
            // Sfasamento casuale per ogni luce.
            phaseOffsets[i] = rng.Range(0f, Mathf.PI * 2f);
        }
    }

    // Cerca nella scena gli oggetti il cui nome inizia con pillarNamePrefix.
    List<Transform> FindPillars()
    {
        List<Transform> result = new List<Transform>();
        foreach (GameObject root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
            {
                if (r.gameObject.name.StartsWith(pillarNamePrefix)) result.Add(r.transform);
            }
        }
        // Ordine per nome: ogni palo ha sempre lo stesso colore.
        result.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        return result;
    }

    // Pulsazione: intensita' e velocita' seguono l'intensita' dei distrattori.
    void Update()
    {
        if (lights == null || ParameterDispatcher.Instance == null) return;

        float attention = ParameterDispatcher.Instance.CurrentDistractionIntensity;
        float flickerSpeed = Mathf.Lerp(minFlickerSpeed, maxFlickerSpeed, attention);
        float targetMaxIntensity = Mathf.Lerp(minIntensity, maxIntensity, attention);

        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i] == null) continue;

            // Onda tra 0 e 1.
            float wave = 0.5f + 0.5f * Mathf.Sin(InterferenceClock.Time * flickerSpeed * Mathf.PI * 2f + phaseOffsets[i]);
            lights[i].intensity = wave * targetMaxIntensity;

            // La lampada segue la luce: grigia se spenta, colore HDR (oltre la soglia del Bloom) se accesa.
            if (lampMaterials[i] != null)
            {
                float brightness = maxIntensity > 0f ? Mathf.Clamp01(lights[i].intensity / maxIntensity) : 0f;
                Color glow = lights[i].color * lampGlowIntensity;
                glow.a = 1f;
                lampMaterials[i].color = Color.Lerp(lampOffColor, glow, brightness);
            }
        }
    }
}
