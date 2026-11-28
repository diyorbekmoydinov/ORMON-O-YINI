using System.Collections;
using UnityEngine;

/// <summary>
/// Tog' Trosli Ko'tarilma (Zipline), Paraplan (Hang Glider) va Qutqaruv Mayoqi Tizimi.
/// - O'rmon etagidan ulkan tog' cho'qqisiga 7 soniyada eltuvchi yuqori tezlikdagi trosli mexanizm (Zipline Cableway).
/// - Tog' cho'qqisi qoyasidan butun orol va okean uzra erkin uchish imkonini beruvchi Paraplan (Hang Glider).
/// - Tog' cho'qqisidagi qadimiy qutqaruv gulxani (Rescue Signal Beacon).
/// </summary>
public class MountainZiplineSystem : MonoBehaviour
{
    public static MountainZiplineSystem Instance { get; private set; }

    [Header("Stansiya Koordinatalari")]
    public Vector3 baseStationPos = new Vector3(710.0f, 0.0f, 850.0f);   // O'rmon etagi
    public Vector3 summitStationPos = new Vector3(450.0f, 0.0f, 450.0f); // Tog' cho'qqisi
    public float cableSag = 4.0f; // Trosning tabiiy egilishi

    [Header("Zipline Sozlamalari")]
    public float transitDuration = 7.0f; // Cho'qqiga chiqish vaqti (soniya)
    public bool isPlayerRidingZipline { get; private set; } = false;

    [Header("Paraplan (Hang Glider)")]
    public GameObject gliderObject;
    public bool isPlayerGliding { get; private set; } = false;
    public bool isGliderLandedForPickup = false;
    public float gliderSpeed = 18.0f;
    public float gliderSinkRate = 1.4f;

    [Header("Qutqaruv Mayoqi")]
    public bool enableRescueBeacon = false; // Hozircha o'chirilgan — keyingi bobda qayta yoqiladi
    public GameObject beaconFireObj;
    public bool isBeaconLit { get; private set; } = false;
    private GameObject beaconAltarObj;

    // Ichki komponentlar:
    private LineRenderer cableLine;
    private GameObject baseTower;
    private GameObject summitTower;
    private GameObject baseTrolley;
    private GameObject summitTrolley;
    private AudioSource ziplineAudio;
    private AudioSource gliderAudio;
    private GUIStyle gliderHudStyle;
    private int currentLiveGliderLv = 1;
    private float currentLiveGliderSpeed = 18.0f;

