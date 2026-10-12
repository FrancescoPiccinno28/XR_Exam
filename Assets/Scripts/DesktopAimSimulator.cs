using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Permette di testare la mira (e quindi la calibrazione) anche senza il visore.
// Quando NON c'e' un dispositivo XR attivo (es. Play da desktop senza Quest Link
// collegato), la posizione ASSOLUTA del cursore del mouse sullo schermo determina
// la direzione di mira di ArrowSpawnPoint.
//
// Il raggio dal cursore parte dalla CAMERA, ma ArrowSpawnPoint lancia da una
// posizione diversa (e' figlio del controller destro, spostato rispetto alla
// camera): usare la stessa direzione del raggio della camera come direzione di
// lancio introdurrebbe un errore di parallasse che cambia con la distanza dal
// bersaglio (tipicamente: mirare al centro fa arrivare la freccia spostata, e
// lo spostamento e' diverso punto per punto sul bersaglio). Per evitarlo si
// calcola il punto 3D reale verso cui punta il cursore (intersecando il raggio
// della camera col piano del bersaglio, cosi' la profondita' e' quella giusta),
// e si orienta ArrowSpawnPoint VERSO QUEL PUNTO a partire dalla sua vera
// posizione: cosi' mirare in un punto porta davvero (circa) la freccia in
// quel punto, qualunque sia la distanza o la zona del bersaglio.
//
// Sopra questa direzione "grezza" (gia' corretta per la parallasse) si applica
// poi l'eventuale offset della calibrazione, che si occupa del resto (piccoli
// errori residui, caduta per gravita' lungo il volo).
//
// Un puntino rosso segue esattamente il cursore, solo come mirino visivo.
//
// In VR questo script non fa nulla: la rotazione resta quella tracciata dal
// controller (piu' la calibrazione), esattamente come oggi - il controller non
// ha questo problema di parallasse, perche' la sua direzione e' tracciata
// direttamente dal dispositivo, non derivata da un raggio con un'origine diversa.
// Il mirino 3D per il visore (solo durante la calibrazione) lo gestisce invece
// AimCalibrationManager.
public class DesktopAimSimulator : MonoBehaviour
{
    [Header("Riferimenti")]
    [Tooltip("Lo stesso ArrowSpawnPoint usato da BowShooter.")]
    public Transform arrowSpawnPoint;

    [Tooltip("Camera usata per tracciare il raggio dal cursore. Se vuoto usa Camera.main.")]
    public Camera referenceCamera;

    [Tooltip("Il bersaglio (lo stesso TargetFace usato da AimCalibrationManager): serve per capire a quale profondita' si trova il punto che il cursore sta indicando, cosi' da correggere la parallasse. Se vuoto si usa una distanza fissa di 5 metri.")]
    public Transform targetFace;

    [Header("Puntino di mira (solo desktop)")]
    public bool autoCreateReticle = true;

    // NOTA IMPORTANTE: non va calcolato una sola volta in Start() e congelato - con Quest
    // Link/Air Link il dispositivo XR spesso diventa "attivo" un istante DOPO che Start() e'
    // gia' girato. Se lo si leggesse una sola volta qui, lo script potrebbe restare bloccato
    // in modalita' desktop per tutta la sessione anche quando il visore e' gia' collegato, e
    // da quel momento sovrascriverebbe ogni frame la rotazione di ArrowSpawnPoint con un
    // raggio calcolato dal mouse desktop - che in VR non ha alcun significato (da qui mire
    // impazzite/frecce sparate a caso col visore). Per questo il controllo e' ripetuto ad ogni
    // frame in Update(), cosi' lo script si disattiva da solo nel momento esatto in cui il
    // visore diventa attivo, qualunque sia il timing.
    bool reticleBuilt;

    GameObject canvasGO;
    RectTransform reticleRect;
    Image reticleImage;

    void Start()
    {
        if (referenceCamera == null)
        {
            referenceCamera = Camera.main;
        }
    }

