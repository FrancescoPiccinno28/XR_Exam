using UnityEngine;
using UnityEngine.UI;

// Fase di calibrazione semi-automatica della mira, mostrata all'avvio dell'app:
// l'utente mira al centro del bersaglio (controller destro in VR, mouse/trackpad
// via DesktopAimSimulator da desktop), tiene premuto al massimo e spara 5 volte
// col normale BowShooter/trigger (nessuna modifica li' serve).
//
// Si parte dal presupposto che l'utente stia mirando al centro ma con una mira
// umana, quindi non perfetta: per questo si usa la MEDIA di piu' tiri (non uno
// solo) e si corregge solo se lo scostamento medio dal centro supera una soglia
// di tolleranza (missToleranceMeters). Se i tiri cadono gia' dentro la soglia,
// il sistema e' considerato gia' allineato e non tocca nulla.
//
// Se serve una correzione, si calcola quanto l'attuale direzione di lancio
// (ArrowSpawnPoint) si discosta dal centro del bersaglio e si applica una
// rotazione correttiva, cosi' che mirare al centro porti davvero la freccia
// al centro - senza dover piu' ricalibrare a mano file per file.
//
// Finita la calibrazione (corretta o gia' allineata che fosse) il gioco vero
// parte subito dopo: IsCalibrating passa a false e TargetCalibrationListener
// smette di intercettare i colpi, che da quel momento sono normali tiri di gioco.
//
// Durante la calibrazione, se si sta usando il visore, un piccolo mirino 3D
// (una sfera rossa) segue la direzione di ArrowSpawnPoint cosi' da vedere dove
// si sta puntando mentre si fanno i 5 tiri. Appena la calibrazione finisce il
// mirino viene rimosso: durante il gioco vero il visore resta libero da overlay
// (da desktop invece il mirino equivalente lo gestisce DesktopAimSimulator,
// sempre attivo, perche' li' serve anche a verificare manualmente la mira).
public class AimCalibrationManager : MonoBehaviour
{
    public static AimCalibrationManager Instance { get; private set; }

    [Header("Riferimenti")]
    [Tooltip("Il transform da cui parte la freccia (lo stesso assegnato a BowShooter.spawnPoint). La sua rotazione verra' corretta al termine della calibrazione, se necessario.")]
    public Transform arrowSpawnPoint;

    [Tooltip("Il bersaglio da colpire durante la calibrazione (il GameObject taggato TargetFace).")]
    public Transform targetFace;

    [Header("Impostazioni")]
    [Tooltip("Quanti tiri a centro bersaglio servono per calcolare la correzione.")]
    public int requiredShots = 5;

    [Tooltip("Scostamento medio dal centro (in metri) sotto il quale la mira e' considerata gia' allineata e non viene corretta: serve a non 'inseguire' la normale imprecisione di una mira umana.")]
    public float missToleranceMeters = 0.08f;

    [Header("UI")]
    [Tooltip("Se true crea da solo un Canvas con le istruzioni, come fa ScoreManager.")]
    public bool autoCreateUI = true;
    public Text instructionText;

    [Header("Mirino 3D (solo visore, solo durante la calibrazione)")]
    [Tooltip("Se true crea una piccola sfera rossa che segue la direzione di ArrowSpawnPoint mentre la calibrazione e' in corso (solo quando un visore e' attivo: da desktop il mirino lo gestisce gia' DesktopAimSimulator). Sparisce non appena la calibrazione finisce.")]
    public bool autoCreateAimMarker = true;

    // true finche' la calibrazione e' in corso: TargetCalibrationListener controlla
    // questo flag per sapere se un impatto va contato come tiro di calibrazione.
    public bool IsCalibrating { get; private set; } = true;

    // Offset di rotazione risultante dalla calibrazione, da applicare OGNI FRAME
    // in aggiunta alla direzione di mira "grezza" di chi guida l'aim da desktop
    // (DesktopAimSimulator), perche' quello script ricalcola la rotazione di
    // ArrowSpawnPoint a ogni frame da zero in base al mouse e altrimenti
    // cancellerebbe la correzione subito dopo che viene applicata.
    // In VR invece non serve leggerlo esplicitamente: la correzione sotto viene
    // scritta una sola volta su ArrowSpawnPoint, e la gerarchia dei Transform
    // (figlio del controller) la ricompone automaticamente ogni frame da sola.
    // Resta Quaternion.identity se la mira era gia' allineata.
    public Quaternion CalibrationOffset { get; private set; } = Quaternion.identity;

