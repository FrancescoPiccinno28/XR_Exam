using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// =====================================================================================
// StadiumGenerator  -  spalti con pubblico dietro al bersaglio (scenografia)
// =====================================================================================
// Costruisce DA CODICE, all'avvio (Play e build), una tribuna ad arco ALLE SPALLE DEL
// BERSAGLIO, aperta verso chi tira:
//   - gradoni curvi in cemento, con parapetto frontale colorato e muro di coronamento in alto;
//   - settori di sedili colorati separati da corridoi (scale);
//   - pubblico seduto (e qualcuno in piedi, alcuni con le braccia alzate), con vestiti,
//     carnagioni e cappellini diversi;
//   - due torri faro ai lati.
//
// Nella scena c'e' solo l'oggetto "Spalti" con questo componente: forma, numero di file,
// occupazione e colori si cambiano dall'Inspector. Mesh e materiali vengono creati in
// memoria in Awake (sotto "Spalti": Struttura, Sedili, Pubblico, Torri faro) e distrutti con
// l'oggetto; non vengono salvati nella scena ne' come asset. In Edit mode quindi gli spalti
// non si vedono: compaiono premendo Play.
//
// E' solo scenografia: nessun collider (frecce, laser e distrattori non lo "vedono"), nessuna
// animazione (identico in tutte le condizioni) e pubblico generato da un seme fisso.
// Tutto e' riunito in poche mesh (una per colore): poche draw call anche con centinaia di
// spettatori. Il pubblico non proietta ombre.
// =====================================================================================
[DisallowMultipleComponent]
public class StadiumGenerator : MonoBehaviour
{
    [Header("Posizione")]
    [Tooltip("Si posiziona da solo rispetto a bersaglio, giocatore e pannello di sfondo.")]
    public bool autoPlace = true;
    [Tooltip("Spazio (m) tra il pannello di sfondo (Backdrop) e il primo gradone.")]
    public float clearanceBehindBackdrop = 2.5f;

    [Header("Forma della tribuna")]
    [Tooltip("Raggio minimo del primo gradone dal centro dell'arco (m). Con autoPlace puo' aumentare per stare dietro al Backdrop.")]
    public float innerRadius = 11.5f;
    [Range(60f, 220f)] public float angleSpanDegrees = 150f;
    [Range(16, 160)] public int arcSegments = 72;
    [Range(1, 30)] public int rows = 12;
    [Tooltip("Profondita' di ogni gradone (m).")]
    public float rowDepth = 0.85f;
    [Tooltip("Alzata di ogni gradone (m).")]
    public float rowRise = 0.42f;
    [Tooltip("Altezza del basamento sotto la prima fila (m).")]
    public float podiumHeight = 1.4f;

    [Header("Settori e corridoi")]
    [Range(1, 16)] public int sectors = 7;
    [Tooltip("Larghezza dei corridoi tra i settori (m).")]
    public float aisleWidth = 1.1f;

    [Header("Sedili e pubblico")]
    public float seatSpacing = 0.55f;
    [Range(0f, 1f)] public float occupancy = 0.55f;
    [Range(0f, 1f)] public float standingFraction = 0.06f;
    [Tooltip("Seme del pubblico: stesso seme = stesse persone negli stessi posti.")]
    public int crowdSeed = 7;

    [Header("Dettagli")]
    public bool lightTowers = true;
    public float lightTowerHeight = 16f;

    [Header("Materiale")]
    [Tooltip("Materiale URP Lit da cui copiare shader e impostazioni (il colore viene sostituito per ogni parte). " +
             "Se vuoto si usa lo shader \"Universal Render Pipeline/Lit\".")]
    public Material baseMaterial;

