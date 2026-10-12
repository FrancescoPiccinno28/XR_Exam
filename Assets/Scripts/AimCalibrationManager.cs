using UnityEngine;
using UnityEngine.UI;

// Fase di calibrazione semi-automatica della mira, mostrata all'avvio dell'app:
// l'utente mira al centro del bersaglio (controller destro in VR, mouse/trackpad
// via DesktopAimSimulator da desktop), tiene premuto al massimo e spara, uno o
// piu' volte di seguito.
//
// A differenza di una calibrazione "a scatto unico" basata sulla media di N tiri,
// qui si usa il punto REALE verso cui si sta mirando in quel momento (non si assume
// piu' che sia il centro): in VR e' il punto in cui il raggio del Near-Far Interactor
// (lo stesso laser visibile, vedi nearFarRayOrigin) incrocia il bersaglio; da desktop
// e' lo stesso punto che DesktopAimSimulator calcola dal cursore del mouse. Qualunque
// differenza tra "dove si punta" (questo punto) e "dove arriva la freccia" e' quindi
// dovuta a un disallineamento del sistema (direzione tracciata del
// controller/mouse/laser vs direzione reale di lancio), non a un errore di mira
// dell'utente - ed e' esattamente questo scostamento che viene corretto, tiro dopo
// tiro.
//
// Per questo, AD OGNI TIRO si avvicina (non si sostituisce di colpo) la direzione di
// lancio verso il punto mirato, di una frazione (correctionGain) dell'errore
// misurato quel tiro. Si continua a sparare finche' lo scostamento non scende sotto
// la soglia di tolleranza (missToleranceMeters): a quel punto la mira e' considerata
// allineata e la calibrazione finisce. Cosi', anche se la direzione di lancio di
// partenza e' molto sbagliata, l'utente stesso - tiro dopo tiro - la corregge verso
// quella giusta, senza dover indovinarla in un colpo solo.
//
// Finita la calibrazione (allineata, o dopo troppi tentativi) il gioco vero parte
// subito dopo: IsCalibrating passa a false e i tiri successivi sono normali tiri di
// gioco.
//
// IMPORTANTE: ogni tiro di calibrazione viene registrato tramite
// RegisterCalibrationShot, chiamato da ArrowController.Launch() nel momento stesso
// dello sparo (non quando/se la freccia tocca fisicamente il bersaglio). Si calcola
// analiticamente dove la traiettoria (lancio + gravita') incrocia il piano del
// bersaglio: funziona anche se la mira e' cosi' disallineata da mancare del tutto il
// collider fisico del bersaglio - che e' esattamente la situazione in cui la
// calibrazione serve di piu', e in cui affidarsi alla sola collisione fisica farebbe
// sembrare che l'app "non rilevi" il colpo.
//
// Durante la calibrazione, se si sta usando il visore, un piccolo mirino 3D (una
// sfera rossa) segue esattamente il punto in cui il raggio del Near-Far Interactor
// incrocia il bersaglio - lo stesso punto usato per calcolare la correzione, cosi'
// quello che si vede e' davvero "dove dovrebbe arrivare la freccia". Appena la
// calibrazione finisce il mirino viene rimosso: durante il gioco vero il visore
// resta libero da overlay (da desktop invece il mirino equivalente lo gestisce
// DesktopAimSimulator, sempre attivo, perche' li' serve anche a verificare
// manualmente la mira).
public class AimCalibrationManager : MonoBehaviour
{
    public static AimCalibrationManager Instance { get; private set; }

    [Header("Riferimenti")]
    [Tooltip("Il transform da cui parte la freccia (lo stesso assegnato a BowShooter.spawnPoint). La sua rotazione viene corretta un po' ad ogni tiro di calibrazione.")]
    public Transform arrowSpawnPoint;

    [Tooltip("Il bersaglio da colpire durante la calibrazione (il GameObject taggato TargetFace).")]
    public Transform targetFace;

    [Tooltip("Il transform usato dal Near-Far Interactor della mano destra come origine del raggio di mira (lo stesso del suo Far Interaction Caster, quindi lo stesso laser che si vede nel visore). Se vuoto viene cercato automaticamente per nome (Right_NearFarInteractor) all'avvio.")]
    public Transform nearFarRayOrigin;

