using UnityEngine;

/// <summary>
/// Haqiqiy 3D To'lqinli Okean Suvi Tizimi (Realistic 3D Ocean Waves & Water System).
/// - 3D to'lqinlar fizikasi (Gerstner Waves): Suv sathi shunchaki tekis taxta emas, balki haqiqiy mavjlanuvchi to'lqinlarga ega.
/// - Ikki rejimli tizim (Dual Mode):
///   1. IslandShore (Standart / Orol sohili): 360 daraja orol atrofida aylanma okean to'ri.
///      Orol relyefi (Terrain) bo'yicha quruqlik va o'rmon hududidagi barcha vertexlar yer sathidan 35 metr
///      chuqurlikka tushiriladi va ularga mutlaqo to'lqin berilmaydi (amplituda = 0).
///      O'rmon ichida bittayam to'lqin paydo bo'lmaydi!
///      Suv faqat sohil chizig'idan boshlanib, 8000 metr uzoqdagi ufqgacha cho'ziladi.
///   2. OpenOceanVoyage: Kema ochiq chuqur okeanda suzayotganda kema bilan birga cheksiz ergashadi.
/// - Dinamik Okean Audio Tizimi:
///   O'yinchi dengizga borganida to'lqinlar shovqini asta-sekin kuchayib, sohil va suvda to'liq eshitiladi.
///   O'rmonga kirganida esa to'lqin shovqini sokinlashib, o'rmon sukunati tiklanadi.
/// - Sohil bo'yida to'lqinlar mayin qumga urilib silliqlashadi (Shoreline Wave Dampening).
/// - Tiniq tropik firuza rangli suv, quyosh jilvasi va to'lqinlar oqimi.
/// </summary>
[ExecuteAlways]
public class RealisticOceanWater : MonoBehaviour
{
    public static RealisticOceanWater Instance { get; private set; }

    public enum OceanMode
    {
        IslandShore,        // Orol sohilidagi 360 daraja dengiz (orol tagiga mutlaqo suv kirmaydi!)
        OpenOceanVoyage     // Ochiq chuqur okeandagi kema sayohati
    }

    [Header("Okean Holati va Sozlamalari")]
    public OceanMode currentMode = OceanMode.IslandShore;
    public float baseWaterLevel = 0.0f;
    public float waveHeightMultiplier = 1.0f;
    public float waveSpeed = 1.6f;

    [Header("Orol Sohili Chegaralari (Island Shore Bounds)")]
    public float shorelineZ = 1054.0f;
    public float islandCoastRadius = 1080.0f;
    public float oceanHorizonRadius = 8000.0f;

    [Header("To'lqin To'ri Sozlamalari (Dynamic Wave Grid)")]
    public int annularAngles = 72; // 360 daraja bo'ylab qirg'oqqa yumshoq yopishuvchi halqalar
    public int annularRings = 26;  // Qirg'oqdan ufqgacha silliq halqalar
    public int gridResolution = 28;
    public float gridDimension = 800.0f;

    private MeshFilter waveMeshFilter;
    private Mesh waveMesh;
    private Vector3[] baseVertices;
    private Vector3[] dynamicVertices;
    private Vector2[] baseUvs;
    private float[] waveDampening;
    private Renderer oceanRenderer;
    private Material cachedOceanMat;
    private bool hasBumpMapProp = false;
    private bool hasBaseMapProp = false;
    private bool usesGpuWaveShader = false;
    private static readonly int PropBumpMap = Shader.PropertyToID("_BumpMap");
    private static readonly int PropBaseMap = Shader.PropertyToID("_BaseMap");
    private static readonly float[] audioTestRadii = new float[] { 5f, 10f, 18f, 26f };
    private static readonly float[] waveCullTestRadii = new float[] { 18f, 40f, 65f, 90f };
    private float waveSmoothResumeFactor = 1.0f;
    public GameObject outerHorizonPlane;
    private GameObject openOceanHorizonSkirt;
    private Mesh openOceanSkirtMesh;
    private Renderer openOceanSkirtRenderer;
    private Vector2 normalMapOffset1 = Vector2.zero;
    private Vector2 normalMapOffset2 = Vector2.zero;
    private AudioSource oceanAudio;
    public bool isAudioMuted { get; private set; } = false;
    private float oceanAudioTimer = 0f;
    private float cachedDistanceToWater = 999f;

