using UnityEngine;

public class MovingDistractorSpawner : MonoBehaviour
{
    [Header("Frequenza di comparsa (guidata da attentionLevel)")]
    public float minSpawnInterval= 6f;
    public float maxSpawnInterval= 1f;

    [Range(0f,1f)] public float minAttentionToSpawn = 0.15f;

    [Header("Velocità e forma degli oggetti")]
    public float minSpeed = 1.5f;
    public float maxSpeed = 6f;
    public float objectSize = 0.35f;
    public Color[] colors = new Color[]
    {
      new Color(1f,0.4f,0.1f),
      new Color(0.1f,0.9f,0.5f),
      new Color(1f,0.9f,0.1f),  
    };

    [Header("Traiettoria(relativa alla camera)")]
    public float sideAngle = 75f;
    public float distanceFromCamera = 4f;

    public float verticalRange = 1.2f;

    [Tooltip("Spazio minimo (in metri) tra il fondo dell'oggetto e il terreno sotto la traiettoria.")]
    public float groundClearance = 0.15f;

    float timer;

    void Update()
    {
        if(ParameterDispatcher.Instance == null) return;
        float attention = ParameterDispatcher.Instance.CurrentDistractionIntensity;

        timer -= Time.deltaTime;
        if(timer <= 0f)
        {
            if(attention >= minAttentionToSpawn)
            {
                SpawnDistractor(attention);
            }
            timer = Mathf.Lerp(minSpawnInterval,maxSpawnInterval,attention);
        }
    }

    void SpawnDistractor(float attention)
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Transform head = cam.transform;

        // Solo la direzione ORIZZONTALE dello sguardo (yaw): se in quel momento guardi in basso
        // o in alto, la traiettoria non si inclina insieme alla testa (prima, guardando in basso,
        // gli oggetti con offset verticale negativo finivano dentro il terreno).
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.ProjectOnPlane(head.up, Vector3.up);
        Quaternion yaw = Quaternion.LookRotation(forward.normalized, Vector3.up);

        bool leftToRight = Random.value > 0.5f;
        float fromAngle = sideAngle * (leftToRight ? -1f : 1f);
        float toAngle = sideAngle * (leftToRight ? 1f : -1f);

        // Estremi della traiettoria calcolati UNA volta, in coordinate del mondo: da qui in poi
        // l'oggetto attraversa la scena e non segue piu' i movimenti della testa.
        Vector3 from = head.position + yaw * (Quaternion.Euler(0f, fromAngle, 0f) * Vector3.forward) * distanceFromCamera;
        Vector3 to = head.position + yaw * (Quaternion.Euler(0f, toAngle, 0f) * Vector3.forward) * distanceFromCamera;

        // Altezza: attorno a quella degli occhi, ma mai con il fondo dell'oggetto dentro il
        // terreno (o una pedana) sotto la traiettoria.
        float height = head.position.y + Random.Range(-verticalRange, verticalRange);
        float minHeight = HighestSurfaceUnder(from, to, head) + objectSize * 0.5f + groundClearance;
        height = Mathf.Max(height, minHeight);
        from.y = height;
        to.y = height;

        GameObject shape = Random.value > 0.5f
            ? GameObject.CreatePrimitive(PrimitiveType.Cube)
            : GameObject.CreatePrimitive(PrimitiveType.Sphere);
        shape.name = "MovingDistractor";

        Collider col = shape.GetComponent<Collider>();
        if (col != null) Destroy(col);

        shape.transform.localScale = Vector3.one * objectSize;

        Renderer rend = shape.GetComponent<Renderer>();
        if (rend != null)
        {
            Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.color = colors[Random.Range(0, colors.Length)];
            rend.material = mat;
        }
        float speed = Mathf.Lerp(minSpeed, maxSpeed, attention);

        MovingDistractorObject mover = shape.AddComponent<MovingDistractorObject>();
        mover.Init(from, to, speed);
    }

    // Altezza della superficie piu' alta sotto la traiettoria (inizio, meta', fine), trovata con
    // raggi verso il basso. Si ignorano i collider del giocatore (il CharacterController del
    // rig XR). Se non si trova nulla, si usa la quota dei piedi del giocatore.
    float HighestSurfaceUnder(Vector3 from, Vector3 to, Transform head)
    {
        Transform rig = head.root;
        float highest = rig.position.y;
        bool found = false;
        float rayStartY = head.position.y + verticalRange + 1f;

        Vector3[] samples = { from, (from + to) * 0.5f, to };
        foreach (Vector3 sample in samples)
        {
            Vector3 origin = new Vector3(sample.x, rayStartY, sample.z);
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, rayStartY + 50f,
                                                   Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.transform.IsChildOf(rig)) continue;
                if (!found || hit.point.y > highest)
                {
                    highest = hit.point.y;
                    found = true;
                }
            }
        }
        return highest;
    }
}