    [Header("Impostazioni")]
    [Tooltip("Scostamento dal punto mirato (in metri) sotto il quale la mira e' considerata allineata: la calibrazione finisce appena un tiro cade dentro questa soglia.")]
    public float missToleranceMeters = 0.08f;

    [Tooltip("Frazione (0-1) dell'errore misurato che viene corretta ad ogni tiro. 1 = corregge tutto in un colpo solo (rischia di esagerare per la normale imprecisione della mira umana); valori piu' bassi convergono in modo piu' graduale e stabile su piu' tiri.")]
    [Range(0.05f, 1f)]
    public float correctionGain = 0.75f;

    [Tooltip("Numero massimo di tiri di calibrazione prima di arrendersi e iniziare comunque il gioco (rete di sicurezza, nel caso la mira non converga mai dentro la soglia).")]
    public int maxCalibrationShots = 15;

    [Header("UI (pannello World Space sopra il bersaglio - visibile anche nel visore)")]
    [Tooltip("Se true crea da solo un Canvas con le istruzioni, come fa ScoreManager.")]
    public bool autoCreateUI = true;
    public Text instructionText;

    [Header("Mirino 3D (solo visore, solo durante la calibrazione)")]
    [Tooltip("Se true crea una piccola sfera rossa che segue il punto in cui il raggio del Near-Far Interactor incrocia il bersaglio, mentre la calibrazione e' in corso (solo quando un visore e' attivo: da desktop il mirino lo gestisce gia' DesktopAimSimulator). Sparisce non appena la calibrazione finisce.")]
    public bool autoCreateAimMarker = true;

    // true finche' la calibrazione e' in corso.
    public bool IsCalibrating { get; private set; } = true;

    // Offset di rotazione cumulativo risultante dalla calibrazione (si aggiorna un po' ad
    // ogni tiro, non solo alla fine), da applicare OGNI FRAME in aggiunta alla direzione di
    // mira "grezza" di chi guida l'aim da desktop (DesktopAimSimulator), perche' quello
    // script ricalcola la rotazione di ArrowSpawnPoint a ogni frame da zero in base al mouse
    // e altrimenti cancellerebbe la correzione subito dopo che viene applicata.
    // In VR invece non serve leggerlo esplicitamente: la stessa correzione viene anche
    // scritta via via direttamente su ArrowSpawnPoint, e la gerarchia dei Transform (figlio
    // del controller) la ricompone automaticamente ogni frame da sola.
    // Resta Quaternion.identity se non e' stata ancora applicata nessuna correzione.
    public Quaternion CalibrationOffset { get; private set; } = Quaternion.identity;

    // Punto reale verso cui si sta mirando in questo momento: aggiornato ogni frame, in VR
    // internamente (intersezione raggio del Near-Far Interactor / piano del bersaglio) e da
    // desktop da DesktopAimSimulator tramite SetCurrentAimPoint (lo stesso punto che segue
    // il suo pallino 2D sullo schermo). E' il punto in cui ci si aspetta che arrivi la
    // freccia quando si spara durante la calibrazione, e dove viene mostrato il mirino 3D.
    public Vector3 CurrentAimPoint { get; private set; }
    bool hasAimPoint;

    int shotsTaken;
    float lastMissDistance = -1f;
    GameObject canvasGO;
    GameObject aimMarker;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        if (autoCreateUI && instructionText == null)
        {
            BuildUI();
        }

        if (autoCreateAimMarker)
        {
            BuildAimMarker();
        }

