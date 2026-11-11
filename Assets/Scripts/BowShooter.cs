using UnityEngine;
using UnityEngine.InputSystem;

// Tieni premuto il tasto/bottone di lancio per caricare il tiro: piu' a lungo lo tieni premuto,
// piu' la freccia parte veloce, fino a un massimo. Rilascia per scoccare.
//
// L'input e' letto da una singola Input Action (fireAction), cosi' lo stesso codice
// funziona sia su PC (binding da tastiera) sia su visore VR (binding dal trigger del
// controller XR): basta che l'azione collegata nell'Inspector abbia entrambi i binding.

public class BowShooter : MonoBehaviour
{

    public GameObject arrowPrefab;
    public Transform spawnPoint;

    [Header("Input")]
    [Tooltip("Azione di lancio: collega qui un'InputAction con un binding da tastiera (es. <Keyboard>/space) e uno dal controller XR (es. <XRController>/triggerButton), cosi' funziona sia su PC che nel visore senza bisogno di codice separato.")]
    public InputActionReference fireAction;

    [Header("Carica del tiro")]
    public float minLaunchSpeed = 30f;
    public float maxLaunchSpeed = 50f;
    public float timeToMaxCharge = 1.5f;
    public float cooldown = 0.5f;

    [Header("Stato(sola lettura)")]
    [Range(0f,1f)]
    public float currentCharge01;

    float cooldownTimer;
    bool isCharging;
    float chargeStartTime;

    void OnEnable()
    {
        if (fireAction != null && fireAction.action != null)
        {
            fireAction.action.Enable();
        }
    }

    void OnDisable()
    {
        if (fireAction != null && fireAction.action != null)
        {
            fireAction.action.Disable();
        }
    }

    // Update is called once per frame
    void Update()
    {

        if(!GameModeSelector.GameStarted) return;

        // Sessione finita o tiri esauriti (SessionConfig.shotsPerSession): non si tira piu'.
        if (SessionManager.Instance != null && !SessionManager.Instance.CanShoot)
        {
            isCharging = false;
            currentCharge01 = 0f;
            return;
        }
        
        cooldownTimer -= Time.deltaTime;

        if (fireAction == null || fireAction.action == null) return;
        InputAction action = fireAction.action;

        if (action.WasPressedThisFrame() && cooldownTimer <= 0f)
        {
            // Nel visore, se il laser destro sta puntando il pannello di taratura il grilletto
            // serve a cliccare la UI: in quel caso non si carica nessun tiro.
            bool pointingAtUI = ArrowAimController.Instance != null && ArrowAimController.Instance.IsRightLaserOverUI();
            if (!pointingAtUI)
            {
                isCharging = true;
                chargeStartTime = Time.time;
            }
        }
        if (isCharging)
        {
            float held = Time.time - chargeStartTime;
            currentCharge01 = timeToMaxCharge > 0f ? Mathf.Clamp01(held / timeToMaxCharge) : 1f;
        }

        if (action.WasReleasedThisFrame() && isCharging)
        {
            float speed = Mathf.Lerp(minLaunchSpeed, maxLaunchSpeed, currentCharge01);
            float prepTime = Time.time - chargeStartTime;
            Shoot(speed, prepTime);
            isCharging = false;
            currentCharge01 = 0f;
            cooldownTimer = cooldown;
        }
    }
    void Shoot(float speed, float prepTime)
    {
        if (arrowPrefab == null || spawnPoint == null) return;

        // Ricalcola la mira ADESSO, con la velocita' reale di questo tiro: la direzione di
        // spawnPoint e' quindi quella esatta dell'istante del rilascio.
        if (ArrowAimController.Instance != null)
        {
            ArrowAimController.Instance.PrepareShot(speed);
        }

        if (SessionManager.Instance != null)
        {
            SessionManager.Instance.RegisterShotFired();
        }

        GameObject arrow = Instantiate(arrowPrefab, spawnPoint.position, spawnPoint.rotation);
        ArrowController controller = arrow.GetComponent<ArrowController>();
        if (controller != null)
        {
            controller.Launch(spawnPoint.forward * speed, prepTime);
        }
    }
}