    // SRP Batcher va GPU Instancing uchun umumiy keshlangan materiallar (.sharedMaterial):
    private static Material s_towerWoodMat;
    private static Material s_towerMetalMat;
    private static Material s_cableLineMat;
    private static Material s_gliderWingMat;
    private static Material s_gliderFrameMat;
    private static Material s_beaconStoneMat;
    private static Material s_beaconFireMat;
    private static Material s_beaconSmokeMat;
    private static Texture2D s_softCircleTex;

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        SetupStationsAndTowers();
        SetupCableLine();
        SetupSignalBeacon();
        SetupAudio();
    }

    public static void EnsureSystemAtRuntime()
    {
        if (Instance != null) return;
        GameObject sysObj = GameObject.Find("Orol_Tog_Zipline_Va_Paraplan_Tizimi");
        if (sysObj == null) sysObj = new GameObject("Orol_Tog_Zipline_Va_Paraplan_Tizimi");
        if (sysObj.GetComponent<MountainZiplineSystem>() == null)
        {
            sysObj.AddComponent<MountainZiplineSystem>();
        }
    }

    void SetupStationsAndTowers()
    {
        Terrain t = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        float tBaseY = t != null ? t.transform.position.y : -32.0f;

        // 1. O'rmon stansiyasi balandligini aniqlash:
        float baseY = 12.0f;
        if (t != null) baseY = t.SampleHeight(baseStationPos) + tBaseY;
        baseStationPos.y = baseY;

        // 2. Tog' cho'qqisi balandligini aniqlash:
        float summitY = 88.0f;
        if (t != null) summitY = t.SampleHeight(summitStationPos) + tBaseY;
        summitStationPos.y = summitY;

        Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");
        if (s_towerWoodMat == null)
        {
            s_towerWoodMat = new Material(litShader);
            s_towerWoodMat.color = new Color(0.35f, 0.22f, 0.12f);
            s_towerWoodMat.SetFloat("_Smoothness", 0.15f);
            Texture2D woodTex = IslandAssetRegistry.Load<Texture2D>("Assets/Medieval_house_lite/Textures/wood1/wood1_BaseColor.png");
            if (woodTex != null)
            {
                s_towerWoodMat.SetTexture("_BaseMap", woodTex);
                s_towerWoodMat.mainTexture = woodTex;
                s_towerWoodMat.color = new Color(0.82f, 0.70f, 0.56f);
            }
            s_towerWoodMat.enableInstancing = true;
        }
        Material woodMat = s_towerWoodMat;

        if (s_towerMetalMat == null)
        {
            s_towerMetalMat = new Material(litShader);
            s_towerMetalMat.color = new Color(0.3f, 0.32f, 0.35f);
            s_towerMetalMat.SetFloat("_Metallic", 0.85f);
            s_towerMetalMat.SetFloat("_Smoothness", 0.75f);
            s_towerMetalMat.enableInstancing = true;
        }
        Material metalMat = s_towerMetalMat;

        // 3. O'rmon stansiyasi minorasi (Base Tower):
        baseTower = CreateStationTower("Zipline_Ormon_Stansiyasi", baseStationPos, woodMat, metalMat, true);

        // 4. Tog' cho'qqisi minorasi (Summit Tower):
        summitTower = CreateStationTower("Zipline_Choqqi_Stansiyasi", summitStationPos, woodMat, metalMat, false);
    }

    GameObject CreateStationTower(string name, Vector3 pos, Material woodMat, Material metalMat, bool isBase)
    {
        GameObject tower = new GameObject(name);
        tower.transform.position = pos;
        tower.transform.SetParent(transform);

        // 1. Qalin yog'och taxtalardan yasalgan maydoncha (Platform Deck):
        GameObject platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
        platform.name = "Platform_Deck";
        platform.transform.SetParent(tower.transform, false);
        platform.transform.localPosition = new Vector3(0f, 1.8f, 0f);
        platform.transform.localScale = new Vector3(3.6f, 0.28f, 3.6f);
        platform.GetComponent<Renderer>().sharedMaterial = woodMat;

        // 2. Chiqish yog'och zinapoya-pandusi (Entry Ramp) - YER RELYEFIGA QAT'IY MAHKAMLANGAN (HAVODA OSILIB QOLMAYDI):
        Vector3 deckEdgeWorld = tower.transform.TransformPoint(new Vector3(0f, 1.80f, isBase ? -1.8f : 1.8f));
        Vector3 groundTargetWorld = tower.transform.TransformPoint(new Vector3(0f, 0f, isBase ? -5.2f : 5.2f));
        Terrain activeTerrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (activeTerrain != null)
        {
            groundTargetWorld.y = activeTerrain.SampleHeight(groundTargetWorld) + activeTerrain.transform.position.y;
        }
        else
        {
            groundTargetWorld.y = tower.transform.position.y;
        }

        Vector3 rampVector = groundTargetWorld - deckEdgeWorld;
        float rampLength = rampVector.magnitude;
        Vector3 rampMidWorld = (deckEdgeWorld + groundTargetWorld) * 0.5f;

        GameObject ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ramp.name = "Entry_Wood_Ramp";
        ramp.transform.position = rampMidWorld;
        if (rampVector.sqrMagnitude > 0.01f)
        {
            ramp.transform.rotation = Quaternion.LookRotation(rampVector, Vector3.up);
        }
        ramp.transform.localScale = new Vector3(1.8f, 0.18f, rampLength);
        ramp.transform.SetParent(tower.transform, true);
        ramp.GetComponent<Renderer>().sharedMaterial = woodMat;

        // Zinapoya pog'onalari (Grip steps):
        for (int s = 1; s <= 3; s++)
        {
            GameObject step = GameObject.CreatePrimitive(PrimitiveType.Cube);
            step.name = $"Step_{s}";
            step.transform.SetParent(ramp.transform, false);
            float stepZ = Mathf.Lerp(-0.35f, 0.35f, s / 4.0f);
            step.transform.localPosition = new Vector3(0f, 0.12f, stepZ);
            step.transform.localScale = new Vector3(0.95f, 0.8f, 0.08f);
            step.GetComponent<Renderer>().sharedMaterial = woodMat;
            Destroy(step.GetComponent<Collider>());
        }

        // 3. 4 ta mustahkam burchak ustunlari va yon himoya panjaralari:
        for (int x = -1; x <= 1; x += 2)
        {
            for (int z = -1; z <= 1; z += 2)
            {
                GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                post.name = $"Post_{x}_{z}";
                post.transform.SetParent(tower.transform, false);
                post.transform.localPosition = new Vector3(x * 1.55f, 2.5f, z * 1.55f);
                post.transform.localScale = new Vector3(0.24f, 2.55f, 0.24f);
                post.GetComponent<Renderer>().sharedMaterial = woodMat;
            }

            // Chap va o'ng yog'och to'siq (Handrails):
            GameObject rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rail.name = $"Side_Rail_{x}";
            rail.transform.SetParent(tower.transform, false);
            rail.transform.localPosition = new Vector3(x * 1.55f, 2.85f, 0f);
            rail.transform.localScale = new Vector3(0.12f, 0.14f, 3.2f);
            rail.GetComponent<Renderer>().sharedMaterial = woodMat;
            Destroy(rail.GetComponent<Collider>());
        }

        // 4. Yog'och soyabon tom (Timber Roof Frame):
        GameObject roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
        roof.name = "Station_Timber_Roof";
        roof.transform.SetParent(tower.transform, false);
        roof.transform.localPosition = new Vector3(0f, 5.15f, 0f);
        roof.transform.localRotation = Quaternion.Euler(isBase ? -6f : 6f, 0f, 0f);
        roof.transform.localScale = new Vector3(4.1f, 0.18f, 4.1f);
        roof.GetComponent<Renderer>().sharedMaterial = woodMat;
        Destroy(roof.GetComponent<Collider>());

        // 5. Po'lat A-shaklli tros tirgagi va ikki g'ildirakli po'lat rolik (Realistic Steel Pulley):
        GameObject mast = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        mast.name = "Steel_Mast";
        mast.transform.SetParent(tower.transform, false);
        mast.transform.localPosition = new Vector3(0f, 4.2f, isBase ? 1.35f : -1.35f);
        mast.transform.localScale = new Vector3(0.18f, 1.85f, 0.18f);
        mast.GetComponent<Renderer>().sharedMaterial = metalMat;

        GameObject pulley = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pulley.name = "Cable_Pulley";
        pulley.transform.SetParent(mast.transform, false);
        pulley.transform.localPosition = new Vector3(0f, 0.9f, 0f);
        pulley.transform.localScale = new Vector3(0.62f, 0.12f, 0.62f);
        pulley.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        pulley.GetComponent<Renderer>().sharedMaterial = metalMat;

        // 6. Haqiqiy po'lat karabinli osma dastak (Zipline Trolley Carriage):
        GameObject trolley = new GameObject(isBase ? "Base_Zipline_Trolley" : "Summit_Zipline_Trolley");
        trolley.transform.SetParent(tower.transform, false);
        trolley.transform.localPosition = new Vector3(0f, 4.8f, isBase ? 1.35f : -1.35f);

        GameObject carriageBody = GameObject.CreatePrimitive(PrimitiveType.Cube);
        carriageBody.name = "Steel_Carriage";
        carriageBody.transform.SetParent(trolley.transform, false);
        carriageBody.transform.localPosition = new Vector3(0f, -0.10f, 0f);
        carriageBody.transform.localScale = new Vector3(0.18f, 0.28f, 0.45f);
        carriageBody.GetComponent<Renderer>().sharedMaterial = metalMat;
        Destroy(carriageBody.GetComponent<Collider>());

        GameObject dropRod = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        dropRod.name = "Drop_Rod";
        dropRod.transform.SetParent(trolley.transform, false);
        dropRod.transform.localPosition = new Vector3(0f, -0.40f, 0f);
        dropRod.transform.localScale = new Vector3(0.05f, 0.30f, 0.05f);
        dropRod.GetComponent<Renderer>().sharedMaterial = metalMat;
        Destroy(dropRod.GetComponent<Collider>());

        GameObject handleBar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        handleBar.name = "Handle_Bar";
        handleBar.transform.SetParent(trolley.transform, false);
        handleBar.transform.localPosition = new Vector3(0f, -0.68f, 0f);
        handleBar.transform.localScale = new Vector3(0.065f, 0.52f, 0.065f);
        handleBar.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        handleBar.GetComponent<Renderer>().sharedMaterial = metalMat;
        Destroy(handleBar.GetComponent<Collider>());

        // Stansiya chirog'i (tunda uzoqdan ko'rinadi):
        GameObject lamp = new GameObject("Station_Lantern");
        lamp.transform.SetParent(tower.transform, false);
        lamp.transform.localPosition = new Vector3(0f, 4.6f, 0f);
        Light sl = lamp.AddComponent<Light>();
        sl.type = LightType.Point;
        sl.color = new Color(1.0f, 0.78f, 0.38f);
        sl.range = 12f;
        sl.intensity = 2.4f;
        sl.shadows = LightShadows.None;

        if (isBase) baseTrolley = trolley;
        else summitTrolley = trolley;

        // Trigger kollayder (o'yinchi yaqinlashganda muloqot uchun):
        SphereCollider sc = tower.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = 3.8f;
        sc.center = new Vector3(0f, 2.0f, 0f);

        return tower;
    }

    void SetupCableLine()
    {
        GameObject cableObj = new GameObject("Zipline_Polat_Trosi");
        cableObj.transform.SetParent(transform);

        cableLine = cableObj.AddComponent<LineRenderer>();
        cableLine.useWorldSpace = true;
        cableLine.positionCount = 32;
        cableLine.startWidth = 0.07f;
        cableLine.endWidth = 0.07f;

        if (s_cableLineMat == null)
        {
            Shader lineShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");
            s_cableLineMat = new Material(lineShader);
            s_cableLineMat.color = new Color(0.2f, 0.22f, 0.24f);
            s_cableLineMat.SetFloat("_Metallic", 0.9f);
            s_cableLineMat.SetFloat("_Smoothness", 0.7f);
            s_cableLineMat.enableInstancing = true;
        }
        cableLine.sharedMaterial = s_cableLineMat;

        Vector3 startP = baseStationPos + new Vector3(0f, 5.0f, 1.2f);
        Vector3 endP = summitStationPos + new Vector3(0f, 5.0f, -1.2f);

        for (int i = 0; i < 32; i++)
        {
            float t = (float)i / 31.0f;
            Vector3 p = Vector3.Lerp(startP, endP, t);
            // Tabiiy tros egilishi (Catenary Sag):
            float sag = Mathf.Sin(t * Mathf.PI) * cableSag;
            p.y -= sag;
            cableLine.SetPosition(i, p);
        }
    }

    void SetupHangGlider()
    {
        gliderObject = new GameObject("Orol_Choqqi_Paraplani");
        Vector3 gliderPos = summitStationPos + new Vector3(14.0f, 1.8f, 10.0f);
        Terrain t = Terrain.activeTerrain;
        if (t == null) t = FindAnyObjectByType<Terrain>();
        if (t != null) gliderPos.y = t.SampleHeight(gliderPos) + t.transform.position.y + 1.2f;
        gliderObject.transform.position = gliderPos;
        gliderObject.transform.rotation = Quaternion.Euler(0f, 215.0f, 0f);
        gliderObject.transform.SetParent(transform);

        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) lit = Shader.Find("Standard");

        // HAQIQIY EGRI 3D AERODINAMIK PARAPLAN QANOTI (tekis ko'k kub o'rniga yoy shaklida ko'p-kamerali qanot!):
        GameObject canopyObj = new GameObject("Realistic_Paraglider_Wing");
        canopyObj.transform.SetParent(gliderObject.transform, false);
        canopyObj.transform.localPosition = new Vector3(0f, 2.35f, -0.15f);

        MeshFilter mf = canopyObj.AddComponent<MeshFilter>();
        MeshRenderer mr = canopyObj.AddComponent<MeshRenderer>();
        mf.sharedMesh = BuildRealisticParaWingMesh(28, 10, 7.6f, 2.3f, 0.95f);

        if (s_gliderWingMat == null)
        {
            Texture2D wingTex = BuildParaWingTexture(256, 64);
            s_gliderWingMat = new Material(lit);
            s_gliderWingMat.SetTexture("_BaseMap", wingTex);
            s_gliderWingMat.mainTexture = wingTex;
            s_gliderWingMat.color = Color.white;
            s_gliderWingMat.SetFloat("_Smoothness", 0.28f);
            s_gliderWingMat.enableInstancing = true;
        }
        mr.sharedMaterial = s_gliderWingMat;

        // Foydalanuvchi talabiga binoan paraplan iplari (arqonlari) olib tashlandi — faqat toza qanot ko'rinadi!

        // Boshqaruv po'lat dastagi va charm o'rindiq:
        if (s_gliderFrameMat == null)
        {
            s_gliderFrameMat = new Material(lit);
            s_gliderFrameMat.color = new Color(0.22f, 0.24f, 0.28f);
            s_gliderFrameMat.SetFloat("_Metallic", 0.75f);
            s_gliderFrameMat.enableInstancing = true;
        }

        GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        bar.name = "Glider_Control_Bar";
        bar.transform.SetParent(gliderObject.transform, false);
        bar.transform.localPosition = new Vector3(0f, -0.25f, 0.40f);
        bar.transform.localScale = new Vector3(0.045f, 0.75f, 0.045f);
        bar.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        bar.GetComponent<Renderer>().sharedMaterial = s_gliderFrameMat;
        Destroy(bar.GetComponent<Collider>());

        SphereCollider sc = gliderObject.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = 3.4f;
    }

    private Mesh BuildRealisticParaWingMesh(int segX, int segZ, float span, float chord, float archHeight)
    {
        Vector3[] verts = new Vector3[(segX + 1) * (segZ + 1)];
        Vector2[] uvs = new Vector2[verts.Length];

        for (int j = 0; j <= segZ; j++)
        {
            float v = j / (float)segZ; // 0 = old qirra, 1 = orqa qirra
            // Aerodinamik qanot qalinligi (airfoil camber):
            float camber = Mathf.Sin(v * Mathf.PI) * 0.24f;
            for (int i = 0; i <= segX; i++)
            {
                float u = i / (float)segX;
                float s = (u - 0.5f) * 2f; // -1 .. +1
                float taper = Mathf.Sqrt(Mathf.Clamp01(1f - s * s * 0.65f));
                float x = s * (span * 0.5f);
                float z = (0.5f - v) * (chord * taper) - Mathf.Abs(s) * 0.45f; // Orqaga qayrilgan sport qanoti
                float archY = (1f - s * s) * archHeight;
                float cellPuff = Mathf.Abs(Mathf.Sin(u * 14f * Mathf.PI)) * 0.06f * Mathf.Sin(v * Mathf.PI);

                int idx = j * (segX + 1) + i;
                verts[idx] = new Vector3(x, archY + camber + cellPuff, z);
                uvs[idx] = new Vector2(u, v);
            }
        }

        int[] tris = new int[segX * segZ * 12];
        int ti = 0;
        for (int j = 0; j < segZ; j++)
        {
            for (int i = 0; i < segX; i++)
            {
                int r1 = j * (segX + 1) + i;
                int r2 = (j + 1) * (segX + 1) + i;
                tris[ti++] = r1;     tris[ti++] = r2;     tris[ti++] = r1 + 1;
                tris[ti++] = r1 + 1; tris[ti++] = r2;     tris[ti++] = r2 + 1;
                tris[ti++] = r1 + 1; tris[ti++] = r2;     tris[ti++] = r1;
                tris[ti++] = r2 + 1; tris[ti++] = r2;     tris[ti++] = r1 + 1;
            }
        }

        Mesh m = new Mesh();
        m.name = "Realistic_ParaWing_Mesh";
        m.vertices = verts;
        m.uv = uvs;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private Texture2D BuildParaWingTexture(int w, int h)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color darkSlate = new Color(0.14f, 0.17f, 0.22f);
        Color crimson = new Color(0.86f, 0.20f, 0.12f);
        Color amber = new Color(0.96f, 0.68f, 0.14f);
        Color ivory = new Color(0.94f, 0.92f, 0.86f);

        Color[] cols = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            float v = y / (float)(h - 1);
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                float distC = Mathf.Abs(u - 0.5f) * 2f;
                Color c;
                if (v < 0.18f) c = crimson;
                else if (distC < 0.26f) c = amber;
                else if (distC < 0.62f) c = ivory;
                else c = darkSlate;

                // Kamera tikish chiziqlari:
                float cell = (u * 14f) % 1f;
                if (cell < 0.04f || cell > 0.96f) c *= 0.72f;
                cols[y * w + x] = c;
            }
        }
        tex.SetPixels(cols);
        tex.Apply();
        return tex;
    }

    void SetupSignalBeacon()
    {
        GameObject beaconAltar = new GameObject("Qutqaruv_Mayoq_Otovli_Mehrobi");
        beaconAltarObj = beaconAltar;
        Vector3 beaconPos = summitStationPos + new Vector3(-8.0f, 0.5f, 8.0f);
        Terrain t = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (t != null) beaconPos.y = t.SampleHeight(beaconPos) + t.transform.position.y;
        beaconAltar.transform.position = beaconPos;
        beaconAltar.transform.SetParent(transform);

        Shader lit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");

        // Tosh taglik (Ancient Stone Brazier):
        GameObject stoneBase = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stoneBase.name = "Beacon_Stone_Base";
        stoneBase.transform.SetParent(beaconAltar.transform, false);
        stoneBase.transform.localPosition = new Vector3(0f, 0.6f, 0f);
        stoneBase.transform.localScale = new Vector3(2.4f, 0.6f, 2.4f);

        if (s_beaconStoneMat == null)
        {
            s_beaconStoneMat = new Material(lit);
            s_beaconStoneMat.color = new Color(0.42f, 0.44f, 0.42f);
            s_beaconStoneMat.enableInstancing = true;
        }
        stoneBase.GetComponent<Renderer>().sharedMaterial = s_beaconStoneMat;

        Shader pShader = IslandAssetRegistry.FindTransparentShader();
        if (s_softCircleTex == null) s_softCircleTex = BuildSoftCircleParticleTex(64);
        Texture2D softTex = s_softCircleTex;

        // Olov va tutun tizimi (Boshida o'chiq bo'ladi):
        beaconFireObj = new GameObject("Beacon_Signal_Fire_FX");
        beaconFireObj.transform.SetParent(beaconAltar.transform, false);
        beaconFireObj.transform.localPosition = new Vector3(0f, 1.25f, 0f);

        ParticleSystem ps = beaconFireObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.startLifetime = 3.5f;
        main.startSpeed = 4.5f;
        main.startSize = 1.4f;
        main.startColor = new Color(1.0f, 0.45f, 0.05f, 0.95f);
        main.gravityModifier = -0.3f;
        main.maxParticles = 160;

        var emission = ps.emission;
        emission.rateOverTime = 40;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 14f;
        shape.radius = 0.6f;

        ParticleSystemRenderer fireRend = beaconFireObj.GetComponent<ParticleSystemRenderer>();
        if (fireRend != null && pShader != null)
        {
            if (s_beaconFireMat == null)
            {
                s_beaconFireMat = new Material(pShader);
                if (s_beaconFireMat.HasProperty("_SrcBlend")) s_beaconFireMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (s_beaconFireMat.HasProperty("_DstBlend")) s_beaconFireMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
                if (s_beaconFireMat.HasProperty("_ZWrite")) s_beaconFireMat.SetInt("_ZWrite", 0);
                if (s_beaconFireMat.HasProperty("_Cull")) s_beaconFireMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                if (s_beaconFireMat.HasProperty("_UseVertexColor")) s_beaconFireMat.SetFloat("_UseVertexColor", 1f);
                s_beaconFireMat.renderQueue = 3100;
                if (softTex != null) { if (s_beaconFireMat.HasProperty("_BaseMap")) s_beaconFireMat.SetTexture("_BaseMap", softTex); s_beaconFireMat.mainTexture = softTex; }
                s_beaconFireMat.color = new Color(1.0f, 0.52f, 0.10f, 0.95f);
                if (s_beaconFireMat.HasProperty("_BaseColor")) s_beaconFireMat.SetColor("_BaseColor", s_beaconFireMat.color);
            }
            fireRend.sharedMaterial = s_beaconFireMat;
        }

        // Uzoqqa yetuvchi quyuq qutqaruv tutuni (Stratosphere Smoke Column):
        GameObject smokeObj = new GameObject("Beacon_Smoke_Column");
        smokeObj.transform.SetParent(beaconFireObj.transform, false);

        ParticleSystem smokePs = smokeObj.AddComponent<ParticleSystem>();
        var sMain = smokePs.main;
        sMain.startLifetime = 9.0f;
        sMain.startSpeed = 12.0f;
        sMain.startSize = 3.5f;
        sMain.startColor = new Color(0.25f, 0.25f, 0.25f, 0.75f);
        sMain.gravityModifier = -0.5f;
        sMain.maxParticles = 220;

        var sEmission = smokePs.emission;
        sEmission.rateOverTime = 25;

        ParticleSystemRenderer smokeRend = smokeObj.GetComponent<ParticleSystemRenderer>();
        if (smokeRend != null && pShader != null)
        {
            if (s_beaconSmokeMat == null)
            {
                s_beaconSmokeMat = new Material(pShader);
                if (s_beaconSmokeMat.HasProperty("_SrcBlend")) s_beaconSmokeMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (s_beaconSmokeMat.HasProperty("_DstBlend")) s_beaconSmokeMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (s_beaconSmokeMat.HasProperty("_ZWrite")) s_beaconSmokeMat.SetInt("_ZWrite", 0);
                if (s_beaconSmokeMat.HasProperty("_Cull")) s_beaconSmokeMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                if (s_beaconSmokeMat.HasProperty("_UseVertexColor")) s_beaconSmokeMat.SetFloat("_UseVertexColor", 1f);
                s_beaconSmokeMat.renderQueue = 3050;
                if (softTex != null) { if (s_beaconSmokeMat.HasProperty("_BaseMap")) s_beaconSmokeMat.SetTexture("_BaseMap", softTex); s_beaconSmokeMat.mainTexture = softTex; }
                s_beaconSmokeMat.color = new Color(0.28f, 0.28f, 0.30f, 0.75f);
                if (s_beaconSmokeMat.HasProperty("_BaseColor")) s_beaconSmokeMat.SetColor("_BaseColor", s_beaconSmokeMat.color);
            }
            smokeRend.sharedMaterial = s_beaconSmokeMat;
        }

        // Boshida olov o'chiq turadi:
        beaconFireObj.SetActive(false);

        SphereCollider sc = beaconAltar.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = 3.5f;
        sc.center = new Vector3(0f, 1.0f, 0f);

        beaconAltarObj.SetActive(enableRescueBeacon);
    }

    private static Texture2D BuildSoftCircleParticleTex(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float c = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(c, c)) / c;
                float a = Mathf.Clamp01(1f - d);
                a *= a;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        return tex;
    }

    void SetupAudio()
    {
        AudioClip windClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_WindLoop.ogg")
                          ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/OceanAmbience.wav");

        ziplineAudio = gameObject.AddComponent<AudioSource>();
        ziplineAudio.loop = true;
        ziplineAudio.spatialBlend = 0f;
        ziplineAudio.volume = 0f;
        ziplineAudio.playOnAwake = false;
        if (windClip != null) ziplineAudio.clip = windClip;

        gliderAudio = gameObject.AddComponent<AudioSource>();
        gliderAudio.loop = true;
        gliderAudio.spatialBlend = 0f;
        gliderAudio.volume = 0f;
        gliderAudio.playOnAwake = false;
        if (windClip != null) gliderAudio.clip = windClip;
    }

    void Update()
    {
        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (player == null) return;

        Vector3 pPos = player.transform.position;

        // 1. Zipline Stansiyalarida [E] bosilganda chiqish:
        if (!isPlayerRidingZipline && !isPlayerGliding)
        {
            float distBase = Vector3.Distance(pPos, baseStationPos);
            float distSummit = Vector3.Distance(pPos, summitStationPos);

            if (distBase <= 3.6f)
            {
                IslandInteractionFocus.RegisterCandidate(
                    "zipline_base",
                    Loc.T("🚠 [E] Tog' Cho'qqisiga Ko'tarilish (Zipline Trosi)", "🚠 [E] Ride Up to Mountain Summit (Zipline)", "🚠 [E] Подняться на вершину горы (Зиплайн)"),
                    baseStationPos + Vector3.up * 1.2f,
                    3.6f,
                    0.35f,
                    false,
                    distBase,
                    0.4f,
                    () => StartCoroutine(RideZiplineRoutine(player, true)));
            }
            else if (distSummit <= 3.6f)
            {
                IslandInteractionFocus.RegisterCandidate(
                    "zipline_summit",
                    Loc.T("🚠 [E] Pastga Qaytish (Zipline Trosi)", "🚠 [E] Ride Down (Zipline Cable)", "🚠 [E] Спуститься вниз (Зиплайн)"),
                    summitStationPos + Vector3.up * 1.2f,
                    3.6f,
                    0.35f,
                    false,
                    distSummit,
                    0.4f,
                    () => StartCoroutine(RideZiplineRoutine(player, false)));
            }

            // 2. Paraplanda havoga sakrash [E] (yoki qo'ngan paraplanni [E] bilan yig'ib olish):
            if (gliderObject != null)
            {
                float distGlider = Vector3.Distance(pPos, gliderObject.transform.position);
                if (distGlider <= 4.5f)
                {
                    Vector3 gliderFocusPos = gliderObject.transform.position + Vector3.up * 0.6f;
                    if (isGliderLandedForPickup)
                    {
                        IslandInteractionFocus.RegisterCandidate(
                            "zipline_glider_pickup",
                            Loc.T("🪂 [E] Parashyutni yig'ib olish (Sumkaga saqlash)", "🪂 [E] Pack Parachute (Save to Bag)", "🪂 [E] Убрать парашют (В сумку)"),
                            gliderFocusPos,
                            4.5f,
                            0.4f,
                            false,
                            distGlider,
                            0.6f,
                            () =>
                            {
                                isGliderLandedForPickup = false;
                                if (PlayerParachuteSystem.Instance != null)
                                {
                                    PlayerParachuteSystem.Instance.PackParachute();
                                }
                                // Tog' cho'qqisidagi uchish joyiga yangi zaxira paraplan qaytarib qo'yiladi:
                                Vector3 resetPos = summitStationPos + new Vector3(14.0f, 1.8f, 10.0f);
                                Terrain rt = Terrain.activeTerrain;
                                if (rt == null) rt = FindAnyObjectByType<Terrain>();
                                if (rt != null) resetPos.y = rt.SampleHeight(resetPos) + rt.transform.position.y + 1.2f;
                                gliderObject.transform.position = resetPos;
                                gliderObject.transform.rotation = Quaternion.Euler(0f, 215.0f, 0f);
                                gliderObject.transform.localScale = Vector3.one;
                            });
                    }
                    else
                    {
                        IslandInteractionFocus.RegisterCandidate(
                            "zipline_glider_fly",
                            Loc.T("🪂 [E] Paraplanda Havoga Sakrash (Glider Flight)", "🪂 [E] Launch Hang Glider (Glider Flight)", "🪂 [E] Запустить дельтаплан (Полёт)"),
                            gliderFocusPos,
                            4.5f,
                            0.4f,
                            false,
                            distGlider,
                            0.6f,
                            () => StartCoroutine(GliderFlightRoutine(player)));
                    }
                }
            }

            // 3. Qutqaruv Mayoqini yoqish [E]:
            if (enableRescueBeacon && !isBeaconLit && beaconFireObj != null)
            {
                float distBeacon = Vector3.Distance(pPos, beaconFireObj.transform.position);
                if (distBeacon <= 3.5f)
                {
                    IslandInteractionFocus.RegisterCandidate(
                        "signal_beacon",
                        Loc.T("🔥 [E] Qutqaruv Mayoqini Yoqish (Signal Beacon)", "🔥 [E] Light Rescue Beacon (Signal Beacon)", "🔥 [E] Зажечь спасательный маяк"),
                        beaconFireObj.transform.position + Vector3.up * 1.0f,
                        3.5f,
                        0.4f,
                        false,
                        distBeacon,
                        1.0f,
                        () => LightSignalBeacon(player));
                }
            }
        }
    }

    /// <summary>
    /// Zipline bo'ylab yuqori tezlikda uchish (7 soniyali hayratlanarli panoramik sayohat):
    /// </summary>
    IEnumerator RideZiplineRoutine(FirstPersonPlayerController player, bool goingUp)
    {
        isPlayerRidingZipline = true;
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        Vector3 startP = goingUp ? baseStationPos + new Vector3(0f, 4.5f, 1.2f) : summitStationPos + new Vector3(0f, 4.5f, -1.2f);
        Vector3 endP = goingUp ? summitStationPos + new Vector3(0f, 2.0f, -0.8f) : baseStationPos + new Vector3(0f, 2.0f, 0.8f);

        player.ShowNotification(Loc.T(
            "<color=#00FF7F>⚡ <b>ZIPLINE ISHGA TUSHDI!</b> Tog' uzra parvoz qilyapsiz...</color>",
            "<color=#00FF7F>⚡ <b>ZIPLINE LAUNCHED!</b> Gliding high above the forest...</color>",
            "<color=#00FF7F>⚡ <b>ЗИПЛАЙН ЗАПУЩЕН!</b> Вы несётесь над горой...</color>"
        ), 3.0f);

        // Kvest tizimini xabardor qilish:
        if (IslandQuestSystem.Instance != null && goingUp)
        {
            IslandQuestSystem.Instance.OnZiplineUsed();
        }

        if (ziplineAudio != null)
        {
            ziplineAudio.volume = 0.65f * IslandDemoMenuManager.AmbientVolume;
            ziplineAudio.pitch = 1.35f;
            ziplineAudio.Play();
        }

        float elapsed = 0f;
        while (elapsed < transitDuration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / transitDuration;
            // Silliq tezlanish va tormozlanish:
            float smoothT = Mathf.SmoothStep(0f, 1f, t);

            Vector3 curPos = Vector3.Lerp(startP, endP, smoothT);
            float sag = Mathf.Sin(smoothT * Mathf.PI) * cableSag;
            curPos.y -= sag;

            player.transform.position = curPos;

            // Harakat yo'nalishiga qarab silliq burilish:
            Vector3 moveDir = (endP - startP).normalized;
            if (moveDir.sqrMagnitude > 0.01f)
            {
                player.transform.rotation = Quaternion.Slerp(player.transform.rotation, Quaternion.LookRotation(moveDir), Time.deltaTime * 6f);
            }

            yield return null;
        }

        if (ziplineAudio != null) ziplineAudio.Stop();

        player.transform.position = endP;
        if (cc != null) cc.enabled = true;
        isPlayerRidingZipline = false;

        if (goingUp)
        {
            player.ShowNotification(Loc.T(
                "<color=#FFD700>⛰️ <b>TOG' CHO'QQISIGA YETIB KELDINGIZ!</b> Butun orol kaftingizdek ko'rinmoqda.</color>",
                "<color=#FFD700>⛰️ <b>REACHED MOUNTAIN SUMMIT!</b> The whole island lies before you.</color>",
                "<color=#FFD700>⛰️ <b>ВЫ НА ВЕРШИНЕ ГОРЫ!</b> Весь остров как на ладони.</color>"
            ), 4.0f);
        }
        else
        {
            player.ShowNotification(Loc.T(
                "<color=#7CFC00>🌲 O'rmon etagidagi bazaga yetib kelindi.</color>",
                "<color=#7CFC00>🌲 Arrived at the forest foot base station.</color>",
                "<color=#7CFC00>🌲 Вы прибыли на нижнюю лесную станцию.</color>"
            ), 3.0f);
        }
    }

    /// <summary>
    /// Paraplan (Hang Glider) parvozi: Cho'qqi qoyasidan havoga sakrab butun orol va okean uzra uchish:
    /// </summary>
    IEnumerator GliderFlightRoutine(FirstPersonPlayerController player)
    {
        isPlayerGliding = true;
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        // Paraplanni o'yinchiga biriktirish:
        gliderObject.transform.SetParent(player.cameraTransform != null ? player.cameraTransform : player.transform, false);
        gliderObject.transform.localPosition = new Vector3(0f, 0.45f, 0.85f);
        gliderObject.transform.localRotation = Quaternion.identity;

        player.ShowNotification(Loc.T(
            "<color=#00FFFF>🪂 <b>PARVOZ BOSHLANDI!</b> [W/S] Balandlik, [A/D] Burilish, [Space] Termal Ko'tarilish</color>",
            "<color=#00FFFF>🪂 <b>GLIDER LAUNCHED!</b> [W/S] Pitch, [A/D] Steer, [Space] Thermal Lift</color>",
            "<color=#00FFFF>🪂 <b>ПОЛЁТ НАЧАЛСЯ!</b> [W/S] Высота, [A/D] Поворот, [Space] Восходящий поток</color>"
        ), 5.0f);

        if (IslandQuestSystem.Instance != null)
        {
            IslandQuestSystem.Instance.OnGliderFlightStarted();
        }

        if (gliderAudio != null)
        {
            gliderAudio.volume = 0.55f * IslandDemoMenuManager.AmbientVolume;
            gliderAudio.pitch = 1.05f;
            gliderAudio.Play();
        }

        Vector3 flightVelocity = player.transform.forward * gliderSpeed;
        Terrain terrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        float terrainBaseY = terrain != null ? terrain.transform.position.y : -32.0f;

        while (isPlayerGliding)
        {
            float dt = Time.deltaTime;

            // Boshqaruv tugmalari:
            float pitch = 0f;
            float yaw = 0f;

            if (Input.GetKey(KeyCode.W)) pitch += 1f;  // Burunni pastga bosish (tezlik ortadi)
            if (Input.GetKey(KeyCode.S)) pitch -= 1f;  // Burunni ko'tarish (sekinlashadi, silliqlashadi)
            if (Input.GetKey(KeyCode.A)) yaw -= 1f;    // Chapga burilish
            if (Input.GetKey(KeyCode.D)) yaw += 1f;    // O'ngga burilish

            // Burilish (Yaw):
            player.transform.Rotate(Vector3.up, yaw * 42.0f * dt);

            // Tezlik va vertikal sho'ng'ish (PlayerParachuteSystem darajasi bilan bog'langan):
            int lv = (PlayerParachuteSystem.Instance != null)
                ? Mathf.Clamp(PlayerParachuteSystem.Instance.parachuteSpeedLevel, 1, 4)
                : 1;
            float baseLvSpeed = (lv == 1) ? 18f : (lv == 2 ? 28f : (lv == 3 ? 38f : 50f));
            float baseLvSink = (lv == 1) ? 1.35f : (lv == 2 ? 1.00f : (lv == 3 ? 0.72f : 0.48f));
            bool turbo = (lv >= 3) && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
            float turboAdd = turbo ? (lv >= 4 ? 16.0f : 12.0f) : 0f;

            float targetSpeed = baseLvSpeed + turboAdd + (pitch * 8.0f);
            float currentSink = baseLvSink + (pitch * 2.2f);

            currentLiveGliderLv = lv;
            currentLiveGliderSpeed = targetSpeed;

            // [Space] Termal iliq havo oqimi (Yuqoriga ko'tarilish):
            if (Input.GetKey(KeyCode.Space))
            {
                currentSink = -3.8f; // Havoga ko'tarilish!
            }

            Vector3 fwd = player.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude > 0.01f) fwd.Normalize();

            Vector3 moveDelta = (fwd * targetSpeed + Vector3.down * currentSink) * dt;
            player.transform.position += moveDelta;

            // Yerga yoki suvga qo'nishni tekshirish:
            Vector3 curP = player.transform.position;
            float groundH = 0f;
            if (terrain != null) groundH = terrain.SampleHeight(curP) + terrainBaseY;

            // Quruqlikka yoki suv sathiga yaqinlashganda (1.4m):
            if (curP.y <= groundH + 1.4f || curP.y <= 1.2f)
            {
                curP.y = Mathf.Max(groundH + 0.1f, 1.2f);
                player.transform.position = curP;
                break; // Xavfsiz qo'nish!
            }

            yield return null;
        }

        // Parvozdan so'ng paraplan o'yinchi qo'ngan joyga tushib qoladi — [E] bosib sumkaga saqlab olish mumkin!
        if (gliderAudio != null) gliderAudio.Stop();

        gliderObject.transform.SetParent(transform);
        Vector3 landPos = player.transform.position + player.transform.forward * 2.2f;
        if (terrain != null) landPos.y = terrain.SampleHeight(landPos) + terrainBaseY + 0.12f;
        gliderObject.transform.position = landPos;
        gliderObject.transform.rotation = Quaternion.Euler(14f, player.transform.eulerAngles.y, 6f);
        gliderObject.transform.localScale = new Vector3(0.85f, 0.55f, 0.85f);
        isGliderLandedForPickup = true;

        if (cc != null) cc.enabled = true;
        isPlayerGliding = false;

        player.ShowNotification(Loc.T(
            "<color=#7CFC00>🛬 <b>XAVFSIZ QO'NDINGIZ!</b> Parashyut yoniga borib <b>[E]</b> bilan o'zingizga saqlab oling!</color>",
            "<color=#7CFC00>🛬 <b>SAFE LANDING!</b> Walk to the glider and press <b>[E]</b> to pack your parachute!</color>",
            "<color=#7CFC00>🛬 <b>МЯГКАЯ ПОСАДКА!</b> Подойдите и нажмите <b>[E]</b>, чтобы убрать парашют!</color>"
        ), 5.0f);

        if (IslandQuestSystem.Instance != null)
        {
            IslandQuestSystem.Instance.OnGliderFlightCompleted();
        }
    }

    void OnGUI()
    {
        if (!isPlayerGliding || IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen) return;

        if (gliderHudStyle == null)
        {
            gliderHudStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                richText = true
            };
            gliderHudStyle.normal.textColor = new Color(0.80f, 0.98f, 1.0f);
        }

        string turboHint = currentLiveGliderLv >= 3 ? "  •  [Shift] Turbo" : "";
        float w = 700f;
        GUI.Box(new Rect((Screen.width - w) * 0.5f, 16f, w, 38f),
            Loc.T($"🪂 <b>CHO'QQI PARASHYUTI Lv.{currentLiveGliderLv} ({currentLiveGliderSpeed:F0} m/s)</b>  |  [W/S] Balandlik  •  [A/D] Burilish  •  [Space] Ko'tarilish{turboHint}",
                  $"🪂 <b>SUMMIT GLIDER Lv.{currentLiveGliderLv} ({currentLiveGliderSpeed:F0} m/s)</b>  |  [W/S] Pitch  •  [A/D] Turn  •  [Space] Thermal Up{turboHint}",
                  $"🪂 <b>ДЕЛЬТАПЛАН Lv.{currentLiveGliderLv} ({currentLiveGliderSpeed:F0} м/с)</b>  |  [W/S] Тангаж  •  [A/D] Поворот  •  [Space] Вверх{turboHint}"),
            gliderHudStyle);
    }

    public void ResetBeaconState()
    {
        isBeaconLit = false;
        if (beaconFireObj != null) beaconFireObj.SetActive(false);
        if (beaconAltarObj != null) beaconAltarObj.SetActive(enableRescueBeacon);
    }

    /// <summary>
    /// Qutqaruv mayoqini yondirish (Okeandagi qutqaruv kemasiga signal yuborish):
    /// </summary>
    public void LightSignalBeacon(FirstPersonPlayerController player)
    {
        if (!enableRescueBeacon || isBeaconLit) return;
        isBeaconLit = true;

        if (beaconFireObj != null)
        {
            beaconFireObj.SetActive(true);
        }

        player.ShowNotification(Loc.T(
            "<color=#FF4500>🔥 <b>QUTQARUV MAYOQI YONDIRILDI!</b> Osmonga ulkan signal tutuni ko'tarilmoqda...</color>",
            "<color=#FF4500>🔥 <b>RESCUE BEACON LIT!</b> A huge smoke signal is rising into the sky...</color>",
            "<color=#FF4500>🔥 <b>СПАСАТЕЛЬНЫЙ МАЯК ЗАЖЖЁН!</b> В небо поднимается огромный столб дыма...</color>"
        ), 6.0f);

        // Kvest tizimini xabardor qilish:
        if (IslandQuestSystem.Instance != null)
        {
            IslandQuestSystem.Instance.OnBeaconLit();
        }

        // Qutqaruv kemasi gudok ovozini aks-sado berish:
        StartCoroutine(PlayRescueShipFogHornRoutine(player));
    }

    IEnumerator PlayRescueShipFogHornRoutine(FirstPersonPlayerController player)
    {
        yield return new WaitForSeconds(3.5f);

        GameObject hornObj = new GameObject("Rescue_Ship_Horn_Audio");
        AudioSource asrc = hornObj.AddComponent<AudioSource>();
        asrc.spatialBlend = 0f;
        asrc.volume = 0.95f * IslandDemoMenuManager.SfxVolume;

        AudioClip hornClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ShipFoghorn.ogg")
                          ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/ThunderRumble.wav");
        if (hornClip != null)
        {
            asrc.clip = hornClip;
            asrc.Play();
        }

        player.ShowNotification(Loc.T(
            "<color=#00FF7F>🚢 <b>'UZOQ UFQDAN KEMA GUDOKI ESHITILDI!'</b> Qutqaruv kemasi mayoq signalini ko'rdi va orol tomon suzib kelmoqda!</color>",
            "<color=#00FF7F>🚢 <b>'SHIP FOGHORN IN THE DISTANCE!'</b> The rescue ship spotted your beacon and is sailing toward the island!</color>",
            "<color=#00FF7F>🚢 <b>«ВДали слышен гудок корабля!»</b> Спасательный корабль увидел сигнал маяка и плывёт к острову!</color>"
        ), 7.0f);

        Destroy(hornObj, 15.0f);
    }
}
