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
// parte subito dopo: IsCalibrating passa a false e i tiri successivi sono
// normali tiri di gioco.
//
// IMPORTANTE: ogni tiro di calibrazione viene registrato tramite
// RegisterCalibrationShot, chiamato da ArrowController.Launch() nel momento
// stesso dello sparo (non quando/se la freccia tocca fisicamente il bersaglio).
// Si calcola analiticamente dove la traiettoria (lancio + gravita') incrocia il
// piano del bersaglio: funziona anche se la mira e' cosi' disallineata da
// mancare del tutto il collider fisico del bersaglio - che e' esattamente la
// situazione in cui la calibrazione serve di piu', e in cui affidarsi alla sola
// collisione fisica farebbe sembrare che l'app "non rilevi" il colpo.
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

    [Header("UI (pannello World Space sopra il bersaglio - visibile anche nel visore)")]
    [Tooltip("Se true crea da solo un Canvas con le istruzioni, come fa ScoreManager.")]
    public bool autoCreateUI = true;
    public Text instructionText;

    [Header("Mirino 3D (solo visore, solo durante la calibrazione)")]
    [Tooltip("Se true crea una piccola sfera rossa che segue la direzione di ArrowSpawnPoint mentre la calibrazione e' in corso (solo quando un visore e' attivo: da desktop il mirino lo gestisce gia' DesktopAimSimulator). Sparisce non appena la calibrazione finisce.")]
    public bool autoCreateAimMarker = true;

    // true finche' la calibrazione e' in corso.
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

    // Posiziona il pannello sopra il bersaglio, rivolto verso il punto da cui si spara, cosi'
    // chi indossa il visore lo vede naturalmente mentre guarda il bersaglio per mirare.
    void PositionWorldCanvas(Transform canvasTransform)
    {
        if (targetFace == null)
        {
            canvasTransform.position = new Vector3(0f, 2f, 2f);
            return;
        }

        Vector3 panelPosition = targetFace.position + Vector3.up * 0.9f;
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
                $"CALIBRAZIONE MIRA\nMira al centro del bersaglio, tieni premuto al massimo e rilascia.\nTiro {shotsRegistered + 1} di {requiredShots}\n(se manchi del tutto il bersaglio va bene lo stesso, conta comunque)";
        }
    }

    // Chiamato da ArrowController.Launch() nel momento stesso dello sparo, mentre la
    // calibrazione e' attiva. Calcola dove la traiettoria (lancio + gravita') incrocerebbe il
    // piano del bersaglio, e lo registra come tiro di calibrazione - a prescindere dal fatto
    // che la freccia tocchi fisicamente il collider del bersaglio o lo manchi del tutto.
    public void RegisterCalibrationShot(Vector3 launchPosition, Vector3 initialVelocity)
    {
        if (!IsCalibrating || targetFace == null) return;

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
            if (Mathf.Abs(b) < 0.0001f) return; // il tiro e' parallelo al piano del bersaglio
            t = -c / b;
        }
        else
        {
            float discriminant = b * b - 4f * a * c;
            if (discriminant < 0f) return; // la traiettoria non incrocia mai il piano

            float sqrtDiscriminant = Mathf.Sqrt(discriminant);
            float t1 = (-b + sqrtDiscriminant) / (2f * a);
            float t2 = (-b - sqrtDiscriminant) / (2f * a);

            // Il primo incrocio positivo col piano e' quello che conta (se la traiettoria lo
            // riattraversasse piu' avanti, la freccia avrebbe gia' incontrato il bersaglio prima).
            if (t1 > 0f && (t2 <= 0f || t1 < t2)) t = t1;
            else if (t2 > 0f) t = t2;
            else return;
        }

        if (t <= 0f) return;

        Vector3 predictedPoint = launchPosition + initialVelocity * t + 0.5f * gravity * t * t;
        RegisterCalibrationHit(predictedPoint);
    }

    // Logica di accumulo condivisa: riceve un punto (reale o predetto analiticamente) e lo
    // somma alla media dei tiri di calibrazione.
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
