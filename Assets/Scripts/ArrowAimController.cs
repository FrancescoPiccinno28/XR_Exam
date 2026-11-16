using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;

// =====================================================================================
// ArrowAimController  -  "dove punto, arriva la freccia"
// =====================================================================================
// Unico responsabile della direzione di lancio della freccia, sia nel visore sia da
// desktop. (Prima si chiamava DesktopAimSimulator: e' lo stesso componente nella scena,
// rinominato perche' ora gestisce entrambe le modalita'.)
//
// IDEA DI FONDO (identica per visore e desktop):
//   1. Si prende il RAGGIO DI MIRA:
//        - visore:  il laser del Near-Far Interactor destro, esattamente come viene
//                   disegnato (origine "stabilizzata" curveOrigin, vedi sotto);
//        - desktop: il raggio che parte dalla camera e passa per il cursore del mouse.
//   2. Si calcola il PUNTO MIRATO = dove quel raggio incrocia la superficie anteriore
//      del bersaglio (la faccia del BoxCollider di TargetFace, cioe' esattamente dove
//      il laser si ferma).
//   3. ArrowSpawnPoint viene orientato DALLA SUA POSIZIONE VERSO IL PUNTO MIRATO.
//
// Il punto 3 e' cio' che rende la mira esatta: non importa dove si trovi ArrowSpawnPoint
// rispetto al laser (pochi centimetri, mezzo metro...), la freccia parte comunque lungo
// la retta che passa per il punto mirato. Senza gravita' lo colpisce esattamente; con la
// gravita' scende di una quantita' che dipende solo da distanza e velocita' (il punto blu
// mostra in anticipo dove arrivera').
//
// PERCHE' IL LASER "STABILIZZATO": XR Interaction Toolkit non disegna il laser dal
// controller grezzo, ma da un'ancora che segue il controller con uno smorzamento di
// posizione/angolo (riduce il tremolio della mano). Se la freccia seguisse il controller
// grezzo e il laser quello stabilizzato, punterebbero in direzioni diverse. Usando
// curveOrigin la freccia segue esattamente il laser che vedi.
//
// Tutti i parametri sono regolabili dal vivo: nell'Inspector (Play mode) oppure dal
// pannello di taratura nel visore (AimTuningPanel). I segni colorati sul bersaglio li
// disegna AimDebugVisuals.
// =====================================================================================
[DefaultExecutionOrder(100)] // gira dopo XR Interaction Toolkit: usa le pose gia' aggiornate del frame
public class ArrowAimController : MonoBehaviour
{
    public static ArrowAimController Instance { get; private set; }

    // Gravita' effettivamente applicata alle frecce (ArrowController la applica a mano).
    public static Vector3 EffectiveGravity =>
        Physics.gravity * (Instance != null ? Instance.arrowGravityScale : 1f);

    [Header("Riferimenti")]
    [Tooltip("Lo stesso ArrowSpawnPoint usato da BowShooter (figlio del Right Controller).")]
    public Transform arrowSpawnPoint;

    [Tooltip("Solo desktop: camera da cui parte il raggio del mouse. Se vuoto usa Camera.main.")]
    public Camera referenceCamera;

    [Tooltip("La faccia del bersaglio (TargetFace). Il piano di mira e' la faccia anteriore del suo BoxCollider.")]
    public Transform targetFace;

    [Tooltip("Il Near-Far Interactor della mano DESTRA (il laser). Se vuoto viene trovato da solo nel rig XR.")]
    public NearFarInteractor rightNearFarInteractor;

    [Tooltip("Il BowShooter (serve per la velocita' di lancio). Se vuoto viene trovato da solo.")]
    public BowShooter bowShooter;

