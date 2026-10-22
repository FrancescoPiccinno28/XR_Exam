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
        if(cam == null) return;
        bool leftToRight = Random.value >0.5f;
        float fromAngle = sideAngle * (leftToRight ? -1f:1f);
        float toAngle = sideAngle * (leftToRight ? 1f:-1f);
        float vertical = Random.Range(-verticalRange,verticalRange);

        Vector3 fromLocal = Quaternion.Euler (0f,fromAngle,0f) * Vector3.forward * distanceFromCamera+  Vector3.up * vertical;
        Vector3 toLocal = Quaternion.Euler (0f,toAngle,0f) * Vector3.forward * distanceFromCamera + Vector3.up * vertical;


        GameObject shape = Random.value > 0.5f 
            ? GameObject.CreatePrimitive (PrimitiveType.Cube)
            : GameObject.CreatePrimitive(PrimitiveType.Sphere);
        shape.name = "MovingDistractor";

        Collider col = shape.GetComponent<Collider>();
        if(col != null) Destroy(col);

        shape.transform.localScale = Vector3.one * objectSize;

        Renderer rend = shape.GetComponent<Renderer>();
        if (rend != null)
        {
            Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.color = colors[Random.Range(0,colors.Length)];
            rend.material = mat;
        }
        float speed = Mathf.Lerp (minSpeed,maxSpeed,attention);

        MovingDistractorObject mover = shape.AddComponent<MovingDistractorObject>();
        mover.Init(cam.transform,fromLocal,toLocal,speed);


    }

}