    [Header("Colori")]
    public Color concreteColor = new Color(0.63f, 0.63f, 0.61f);
    public Color parapetColor = new Color(0.10f, 0.30f, 0.22f);
    public Color backWallColor = new Color(0.52f, 0.52f, 0.54f);
    public Color[] seatColors =
    {
        new Color(0.12f, 0.27f, 0.58f),
        new Color(0.10f, 0.47f, 0.52f),
    };
    public Color[] clothesColors =
    {
        new Color(0.75f, 0.22f, 0.20f), new Color(0.20f, 0.35f, 0.65f), new Color(0.90f, 0.85f, 0.75f),
        new Color(0.25f, 0.50f, 0.30f), new Color(0.85f, 0.65f, 0.20f), new Color(0.35f, 0.30f, 0.45f),
        new Color(0.15f, 0.15f, 0.17f), new Color(0.55f, 0.75f, 0.85f),
    };
    public Color[] trouserColors =
    {
        new Color(0.12f, 0.14f, 0.22f), new Color(0.22f, 0.22f, 0.24f), new Color(0.45f, 0.38f, 0.28f),
        new Color(0.25f, 0.32f, 0.45f),
    };
    public Color[] skinColors =
    {
        new Color(0.96f, 0.80f, 0.69f), new Color(0.87f, 0.67f, 0.52f), new Color(0.65f, 0.45f, 0.32f),
        new Color(0.42f, 0.28f, 0.20f),
    };
    public Color towerColor = new Color(0.35f, 0.36f, 0.38f);
    public Color lampColor = new Color(1f, 0.95f, 0.82f);

    [Header("Stato (sola lettura)")]
    [SerializeField] float effectiveInnerRadius;
    [SerializeField] int seatCount;
    [SerializeField] int spectatorCount;

    // Un pezzo della tribuna: una mesh con un solo colore.
    public class Part
    {
        public string name;      // es. "concrete", "seat0", "clothes_BF3833"
        public string category;  // Struttura / Sedili / Pubblico / Torri faro
        public Mesh mesh;
        public Color color;
        public bool unlit;
        public bool castShadows;
    }

    // ---------------------------------------------------------------------------------
    // Generazione a runtime
    // ---------------------------------------------------------------------------------
    readonly List<Object> runtimeAssets = new List<Object>();
    bool generated;

    void Awake()
    {
        Generate();
    }

    void OnDestroy()
    {
        foreach (Object asset in runtimeAssets)
        {
            if (asset != null) Destroy(asset);
        }
        runtimeAssets.Clear();
    }

