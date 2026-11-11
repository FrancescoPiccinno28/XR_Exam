using System;
using System.Collections.Generic;
using UnityEngine;

// =====================================================================================
// AudioDistractor  -  suoni di disturbo (nessun elemento visibile)
// =====================================================================================
// A intervalli casuali fa partire un suono "da vita quotidiana" da una direzione casuale ai
// lati o alle spalle di chi tira (mai davanti): notifica, messaggio, vibrazione del telefono,
// colpi alla porta e, solo in Challenge, un allarme. I suoni sono 3D: nel visore si sentono
// arrivare da quella direzione e cambiano girando la testa.
//
// Come gli altri distrattori legge i comandi SOLO da ParameterDispatcher:
//  - CurrentDistractionIntensity (attentionLevel x profilo) decide quanto spesso e quanto forte
//    (sotto minIntensityToPlay non suona nulla);
//  - CurrentProfile: in Challenge si aggiunge l'allarme e a volte un secondo suono subito dopo
//    il primo.
//
// Il progetto non contiene file audio: i suoni vengono SINTETIZZATI via codice all'avvio
// (onde sinusoidali/quadre/rumore con inviluppi), quindi non serve importare nulla.
// =====================================================================================
public class AudioDistractor : MonoBehaviour
{
    [Header("Frequenza (guidata da CurrentDistractionIntensity)")]
    [Tooltip("Secondi medi tra due suoni con intensita' bassa / alta (ogni intervallo varia a caso del +/-40%).")]
    public float maxInterval = 12f;
    public float minInterval = 2f;
    [Range(0f, 1f)] public float minIntensityToPlay = 0.1f;

    [Header("Volume")]
    [Range(0f, 1f)] public float minVolume = 0.2f;
    [Range(0f, 1f)] public float maxVolume = 0.9f;

    [Header("Posizione dei suoni (rispetto alla testa)")]
    [Tooltip("Angolo minimo/massimo dalla direzione dello sguardo (gradi): 60-160 = ai lati e alle spalle.")]
    public Vector2 angleFromForward = new Vector2(60f, 160f);
    public Vector2 distance = new Vector2(2f, 4f);

    [Header("Solo Challenge")]
    [Tooltip("Probabilita' che a un suono ne segua subito un secondo.")]
    [Range(0f, 1f)] public float doubleSoundChance = 0.35f;

    const int SourcePoolSize = 4;

    readonly List<AudioClip> everydayClips = new List<AudioClip>();
    AudioClip alarmClip;
    AudioSource[] sources;
    int nextSource;
    float timer;
    float followUpTimer = -1f;

    // Generatore casuale PROPRIO di questo distrattore (vedi InterferenceClock): in modalita'
    // Test riparte sempre dallo stesso seme, quindi le scelte "casuali" sono riproducibili.
    System.Random rng = new System.Random();

    void Start()
    {
        BuildClips();
        BuildSources();
        RestartSequence();
        InterferenceClock.OnRestart += RestartSequence;
    }

    // Inizio del test (o avvio): nuovo generatore dal seme, suoni in corso fermati, timer da capo.
    void RestartSequence()
    {
        rng = InterferenceClock.CreateRandom("Audio");
        timer = rng.Range(minInterval, maxInterval);
        followUpTimer = -1f;
        if (sources == null) return;
        foreach (AudioSource source in sources)
        {
            if (source != null) source.Stop();
        }
    }

    void Update()
    {
        if (sources == null || ParameterDispatcher.Instance == null) return;

        float intensity = Mathf.Clamp01(ParameterDispatcher.Instance.CurrentDistractionIntensity);
        bool challenge = ParameterDispatcher.Instance.CurrentProfile == AttentionProfile.Challenge;

        // Secondo suono ravvicinato (solo Challenge).
        if (followUpTimer > 0f)
        {
            followUpTimer -= Time.deltaTime;
            if (followUpTimer <= 0f) PlayRandomSound(intensity, challenge);
        }

        timer -= Time.deltaTime;
        if (timer > 0f) return;

        if (intensity >= minIntensityToPlay)
        {
            PlayRandomSound(intensity, challenge);
            if (challenge && rng.Value() < doubleSoundChance)
            {
                followUpTimer = rng.Range(0.3f, 0.8f);
            }
        }
        timer = Mathf.Lerp(maxInterval, minInterval, intensity) * rng.Range(0.6f, 1.4f);
    }

