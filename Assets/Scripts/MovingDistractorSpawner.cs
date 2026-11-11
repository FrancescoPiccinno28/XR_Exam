using System.Collections.Generic;
using UnityEngine;

public class MovingDistractorSpawner : MonoBehaviour
{
    [Header("Frequenza di comparsa (guidata da attentionLevel)")]
    public float minSpawnInterval= 6f;
    public float maxSpawnInterval= 1f;

    [Range(0f,1f)] public float minAttentionToSpawn = 0.15f;

    [Header("Velocità e forma degli oggetti")]
    [Tooltip("Velocita' media con attentionLevel basso / alto (m/s): la policy decide il valore medio.")]
    public float minSpeed = 1.5f;
    public float maxSpeed = 6f;
    [Tooltip("Variazione casuale della velocita' di ogni oggetto attorno al valore medio deciso dalla policy: 0.5 = da meta' a una volta e mezza.")]
    [Range(0f, 0.9f)] public float speedVariation = 0.5f;

    [Tooltip("Lato (cubo) o diametro (sfera) di ogni oggetto, scelto a caso tra questi due valori (metri).")]
    public float minObjectSize = 0.35f;
    public float maxObjectSize = 1.5f;
    public Color[] colors = new Color[]
    {
      new Color(1f,0.4f,0.1f),
      new Color(0.1f,0.9f,0.5f),
      new Color(1f,0.9f,0.1f),  
    };

    [Header("Traiettoria (appena dietro il bersaglio)")]
    [Tooltip("Il bersaglio dietro cui passano gli oggetti. Se vuoto viene cercato l'oggetto con tag TargetFace.")]
    public Transform target;

    [Tooltip("Di quanti metri, dietro la faccia del bersaglio, passa la traiettoria.")]
    public float distanceBehindTarget = 1.5f;

    [Tooltip("Mezza larghezza dell'attraversamento: l'oggetto parte a questa distanza da un lato del bersaglio e arriva alla stessa distanza dall'altro lato.")]
    public float crossingHalfWidth = 6f;

    [Tooltip("Variazione casuale dell'altezza, sopra e sotto il centro del bersaglio.")]
    public float verticalRange = 1.2f;

    [Tooltip("Spazio minimo (in metri) tra il fondo dell'oggetto e il terreno sotto la traiettoria.")]
    public float groundClearance = 0.15f;

    float timer;

    // Generatore casuale PROPRIO di questo distrattore (vedi InterferenceClock): in modalita'
    // Test riparte sempre dallo stesso seme, quindi le scelte "casuali" sono riproducibili.
    System.Random rng = new System.Random();
    readonly List<GameObject> activeObjects = new List<GameObject>();

    // Interruttore dell'operatore (DistractorControlPanel): disattivando il componente smette di
    // generare oggetti e toglie subito quelli in volo.
    void OnDisable()
    {
        foreach (GameObject obj in activeObjects)
        {
            if (obj != null) Destroy(obj);
        }
        activeObjects.Clear();
        timer = 0f;
    }

    void Start()
    {
        RestartSequence();
        InterferenceClock.OnRestart += RestartSequence;
    }

    void OnDestroy()
    {
        InterferenceClock.OnRestart -= RestartSequence;
    }

    // Inizio del test (o avvio): nuovo generatore dal seme, via gli oggetti in volo, timer a zero.
    void RestartSequence()
    {
        rng = InterferenceClock.CreateRandom("MovingObjects");
        foreach (GameObject obj in activeObjects)
        {
            if (obj != null) Destroy(obj);
        }
        activeObjects.Clear();
        timer = 0f;
    }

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

        if (target == null)
        {
            GameObject found = GameObject.FindWithTag("TargetFace");
            if (found == null) return; // nessun bersaglio in scena: niente distrattori
            target = found.transform;
        }

        // Direzione orizzontale "chi tira -> bersaglio" e la sua perpendicolare (destra/sinistra
        // per chi tira). Calcolate dalla posizione del giocatore, non da dove sta guardando.
        Vector3 away = target.position - head.position;
        away.y = 0f;
        if (away.sqrMagnitude < 0.0001f) away = Vector3.forward;
        away.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, away);

        // Linea di attraversamento parallela alla faccia del bersaglio, distanceBehindTarget
        // metri dietro di essa: gli oggetti passano da un lato all'altro alle spalle del
        // bersaglio (e quando ci passano esattamente dietro ne vengono coperti).
        Vector3 center = target.position + away * distanceBehindTarget;
        bool leftToRight = rng.Value() > 0.5f;
        Vector3 from = center + right * (leftToRight ? -crossingHalfWidth : crossingHalfWidth);
        Vector3 to = center + right * (leftToRight ? crossingHalfWidth : -crossingHalfWidth);

        // Dimensione casuale tra piccolo e grande.
        float size = rng.Range(minObjectSize, maxObjectSize);

        // Altezza: attorno al centro del bersaglio, ma mai con il fondo dell'oggetto dentro il
        // terreno (o una pedana) sotto la traiettoria.
        float height = target.position.y + rng.Range(-verticalRange, verticalRange);
        float minHeight = HighestSurfaceUnder(from, to, head.root, target.position.y + verticalRange + 1f)
                          + size * 0.5f + groundClearance;
        height = Mathf.Max(height, minHeight);
        from.y = height;
        to.y = height;

        GameObject shape = rng.Value() > 0.5f
            ? GameObject.CreatePrimitive(PrimitiveType.Cube)
            : GameObject.CreatePrimitive(PrimitiveType.Sphere);
        shape.name = "MovingDistractor";

        Collider col = shape.GetComponent<Collider>();
        if (col != null) Destroy(col);

        shape.transform.localScale = Vector3.one * size;

        Renderer rend = shape.GetComponent<Renderer>();
        if (rend != null)
        {
            Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.color = colors[rng.Range(0, colors.Length)];
            rend.material = mat;
        }
        // Velocita': la media la decide la policy (piu' attenzione = piu' veloci), poi ogni
        // oggetto la varia a caso, cosi' non attraversano tutti allo stesso ritmo.
        float baseSpeed = Mathf.Lerp(minSpeed, maxSpeed, attention);
        float speed = Mathf.Max(0.3f, baseSpeed * rng.Range(1f - speedVariation, 1f + speedVariation));

        MovingDistractorObject mover = shape.AddComponent<MovingDistractorObject>();
        mover.Init(from, to, speed);

        activeObjects.RemoveAll(obj => obj == null); // quelli arrivati a destinazione si sono gia' distrutti
        activeObjects.Add(shape);
    }

    // Altezza della superficie piu' alta sotto la traiettoria (inizio, meta', fine), trovata con
    // raggi verso il basso che partono da rayStartY. Si ignorano i collider del giocatore (il
    // CharacterController del rig XR). Se non si trova nulla, si usa la quota dei piedi del giocatore.
    float HighestSurfaceUnder(Vector3 from, Vector3 to, Transform rig, float rayStartY)
    {
        float highest = rig.position.y;
        bool found = false;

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