    [Header("Punto di sparo: posizione di ArrowSpawnPoint rispetto al controller destro (metri)")]
    [Tooltip("Destra (+) / sinistra (-) rispetto al controller.")]
    [Range(-0.3f, 0.3f)] public float spawnOffsetX = 0f;
    [Tooltip("Su (+) / giu' (-) rispetto al controller.")]
    [Range(-0.3f, 0.3f)] public float spawnOffsetY = 0f;
    [Tooltip("Avanti (+) / indietro (-) rispetto al controller.")]
    [Range(-0.3f, 0.5f)] public float spawnOffsetZ = 0.08f;

    [Header("Mira")]
    [Tooltip("true = segue il laser esattamente come e' disegnato (consigliato). false = segue il controller grezzo, senza smorzamento.")]
    public bool useStabilizedLaser = true;

    [Tooltip("Correzione manuale orizzontale in gradi (+ = destra). Di norma 0: serve solo se vuoi spostare di proposito tutti i tiri.")]
    [Range(-10f, 10f)] public float manualYawOffsetDeg = 0f;

    [Tooltip("Correzione manuale verticale in gradi (+ = in alto). Di norma 0.")]
    [Range(-10f, 10f)] public float manualPitchOffsetDeg = 0f;

    [Tooltip("true = calcola l'angolo di lancio balistico in modo che la freccia arrivi ESATTAMENTE sul mirino anche con la gravita' (la caduta non si vede piu'). false = tiro dritto verso il mirino, la gravita' lo fa scendere.")]
    public bool compensateGravity = false;

    [Header("Fisica della freccia")]
    [Tooltip("0 = nessuna gravita' (la freccia arriva esattamente sul mirino), 1 = gravita' reale.")]
    [Range(0f, 1f)] public float arrowGravityScale = 1f;

    [Tooltip("La freccia ignora i collider del rig XR (il CharacterController che avvolge il corpo del giocatore). Senza questo, una freccia che nasce vicino al viso puo' essere deviata dalla fisica nell'istante dello sparo.")]
    public bool ignorePlayerRigCollisions = true;

    [Tooltip("La freccia ruota durante il volo seguendo la traiettoria (la punta va avanti e si conficca con l'angolo giusto).")]
    public bool alignArrowToVelocity = true;

    [Tooltip("Scia azzurra dietro ogni freccia: mostra il percorso reale (utile in taratura).")]
    public bool showArrowTrail = true;

    [Header("Debug visivo (segni piatti sulla superficie del bersaglio)")]
    // Strumenti di taratura: spenti di default per le sessioni e la build, ma lasciati nel
    // codice per poterli riaccendere (dall'Inspector o, per il pannello, con X / T).
    [Tooltip("Disco ROSSO: il punto mirato (dove il laser tocca il bersaglio).")]
    public bool showAimMarker = false;
    [Tooltip("Disco BLU: dove arrivera' la freccia se la rilasci ADESSO (con la gravita' e la carica attuale).")]
    public bool showPredictedImpactMarker = false;
    [Tooltip("Dischi GIALLI: dove sono arrivate davvero le ultime frecce.")]
    public bool showImpactMarkers = false;
    [Range(0.01f, 0.2f)] public float markerSize = 0.06f;
    [Tooltip("Mostra il pannello di taratura (tasto X del controller sinistro, o T da tastiera, per mostrarlo/nasconderlo).")]
    public bool showTuningPanel = false;

    [Header("Solo desktop")]
    public bool autoCreateReticle = true;

    [Header("Stabilita' della mira (per il log dei tiri)")]
    [Tooltip("Finestra, in secondi prima del rilascio, su cui si misura quanto oscilla il punto mirato sul bersaglio.")]
    public float aimStabilityWindowSeconds = 1f;
    [Tooltip("Campioni minimi nella finestra per considerare valida la misura.")]
    public int aimStabilityMinSamples = 5;

