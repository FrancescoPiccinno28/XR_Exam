using System.Collections.Generic;
using UnityEngine;

// Volo, impatto e punteggio di una freccia. La traiettoria e' calcolata a ogni frame
// (punta = p0 + v0*t + 1/2*g*t^2) e l'impatto si cerca con un raycast tra la punta del frame
// precedente e quella attuale. Il Rigidbody e' cinematico: non si usa il motore fisico.
[RequireComponent(typeof(Rigidbody))]
public class ArrowController : MonoBehaviour
{
    [Tooltip("Secondi massimi di volo prima che una freccia che non colpisce nulla venga distrutta.")]
    public float maxFlightTime = 6f; // oltre questo tempo il tiro e' considerato perso

    const int IgnoreRaycastLayer = 2;

    Rigidbody rb;
    bool flying;
    bool hasHit;
    float prepTime;   // tempo di preparazione del tiro, per i log
    float flightTime;

    Vector3 tipStart;      // posizione della punta al lancio
    Vector3 startVelocity; // velocita' iniziale
    Vector3 gravity;       // gravita' effettiva al momento del lancio
    Vector3 previousTip;   // punta al frame precedente, per il raycast
    float tipOffset = 0.35f; // distanza tra pivot e punta
    Quaternion launchRotation;
    bool alignToVelocity = true;
    HashSet<Collider> ignoredColliders; // collider del giocatore, ignorati dal raycast
    readonly RaycastHit[] hits = new RaycastHit[16];
    ArrowAimController.ShotRecord shot; // dati di mira del tiro, per AimDebugVisuals

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.collisionDetectionMode = CollisionDetectionMode.Discrete; // (Continuous non vale per corpi cinematici)
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.None;

        EnsureStereoSafeMaterials();
    }

    // Assegna un materiale alle parti che ne sono prive: lo shader di errore nel visore
    // verrebbe disegnato in un solo occhio. Il prefab ha gia' ArrowMat; e' una sicurezza.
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

    // Chiamato da BowShooter al rilascio: imposta la traiettoria e avvia il volo.
    public void Launch(Vector3 initialVelocity, float prepTime)
    {
        this.prepTime = prepTime;

        ArrowAimController aim = ArrowAimController.Instance;
        shot = aim != null ? aim.LastShot : default;
        if (aim != null) tipOffset = aim.ArrowTipOffset;
        alignToVelocity = aim == null || aim.alignArrowToVelocity;

        // Collider del giocatore da ignorare, altrimenti la freccia lo colpirebbe appena scoccata.
        ignoredColliders = new HashSet<Collider>();
        if (aim != null && aim.ignorePlayerRigCollisions && aim.PlayerRigColliders != null)
        {
            foreach (Collider c in aim.PlayerRigColliders)
            {
                if (c != null) ignoredColliders.Add(c);
            }
        }

        // Ignore Raycast: il laser e le altre frecce non si fermano su questa freccia.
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

        // Tiro di calibrazione (solo se la calibrazione e' attiva)
        if (AimCalibrationManager.Instance != null && AimCalibrationManager.Instance.IsCalibrating)
        {
            AimCalibrationManager.Instance.RegisterCalibrationShot(tipStart, initialVelocity);
        }
    }

    // Avanza lungo la traiettoria e controlla l'impatto.
    void Update()
    {
        if (!flying || hasHit) return;

        flightTime += Time.deltaTime;

        Vector3 tip = tipStart + startVelocity * flightTime + 0.5f * gravity * flightTime * flightTime;
        Vector3 velocity = startVelocity + gravity * flightTime;

        // Impatto tra la punta del frame scorso e quella attuale?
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
            // Nessun impatto entro maxFlightTime: si registra come tiro fuori bersaglio.
            flying = false;
            if (ScoreManager.Instance != null)
            {
                ScoreManager.Instance.RegisterHit(0, false, -1f, 0f, 0f, prepTime,
                                                  shot.valid ? shot.aimStabilityCm : -1f);
            }
            Destroy(gameObject);
        }
    }

    // Punta in tipPosition e asta allineata alla direzione del volo.
    void PlaceArrow(Vector3 tipPosition, Vector3 velocity)
    {
        Quaternion rotation = alignToVelocity && velocity.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(velocity)
            : launchRotation;
        Vector3 center = tipPosition - (rotation * Vector3.forward) * tipOffset;
        transform.SetPositionAndRotation(center, rotation);
    }

    // Collider piu' vicino lungo il segmento, esclusi giocatore e oggetti Ignore Raycast.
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

    // Impatto: calcola punteggio e distanza dal centro, registra il tiro e ferma la freccia.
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
            // Punto nello spazio locale del bersaglio (quad 1x1): distanza dal centro = dall'origine.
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

        // La freccia resta dov'e' (non figlia del bersaglio, che ha scala non uniforme).
        Destroy(gameObject, 20f);
    }

    // Scia che mostra il percorso reale (taratura).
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

    // Imposta il layer a tutta la gerarchia.
    static void SetLayerRecursively(Transform root, int layer)
    {
        root.gameObject.layer = layer;
        foreach (Transform child in root)
        {
            SetLayerRecursively(child, layer);
        }
    }
}
