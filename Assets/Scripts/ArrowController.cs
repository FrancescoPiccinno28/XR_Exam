using System.Collections.Generic;
using UnityEngine;

// =====================================================================================
// ArrowController  -  volo, impatto e punteggio della singola freccia
// =====================================================================================
// La freccia NON e' piu' simulata dal motore fisico: la muoviamo noi, ad ogni frame
// visualizzato, lungo la traiettoria esatta del moto parabolico:
//
//     punta(t) = punta0 + v0 * t + 1/2 * g * t^2
//
// e controlliamo l'impatto con un raycast tra la posizione della punta al frame
// precedente e quella attuale.
//
// Perche': la fisica di Unity gira a 50 passi al secondo (Fixed Timestep 0.02), mentre il
// visore mostra 72-90 immagini al secondo. A 65 m/s la freccia fa 1.3 m per passo fisico:
// quello che si vedeva era una copia "interpolata" e in ritardo della freccia fisica (e,
// nei primi istanti dopo la creazione, poteva comparire in punti sbagliati). Cosi' invece
// cio' che vedi, cio' che colpisce e il punto blu previsto sono LO STESSO calcolo.
//
// Il Rigidbody resta sul prefab ma e' cinematico (non simulato).
// =====================================================================================
[RequireComponent(typeof(Rigidbody))]
public class ArrowController : MonoBehaviour
{
    [Tooltip("Secondi massimi di volo prima che una freccia che non colpisce nulla venga distrutta.")]
    public float maxFlightTime = 6f;

    const int IgnoreRaycastLayer = 2;

    Rigidbody rb;
    bool flying;
    bool hasHit;
    float prepTime;
    float flightTime;

    Vector3 tipStart;      // posizione della punta al lancio
    Vector3 startVelocity; // velocita' iniziale
    Vector3 gravity;       // gravita' effettiva al momento del lancio
    Vector3 previousTip;
    float tipOffset = 0.35f;
    Quaternion launchRotation;
    bool alignToVelocity = true;
    HashSet<Collider> ignoredColliders;
    readonly RaycastHit[] hits = new RaycastHit[16];

    ArrowAimController.ShotRecord shot;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.collisionDetectionMode = CollisionDetectionMode.Discrete; // (Continuous non vale per corpi cinematici)
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.None;

