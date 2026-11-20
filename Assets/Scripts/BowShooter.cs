using UnityEngine;
using UnityEngine.InputSystem;

// Carica e scocca la freccia: tenendo premuto il tasto di lancio la velocita' cresce
// fino al massimo; al rilascio parte il tiro. fireAction ha i binding sia per tastiera sia per il controller XR.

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

    float cooldownTimer;   // tempo prima di poter caricare un nuovo tiro
    bool isCharging;
    float chargeStartTime; // inizio della pressione (= inizio della preparazione)

    // Abilita e disabilita l'azione di input insieme al componente.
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

    // Gestisce carica e rilascio del tiro.
    void Update()
    {

        if(!GameModeSelector.GameStarted) return;

        // Sessione finita o tiri esauriti: non si tira piu'.
        if (SessionManager.Instance != null && !SessionManager.Instance.CanShoot)
        {
            isCharging = false;
            currentCharge01 = 0f;
            return;
        }
        
        cooldownTimer -= Time.deltaTime;

        if (fireAction == null || fireAction.action == null) return;
        InputAction action = fireAction.action;

        // Pressione: inizia la carica.
        if (action.WasPressedThisFrame() && cooldownTimer <= 0f)
        {
            // Se il laser destro punta un pannello, il grilletto clicca la UI e non carica.
            bool pointingAtUI = ArrowAimController.Instance != null && ArrowAimController.Instance.IsRightLaserOverUI();
            if (!pointingAtUI)
            {
                isCharging = true;
                chargeStartTime = Time.time;
            }
        }
        // Carica 0..1 in base al tempo di pressione.
        if (isCharging)
        {
            float held = Time.time - chargeStartTime;
            currentCharge01 = timeToMaxCharge > 0f ? Mathf.Clamp01(held / timeToMaxCharge) : 1f;
        }

        // Rilascio: velocita' in base alla carica, poi scocca.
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
    // Crea la freccia e la lancia con la velocita' calcolata.
    void Shoot(float speed, float prepTime)
    {
        if (arrowPrefab == null || spawnPoint == null) return;

        // Ricalcola la mira con la velocita' di questo tiro, all'istante del rilascio.
        if (ArrowAimController.Instance != null)
        {
            ArrowAimController.Instance.PrepareShot(speed);
        }

        // Conta il tiro per il limite della sessione.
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
