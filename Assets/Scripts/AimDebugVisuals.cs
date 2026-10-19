using System.Collections.Generic;
using UnityEngine;

// =====================================================================================
// AimDebugVisuals  -  verifica OGGETTIVA della mira
// =====================================================================================
// Disegna dischi piatti appoggiati SULLA SUPERFICIE del bersaglio:
//   ROSSO  = punto mirato (dove il laser tocca il bersaglio);
//   BLU    = dove arrivera' la freccia se la rilasci adesso (gravita' + carica attuale);
//   GIALLO = dove sono arrivate davvero le ultime frecce.
// e scrive (nel pannello di taratura e in Console) di quanti centimetri ogni tiro si e'
// discostato dal rosso e dal blu.
//
// Perche' dischi PIATTI SUL BERSAGLIO: nel visore ogni occhio vede la scena da una
// posizione diversa (circa 6 cm di distanza). Un punto che sta sulla superficie che stai
// guardando appare nello stesso posto a entrambi gli occhi; tutto cio' che sta a una
// profondita' diversa (l'asta della freccia che sporge dal bersaglio, il tratto vicino del
// laser, il controller) appare doppio, e chiudendo un occhio alla volta "salta" a destra o
// a sinistra. Per questo l'asta conficcata puo' sembrare fuori bersaglio anche quando la
// punta e' dentro. I dischi non hanno questo problema: sono il riferimento affidabile.
//
// Creato a runtime da ArrowAimController (non serve aggiungerlo alla scena).
// =====================================================================================
public class AimDebugVisuals : MonoBehaviour
{
    public static AimDebugVisuals Instance { get; private set; }

    public string LastShotSummary { get; private set; } = "Nessun tiro ancora: punta il laser sul bersaglio e tira.";

    const int MaxImpactMarkers = 10;

    ArrowAimController aim;
    Transform aimMarker;
    Transform predictedMarker;
    readonly Queue<Transform> impactMarkers = new Queue<Transform>();

    static readonly Color AimColor = new Color(1f, 0.1f, 0.1f);
    static readonly Color PredictedColor = new Color(0.15f, 0.45f, 1f);
    static readonly Color ImpactColor = new Color(1f, 0.85f, 0.1f);

