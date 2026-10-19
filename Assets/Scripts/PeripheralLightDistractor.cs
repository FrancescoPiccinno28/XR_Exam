using UnityEngine;

public class PeripheralLightDistractor : MonoBehaviour
{
    [Header("Posizionamento (attorno alla camera)")]
    public int lightCount = 4;

    public float minAngle = 55f;
    public float maxAngle = 75f;
    public float distance = 3f;
    public float verticalSpread = 0.6f;

    [Header("Intensità e pulsazione(guidate da attentionLevel")]
    public float minIntensity = 0f;

    public float maxIntensity = 20f;
    public float minFlickerSpeed = 0.5f;
    public float maxFlickerSpeed = 4f;

    public Color[] colors = new Color[]
    {
        new Color(1f, 0.25f, 0.2f),
        new Color(0.2f, 0.6f, 1f),
        new Color(1f, 0.9f, 0.2f),
        new Color(0.6f, 0.2f, 1f),
    };
    
    Light[] lights;
    float[] phaseOffsets;

    void Start()
    {
        BuildLights();
    }

    void BuildLights()
    {
        
        Camera cam = Camera.main;
        Transform anchor = cam != null ? cam.transform : transform;
        
        lights = new Light[lightCount];
        phaseOffsets = new float[lightCount];
        int perSide = Mathf.Max(1, lightCount / 2);

        for (int i = 0; i < lightCount; i++)
        {
            bool leftSide = i % 2 == 0;
            int sideIndex = i / 2;
                float t = perSide >1 ?(float) sideIndex/(perSide-1):0f;
                float angle = Mathf.Lerp(minAngle, maxAngle, t)*(leftSide ? -1f : 1f);
                float vertical = (sideIndex % 2 == 0) ? verticalSpread : -verticalSpread;
            
            GameObject go = new GameObject($"PeripheralLight_{i}");
            go.transform.SetParent(anchor,false);
            
            Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            go.transform.localPosition = dir * distance + Vector3.up * vertical;
            
            Light lightComp = go.AddComponent<Light>();
            lightComp.type = LightType.Point;
            lightComp.range = distance * 1.5f;
            lightComp.color = colors[i % colors.Length];
            lightComp.intensity = 0f;
            lightComp.shadows = LightShadows.None;
            
            lights[i] = lightComp;
            phaseOffsets[i] = Random.Range(0f,Mathf.PI*2f);
        }
    }

    void Update()
    {
        if (lights == null || ParameterDispatcher.Instance == null) return;
        
        float attention = ParameterDispatcher.Instance.CurrentDistractionIntensity;
        float flickerSpeed = Mathf.Lerp (minFlickerSpeed, maxFlickerSpeed, attention);
        float targetMaxIntensity = Mathf.Lerp(minIntensity, maxIntensity, attention);

        for (int i = 0; i < lights.Length; i++)
        {
            if(lights[i] == null) continue;
            float wave = 0.4f+0.5f*Mathf.Sin(Time.time*flickerSpeed*Mathf.PI*2f+phaseOffsets[i]);
            lights[i].intensity = wave*targetMaxIntensity;
        }

    }
}
