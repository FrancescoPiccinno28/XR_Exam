using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class ArrowController : MonoBehaviour
{
    [Tooltip("Secondi subito dopo il lancio in cui gli urti vengono ignorati, per evitare collisioni inopportune")]
    public float postLanuchGracePeriod = 0.05f;

    Rigidbody rb;
    bool hasHit;
    float launchTime;
    float prepTime;
    void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    // Chiamato da BowShooter al momento del rilascio, con la velocita' iniziale
    // (direzione dell'arco * velocita' accumulata durante la carica) e il tempo di
    // preparazione (quanto e' stato tenuto premuto il tasto).
    public void Launch(Vector3 initialVelocity, float prepTime)
    {
        hasHit = false;
        launchTime = Time.time;
        this.prepTime = prepTime;
        rb.isKinematic = false;
        rb.useGravity = true;
        rb.linearVelocity = initialVelocity;
    }

    void OnCollisionEnter(Collision collision)
    {
        if(hasHit) return;
        if(Time.time - launchTime < postLanuchGracePeriod) return;
        hasHit = true;

        Transform hitTransform = collision.transform;
        ContactPoint contact = collision.GetContact(0);
        Vector3 hitPoint = contact.point;

        int score = 0;
        bool hitTargetFace = hitTransform.CompareTag("TargetFace");
        float distanceFromCenter = -1f;
        float localX = 0f;
        float localY = 0f;

        if(hitTargetFace)
        {
            // Il bersaglio e' un quad 1x1 (prima della scala): converto il punto // nel suo spazio locale per misurare la distanza dal centro (origine
            Vector3 local = hitTransform.InverseTransformPoint(hitPoint);
            localX = local.x;
            localY = local.y;
            distanceFromCenter = Mathf.Sqrt(local.x * local.x + local.y * local.y);
            float radiusFraction = distanceFromCenter / 0.5f;
            if (radiusFraction < 1f)
            {
            int ring= Mathf.Clamp(Mathf.FloorToInt(10f * (1f- radiusFraction)), 0, 9);
            score = ring + 1;
            }
        }

        if(ScoreManager.Instance != null)
        {
            ScoreManager.Instance.RegisterHit(score,hitTargetFace,distanceFromCenter,localX, localY, prepTime);
        }
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.isKinematic = true;
        transform.SetParent(hitTransform,true);

        Destroy(gameObject,20f);
    }
    // Update is called once per frame
    void Update()
    {
        
    }
}
