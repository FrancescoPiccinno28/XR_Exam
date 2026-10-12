using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Permette di testare la mira (e quindi la calibrazione) anche senza il visore.
// Quando NON c'e' un dispositivo XR attivo (es. Play da desktop senza Quest Link
// collegato), il mouse/trackpad ruota ArrowSpawnPoint esattamente come farebbe il
// controller destro in VR, e un puntino rosso a schermo mostra dove sta puntando
// in questo momento - utile per vedere subito se la calibrazione porta davvero
// al centro del bersaglio. In VR questo script non fa nulla: la rotazione resta
// quella tracciata dal controller (piu' la calibrazione), esattamente come oggi.
public class DesktopAimSimulator : MonoBehaviour
{
    [Header("Riferimenti")]
    [Tooltip("Lo stesso ArrowSpawnPoint usato da BowShooter.")]
    public Transform arrowSpawnPoint;

    [Tooltip("Camera usata per proiettare il puntino a schermo. Se vuoto usa Camera.main.")]
    public Camera referenceCamera;

    [Header("Sensibilita' mouse/trackpad")]
    public float lookSensitivity = 0.15f;
    public float maxYawDegrees = 45f;
    public float maxPitchDegrees = 30f;

    [Header("Puntino di mira (solo desktop)")]
    public bool autoCreateReticle = true;
    public float reticleAimDistance = 5f;

    bool desktopMode;
    Quaternion baseLocalRotation;
    float yaw;
    float pitch;

    GameObject canvasGO;
    RectTransform reticleRect;
    Image reticleImage;

    void Start()
    {
        // Se nessun dispositivo XR sta renderizzando in stereo, siamo su desktop:
        // in VR questo e' sempre true e lo script resta inattivo.
        desktopMode = !UnityEngine.XR.XRSettings.isDeviceActive;

        if (arrowSpawnPoint != null)
        {
            baseLocalRotation = arrowSpawnPoint.localRotation;
        }

        if (referenceCamera == null)
        {
            referenceCamera = Camera.main;
        }

        if (desktopMode && autoCreateReticle)
        {
            BuildReticle();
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
        reticleRect.sizeDelta = new Vector2(14f, 14f);

        reticleImage = dotGO.AddComponent<Image>();
        reticleImage.color = new Color(1f, 0.15f, 0.15f, 0.9f);
    }

    void Update()
    {
        if (!desktopMode || arrowSpawnPoint == null) return;

        ReadLookInput();

        Quaternion desktopLook = Quaternion.Euler(-pitch, yaw, 0f);
        arrowSpawnPoint.localRotation = baseLocalRotation * desktopLook;

        UpdateReticle();
    }

    void ReadLookInput()
    {
        Vector2 delta = Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;

        yaw = Mathf.Clamp(yaw + delta.x * lookSensitivity, -maxYawDegrees, maxYawDegrees);
        pitch = Mathf.Clamp(pitch + delta.y * lookSensitivity, -maxPitchDegrees, maxPitchDegrees);
    }

    void UpdateReticle()
    {
        if (reticleImage == null || referenceCamera == null) return;

        Vector3 aimPoint = arrowSpawnPoint.position + arrowSpawnPoint.forward * reticleAimDistance;
        Vector3 screenPoint = referenceCamera.WorldToScreenPoint(aimPoint);

        bool visible = screenPoint.z > 0f;
        reticleImage.enabled = visible;
        if (visible)
        {
            reticleRect.position = screenPoint;
        }
    }
}