    void BuildReticle()
    {
        canvasGO = new GameObject("DesktopAimReticleCanvas", typeof(RectTransform));

        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        canvasGO.AddComponent<GraphicRaycaster>();

        GameObject dotGO = new GameObject("ReticleDot", typeof(RectTransform));
        dotGO.transform.SetParent(canvasGO.transform, false);

        reticleRect = dotGO.GetComponent<RectTransform>();
        // Ingrandito parecchio: 32px risultava ancora troppo piccolo/poco percettibile.
        reticleRect.sizeDelta = new Vector2(72f, 72f);

        reticleImage = dotGO.AddComponent<Image>();
        reticleImage.color = new Color(1f, 0.15f, 0.15f, 0.95f);

        // Bordo bianco spesso per restare visibile anche su sfondi chiari/rossastri, dove un
        // pallino rosso pieno si confonde facilmente con lo sfondo.
        Outline reticleOutline = dotGO.AddComponent<Outline>();
        reticleOutline.effectColor = Color.white;
        reticleOutline.effectDistance = new Vector2(4f, -4f);
    }

    void Update()
    {
        // Controllo live, non una flag congelata: vedi nota sopra su reticleBuilt/Start().
        if (UnityEngine.XR.XRSettings.isDeviceActive)
        {
            // Il visore e' (ora) attivo: niente overlay desktop, la mira resta quella del
            // controller (piu' l'eventuale calibrazione), questo script non deve toccare nulla.
            if (reticleImage != null)
            {
                reticleImage.enabled = false;
            }
            return;
        }

        if (!reticleBuilt)
        {
            // Primo frame in cui siamo sicuri di essere davvero in desktop: solo ora libera e
            // mostra il cursore e crea il pallino, non prima (eviterebbe falsi positivi se il
            // visore si attiva con un frame di ritardo rispetto a Start()).
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (autoCreateReticle)
            {
                BuildReticle();
            }

            reticleBuilt = true;
        }

        if (arrowSpawnPoint == null || referenceCamera == null) return;

        Vector2 mouseScreenPos = Mouse.current != null
            ? Mouse.current.position.ReadValue()
            : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

        Ray cameraRay = referenceCamera.ScreenPointToRay(mouseScreenPos);

        // Punto 3D reale verso cui punta il cursore, alla profondita' del
        // bersaglio (non alla profondita' arbitraria di un raggio che parte
        // dalla camera): e' questo che elimina l'errore di parallasse.
        Vector3 aimWorldPoint;
        if (targetFace != null)
        {
            Plane targetPlane = new Plane(referenceCamera.transform.forward, targetFace.position);
            if (targetPlane.Raycast(cameraRay, out float enter))
            {
                aimWorldPoint = cameraRay.GetPoint(enter);
            }
            else
            {
                aimWorldPoint = cameraRay.GetPoint(5f);
            }
        }
        else
        {
            aimWorldPoint = cameraRay.GetPoint(5f);
        }

        // Direzione "grezza": da dove parte DAVVERO la freccia (ArrowSpawnPoint)
        // verso il punto che il cursore sta indicando - non la direzione del
        // raggio della camera presa cosi' com'e'.
        Vector3 rawDirection = (aimWorldPoint - arrowSpawnPoint.position).normalized;
        Quaternion rawAimRotation = Quaternion.LookRotation(rawDirection, Vector3.up);

        // Correzione della calibrazione (identita' se non ancora calcolata o se
        // la mira era risultata gia' allineata). Va applicata ogni frame qui,
        // perche' questo script ricalcola la rotazione da zero ad ogni frame.
        Quaternion calibrationOffset = AimCalibrationManager.Instance != null
            ? AimCalibrationManager.Instance.CalibrationOffset
            : Quaternion.identity;

        arrowSpawnPoint.rotation = calibrationOffset * rawAimRotation;

        // Comunica al gestore della calibrazione il punto che si sta effettivamente
        // mirando in questo momento (lo stesso punto verso cui punta il pallino 2D), cosi'
        // se la calibrazione e' in corso puo' confrontarlo con dove arriva davvero la
        // freccia, invece di assumere che si stia mirando al centro del bersaglio.
        if (AimCalibrationManager.Instance != null)
        {
            AimCalibrationManager.Instance.SetCurrentAimPoint(aimWorldPoint);
        }

        if (reticleRect != null)
        {
            reticleRect.position = mouseScreenPos;
        }
    }
}
