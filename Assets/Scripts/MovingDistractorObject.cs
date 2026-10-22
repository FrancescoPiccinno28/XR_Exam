using UnityEngine;

public class MovingDistractorObject : MonoBehaviour
{
    Transform anchor;
    Vector3 fromLocal;
    Vector3 toLocal;
    float speed;
    float t;

    public void Init(Transform anchor, Vector3 fromLocal,Vector3 toLocal,float speed)
    {
        this.anchor = anchor;
        this.fromLocal = fromLocal;
        this.toLocal = toLocal;
        this.speed = speed;
        t = 0f;
    }

    void Update()
    {
        if(anchor == null)
        {
            Destroy(gameObject);
            return;
        }
        float totalDistance = Vector3.Distance(fromLocal,toLocal);
        float duration = totalDistance / Mathf.Max(0.01f,speed);
        t+= Time.deltaTime / duration;

        Vector3 local = Vector3.Lerp(fromLocal,toLocal,t);
        transform.position = anchor.TransformPoint(local);

        if(t >= 1f)
        {
            Destroy(gameObject);
        }
    }
}