    // ---------------- Stato (sola lettura per gli altri script) ----------------
    public bool HasAimPoint { get; private set; }
    public Vector3 AimPoint { get; private set; }
    public bool HasTargetPlane { get; private set; }
    public Vector3 TargetPlanePoint { get; private set; }
    public Vector3 TargetPlaneNormal { get; private set; } // rivolta verso chi tira
    public bool HasPredictedImpact { get; private set; }
    public Vector3 PredictedImpact { get; private set; }
    public float CurrentLaunchSpeed { get; private set; }
    public Collider[] PlayerRigColliders { get; private set; }
    public float ArrowTipOffset { get; private set; } = 0.35f;

    // Fotografia dell'istante dello sparo, usata per misurare l'errore dopo l'impatto.
    public struct ShotRecord
    {
        public bool valid;
        public bool hadAimPoint;
        public Vector3 aimPoint;
        public bool hadPrediction;
        public Vector3 predictedImpact;
        public float speed;
        public Vector3 launchPosition;
        public bool hadHead;
        public Vector3 launchRelativeToHead; // x = destra, y = su, z = avanti, in metri, rispetto agli occhi
        public float aimStabilityCm;         // dispersione RMS del punto mirato prima del rilascio (cm); -1 = non misurabile
    }

    struct AimSample
    {
        public float time;
        public Vector3 point;
    }
    readonly List<AimSample> aimSamples = new List<AimSample>();
    public ShotRecord LastShot { get; private set; }

    BoxCollider targetBox;
    float nextInteractorSearchTime;

    // Mirino 2D (solo desktop)
    GameObject reticleCanvasGO;
    RectTransform reticleRect;
    Image reticleImage;

    // Valori iniziali, per il tasto "Ripristina"
    struct TuningSnapshot
    {
        public float sx, sy, sz, yaw, pitch, gravityScale, markerSize, minSpeed, maxSpeed;
        public bool stabilized, compensate, ignoreRig, align, trail, showAim, showPredicted, showImpacts;
    }
    TuningSnapshot defaults;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    void Start()
    {
        if (bowShooter == null) bowShooter = FindAnyObjectByType<BowShooter>();
        if (referenceCamera == null) referenceCamera = Camera.main;

        // Tutti i collider del rig XR (in particolare il CharacterController del corpo).
        if (arrowSpawnPoint != null)
        {
            PlayerRigColliders = arrowSpawnPoint.root.GetComponentsInChildren<Collider>(true);
        }

        // Distanza tra il centro della freccia e la sua punta, letta dal prefab.
        if (bowShooter != null && bowShooter.arrowPrefab != null)
        {
            CapsuleCollider capsule = bowShooter.arrowPrefab.GetComponent<CapsuleCollider>();
            if (capsule != null && capsule.direction == 2)
            {
                ArrowTipOffset = capsule.center.z + capsule.height * 0.5f;
            }
        }

        CaptureDefaults();

        // Strumenti di taratura (creati a runtime: non serve aggiungerli alla scena).
        if (GetComponent<AimDebugVisuals>() == null) gameObject.AddComponent<AimDebugVisuals>();
        if (GetComponent<AimTuningPanel>() == null) gameObject.AddComponent<AimTuningPanel>();
    }

    void Update()
    {
        float previewSpeed = bowShooter != null
            ? Mathf.Lerp(bowShooter.minLaunchSpeed, bowShooter.maxLaunchSpeed, bowShooter.currentCharge01)
            : 50f;

        ApplySpawnOffset();
        UpdateAim(previewSpeed);
        SampleAimPoint();
        UpdateDesktopReticle();
    }

    // ---------------- Stabilita' della mira ----------------

    // Memorizza il punto mirato (sul piano del bersaglio) degli ultimi secondi.
    void SampleAimPoint()
    {
        float now = Time.time;
        if (HasAimPoint) aimSamples.Add(new AimSample { time = now, point = AimPoint });

        float oldest = now - Mathf.Max(0.1f, aimStabilityWindowSeconds);
        int remove = 0;
        while (remove < aimSamples.Count && aimSamples[remove].time < oldest) remove++;
        if (remove > 0) aimSamples.RemoveRange(0, remove);
    }

