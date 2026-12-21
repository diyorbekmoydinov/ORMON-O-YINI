using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Orolni vizual jihatdan HAQIQIY, yam-yashil va jonli tabiatga aylantiruvchi tizim:
/// 1. To'rtburchak qirg'oq jarliklarini yumshoq, egri chiziqli tabiiy qumli sohillarga aylantirish (klonlangan TerrainData).
/// 2. URP Global Volume Post-Processing (ACES Tonemapping, tabiiy kontrast, yumshoq Bloom va Vignette).
/// 3. Orolning bo'sh va nargi tomonlariga zich o'rmonlar, butalar, gullar va tabiiy qoya toshlarni ekish.
/// 4. Yumshoq dumaloq o'rmon chang/yaltiroq zarralari.
/// </summary>
public class IslandRealismEnhancer : MonoBehaviour
{
    public static IslandRealismEnhancer Instance { get; private set; }

    private Volume globalVolume;
    private VolumeProfile volumeProfile;
    private ColorAdjustments colorAdjustments;
    private Bloom bloom;
    private Vignette vignette;
    private WhiteBalance whiteBalance;

    private TerrainData clonedTerrainData;
    private bool coastlineSmoothed = false;
    private bool worldPopulated = false;
    private bool wildlifeFloraPopulated = false;
    private int deferredInitStage = 0;
    private int startupFramesWaited = 0;
    private GameObject grovesRoot;
    private readonly List<GameObject> groveContainers = new List<GameObject>();
    private float cullTimer = 0.5f;
    private bool wasMapOpen = false;

    private GameObject[] cachedTreePrefabs;
    private GameObject[] cachedAlpineTreePrefabs;
    private GameObject[] cachedBushPrefabs;
    private GameObject[] cachedRockPrefabs;
    private Shader cachedUrpLit;

    private GameObject skyCloudDomeObj;
    private Material skyCloudMat;
    private Texture2D skyCloudTex;
    private Mesh skyCloudMesh;

    private ParticleSystem ambientMotesPS;
    private ParticleSystem.MainModule motesMain;
    private Material motesMat;
    private Texture2D softCircleTex;

    // Dengizning uzoq ufqidagi 360° quyuq tuman halqalari (orolning barcha sohillari va kemadan narida joylashadi):
    public const float MAX_FLIGHT_BEFORE_FOG_RADIUS = 1410f;

    /// <summary>
    /// Kvadrat shakldagi orol qirg'oqlariga mos silliq superellips masofasi (N/S/E/W sohil ~1080m, burchak sohili ~1280m, kema ~1236m).
    /// Shu masofadan tashqarida havo shari qirg'oqlardan o'tib ochiq suv ustida tumanga yaqinlashadi.
    /// </summary>
    public static float EvaluateIslandFogMetric(float x, float z)
    {
        float ax = Mathf.Abs(x) * 0.001f;
        float az = Mathf.Abs(z) * 0.001f;
        float sum4 = ax * ax * ax * ax + az * az * az * az;
        return (sum4 > 0f) ? Mathf.Pow(sum4, 0.25f) * 1000f : 0f;
    }

    public static Vector2 EvaluateIslandFogOutwardNormal(float x, float z)
    {
        Vector2 grad = new Vector2(x * x * x, z * z * z);
        if (grad.sqrMagnitude < 1e-8f)
        {
            Vector2 v = new Vector2(x, z);
            return v.sqrMagnitude > 0.001f ? v.normalized : Vector2.up;
        }
        return grad.normalized;
    }

    public static float EvaluateSquircleContourScale(float angleRad)
    {
        float c = Mathf.Cos(angleRad);
        float s = Mathf.Sin(angleRad);
        float sum4 = c * c * c * c + s * s * s * s;
        return (sum4 > 0.0001f) ? Mathf.Pow(sum4, -0.25f) : 1f;
    }

    public GameObject OceanFogWallRoot { get; private set; }
    private Material oceanFogInnerMat;
    private Material oceanFogOuterMat;
    private Material oceanFogSolidBarrierMat;
    private Texture2D oceanFogTex;
    private Texture2D oceanFogSolidTex;
    private Mesh oceanFogInnerMesh;
    private Mesh oceanFogOuterMesh;
    private Mesh oceanFogSolidWallMesh;
    private Mesh oceanFogSeaBlanketMesh;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        s_urpMaterialCache.Clear();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandRealismEnhancer");
        obj.AddComponent<IslandRealismEnhancer>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void Start()
    {
        // Asosiy Menyu zudlik bilan ochilishi uchun dastlab faqat yengil Post-Processing yaratiladi;
        // og'ir relyef/tuman/kolayder tayyorlash esa keyingi kadrlarga bo'linadi:
        SetupPostProcessing();
    }

    public void EnsureInitializedNow()
    {
        while (deferredInitStage < 4)
        {
            RunNextDeferredInitStage();
        }
        if (!worldPopulated && Terrain.activeTerrain != null)
        {
            worldPopulated = true;
            StartCoroutine(PopulateFarIslandBiomesRoutine(Terrain.activeTerrain));
        }
    }

    private void RunNextDeferredInitStage()
    {
        switch (deferredInitStage)
        {
            case 0:
                if (!coastlineSmoothed && Terrain.activeTerrain != null)
                {
                    coastlineSmoothed = true;
                    SmoothIslandCoastline(Terrain.activeTerrain);
                }
                deferredInitStage = 1;
                break;

            case 1:
                if (OceanFogWallRoot == null)
                {
                    SetupOceanHorizonFogBank();
                }
                if (skyCloudDomeObj == null)
                {
                    SetupSkyCloudDome();
                }
                deferredInitStage = 2;
                break;

            case 2:
                if (ambientMotesPS == null)
                {
                    SetupLivingAtmosphereParticles();
                }
                deferredInitStage = 3;
                break;

            case 3:
                BillboardRenderer[] allBillboards = FindObjectsByType<BillboardRenderer>(FindObjectsInactive.Include);
                for (int i = 0; i < allBillboards.Length; i++)
                {
                    if (allBillboards[i] != null) allBillboards[i].enabled = false;
                }
                GameObject oldGrass = GameObject.Find("Orol_Yashil_Maysalar");
                if (oldGrass != null) oldGrass.SetActive(false);
                FixAllSceneFoliageMaterials();
                EnsureAllSceneTreesHaveColliders();
                deferredInitStage = 4;
                break;
        }
    }

