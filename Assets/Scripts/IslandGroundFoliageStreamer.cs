using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// O'yinchi atrofidagi yerga real 3D o'tlar, paporotniklar, yovvoyi gullar va mayda toshlarni
/// nol-GC keshlangan hovuz (Object Pool) orqali uzluksiz joylashtiruvchi tizim.
/// Shunda o'yinchi yerda yurganda tagida tekis rasm emas, jonli 3D tabiat qatlami ko'rinadi.
/// </summary>
public class IslandGroundFoliageStreamer : MonoBehaviour
{
    public static IslandGroundFoliageStreamer Instance { get; private set; }

    private const float CELL_SIZE = 2.8f;
    private const float RESYNC_MOVE_DIST = 2.6f;
    private const int MAX_POOL_SIZE = 220;

    private struct PoolSlot
    {
        public GameObject go;
        public Transform tr;
        public Vector3 baseScale;
        public int kindIndex; // 0..totalVariants-1
    }

    private enum KindCategory
    {
        LushGrass,
        DryGrass,
        FernWeed,
        Flower,
        Pebble
    }

    private struct VariantSpec
    {
        public GameObject prefab;
        public KindCategory category;
        public float minScale;
        public float maxScale;
        public float sinkDepth;
    }

    private readonly List<VariantSpec> variants = new List<VariantSpec>();
    private readonly List<int> lushIndices = new List<int>();
    private readonly List<int> dryIndices = new List<int>();
    private readonly List<int> fernIndices = new List<int>();
    private readonly List<int> flowerIndices = new List<int>();
    private readonly List<int> pebbleIndices = new List<int>();

    private readonly List<List<PoolSlot>> variantPools = new List<List<PoolSlot>>();
    private readonly Dictionary<Material, Material> urpMatCache = new Dictionary<Material, Material>();
    private readonly List<Material> createdMaterials = new List<Material>();

