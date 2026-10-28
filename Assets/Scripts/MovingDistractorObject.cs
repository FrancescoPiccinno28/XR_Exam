using UnityEngine;

// Muove un oggetto distrattore in linea retta da "from" a "to", in coordinate del MONDO,
// a velocita' costante, e lo distrugge all'arrivo.
//
// Prima la traiettoria era espressa rispetto alla camera e ricalcolata ad ogni frame
// (anchor.TransformPoint): l'oggetto seguiva ogni movimento della testa invece di
// attraversare la scena. Ora i due estremi vengono decisi una sola volta, al momento della
// comparsa (MovingDistractorSpawner), e poi restano fissi.
public class MovingDistractorObject : MonoBehaviour
{
    Vector3 from;
    Vector3 to;
    float duration;
    float t;

    public void Init(Vector3 worldFrom, Vector3 worldTo, float speed)
    {
        from = worldFrom;
        to = worldTo;
        duration = Vector3.Distance(from, to) / Mathf.Max(0.01f, speed);
        t = 0f;
        transform.position = from;
    }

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