    private static bool IsForestContainer(Transform t)
    {
        if (t == null) return true;
        if (t.childCount > 12) return true;
        string n = t.name;
        return n.IndexOf("Ormoni_Daraxtlar", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               n.IndexOf("Tabiat_Zonalari", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               n.IndexOf("Tabiat_Zonasi_", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               n.IndexOf("Tog_Ormoni_", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               n.IndexOf("Hayvon_Yashash_Ormoni_", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               n.IndexOf("Sohil_Qoyalari_", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private void EnsureAllSceneTreesHaveColliders()
    {
        ChoppableTree[] choppable = FindObjectsByType<ChoppableTree>(FindObjectsInactive.Include);
        var checkedRoots = new HashSet<GameObject>();
        for (int i = 0; i < choppable.Length; i++)
        {
            if (choppable[i] == null) continue;
            GameObject go = choppable[i].gameObject;
            if (IsForestContainer(go.transform))
            {
                Destroy(choppable[i]);
                continue;
            }
            checkedRoots.Add(go);
            ChoppableTree.EnsureSolidTrunkCollider(go);
        }

        // Orol_Ormoni_Daraxtlar ichidagi har bir daraxtning alohida ChoppableTree va CapsuleCollider ini kafolatlash:
        GameObject mainForest = GameObject.Find("Orol_Ormoni_Daraxtlar");
        if (mainForest != null)
        {
            ChoppableTree strayContainerChop = mainForest.GetComponent<ChoppableTree>();
            if (strayContainerChop != null) Destroy(strayContainerChop);

            int cc = mainForest.transform.childCount;
            for (int i = 0; i < cc; i++)
            {
                Transform child = mainForest.transform.GetChild(i);
                if (child == null) continue;
                GameObject treeGo = child.gameObject;
                if (!checkedRoots.Add(treeGo)) continue;

                string lowName = treeGo.name.ToLowerInvariant();
                if (!lowName.Contains("bush") && !lowName.Contains("shrub") && !lowName.Contains("flower") &&
                    !lowName.Contains("fern") && !lowName.Contains("stump") && !lowName.Contains("tonka") &&
                    !lowName.Contains("log") && !lowName.Contains("grass"))
                {
                    if (treeGo.GetComponent<ChoppableTree>() == null) treeGo.AddComponent<ChoppableTree>();
                    ChoppableTree.EnsureSolidTrunkCollider(treeGo);
                }
            }
        }

        // Sahnada oldindan qo'yilgan va alohida turgan barcha daraxtlar ham kesiladigan va qattiq bo'lishini ta'minlash:
        MeshRenderer[] renderers = FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include);
        for (int i = 0; i < renderers.Length; i++)
        {
            MeshRenderer mr = renderers[i];
            if (mr == null) continue;
            string n = mr.gameObject.name;
            Transform root = mr.transform;
            if (root.parent != null && !IsForestContainer(root.parent) &&
                (root.parent.name.IndexOf("Tree", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 root.parent.name.IndexOf("Daraxt", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 root.parent.name.IndexOf("Jungle", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 root.parent.name.IndexOf("Oak", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 root.parent.name.IndexOf("Pine", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 root.parent.name.IndexOf("Spruce", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 root.parent.name.IndexOf("Oaky", System.StringComparison.OrdinalIgnoreCase) >= 0))
            {
                root = root.parent;
                n = root.name;
            }

            if (IsForestContainer(root)) continue;

            if (n.IndexOf("Tree", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("Daraxt", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("TallJungle", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("Plane_Tree", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("Spruce", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("Oaky", System.StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }

            if (!checkedRoots.Add(root.gameObject)) continue;
            if (root.GetComponent<ChoppableTree>() == null)
            {
                string lowName = n.ToLowerInvariant();
                if (!lowName.Contains("bush") && !lowName.Contains("shrub") && !lowName.Contains("flower") &&
                    !lowName.Contains("fern") && !lowName.Contains("stump") && !lowName.Contains("tonka") &&
                    !lowName.Contains("log") && !lowName.Contains("grass"))
                {
                    root.gameObject.AddComponent<ChoppableTree>();
                }
            }

            Collider existingCol = root.GetComponentInChildren<Collider>(true);
            if (existingCol == null || existingCol.isTrigger || !existingCol.enabled)
            {
                ChoppableTree.EnsureSolidTrunkCollider(root.gameObject);
            }
        }
    }

    void OnDestroy()
    {
        if (volumeProfile != null) Destroy(volumeProfile);
        if (motesMat != null) Destroy(motesMat);
        if (softCircleTex != null) Destroy(softCircleTex);
        if (oceanFogInnerMat != null) Destroy(oceanFogInnerMat);
        if (oceanFogOuterMat != null) Destroy(oceanFogOuterMat);
        if (oceanFogSolidBarrierMat != null) Destroy(oceanFogSolidBarrierMat);
        if (oceanFogTex != null) Destroy(oceanFogTex);
        if (oceanFogSolidTex != null) Destroy(oceanFogSolidTex);
        if (oceanFogInnerMesh != null) Destroy(oceanFogInnerMesh);
        if (oceanFogOuterMesh != null) Destroy(oceanFogOuterMesh);
        if (oceanFogSolidWallMesh != null) Destroy(oceanFogSolidWallMesh);
        if (oceanFogSeaBlanketMesh != null) Destroy(oceanFogSeaBlanketMesh);
        if (skyCloudMat != null) Destroy(skyCloudMat);
        if (skyCloudTex != null) Destroy(skyCloudTex);
        if (skyCloudMesh != null) Destroy(skyCloudMesh);
        if (clonedTerrainData != null) Destroy(clonedTerrainData);
    }

    private void FixAllSceneFoliageMaterials()
    {
        MeshRenderer[] renderers = FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include);
        HashSet<Material> visited = new HashSet<Material>();
        for (int i = 0; i < renderers.Length; i++)
        {
            MeshRenderer mr = renderers[i];
            if (mr == null) continue;
            string goName = mr.gameObject.name.ToLowerInvariant();
            Material[] mats = mr.sharedMaterials;
            if (mats == null) continue;
            for (int m = 0; m < mats.Length; m++)
            {
                Material mat = mats[m];
                if (mat == null || !visited.Add(mat)) continue;
                string matName = mat.name.ToLowerInvariant();
                bool isFoliage = IsFoliageMaterialName(matName) || goName.Contains("leaf") || goName.Contains("foliage") || goName.Contains("spruce") || goName.Contains("fern");
                bool isBark = IsBarkMaterialName(matName);
                if (isFoliage || isBark)
                {
                    ApplyMatteFoliageSettings(mat, isFoliage, isBark);
                }
            }
        }
    }

    private static bool IsFoliageMaterialName(string lowerName)
    {
        return lowerName.Contains("foliage") || lowerName.Contains("leaf") || lowerName.Contains("leaves") ||
               lowerName.Contains("spruce") || lowerName.Contains("pine") || lowerName.Contains("flower") ||
               lowerName.Contains("grass") || lowerName.Contains("fern") || lowerName.Contains("bush") ||
               lowerName.Contains("shrub") || lowerName.Contains("branch") || lowerName.Contains("hiplants") ||
               lowerName.Contains("conifer");
    }

    private static bool IsBarkMaterialName(string lowerName)
    {
        return lowerName.Contains("bark") || lowerName.Contains("trunk");
    }

    private static void ApplyMatteFoliageSettings(Material mat, bool isFoliage, bool isBark)
    {
        if (mat == null) return;
        if (isFoliage)
        {
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.04f);
            if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights", 0f);
            if (mat.HasProperty("_EnvironmentReflections")) mat.SetFloat("_EnvironmentReflections", 0f);
            if (mat.HasProperty("_AlphaToMask")) mat.SetFloat("_AlphaToMask", 0f);
            mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            if (mat.HasProperty("_AlphaClip") && mat.GetFloat("_AlphaClip") > 0.5f && mat.HasProperty("_Cutoff"))
            {
                if (mat.GetFloat("_Cutoff") < 0.42f) mat.SetFloat("_Cutoff", 0.42f);
            }
        }
        else if (isBark)
        {
            if (mat.HasProperty("_Smoothness") && mat.GetFloat("_Smoothness") > 0.2f)
            {
                mat.SetFloat("_Smoothness", 0.12f);
            }
        }
    }

    /// <summary>
    /// Orol chetidagi to'g'ri chiziqli jarlik va keskin kvadrat qirg'oqlarni
    /// Perlin shovqini bilan yumshoq egri qumli sohillarga aylantiradi (asosiy assetni buzmasdan!).
    /// </summary>
    private void SmoothIslandCoastline(Terrain terrain)
    {
        if (terrain == null || terrain.terrainData == null) return;

        TerrainData origTd = terrain.terrainData;
        TerrainData td = Instantiate(origTd);
        td.name = origTd.name + "_RuntimeSmoothCoast";
        clonedTerrainData = td;

        int res = td.heightmapResolution;
        float[,] heights = td.GetHeights(0, 0, res, res);

        Vector3 tPos = terrain.transform.position;
        Vector3 tSize = td.size;
        float zeroWaterNorm = Mathf.Clamp01((0f - tPos.y) / Mathf.Max(1f, tSize.y));
        float deepOceanNorm = Mathf.Clamp01((-4.8f - tPos.y) / Mathf.Max(1f, tSize.y));

        // Kema halokati sohili (788, 1075) va atrofidagi yashil sohil o'tloqlari to'liq quruq saqlanadi:
        Vector2 shipwreckBeach = new Vector2(788f, 1075f);

        float marginOuter = 68f;
        for (int iz = 0; iz < res; iz++)
        {
            float wz = tPos.z + (iz / (float)(res - 1)) * tSize.z;
            float distZ = Mathf.Min(wz - tPos.z, (tPos.z + tSize.z) - wz);

            for (int ix = 0; ix < res; ix++)
            {
                float wx = tPos.x + (ix / (float)(res - 1)) * tSize.x;
                float distX = Mathf.Min(wx - tPos.x, (tPos.x + tSize.x) - wx);

                float edgeDist = Mathf.Min(distX, distZ);
                if (edgeDist > marginOuter + 28f) continue;

                float curH = heights[iz, ix];
                if (curH <= deepOceanNorm) continue;

                // Egri chiziqli tabiiy ko'rfaz va yarimorollar uchun Perlin to'lqini (faqat eng tashqi chetda):
                float waveNoise = (Mathf.PerlinNoise(wx * 0.0045f + 13.7f, wz * 0.0045f + 29.1f) - 0.5f) * 44f;
                float effectiveMargin = Mathf.Clamp(marginOuter + waveNoise, 36f, 92f);

                // Kemaga va sohil o'tloqlariga yaqin quruq hudud (240m radius) aslo suv ostiga tushmasin:
                float beachDist = Vector2.Distance(new Vector2(wx, wz), shipwreckBeach);
                if (beachDist < 240f) continue;
                float beachProtect = Mathf.Clamp01((beachDist - 240f) / 90f);

                if (edgeDist < effectiveMargin)
                {
                    float t = Mathf.Clamp01(edgeDist / Mathf.Max(24f, effectiveMargin));
                    float smoothT = t * t * (3f - 2f * t);
                    float tapered = Mathf.Lerp(deepOceanNorm, curH, smoothT);
                    // Chetdagi oxirgi 16m har doim suv ostiga silliq tushsin:
                    float outerFade = Mathf.Clamp01((edgeDist - 10f) / 22f);
                    tapered = Mathf.Lerp(deepOceanNorm, tapered, outerFade);

                    float blended = Mathf.Lerp(curH, Mathf.Min(curH, tapered), beachProtect);
                    heights[iz, ix] = blended;
                }
                else if (curH > zeroWaterNorm && edgeDist < 18f)
                {
                    heights[iz, ix] = deepOceanNorm;
                }
            }
        }

        td.SetHeights(0, 0, heights);
        PaintRealisticGeologicalSplatmap(td, heights, tPos);
        terrain.terrainData = td;
        TerrainCollider tc = terrain.GetComponent<TerrainCollider>();
        if (tc != null) tc.terrainData = td;
        terrain.Flush();

        if (RealisticOceanWater.Instance != null && RealisticOceanWater.Instance.currentMode == RealisticOceanWater.OceanMode.IslandShore)
        {
            RealisticOceanWater.Instance.BuildWaveMesh();
        }
    }

    /// <summary>
    /// Tog' va vodiy relyefidagi sun'iy "kamuflyaj/dog'" ranglarini olib tashlab,
    /// balandlik, qiyalik va yumshoq Perlin FBM shovqiniga ko'ra tabiiy geologik qatlamlarni chizadi.
    /// </summary>
    private void PaintRealisticGeologicalSplatmap(TerrainData td, float[,] heights, Vector3 tPos)
    {
        if (td == null || td.alphamapLayers < 8) return;

        int aw = td.alphamapWidth;
        int ah = td.alphamapHeight;
        int layers = td.alphamapLayers;
        int hRes = td.heightmapResolution;
        Vector3 tSize = td.size;
        float[,,] map = new float[ah, aw, layers];

        float cellX = tSize.x / Mathf.Max(1, hRes - 1);
        float cellZ = tSize.z / Mathf.Max(1, hRes - 1);
        Vector2 shipwreckBeach = new Vector2(788f, 1075f);

        for (int az = 0; az < ah; az++)
        {
            float nz = az / (float)Mathf.Max(1, ah - 1);
            float fhz = nz * (hRes - 1);
            int iz0 = Mathf.Clamp(Mathf.FloorToInt(fhz), 0, hRes - 1);
            int iz1 = Mathf.Min(hRes - 1, iz0 + 1);
            float tz = fhz - iz0;
            int izPrev = Mathf.Max(0, iz0 - 1);
            int izNext = Mathf.Min(hRes - 1, iz0 + 1);
            float wz = tPos.z + nz * tSize.z;

            for (int ax = 0; ax < aw; ax++)
            {
                float nx = ax / (float)Mathf.Max(1, aw - 1);
                float fhx = nx * (hRes - 1);
                int ix0 = Mathf.Clamp(Mathf.FloorToInt(fhx), 0, hRes - 1);
                int ix1 = Mathf.Min(hRes - 1, ix0 + 1);
                float tx = fhx - ix0;
                int ixPrev = Mathf.Max(0, ix0 - 1);
                int ixNext = Mathf.Min(hRes - 1, ix0 + 1);
                float wx = tPos.x + nx * tSize.x;

                float h00 = heights[iz0, ix0];
                float h10 = heights[iz0, ix1];
                float h01 = heights[iz1, ix0];
                float h11 = heights[iz1, ix1];
                float normH = Mathf.Lerp(Mathf.Lerp(h00, h10, tx), Mathf.Lerp(h01, h11, tx), tz);
                float worldY = tPos.y + normH * tSize.y;

                float dhdx = ((heights[iz0, ixNext] - heights[iz0, ixPrev]) * tSize.y) / Mathf.Max(0.01f, (ixNext - ixPrev) * cellX);
                float dhdz = ((heights[izNext, ix0] - heights[izPrev, ix0]) * tSize.y) / Mathf.Max(0.01f, (izNext - izPrev) * cellZ);
                float slopeDeg = Mathf.Atan(Mathf.Sqrt(dhdx * dhdx + dhdz * dhdz)) * Mathf.Rad2Deg;

                float nMacro = Mathf.PerlinNoise(wx * 0.0020f + 7.3f, wz * 0.0020f + 19.1f);
                float nMid = Mathf.PerlinNoise(wx * 0.0065f + 41.7f, wz * 0.0065f + 83.2f);
                float nDetail = Mathf.PerlinNoise(wx * 0.0180f + 12.4f, wz * 0.0180f + 54.9f);

                // 0: Sohil qumi (Sand)
                float sandLine = 4.2f + (nMid - 0.5f) * 3.0f;
                float sandW = 1f - Mathf.SmoothStep(sandLine - 1.6f, sandLine + 2.4f, worldY);
                float shipDist = Vector2.Distance(new Vector2(wx, wz), shipwreckBeach);
                if (shipDist < 105f && worldY < 9.5f)
                {
                    float shipSand = (1f - Mathf.SmoothStep(45f, 105f, shipDist)) * (1f - Mathf.SmoothStep(4f, 9.5f, worldY));
                    sandW = Mathf.Max(sandW, shipSand * 0.9f);
                }

                // 4 & 7: Tik qoyalar va baland tog' cho'qqisi (Granit va Qoramtir Qoya)
                float cliffWeight = Mathf.SmoothStep(25f, 41f, slopeDeg);
                float summitRock = Mathf.SmoothStep(132f, 185f, worldY + (nMacro - 0.5f) * 20f);
                float rockTotal = Mathf.Clamp01(Mathf.Max(cliffWeight, summitRock * 0.85f));
                float rockSplit = Mathf.SmoothStep(0.32f, 0.72f, nMid * 0.65f + nDetail * 0.35f);
                float cliff1W = rockTotal * (1f - rockSplit);
                float cliff2W = rockTotal * rockSplit;

                // Qolgan yumshoq qatlam uchun ulush:
                float soilBudget = Mathf.Max(0f, 1f - sandW) * (1f - rockTotal);

                // 5: Tog' etagi va qiyalikdagi moxli tosh (MossyRock)
                float mossSlope = Mathf.SmoothStep(16f, 29f, slopeDeg) * (1f - Mathf.SmoothStep(34f, 45f, slopeDeg));
                float mossHeight = Mathf.SmoothStep(52f, 118f, worldY + (nMacro - 0.5f) * 24f);
                float mossRatio = Mathf.Clamp01(Mathf.Max(mossSlope * 0.78f, mossHeight * 0.72f) * (0.55f + 0.45f * nMid));
                float mossyRockW = soilBudget * mossRatio;

                float greenBudget = Mathf.Max(0f, soilBudget - mossyRockW);

                // 3 & 6: O'rmon tagi va bargli tuproqning mayin tabiiy o'tishi (keskin dog'siz!)
                float forestMask = (worldY > 8f && worldY < 95f) ? (1f - Mathf.SmoothStep(16f, 25f, slopeDeg)) : 0f;
                float floorDapple = forestMask * Mathf.SmoothStep(0.50f, 0.86f, nMid * 0.7f + nDetail * 0.3f) * 0.24f;
                float dirt1W = greenBudget * floorDapple * (1f - nDetail * 0.5f);
                float dirt2W = greenBudget * floorDapple * (nDetail * 0.5f);

                // 1 & 2: Yam-yashil o'tloq va chuqur tog' o'rmoni yashili
                float grassBudget = Mathf.Max(0f, greenBudget - dirt1W - dirt2W);
                float elevGreen = Mathf.SmoothStep(18f, 115f, worldY);
                float deepMix = Mathf.Clamp01(Mathf.Lerp(0.35f, 0.82f, elevGreen) + (nMacro - 0.5f) * 0.42f);
                float grass1W = grassBudget * (1f - deepMix);
                float grass2W = grassBudget * deepMix;

                map[az, ax, 0] = sandW * (1f - rockTotal * 0.65f);
                map[az, ax, 1] = grass1W;
                map[az, ax, 2] = grass2W;
                map[az, ax, 3] = dirt1W;
                map[az, ax, 4] = cliff1W;
                map[az, ax, 5] = mossyRockW;
                map[az, ax, 6] = dirt2W;
                map[az, ax, 7] = cliff2W;

                float sum = 0f;
                for (int l = 0; l < layers; l++) sum += map[az, ax, l];
                if (sum > 0.0001f)
                {
                    float inv = 1f / sum;
                    for (int l = 0; l < layers; l++) map[az, ax, l] *= inv;
                }
                else
                {
                    map[az, ax, 2] = 1f;
                }
            }
        }

        td.SetAlphamaps(0, 0, map);
    }

    private void SetupPostProcessing()
    {
        GameObject volObj = new GameObject("Island_Realism_GlobalVolume");
        volObj.transform.SetParent(transform, false);
        globalVolume = volObj.AddComponent<Volume>();
        globalVolume.isGlobal = true;
        globalVolume.priority = 8f;
        globalVolume.weight = 1.0f;

        volumeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        globalVolume.sharedProfile = volumeProfile;

        Tonemapping tm = volumeProfile.Add<Tonemapping>(true);
        tm.mode.overrideState = true;
        tm.mode.value = TonemappingMode.ACES;

        colorAdjustments = volumeProfile.Add<ColorAdjustments>(true);
        colorAdjustments.postExposure.overrideState = true;
        colorAdjustments.contrast.overrideState = true;
        colorAdjustments.saturation.overrideState = true;
        colorAdjustments.postExposure.value = 0.08f;
        colorAdjustments.contrast.value = 11f;
        colorAdjustments.saturation.value = 14f;

        bloom = volumeProfile.Add<Bloom>(true);
        bloom.threshold.overrideState = true;
        bloom.intensity.overrideState = true;
        bloom.scatter.overrideState = true;
        bloom.threshold.value = 1.08f;
        bloom.intensity.value = 0.28f;
        bloom.scatter.value = 0.65f;

        vignette = volumeProfile.Add<Vignette>(true);
        vignette.intensity.overrideState = true;
        vignette.smoothness.overrideState = true;
        vignette.intensity.value = 0.16f;
        vignette.smoothness.value = 0.45f;

        whiteBalance = volumeProfile.Add<WhiteBalance>(true);
        whiteBalance.temperature.overrideState = true;
        whiteBalance.tint.overrideState = true;
        whiteBalance.temperature.value = 3f;
        whiteBalance.tint.value = 0f;
    }

    private Texture2D BuildSoftCircleTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - r);
                a = a * a * (3f - 2f * a);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        return tex;
    }

    private void SetupLivingAtmosphereParticles()
    {
        GameObject psObj = new GameObject("Island_Living_Air_Particles");
        psObj.transform.SetParent(transform, false);
        ambientMotesPS = psObj.AddComponent<ParticleSystem>();

        motesMain = ambientMotesPS.main;
        motesMain.loop = true;
        motesMain.maxParticles = 45;
        motesMain.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 8.0f);
        motesMain.startSpeed = new ParticleSystem.MinMaxCurve(0.12f, 0.42f);
        motesMain.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.048f);
        motesMain.simulationSpace = ParticleSystemSimulationSpace.World;
        motesMain.playOnAwake = true;

        var emission = ambientMotesPS.emission;
        emission.rateOverTime = 7f;

        var shape = ambientMotesPS.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(26f, 6f, 26f);

        var noise = ambientMotesPS.noise;
        noise.enabled = true;
        noise.strength = 0.45f;
        noise.frequency = 0.40f;

        softCircleTex = BuildSoftCircleTexture(64);

        Shader s = IslandAssetRegistry.FindTransparentShader();
        if (s != null)
        {
            motesMat = new Material(s);
            if (motesMat.HasProperty("_BaseMap")) motesMat.SetTexture("_BaseMap", softCircleTex);
            motesMat.mainTexture = softCircleTex;
            if (motesMat.HasProperty("_SrcBlend")) motesMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (motesMat.HasProperty("_DstBlend")) motesMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (motesMat.HasProperty("_ZWrite")) motesMat.SetInt("_ZWrite", 0);
            if (motesMat.HasProperty("_Cull")) motesMat.SetInt("_Cull", (int)CullMode.Off);
            if (motesMat.HasProperty("_UseVertexColor")) motesMat.SetFloat("_UseVertexColor", 1f);
            if (motesMat.HasProperty("_FogInfluence")) motesMat.SetFloat("_FogInfluence", 0f);
            motesMat.renderQueue = 3000;
            Color mCol = new Color(1f, 0.94f, 0.72f, 0.35f);
            motesMat.color = mCol;
            if (motesMat.HasProperty("_BaseColor")) motesMat.SetColor("_BaseColor", mCol);

            var pr = ambientMotesPS.GetComponent<ParticleSystemRenderer>();
            if (pr != null) pr.sharedMaterial = motesMat;
        }
    }

    void Update()
    {
        if (deferredInitStage < 4)
        {
            if (startupFramesWaited < 2)
            {
                startupFramesWaited++;
            }
            else
            {
                RunNextDeferredInitStage();
            }
        }

        if (!IslandDemoMenuManager.IsMenuOpen)
        {
            if (deferredInitStage < 4)
            {
                EnsureInitializedNow();
            }
            else if (!worldPopulated && Terrain.activeTerrain != null)
            {
                worldPopulated = true;
                StartCoroutine(PopulateFarIslandBiomesRoutine(Terrain.activeTerrain));
            }
            else if (worldPopulated && !wildlifeFloraPopulated && Terrain.activeTerrain != null &&
                     IslandWildAnimalsSystem.Instance != null &&
                     IslandWildAnimalsSystem.Instance.WildlifeSpawned &&
                     IslandWildAnimalsSystem.AllHerdCenters.Count > 0)
            {
                wildlifeFloraPopulated = true;
                StartCoroutine(PopulateWildlifeHabitatFloraRoutine(Terrain.activeTerrain));
            }
        }

        UpdateDynamicPostProcessing();
        UpdateAirParticles();
        UpdateOceanHorizonFogBank();
        UpdateSkyCloudDome();
        UpdateGroveCulling();
    }

    public void SetOceanFogWallVisible(bool visible)
    {
        if (OceanFogWallRoot != null && OceanFogWallRoot.activeSelf != visible)
        {
            OceanFogWallRoot.SetActive(visible);
        }
    }

    private void SetupOceanHorizonFogBank()
    {
        OceanFogWallRoot = new GameObject("Okean_Quyuq_Tuman_Halqasi");

        int w = 128;
        int h = 128;
        oceanFogTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        oceanFogTex.wrapModeU = TextureWrapMode.Repeat;
        oceanFogTex.wrapModeV = TextureWrapMode.Clamp;

        for (int y = 0; y < h; y++)
        {
            float v = y / (float)(h - 1);
            // Pastki dengiz va o'rta balandlikda 100% quyuq tuman, faqat eng yuqori osmon qismida yumshoq erib ketadi:
            float vertFade = (v < 0.55f)
                ? 1.0f
                : Mathf.Pow(Mathf.Clamp01(1f - (v - 0.55f) / 0.45f), 1.35f);

            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                float ang = u * Mathf.PI * 2f;
                float nx = Mathf.Cos(ang) * 2.2f + 10f;
                float nz = Mathf.Sin(ang) * 2.2f + 10f;
                float n1 = Mathf.PerlinNoise(nx + v * 2.5f, nz);
                float n2 = Mathf.PerlinNoise(nx * 2.4f, nz * 2.4f + v * 4f);
                float wisp = Mathf.Lerp(0.86f, 1.0f, n1 * 0.65f + n2 * 0.35f);
                float alpha = Mathf.Clamp01(vertFade * wisp);
                oceanFogTex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        oceanFogTex.Apply();

        // Tashqi to'siq va dengiz yuzasi uchun 100% shaffof bo'lmagan (narigi tomon mutlaqo ko'rinmaydigan) gradient tekstura:
        oceanFogSolidTex = new Texture2D(4, 64, TextureFormat.RGBA32, false);
        oceanFogSolidTex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < 64; y++)
        {
            float v = y / 63f;
            float a = (v <= 0.72f) ? 1.0f : Mathf.SmoothStep(1.0f, 0.0f, (v - 0.72f) / 0.28f);
            Color c = new Color(1f, 1f, 1f, a);
            for (int x = 0; x < 4; x++) oceanFogSolidTex.SetPixel(x, y, c);
        }
        oceanFogSolidTex.Apply();

        Shader s = IslandAssetRegistry.FindTransparentShader();
        oceanFogInnerMat = CreateFogRingMaterial(s, oceanFogTex, 3010);
        oceanFogOuterMat = CreateFogRingMaterial(s, oceanFogTex, 3011);
        oceanFogSolidBarrierMat = CreateFogRingMaterial(s, oceanFogSolidTex, 3009);

        // 1) Yumshoq ichki tuman pardasi (qirg'oq va kemadan kamida 300-440m narida, faqat ochiq dengizda: R=1520m)
        // 2) O'rta quyuq tuman (R=1630m), 3) Baland 100% ko'rinmas tashqi tuman devori (R=1720m, 1450m balandlik)
        // 4) Tumandan narigi butun dengiz yuzasini yopuvchi gorizontal tuman qatlami (1480m..8250m — daryo/dengizning narigi tomoni aslo ko'rinmaydi!):
        oceanFogInnerMesh = BuildFogCylinderMesh(1520f, 680f, -55f, 72);
        oceanFogOuterMesh = BuildFogCylinderMesh(1630f, 950f, -75f, 72);
        oceanFogSolidWallMesh = BuildFogCylinderMesh(1720f, 1450f, -120f, 72);
        oceanFogSeaBlanketMesh = BuildFogSeaBlanketMesh(1480f, 1720f, 8250f, 2.2f, 72);

        CreateFogCylinderChild("Tuman_Dengiz_Qoplamasi", oceanFogSeaBlanketMesh, oceanFogSolidBarrierMat);
        CreateFogCylinderChild("Tuman_Halqa_Tashqi_Zich", oceanFogSolidWallMesh, oceanFogSolidBarrierMat);
        CreateFogCylinderChild("Tuman_Halqa_Ichki", oceanFogInnerMesh, oceanFogInnerMat);
        CreateFogCylinderChild("Tuman_Halqa_Tashqi", oceanFogOuterMesh, oceanFogOuterMat);
    }

    private Material CreateFogRingMaterial(Shader s, Texture2D tex, int renderQueue)
    {
        if (s == null)
        {
            s = IslandAssetRegistry.FindTransparentShader();
        }
        if (s == null) return null;

        Material m = new Material(s);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        m.mainTexture = tex;
        if (m.HasProperty("_SrcBlend")) m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (m.HasProperty("_DstBlend")) m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_ZWrite")) m.SetInt("_ZWrite", 0);
        if (m.HasProperty("_Cull")) m.SetInt("_Cull", (int)CullMode.Off);
        if (m.HasProperty("_UseVertexColor")) m.SetFloat("_UseVertexColor", 0f);
        if (m.HasProperty("_FogInfluence")) m.SetFloat("_FogInfluence", 0f);
        if (s.name.Contains("Universal Render Pipeline"))
        {
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }
        m.renderQueue = renderQueue;
        return m;
    }

    private void CreateFogCylinderChild(string childName, Mesh mesh, Material mat)
    {
        if (mat == null) return;
        GameObject obj = new GameObject(childName);
        obj.transform.SetParent(OceanFogWallRoot.transform, false);
        MeshFilter mf = obj.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        MeshRenderer mr = obj.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    private Mesh BuildFogCylinderMesh(float radius, float height, float bottomY, int segments)
    {
        Mesh m = new Mesh();
        m.name = "OceanFogRing_" + Mathf.RoundToInt(radius);
        int vertCount = (segments + 1) * 2;
        Vector3[] verts = new Vector3[vertCount];
        Vector2[] uvs = new Vector2[vertCount];
        int[] tris = new int[segments * 6];

        for (int i = 0; i <= segments; i++)
        {
            float frac = i / (float)segments;
            float ang = frac * Mathf.PI * 2f;
            float contourRad = radius * EvaluateSquircleContourScale(ang);
            float x = Mathf.Cos(ang) * contourRad;
            float z = Mathf.Sin(ang) * contourRad;
            int idx = i * 2;
            verts[idx] = new Vector3(x, bottomY, z);
            verts[idx + 1] = new Vector3(x, bottomY + height, z);
            uvs[idx] = new Vector2(frac * 4f, 0f);
            uvs[idx + 1] = new Vector2(frac * 4f, 1f);
        }

        int ti = 0;
        for (int i = 0; i < segments; i++)
        {
            int b0 = i * 2;
            int t0 = b0 + 1;
            int b1 = b0 + 2;
            int t1 = b0 + 3;
            tris[ti++] = b0; tris[ti++] = t0; tris[ti++] = b1;
            tris[ti++] = b1; tris[ti++] = t0; tris[ti++] = t1;
        }

        m.vertices = verts;
        m.uv = uvs;
        m.triangles = tris;
        m.RecalculateNormals();
        m.bounds = new Bounds(Vector3.zero, new Vector3(radius * 2.6f, height + 100f, radius * 2.6f));
        return m;
    }

    /// <summary>
    /// Tumandan tashqaridagi butun dengiz sathini ufqgacha tuman bilan to'liq berkituvchi gorizontal halqa:
    /// Orol va qirg'oq sohillari mutlaqo tiniq qoladi, faqat dengiz/daryoning narigi tomoni ko'rinmaydi!
    /// </summary>
    private Mesh BuildFogSeaBlanketMesh(float fadeStartR, float solidR, float outerR, float yPos, int segments)
    {
        Mesh m = new Mesh();
        m.name = "OceanFogSeaBlanket";
        int ringCount = 3;
        float[] radii = { fadeStartR, solidR, outerR };
        //oceanFogSolidTex da v=1.0 -> alpha=0 (shaffof boshlanish), v=0.35 -> alpha=1.0 (100% quyuq tuman):
        float[] vCoords = { 1.0f, 0.35f, 0.15f };

        Vector3[] verts = new Vector3[(segments + 1) * ringCount];
        Vector2[] uvs = new Vector2[verts.Length];
        int[] tris = new int[segments * (ringCount - 1) * 6];

        for (int r = 0; r < ringCount; r++)
        {
            float rad = radii[r];
            for (int i = 0; i <= segments; i++)
            {
                float frac = i / (float)segments;
                float ang = frac * Mathf.PI * 2f;
                float contourScale = (r < 2) ? EvaluateSquircleContourScale(ang) : 1.0f;
                float contourRad = rad * contourScale;
                int idx = r * (segments + 1) + i;
                verts[idx] = new Vector3(Mathf.Cos(ang) * contourRad, yPos, Mathf.Sin(ang) * contourRad);
                uvs[idx] = new Vector2(frac, vCoords[r]);
            }
        }

        int ti = 0;
        int stride = segments + 1;
        for (int r = 0; r < ringCount - 1; r++)
        {
            for (int i = 0; i < segments; i++)
            {
                int i0 = r * stride + i;
                int i1 = i0 + 1;
                int o0 = (r + 1) * stride + i;
                int o1 = o0 + 1;
                tris[ti++] = i0; tris[ti++] = o0; tris[ti++] = i1;
                tris[ti++] = i1; tris[ti++] = o0; tris[ti++] = o1;
            }
        }

        m.vertices = verts;
        m.uv = uvs;
        m.triangles = tris;
        m.RecalculateNormals();
        m.bounds = new Bounds(Vector3.zero, new Vector3(outerR * 2.2f, 200f, outerR * 2.2f));
        return m;
    }

    private void UpdateOceanHorizonFogBank()
    {
        if (OceanFogWallRoot == null || oceanFogInnerMat == null || oceanFogOuterMat == null) return;

        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        ShipwreckIntroManager intro = ShipwreckIntroManager.Instance;
        bool introVoyage = (intro != null && intro.isVoyageOrCrashFogActive);
        bool openOceanVoyage = introVoyage || (player != null && player.isOnShipDeck && player.transform.position.z > 1300f);
        if (openOceanVoyage)
        {
            Vector3 centerPos = (player != null)
                ? player.transform.position
                : (intro != null && intro.shipObject != null ? intro.shipObject.transform.position : Vector3.zero);
            OceanFogWallRoot.transform.position = new Vector3(centerPos.x, 0f, centerPos.z);

            bool stormFog = RenderSettings.fog && RenderSettings.fogMode == FogMode.Exponential && RenderSettings.fogDensity > 0.01f;
            float fogScale = stormFog ? 0.24f : 0.40f;
            OceanFogWallRoot.transform.localScale = new Vector3(fogScale, 1f, fogScale);
        }
        else
        {
            OceanFogWallRoot.transform.position = Vector3.zero;
            OceanFogWallRoot.transform.localScale = Vector3.one;
        }

        Color fogCol = RenderSettings.fogColor;
        oceanFogInnerMat.color = new Color(fogCol.r, fogCol.g, fogCol.b, 0.88f);
        oceanFogOuterMat.color = new Color(fogCol.r, fogCol.g, fogCol.b, 0.98f);
        if (oceanFogSolidBarrierMat != null)
        {
            oceanFogSolidBarrierMat.color = new Color(fogCol.r, fogCol.g, fogCol.b, 1.0f);
            if (oceanFogSolidBarrierMat.HasProperty("_BaseColor"))
            {
                oceanFogSolidBarrierMat.SetColor("_BaseColor", new Color(fogCol.r, fogCol.g, fogCol.b, 1.0f));
            }
        }
        if (oceanFogInnerMat.HasProperty("_BaseColor")) oceanFogInnerMat.SetColor("_BaseColor", oceanFogInnerMat.color);
        if (oceanFogOuterMat.HasProperty("_BaseColor")) oceanFogOuterMat.SetColor("_BaseColor", oceanFogOuterMat.color);

        float scroll1 = Mathf.Repeat(Time.time * 0.0035f, 1f);
        float scroll2 = Mathf.Repeat(-Time.time * 0.0022f, 1f);
        oceanFogInnerMat.SetTextureOffset("_BaseMap", new Vector2(scroll1, 0f));
        oceanFogOuterMat.SetTextureOffset("_BaseMap", new Vector2(scroll2, 0f));
    }

    private void UpdateDynamicPostProcessing()
    {
        if (colorAdjustments == null || bloom == null || vignette == null) return;

        DayNightAtmosphereController day = DayNightAtmosphereController.Instance;
        IslandWeatherSystem weather = IslandWeatherSystem.Instance;
        bool isNight = day != null && day.IsNight;
        float tod = day != null ? day.timeOfDay : 10f;
        float cloud = weather != null ? weather.CloudCoverage : 0f;
        float rain = weather != null ? weather.RainIntensity : 0f;

        float targetExposure = isNight ? 0.02f : 0.08f;
        float targetContrast = isNight ? 8f : 12f;
        float targetSaturation = isNight ? -8f : 15f;
        float targetBloom = isNight ? 0.42f : 0.28f;
        float targetVignette = isNight ? 0.24f : 0.15f;
        float targetTemp = isNight ? -6f : 2f;

        if (!isNight && (tod < 8.0f || tod > 17.0f))
        {
            targetSaturation += 8f;
            targetBloom += 0.08f;
            targetTemp = 7f;
        }

        if (cloud > 0.05f)
        {
            targetSaturation = Mathf.Lerp(targetSaturation, -14f, Mathf.Clamp01(cloud * 0.85f));
            targetContrast = Mathf.Lerp(targetContrast, 16f, rain);
            targetExposure = Mathf.Lerp(targetExposure, -0.05f, rain * 0.5f);
            targetTemp = Mathf.Lerp(targetTemp, -5f, Mathf.Clamp01(cloud * 0.75f));
        }

        colorAdjustments.postExposure.value = targetExposure;
        colorAdjustments.contrast.value = targetContrast;
        colorAdjustments.saturation.value = targetSaturation;
        bloom.intensity.value = targetBloom;
        vignette.intensity.value = targetVignette;
        if (whiteBalance != null)
        {
            whiteBalance.temperature.value = targetTemp;
        }
    }

    private void UpdateAirParticles()
    {
        if (ambientMotesPS == null) return;

        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        bool nearBareCoast = player != null && player.transform.position.y < 4.5f;
        bool hide = IslandDemoMenuManager.IsMenuOpen || player == null || player.isOnShipDeck || player.isHeadUnderwater || nearBareCoast;
        float rain = IslandWeatherSystem.Instance != null ? IslandWeatherSystem.Instance.RainIntensity : 0f;
        if (hide || rain > 0.35f)
        {
            if (ambientMotesPS.isPlaying)
            {
                ambientMotesPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            return;
        }

        if (!ambientMotesPS.isPlaying) ambientMotesPS.Play();
        ambientMotesPS.transform.position = player.transform.position + Vector3.up * 2.4f;

        bool isNight = DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight;
        motesMain.startColor = isNight
            ? new ParticleSystem.MinMaxGradient(new Color(0.75f, 1.0f, 0.45f, 0.65f), new Color(1.0f, 0.85f, 0.35f, 0.50f))
            : new ParticleSystem.MinMaxGradient(new Color(1.0f, 0.95f, 0.78f, 0.25f), new Color(0.88f, 0.96f, 0.72f, 0.18f));
    }

    public void RefreshGroveCullingNow()
    {
        cullTimer = 0f;
        UpdateGroveCulling();
    }

    private void UpdateGroveCulling()
    {
        bool mapOpen = IslandWorldMap.IsMapOpen;
        if (mapOpen != wasMapOpen)
        {
            wasMapOpen = mapOpen;
            cullTimer = 0f;
        }

        cullTimer -= Time.unscaledDeltaTime;
        if (cullTimer > 0f) return;
        cullTimer = 1.15f;

        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (player == null) return;

        if (mapOpen)
        {
            for (int i = 0; i < groveContainers.Count; i++)
            {
                if (groveContainers[i] != null && !groveContainers[i].activeSelf)
                    groveContainers[i].SetActive(true);
            }
            return;
        }

        bool hideForOpenSea = (ShipwreckIntroManager.Instance != null && ShipwreckIntroManager.Instance.isVoyageOrCrashFogActive)
                           || (player.isOnShipDeck && player.transform.position.z > 1300f);
        if (hideForOpenSea)
        {
            for (int i = 0; i < groveContainers.Count; i++)
            {
                if (groveContainers[i] != null && groveContainers[i].activeSelf)
                    groveContainers[i].SetActive(false);
            }
            return;
        }

        Vector3 pPos = player.transform.position;
        bool airborne = pPos.y > 38f || IslandHotAirBalloon.IsPlayerFlying;
        int preset = IslandPerformanceOptimizer.Instance != null ? IslandPerformanceOptimizer.Instance.currentPreset : 1;
        float showDist = airborne
            ? ((preset == 2) ? 780f : ((preset == 1) ? 540f : 360f))
            : ((preset == 2) ? 440f : ((preset == 1) ? 320f : 220f));
        float showSq = showDist * showDist;
        for (int i = 0; i < groveContainers.Count; i++)
        {
            GameObject c = groveContainers[i];
            if (c == null) continue;
            bool shouldShow = (c.transform.position - pPos).sqrMagnitude <= showSq;
            if (c.activeSelf != shouldShow) c.SetActive(shouldShow);
        }
    }

    private void SetupSkyCloudDome()
    {
        skyCloudTex = BuildCloudCapTexture(384);
        skyCloudMesh = BuildSkyCloudCapMesh(2500f, 470f, 140f, 32, 8);

        Shader s = IslandAssetRegistry.FindTransparentShader();
        if (s == null) return;

        skyCloudMat = new Material(s);
        if (skyCloudMat.HasProperty("_BaseMap")) skyCloudMat.SetTexture("_BaseMap", skyCloudTex);
        skyCloudMat.mainTexture = skyCloudTex;
        if (skyCloudMat.HasProperty("_SrcBlend")) skyCloudMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (skyCloudMat.HasProperty("_DstBlend")) skyCloudMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        if (skyCloudMat.HasProperty("_ZWrite")) skyCloudMat.SetInt("_ZWrite", 0);
        if (skyCloudMat.HasProperty("_Cull")) skyCloudMat.SetInt("_Cull", (int)CullMode.Off);
        if (skyCloudMat.HasProperty("_UseVertexColor")) skyCloudMat.SetFloat("_UseVertexColor", 0f);
        if (skyCloudMat.HasProperty("_FogInfluence")) skyCloudMat.SetFloat("_FogInfluence", 0f);
        if (s.name.Contains("Universal Render Pipeline"))
        {
            if (skyCloudMat.HasProperty("_Surface")) skyCloudMat.SetFloat("_Surface", 1f);
            if (skyCloudMat.HasProperty("_Blend")) skyCloudMat.SetFloat("_Blend", 0f);
            skyCloudMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }
        skyCloudMat.renderQueue = 2950;

        skyCloudDomeObj = new GameObject("Orol_Osmon_Bulutlari");
        MeshFilter mf = skyCloudDomeObj.AddComponent<MeshFilter>();
        mf.sharedMesh = skyCloudMesh;
        MeshRenderer mr = skyCloudDomeObj.AddComponent<MeshRenderer>();
        mr.sharedMaterial = skyCloudMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    private Texture2D BuildCloudCapTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float half = (size - 1) * 0.5f;

        for (int y = 0; y < size; y++)
        {
            float vy = (y - half) / half;
            for (int x = 0; x < size; x++)
            {
                float vx = (x - half) / half;
                float r = Mathf.Sqrt(vx * vx + vy * vy);
                float edgeFade = 1f - Mathf.SmoothStep(0.62f, 0.98f, r);
                if (edgeFade <= 0.001f)
                {
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, 0f));
                    continue;
                }

                float sx = vx * 3.1f + 17.3f;
                float sy = vy * 3.1f + 31.7f;
                float warpX = (Mathf.PerlinNoise(sx * 0.8f + 4.1f, sy * 0.8f + 9.2f) - 0.5f) * 0.65f;
                float warpY = (Mathf.PerlinNoise(sx * 0.8f + 14.5f, sy * 0.8f + 2.8f) - 0.5f) * 0.65f;
                float wx = sx + warpX;
                float wy = sy + warpY;

                float fbm = Mathf.PerlinNoise(wx, wy) * 0.52f
                          + Mathf.PerlinNoise(wx * 2.05f + 5.7f, wy * 2.05f + 11.3f) * 0.28f
                          + Mathf.PerlinNoise(wx * 4.2f + 19.1f, wy * 4.2f + 3.4f) * 0.14f
                          + Mathf.PerlinNoise(wx * 8.4f + 27.6f, wy * 8.4f + 14.8f) * 0.06f;

                float cloud = Mathf.SmoothStep(0.47f, 0.78f, fbm);
                float shade = Mathf.Lerp(0.86f, 1.0f, cloud);
                float alpha = Mathf.Clamp01(cloud * edgeFade);
                tex.SetPixel(x, y, new Color(shade, shade, Mathf.Min(1f, shade + 0.02f), alpha));
            }
        }
        tex.Apply();
        return tex;
    }

    private Mesh BuildSkyCloudCapMesh(float radius, float centerY, float rimY, int radialSegs, int ringCount)
    {
        Mesh m = new Mesh();
        m.name = "SkyCloudCapDome";

        int stride = radialSegs + 1;
        int vertCount = stride * (ringCount + 1);
        Vector3[] verts = new Vector3[vertCount];
        Vector2[] uvs = new Vector2[vertCount];
        int[] tris = new int[radialSegs * ringCount * 6];

        for (int r = 0; r <= ringCount; r++)
        {
            float rt = r / (float)ringCount;
            float dist = rt * radius;
            float y = Mathf.Lerp(centerY, rimY, rt * rt);
            for (int a = 0; a <= radialSegs; a++)
            {
                float frac = a / (float)radialSegs;
                float ang = frac * Mathf.PI * 2f;
                float cosA = Mathf.Cos(ang);
                float sinA = Mathf.Sin(ang);
                int idx = r * stride + a;
                verts[idx] = new Vector3(cosA * dist, y, sinA * dist);
                uvs[idx] = new Vector2(0.5f + cosA * rt * 0.5f, 0.5f + sinA * rt * 0.5f);
            }
        }

        int ti = 0;
        for (int r = 0; r < ringCount; r++)
        {
            for (int a = 0; a < radialSegs; a++)
            {
                int i0 = r * stride + a;
                int i1 = i0 + 1;
                int o0 = (r + 1) * stride + a;
                int o1 = o0 + 1;
                tris[ti++] = i0; tris[ti++] = o0; tris[ti++] = i1;
                tris[ti++] = i1; tris[ti++] = o0; tris[ti++] = o1;
            }
        }

        m.vertices = verts;
        m.uv = uvs;
        m.triangles = tris;
        m.RecalculateNormals();
        m.bounds = new Bounds(new Vector3(0f, (centerY + rimY) * 0.5f, 0f), new Vector3(radius * 2.2f, centerY + 100f, radius * 2.2f));
        return m;
    }

    private void UpdateSkyCloudDome()
    {
        if (skyCloudDomeObj == null || skyCloudMat == null) return;

        bool hide = IslandDreamArenaSystem.IsDreamActive
                 || (ShipwreckIntroManager.Instance != null && ShipwreckIntroManager.Instance.isVoyageOrCrashFogActive);
        if (skyCloudDomeObj.activeSelf == hide)
        {
            skyCloudDomeObj.SetActive(!hide);
        }
        if (hide) return;

        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (player != null)
        {
            Vector3 p = player.transform.position;
            skyCloudDomeObj.transform.position = new Vector3(p.x, 0f, p.z);
        }
        skyCloudDomeObj.transform.Rotate(Vector3.up, Time.deltaTime * 0.25f, Space.World);

        DayNightAtmosphereController day = DayNightAtmosphereController.Instance;
        IslandWeatherSystem weather = IslandWeatherSystem.Instance;
        bool isNight = day != null && day.IsNight;
        float tod = day != null ? day.timeOfDay : 10f;
        float cloudCov = weather != null ? weather.CloudCoverage : 0f;

        Color col = new Color(1.0f, 0.99f, 0.96f, 0.62f);
        if (isNight)
        {
            col = new Color(0.14f, 0.19f, 0.30f, 0.32f);
        }
        else if (tod < 8.0f || tod > 17.0f)
        {
            col = new Color(1.0f, 0.79f, 0.58f, 0.68f);
        }

        if (cloudCov > 0.05f)
        {
            Color stormCol = isNight ? new Color(0.10f, 0.13f, 0.20f, 0.58f) : new Color(0.58f, 0.62f, 0.68f, 0.84f);
            col = Color.Lerp(col, stormCol, Mathf.Clamp01(cloudCov));
        }

        skyCloudMat.color = col;
        if (skyCloudMat.HasProperty("_BaseColor")) skyCloudMat.SetColor("_BaseColor", col);
    }

    private System.Collections.IEnumerator PopulateFarIslandBiomesRoutine(Terrain terrain)
    {
        if (terrain == null || terrain.terrainData == null) yield break;
        TerrainData td = terrain.terrainData;

        Vector3 tPos = terrain.transform.position;
        Vector3 tSize = td.size;
        Vector3 islandCenter = new Vector3(tPos.x + tSize.x * 0.5f, 0f, tPos.z + tSize.z * 0.5f);
        Vector3 campRef = (IslandHermitCamp.Instance != null)
            ? IslandHermitCamp.Instance.transform.position
            : new Vector3(745f, 5f, 985f);

        GameObject[] treePrefabs = LoadValidPrefabs(
            "Assets/ForestVision/Optimized/Opt_ForestTree_1.prefab",
            "Assets/ForestVision/Optimized/Opt_ForestTree_2.prefab",
            "Assets/ForestVision/Optimized/Opt_ForestTree_3.prefab",
            "Assets/ForestVision/Optimized/Opt_Pine Tree.prefab",
            "Assets/ForestVision/Optimized/Opt_Oaky.prefab",
            "Assets/ForestVision/Optimized/Opt_TallJungle.prefab",
            "Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Oak_Tree.prefab",
            "Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Pine_Tree.prefab"
        );

        GameObject[] alpineTreePrefabs = LoadValidPrefabs(
            "Assets/ForestVision/Optimized/Opt_spruce_tall_1.prefab",
            "Assets/ForestVision/Optimized/Opt_spruce_tall_2.prefab",
            "Assets/ForestVision/Optimized/Opt_spruce_tall_3.prefab",
            "Assets/ForestVision/Optimized/Opt_spruce_tall_4.prefab",
            "Assets/ForestVision/Optimized/Opt_spruce_short_1.prefab",
            "Assets/ForestVision/Optimized/Opt_spruce_short_2.prefab",
            "Assets/ForestVision/Optimized/Opt_Pine Tree 2.prefab",
            "Assets/ForestVision/Optimized/Opt_Pine Tree 3.prefab",
            "Assets/ForestVision/Optimized/Opt_Pine Tree.prefab",
            "Assets/ForestVision/Optimized/Opt_ForestTree_1.prefab",
            "Assets/ForestVision/Optimized/Opt_ForestTree_2.prefab",
            "Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Pine_Tree.prefab"
        );

        GameObject[] bushPrefabs = LoadValidPrefabs(
            "Assets/ForestVision/Optimized/ForestBush.prefab",
            "Assets/ForestVision/Optimized/Opt_Spring Bush.prefab",
            "Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Shrub.prefab"
        );

        GameObject[] rockPrefabs = LoadValidPrefabs(
            "Assets/ForestVision/Optimized/Rock_group.prefab",
            "Assets/ForestVision/Optimized/Rock_single.prefab",
            "Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Rock_2.prefab",
            "Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Rock_3.prefab"
        );

        cachedTreePrefabs = treePrefabs;
        cachedAlpineTreePrefabs = alpineTreePrefabs.Length > 0 ? alpineTreePrefabs : treePrefabs;
        cachedBushPrefabs = bushPrefabs;
        cachedRockPrefabs = rockPrefabs;

        if (treePrefabs.Length == 0 && cachedAlpineTreePrefabs.Length == 0 && bushPrefabs.Length == 0 && rockPrefabs.Length == 0) yield break;

        grovesRoot = new GameObject("Orol_Tabiat_Zonalari");
        Shader urpLit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");
        cachedUrpLit = urpLit;

        float span = Mathf.Min(tSize.x, tSize.z) * 0.38f;
        List<Vector3> groveCenters = new List<Vector3>();
        int preset = IslandPerformanceOptimizer.Instance != null ? IslandPerformanceOptimizer.Instance.currentPreset : 1;
        int targetGroves = (preset == 2) ? 16 : ((preset == 1) ? 10 : 6);
        int treePerGrove = (preset == 2) ? 11 : 8;
        int bushPerGrove = (preset == 2) ? 7 : 5;
        int rockPerGrove = (preset == 2) ? 4 : 3;

        for (int attempt = 0; attempt < 480 && groveCenters.Count < targetGroves; attempt++)
        {
            Vector2 rnd = Random.insideUnitCircle * span;
            Vector3 cand = islandCenter + new Vector3(rnd.x, 0f, rnd.y);

            if (Vector2.Distance(new Vector2(cand.x, cand.z), new Vector2(campRef.x, campRef.z)) < 175f)
                continue;
            if (IslandRiverSystem.Instance != null && IslandRiverSystem.Instance.IsNearRiver(cand, 18f))
                continue;

            float h = terrain.SampleHeight(cand) + tPos.y;
            if (h < 4.5f || h > 185f) continue;

            float nx = (cand.x - tPos.x) / tSize.x;
            float nz = (cand.z - tPos.z) / tSize.z;
            if (td.GetSteepness(nx, nz) > 36f) continue;

            bool tooClose = false;
            for (int i = 0; i < groveCenters.Count; i++)
            {
                if (Vector2.Distance(new Vector2(groveCenters[i].x, groveCenters[i].z), new Vector2(cand.x, cand.z)) < 68f)
                {
                    tooClose = true;
                    break;
                }
            }
            if (tooClose) continue;

            cand.y = h;
            groveCenters.Add(cand);
        }

        for (int g = 0; g < groveCenters.Count; g++)
        {
            GameObject[] groveTrees = (groveCenters[g].y > 38f && cachedAlpineTreePrefabs.Length > 0) ? cachedAlpineTreePrefabs : treePrefabs;
            SpawnNatureGrove(terrain, td, tPos, tSize, $"Tabiat_Zonasi_{g + 1}", groveCenters[g], groveTrees, bushPrefabs, rockPrefabs, urpLit,
                treePerGrove, bushPerGrove, rockPerGrove, 0f, 48f, 39f, 0.95f, 1.48f);
            if ((g & 1) == 1) yield return null;
        }

        yield return StartCoroutine(PopulateMountainForestsRoutine(terrain, cachedAlpineTreePrefabs, bushPrefabs, rockPrefabs, urpLit, campRef));

        if (rockPrefabs.Length > 0)
        {
            PopulateCoastalRocks(terrain, rockPrefabs, urpLit, campRef);
        }
        RefreshGroveCullingNow();
    }

    private static void DisableShadows(GameObject go)
    {
        if (go == null) return;
        Renderer[] rends = go.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            if (rends[i] != null) rends[i].shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    private void SpawnNatureGrove(
        Terrain terrain,
        TerrainData td,
        Vector3 tPos,
        Vector3 tSize,
        string groveName,
        Vector3 center,
        GameObject[] treePrefabs,
        GameObject[] bushPrefabs,
        GameObject[] rockPrefabs,
        Shader urpLit,
        int treeCount,
        int bushCount,
        int rockCount,
        float innerTreeClearRadius,
        float outerRadius,
        float maxSlopeDeg,
        float minTreeScale,
        float maxTreeScale)
    {
        if (grovesRoot == null) return;
        GameObject grove = new GameObject(groveName);
        grove.transform.SetParent(grovesRoot.transform, false);
        grove.transform.position = center;
        groveContainers.Add(grove);

        if (treePrefabs != null && treePrefabs.Length > 0)
        {
            for (int t = 0; t < treeCount; t++)
            {
                float r = innerTreeClearRadius > 0.5f
                    ? Mathf.Lerp(innerTreeClearRadius, outerRadius, Mathf.Sqrt(Random.value))
                    : Mathf.Sqrt(Random.value) * outerRadius;
                float ang = Random.Range(0f, Mathf.PI * 2f);
                Vector3 pos = center + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                if (pos.x < tPos.x + 8f || pos.x > tPos.x + tSize.x - 8f || pos.z < tPos.z + 8f || pos.z > tPos.z + tSize.z - 8f) continue;

                float y = terrain.SampleHeight(pos) + tPos.y;
                if (y < 2.8f) continue;
                float nx = (pos.x - tPos.x) / tSize.x;
                float nz = (pos.z - tPos.z) / tSize.z;
                if (td.GetSteepness(nx, nz) > maxSlopeDeg) continue;

                pos.y = y - 0.18f;
                GameObject pref = treePrefabs[Random.Range(0, treePrefabs.Length)];
                GameObject inst = Instantiate(pref, pos, Quaternion.Euler(Random.Range(-2f, 2f), Random.Range(0f, 360f), Random.Range(-2f, 2f)), grove.transform);
                inst.transform.localScale *= Random.Range(minTreeScale, maxTreeScale);
                EnsureUrpAndInstancing(inst, urpLit);
                if (y > 85f) DisableShadows(inst);
                if (inst.GetComponent<ChoppableTree>() == null) inst.AddComponent<ChoppableTree>();
                ChoppableTree.EnsureSolidTrunkCollider(inst);
            }
        }

        if (bushPrefabs != null && bushPrefabs.Length > 0)
        {
            for (int b = 0; b < bushCount; b++)
            {
                Vector2 off = Random.insideUnitCircle * (outerRadius * 0.92f);
                Vector3 pos = center + new Vector3(off.x, 0f, off.y);
                if (pos.x < tPos.x + 6f || pos.x > tPos.x + tSize.x - 6f || pos.z < tPos.z + 6f || pos.z > tPos.z + tSize.z - 6f) continue;

                float y = terrain.SampleHeight(pos) + tPos.y;
                if (y < 6.5f) continue;
                pos.y = y - 0.05f;

                GameObject pref = bushPrefabs[Random.Range(0, bushPrefabs.Length)];
                GameObject inst = Instantiate(pref, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), grove.transform);
                inst.transform.localScale *= Random.Range(0.82f, 1.38f);
                EnsureUrpAndInstancing(inst, urpLit);
                DisableShadows(inst);
            }
        }

        if (rockPrefabs != null && rockPrefabs.Length > 0)
        {
            for (int r = 0; r < rockCount; r++)
            {
                Vector2 off = Random.insideUnitCircle * (outerRadius * 0.95f);
                Vector3 pos = center + new Vector3(off.x, 0f, off.y);
                if (pos.x < tPos.x + 6f || pos.x > tPos.x + tSize.x - 6f || pos.z < tPos.z + 6f || pos.z > tPos.z + tSize.z - 6f) continue;

                float y = terrain.SampleHeight(pos) + tPos.y;
                if (y < 2.5f) continue;
                pos.y = y - 0.25f;

                GameObject pref = rockPrefabs[Random.Range(0, rockPrefabs.Length)];
                GameObject inst = Instantiate(pref, pos, Quaternion.Euler(Random.Range(-8f, 8f), Random.Range(0f, 360f), Random.Range(-8f, 8f)), grove.transform);
                inst.transform.localScale *= Random.Range(0.95f, 2.15f);
                EnsureUrpAndInstancing(inst, urpLit);
                DisableShadows(inst);
                EnsureRockCollider(inst);
            }
        }
    }

    private System.Collections.IEnumerator PopulateMountainForestsRoutine(
        Terrain terrain,
        GameObject[] alpineTreePrefabs,
        GameObject[] bushPrefabs,
        GameObject[] rockPrefabs,
        Shader urpLit,
        Vector3 campRef)
    {
        if (terrain == null || terrain.terrainData == null || grovesRoot == null) yield break;
        TerrainData td = terrain.terrainData;
        Vector3 tPos = terrain.transform.position;
        Vector3 tSize = td.size;
        Vector3 islandCenter = new Vector3(tPos.x + tSize.x * 0.5f, 0f, tPos.z + tSize.z * 0.5f);
        Vector3 summitPos = (MountainZiplineSystem.Instance != null)
            ? MountainZiplineSystem.Instance.summitStationPos
            : new Vector3(450f, 0f, 450f);

        int preset = IslandPerformanceOptimizer.Instance != null ? IslandPerformanceOptimizer.Instance.currentPreset : 1;
        int targetMountainGroves = (preset == 2) ? 16 : ((preset == 1) ? 10 : 6);
        int treesPerGrove = (preset == 2) ? 12 : 9;
        int bushesPerGrove = (preset == 2) ? 6 : 4;
        int rocksPerGrove = (preset == 2) ? 4 : 3;

        float span = Mathf.Min(tSize.x, tSize.z) * 0.44f;
        List<Vector3> mountainCenters = new List<Vector3>();

        for (int attempt = 0; attempt < 720 && mountainCenters.Count < targetMountainGroves; attempt++)
        {
            Vector2 rnd = Random.insideUnitCircle * span;
            Vector3 cand = islandCenter + new Vector3(rnd.x, 0f, rnd.y);

            if (cand.x < tPos.x + 120f || cand.x > tPos.x + tSize.x - 120f ||
                cand.z < tPos.z + 120f || cand.z > tPos.z + tSize.z - 120f)
                continue;

            if (Vector2.Distance(new Vector2(cand.x, cand.z), new Vector2(campRef.x, campRef.z)) < 140f)
                continue;
            if (Vector2.Distance(new Vector2(cand.x, cand.z), new Vector2(summitPos.x, summitPos.z)) < 28f)
                continue;
            if (IslandRiverSystem.Instance != null && IslandRiverSystem.Instance.IsNearRiver(cand, 18f))
                continue;

            float h = terrain.SampleHeight(cand) + tPos.y;
            if (h < 42f || h > 205f) continue;

            float nx = (cand.x - tPos.x) / tSize.x;
            float nz = (cand.z - tPos.z) / tSize.z;
            if (td.GetSteepness(nx, nz) > 39f) continue;

            bool tooClose = false;
            for (int i = 0; i < mountainCenters.Count; i++)
            {
                if (Vector2.Distance(new Vector2(mountainCenters[i].x, mountainCenters[i].z), new Vector2(cand.x, cand.z)) < 60f)
                {
                    tooClose = true;
                    break;
                }
            }
            if (tooClose) continue;

            cand.y = h;
            mountainCenters.Add(cand);
        }

        for (int g = 0; g < mountainCenters.Count; g++)
        {
            SpawnNatureGrove(terrain, td, tPos, tSize, $"Tog_Ormoni_{g + 1}", mountainCenters[g], alpineTreePrefabs, bushPrefabs, rockPrefabs, urpLit,
                treesPerGrove, bushesPerGrove, rocksPerGrove, 0f, 46f, 43f, 1.15f, 1.72f);
            if ((g & 1) == 1) yield return null;
        }
    }

    private System.Collections.IEnumerator PopulateWildlifeHabitatFloraRoutine(Terrain terrain)
    {
        if (terrain == null || terrain.terrainData == null || grovesRoot == null) yield break;
        var herds = IslandWildAnimalsSystem.AllHerdCenters;
        if (herds.Count == 0) yield break;

        TerrainData td = terrain.terrainData;
        Vector3 tPos = terrain.transform.position;
        Vector3 tSize = td.size;
        Shader urpLit = cachedUrpLit != null ? cachedUrpLit : IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");

        int preset = IslandPerformanceOptimizer.Instance != null ? IslandPerformanceOptimizer.Instance.currentPreset : 1;
        int trees = (preset == 2) ? 10 : 7;
        int bushes = (preset == 2) ? 12 : 8;
        int rocks = (preset == 2) ? 4 : 2;

        for (int i = 0; i < herds.Count; i++)
        {
            Vector3 hc = herds[i];
            GameObject[] treesToUse = (hc.y >= 38f && cachedAlpineTreePrefabs != null && cachedAlpineTreePrefabs.Length > 0)
                ? cachedAlpineTreePrefabs
                : cachedTreePrefabs;

            SpawnNatureGrove(terrain, td, tPos, tSize, $"Hayvon_Yashash_Ormoni_{i + 1}", hc,
                treesToUse, cachedBushPrefabs, cachedRockPrefabs, urpLit,
                trees, bushes, rocks, 11.5f, 52f, 38f, 0.95f, 1.50f);
            if ((i & 1) == 1) yield return null;
        }
        RefreshGroveCullingNow();
    }

    private void EnsureRockCollider(GameObject inst)
    {
        if (inst == null || inst.GetComponentInChildren<Collider>() != null) return;
        Renderer rockRen = inst.GetComponentInChildren<Renderer>();
        SphereCollider sc = inst.AddComponent<SphereCollider>();
        if (rockRen != null)
        {
            float maxExt = Mathf.Max(rockRen.bounds.extents.x, Mathf.Max(rockRen.bounds.extents.y, rockRen.bounds.extents.z));
            float maxScale = Mathf.Max(0.01f, Mathf.Max(inst.transform.lossyScale.x, Mathf.Max(inst.transform.lossyScale.y, inst.transform.lossyScale.z)));
            sc.radius = Mathf.Max(0.25f, (maxExt * 0.78f) / maxScale);
            sc.center = inst.transform.InverseTransformPoint(rockRen.bounds.center);
        }
        else
        {
            sc.radius = 0.85f;
        }
    }

    private void PopulateCoastalRocks(Terrain terrain, GameObject[] rockPrefabs, Shader urpLit, Vector3 campRef)
    {
        if (terrain == null || terrain.terrainData == null || grovesRoot == null || rockPrefabs.Length == 0) return;

        TerrainData td = terrain.terrainData;
        Vector3 tPos = terrain.transform.position;
        Vector3 tSize = td.size;
        Vector3 center = new Vector3(tPos.x + tSize.x * 0.5f, 0f, tPos.z + tSize.z * 0.5f);
        float maxR = Mathf.Min(tSize.x, tSize.z) * 0.48f;
        Vector2 shipwreckBeach = new Vector2(788f, 1075f);

        List<Vector3> clusterPositions = new List<Vector3>();
        const int angleSteps = 360;
        for (int a = 0; a < angleSteps && clusterPositions.Count < 28; a++)
        {
            float ang = (a / (float)angleSteps) * Mathf.PI * 2f;
            float cosA = Mathf.Cos(ang);
            float sinA = Mathf.Sin(ang);

            for (float r = maxR; r > maxR * 0.35f; r -= 22f)
            {
                float wx = center.x + cosA * r;
                float wz = center.z + sinA * r;
                if (wx < tPos.x + 15f || wx > tPos.x + tSize.x - 15f || wz < tPos.z + 15f || wz > tPos.z + tSize.z - 15f)
                    continue;

                Vector3 probe = new Vector3(wx, 0f, wz);
                float h = terrain.SampleHeight(probe) + tPos.y;
                if (h < -0.4f || h > 3.6f) continue;

                if (Vector2.Distance(new Vector2(wx, wz), shipwreckBeach) < 115f) break;
                if (Vector2.Distance(new Vector2(wx, wz), new Vector2(campRef.x, campRef.z)) < 125f) break;
                if (IslandRiverSystem.Instance != null && IslandRiverSystem.Instance.IsNearRiver(probe, 22f)) break;

                bool tooClose = false;
                for (int i = 0; i < clusterPositions.Count; i++)
                {
                    if ((clusterPositions[i] - new Vector3(wx, h, wz)).sqrMagnitude < 42f * 42f)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (!tooClose)
                {
                    clusterPositions.Add(new Vector3(wx, h, wz));
                }
                break;
            }
        }

        if (clusterPositions.Count == 0) return;

        const int sectorCount = 8;
        GameObject[] sectorRoots = new GameObject[sectorCount];
        Vector3[] sectorSum = new Vector3[sectorCount];
        int[] sectorCounts = new int[sectorCount];

        for (int i = 0; i < clusterPositions.Count; i++)
        {
            Vector3 cPos = clusterPositions[i];
            float ang = Mathf.Atan2(cPos.z - center.z, cPos.x - center.x);
            if (ang < 0f) ang += Mathf.PI * 2f;
            int sec = Mathf.Clamp(Mathf.FloorToInt((ang / (Mathf.PI * 2f)) * sectorCount), 0, sectorCount - 1);
            sectorSum[sec] += cPos;
            sectorCounts[sec]++;
        }

        for (int s = 0; s < sectorCount; s++)
        {
            if (sectorCounts[s] == 0) continue;
            GameObject secObj = new GameObject($"Sohil_Qoyalari_{s + 1}");
            secObj.transform.SetParent(grovesRoot.transform, false);
            secObj.transform.position = sectorSum[s] / sectorCounts[s];
            sectorRoots[s] = secObj;
            groveContainers.Add(secObj);
        }

        for (int i = 0; i < clusterPositions.Count; i++)
        {
            Vector3 cPos = clusterPositions[i];
            float ang = Mathf.Atan2(cPos.z - center.z, cPos.x - center.x);
            if (ang < 0f) ang += Mathf.PI * 2f;
            int sec = Mathf.Clamp(Mathf.FloorToInt((ang / (Mathf.PI * 2f)) * sectorCount), 0, sectorCount - 1);
            Transform parentSec = sectorRoots[sec] != null ? sectorRoots[sec].transform : grovesRoot.transform;

            int rocksInCluster = Random.Range(1, 3);
            for (int r = 0; r < rocksInCluster; r++)
            {
                Vector2 off = (r == 0) ? Vector2.zero : Random.insideUnitCircle * 3.8f;
                Vector3 pos = cPos + new Vector3(off.x, 0f, off.y);
                float y = terrain.SampleHeight(pos) + tPos.y;
                pos.y = y - 0.35f;

                GameObject pref = rockPrefabs[Random.Range(0, rockPrefabs.Length)];
                GameObject inst = Instantiate(pref, pos, Quaternion.Euler(Random.Range(-10f, 10f), Random.Range(0f, 360f), Random.Range(-10f, 10f)), parentSec);
                inst.transform.localScale *= Random.Range(1.4f, 3.6f);
                EnsureUrpAndInstancing(inst, urpLit);
                DisableShadows(inst);
                EnsureRockCollider(inst);
            }
        }
    }

    private GameObject[] LoadValidPrefabs(params string[] paths)
    {
        List<GameObject> list = new List<GameObject>();
        for (int i = 0; i < paths.Length; i++)
        {
            GameObject p = IslandAssetRegistry.Load<GameObject>(paths[i]);
            if (p != null) list.Add(p);
        }
        return list.ToArray();
    }

    private static readonly Dictionary<Material, Material> s_urpMaterialCache = new Dictionary<Material, Material>();

    private void EnsureUrpAndInstancing(GameObject go, Shader urpLit)
    {
        if (go == null) return;

        // ForestVision LOD BillboardRenderer komponentlari URP da pushti kvadrat bo'lib ko'rinadi -> o'chiramiz:
        BillboardRenderer[] billboards = go.GetComponentsInChildren<BillboardRenderer>(true);
        for (int b = 0; b < billboards.Length; b++)
        {
            if (billboards[b] != null) billboards[b].enabled = false;
        }

        Renderer[] rends = go.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            Renderer r = rends[i];
            if (r == null) continue;
            Material[] mats = r.sharedMaterials;
            bool changed = false;
            for (int m = 0; m < mats.Length; m++)
            {
                Material mat = mats[m];
                if (mat == null) continue;
                string sn = mat.shader != null ? mat.shader.name : "";
                bool needsUrpFix = string.IsNullOrEmpty(sn) ||
                                   (!sn.StartsWith("Universal Render Pipeline/") &&
                                    !sn.StartsWith("Custom/") &&
                                    !sn.StartsWith("Shader Graphs/"));
                if (urpLit != null && needsUrpFix)
                {
                    if (!s_urpMaterialCache.TryGetValue(mat, out Material fixedMat) || fixedMat == null)
                    {
                        fixedMat = new Material(urpLit);
                        Texture tex = mat.mainTexture;
                        if (tex == null && mat.HasProperty("_BaseMap")) tex = mat.GetTexture("_BaseMap");
                        if (tex != null)
                        {
                            fixedMat.SetTexture("_BaseMap", tex);
                            fixedMat.mainTexture = tex;
                        }
                        fixedMat.color = mat.HasProperty("_Color") ? mat.color : (mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white);
                        string lowerName = (mat.name + " " + sn).ToLowerInvariant();
                        bool isFol = IsFoliageMaterialName(lowerName);
                        bool isBrk = IsBarkMaterialName(lowerName);
                        if (isFol)
                        {
                            fixedMat.SetFloat("_AlphaClip", 1f);
                            fixedMat.SetFloat("_Cutoff", 0.45f);
                            fixedMat.EnableKeyword("_ALPHATEST_ON");
                        }
                        ApplyMatteFoliageSettings(fixedMat, isFol, isBrk);
                        fixedMat.enableInstancing = true;
                        s_urpMaterialCache[mat] = fixedMat;
                    }
                    mats[m] = fixedMat;
                    changed = true;
                }
                else
                {
                    if (!mat.enableInstancing) mat.enableInstancing = true;
                    string lowerMat = (mat.name + " " + sn).ToLowerInvariant();
                    bool isFol = IsFoliageMaterialName(lowerMat);
                    bool isBrk = IsBarkMaterialName(lowerMat);
                    if (isFol || isBrk)
                    {
                        ApplyMatteFoliageSettings(mat, isFol, isBrk);
                    }
                }
            }
            if (changed) r.sharedMaterials = mats;
        }
    }
}
