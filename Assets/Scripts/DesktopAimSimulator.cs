using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Orienta ArrowSpawnPoint ogni frame verso il punto che si sta mirando, cosi' la
// freccia parte esattamente verso quel punto. (Il nome "DesktopAimSimulator" e'
// storico: ora gestisce sia il desktop sia il visore.)
//
// DESKTOP (nessun visore attivo): il punto mirato e' quello indicato dal cursore
// del mouse. Il raggio parte dalla CAMERA, ma la freccia parte da ArrowSpawnPoint
// (in un'altra posizione): per evitare l'errore di parallasse si calcola il punto
// 3D reale indicato dal cursore (raggio della camera intersecato col piano del
// bersaglio) e si orienta ArrowSpawnPoint VERSO QUEL PUNTO dalla sua vera posizione.
// Un pallino rosso 2D segue esattamente il cursore.
//
// VISORE: stesso identico principio, ma il punto mirato e' quello in cui il LASER
// del Near-Far Interactor destro incrocia il bersaglio. Attenzione: il laser NON
// parte dal transform grezzo del controller - XR Interaction Toolkit lo disegna da
// un'ancora "stabilizzata" (effectiveCastOrigin / curveOrigin, con smoothing di
// posizione e angolo), che puo' differire visibilmente dalla direzione grezza del
// controller. Per questo si usa proprio curveOrigin: e' l'origine e la direzione
// esatte del laser che si vede. Poi, come da desktop, ArrowSpawnPoint viene
// orientato dalla sua vera posizione verso quel punto.
//
// In entrambi i casi sopra questa direzione si applica l'offset della calibrazione
// (AimCalibrationManager.CalibrationOffset), che compensa il resto (soprattutto la
// caduta per gravita' lungo il volo), e il punto mirato viene comunicato ad
// AimCalibrationManager (per la calibrazione e per il mirino 3D nel visore).
public class DesktopAimSimulator : MonoBehaviour
{
    [Header("Riferimenti")]
    [Tooltip("Lo stesso ArrowSpawnPoint usato da BowShooter.")]
    public Transform arrowSpawnPoint;

    [Tooltip("Camera usata per tracciare il raggio dal cursore (solo desktop). Se vuoto usa Camera.main.")]
    public Camera referenceCamera;

    [Tooltip("Il bersaglio (lo stesso TargetFace usato da AimCalibrationManager): serve a capire a quale profondita' si trova il punto mirato. Se vuoto si usa una distanza fissa.")]
    public Transform targetFace;

    [Tooltip("Il Near-Far Interactor della mano destra (quello che disegna il laser nel visore). Se vuoto viene cercato automaticamente per nome (Right_NearFarInteractor).")]
    public NearFarInteractor rightNearFarInteractor;

    [Header("Puntino di mira (solo desktop)")]
    public bool autoCreateReticle = true;

    // Distanza usata quando il raggio non incrocia il piano del bersaglio.
    const float FallbackAimDistance = 5f;

    // NOTA: lo stato XR va controllato ad ogni frame, non una volta sola in Start(): con
    // Quest Link/Air Link il visore spesso diventa "attivo" un istante DOPO Start().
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
        reticleRect.sizeDelta = new Vector2(72f, 72f);

        reticleImage = dotGO.AddComponent<Image>();
        reticleImage.color = new Color(1f, 0.15f, 0.15f, 0.95f);

        // Bordo bianco spesso per restare visibile anche su sfondi chiari/rossastri.
        Outline reticleOutline = dotGO.AddComponent<Outline>();
        reticleOutline.effectColor = Color.white;
        reticleOutline.effectDistance = new Vector2(4f, -4f);
    }

    void Update()
    {
        if (arrowSpawnPoint == null) return;

        if (UnityEngine.XR.XRSettings.isDeviceActive)
        {
            if (reticleImage != null)
            {
                reticleImage.enabled = false;
            }
            AimFromNearFarLaser();
            return;
        }

        if (!reticleBuilt)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (autoCreateReticle)
            {
                BuildReticle();
            }

            reticleBuilt = true;
        }

        if (reticleImage != null)
        {
            reticleImage.enabled = true;
        }

        AimFromMouse();
    }

    // ---------------- VISORE ----------------
    void AimFromNearFarLaser()
    {
        if (rightNearFarInteractor == null)
        {
            GameObject found = GameObject.Find("Right_NearFarInteractor");
            if (found != null)
            {
                rightNearFarInteractor = found.GetComponent<NearFarInteractor>();
            }
        }

        if (rightNearFarInteractor == null) return;

        // Origine e direzione ESATTE del laser visibile (ancora stabilizzata), non il
        // transform grezzo del controller.
        Transform laserOrigin = rightNearFarInteractor.curveOrigin;
        if (laserOrigin == null)
        {
            laserOrigin = rightNearFarInteractor.transform;
        }

        Ray laserRay = new Ray(laserOrigin.position, laserOrigin.forward);

        if (targetFace != null)
        {
            Plane targetPlane = new Plane(targetFace.forward, targetFace.position);
            if (targetPlane.Raycast(laserRay, out float enter) && enter > 0f)
            {
                AimAtPoint(laserRay.GetPoint(enter));
                return;
            }
        }

        // Il laser non incrocia il piano del bersaglio (es. puntato altrove): nessun punto
        // mirato valido, la freccia segue semplicemente la direzione del laser.
        if (AimCalibrationManager.Instance != null)
        {
            AimCalibrationManager.Instance.ClearCurrentAimPoint();
        }
        AimAtPoint(laserRay.GetPoint(FallbackAimDistance), reportToCalibration: false);
    }

    // ---------------- DESKTOP ----------------
    void AimFromMouse()
    {
        if (referenceCamera == null) return;

        Vector2 mouseScreenPos = Mouse.current != null
            ? Mouse.current.position.ReadValue()
            : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

        Ray cameraRay = referenceCamera.ScreenPointToRay(mouseScreenPos);

        // Punto 3D reale verso cui punta il cursore, alla profondita' del bersaglio: e'
        // questo che elimina l'errore di parallasse.
        Vector3 aimWorldPoint = cameraRay.GetPoint(FallbackAimDistance);
        if (targetFace != null)
        {
            Plane targetPlane = new Plane(referenceCamera.transform.forward, targetFace.position);
            if (targetPlane.Raycast(cameraRay, out float enter))
            {
                aimWorldPoint = cameraRay.GetPoint(enter);
            }
        }

        AimAtPoint(aimWorldPoint);

        if (reticleRect != null)
        {
            reticleRect.position = mouseScreenPos;
        }
    }

    // ---------------- COMUNE ----------------
    // Orienta ArrowSpawnPoint dalla SUA posizione reale verso il punto mirato (niente
    // parallasse), poi applica l'offset della calibrazione. Va rifatto ogni frame perche'
    // la rotazione viene ricalcolata da zero.
    void AimAtPoint(Vector3 aimWorldPoint, bool reportToCalibration = true)
    {
        Vector3 toAim = aimWorldPoint - arrowSpawnPoint.position;
        if (toAim.sqrMagnitude < 0.0001f) return;

        Quaternion rawAimRotation = Quaternion.LookRotation(toAim.normalized, Vector3.up);

        Quaternion calibrationOffset = AimCalibrationManager.Instance != null
            ? AimCalibrationManager.Instance.CalibrationOffset
            : Quaternion.identity;

        arrowSpawnPoint.rotation = calibrationOffset * rawAimRotation;

        if (reportToCalibration && AimCalibrationManager.Instance != null)
        {
            AimCalibrationManager.Instance.SetCurrentAimPoint(aimWorldPoint);
        }
    }
}