        EnsureStereoSafeMaterials();
    }

    // Una parte della freccia SENZA materiale viene disegnata da Unity con lo shader di errore,
    // che non supporta il rendering stereo "Single Pass Instanced" del visore: nel visore la
    // si vedrebbe solo in un occhio e spostata (da desktop invece sembra tutto a posto). Il
    // prefab ora ha ArrowMat assegnato; questo e' solo un paracadute nel caso manchi di nuovo.
    void EnsureStereoSafeMaterials()
    {
        Material fallback = null;
        foreach (Renderer rend in GetComponentsInChildren<Renderer>())
        {
            if (rend.sharedMaterial != null) continue;

            if (fallback == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                if (lit == null) return;
                fallback = new Material(lit) { color = new Color(1f, 0.55f, 0.1f) };
            }
            rend.sharedMaterial = fallback;
            Debug.LogWarning($"[Freccia] '{rend.name}' non aveva un materiale: assegnato un materiale URP di riserva.");
        }
    }

    // Chiamato da BowShooter al momento del rilascio.
    public void Launch(Vector3 initialVelocity, float prepTime)
    {
        this.prepTime = prepTime;

        ArrowAimController aim = ArrowAimController.Instance;
        shot = aim != null ? aim.LastShot : default;
        if (aim != null) tipOffset = aim.ArrowTipOffset;
        alignToVelocity = aim == null || aim.alignArrowToVelocity;

        // Collider del corpo del giocatore (CharacterController del rig XR): il raycast li
        // salta, altrimenti la freccia "colpirebbe" il giocatore appena scoccata.
        ignoredColliders = new HashSet<Collider>();
        if (aim != null && aim.ignorePlayerRigCollisions && aim.PlayerRigColliders != null)
        {
            foreach (Collider c in aim.PlayerRigColliders)
            {
                if (c != null) ignoredColliders.Add(c);
            }
        }

        // Layer "Ignore Raycast": il laser del controller e le altre frecce non si fermano
        // su questa freccia una volta conficcata.
        SetLayerRecursively(transform, IgnoreRaycastLayer);

        launchRotation = transform.rotation;
        startVelocity = initialVelocity;
        gravity = ArrowAimController.EffectiveGravity;
        tipStart = transform.position + transform.forward * tipOffset;
        previousTip = tipStart;
        flightTime = 0f;
        flying = true;
        hasHit = false;

        if (aim != null && aim.showArrowTrail) AddTrail();

        if (AimCalibrationManager.Instance != null && AimCalibrationManager.Instance.IsCalibrating)
        {
            AimCalibrationManager.Instance.RegisterCalibrationShot(tipStart, initialVelocity);
        }
    }

    void Update()
    {
        if (!flying || hasHit) return;

        flightTime += Time.deltaTime;

        Vector3 tip = tipStart + startVelocity * flightTime + 0.5f * gravity * flightTime * flightTime;
        Vector3 velocity = startVelocity + gravity * flightTime;

        // Impatto: qualcosa tra la punta del frame scorso e quella di adesso?
        if (TryFindHit(previousTip, tip, out RaycastHit hit))
        {
            PlaceArrow(hit.point, velocity);
            HandleHit(hit);
            return;
        }

        PlaceArrow(tip, velocity);
        previousTip = tip;

        if (flightTime > maxFlightTime)
        {
            // Freccia che non ha colpito nulla (es. scoccata verso il cielo): il tentativo va
            // comunque registrato, come tiro fuori bersaglio, perche' il log deve contenere TUTTI
            // i tentativi della sessione.
            flying = false;
            if (ScoreManager.Instance != null)
            {
                ScoreManager.Instance.RegisterHit(0, false, -1f, 0f, 0f, prepTime,
                                                  shot.valid ? shot.aimStabilityCm : -1f);
            }
            Destroy(gameObject);
        }
    }

    // Posiziona la freccia in modo che la punta sia in "tipPosition" e l'asta segua la direzione del volo.
    void PlaceArrow(Vector3 tipPosition, Vector3 velocity)
    {
        Quaternion rotation = alignToVelocity && velocity.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(velocity)
            : launchRotation;
        Vector3 center = tipPosition - (rotation * Vector3.forward) * tipOffset;
        transform.SetPositionAndRotation(center, rotation);
    }

    bool TryFindHit(Vector3 from, Vector3 to, out RaycastHit closest)
    {
        closest = default;
        Vector3 segment = to - from;
        float length = segment.magnitude;
        if (length < 1e-5f) return false;

        int count = Physics.RaycastNonAlloc(from, segment / length, hits, length,
                                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        bool found = false;
        float best = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Collider c = hits[i].collider;
            if (c == null || ignoredColliders.Contains(c) || c.transform.IsChildOf(transform)) continue;
            if (hits[i].distance < best)
            {
                best = hits[i].distance;
                closest = hits[i];
                found = true;
            }
        }
        return found;
    }

    void HandleHit(RaycastHit hit)
    {
        hasHit = true;
        flying = false;

        Transform hitTransform = hit.collider.transform;
        Vector3 hitPoint = hit.point;

        int score = 0;
        bool hitTargetFace = hitTransform.CompareTag("TargetFace");
        float distanceFromCenter = -1f;
        float localX = 0f;
        float localY = 0f;

        if (hitTargetFace)
        {
            // Il bersaglio e' un quad 1x1 (prima della scala): converto il punto nel suo
            // spazio locale per misurare la distanza dal centro (origine).
            Vector3 local = hitTransform.InverseTransformPoint(hitPoint);
            localX = local.x;
            localY = local.y;
            distanceFromCenter = Mathf.Sqrt(local.x * local.x + local.y * local.y);
            float radiusFraction = distanceFromCenter / 0.5f;
            if (radiusFraction < 1f)
            {
                int ring = Mathf.Clamp(Mathf.FloorToInt(10f * (1f - radiusFraction)), 0, 9);
                score = ring + 1;
            }
        }

        if (ScoreManager.Instance != null)
        {
            ScoreManager.Instance.RegisterHit(score, hitTargetFace, distanceFromCenter, localX, localY, prepTime,
                                              shot.valid ? shot.aimStabilityCm : -1f);
        }

        if (AimDebugVisuals.Instance != null)
        {
            AimDebugVisuals.Instance.RegisterImpact(hitPoint, hit.normal, hitTargetFace, score,
                                                    hit.collider.name, shot);
        }

        // La freccia resta conficcata dov'e' (non diventa figlia del bersaglio: TargetFace ha
        // una scala non uniforme che deformerebbe l'asta).
        Destroy(gameObject, 20f);
    }

    // Scia visibile: mostra il percorso REALE della freccia (utile in taratura).
    void AddTrail()
    {
        TrailRenderer trail = gameObject.AddComponent<TrailRenderer>();
        trail.time = 1.2f;
        trail.minVertexDistance = 0.05f;
        trail.widthCurve = AnimationCurve.Linear(0f, 0.012f, 1f, 0f);
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;

        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlit != null)
        {
            Material mat = new Material(unlit);
            mat.color = new Color(0.4f, 1f, 1f);
            trail.material = mat;
        }
    }

    static void SetLayerRecursively(Transform root, int layer)
    {
        root.gameObject.layer = layer;
        foreach (Transform child in root)
        {
            SetLayerRecursively(child, layer);
        }
    }
}
