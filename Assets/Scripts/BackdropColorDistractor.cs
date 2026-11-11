using UnityEngine;

// Distrattore: il pannello dietro al bersaglio (Stage/Backdrop) cambia colore.
//
// Come gli altri distrattori legge i comandi SOLO da ParameterDispatcher, mai dalla policy:
//  - CurrentDistractionIntensity (= attentionLevel x moltiplicatore del profilo; in Standard
//    coincide con attentionLevel) decide QUANTO e' forte l'effetto e QUANTO e' rapido;
//  - CurrentProfile decide COME cambia il colore:
//      Standard  -> gradiente continuo: il colore scorre morbidamente lungo la palette;
//      Challenge -> cambi netti: il colore salta di colpo a un altro, a intervalli casuali
//                   (piu' brevi con intensita' alta);
//      Support   -> nessun effetto: il pannello torna (gradualmente) al suo colore originale.
//
// Con intensita' 0 il pannello ha il suo colore normale; con intensita' 1 mostra i colori della
// palette pieni. In mezzo, i colori sono mescolati con quello originale.
public class BackdropColorDistractor : MonoBehaviour
{
    [Header("Riferimenti")]
    [Tooltip("Il renderer del pannello dietro al bersaglio. Se vuoto viene cercato l'oggetto chiamato 'Backdrop'.")]
    public Renderer backdropRenderer;

    [Header("Colori")]
    public Color[] palette = new Color[]
    {
        new Color(1f, 0.2f, 0.2f),
        new Color(1f, 0.6f, 0.1f),
        new Color(1f, 0.95f, 0.2f),
        new Color(0.2f, 0.9f, 0.4f),
        new Color(0.2f, 0.6f, 1f),
        new Color(0.7f, 0.3f, 1f),
    };

    [Header("Standard: gradiente continuo")]
    [Tooltip("Colori della palette attraversati al secondo, con intensita' bassa / alta.")]
    public float minGradientSpeed = 0.05f;
    public float maxGradientSpeed = 0.6f;

    [Header("Challenge: cambi netti a intervalli variabili")]
    [Tooltip("Intervallo medio tra due cambi di colore con intensita' bassa (secondi).")]
    public float maxSwitchInterval = 3f;
    [Tooltip("Intervallo medio tra due cambi di colore con intensita' alta (secondi).")]
    public float minSwitchInterval = 0.4f;
    [Tooltip("Quanto varia a caso ogni intervallo attorno a quello medio: 0.6 = dal 40% al 160%.")]
    [Range(0f, 0.9f)] public float intervalRandomness = 0.6f;

    [Header("Support / effetto spento")]
    [Tooltip("Velocita' con cui il pannello torna al suo colore originale quando l'effetto si spegne.")]
    public float returnToBaseSpeed = 1.5f;

    Material material;    // copia del materiale, solo per questo pannello
    Color baseColor;
    Color currentColor;
    float gradientPosition;
    int challengeIndex;
    float nextSwitchTime;

    // Generatore casuale PROPRIO di questo distrattore (vedi InterferenceClock): in modalita'
    // Test riparte sempre dallo stesso seme, quindi le scelte "casuali" sono riproducibili.
    System.Random rng = new System.Random();

    void Start()
    {
        if (backdropRenderer == null)
        {
            GameObject backdrop = GameObject.Find("Backdrop");
            if (backdrop != null) backdropRenderer = backdrop.GetComponent<Renderer>();
        }
        if (backdropRenderer == null)
        {
            Debug.LogWarning("[BackdropColorDistractor] Pannello 'Backdrop' non trovato: distrattore disattivato.");
            enabled = false;
            return;
        }

        // .material crea una copia del materiale per questo renderer: il file
        // StageBackdropMat nel progetto non viene mai modificato.
        material = backdropRenderer.material;
        baseColor = material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : material.color;
        RestartSequence();
        InterferenceClock.OnRestart += RestartSequence;
    }

    // Inizio del test (o avvio): nuovo generatore dal seme, colore di partenza e primo cambio
    // ricalcolati.
    void RestartSequence()
    {
        rng = InterferenceClock.CreateRandom("BackdropColor");
        if (material == null) return;
        currentColor = baseColor;
        gradientPosition = rng.Range(0f, palette.Length);
        challengeIndex = rng.Range(0, palette.Length);
        nextSwitchTime = 0f;
    }

    void Update()
    {
        if (material == null || ParameterDispatcher.Instance == null || palette.Length == 0) return;

        float intensity = Mathf.Clamp01(ParameterDispatcher.Instance.CurrentDistractionIntensity);
        AttentionProfile profile = ParameterDispatcher.Instance.CurrentProfile;

        switch (profile)
        {
            case AttentionProfile.Standard:
            {
                // Gradiente: la posizione scorre lungo la palette (piu' veloce con piu' intensita')
                // e il colore e' l'interpolazione tra due colori vicini.
                gradientPosition += Time.deltaTime * Mathf.Lerp(minGradientSpeed, maxGradientSpeed, intensity);
                gradientPosition %= palette.Length;
                int a = Mathf.FloorToInt(gradientPosition);
                int b = (a + 1) % palette.Length;
                Color gradient = Color.Lerp(palette[a], palette[b], gradientPosition - a);
                currentColor = Color.Lerp(baseColor, gradient, intensity);
                break;
            }
            case AttentionProfile.Challenge:
            {
                // Cambi netti: quando scade il timer si salta di colpo a un altro colore, e il
                // prossimo cambio avverra' dopo un intervallo casuale (piu' breve se l'intensita'
                // e' alta).
                if (InterferenceClock.Time >= nextSwitchTime)
                {
                    challengeIndex = PickDifferentIndex(challengeIndex);
                    float meanInterval = Mathf.Lerp(maxSwitchInterval, minSwitchInterval, intensity);
                    nextSwitchTime = InterferenceClock.Time + meanInterval * rng.Range(1f - intervalRandomness, 1f + intervalRandomness);
                }
                currentColor = Color.Lerp(baseColor, palette[challengeIndex], intensity);
                break;
            }
            default:
            {
                // Support: nessuna distrazione, ritorno graduale al colore originale.
                currentColor = Color.Lerp(currentColor, baseColor, Time.deltaTime * returnToBaseSpeed);
                break;
            }
        }

        ApplyColor(currentColor);
    }

    int PickDifferentIndex(int current)
    {
        if (palette.Length < 2) return 0;
        int next = rng.Range(0, palette.Length - 1);
        return next >= current ? next + 1 : next; // mai lo stesso colore di prima
    }

    void ApplyColor(Color color)
    {
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        else material.color = color;
    }

    // Interruttore dell'operatore (DistractorControlPanel): disattivando il componente il
    // pannello torna subito al suo colore originale.
    void OnDisable()
    {
        if (material == null) return;
        currentColor = baseColor;
        ApplyColor(baseColor);
    }

    void OnDestroy()
    {
        InterferenceClock.OnRestart -= RestartSequence;
        if (material != null)
        {
            ApplyColor(baseColor);
            Destroy(material);
        }
    }
}