    void Awake()
    {
        if (Application.isPlaying && Instance != null && Instance != this)
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void Start()
    {
        SetupRealisticOcean();
        if (Application.isPlaying)
        {
            CacheRuntimeOceanMaterial();
            SetupOceanAudio();
        }
    }

    private void CacheRuntimeOceanMaterial()
    {
        if (!Application.isPlaying || oceanRenderer == null) return;
        cachedOceanMat = oceanRenderer.material;
        if (cachedOceanMat != null)
        {
            hasBumpMapProp = cachedOceanMat.HasProperty(PropBumpMap);
            hasBaseMapProp = cachedOceanMat.HasProperty(PropBaseMap);
            usesGpuWaveShader = cachedOceanMat.shader != null && cachedOceanMat.shader.name == "Custom/RealisticWaterURP";
            if (openOceanSkirtRenderer != null)
            {
                openOceanSkirtRenderer.sharedMaterial = cachedOceanMat;
            }
        }
    }

    void SetupOceanAudio()
    {
        oceanAudio = GetComponent<AudioSource>();
        if (oceanAudio == null) oceanAudio = gameObject.AddComponent<AudioSource>();

        oceanAudio.playOnAwake = false;
        oceanAudio.loop = true;
        oceanAudio.spatialBlend = 0f; // 2D atrof-muhit ovozi
        oceanAudio.volume = 0f;

        AudioClip clip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_OceanWaves.ogg")
                      ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/OceanAmbience.wav");
        if (clip != null)
        {
            oceanAudio.clip = clip;
        }
        isAudioMuted = false;
    }

    /// <summary>
    /// Kema halokatga uchragan vaqtinchalik palla uchun audio o'chirish:
    /// </summary>
    public void StopOceanAudio()
    {
        if (oceanAudio != null)
        {
            oceanAudio.Stop();
            oceanAudio.volume = 0f;
        }
    }

    public void SetupRealisticOcean()
    {
        oceanRenderer = GetComponent<MeshRenderer>();
        if (oceanRenderer == null) oceanRenderer = gameObject.AddComponent<MeshRenderer>();

        // Materialni yuklash yoki yaratish:
        Material waterMat = IslandAssetRegistry.Load<Material>("Assets/Materials/OceanWater_URP.mat");
        if (waterMat == null)
        {
            Shader s = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard", "Diffuse");
            waterMat = new Material(s);
        }

        // Tiniq va shaffof tropik okean suvini sozlash:
        ConfigureTransparentWaterMaterial(waterMat);
        oceanRenderer.sharedMaterial = waterMat;

        // 2. 3D To'lqinli Mesh yaratish (Orol relyefiga qarab o'rmonda suv yer ostiga tushadi):
        BuildWaveMesh();

        // 3. Ortiqcha tekis taxta (outerHorizonPlane) orol relyefini kesib o'tmasligi uchun o'chiriladi:
        EnsureOuterHorizonSkirt(waterMat);
        EnsureOpenOceanHorizonSkirt(waterMat);
        if (Application.isPlaying)
        {
            CacheRuntimeOceanMaterial();
        }
    }

    /// <summary>
    /// Suv yuzasini tiniq, shaffof va quyoshda jilolanuvchi haqiqiy tropik okeanga aylantirish:
    /// </summary>
    public static void ConfigureTransparentWaterMaterial(Material mat)
    {
        if (mat == null) return;

        Shader waterShader = IslandAssetRegistry.TryGetShader("Custom/RealisticWaterURP");
        if (waterShader != null && mat.shader != waterShader)
        {
            mat.shader = waterShader;
        }

        // Tiniq zumrad-moviy va chuqur dengiz gradient ranglari:
        mat.SetColor("_ShallowColor", new Color(0.04f, 0.72f, 0.78f, 0.45f)); // Tiniq tropik firuza
        mat.SetColor("_DeepColor", new Color(0.01f, 0.12f, 0.36f, 0.95f));    // Chuqur quyuq moviy okean
        mat.SetColor("_AbyssColor", new Color(0.005f, 0.06f, 0.18f, 0.98f));  // Tubsiz okean
        mat.SetColor("_FoamColor", new Color(0.96f, 0.98f, 1.0f, 0.92f));     // To'lqin va qirg'oq oppoq ko'pigi
        mat.SetColor("_SSSColor", new Color(0.08f, 0.85f, 0.75f, 1.0f));

        // Quyosh va osmon nurlarining jilolanishi:
        mat.SetFloat("_Smoothness", 0.96f);
        mat.SetFloat("_Metallic", 0.05f);
        mat.SetFloat("_FresnelPower", 4.5f);
        mat.SetFloat("_DepthDistance", 4.5f);
        mat.SetFloat("_FoamDistance", 1.35f);
        mat.SetFloat("_FoamTiling", 0.075f);
        mat.SetFloat("_NormalStrength", 1.15f);
        mat.SetFloat("_WaveScale1", 0.035f);
        mat.SetFloat("_WaveScale2", 0.085f);
        mat.SetFloat("_WaveScale3", 0.220f);

        // URP Transparent yuzasi:
        mat.SetFloat("_Surface", 1.0f);
        mat.SetFloat("_Blend", 0.0f);
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 10;

        // To'lqinlar teksturasi (Normal Map):
        Texture2D normTex = IslandAssetRegistry.Load<Texture2D>("Assets/Textures/Water/WaterNormals.tif") ??
                            IslandAssetRegistry.Load<Texture2D>("Assets/Textures/Water/normalNoise.png");
        if (normTex != null)
        {
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_BumpMap", normTex);
            mat.SetFloat("_BumpScale", 1.15f);
        }

        // To'lqin ko'pigi teksturasi (Foam):
        Texture2D foamTex = IslandAssetRegistry.Load<Texture2D>("Assets/Textures/Water/WaterFoam.png") ??
                            IslandAssetRegistry.Load<Texture2D>("Assets/Textures/Water/basicFoam.png");
        if (foamTex != null)
        {
            mat.SetTexture("_FoamTex", foamTex);
        }
    }

    public void BuildWaveMesh()
    {
        if (waveMeshFilter == null) waveMeshFilter = GetComponent<MeshFilter>();
        if (waveMeshFilter == null) waveMeshFilter = gameObject.AddComponent<MeshFilter>();

        waveMesh = new Mesh();
        waveMesh.name = "Realistic_3D_Ocean_Mesh";
        waveMesh.MarkDynamic();

        if (currentMode == OceanMode.IslandShore)
        {
            // =========================================================================
            // OROL SOHILI REJIMI (360 DARAJA BEPOYON TO'LQINLI OKEAN):
            // Orol markazidan ufqgacha (8000m) silliq to'lqinlanuvchi aylanma to'r.
            // Relyef (Terrain) ustidagi quruqlik va o'rmon hududlari 35 metr yer tagiga
            // tushiriladi (amplituda = 0), shunda o'rmonda bironta ham to'lqin chiqmaydi!
            // =========================================================================
            transform.position = Vector3.zero;
            transform.localScale = Vector3.one;

            int nAngles = Mathf.Max(annularAngles, 96);
            int nRings = Mathf.Max(annularRings, 52);
            int vertCount = (nAngles + 1) * (nRings + 1);

            baseVertices = new Vector3[vertCount];
            dynamicVertices = new Vector3[vertCount];
            baseUvs = new Vector2[vertCount];
            waveDampening = new float[vertCount];
            Color[] colors = new Color[vertCount];
            bool[] isLand = new bool[vertCount];

            Terrain activeT = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
            Vector3 tPos = activeT != null ? activeT.transform.position : new Vector3(-1250f, -32f, -1250f);
            Vector3 tSize = activeT != null ? activeT.terrainData.size : new Vector3(2500f, 650f, 2500f);

            // Vertices yaratish (Orol qirg'og'i atrofida zich, keyin ufq sari kengayuvchi halqalar):
            for (int r = 0; r <= nRings; r++)
            {
                float currentRadius;
                if (r == 0)
                {
                    currentRadius = 0f;
                }
                else if (r <= 14)
                {
                    currentRadius = Mathf.Lerp(40f, 820f, r / 14f);
                }
                else if (r <= 38)
                {
                    // Qirg'oq chizig'i (820m .. 1660m) har ~35 metrda aniq kesiladi — suv o'tloqlarga kirmaydi!
                    currentRadius = Mathf.Lerp(820f, 1660f, (r - 14f) / 24f);
                }
                else
                {
                    float farT = (r - 38f) / Mathf.Max(1f, nRings - 38f);
                    currentRadius = Mathf.Lerp(1660f, oceanHorizonRadius, farT * farT);
                }

                for (int a = 0; a <= nAngles; a++)
                {
                    float angle = (float)a / nAngles * Mathf.PI * 2.0f;
                    float cosA = Mathf.Cos(angle);
                    float sinA = Mathf.Sin(angle);

                    float vx = cosA * currentRadius;
                    float vz = sinA * currentRadius;
                    int idx = r * (nAngles + 1) + a;

                    // Orol relyefi balandligini tekshirish:
                    float terrainY = -999f;
                    bool insideTerrainBounds = (activeT != null && vx >= tPos.x && vx <= tPos.x + tSize.x && vz >= tPos.z && vz <= tPos.z + tSize.z);
                    if (insideTerrainBounds)
                    {
                        terrainY = activeT.SampleHeight(new Vector3(vx, 0f, vz)) + tPos.y;
                    }

                    // Quruqlik holatini aniqlash (Dengiz sathi 0.0m dan baland bo'lgan orol quruqligi):
                    bool land = insideTerrainBounds && terrainY > 0.05f;
                    isLand[idx] = land;

                    // To'lqin kuchi (Wave Dampening) va quruqlikdagi suv chuqurligi:
                    float vertY = baseWaterLevel;
                    if (land)
                    {
                        // Quruqlikda to'lqin nol va vertex quruqlik tagiga tushiriladi (Android Z-fighting oldini oladi):
                        waveDampening[idx] = 0f;
                        vertY = baseWaterLevel - Mathf.Clamp(terrainY * 0.75f, 0.18f, 6.0f);
                    }
                    else if (terrainY <= -3.5f)
                    {
                        // Ochiq chuqur okean
                        waveDampening[idx] = 1.0f;
                    }
                    else
                    {
                        // Sayoz sohil qirg'og'i (-3.5m dan -0.35m gacha mayin so'nib boradi)
                        waveDampening[idx] = Mathf.Clamp01((-terrainY - 0.35f) / 3.15f);
                    }

                    baseVertices[idx] = new Vector3(vx, vertY, vz);
                    dynamicVertices[idx] = baseVertices[idx];
                    colors[idx] = new Color(waveDampening[idx], 0f, 0f, 1f);
                    baseUvs[idx] = new Vector2(vx * 0.02f, vz * 0.02f);
                }
            }

            // Triangles yaratish — OROL ICHKARISIDAGI BARCHA POLIGONLARNI TASHAB KETISH (Hole for Island):
            // Orol markazi, o'rmon, qishloq va tog'lar ustida bironta ham suv uchburchagi hosil bo'lmaydi!
            System.Collections.Generic.List<int> triList = new System.Collections.Generic.List<int>(nRings * nAngles * 6);

            for (int r = 0; r < nRings; r++)
            {
                for (int a = 0; a < nAngles; a++)
                {
                    int cur = r * (nAngles + 1) + a;
                    int next = cur + 1;
                    int top = (r + 1) * (nAngles + 1) + a;
                    int topNext = top + 1;

                    // Agar katakchaning 4 ta burchagi ham quruqlikda (terrainY > 0.05m) bo'lsa,
                    // uning ustida suv poligoni aslo yaratilmaydi!
                    if (isLand[cur] && isLand[next] && isLand[top] && isLand[topNext])
                    {
                        continue;
                    }

                    // 1-uchburchak (cur -> next -> top):
                    triList.Add(cur);
                    triList.Add(next);
                    triList.Add(top);

                    // 2-uchburchak (next -> topNext -> top):
                    triList.Add(next);
                    triList.Add(topNext);
                    triList.Add(top);
                }
            }

            waveMesh.Clear();
            waveMesh.vertices = baseVertices;
            waveMesh.uv = baseUvs;
            waveMesh.colors = colors;
            waveMesh.triangles = triList.ToArray();
            waveMesh.RecalculateNormals();
            waveMesh.bounds = new Bounds(Vector3.zero, new Vector3(30000f, 500f, 30000f));

            waveMeshFilter.sharedMesh = waveMesh;
        }
        else
        {
            // OCHIQ OKEAN REJIMI: Kema atrofidagi 800m markazlashgan to'r
            int res = gridResolution;
            int vertCount = (res + 1) * (res + 1);
            baseVertices = new Vector3[vertCount];
            dynamicVertices = new Vector3[vertCount];
            baseUvs = new Vector2[vertCount];
            waveDampening = new float[vertCount];
            Color[] colors = new Color[vertCount];

            float halfDim = gridDimension * 0.5f;
            float step = gridDimension / res;

            for (int z = 0; z <= res; z++)
            {
                float zPos = -halfDim + z * step;
                for (int x = 0; x <= res; x++)
                {
                    float xPos = -halfDim + x * step;
                    int idx = z * (res + 1) + x;

                    float edgeFrac = Mathf.Max(Mathf.Abs(xPos), Mathf.Abs(zPos)) / Mathf.Max(1f, halfDim);
                    float damp = (edgeFrac > 0.78f) ? Mathf.SmoothStep(1.0f, 0.0f, (edgeFrac - 0.78f) / 0.22f) : 1.0f;

                    baseVertices[idx] = new Vector3(xPos, baseWaterLevel, zPos);
                    dynamicVertices[idx] = baseVertices[idx];
                    baseUvs[idx] = new Vector2(xPos * 0.04f, zPos * 0.04f);
                    waveDampening[idx] = damp;
                    colors[idx] = new Color(damp, 0f, 0f, 1f);
                }
            }

            int quadCount = res * res;
            int[] tris = new int[quadCount * 6];
            int tIdx = 0;

            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    int cur = z * (res + 1) + x;
                    int next = cur + 1;
                    int top = (z + 1) * (res + 1) + x;
                    int topNext = top + 1;

                    tris[tIdx++] = cur;
                    tris[tIdx++] = next;
                    tris[tIdx++] = top;

                    tris[tIdx++] = next;
                    tris[tIdx++] = topNext;
                    tris[tIdx++] = top;
                }
            }

            waveMesh.vertices = baseVertices;
            waveMesh.uv = baseUvs;
            waveMesh.colors = colors;
            waveMesh.triangles = tris;
            waveMesh.RecalculateNormals();
            waveMesh.bounds = new Bounds(Vector3.zero, new Vector3(30000f, 500f, 30000f));

            waveMeshFilter.sharedMesh = waveMesh;
        }
    }

    void EnsureOuterHorizonSkirt(Material mat)
    {
        Transform existing = transform.Find("Okean_Ufq_Tekisligi");
        if (existing != null)
        {
            outerHorizonPlane = existing.gameObject;
            // Orol ichini to'sib o'tmasligi va o'rmonda to'lqin chiqarmasligi uchun doimo nofaol:
            outerHorizonPlane.SetActive(false);
        }
    }

    void EnsureOpenOceanHorizonSkirt(Material mat)
    {
        if (openOceanHorizonSkirt == null)
        {
            Transform existing = transform.Find("Okean_Ochiq_Ufq_Skirt");
            if (existing != null)
            {
                openOceanHorizonSkirt = existing.gameObject;
            }
            else
            {
                openOceanHorizonSkirt = new GameObject("Okean_Ochiq_Ufq_Skirt");
                openOceanHorizonSkirt.transform.SetParent(transform, false);
            }
        }

        openOceanHorizonSkirt.transform.localPosition = Vector3.zero;
        openOceanHorizonSkirt.transform.localRotation = Quaternion.identity;
        openOceanHorizonSkirt.transform.localScale = Vector3.one;

        MeshFilter mf = openOceanHorizonSkirt.GetComponent<MeshFilter>();
        if (mf == null) mf = openOceanHorizonSkirt.AddComponent<MeshFilter>();
        if (openOceanSkirtMesh == null)
        {
            openOceanSkirtMesh = BuildOpenOceanSkirtMesh(gridDimension * 0.5f, 6500f, 64);
        }
        mf.sharedMesh = openOceanSkirtMesh;

        openOceanSkirtRenderer = openOceanHorizonSkirt.GetComponent<MeshRenderer>();
        if (openOceanSkirtRenderer == null) openOceanSkirtRenderer = openOceanHorizonSkirt.AddComponent<MeshRenderer>();
        Material targetMat = (cachedOceanMat != null) ? cachedOceanMat : mat;
        if (targetMat != null) openOceanSkirtRenderer.sharedMaterial = targetMat;
        openOceanSkirtRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        openOceanSkirtRenderer.receiveShadows = false;

        openOceanHorizonSkirt.SetActive(Application.isPlaying && currentMode == OceanMode.OpenOceanVoyage);
    }

    private Mesh BuildOpenOceanSkirtMesh(float innerHalfDim, float outerHorizonR, int angles)
    {
        Mesh m = new Mesh { name = "OpenOcean_HorizonSkirt_Mesh" };
        const int ringCount = 4;
        int stride = angles + 1;
        Vector3[] verts = new Vector3[stride * ringCount];
        Vector2[] uvs = new Vector2[verts.Length];
        Color[] colors = new Color[verts.Length];
        int[] tris = new int[angles * (ringCount - 1) * 6];

        float[] outerRadii = { 0f, 950f, 2600f, outerHorizonR };
        for (int r = 0; r < ringCount; r++)
        {
            for (int a = 0; a <= angles; a++)
            {
                float ang = (a / (float)angles) * Mathf.PI * 2.0f;
                float cosA = Mathf.Cos(ang);
                float sinA = Mathf.Sin(ang);
                float rad;
                if (r == 0)
                {
                    float denom = Mathf.Max(0.0001f, Mathf.Max(Mathf.Abs(cosA), Mathf.Abs(sinA)));
                    rad = innerHalfDim / denom;
                }
                else
                {
                    rad = outerRadii[r];
                }

                float vx = cosA * rad;
                float vz = sinA * rad;
                int idx = r * stride + a;
                verts[idx] = new Vector3(vx, baseWaterLevel, vz);
                uvs[idx] = new Vector2(vx * 0.04f, vz * 0.04f);
                colors[idx] = Color.black;
            }
        }

        int ti = 0;
        for (int r = 0; r < ringCount - 1; r++)
        {
            for (int a = 0; a < angles; a++)
            {
                int cur = r * stride + a;
                int next = cur + 1;
                int top = (r + 1) * stride + a;
                int topNext = top + 1;

                tris[ti++] = cur;
                tris[ti++] = next;
                tris[ti++] = top;

                tris[ti++] = next;
                tris[ti++] = topNext;
                tris[ti++] = top;
            }
        }

        m.vertices = verts;
        m.uv = uvs;
        m.colors = colors;
        m.triangles = tris;
        m.RecalculateNormals();
        m.bounds = new Bounds(Vector3.zero, new Vector3(outerHorizonR * 2.2f, 200f, outerHorizonR * 2.2f));
        return m;
    }

    /// <summary>
    /// Orol sohiliga o'tish: Butun orol atrofida 360 daraja tiniq okean to'lqinlanadi.
    /// </summary>
    public void SetIslandShoreMode()
    {
        transform.position = Vector3.zero;
        transform.localScale = Vector3.one;
        if (openOceanHorizonSkirt != null && openOceanHorizonSkirt.activeSelf)
        {
            openOceanHorizonSkirt.SetActive(false);
        }
        if (outerHorizonPlane != null && outerHorizonPlane.activeSelf)
        {
            outerHorizonPlane.SetActive(false);
        }
        if (currentMode == OceanMode.IslandShore && baseVertices != null) return;
        currentMode = OceanMode.IslandShore;
        BuildWaveMesh();
    }

    /// <summary>
    /// Ochiq okean sayohatiga o'tish: Kema atrofida cheksiz okean ergashadi.
    /// </summary>
    public void SetOpenOceanMode(Vector3 center)
    {
        bool needRebuild = (currentMode != OceanMode.OpenOceanVoyage || baseVertices == null);
        currentMode = OceanMode.OpenOceanVoyage;
        transform.position = new Vector3(center.x, 0.0f, center.z);
        transform.localScale = Vector3.one;

        if (needRebuild)
        {
            BuildWaveMesh();
        }
        Material mat = (cachedOceanMat != null) ? cachedOceanMat : (oceanRenderer != null ? oceanRenderer.sharedMaterial : null);
        EnsureOpenOceanHorizonSkirt(mat);
        if (openOceanHorizonSkirt != null && !openOceanHorizonSkirt.activeSelf)
        {
            openOceanHorizonSkirt.SetActive(Application.isPlaying);
        }
    }

    private float waveUpdateTimer = 0f;

    void Update()
    {
        // Tahrirlash (Edit) rejimida to'lqin meshini mavjudligini ta'minlash:
        if (!Application.isPlaying)
        {
            if (waveMesh == null || baseVertices == null || waveMeshFilter == null || waveMeshFilter.sharedMesh == null)
            {
                SetupRealisticOcean();
            }
            if (outerHorizonPlane != null && outerHorizonPlane.activeSelf)
            {
                outerHorizonPlane.SetActive(false);
            }
            if (openOceanHorizonSkirt != null && openOceanHorizonSkirt.activeSelf)
            {
                openOceanHorizonSkirt.SetActive(false);
            }
            return;
        }

        float t = Time.time * waveSpeed;

        // CPU qotishini kamaytirish va ikki karra to'lqin (CPU+GPU) oldini olish:
        // Custom/RealisticWaterURP shader allaqachon GPU da Gerstner to'lqinlarini hisoblaydi!
        waveUpdateTimer -= Time.deltaTime;
        if (!usesGpuWaveShader && waveMesh != null && baseVertices != null && waveUpdateTimer <= 0f)
        {
            FirstPersonPlayerController fp = FirstPersonPlayerController.Instance;
            bool pauseFarInland = false;
            float distToSea = 0f;

            if (currentMode == OceanMode.IslandShore && fp != null && !fp.isOnShipDeck && !fp.isInWater && !fp.isSwimming)
            {
                Vector3 pPos = fp.transform.position;
                distToSea = EstimateHorizontalDistanceToSea(pPos);
                if (distToSea > 90f && pPos.y < 18f)
                {
                    pauseFarInland = true;
                }
            }

            if (pauseFarInland)
            {
                waveSmoothResumeFactor = 0.35f;
                waveUpdateTimer = 0.25f;
            }
            else
            {
                bool highOverlook = (currentMode == OceanMode.IslandShore && fp != null && !fp.isOnShipDeck && fp.transform.position.y >= 18f && distToSea > 90f);
                waveUpdateTimer = highOverlook ? 0.30f : ((currentMode == OceanMode.IslandShore) ? 0.12f : 0.065f);
                waveSmoothResumeFactor = Mathf.MoveTowards(waveSmoothResumeFactor, 1.0f, 0.22f);

                Vector3 worldPos = transform.position;
                int len = baseVertices.Length;
                float effectiveMult = waveHeightMultiplier * waveSmoothResumeFactor;

                if (currentMode == OceanMode.IslandShore)
                {
                    for (int i = 0; i < len; i++)
                    {
                        Vector3 b = baseVertices[i];
                        float damp = (waveDampening != null && i < waveDampening.Length) ? waveDampening[i] : 1.0f;
                        float h = (damp > 0.002f) ? GetWaveHeightRaw(b.x, b.z, t) * effectiveMult * damp : 0f;
                        dynamicVertices[i] = new Vector3(b.x, b.y + h, b.z);
                    }
                }
                else
                {
                    for (int i = 0; i < len; i++)
                    {
                        Vector3 b = baseVertices[i];
                        float damp = (waveDampening != null && i < waveDampening.Length) ? waveDampening[i] : 1.0f;
                        float h = (damp > 0.002f) ? GetWaveHeightRaw(b.x + worldPos.x, b.z + worldPos.z, t) * effectiveMult * damp : 0f;
                        dynamicVertices[i] = new Vector3(b.x, b.y + h, b.z);
                    }
                }

                waveMesh.SetVertices(dynamicVertices);
                waveMesh.bounds = new Bounds(Vector3.zero, new Vector3(30000f, 500f, 30000f));
            }
        }

        // Ikki yo'nalishli suv to'lqinlari oqimi va quyosh jilvasi (keshlangan material va Shader.PropertyToID bilan):
        if (cachedOceanMat == null && oceanRenderer != null)
        {
            CacheRuntimeOceanMaterial();
        }
        if (cachedOceanMat != null)
        {
            normalMapOffset1 += new Vector2(0.032f, 0.022f) * Time.deltaTime;
            normalMapOffset2 += new Vector2(-0.018f, 0.028f) * Time.deltaTime;

            if (hasBumpMapProp)
            {
                cachedOceanMat.SetTextureOffset(PropBumpMap, normalMapOffset1);
            }
            if (hasBaseMapProp)
            {
                cachedOceanMat.SetTextureOffset(PropBaseMap, normalMapOffset2 * 0.6f);
            }
        }

        // Dengizga borgan sari okean shovqinini dinamik boshqarish:
        UpdateOceanAmbience();
    }

    /// <summary>
    /// To'lqin vertex animatsiyasini pauza qilish uchun o'yinchidan eng yaqin dengiz suvigacha gorizontal masofani aniqlaydi (0 GC).
    /// </summary>
    private float EstimateHorizontalDistanceToSea(Vector3 pos)
    {
        float centerElev = ShipwreckIntroManager.SampleIslandElevation(pos.x, pos.z);
        if (centerElev <= 0.35f) return 0f;

        for (int r = 0; r < waveCullTestRadii.Length; r++)
        {
            float radius = waveCullTestRadii[r];
            for (int i = 0; i < compassDirs.Length; i++)
            {
                Vector2 d = compassDirs[i];
                float elev = ShipwreckIntroManager.SampleIslandElevation(pos.x + d.x * radius, pos.z + d.y * radius);
                if (elev <= 0.25f)
                {
                    return radius;
                }
            }
        }
        return 999f;
    }

    private static readonly Vector2[] compassDirs = new Vector2[]
    {
        new Vector2(0f, 1f),
        new Vector2(0.707f, 0.707f),
        new Vector2(1f, 0f),
        new Vector2(0.707f, -0.707f),
        new Vector2(0f, -1f),
        new Vector2(-0.707f, -0.707f),
        new Vector2(-1f, 0f),
        new Vector2(-0.707f, 0.707f)
    };

    /// <summary>
    /// Personaj orolning istalgan joyida bo'lganda eng yaqin dengiz suvi masofasini hisoblash (Universal Shore Distance).
    /// Orol ichkarisida (o'rmonda Z <= 1055, Oqsoqol lagerida Z=985, qishloq va tog'larda) dengiz shovqini mutlaqo 0 bo'ladi.
    /// </summary>
    private float CalculateDistanceToOceanWater(Vector3 pos)
    {
        // 1. Orol ichkarisi (Z <= 1055m — qalin o'rmon, Oqsoqol uyi va lageri, qishloq, tog'lar):
        // Bu zonada okean ovozi 100% jimjit bo'lishi shart:
        if (pos.z <= 1055f && pos.z >= 350f && pos.x >= 350f && pos.x <= 1050f)
        {
            return 999f;
        }

        // 2. Baland qir yoki tog'da bo'lsa (dengizdan juda uzoq ichki hudud):
        if (pos.y > 5.5f)
        {
            return 999f;
        }

        // 3. Shimoliy sohil (Kema halokati joyi): Z = 1055m dan Z = 1135m gacha bo'lgan quruq sohil qumi:
        if (pos.z > 1055f && pos.x >= 650f && pos.x <= 950f)
        {
            float distToWater = Mathf.Max(0f, 1135f - pos.z);
            return distToWater;
        }

        // 4. Boshqa sohillar uchun relyef balandligi bo'yicha:
        float currentElev = ShipwreckIntroManager.SampleIslandElevation(pos.x, pos.z);
        if (currentElev <= 0.25f || pos.y <= 0.35f)
        {
            return 0f;
        }

        float minWaterDist = 999f;

        for (int i = 0; i < compassDirs.Length; i++)
        {
            Vector2 d = compassDirs[i];
            for (int r = 0; r < audioTestRadii.Length; r++)
            {
                float radius = audioTestRadii[r];
                if (radius >= minWaterDist) break;

                float sampleX = pos.x + d.x * radius;
                float sampleZ = pos.z + d.y * radius;
                float elev = ShipwreckIntroManager.SampleIslandElevation(sampleX, sampleZ);

                // Okean suvi sathi 0.0m:
                if (elev <= 0.25f)
                {
                    minWaterDist = radius;
                    break;
                }
            }
        }

        return minWaterDist;
    }

    /// <summary>
    /// Faqat dengiz yaqiniga (sohilga) borganda to'lqin shovqini chiqadi.
    /// Orol ichkarisida (o'rmonda, chol uyi va tog'larda) ovoz silliq so'nib mutlaqo jimjit bo'ladi.
    /// </summary>
    private void UpdateOceanAmbience()
    {
        if (oceanAudio == null || oceanAudio.clip == null) return;

        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (player == null)
        {
            if (oceanAudio.isPlaying) oceanAudio.volume = Mathf.MoveTowards(oceanAudio.volume, 0f, Time.deltaTime * 0.5f);
            return;
        }

        Vector3 pos = player.transform.position;
        float targetVol = 0f;

        if (currentMode == OceanMode.OpenOceanVoyage)
        {
            // Kirish kinematikasida kema sayohati - to'liq dengiz:
            targetVol = 0.75f;
        }
        else if (player.isOnShipDeck)
        {
            // Kema palubasida - dengiz shovqini:
            cachedDistanceToWater = 0f;
            targetVol = 0.75f;
        }
        else
        {
            // Orol quruqligida: har 0.12 soniyada okeangacha masofani yangilash:
            oceanAudioTimer -= Time.deltaTime;
            if (oceanAudioTimer <= 0f)
            {
                oceanAudioTimer = 0.12f;
                cachedDistanceToWater = CalculateDistanceToOceanWater(pos);
            }

            if (cachedDistanceToWater <= 5.0f)
            {
                // To'g'ridan-to'g'ri to'lqin urilayotgan qirg'oq bo'yida (nam sohil qumida):
                targetVol = 0.78f;
            }
            else if (cachedDistanceToWater <= 25.0f)
            {
                // Sohil qumida yurib dengizga yaqinlashganda / uzoqlashganda silliq o'zgarish (5m - 25m):
                float factor = 1.0f - ((cachedDistanceToWater - 5.0f) / 20.0f);
                targetVol = Mathf.Clamp01(factor) * 0.75f;
            }
            else
            {
                // 25 metrdan uzoqda (ichki orol, o'rmon, Oqsoqol lageri, tog'lar) - dengiz ovozi mutlaqo 0:
                targetVol = 0f;
            }
        }

        // Suv ostida bo'lsa bo'g'iqroq (Underwater muffled pitch):
        if (player.isHeadUnderwater)
        {
            oceanAudio.pitch = Mathf.MoveTowards(oceanAudio.pitch, 0.65f, Time.deltaTime * 2.5f);
            targetVol *= 0.65f;
        }
        else
        {
            oceanAudio.pitch = Mathf.MoveTowards(oceanAudio.pitch, 1.0f, Time.deltaTime * 2.5f);
        }

        targetVol *= IslandDemoMenuManager.AmbientVolume;

        if (targetVol > 0.01f && !oceanAudio.isPlaying)
        {
            oceanAudio.Play();
        }

        oceanAudio.volume = Mathf.MoveTowards(oceanAudio.volume, targetVol, Time.deltaTime * 1.5f);

        if (targetVol <= 0.001f && oceanAudio.volume <= 0.01f)
        {
            oceanAudio.volume = 0f;
            if (oceanAudio.isPlaying)
            {
                oceanAudio.Pause();
            }
        }
    }

    /// <summary>
    /// X va Z koordinatalari bo'yicha to'lqin balandligini hisoblash:
    /// </summary>
    public static float GetWaveHeight(float x, float z, float time)
    {
        return GetWaveHeightRaw(x, z, time);
    }

    /// <summary>
    /// Xom Gerstner to'lqin formulasi:
    /// </summary>
    public static float GetWaveHeightRaw(float x, float z, float time)
    {
        // 1. Asosiy okean to'lqini (Primary Ocean Swell - 40m to'lqin uzunligi):
        float w1 = Mathf.Sin((x * 0.045f + z * 0.032f) + time * 1.55f) * 0.45f;
        // 2. Ko'ndalang to'lqin (Cross Swell - 22m to'lqin uzunligi):
        float w2 = Mathf.Cos((x * -0.065f + z * 0.052f) + time * 2.1f) * 0.28f;
        // 3. Mayin mavj (Chop - 9m to'lqin uzunligi):
        float w3 = Mathf.Sin((x * 0.12f - z * 0.09f) + time * 3.2f) * 0.12f;

        return w1 + w2 + w3;
    }

    void OnDestroy()
    {
        if (waveMesh != null)
        {
            if (Application.isPlaying)
                Destroy(waveMesh);
            else
                DestroyImmediate(waveMesh);
        }
        if (openOceanSkirtMesh != null)
        {
            if (Application.isPlaying)
                Destroy(openOceanSkirtMesh);
            else
                DestroyImmediate(openOceanSkirtMesh);
        }
        if (Application.isPlaying && cachedOceanMat != null)
        {
            Destroy(cachedOceanMat);
            cachedOceanMat = null;
        }
    }
}
