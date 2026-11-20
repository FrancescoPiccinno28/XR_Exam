using UnityEngine;
using UnityEngine.UI;

// Calibrazione automatica della mira (spenta di default). Se attiva, a ogni tiro misura lo scarto
// tra punto mirato e punto d'arrivo previsto e corregge la direzione di lancio di una frazione
// (correctionGain), fino a missToleranceMeters o maxCalibrationShots. Compensa la caduta per gravita'.
public class AimCalibrationManager : MonoBehaviour
{
    public static AimCalibrationManager Instance { get; private set; }

    [Header("Attivazione")]
    [Tooltip("Spenta di default: la mira e' gia' esatta senza calibrazione. Accendila solo se vuoi che il sistema compensi automaticamente la caduta per gravita' alla distanza del bersaglio.")]
    public bool calibrationEnabled = false;

    [Header("Riferimenti")]
    public Transform arrowSpawnPoint;
    public Transform targetFace;

    [Header("Impostazioni")]
    [Tooltip("Scostamento dal punto mirato (in metri) sotto il quale la mira e' considerata allineata.")]
    public float missToleranceMeters = 0.08f;

    [Tooltip("Frazione (0-1) dell'errore corretta ad ogni tiro.")]
    [Range(0.05f, 1f)]
    public float correctionGain = 0.75f;

    [Tooltip("Numero massimo di tiri di calibrazione prima di iniziare comunque il gioco.")]
    public int maxCalibrationShots = 15;

    [Header("UI (pannello World Space sopra il bersaglio - visibile anche nel visore)")]
    public bool autoCreateUI = true;
    public Text instructionText;

    public bool IsCalibrating { get; private set; }

    // Correzione accumulata, applicata da ArrowAimController (identita' se nessuna correzione).
    public Quaternion CalibrationOffset { get; private set; } = Quaternion.identity;

    public Vector3 CurrentAimPoint { get; private set; }
    bool hasAimPoint;

    int shotsTaken;
    float lastMissDistance = -1f; // scarto dell'ultimo tiro di calibrazione (m)
    GameObject canvasGO;

    // Avvia la calibrazione se abilitata, con il pannello delle istruzioni.
    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        IsCalibrating = calibrationEnabled;
        if (!IsCalibrating) return;

