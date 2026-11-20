using UnityEngine;

// Oggetto distrattore che attraversa la scena in linea retta, a velocita' costante,
// tra due punti fissi del mondo; si distrugge all'arrivo.
public class MovingDistractorObject : MonoBehaviour
{
    Vector3 from;
    Vector3 to;
    float duration; // secondi per percorrere il tragitto
    float t;        // avanzamento 0..1

    // Chiamato dallo spawner alla comparsa: fissa partenza, arrivo e velocita'.
    public void Init(Vector3 worldFrom, Vector3 worldTo, float speed)
    {
        from = worldFrom;
        to = worldTo;
        duration = Vector3.Distance(from, to) / Mathf.Max(0.01f, speed);
        t = 0f;
        transform.position = from;
    }

    // Avanza lungo il tragitto e si distrugge all'arrivo.
    void Update()
    {
        if (duration <= 0f)
        {
            Destroy(gameObject);
            return;
        }

        t += Time.deltaTime / duration;
        transform.position = Vector3.Lerp(from, to, t);

        if (t >= 1f)
        {
            Destroy(gameObject);
        }
    }
}