    private GameObject foliageRoot;
    private Transform playerTr;
    private FirstPersonPlayerController playerCtrl;
    private Terrain cachedTerrain;
    private TerrainData lastTerrainDataRef;
    private Vector3 lastSyncPos = new Vector3(-99999f, -99999f, -99999f);
    private int lastPreset = -1;
    private float pollTimer = 0f;
    private bool initialized = false;
    private bool rootVisible = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandGroundFoliageStreamer");
        obj.AddComponent<IslandGroundFoliageStreamer>();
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
        foliageRoot = new GameObject("Orol_3D_Yer_Osimliklari");
        foliageRoot.transform.SetParent(transform, false);
        LoadVariants();
        initialized = variants.Count > 0;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        for (int i = 0; i < createdMaterials.Count; i++)
        {
            if (createdMaterials[i] != null) Destroy(createdMaterials[i]);
        }
        createdMaterials.Clear();
        urpMatCache.Clear();
    }

    private void LoadVariants()
    {
        // Zich yashil 3D maysalar:
        AddVariant("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Grass_1.prefab", KindCategory.LushGrass, 0.85f, 1.30f, 0.04f);
        AddVariant("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Grass_2.prefab", KindCategory.LushGrass, 0.85f, 1.30f, 0.04f);
        AddVariant("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Grass_3.prefab", KindCategory.LushGrass, 0.85f, 1.25f, 0.04f);
        AddVariant("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Grass_4.prefab", KindCategory.LushGrass, 0.85f, 1.25f, 0.04f);
        AddVariant("Assets/ForestVision/Terrain Painters/Grass 1.prefab", KindCategory.LushGrass, 0.75f, 1.15f, 0.04f);
        AddVariant("Assets/ForestVision/Terrain Painters/Grass 2.prefab", KindCategory.LushGrass, 0.75f, 1.15f, 0.04f);
        AddVariant("Assets/ForestVision/Terrain Painters/Grass 3.prefab", KindCategory.LushGrass, 0.75f, 1.15f, 0.04f);
        AddVariant("Assets/ForestVision/Optimized/Opt_Grasses_01.prefab", KindCategory.LushGrass, 0.75f, 1.10f, 0.04f);

        // Sohil va quruq qiyalik o'tlari:
        AddVariant("Assets/ForestVision/Terrain Painters/Dry Grass 1.prefab", KindCategory.DryGrass, 0.75f, 1.15f, 0.04f);
        AddVariant("Assets/ForestVision/Terrain Painters/Dry Grass 2.prefab", KindCategory.DryGrass, 0.75f, 1.15f, 0.04f);
        AddVariant("Assets/ForestVision/Terrain Painters/Dry Grass 3.prefab", KindCategory.DryGrass, 0.75f, 1.15f, 0.04f);

        // O'rmon paporotniklari va yovvoyi o'tlar:
        AddVariant("Assets/ForestVision/Terrain Painters/Fern 1.prefab", KindCategory.FernWeed, 0.75f, 1.20f, 0.05f);
        AddVariant("Assets/ForestVision/Terrain Painters/Fern 2.prefab", KindCategory.FernWeed, 0.75f, 1.20f, 0.05f);
        AddVariant("Assets/ForestVision/Terrain Painters/Fern 3.prefab", KindCategory.FernWeed, 0.75f, 1.20f, 0.05f);
        AddVariant("Assets/ForestVision/Terrain Painters/Fern 4.prefab", KindCategory.FernWeed, 0.75f, 1.20f, 0.05f);
        AddVariant("Assets/ForestVision/Terrain Painters/Weed 1.prefab", KindCategory.FernWeed, 0.75f, 1.15f, 0.04f);
        AddVariant("Assets/ForestVision/Terrain Painters/Weed 2.prefab", KindCategory.FernWeed, 0.75f, 1.15f, 0.04f);
        AddVariant("Assets/ForestVision/Terrain Painters/Weed 3.prefab", KindCategory.FernWeed, 0.75f, 1.15f, 0.04f);

        // Yovvoyi gullar:
        AddVariant("Assets/ForestVision/Terrain Painters/Flower 1.prefab", KindCategory.Flower, 0.75f, 1.15f, 0.03f);
        AddVariant("Assets/ForestVision/Terrain Painters/Flower 2.prefab", KindCategory.Flower, 0.75f, 1.15f, 0.03f);
        AddVariant("Assets/ForestVision/Terrain Painters/Flower 3.prefab", KindCategory.Flower, 0.75f, 1.15f, 0.03f);
        AddVariant("Assets/ForestVision/Terrain Painters/Flower 4.prefab", KindCategory.Flower, 0.75f, 1.15f, 0.03f);

        // Mayda yer toshlari (sohil va o'rmon yo'laklari uchun):
        AddVariant("Assets/ForestVision/Optimized/Rock_single.prefab", KindCategory.Pebble, 0.14f, 0.30f, 0.08f);
        AddVariant("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Rock_2.prefab", KindCategory.Pebble, 0.14f, 0.28f, 0.08f);
        AddVariant("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Rock_3.prefab", KindCategory.Pebble, 0.14f, 0.28f, 0.08f);
    }

    private void AddVariant(string assetPath, KindCategory category, float minScale, float maxScale, float sinkDepth)
    {
        GameObject pref = IslandAssetRegistry.Load<GameObject>(assetPath);
        if (pref == null) return;

        int idx = variants.Count;
        variants.Add(new VariantSpec
        {
            prefab = pref,
            category = category,
            minScale = minScale,
            maxScale = maxScale,
            sinkDepth = sinkDepth
        });
        variantPools.Add(new List<PoolSlot>(24));

        switch (category)
        {
            case KindCategory.LushGrass: lushIndices.Add(idx); break;
            case KindCategory.DryGrass: dryIndices.Add(idx); break;
            case KindCategory.FernWeed: fernIndices.Add(idx); break;
            case KindCategory.Flower: flowerIndices.Add(idx); break;
            case KindCategory.Pebble: pebbleIndices.Add(idx); break;
        }
    }

    void Update()
    {
        if (!initialized || foliageRoot == null) return;

        if (playerCtrl == null)
        {
            playerCtrl = FirstPersonPlayerController.Instance;
            if (playerCtrl != null) playerTr = playerCtrl.transform;
        }
        if (playerTr == null) return;

        bool airborne = playerTr.position.y > 28f || IslandHotAirBalloon.IsPlayerFlying;
        bool shouldShow = !IslandDemoMenuManager.IsMenuOpen
                       && !IslandDreamArenaSystem.IsDreamActive
                       && !playerCtrl.isOnShipDeck
                       && !airborne
                       && !(ShipwreckIntroManager.Instance != null && ShipwreckIntroManager.Instance.isVoyageOrCrashFogActive);

        if (rootVisible != shouldShow)
        {
            rootVisible = shouldShow;
            foliageRoot.SetActive(shouldShow);
        }
        if (!shouldShow) return;

        pollTimer -= Time.unscaledDeltaTime;
        if (pollTimer > 0f) return;
        pollTimer = 0.22f;

        if (cachedTerrain == null) cachedTerrain = Terrain.activeTerrain;
        if (cachedTerrain == null || cachedTerrain.terrainData == null) return;

        int preset = IslandPerformanceOptimizer.Instance != null ? IslandPerformanceOptimizer.Instance.currentPreset : 1;
        Vector3 pPos = playerTr.position;
        bool terrainChanged = lastTerrainDataRef != cachedTerrain.terrainData;
        bool movedFar = (new Vector2(pPos.x - lastSyncPos.x, pPos.z - lastSyncPos.z)).sqrMagnitude >= RESYNC_MOVE_DIST * RESYNC_MOVE_DIST;

        if (terrainChanged || movedFar || preset != lastPreset)
        {
            lastTerrainDataRef = cachedTerrain.terrainData;
            lastSyncPos = pPos;
            lastPreset = preset;
            RebuildAroundPlayer(pPos, preset);
        }
    }

    private void RebuildAroundPlayer(Vector3 pPos, int preset)
    {
        float radius = (preset == 2) ? 30f : ((preset == 1) ? 22f : 16f);
        int maxBudget = (preset == 2) ? MAX_POOL_SIZE : ((preset == 1) ? 130 : 65);
        float radiusSq = radius * radius;
        float fadeStart = radius - 5.0f;

        TerrainData td = cachedTerrain.terrainData;
        Vector3 tPos = cachedTerrain.transform.position;
        Vector3 tSize = td.size;
        Vector2 campXZ = (IslandHermitCamp.Instance != null)
            ? new Vector2(IslandHermitCamp.Instance.transform.position.x, IslandHermitCamp.Instance.transform.position.z)
            : new Vector2(745f, 985f);

        int[] usedPerVariant = new int[variants.Count];

        int minCx = Mathf.FloorToInt((pPos.x - radius) / CELL_SIZE);
        int maxCx = Mathf.CeilToInt((pPos.x + radius) / CELL_SIZE);
        int minCz = Mathf.FloorToInt((pPos.z - radius) / CELL_SIZE);
        int maxCz = Mathf.CeilToInt((pPos.z + radius) / CELL_SIZE);

        int totalPlaced = 0;
        int newInstantiationsThisPass = 0;
        const int MAX_NEW_PER_PASS = 24;

        for (int cz = minCz; cz <= maxCz && totalPlaced < maxBudget; cz++)
        {
            for (int cx = minCx; cx <= maxCx && totalPlaced < maxBudget; cx++)
            {
                uint h0 = HashCell(cx, cz);
                float jx = ((h0 & 0xFFu) / 255f - 0.5f) * (CELL_SIZE * 0.84f);
                float jz = (((h0 >> 8) & 0xFFu) / 255f - 0.5f) * (CELL_SIZE * 0.84f);
                float wx = (cx + 0.5f) * CELL_SIZE + jx;
                float wz = (cz + 0.5f) * CELL_SIZE + jz;

                float dx = wx - pPos.x;
                float dz = wz - pPos.z;
                float distSq = dx * dx + dz * dz;
                if (distSq > radiusSq) continue;

                if (wx < tPos.x + 4f || wx > tPos.x + tSize.x - 4f || wz < tPos.z + 4f || wz > tPos.z + tSize.z - 4f)
                    continue;

                if (Vector2.Distance(new Vector2(wx, wz), campXZ) < 11.0f)
                    continue;

                Vector3 probe = new Vector3(wx, 0f, wz);
                if (IslandRiverSystem.Instance != null && IslandRiverSystem.Instance.IsNearRiver(probe, 6.5f))
                    continue;

                float h = cachedTerrain.SampleHeight(probe) + tPos.y;
                if (h < 0.35f) continue;

                float nx = (wx - tPos.x) / tSize.x;
                float nz = (wz - tPos.z) / tSize.z;
                float steepness = td.GetSteepness(nx, nz);
                if (steepness > 38f) continue;

                uint h1 = HashCell(cx * 3 + 17, cz * 5 - 11);
                float spawnRoll = ((h0 >> 16) & 0xFFFFu) / 65535f;
                int chosenVariant = -1;

                if (h < 2.5f)
                {
                    // Qumli sohil: mayda toshlar va siyrak quruq sohil o'ti
                    if (spawnRoll > 0.38f) continue;
                    chosenVariant = (spawnRoll < 0.22f)
                        ? PickFromList(pebbleIndices, h1)
                        : PickFromList(dryIndices, h1);
                }
                else if (steepness > 28f)
                {
                    // Tikroq qiyalik: tosh va quruq o't
                    if (spawnRoll > 0.45f) continue;
                    chosenVariant = (spawnRoll < 0.26f)
                        ? PickFromList(pebbleIndices, h1)
                        : PickFromList(dryIndices, h1);
                }
                else
                {
                    // O'tloq va o'rmon tagi: zich 3D maysa, paporotnik, gullar va mayda toshlar
                    if (spawnRoll > 0.78f) continue;
                    float kindRoll = ((h1 >> 16) & 0xFFFFu) / 65535f;
                    if (kindRoll < 0.56f) chosenVariant = PickFromList(lushIndices, h1);
                    else if (kindRoll < 0.80f) chosenVariant = PickFromList(fernIndices, h1);
                    else if (kindRoll < 0.91f) chosenVariant = PickFromList(flowerIndices, h1);
                    else chosenVariant = PickFromList(pebbleIndices, h1);
                }

                if (chosenVariant < 0) continue;

                VariantSpec spec = variants[chosenVariant];
                if (usedPerVariant[chosenVariant] >= variantPools[chosenVariant].Count && newInstantiationsThisPass >= MAX_NEW_PER_PASS)
                    continue;

                bool createdNew = usedPerVariant[chosenVariant] >= variantPools[chosenVariant].Count;
                PoolSlot slot = AcquireSlot(chosenVariant, usedPerVariant[chosenVariant]);
                if (createdNew) newInstantiationsThisPass++;
                usedPerVariant[chosenVariant]++;
                totalPlaced++;

                if (slot.go == null) continue;

                Vector3 normal = td.GetInterpolatedNormal(nx, nz);
                float yaw = (h1 & 0x3FFu) / 1023f * 360f;
                float scaleFrac = ((h1 >> 10) & 0x3Fu) / 63f;
                float scaleMul = Mathf.Lerp(spec.minScale, spec.maxScale, scaleFrac);

                float dist = Mathf.Sqrt(distSq);
                if (dist > fadeStart)
                {
                    float edgeT = 1.0f - Mathf.Clamp01((dist - fadeStart) / 6.0f);
                    scaleMul *= Mathf.Lerp(0.15f, 1.0f, edgeT);
                }

                Quaternion slopeTilt = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, normal), 0.72f);
                slot.tr.SetPositionAndRotation(
                    new Vector3(wx, h - spec.sinkDepth, wz),
                    slopeTilt * Quaternion.Euler(0f, yaw, 0f)
                );
                slot.tr.localScale = slot.baseScale * scaleMul;
                if (!slot.go.activeSelf) slot.go.SetActive(true);
            }
        }

        // Foydalanilmagan hovuz elementlarini o'chirib qo'yamiz (Destroy qilinmaydi -> 0 GC):
        for (int v = 0; v < variantPools.Count; v++)
        {
            List<PoolSlot> list = variantPools[v];
            int used = usedPerVariant[v];
            for (int i = used; i < list.Count; i++)
            {
                if (list[i].go != null && list[i].go.activeSelf)
                {
                    list[i].go.SetActive(false);
                }
            }
        }
    }

    private PoolSlot AcquireSlot(int variantIdx, int slotIdx)
    {
        List<PoolSlot> list = variantPools[variantIdx];
        if (slotIdx < list.Count)
        {
            return list[slotIdx];
        }

        VariantSpec spec = variants[variantIdx];
        GameObject go = Instantiate(spec.prefab, foliageRoot.transform);
        go.name = $"Yer_{spec.category}_{variantIdx}_{slotIdx}";

        // Harakatga va raycastga halaqit bermasligi uchun collider va pushti billboardlarni olib tashlash:
        Collider[] cols = go.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] != null) Destroy(cols[i]);
        }
        BillboardRenderer[] billboards = go.GetComponentsInChildren<BillboardRenderer>(true);
        for (int i = 0; i < billboards.Length; i++)
        {
            if (billboards[i] != null) billboards[i].enabled = false;
        }

        PrepareUrpMaterials(go, spec.category != KindCategory.Pebble);

        PoolSlot slot = new PoolSlot
        {
            go = go,
            tr = go.transform,
            baseScale = go.transform.localScale,
            kindIndex = variantIdx
        };
        list.Add(slot);
        return slot;
    }

    private void PrepareUrpMaterials(GameObject go, bool isFoliage)
    {
        Shader urpLit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");
        Renderer[] rends = go.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            Renderer r = rends[i];
            if (r == null) continue;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = true;

            Material[] mats = r.sharedMaterials;
            bool changed = false;
            for (int m = 0; m < mats.Length; m++)
            {
                Material src = mats[m];
                if (src == null) continue;

                if (!urpMatCache.TryGetValue(src, out Material cached) || cached == null)
                {
                    string sn = src.shader != null ? src.shader.name : "";
                    bool alreadyUrp = sn.StartsWith("Universal Render Pipeline/") || sn.StartsWith("Shader Graphs/");
                    if (alreadyUrp && src.enableInstancing && !isFoliage)
                    {
                        cached = src;
                    }
                    else
                    {
                        cached = new Material(urpLit != null ? urpLit : src.shader);
                        Texture tex = src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") : src.mainTexture;
                        if (tex != null)
                        {
                            if (cached.HasProperty("_BaseMap")) cached.SetTexture("_BaseMap", tex);
                            cached.mainTexture = tex;
                        }
                        Color col = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : (src.HasProperty("_Color") ? src.color : Color.white);
                        if (cached.HasProperty("_BaseColor")) cached.SetColor("_BaseColor", col);
                        cached.color = col;
                        if (cached.HasProperty("_Smoothness")) cached.SetFloat("_Smoothness", isFoliage ? 0.04f : 0.16f);

                        if (isFoliage)
                        {
                            if (cached.HasProperty("_AlphaClip")) cached.SetFloat("_AlphaClip", 1f);
                            if (cached.HasProperty("_Cutoff")) cached.SetFloat("_Cutoff", 0.42f);
                            if (cached.HasProperty("_Cull")) cached.SetFloat("_Cull", 0f);
                            if (cached.HasProperty("_SpecularHighlights")) cached.SetFloat("_SpecularHighlights", 0f);
                            if (cached.HasProperty("_EnvironmentReflections")) cached.SetFloat("_EnvironmentReflections", 0f);
                            cached.EnableKeyword("_ALPHATEST_ON");
                            cached.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                            cached.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                        }
                        cached.enableInstancing = true;
                        createdMaterials.Add(cached);
                    }
                    urpMatCache[src] = cached;
                }

                if (mats[m] != cached)
                {
                    mats[m] = cached;
                    changed = true;
                }
            }
            if (changed) r.sharedMaterials = mats;
        }
    }

    private static int PickFromList(List<int> indices, uint hash)
    {
        if (indices == null || indices.Count == 0) return -1;
        return indices[(int)(hash % (uint)indices.Count)];
    }

    private static uint HashCell(int x, int z)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + z * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }
    }
}