    int shotsRegistered;
    Vector3 hitPointSum;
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
        UpdateAimMarker();
    }

    void BuildUI()
    {
        canvasGO = new GameObject("CalibrationCanvas", typeof(RectTransform));

        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        canvasGO.AddComponent<GraphicRaycaster>();

        GameObject textGO = new GameObject("InstructionText", typeof(RectTransform));
        textGO.transform.SetParent(canvasGO.transform, false);

        RectTransform rect = textGO.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(0f, 200f);
        rect.sizeDelta = new Vector2(900f, 220f);

        instructionText = textGO.AddComponent<Text>();
        instructionText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        instructionText.fontSize = 30;
        instructionText.alignment = TextAnchor.MiddleCenter;
        instructionText.color = Color.white;
        instructionText.horizontalOverflow = HorizontalWrapMode.Wrap;
        instructionText.verticalOverflow = VerticalWrapMode.Overflow;

        Outline outline = textGO.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
        outline.effectDistance = new Vector2(2f, -2f);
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
            && arrowSpawnPoint != null
            && UnityEngine.XR.XRSettings.isDeviceActive;

        if (aimMarker.activeSelf != shouldShow)
        {
            aimMarker.SetActive(shouldShow);
        }

        if (shouldShow)
        {
            float distance = targetFace != null
                ? Vector3.Distance(arrowSpawnPoint.position, targetFace.position)
                : 3f;

            aimMarker.transform.position = arrowSpawnPoint.position + arrowSpawnPoint.forward * distance;
        }
    }

    void UpdateInstructions()
    {
        if (instructionText == null) return;

        if (IsCalibrating)
        {
            instructionText.text =
                $"CALIBRAZIONE MIRA\nMira al centro del bersaglio, tieni premuto al massimo e rilascia.\nTiro {shotsRegistered + 1} di {requiredShots}\n(se manchi del tutto il bersaglio, ripeti il tiro)";
        }
    }

    // Chiamato da TargetCalibrationListener a ogni impatto registrato sul bersaglio
    // mentre la calibrazione e' attiva.
    public void RegisterCalibrationHit(Vector3 worldHitPoint)
    {
        if (!IsCalibrating) return;

        hitPointSum += worldHitPoint;
        shotsRegistered++;

        if (shotsRegistered >= requiredShots)
        {
            FinishCalibration();
        }
        else
        {
            UpdateInstructions();
        }
    }

    void FinishCalibration()
    {
        IsCalibrating = false;

        if (aimMarker != null)
        {
            Destroy(aimMarker);
            aimMarker = null;
        }

        string resultMessage;

        if (arrowSpawnPoint != null && targetFace != null)
        {
            Vector3 averageHitPoint = hitPointSum / shotsRegistered;
            float missDistance = Vector3.Distance(averageHitPoint, targetFace.position);

            if (missDistance <= missToleranceMeters)
            {
                // La media dei tiri cade gia' dentro la soglia di tolleranza:
                // e' solo la normale imprecisione di una mira umana, non uno
                // scostamento del sistema. Non si corregge nulla.
                resultMessage = "Mira gia' allineata, nessuna correzione necessaria!";
            }
            else
            {
                // Direzione verso cui sono effettivamente finiti i tiri di calibrazione
                // (include sia il disallineamento del puntatore sia la caduta naturale
                // per gravita' a quella distanza/velocita').
                Vector3 actualDirection = (averageHitPoint - arrowSpawnPoint.position).normalized;

                // Direzione verso il centro del bersaglio: e' dove vogliamo che vada
                // la freccia quando in futuro si mira esattamente al centro.
                Vector3 desiredDirection = (targetFace.position - arrowSpawnPoint.position).normalized;

                // Ruota ArrowSpawnPoint esattamente della rotazione che porterebbe la
                // traiettoria "reale" osservata a sovrapporsi a quella "desiderata":
                // da ora in avanti, mirare al centro fa davvero arrivare la freccia al centro.
                Quaternion correction = Quaternion.FromToRotation(actualDirection, desiredDirection);
                arrowSpawnPoint.rotation = correction * arrowSpawnPoint.rotation;
                CalibrationOffset = correction;

                resultMessage = "Calibrazione completata, mira allineata!";
            }
        }
        else
        {
            resultMessage = "Calibrazione completata!";
        }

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