    void PlayRandomSound(float intensity, bool challenge)
    {
        Camera cam = Camera.main;
        if (cam == null || everydayClips.Count == 0) return;
        Transform head = cam.transform;

        // Direzione casuale ai lati o alle spalle (mai davanti), riferita allo sguardo orizzontale.
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        float angle = rng.Range(angleFromForward.x, angleFromForward.y) * (rng.Value() < 0.5f ? -1f : 1f);
        Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * forward.normalized;
        Vector3 position = head.position + direction * rng.Range(distance.x, distance.y)
                           + Vector3.up * rng.Range(-0.4f, 0.6f);

        AudioClip clip = (challenge && rng.Value() < 0.3f)
            ? alarmClip
            : everydayClips[rng.Range(0, everydayClips.Count)];

        AudioSource source = sources[nextSource];
        nextSource = (nextSource + 1) % sources.Length;
        source.transform.position = position;
        source.volume = Mathf.Lerp(minVolume, maxVolume, intensity);
        source.pitch = rng.Range(0.95f, 1.05f); // piccola variazione: non sempre identico
        source.clip = clip;
        source.Play();
    }

    // Interruttore dell'operatore (DistractorControlPanel): disattivando il componente i suoni in
    // corso si interrompono e non ne partono altri.
    void OnDisable()
    {
        followUpTimer = -1f;
        if (sources == null) return;
        foreach (AudioSource source in sources)
        {
            if (source != null) source.Stop();
        }
    }

    void OnDestroy()
    {
        InterferenceClock.OnRestart -= RestartSequence;
        foreach (AudioClip clip in everydayClips) if (clip != null) Destroy(clip);
        if (alarmClip != null) Destroy(alarmClip);
    }

    // ---------------- Sorgenti audio ----------------

    void BuildSources()
    {
        sources = new AudioSource[SourcePoolSize];
        for (int i = 0; i < SourcePoolSize; i++)
        {
            GameObject go = new GameObject($"AudioDistractorSource_{i}");
            go.transform.SetParent(transform, false);
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;                       // 3D: si sente da dove si trova
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 1f;
            source.maxDistance = 15f;
            source.dopplerLevel = 0f;
            sources[i] = source;
        }
    }

    // ---------------- Sintesi dei suoni ----------------

    void BuildClips()
    {
        var noise = new System.Random(12345);

        // Notifica: due note ascendenti con decadimento.
        everydayClips.Add(MakeClip("Notifica", 0.5f, t =>
            t < 0.15f
                ? 0.6f * Sine(880f, t) * Mathf.Exp(-t * 18f)
                : 0.6f * Sine(1320f, t - 0.15f) * Mathf.Exp(-(t - 0.15f) * 10f)));

        // Messaggio: "ping" acuto.
        everydayClips.Add(MakeClip("Messaggio", 0.5f, t =>
            0.55f * Sine(1568f, t) * Mathf.Exp(-t * 9f) + 0.2f * Sine(3136f, t) * Mathf.Exp(-t * 14f)));

        // Vibrazione del telefono: ronzio grave, due impulsi.
        everydayClips.Add(MakeClip("Vibrazione", 0.9f, t =>
        {
            bool on = t < 0.35f || (t > 0.5f && t < 0.85f);
            return on ? 0.4f * (Sine(170f, t) + 0.5f * Sine(340f, t)) : 0f;
        }));

        // Colpi alla porta: due colpi sordi.
        everydayClips.Add(MakeClip("Colpi", 0.45f, t =>
        {
            float hit = t < 0.18f ? t : t - 0.18f;
            float rnd = (float)(noise.NextDouble() * 2.0 - 1.0);
            return 0.35f * rnd * Mathf.Exp(-hit * 40f) + 0.6f * Sine(90f, hit) * Mathf.Exp(-hit * 25f);
        }));

        // Allarme (solo Challenge): tre bip secchi a onda quadra.
        alarmClip = MakeClip("Allarme", 0.6f, t =>
        {
            float local = t % 0.2f;
            return local < 0.12f ? 0.3f * Mathf.Sign(Sine(1000f, t)) : 0f;
        });
    }

    static float Sine(float frequency, float t)
    {
        return Mathf.Sin(2f * Mathf.PI * frequency * t);
    }

    static AudioClip MakeClip(string name, float seconds, Func<float, float> wave)
    {
        int rate = AudioSettings.outputSampleRate;
        int samples = Mathf.CeilToInt(seconds * rate);
        float[] data = new float[samples];
        int fade = Mathf.Min(samples / 2, rate / 200); // 5 ms di sfumatura agli estremi: niente "click"
        for (int i = 0; i < samples; i++)
        {
            float value = Mathf.Clamp(wave((float)i / rate), -1f, 1f);
            if (i < fade) value *= (float)i / fade;
            if (i > samples - fade) value *= (float)(samples - i) / fade;
            data[i] = value;
        }
        AudioClip clip = AudioClip.Create(name, samples, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