    // Crea gli oggetti figli (una mesh per colore) raggruppati per categoria.
    void Generate()
    {
        if (generated) return;
        generated = true;

        List<Part> parts = BuildParts();

        Shader litShader = baseMaterial != null ? baseMaterial.shader : Shader.Find("Universal Render Pipeline/Lit");
        Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
        if (litShader == null) litShader = Shader.Find("Standard");

        Dictionary<string, Transform> categories = new Dictionary<string, Transform>();
        foreach (Part part in parts)
        {
            if (!categories.TryGetValue(part.category, out Transform parent))
            {
                GameObject categoryGO = new GameObject(part.category);
                categoryGO.layer = gameObject.layer;
                categoryGO.transform.SetParent(transform, false);
                parent = categoryGO.transform;
                categories[part.category] = parent;
            }

            Material mat;
            if (part.unlit && unlitShader != null) mat = new Material(unlitShader);
            else if (baseMaterial != null) mat = new Material(baseMaterial);
            else mat = new Material(litShader);
            mat.name = "Stadium_" + part.name;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", part.color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", part.color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.15f);
            runtimeAssets.Add(mat);
            runtimeAssets.Add(part.mesh);

            GameObject go = new GameObject(part.name);
            go.layer = gameObject.layer; // Ignore Raycast, come l'oggetto "Spalti"
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = part.mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = part.castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }
    }

    // Calcola posizione (se autoPlace) e genera tutte le mesh.
    public List<Part> BuildParts()
    {
        if (autoPlace) AutoPlace();
        else effectiveInnerRadius = innerRadius;
        Build();

        List<Part> parts = new List<Part>();
        foreach (KeyValuePair<string, Group> entry in groups)
        {
            Group g = entry.Value;
            if (g.builder.VertexCount == 0) continue;
            parts.Add(new Part
            {
                name = entry.Key,
                category = CategoryOf(entry.Key),
                mesh = g.builder.ToMesh("Stadium_" + entry.Key),
                color = g.color,
                unlit = g.unlit,
                castShadows = g.castShadows,
            });
        }
        groups.Clear();
        return parts;
    }

    static string CategoryOf(string key)
    {
        if (key.StartsWith("seat")) return "Sedili";
        if (key.StartsWith("clothes_") || key.StartsWith("trousers_") || key.StartsWith("skin_")) return "Pubblico";
        if (key == "tower" || key == "lamp") return "Torri faro";
        return "Struttura";
    }

    public int SeatCount => seatCount;
    public int SpectatorCount => spectatorCount;
    public float EffectiveInnerRadius => effectiveInnerRadius;

    // ---------------------------------------------------------------------------------
    // Posizionamento automatico
    // ---------------------------------------------------------------------------------
    void AutoPlace()
    {
        effectiveInnerRadius = innerRadius;

        Transform target = null;
        GameObject archeryTarget = GameObject.Find("ArcheryTarget");
        if (archeryTarget != null) target = archeryTarget.transform;
        if (target == null)
        {
            GameObject face = GameObject.FindWithTag("TargetFace");
            if (face != null) target = face.transform.root;
        }
        if (target == null) return; // nessun bersaglio: resta dove l'hai messo

        // Direzione "giocatore -> bersaglio" sul piano orizzontale.
        Vector3 shooter = Camera.main != null ? Camera.main.transform.position : target.position - Vector3.forward * 18f;
        Vector3 dir = target.position - shooter;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
        dir.Normalize();

        // Quota del terreno: la faccia superiore dell'oggetto Ground, se c'e'.
        float groundY = 0f;
        GameObject ground = GameObject.Find("Ground");
        if (ground != null && ground.TryGetComponent(out Renderer groundRenderer)) groundY = groundRenderer.bounds.max.y;

        Vector3 center = new Vector3(target.position.x, groundY, target.position.z);
        transform.SetPositionAndRotation(center, Quaternion.LookRotation(dir, Vector3.up));
        transform.localScale = Vector3.one;

        // Il primo gradone deve stare dietro al pannello di sfondo (Backdrop).
        GameObject backdrop = GameObject.Find("Backdrop");
        if (backdrop != null && backdrop.TryGetComponent(out Renderer backdropRenderer))
        {
            Bounds b = backdropRenderer.bounds;
            float farthest = 0f;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x,
                                             (i & 2) == 0 ? b.min.y : b.max.y,
                                             (i & 4) == 0 ? b.min.z : b.max.z);
                farthest = Mathf.Max(farthest, Vector3.Dot(corner - center, dir));
            }
            effectiveInnerRadius = Mathf.Max(innerRadius, farthest + clearanceBehindBackdrop);
        }
    }

    // ---------------------------------------------------------------------------------
    // Costruzione
    // ---------------------------------------------------------------------------------
    // Tutta la geometria e' costruita nello spazio locale di questo oggetto: centro dell'arco
    // all'origine, a terra; l'arco e' centrato sull'asse +Z (lontano dal giocatore).

    const float ParapetThickness = 0.15f;
    const float ParapetHeight = 0.9f;
    const float RimHeight = 1.1f;
    const float RimThickness = 0.3f;

    readonly Dictionary<string, Group> groups = new Dictionary<string, Group>();

    class Group
    {
        public MeshBuilder builder = new MeshBuilder();
        public Color color;
        public bool unlit;
        public bool castShadows;
    }

    MeshBuilder G(string key, Color color, bool castShadows = true, bool unlit = false)
    {
        if (!groups.TryGetValue(key, out Group g))
        {
            g = new Group { color = color, unlit = unlit, castShadows = castShadows };
            groups[key] = g;
        }
        return g.builder;
    }

    static Vector3 Polar(float theta, float r, float y)
    {
        return new Vector3(Mathf.Sin(theta) * r, y, Mathf.Cos(theta) * r);
    }

    static Vector3 Radial(float theta)
    {
        return new Vector3(Mathf.Sin(theta), 0f, Mathf.Cos(theta));
    }

    void Build()
    {
        if (effectiveInnerRadius <= 0f) effectiveInnerRadius = innerRadius;
        groups.Clear();
        seatCount = 0;
        spectatorCount = 0;

        float r0 = effectiveInnerRadius;
        float half = angleSpanDegrees * 0.5f * Mathf.Deg2Rad;
        int n = Mathf.Max(1, rows);
        float rBack = r0 + n * rowDepth;
        float yTop = podiumHeight + (n - 1) * rowRise;

        // 1) Profilo della tribuna (r, y), estruso lungo l'arco.
        var segments = new List<(Vector2 a, Vector2 b, string key, Color color)>();
        // parapetto frontale (fascia colorata)
        segments.Add((new Vector2(r0, 0f), new Vector2(r0, podiumHeight + ParapetHeight), "parapet", parapetColor));
        segments.Add((new Vector2(r0, podiumHeight + ParapetHeight), new Vector2(r0 + ParapetThickness, podiumHeight + ParapetHeight), "parapet", parapetColor));
        segments.Add((new Vector2(r0 + ParapetThickness, podiumHeight + ParapetHeight), new Vector2(r0 + ParapetThickness, podiumHeight), "concrete", concreteColor));
        // gradoni: pedata + alzata
        for (int k = 0; k < n; k++)
        {
            float y = podiumHeight + k * rowRise;
            float rStart = k == 0 ? r0 + ParapetThickness : r0 + k * rowDepth;
            float rEnd = r0 + (k + 1) * rowDepth;
            segments.Add((new Vector2(rStart, y), new Vector2(rEnd, y), "concrete", concreteColor));
            if (k < n - 1)
            {
                segments.Add((new Vector2(rEnd, y), new Vector2(rEnd, y + rowRise), "concrete", concreteColor));
            }
        }
        // muro di coronamento e retro
        segments.Add((new Vector2(rBack, yTop), new Vector2(rBack, yTop + RimHeight), "backwall", backWallColor));
        segments.Add((new Vector2(rBack, yTop + RimHeight), new Vector2(rBack + RimThickness, yTop + RimHeight), "backwall", backWallColor));
        segments.Add((new Vector2(rBack + RimThickness, yTop + RimHeight), new Vector2(rBack + RimThickness, 0f), "backwall", backWallColor));

        int arcSteps = Mathf.Max(4, arcSegments);
        foreach (var s in segments)
        {
            MeshBuilder mb = G(s.key, s.color);
            // Normale nel piano (r, y): (-dy, dr) -> verso il pubblico/alto per le facce viste.
            Vector2 d = s.b - s.a;
            Vector2 n2 = new Vector2(-d.y, d.x).normalized;
            for (int i = 0; i < arcSteps; i++)
            {
                float t0 = Mathf.Lerp(-half, half, i / (float)arcSteps);
                float t1 = Mathf.Lerp(-half, half, (i + 1) / (float)arcSteps);
                Vector3 n0 = Radial(t0) * n2.x + Vector3.up * n2.y;
                Vector3 n1 = Radial(t1) * n2.x + Vector3.up * n2.y;
                mb.Quad(Polar(t0, s.a.x, s.a.y), Polar(t1, s.a.x, s.a.y), Polar(t1, s.b.x, s.b.y), Polar(t0, s.b.x, s.b.y),
                        n0, n1, n1, n0);
            }
        }

        // 2) Testate laterali (chiudono i gradoni alle due estremita' dell'arco).
        foreach (float sign in new[] { -1f, 1f })
        {
            float te = sign * half;
            Vector3 outward = new Vector3(Mathf.Cos(te), 0f, -Mathf.Sin(te)) * sign;
            MeshBuilder cap = G("backwall", backWallColor);
            AddCapRect(cap, te, r0, r0 + ParapetThickness, podiumHeight + ParapetHeight, outward);
            for (int k = 0; k < n; k++)
            {
                float rStart = k == 0 ? r0 + ParapetThickness : r0 + k * rowDepth;
                AddCapRect(cap, te, rStart, r0 + (k + 1) * rowDepth, podiumHeight + k * rowRise, outward);
            }
            AddCapRect(cap, te, rBack, rBack + RimThickness, yTop + RimHeight, outward);
        }

        // 3) Sedili e pubblico.
        System.Random rng = new System.Random(crowdSeed);
        int sectorCount = Mathf.Max(1, sectors);
        for (int k = 0; k < n; k++)
        {
            float y = podiumHeight + k * rowRise;
            float rs = r0 + k * rowDepth + rowDepth * 0.55f;
            float arcLength = 2f * half * rs;
            int count = Mathf.FloorToInt(arcLength / Mathf.Max(0.3f, seatSpacing));
            for (int i = 0; i < count; i++)
            {
                float theta = Mathf.Lerp(-half, half, (i + 0.5f) / count);

                // Corridoi tra i settori, e un po' di spazio alle estremita'.
                float sectorPos = (theta + half) / (2f * half) * sectorCount;
                int sector = Mathf.Clamp(Mathf.FloorToInt(sectorPos), 0, sectorCount - 1);
                float nearestBoundary = Mathf.Round(sectorPos);
                float distanceToAisle = Mathf.Abs(sectorPos - nearestBoundary) / sectorCount * 2f * half * rs;
                if (distanceToAisle < aisleWidth * 0.5f) continue;

                Vector3 basePos = Polar(theta, rs, y);
                Quaternion faceCenter = Quaternion.LookRotation(-Radial(theta), Vector3.up);
                Color seatColor = seatColors.Length > 0 ? seatColors[sector % seatColors.Length] : Color.gray;
                AddSeat(G("seat" + sector % Mathf.Max(1, seatColors.Length), seatColor, false), basePos, faceCenter);
                seatCount++;

                if (rng.NextDouble() < occupancy)
                {
                    AddSpectator(rng, basePos, faceCenter);
                    spectatorCount++;
                }
            }
        }

        // 4) Torri faro.
        if (lightTowers)
        {
            foreach (float sign in new[] { -1f, 1f })
            {
                float theta = sign * (half + 4f * Mathf.Deg2Rad);
                Vector3 foot = Polar(theta, rBack + 2f, 0f);
                Quaternion faceCenter = Quaternion.LookRotation(-Radial(theta), Vector3.up);
                MeshBuilder tower = G("tower", towerColor);
                tower.Box(foot + Vector3.up * lightTowerHeight * 0.5f, new Vector3(0.5f, lightTowerHeight, 0.5f), faceCenter);
                Quaternion tilt = faceCenter * Quaternion.Euler(20f, 0f, 0f);
                Vector3 headPos = foot + Vector3.up * (lightTowerHeight + 0.6f);
                tower.Box(headPos, new Vector3(3.4f, 1.9f, 0.4f), tilt);
                G("lamp", lampColor, false, true).Box(headPos + tilt * new Vector3(0f, 0f, 0.22f), new Vector3(3.1f, 1.6f, 0.06f), tilt);
            }
        }
    }

    void AddCapRect(MeshBuilder mb, float theta, float r1, float r2, float height, Vector3 normal)
    {
        mb.Quad(Polar(theta, r1, 0f), Polar(theta, r2, 0f), Polar(theta, r2, height), Polar(theta, r1, height),
                normal, normal, normal, normal);
    }

    // Sedile: piedistallo, seduta, schienale. "rot" guarda verso il centro dell'arco.
    static void AddSeat(MeshBuilder mb, Vector3 pos, Quaternion rot)
    {
        mb.Box(pos + rot * new Vector3(0f, 0.19f, -0.02f), new Vector3(0.12f, 0.38f, 0.28f), rot);
        mb.Box(pos + rot * new Vector3(0f, 0.42f, 0f), new Vector3(0.46f, 0.08f, 0.42f), rot);
        mb.Box(pos + rot * new Vector3(0f, 0.68f, -0.2f), new Vector3(0.46f, 0.45f, 0.06f), rot);
    }

    // Spettatore stilizzato: gambe, busto, braccia, testa e, a volte, un cappellino.
    void AddSpectator(System.Random rng, Vector3 seatPos, Quaternion faceCenter)
    {
        Color clothes = Pick(rng, clothesColors, Color.gray);
        Color trousers = Pick(rng, trouserColors, Color.gray);
        Color skin = Pick(rng, skinColors, Color.white);
        MeshBuilder body = G("clothes_" + ColorKey(clothes), clothes, false);
        MeshBuilder legs = G("trousers_" + ColorKey(trousers), trousers, false);
        MeshBuilder head = G("skin_" + ColorKey(skin), skin, false);

        float scale = Mathf.Lerp(0.9f, 1.08f, (float)rng.NextDouble());
        Quaternion rot = faceCenter * Quaternion.Euler(0f, Mathf.Lerp(-14f, 14f, (float)rng.NextDouble()), 0f);
        bool standing = rng.NextDouble() < standingFraction;
        bool armsUp = standing && rng.NextDouble() < 0.4;


        float headY;
        if (standing)
        {
            legs.Box(L(seatPos, rot, scale, 0f, 0.45f, 0.18f), Sz(scale, 0.34f, 0.9f, 0.2f), rot);
            body.Box(L(seatPos, rot, scale, 0f, 1.2f, 0.18f), Sz(scale, 0.42f, 0.6f, 0.24f), rot);
            if (armsUp)
            {
                body.Box(L(seatPos, rot, scale, -0.27f, 1.68f, 0.18f), Sz(scale, 0.1f, 0.56f, 0.12f), rot * Quaternion.Euler(0f, 0f, -12f));
                body.Box(L(seatPos, rot, scale, 0.27f, 1.68f, 0.18f), Sz(scale, 0.1f, 0.56f, 0.12f), rot * Quaternion.Euler(0f, 0f, 12f));
            }
            else
            {
                body.Box(L(seatPos, rot, scale, -0.26f, 1.17f, 0.18f), Sz(scale, 0.1f, 0.54f, 0.12f), rot);
                body.Box(L(seatPos, rot, scale, 0.26f, 1.17f, 0.18f), Sz(scale, 0.1f, 0.54f, 0.12f), rot);
            }
            headY = 1.64f;
            head.Sphere(L(seatPos, rot, scale, 0f, headY, 0.18f), 0.12f * scale);
        }
        else
        {
            legs.Box(L(seatPos, rot, scale, 0f, 0.53f, 0.05f), Sz(scale, 0.36f, 0.14f, 0.42f), rot);   // cosce sulla seduta
            legs.Box(L(seatPos, rot, scale, 0f, 0.26f, 0.24f), Sz(scale, 0.30f, 0.46f, 0.12f), rot);   // gambe verso il gradone
            Quaternion lean = rot * Quaternion.Euler(Mathf.Lerp(-6f, 8f, (float)rng.NextDouble()), 0f, 0f);
            body.Box(L(seatPos, rot, scale, 0f, 0.88f, -0.08f), Sz(scale, 0.42f, 0.56f, 0.24f), lean);
            body.Box(L(seatPos, rot, scale, -0.26f, 0.84f, -0.04f), Sz(scale, 0.1f, 0.5f, 0.12f), lean);
            body.Box(L(seatPos, rot, scale, 0.26f, 0.84f, -0.04f), Sz(scale, 0.1f, 0.5f, 0.12f), lean);
            headY = 1.3f;
            head.Sphere(L(seatPos, rot, scale, 0f, headY, -0.06f), 0.12f * scale);
        }

        if (rng.NextDouble() < 0.25)
        {
            Color capColor = Pick(rng, clothesColors, Color.gray);
            float capZ = standing ? 0.18f : -0.06f;
            MeshBuilder cap = G("clothes_" + ColorKey(capColor), capColor, false);
            cap.Box(L(seatPos, rot, scale, 0f, headY + 0.1f, capZ), Sz(scale, 0.25f, 0.07f, 0.25f), rot);
            cap.Box(L(seatPos, rot, scale, 0f, headY + 0.08f, capZ + 0.16f), Sz(scale, 0.22f, 0.02f, 0.12f), rot);
        }
    }

    // Posizione relativa al sedile (x destra, y su, z verso il centro), scalata -> spazio locale.
    static Vector3 L(Vector3 seatPos, Quaternion rot, float scale, float x, float y, float z)
    {
        return seatPos + rot * (new Vector3(x, y, z) * scale);
    }

    static Vector3 Sz(float scale, float x, float y, float z)
    {
        return new Vector3(x, y, z) * scale;
    }

    static Color Pick(System.Random rng, Color[] palette, Color fallback)
    {
        return palette != null && palette.Length > 0 ? palette[rng.Next(palette.Length)] : fallback;
    }

    static string ColorKey(Color c)
    {
        return ColorUtility.ToHtmlStringRGB(c);
    }

    // ---------------------------------------------------------------------------------
    // Costruttore di mesh minimale (quad, scatole, sfere low-poly)
    // ---------------------------------------------------------------------------------
    class MeshBuilder
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<int> triangles = new List<int>();

        public int VertexCount => vertices.Count;

        // Quad a-b-c-d (in ordine attorno al bordo). L'ordine dei triangoli viene scelto in
        // modo che la faccia visibile sia quella dalla parte delle normali.
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd)
        {
            int i = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            normals.Add(na); normals.Add(nb); normals.Add(nc); normals.Add(nd);
            Vector3 avg = na + nb + nc + nd;
            bool front = Vector3.Dot(Vector3.Cross(b - a, c - a), avg) >= 0f;
            if (front)
            {
                triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
                triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 3);
            }
            else
            {
                triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 1);
                triangles.Add(i); triangles.Add(i + 3); triangles.Add(i + 2);
            }
        }

        void Face(Vector3 center, Vector3 axisA, Vector3 axisB, Vector3 normal)
        {
            Quad(center - axisA - axisB, center - axisA + axisB, center + axisA + axisB, center + axisA - axisB,
                 normal, normal, normal, normal);
        }

        public void Box(Vector3 center, Vector3 size, Quaternion rot)
        {
            Vector3 r = rot * Vector3.right * (size.x * 0.5f);
            Vector3 u = rot * Vector3.up * (size.y * 0.5f);
            Vector3 f = rot * Vector3.forward * (size.z * 0.5f);
            Vector3 nr = r.normalized, nu = u.normalized, nf = f.normalized;
            Face(center + f, r, u, nf);
            Face(center - f, r, u, -nf);
            Face(center + r, f, u, nr);
            Face(center - r, f, u, -nr);
            Face(center + u, r, f, nu);
            Face(center - u, r, f, -nu);
        }

        // Sfera low-poly (8 spicchi x 5 fasce), con normali morbide.
        public void Sphere(Vector3 center, float radius)
        {
            const int lon = 8, lat = 5;
            for (int y = 0; y < lat; y++)
            {
                float v0 = Mathf.PI * y / lat, v1 = Mathf.PI * (y + 1) / lat;
                for (int x = 0; x < lon; x++)
                {
                    float u0 = 2f * Mathf.PI * x / lon, u1 = 2f * Mathf.PI * (x + 1) / lon;
                    Vector3 n00 = Dir(u0, v0), n10 = Dir(u1, v0), n11 = Dir(u1, v1), n01 = Dir(u0, v1);
                    Quad(center + n00 * radius, center + n10 * radius, center + n11 * radius, center + n01 * radius,
                         n00, n10, n11, n01);
                }
            }
        }

        static Vector3 Dir(float u, float v)
        {
            return new Vector3(Mathf.Sin(v) * Mathf.Cos(u), Mathf.Cos(v), Mathf.Sin(v) * Mathf.Sin(u));
        }

        public Mesh ToMesh(string name)
        {
            Mesh mesh = new Mesh { name = name };
            if (vertices.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