    // Dispersione del punto mirato nella finestra prima del rilascio: radice della media dei
    // quadrati delle distanze dal punto medio, in centimetri. Piu' e' bassa, piu' la mira era
    // ferma. -1 se nella finestra ci sono troppo pochi campioni (es. laser fuori dal bersaglio).
    public float ComputeAimStabilityCm()
    {
        if (aimSamples.Count < Mathf.Max(2, aimStabilityMinSamples)) return -1f;

        Vector3 mean = Vector3.zero;
        foreach (AimSample s in aimSamples) mean += s.point;
        mean /= aimSamples.Count;

        float sumSq = 0f;
        foreach (AimSample s in aimSamples) sumSq += (s.point - mean).sqrMagnitude;
        return Mathf.Sqrt(sumSq / aimSamples.Count) * 100f;
    }

    // Chiamato da BowShooter nell'istante esatto dello sparo, PRIMA di creare la freccia:
    // ricalcola la mira con la velocita' reale del tiro, cosi' non dipende dall'ordine in cui
    // Unity esegue gli Update dei vari script.
    public void PrepareShot(float speed)
    {
        ApplySpawnOffset();
        UpdateAim(speed);

        LastShot = new ShotRecord
        {
            valid = true,
            hadAimPoint = HasAimPoint,
            aimPoint = AimPoint,
            hadPrediction = HasPredictedImpact,
            predictedImpact = PredictedImpact,
            speed = speed,
            launchPosition = arrowSpawnPoint != null ? arrowSpawnPoint.position : Vector3.zero,
            hadHead = Camera.main != null && arrowSpawnPoint != null,
            launchRelativeToHead = Camera.main != null && arrowSpawnPoint != null
                ? Camera.main.transform.InverseTransformPoint(arrowSpawnPoint.position)
                : Vector3.zero,
            aimStabilityCm = ComputeAimStabilityCm()
        };
    }

    // true se nel visore il laser destro sta puntando un elemento UI (es. il pannello di
    // taratura): in quel caso il grilletto serve a cliccare la UI, non a tirare.
    public bool IsRightLaserOverUI()
    {
        if (!UnityEngine.XR.XRSettings.isDeviceActive || rightNearFarInteractor == null) return false;
        return rightNearFarInteractor.TryGetUIModel(out TrackedDeviceModel model) && model.currentRaycast.isValid;
    }

    void ApplySpawnOffset()
    {
        if (arrowSpawnPoint != null)
        {
            arrowSpawnPoint.localPosition = new Vector3(spawnOffsetX, spawnOffsetY, spawnOffsetZ);
        }
    }

