using System.Collections.Generic;
using UnityEngine;

// Distrattore: oggetti (cubi e sfere) che attraversano la scena dietro al bersaglio.
// Frequenza e velocita' crescono con l'intensita'; sotto minAttentionToSpawn non compaiono.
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

    float timer; // secondi alla prossima comparsa

    // Generatore proprio del distrattore: con il seme di InterferenceClock le scelte sono riproducibili.
    System.Random rng = new System.Random();
    // Oggetti in volo, da rimuovere quando il distrattore viene spento o riavviato
    readonly List<GameObject> activeObjects = new List<GameObject>();

    // Spento dal pannello dell'operatore: rimuove subito gli oggetti in volo.
    void OnDisable()
    {
        foreach (GameObject obj in activeObjects)
        {
            if (obj != null) Destroy(obj);
        }
        activeObjects.Clear();
        timer = 0f;
    }

    // Si registra per i riavvii della sequenza (InterferenceClock).
    void Start()
    {
        RestartSequence();
        InterferenceClock.OnRestart += RestartSequence;
    }

    void OnDestroy()
    {
        InterferenceClock.OnRestart -= RestartSequence;
    }

    // Inizio del test: nuovo generatore dal seme, oggetti rimossi, timer a zero.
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

    // Al termine del timer crea un oggetto; l'intervallo si accorcia con intensita' alta.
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

    // Crea un oggetto con dimensione, forma, colore, altezza e velocita' casuali.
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

        // Direzione orizzontale chi tira -> bersaglio e la sua perpendicolare (destra/sinistra).
        Vector3 away = target.position - head.position;
        away.y = 0f;
        if (away.sqrMagnitude < 0.0001f) away = Vector3.forward;
        away.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, away);

        // Linea di attraversamento parallela al bersaglio, distanceBehindTarget metri dietro di esso.
        Vector3 center = target.position + away * distanceBehindTarget;
        bool leftToRight = rng.Value() > 0.5f;
        Vector3 from = center + right * (leftToRight ? -crossingHalfWidth : crossingHalfWidth);
        Vector3 to = center + right * (leftToRight ? crossingHalfWidth : -crossingHalfWidth);

        // Dimensione casuale tra piccolo e grande.
        float size = rng.Range(minObjectSize, maxObjectSize);

        // Altezza attorno al centro del bersaglio, ma senza entrare nel terreno sotto la traiettoria.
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
        // Velocita' media decisa dall'intensita', con variazione casuale per ogni oggetto.
        float baseSpeed = Mathf.Lerp(minSpeed, maxSpeed, attention);
        float speed = Mathf.Max(0.3f, baseSpeed * rng.Range(1f - speedVariation, 1f + speedVariation));

        MovingDistractorObject mover = shape.AddComponent<MovingDistractorObject>();
        mover.Init(from, to, speed);

        activeObjects.RemoveAll(obj => obj == null); // quelli arrivati a destinazione si sono gia' distrutti
        activeObjects.Add(shape);
    }

    // Quota della superficie piu' alta sotto la traiettoria (inizio, meta', fine), con raycast verso il basso.
    // Ignora i collider del giocatore; se non trova nulla usa la quota dei piedi del giocatore.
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