        UpdateInstructions();
    }

    void Update()
    {
        if (IsCalibrating && UnityEngine.XR.XRSettings.isDeviceActive)
        {
            UpdateAimPointFromNearFarRay();
        }

        UpdateAimMarker();
    }

    // Da chiamare (tipicamente da DesktopAimSimulator, ogni frame in cui e' attivo) per
    // comunicare qual e' il punto che si sta mirando in questo momento da desktop - lo
    // stesso punto verso cui punta il pallino 2D sullo schermo.
    public void SetCurrentAimPoint(Vector3 worldPoint)
    {
        CurrentAimPoint = worldPoint;
        hasAimPoint = true;
    }

    // Calcola il punto mirato in VR: l'intersezione tra il raggio del Near-Far Interactor
    // (lo stesso laser visibile nel visore, non una ricostruzione approssimata) e il piano
    // del bersaglio.
    void UpdateAimPointFromNearFarRay()
    {
        if (nearFarRayOrigin == null)
        {
            GameObject found = GameObject.Find("Right_NearFarInteractor");
            if (found != null)
            {
                nearFarRayOrigin = found.transform;
            }
        }

        if (nearFarRayOrigin == null || targetFace == null)
        {
            hasAimPoint = false;
            return;
        }

        Plane targetPlane = new Plane(targetFace.forward, targetFace.position);
        Ray aimRay = new Ray(nearFarRayOrigin.position, nearFarRayOrigin.forward);

        if (targetPlane.Raycast(aimRay, out float enter) && enter > 0f)
        {
            SetCurrentAimPoint(aimRay.GetPoint(enter));
        }
        else
        {
            // Il raggio non incrocia il piano del bersaglio davanti a se' (es. puntato
            // completamente di lato): nessun punto mirato valido in questo frame.
            hasAimPoint = false;
        }
    }

    void BuildUI()
    {
        canvasGO = new GameObject("CalibrationCanvas", typeof(RectTransform));

        Canvas canvas = canvasGO.AddComponent<Canvas>();
        // World Space, NON Screen Space Overlay: un Canvas Screen Space Overlay non viene
        // renderizzato affatto dentro il visore (compare solo sullo schermo desktop). Un
        // Canvas World Space invece e' un vero oggetto 3D nella scena, quindi viene
        // renderizzato correttamente in stereo su entrambi gli occhi nel visore, e resta
        // visibile anche sul monitor desktop.
        canvas.renderMode = RenderMode.WorldSpace;

        RectTransform canvasRect = canvasGO.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(700f, 220f);

        PositionWorldCanvas(canvasGO.transform);
        // 1 unita' Canvas = 1 unita' mondo di default: una scala piccola converte i 700x220
        // "pixel" del RectTransform in un pannello di circa 2.5 x 0.8 metri, leggibile da
        // qualche metro di distanza senza essere enorme.
        canvasGO.transform.localScale = Vector3.one * 0.0035f;

        GameObject backgroundGO = new GameObject("Background", typeof(RectTransform));
        backgroundGO.transform.SetParent(canvasGO.transform, false);
        RectTransform bgRect = backgroundGO.GetComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.sizeDelta = Vector2.zero;
        Image bgImage = backgroundGO.AddComponent<Image>();
        bgImage.color = new Color(0f, 0f, 0f, 0.65f);

        GameObject textGO = new GameObject("InstructionText", typeof(RectTransform));
        textGO.transform.SetParent(canvasGO.transform, false);

        RectTransform rect = textGO.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.sizeDelta = Vector2.zero;

        instructionText = textGO.AddComponent<Text>();
        instructionText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        instructionText.fontSize = 34;
        instructionText.alignment = TextAnchor.MiddleCenter;
        instructionText.color = Color.white;
        instructionText.horizontalOverflow = HorizontalWrapMode.Wrap;
        instructionText.verticalOverflow = VerticalWrapMode.Overflow;

        Outline outline = textGO.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
        outline.effectDistance = new Vector2(2f, -2f);
    }

    // Posiziona il pannello ben SOPRA il bersaglio (non sovrapposto) e spostato verso chi
    // spara, rivolto verso il punto da cui si spara. Il pannello precedente stava troppo
    // vicino al piano del bersaglio (solo 0.9m sopra il centro, contro un bersaglio alto
    // circa 1.5m): da alcune angolazioni finiva dietro/dentro la sagoma del bersaglio,
    // causando sovrapposizione visiva e sfarfallio (z-fighting tra le due superfici quasi
    // complanari). Ora e' alzato di piu' e spostato fuori dal piano del bersaglio.
    void PositionWorldCanvas(Transform canvasTransform)
    {
        if (targetFace == null)
        {
            canvasTransform.position = new Vector3(0f, 2.4f, 2f);
            return;
        }

        Vector3 towardShooter = arrowSpawnPoint != null
            ? arrowSpawnPoint.position - targetFace.position
            : -targetFace.forward;
        towardShooter.y = 0f;
        if (towardShooter.sqrMagnitude > 0.0001f)
        {
            towardShooter.Normalize();
        }

        Vector3 panelPosition = targetFace.position
            + Vector3.up * 1.4f        // ben sopra il bordo superiore del bersaglio
            + towardShooter * 0.6f;    // fuori dal piano del bersaglio, verso chi spara

        canvasTransform.position = panelPosition;

        Vector3 facingSource = arrowSpawnPoint != null
            ? arrowSpawnPoint.position
            : panelPosition + Vector3.back;

        Vector3 lookDir = facingSource - panelPosition;
        lookDir.y = 0f; // resta verticale, non si inclina su/giu'
        if (lookDir.sqrMagnitude > 0.0001f)
        {
            canvasTransform.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
        }
    }

    void BuildAimMarker()
    {
        aimMarker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        aimMarker.name = "CalibrationAimMarker";

        // Non deve interferire con la fisica (collisioni con la freccia, raycast, ecc.):
        // serve solo come indicatore visivo.
        Collider markerCollider = aimMarker.GetComponent<Collider>();
        if (markerCollider != null)
        {
            Destroy(markerCollider);
        }

        aimMarker.transform.localScale = Vector3.one * 0.05f;

        Renderer markerRenderer = aimMarker.GetComponent<Renderer>();
        if (markerRenderer != null)
        {
            markerRenderer.material.color = new Color(1f, 0.15f, 0.15f, 1f);
        }

        // Visibile solo mentre e' attivo un visore: da desktop il compito e' gia'
        // di DesktopAimSimulator (il suo pallino 2D segue direttamente il mouse).
        aimMarker.SetActive(false);
    }

    void UpdateAimMarker()
    {
        if (aimMarker == null) return;

        bool shouldShow = IsCalibrating
            && UnityEngine.XR.XRSettings.isDeviceActive
            && hasAimPoint;

        if (aimMarker.activeSelf != shouldShow)
        {
            aimMarker.SetActive(shouldShow);
        }

        if (shouldShow)
        {
            // Esattamente il punto in cui il raggio del Near-Far Interactor incrocia il
            // bersaglio - lo stesso punto usato per calcolare la correzione della mira.
            aimMarker.transform.position = CurrentAimPoint;
        }
    }

    void UpdateInstructions()
    {
        if (instructionText == null) return;

        if (IsCalibrating)
        {
            string missInfo = lastMissDistance >= 0f
                ? $"\nUltimo tiro: scostamento {lastMissDistance:0.00} m dal punto mirato"
                : "";

            instructionText.text =
                $"CALIBRAZIONE MIRA\nMira al bersaglio, tieni premuto al massimo e rilascia.\nTiro {shotsTaken + 1}{missInfo}";
        }
    }

    // Chiamato da ArrowController.Launch() nel momento stesso dello sparo, mentre la
    // calibrazione e' attiva. Calcola dove la traiettoria (lancio + gravita') incrocerebbe il
    // piano del bersaglio, a prescindere dal fatto che la freccia tocchi fisicamente il
    // collider del bersaglio o lo manchi del tutto - e la confronta col punto che si stava
    // effettivamente mirando in quell'istante (il mirino 3D in VR, il cursore da desktop),
    // per avvicinare un po' la direzione di lancio verso quel punto.
    public void RegisterCalibrationShot(Vector3 launchPosition, Vector3 initialVelocity)
    {
        if (!IsCalibrating || targetFace == null || arrowSpawnPoint == null) return;

        if (!TryComputeTargetPlaneIntersection(launchPosition, initialVelocity, out Vector3 predictedPoint))
        {
            // La traiettoria non incrocia affatto il piano del bersaglio: tiro scartato,
            // non conta come tentativo di calibrazione (es. sparato quasi all'indietro).
            return;
        }

        // Punto che si stava effettivamente mirando in quell'istante (mirino 3D / laser in
        // VR, cursore da desktop). Se per qualche motivo non e' disponibile (es. il raggio
        // non incrociava il bersaglio quel frame), si ricade sul centro del bersaglio come
        // migliore ipotesi, invece di scartare il tiro.
        Vector3 desiredPoint = hasAimPoint ? CurrentAimPoint : targetFace.position;

        shotsTaken++;
        lastMissDistance = Vector3.Distance(predictedPoint, desiredPoint);

        if (lastMissDistance <= missToleranceMeters)
        {
            FinishCalibration(converged: true);
            return;
        }

        if (shotsTaken >= maxCalibrationShots)
        {
            FinishCalibration(converged: false);
            return;
        }

        ApplyIncrementalCorrection(predictedPoint, desiredPoint);
        UpdateInstructions();
    }

    // Risolve analiticamente l'intersezione tra la traiettoria (moto parabolico: lancio +
    // gravita') e il piano del bersaglio, risolvendo l'equazione quadratica in t lungo la
    // normale del piano.
    bool TryComputeTargetPlaneIntersection(Vector3 launchPosition, Vector3 initialVelocity, out Vector3 predictedPoint)
    {
        predictedPoint = Vector3.zero;

        Vector3 normal = targetFace.forward;
        Vector3 gravity = Physics.gravity;

        float a = 0.5f * Vector3.Dot(gravity, normal);
        float b = Vector3.Dot(initialVelocity, normal);
        float c = Vector3.Dot(launchPosition - targetFace.position, normal);

        float t;
        if (Mathf.Abs(a) < 0.0001f)
        {
            // Componente di gravita' lungo la normale del bersaglio trascurabile: risolvi
            // come un'equazione lineare invece che quadratica.
            if (Mathf.Abs(b) < 0.0001f) return false; // il tiro e' parallelo al piano del bersaglio
            t = -c / b;
        }
        else
        {
            float discriminant = b * b - 4f * a * c;
            if (discriminant < 0f) return false; // la traiettoria non incrocia mai il piano

            float sqrtDiscriminant = Mathf.Sqrt(discriminant);
            float t1 = (-b + sqrtDiscriminant) / (2f * a);
            float t2 = (-b - sqrtDiscriminant) / (2f * a);

            // Il primo incrocio positivo col piano e' quello che conta (se la traiettoria lo
            // riattraversasse piu' avanti, la freccia avrebbe gia' incontrato il bersaglio prima).
            if (t1 > 0f && (t2 <= 0f || t1 < t2)) t = t1;
            else if (t2 > 0f) t = t2;
            else return false;
        }

        if (t <= 0f) return false;

        predictedPoint = launchPosition + initialVelocity * t + 0.5f * gravity * t * t;
        return true;
    }

    // Avvicina la direzione di lancio verso il punto effettivamente mirato (desiredPoint) di
    // una frazione (correctionGain) dell'errore misurato - non tutto in un colpo, cosi' la
    // normale imprecisione di un singolo tiro non viene presa come oro colato, e la
    // correzione converge in modo piu' stabile su piu' tiri.
    void ApplyIncrementalCorrection(Vector3 predictedPoint, Vector3 desiredPoint)
    {
        Vector3 currentDir = (predictedPoint - arrowSpawnPoint.position).normalized;
        Vector3 desiredDir = (desiredPoint - arrowSpawnPoint.position).normalized;

        Quaternion neededCorrection = Quaternion.FromToRotation(currentDir, desiredDir);
        Quaternion partialCorrection = Quaternion.Slerp(Quaternion.identity, neededCorrection, correctionGain);

        // Composta nell'offset cumulativo, letto ogni frame da DesktopAimSimulator (che
        // altrimenti ricalcolerebbe la rotazione da zero ogni frame e cancellerebbe quanto
        // corretto finora).
        CalibrationOffset = partialCorrection * CalibrationOffset;

        // Applicata anche direttamente ad ArrowSpawnPoint: in VR niente altro ne tocca la
        // rotazione ad ogni frame (la compone da sola la gerarchia dei Transform col
        // controller), quindi questa e' la correzione che resta via via accumulata. Da
        // desktop viene comunque sovrascritta ogni frame da DesktopAimSimulator, quindi qui
        // e' ridondante ma innocua.
        arrowSpawnPoint.rotation = partialCorrection * arrowSpawnPoint.rotation;
    }

    void FinishCalibration(bool converged)
    {
        IsCalibrating = false;

        if (aimMarker != null)
        {
            Destroy(aimMarker);
            aimMarker = null;
        }

        string resultMessage = converged
            ? "Calibrazione completata, mira allineata!"
            : $"Calibrazione interrotta dopo {shotsTaken} tiri (scostamento residuo: {lastMissDistance:0.00} m). Si continua comunque.";

        if (instructionText != null)
        {
            instructionText.text = resultMessage + "\nSi inizia!";
        }

        Invoke(nameof(HideUI), 2f);
    }

    void HideUI()
    {
        if (canvasGO != null)
        {
            Destroy(canvasGO);
        }
    }
}