    void UpdateAim(float speed)
    {
        CurrentLaunchSpeed = speed;
        UpdateTargetPlane();

        bool vr = UnityEngine.XR.XRSettings.isDeviceActive;
        Ray aimRay;
        bool hasRay = vr ? TryGetLaserRay(out aimRay) : TryGetMouseRay(out aimRay);

        // 1-2) punto mirato = raggio di mira intersecato con la faccia anteriore del bersaglio
        HasAimPoint = false;
        if (hasRay && HasTargetPlane)
        {
            Plane plane = new Plane(TargetPlaneNormal, TargetPlanePoint);
            if (plane.Raycast(aimRay, out float enter) && enter > 0f)
            {
                AimPoint = aimRay.GetPoint(enter);
                HasAimPoint = true;
            }
        }

        if (arrowSpawnPoint == null) return;

        // 3) direzione dalla posizione reale di ArrowSpawnPoint verso il punto mirato
        Vector3 direction;
        if (HasAimPoint)
        {
            direction = AimPoint - arrowSpawnPoint.position;
            if (compensateGravity)
            {
                Vector3 tipStart = arrowSpawnPoint.position + direction.normalized * ArrowTipOffset;
                if (TrySolveBallisticDirection(tipStart, AimPoint, speed, out Vector3 ballistic))
                {
                    direction = ballistic;
                }
            }
        }
        else if (hasRay)
        {
            // Il raggio non tocca il bersaglio: la freccia segue semplicemente il raggio.
            direction = aimRay.direction;
        }
        else
        {
            direction = arrowSpawnPoint.forward;
        }

        if (direction.sqrMagnitude < 1e-8f) direction = arrowSpawnPoint.forward;

        Quaternion aimRotation = Quaternion.LookRotation(direction.normalized, Vector3.up)
            * Quaternion.Euler(-manualPitchOffsetDeg, manualYawOffsetDeg, 0f);

        // Correzione della calibrazione automatica (identita' se la calibrazione e' spenta).
        Quaternion calibration = AimCalibrationManager.Instance != null
            ? AimCalibrationManager.Instance.CalibrationOffset
            : Quaternion.identity;

        arrowSpawnPoint.rotation = calibration * aimRotation;

        if (AimCalibrationManager.Instance != null)
        {
            if (HasAimPoint) AimCalibrationManager.Instance.SetCurrentAimPoint(AimPoint);
            else AimCalibrationManager.Instance.ClearCurrentAimPoint();
        }

        // Dove arrivera' la punta della freccia se la si rilascia adesso.
        Vector3 forward = arrowSpawnPoint.forward;
        HasPredictedImpact = TryPredictImpact(arrowSpawnPoint.position + forward * ArrowTipOffset,
                                              forward * speed, out Vector3 predicted);
        PredictedImpact = predicted;
    }

    // ---------------- Raggio di mira ----------------

    bool TryGetLaserRay(out Ray ray)
    {
        if (rightNearFarInteractor == null && Time.unscaledTime >= nextInteractorSearchTime)
        {
            nextInteractorSearchTime = Time.unscaledTime + 1f;
            rightNearFarInteractor = FindRightNearFarInteractor();
        }

        Transform origin = null;
        if (rightNearFarInteractor != null)
        {
            if (useStabilizedLaser && rightNearFarInteractor.farInteractionCaster != null)
            {
                origin = rightNearFarInteractor.curveOrigin; // origine esatta del laser disegnato
            }
            if (origin == null) origin = rightNearFarInteractor.transform; // controller grezzo
        }
        if (origin == null && arrowSpawnPoint != null) origin = arrowSpawnPoint.parent;

        if (origin == null)
        {
            ray = default;
            return false;
        }

        ray = new Ray(origin.position, origin.forward);
        return true;
    }

    // Nel rig XR ci sono DUE oggetti chiamati "Near-Far Interactor" (uno per mano): si
    // sceglie quello con handedness = Right.
    NearFarInteractor FindRightNearFarInteractor()
    {
        if (arrowSpawnPoint == null) return null;

        NearFarInteractor[] all = arrowSpawnPoint.root.GetComponentsInChildren<NearFarInteractor>();
        foreach (NearFarInteractor interactor in all)
        {
            if (interactor.handedness == InteractorHandedness.Right) return interactor;
        }

        return arrowSpawnPoint.parent != null
            ? arrowSpawnPoint.parent.GetComponentInChildren<NearFarInteractor>()
            : null;
    }

    bool TryGetMouseRay(out Ray ray)
    {
        Camera cam = referenceCamera != null ? referenceCamera : Camera.main;
        if (cam == null)
        {
            ray = default;
            return false;
        }

        Vector2 mouse = Mouse.current != null
            ? Mouse.current.position.ReadValue()
            : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

        ray = cam.ScreenPointToRay(mouse);
        return true;
    }

    // ---------------- Geometria del bersaglio ----------------

