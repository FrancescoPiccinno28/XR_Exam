using UnityEngine;

// Fisica della singola freccia: lancio, volo, impatto e punteggio.
[RequireComponent(typeof(Rigidbody))]
public class ArrowController : MonoBehaviour
{
    [Tooltip("Secondi subito dopo il lancio in cui gli urti vengono ignorati, per evitare collisioni inopportune")]
    public float postLanuchGracePeriod = 0.05f;

    const int IgnoreRaycastLayer = 2;

    Rigidbody rb;
    Collider[] ownColliders;
    bool launched;
    bool hasHit;
    float launchTime;
    float prepTime;
    ArrowAimController.ShotRecord shot;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        ownColliders = GetComponentsInChildren<Collider>();
    }

    // Chiamato da BowShooter al momento del rilascio, con la velocita' iniziale
    // (direzione di ArrowSpawnPoint * velocita' della carica) e il tempo di preparazione.
    public void Launch(Vector3 initialVelocity, float prepTime)
    {
        launched = true;
        hasHit = false;
        launchTime = Time.time;
        this.prepTime = prepTime;

        ArrowAimController aim = ArrowAimController.Instance;
        shot = aim != null ? aim.LastShot : default;

        // 1) La freccia (lunga 70 cm, centrata sulla mano) nasce spesso gia' dentro il
        //    CharacterController che avvolge il corpo del giocatore. Senza questa riga la
        //    fisica la "spinge fuori" nel primo istante e la devia di lato o verso l'alto.
        if (aim != null && aim.ignorePlayerRigCollisions && aim.PlayerRigColliders != null)
        {
            foreach (Collider rigCollider in aim.PlayerRigColliders)
            {
                if (rigCollider == null) continue;
                foreach (Collider own in ownColliders)
                {
                    Physics.IgnoreCollision(own, rigCollider, true);
                }
            }
        }

        // 2) Layer "Ignore Raycast": il laser del controller non si ferma sulle frecce gia'
        //    conficcate nel bersaglio, ma arriva sempre fino alla superficie del bersaglio.
        SetLayerRecursively(transform, IgnoreRaycastLayer);

        // 3) Gravita' applicata a mano in FixedUpdate, cosi' la sua intensita' e' regolabile
        //    (ArrowAimController.arrowGravityScale: 0 = nessuna, 1 = reale).
        rb.isKinematic = false;
        rb.useGravity = false;
        rb.linearVelocity = initialVelocity;

        if (AimCalibrationManager.Instance != null && AimCalibrationManager.Instance.IsCalibrating)
        {
            AimCalibrationManager.Instance.RegisterCalibrationShot(transform.position, initialVelocity);
        }
    }

    void FixedUpdate()
    {
        if (!launched || hasHit || rb.isKinematic) return;

        rb.AddForce(ArrowAimController.EffectiveGravity, ForceMode.Acceleration);

        // La punta segue la traiettoria (realismo + la freccia si conficca con l'angolo giusto).
        ArrowAimController aim = ArrowAimController.Instance;
        if (aim == null || aim.alignArrowToVelocity)
        {
            Vector3 velocity = rb.linearVelocity;
            if (velocity.sqrMagnitude > 0.01f)
            {
                rb.MoveRotation(Quaternion.LookRotation(velocity));
            }
        }
    }

    void OnCollisionEnter(Collision collision)
    {
        if (hasHit) return;
        if (Time.time - launchTime < postLanuchGracePeriod) return;
        hasHit = true;

        Transform hitTransform = collision.transform;
        ContactPoint contact = collision.GetContact(0);
        Vector3 hitPoint = contact.point;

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
            ScoreManager.Instance.RegisterHit(score, hitTargetFace, distanceFromCenter, localX, localY, prepTime);
        }

        if (AimDebugVisuals.Instance != null)
        {
            AimDebugVisuals.Instance.RegisterImpact(hitPoint, contact.normal, hitTargetFace, score,
                                                    collision.collider.name, shot);
        }

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.isKinematic = true;
        // NB: la freccia NON viene piu' resa figlia del bersaglio. TargetFace ha una scala non
        // uniforme (2.25 x 2.25 x 0.4 nel mondo): un figlio ruotato sotto un genitore cosi'
        // viene deformato (stirato/inclinato) e l'asta sembra puntare altrove. Il bersaglio e'
        // fermo, quindi la freccia puo' restare semplicemente dov'e'.

        Destroy(gameObject, 20f);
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