        if (autoCreateUI && instructionText == null)
        {
            BuildUI();
        }
        UpdateInstructions();
    }

    // Punto mirato corrente, comunicato da ArrowAimController.
    public void SetCurrentAimPoint(Vector3 worldPoint)
    {
        CurrentAimPoint = worldPoint;
        hasAimPoint = true;
    }

    public void ClearCurrentAimPoint()
    {
        hasAimPoint = false;
    }

    // Pannello World Space con le istruzioni, visibile anche nel visore.
    void BuildUI()
    {
        canvasGO = new GameObject("CalibrationCanvas", typeof(RectTransform));
        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace; // Screen Space Overlay non si vede nel visore

        RectTransform canvasRect = canvasGO.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(700f, 220f);
        PositionWorldCanvas(canvasGO.transform);
        canvasGO.transform.localScale = Vector3.one * 0.0035f;

        GameObject backgroundGO = new GameObject("Background", typeof(RectTransform));
        backgroundGO.transform.SetParent(canvasGO.transform, false);
        RectTransform bgRect = backgroundGO.GetComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.sizeDelta = Vector2.zero;
        Image bgImage = backgroundGO.AddComponent<Image>();
        bgImage.color = new Color(0f, 0f, 0f, 0.65f);
        bgImage.raycastTarget = false;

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
        instructionText.raycastTarget = false;
    }

    // Pannello sopra il bersaglio, rivolto verso chi tira.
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
        if (towardShooter.sqrMagnitude > 0.0001f) towardShooter.Normalize();

        Vector3 panelPosition = targetFace.position + Vector3.up * 1.6f + towardShooter * 0.6f;
        canvasTransform.position = panelPosition;

        // Il Canvas si legge lungo +Z: deve guardare in direzione opposta a chi tira.
        Vector3 facing = -towardShooter;
        if (facing.sqrMagnitude > 0.0001f)
        {
            canvasTransform.rotation = Quaternion.LookRotation(facing, Vector3.up);
        }
    }

    // Testo con tiri fatti e ultimo scarto.
    void UpdateInstructions()
    {
        if (instructionText == null || !IsCalibrating) return;

        string missInfo = lastMissDistance >= 0f
            ? $"\nUltimo tiro: scostamento {lastMissDistance:0.00} m dal punto mirato"
            : "";

        instructionText.text =
            $"CALIBRAZIONE MIRA\nMira al bersaglio, tieni premuto al massimo e rilascia.\nTiro {shotsTaken + 1}{missInfo}";
    }

    // Chiamato da ArrowController.Launch: confronta l'arrivo previsto con il punto mirato e corregge.
    public void RegisterCalibrationShot(Vector3 launchPosition, Vector3 initialVelocity)
    {
        if (!IsCalibrating || targetFace == null || arrowSpawnPoint == null) return;

        if (!TryComputeTargetPlaneIntersection(launchPosition, initialVelocity, out Vector3 predictedPoint)) return;

        Vector3 desiredPoint = hasAimPoint ? CurrentAimPoint : targetFace.position;

        shotsTaken++;
        lastMissDistance = Vector3.Distance(predictedPoint, desiredPoint);

        if (lastMissDistance <= missToleranceMeters)
        {
            FinishCalibration(true);
            return;
        }

        if (shotsTaken >= maxCalibrationShots)
        {
            FinishCalibration(false);
            return;
        }

        Vector3 currentDir = (predictedPoint - launchPosition).normalized;
        Vector3 desiredDir = (desiredPoint - launchPosition).normalized;
        Quaternion needed = Quaternion.FromToRotation(currentDir, desiredDir);
        CalibrationOffset = Quaternion.Slerp(Quaternion.identity, needed, correctionGain) * CalibrationOffset;

        UpdateInstructions();
    }

    // Punto in cui la parabola di lancio incrocia il piano del bersaglio.
    bool TryComputeTargetPlaneIntersection(Vector3 launchPosition, Vector3 initialVelocity, out Vector3 predictedPoint)
    {
        // Stesso calcolo di ArrowAimController, se disponibile.
        if (ArrowAimController.Instance != null)
        {
            return ArrowAimController.Instance.TryPredictImpact(launchPosition, initialVelocity, out predictedPoint);
        }

        predictedPoint = Vector3.zero;
        Vector3 normal = targetFace.forward;
        Vector3 gravity = Physics.gravity;
        float a = 0.5f * Vector3.Dot(gravity, normal);
        float b = Vector3.Dot(initialVelocity, normal);
        float c = Vector3.Dot(launchPosition - targetFace.position, normal);

        float t;
        if (Mathf.Abs(a) < 0.0001f)
        {
            if (Mathf.Abs(b) < 0.0001f) return false;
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

        if (t <= 0f) return false;
        predictedPoint = launchPosition + initialVelocity * t + 0.5f * gravity * t * t;
        return true;
    }

    // Fine della calibrazione: messaggio e chiusura del pannello.
    void FinishCalibration(bool converged)
    {
        IsCalibrating = false;

        string resultMessage = converged
            ? "Calibrazione completata, mira allineata!"
            : $"Calibrazione interrotta dopo {shotsTaken} tiri (scostamento residuo: {lastMissDistance:0.00} m).";

        if (instructionText != null) instructionText.text = resultMessage + "\nSi inizia!";
        Invoke(nameof(HideUI), 2f);
    }

    void HideUI()
    {
        if (canvasGO != null) Destroy(canvasGO);
    }
}