    // Piano di mira = faccia del BoxCollider di TargetFace rivolta verso chi tira: e' la
    // superficie su cui si ferma il laser e su cui si conficca la punta della freccia.
    void UpdateTargetPlane()
    {
        if (targetFace == null)
        {
            HasTargetPlane = false;
            return;
        }

        if (targetBox == null) targetBox = targetFace.GetComponent<BoxCollider>();

        Vector3 normal = targetFace.forward;
        Vector3 shooter = arrowSpawnPoint != null ? arrowSpawnPoint.position : targetFace.position - normal;
        float side = Vector3.Dot(shooter - targetFace.position, normal) >= 0f ? 1f : -1f;

        Vector3 localFront = targetBox != null
            ? targetBox.center + Vector3.forward * (targetBox.size.z * 0.5f * side)
            : Vector3.zero;

        TargetPlanePoint = targetFace.TransformPoint(localFront);
        TargetPlaneNormal = normal * side;
        HasTargetPlane = true;
    }

    // Dove una traiettoria (posizione p0, velocita' v0, gravita' effettiva) incrocia il piano
    // del bersaglio: si risolve a*t^2 + b*t + c = 0 lungo la normale del piano.
    public bool TryPredictImpact(Vector3 p0, Vector3 v0, out Vector3 point)
    {
        point = Vector3.zero;
        if (!HasTargetPlane) return false;

        Vector3 n = TargetPlaneNormal;
        Vector3 g = EffectiveGravity;

        float a = 0.5f * Vector3.Dot(g, n);
        float b = Vector3.Dot(v0, n);
        float c = Vector3.Dot(p0 - TargetPlanePoint, n);

        float t;
        if (Mathf.Abs(a) < 1e-6f)
        {
            if (Mathf.Abs(b) < 1e-6f) return false;
            t = -c / b;
        }
        else
        {
            float discriminant = b * b - 4f * a * c;
            if (discriminant < 0f) return false;
            float sq = Mathf.Sqrt(discriminant);
            float t1 = (-b + sq) / (2f * a);
            float t2 = (-b - sq) / (2f * a);
            float tMin = Mathf.Min(t1, t2);
            float tMax = Mathf.Max(t1, t2);
            t = tMin > 0f ? tMin : tMax;
        }

        if (t <= 0f || t > 10f) return false;

        point = p0 + v0 * t + 0.5f * g * t * t;
        return true;
    }

    // Angolo di lancio (traiettoria bassa) per colpire "to" partendo da "from" alla velocita'
    // data, con la gravita' effettiva. false se il punto e' fuori portata.
    bool TrySolveBallisticDirection(Vector3 from, Vector3 to, float speed, out Vector3 direction)
    {
        direction = Vector3.zero;
        float g = -EffectiveGravity.y;
        if (g < 1e-4f || speed <= 0f) return false;

        Vector3 delta = to - from;
        Vector3 flat = new Vector3(delta.x, 0f, delta.z);
        float x = flat.magnitude;
        float y = delta.y;
        if (x < 1e-3f) return false;

        float v2 = speed * speed;
        float discriminant = v2 * v2 - g * (g * x * x + 2f * y * v2);
        if (discriminant < 0f) return false;

        float theta = Mathf.Atan((v2 - Mathf.Sqrt(discriminant)) / (g * x));
        direction = (flat / x) * Mathf.Cos(theta) + Vector3.up * Mathf.Sin(theta);
        return true;
    }

    // ---------------- Mirino 2D (solo desktop) ----------------

    void UpdateDesktopReticle()
    {
        bool vr = UnityEngine.XR.XRSettings.isDeviceActive;

        if (!vr && autoCreateReticle && reticleCanvasGO == null)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            BuildReticle();
        }

        if (reticleImage != null) reticleImage.enabled = !vr;