    void Awake()
    {
        Instance = this;
        aim = GetComponent<ArrowAimController>();
        aimMarker = CreateDisc("AimMarker_Rosso", AimColor);
        predictedMarker = CreateDisc("PredictedImpact_Blu", PredictedColor);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void LateUpdate()
    {
        if (aim == null) return;

        float size = aim.markerSize;

        // Il blu sta un paio di millimetri piu' avanti del rosso ed e' piu' piccolo: quando
        // coincidono (es. gravita' a 0) vedi un anello rosso con il centro blu.
        PlaceOnTarget(aimMarker, aim.showAimMarker && aim.HasAimPoint, aim.AimPoint, size, 0.004f);
        PlaceOnTarget(predictedMarker, aim.showPredictedImpactMarker && aim.HasPredictedImpact,
                      aim.PredictedImpact, size * 0.6f, 0.006f);

        foreach (Transform marker in impactMarkers)
        {
            if (marker == null) continue;
            if (marker.gameObject.activeSelf != aim.showImpactMarkers) marker.gameObject.SetActive(aim.showImpactMarkers);
            Vector3 s = marker.localScale;
            marker.localScale = new Vector3(size * 0.5f, s.y, size * 0.5f);
        }
    }

    // Chiamato da ArrowController quando la freccia urta qualcosa.
    public void RegisterImpact(Vector3 contactPoint, Vector3 contactNormal, bool onTargetFace, int score,
                               string hitObjectName, ArrowAimController.ShotRecord shot)
    {
        if (aim == null) return;

        // Segno giallo, appoggiato sulla superficie colpita.
        Vector3 normal = contactNormal.sqrMagnitude > 0.0001f ? contactNormal.normalized : Vector3.up;
        Vector3 point = contactPoint;
        if (onTargetFace && aim.HasTargetPlane)
        {
            normal = aim.TargetPlaneNormal;
            point = contactPoint - normal * Vector3.Dot(contactPoint - aim.TargetPlanePoint, normal);
        }

        Transform impact = CreateDisc("Impact_Giallo", ImpactColor);
        impact.position = point + normal * 0.005f;
        impact.rotation = Quaternion.FromToRotation(Vector3.up, normal);
        impact.localScale = new Vector3(aim.markerSize * 0.5f, 0.001f, aim.markerSize * 0.5f);
        impact.gameObject.SetActive(aim.showImpactMarkers);
        impactMarkers.Enqueue(impact);
        while (impactMarkers.Count > MaxImpactMarkers)
        {
            Transform old = impactMarkers.Dequeue();
            if (old != null) Destroy(old.gameObject);
        }

        // Riepilogo numerico.
        string summary = $"ULTIMO TIRO - velocita' {shot.speed:0} m/s - ";
        string launchInfo = shot.valid && shot.hadHead
            ? $"\nPartita da: {Mathf.Abs(shot.launchRelativeToHead.x) * 100f:0} cm a {(shot.launchRelativeToHead.x >= 0f ? "destra" : "sinistra")}, "
              + $"{Mathf.Abs(shot.launchRelativeToHead.y) * 100f:0} cm {(shot.launchRelativeToHead.y >= 0f ? "sopra" : "sotto")}, "
              + $"{shot.launchRelativeToHead.z * 100f:0} cm davanti agli occhi"
            : "";
        if (onTargetFace)
        {
            summary += $"bersaglio colpito, punteggio {score}";
            if (shot.valid && shot.hadAimPoint)
            {
                summary += "\nImpatto rispetto al ROSSO (dove puntavi): " + FormatOffset(point - shot.aimPoint, shot.launchPosition);
            }
            if (shot.valid && shot.hadPrediction)
            {
                summary += "\nImpatto rispetto al BLU (previsto): " + FormatOffset(point - shot.predictedImpact, shot.launchPosition);
            }
            if (shot.valid && shot.hadAimPoint && shot.hadPrediction)
            {
                summary += $"\nCaduta dovuta alla gravita' (rosso -> blu): {(shot.aimPoint.y - shot.predictedImpact.y) * 100f:0.0} cm";
            }
        }
        else
        {
            summary += $"bersaglio mancato (colpito: {hitObjectName})";
        }

        summary += launchInfo;
        LastShotSummary = summary;
        Debug.Log("[Mira] " + summary.Replace("\n", " | "));
    }

    public void ClearImpactMarkers()
    {
        while (impactMarkers.Count > 0)
        {
            Transform marker = impactMarkers.Dequeue();
            if (marker != null) Destroy(marker.gameObject);
        }
    }

    // Scarto espresso come lo vede chi tira: destra/sinistra e alto/basso, in centimetri.
    string FormatOffset(Vector3 delta, Vector3 shooterPosition)
    {
        Vector3 toTarget = aim.TargetPlanePoint - shooterPosition;
        toTarget.y = 0f;
        Vector3 right = toTarget.sqrMagnitude > 0.0001f ? Vector3.Cross(Vector3.up, toTarget).normalized : Vector3.right;

        float dx = Vector3.Dot(delta, right) * 100f;
        float dy = delta.y * 100f;
        return $"{Mathf.Abs(dx):0.0} cm a {(dx >= 0f ? "destra" : "sinistra")}, {Mathf.Abs(dy):0.0} cm {(dy >= 0f ? "in alto" : "in basso")}";
    }

    void PlaceOnTarget(Transform disc, bool show, Vector3 pointOnPlane, float diameter, float offset)
    {
        if (disc == null) return;
        show = show && aim.HasTargetPlane;
        if (disc.gameObject.activeSelf != show) disc.gameObject.SetActive(show);
        if (!show) return;

        Vector3 n = aim.TargetPlaneNormal;
        disc.position = pointOnPlane + n * offset;
        disc.rotation = Quaternion.FromToRotation(Vector3.up, n);
        disc.localScale = new Vector3(diameter, 0.001f, diameter);
    }

    // Disco = cilindro schiacciato, senza collider (non deve fermare ne' frecce ne' laser).
    static Transform CreateDisc(string name, Color color)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        go.layer = 2; // Ignore Raycast

        Collider col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);

        Renderer rend = go.GetComponent<Renderer>();
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;

        // Unlit: colore pieno, non scurito dalle luci della scena.
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlit != null)
        {
            Material mat = new Material(unlit);
            mat.color = color;
            rend.sharedMaterial = mat;
        }
        else
        {
            rend.material.color = color;
        }

        go.SetActive(false);
        return go.transform;
    }
}