        if (!vr && reticleRect != null && Mouse.current != null)
        {
            reticleRect.position = Mouse.current.position.ReadValue();
        }
    }

    void BuildReticle()
    {
        reticleCanvasGO = new GameObject("DesktopAimReticleCanvas", typeof(RectTransform));
        Canvas canvas = reticleCanvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = reticleCanvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        GameObject dot = new GameObject("ReticleDot", typeof(RectTransform));
        dot.transform.SetParent(reticleCanvasGO.transform, false);
        reticleRect = dot.GetComponent<RectTransform>();
        reticleRect.sizeDelta = new Vector2(14f, 14f);

        reticleImage = dot.AddComponent<Image>();
        reticleImage.color = new Color(1f, 0.15f, 0.15f, 0.95f);
        reticleImage.raycastTarget = false; // non deve bloccare i click sul pannello

        Outline outline = dot.AddComponent<Outline>();
        outline.effectColor = Color.white;
        outline.effectDistance = new Vector2(1.5f, -1.5f);
    }

    // ---------------- Taratura: ripristino e stampa dei valori ----------------

    void CaptureDefaults()
    {
        defaults = new TuningSnapshot
        {
            sx = spawnOffsetX, sy = spawnOffsetY, sz = spawnOffsetZ,
            yaw = manualYawOffsetDeg, pitch = manualPitchOffsetDeg,
            gravityScale = arrowGravityScale, markerSize = markerSize,
            minSpeed = bowShooter != null ? bowShooter.minLaunchSpeed : 0f,
            maxSpeed = bowShooter != null ? bowShooter.maxLaunchSpeed : 0f,
            stabilized = useStabilizedLaser, compensate = compensateGravity,
            ignoreRig = ignorePlayerRigCollisions, align = alignArrowToVelocity, trail = showArrowTrail,
            showAim = showAimMarker, showPredicted = showPredictedImpactMarker, showImpacts = showImpactMarkers
        };
    }

    public void ResetTuningToDefaults()
    {
        spawnOffsetX = defaults.sx; spawnOffsetY = defaults.sy; spawnOffsetZ = defaults.sz;
        manualYawOffsetDeg = defaults.yaw; manualPitchOffsetDeg = defaults.pitch;
        arrowGravityScale = defaults.gravityScale; markerSize = defaults.markerSize;
        useStabilizedLaser = defaults.stabilized; compensateGravity = defaults.compensate;
        ignorePlayerRigCollisions = defaults.ignoreRig; alignArrowToVelocity = defaults.align;
        showArrowTrail = defaults.trail;
        showAimMarker = defaults.showAim; showPredictedImpactMarker = defaults.showPredicted;
        showImpactMarkers = defaults.showImpacts;
        if (bowShooter != null)
        {
            bowShooter.minLaunchSpeed = defaults.minSpeed;
            bowShooter.maxLaunchSpeed = defaults.maxSpeed;
        }
    }

    // Testo da copiare nell'Inspector a fine Play (i valori cambiati in Play mode non si salvano).
    public string DescribeTuning()
    {
        return "[Taratura mira] valori attuali da riportare nell'Inspector:\n"
            + $"ArrowAimController: spawnOffsetX={spawnOffsetX:0.000}  spawnOffsetY={spawnOffsetY:0.000}  spawnOffsetZ={spawnOffsetZ:0.000}\n"
            + $"  useStabilizedLaser={useStabilizedLaser}  manualYawOffsetDeg={manualYawOffsetDeg:0.00}  manualPitchOffsetDeg={manualPitchOffsetDeg:0.00}  compensateGravity={compensateGravity}\n"
            + $"  arrowGravityScale={arrowGravityScale:0.00}  ignorePlayerRigCollisions={ignorePlayerRigCollisions}  alignArrowToVelocity={alignArrowToVelocity}\n"
            + (bowShooter != null
                ? $"BowShooter: minLaunchSpeed={bowShooter.minLaunchSpeed:0.0}  maxLaunchSpeed={bowShooter.maxLaunchSpeed:0.0}"
                : "BowShooter: non trovato");
    }
}
