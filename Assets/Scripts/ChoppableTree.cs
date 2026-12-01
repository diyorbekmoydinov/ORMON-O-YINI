using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Kesiladigan Daraxt (Choppable Tree).
/// - 6 ta bolta zarbasida daraxt tanasi sekin-asta haqiqiy V-shaklida o'yiladi va ichki och yog'och ko'rinadi.
/// - Oxirgi zarbalarda daraxt og'ib boradi va zarba tomonidan qarama-qarshi yo'nalishga qulaydi.
/// - Har zarbada HAQIQIY yog'och chopish ovozi eshitiladi va yog'och payraxalari uchadi.
/// - Kesilgandan so'ng to'nka qoladi va yig'ib olinadigan yog'och g'o'lalariga aylanadi.
/// </summary>
public class ChoppableTree : MonoBehaviour
{
    private class CarvableMeshEntry
    {
        public MeshFilter filter;
        public Mesh clonedMesh;
        public Vector3[] vertices;
    }

    [Header("Daraxt Xususiyatlari")]
    public string treeName = "Orol Daraxti";
    public string sourcePrefabPath = "";
    public int maxHealth = 6; // Oddiy: 6, Katta: 12, Ulkan: 18 zarba
    public int currentHealth = 6;
    public int dropLogCount = 3;
    public int woodPerLog = 1;
    public int treeSizeTier = 0; // 0 = Oddiy, 1 = Katta, 2 = Ulkan
    private float measuredTrunkRadius = 0.45f;

    [Header("Ovozlar")]
    public AudioClip woodChopClip;  // Bolta urilgandagi yog'och ovozi
    public AudioClip treeFallClip;  // Daraxt yiqilish ovozi
    public AudioClip treeCrashClip; // Daraxt yerga gursillab tushish ovozi

    private bool isDestroyed = false;
    private bool isShaking = false;
    private Collider[] treeColliders;
    private AudioSource audioSource;

    private readonly List<CarvableMeshEntry> carvableMeshes = new List<CarvableMeshEntry>();
    private bool carvingInitialized = false;
    private float lockedChopLocalY = -1f;
    private Vector3 cachedTrunkLocalOffset = Vector3.zero;
    private float estimatedTrunkRadius = 0.34f;
    private float lockedNotchRadius = 0.28f;
    private Vector3 lastChopOutwardDir = Vector3.forward;
    private Quaternion baseRotation = Quaternion.identity;
    private Quaternion leanRotation = Quaternion.identity;
    private Vector3 basePosition = Vector3.zero;
    private bool hasBasePosition = false;
    private Coroutine shakeCoroutine;
    private GameObject carvedNotchObj;
    private Mesh carvedNotchMesh;

    private static Material cachedFreshWoodNotchMat;
    private static Material cachedInnerCreviceMat;
    private static Material cachedSplinterMat;
    private static Mesh cachedSplinterCubeMesh;
    private static readonly List<GameObject> ActiveDroppedLogs = new List<GameObject>();
    private const int MAX_DROPPED_LOGS = 60;

    // Object Pool: ~6 talik aylana payraxa to'plamlari (har to'plamda 7 ta payraxa):
    private const int SPLINTER_BATCHES = 6;
    private const int SPLINTERS_PER_BATCH = 7;
    private static readonly PooledSplinter[][] splinterPool = new PooledSplinter[SPLINTER_BATCHES][];
    private static int splinterBatchCursor = 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticCaches()
    {
        ActiveDroppedLogs.Clear();
        cachedFreshWoodNotchMat = null;
        cachedInnerCreviceMat = null;
        cachedSplinterMat = null;
        cachedSplinterCubeMesh = null;
        cachedBarkStumpMat = null;
        cachedCutTopMat = null;
        cachedSingleRootedStumpMesh = null;
        cachedCutTopDiskMesh = null;
        cachedWoodLogMat = null;
        for (int i = 0; i < splinterPool.Length; i++) splinterPool[i] = null;
        splinterBatchCursor = 0;
    }

    public static void ClearAllDroppedLogs()
    {
        for (int i = ActiveDroppedLogs.Count - 1; i >= 0; i--)
        {
            if (ActiveDroppedLogs[i] != null)
            {
                Destroy(ActiveDroppedLogs[i]);
            }
        }
        ActiveDroppedLogs.Clear();
    }

    void OnEnable()
    {
        if (isDestroyed) return;
        CapsuleCollider cc = GetComponent<CapsuleCollider>();
        if (cc != null && !cc.enabled) cc.enabled = true;
    }

    void Start()
    {
        if (IsForestContainerName(gameObject.name))
        {
            Destroy(this);
            return;
        }
        baseRotation = transform.rotation;
        basePosition = transform.position;
        hasBasePosition = true;
        EnsureSolidTrunkCollider(gameObject, out float trunkRadius, out float totalHeight, out bool isGiant);
        measuredTrunkRadius = trunkRadius;
        ConfigureStatsForTreeSize(isGiant);
        treeColliders = GetComponentsInChildren<Collider>();
    }

    public static bool IsForestContainerName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        return name.IndexOf("Ormoni_Daraxtlar", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Tabiat_Zonalari", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.StartsWith("Tabiat_Zonasi_", System.StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("Tog_Ormoni_", System.StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("Hayvon_Yashash_Ormoni_", System.StringComparison.OrdinalIgnoreCase);
    }

    private void ConfigureStatsForTreeSize(bool isGiant)
    {
        if (isGiant)
        {
            treeSizeTier = 2; // Haqiqiy ulkan daraxt
            maxHealth = 18;
            currentHealth = 18;
            dropLogCount = 7;
            woodPerLog = 3; // Jami: 21 ta yog'och
        }
        else
        {
            treeSizeTier = 0; // Oddiy daraxt
            maxHealth = 6;
            currentHealth = 6;
            dropLogCount = 3;
            woodPerLog = 1; // Jami: 3 ta yog'och
        }
    }

    private static bool IsGiantTreeObject(GameObject treeObj, bool sampledBarkDirectly, float barkRadius, float totalHeight, float boundsMinXZ)
    {
        if (treeObj == null) return false;

        bool hasStandardPrefabName = false;
        Transform[] trs = treeObj.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < trs.Length; i++)
        {
            Transform tr = trs[i];
            if (tr == null) continue;
            string n = tr.name.ToLowerInvariant();
            if (n.Contains("talljungle") || n.Contains("opt_foresttree_2") ||
                n.Contains("giant") || n.Contains("ulkan") ||
                n.Contains("redwood") || n.Contains("baobab"))
            {
                return true;
            }
            if (n.Contains("oak_tree") || n.Contains("plane_tree") ||
                n.Contains("opt_pine") || n.Contains("pine_tree") ||
                n.Contains("opt_foresttree_1") || n.Contains("opt_foresttree_3"))
            {
                hasStandardPrefabName = true;
            }
        }

        if (hasStandardPrefabName)
        {
            return treeObj.transform.lossyScale.y >= 2.0f;
        }

        return totalHeight >= 28.0f && (sampledBarkDirectly ? barkRadius >= 1.05f : boundsMinXZ >= 12.0f);
    }

    /// <summary>
    /// Har qanday o'lchamdagi (shu jumladan ulkan) daraxt uchun ko'rinadigan tanasiga aniq mos keladigan
    /// qattiq CapsuleCollider o'rnatadi (o'yinchi ichidan o'tib keta olmasligi uchun).
    /// </summary>
    public static void EnsureSolidTrunkCollider(GameObject treeObj)
    {
        EnsureSolidTrunkCollider(treeObj, out _, out _, out _);
    }

    public static void EnsureSolidTrunkCollider(GameObject treeObj, out float outWorldRadius, out float outWorldTotalHeight)
    {
        EnsureSolidTrunkCollider(treeObj, out outWorldRadius, out outWorldTotalHeight, out _);
    }

    public static void EnsureSolidTrunkCollider(GameObject treeObj, out float outWorldRadius, out float outWorldTotalHeight, out bool outIsGiant)
    {
        outWorldRadius = 0.55f;
        outWorldTotalHeight = 8.0f;
        outIsGiant = false;
        if (treeObj == null || IsForestContainerName(treeObj.name) || treeObj.transform.childCount > 12) return;

        Bounds worldBounds = default;
        bool hasWorldBounds = false;

        if (treeObj.activeInHierarchy)
        {
            MeshRenderer[] rends = treeObj.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                MeshRenderer mr = rends[i];
                if (mr == null || !mr.enabled) continue;
                if (mr.bounds.size.sqrMagnitude < 0.0001f) continue;
                if (!hasWorldBounds)
                {
                    worldBounds = mr.bounds;
                    hasWorldBounds = true;
                }
                else
                {
                    worldBounds.Encapsulate(mr.bounds);
                }
            }
        }

        if (!hasWorldBounds)
        {
            MeshFilter[] filters = treeObj.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null || mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 ltw = mf.transform.localToWorldMatrix;
                Vector3 c = mb.center;
                Vector3 e = mb.extents;
                for (int sxBit = -1; sxBit <= 1; sxBit += 2)
                for (int syBit = -1; syBit <= 1; syBit += 2)
                for (int szBit = -1; szBit <= 1; szBit += 2)
                {
                    Vector3 wp = ltw.MultiplyPoint3x4(c + new Vector3(e.x * sxBit, e.y * syBit, e.z * szBit));
                    if (!hasWorldBounds)
                    {
                        worldBounds = new Bounds(wp, Vector3.zero);
                        hasWorldBounds = true;
                    }
                    else
                    {
                        worldBounds.Encapsulate(wp);
                    }
                }
            }
        }

        if (!hasWorldBounds)
        {
            CapsuleCollider fallback = treeObj.GetComponent<CapsuleCollider>();
            if (fallback == null) fallback = treeObj.AddComponent<CapsuleCollider>();
            fallback.enabled = true;
            fallback.isTrigger = false;
            fallback.direction = 1;
            fallback.radius = 0.65f;
            fallback.height = 8.0f;
            fallback.center = new Vector3(0f, 4.0f, 0f);
            return;
        }

        float baseY = worldBounds.min.y;
        float sliceMinY = baseY + 0.25f;
        float sliceMaxY = baseY + 3.20f;
        float boundsMinXZ = Mathf.Min(worldBounds.size.x, worldBounds.size.z);

        // Barg/shox materiallarini chetlab, avval tananing o'zini o'lchaymiz:
        float bestRadius = 0f;
        Vector2 trunkCenterXZ = new Vector2(treeObj.transform.position.x, treeObj.transform.position.z);
        bool sampledBark = MeasureTrunkSlice(treeObj, false, sliceMinY, sliceMaxY, out float barkRadius, out Vector2 barkCenter);
        bool giant = IsGiantTreeObject(treeObj, sampledBark, barkRadius, worldBounds.size.y, boundsMinXZ);

        if (sampledBark)
        {
            bestRadius = barkRadius;
            trunkCenterXZ = barkCenter;
        }
        else if (MeasureTrunkSlice(treeObj, true, sliceMinY, sliceMaxY, out float anyRadius, out Vector2 anyCenter))
        {
            bestRadius = anyRadius;
            trunkCenterXZ = anyCenter;
        }
        else
        {
            bestRadius = giant
                ? Mathf.Clamp(boundsMinXZ * 0.14f, 0.95f, 2.05f)
                : Mathf.Clamp(boundsMinXZ * 0.065f, 0.42f, 0.88f);
        }

        float worldRadius = giant
            ? Mathf.Clamp(bestRadius, 0.85f, 1.85f)
            : Mathf.Clamp(bestRadius, 0.28f, 0.68f);
        float worldHeight = Mathf.Clamp(worldBounds.size.y * 0.72f, 6.0f, 18.0f);
        outWorldRadius = worldRadius;
        outWorldTotalHeight = worldBounds.size.y;
        outIsGiant = giant;

        Vector3 lossy = treeObj.transform.lossyScale;
        float sx = Mathf.Max(0.001f, Mathf.Abs(lossy.x));
        float sy = Mathf.Max(0.001f, Mathf.Abs(lossy.y));
        float sz = Mathf.Max(0.001f, Mathf.Abs(lossy.z));
        float horizScale = Mathf.Max(0.001f, Mathf.Max(sx, sz));

        Vector3 worldCenter = new Vector3(trunkCenterXZ.x, baseY + worldHeight * 0.5f, trunkCenterXZ.y);
        Vector3 localCenter = treeObj.transform.InverseTransformPoint(worldCenter);

        CapsuleCollider cc = treeObj.GetComponent<CapsuleCollider>();
        if (cc == null) cc = treeObj.AddComponent<CapsuleCollider>();
        cc.enabled = true;
        cc.isTrigger = false;
        cc.direction = 1;
        cc.radius = Mathf.Max(0.08f, worldRadius / horizScale);
        cc.height = Mathf.Max(cc.radius * 2.2f, worldHeight / sy);
        cc.center = localCenter;

        // Barg va shoxlardagi keraksiz MeshCollider'lar boltani havoda ushlab qolmasligi uchun o'chiramiz:
        ChoppableTree ownerTree = treeObj.GetComponent<ChoppableTree>();
        Collider[] allCols = treeObj.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < allCols.Length; i++)
        {
            if (allCols[i] != null && allCols[i] != cc)
            {
                if (ownerTree != null && allCols[i].GetComponentInParent<ChoppableTree>() != ownerTree) continue;
                allCols[i].enabled = false;
            }
        }
    }

    private static bool MeasureTrunkSlice(GameObject treeObj, bool includeFoliage, float sliceMinY, float sliceMaxY, out float radiusOut, out Vector2 centerXZOut)
    {
        radiusOut = 0f;
        centerXZOut = new Vector2(treeObj.transform.position.x, treeObj.transform.position.z);

        MeshFilter[] filters = treeObj.GetComponentsInChildren<MeshFilter>(true);
        if (filters == null || filters.Length == 0) return false;

        var slicePts = new List<Vector2>(128);
        for (int i = 0; i < filters.Length; i++)
        {
            MeshFilter mf = filters[i];
            if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;

            if (!includeFoliage)
            {
                Renderer r = mf.GetComponent<Renderer>();
                bool looksLikeFoliage = false;
                if (r != null && r.sharedMaterials != null)
                {
                    for (int m = 0; m < r.sharedMaterials.Length; m++)
                    {
                        Material mat = r.sharedMaterials[m];
                        if (mat == null) continue;
                        string mn = mat.name.ToLowerInvariant();
                        if (mn.Contains("leaf") || mn.Contains("leaves") || mn.Contains("foliage") ||
                            mn.Contains("needle") || mn.Contains("flower") || mn.Contains("crown"))
                        {
                            looksLikeFoliage = true;
                            break;
                        }
                    }
                }
                if (looksLikeFoliage) continue;
            }

            Vector3[] verts = mf.sharedMesh.vertices;
            if (verts == null || verts.Length == 0) continue;
            Matrix4x4 ltw = mf.transform.localToWorldMatrix;
            int step = Mathf.Max(1, verts.Length / 180);
            for (int v = 0; v < verts.Length; v += step)
            {
                Vector3 wp = ltw.MultiplyPoint3x4(verts[v]);
                if (wp.y >= sliceMinY && wp.y <= sliceMaxY)
                {
                    slicePts.Add(new Vector2(wp.x, wp.z));
                }
            }
        }

        if (slicePts.Count < 4) return false;

        Vector2 sum = Vector2.zero;
        for (int i = 0; i < slicePts.Count; i++) sum += slicePts[i];
        Vector2 avg = sum / slicePts.Count;

        var dists = new List<float>(slicePts.Count);
        for (int i = 0; i < slicePts.Count; i++)
        {
            dists.Add(Vector2.Distance(slicePts[i], avg));
        }
        dists.Sort();
        int p85Idx = Mathf.Clamp(Mathf.FloorToInt(dists.Count * 0.85f), 0, dists.Count - 1);
        radiusOut = dists[p85Idx];
        centerXZOut = avg;
        return radiusOut > 0.05f;
    }

    private void EnsureAudioReady()
    {
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 1.0f; // To'liq 3D
            audioSource.minDistance = 2.0f;
            audioSource.maxDistance = 30.0f;
            audioSource.rolloffMode = AudioRolloffMode.Linear;
            audioSource.volume = 0.85f;
        }
        LoadAudioClips();
    }

    void OnDestroy()
    {
        for (int i = 0; i < carvableMeshes.Count; i++)
        {
            if (carvableMeshes[i] != null && carvableMeshes[i].clonedMesh != null)
            {
                Destroy(carvableMeshes[i].clonedMesh);
            }
        }
        carvableMeshes.Clear();

        if (carvedNotchMesh != null)
        {
            Destroy(carvedNotchMesh);
            carvedNotchMesh = null;
        }
    }

    void LoadAudioClips()
    {
        if (woodChopClip == null)
            woodChopClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_WoodChop.ogg")
                        ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/WoodChop.wav");
        if (treeFallClip == null)
            treeFallClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_TreeFall.ogg")
                        ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/TreeFall.wav");
        if (treeCrashClip == null)
            treeCrashClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_TreeCrash.ogg")
                         ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/TreeFall.wav");
    }

    private static void PlayDetached3DSound(AudioClip clip, Vector3 pos, float volume, float pitch, float minDist = 5f, float maxDist = 45f)
    {
        if (clip == null) return;
        GameObject sfxObj = new GameObject("TreeFall_Audio_3D");
        sfxObj.transform.position = pos;
        AudioSource src = sfxObj.AddComponent<AudioSource>();
        src.clip = clip;
        src.spatialBlend = 0.7f;
        src.minDistance = minDist;
        src.maxDistance = maxDist;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.pitch = pitch;
        src.volume = Mathf.Clamp01(volume);
        src.playOnAwake = false;
        src.Play();
        Destroy(sfxObj, clip.length / Mathf.Max(0.5f, pitch) + 0.35f);
    }

    private static bool s_applyingNetworkChop = false;

    public static void ApplyNetworkTreeChop(Vector3 worldPos, int damage)
    {
        ChoppableTree[] all = FindObjectsByType<ChoppableTree>(FindObjectsSortMode.None);
        ChoppableTree best = null;
        float bestDistSq = 2.2f * 2.2f;
        for (int i = 0; i < all.Length; i++)
        {
            ChoppableTree t = all[i];
            if (t == null || t.isDestroyed) continue;
            float dSq = (t.transform.position - worldPos).sqrMagnitude;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = t;
            }
        }
        if (best == null) return;

        s_applyingNetworkChop = true;
        try
        {
            best.HitTree(damage);
        }
        finally
        {
            s_applyingNetworkChop = false;
        }
    }

    public void HitTree(int damage = 1)
    {
        HitTree(damage, transform.position + Vector3.up * 1.15f, -transform.forward);
    }

    public void HitTree(int damage, Vector3 hitPoint, Vector3 hitNormal)
    {
        if (isDestroyed) return;
        if (!hasBasePosition)
        {
            basePosition = transform.position;
            hasBasePosition = true;
        }

        currentHealth -= damage;
        if (!s_applyingNetworkChop)
        {
            IslandMultiplayerManager.Instance?.NotifyLocalTreeChop(transform.position, damage);
        }
        EnsureAudioReady();

        // HAQIQIY yog'och chopish ovozi (katta daraxtlarda yo'g'onroq va og'irroq jaranglaydi):
        if (woodChopClip != null && audioSource != null)
        {
            float tierPitch = treeSizeTier == 2 ? 0.74f : (treeSizeTier == 1 ? 0.86f : 1.0f);
            audioSource.pitch = Random.Range(0.88f, 1.12f) * tierPitch;
            audioSource.PlayOneShot(woodChopClip, Random.Range(0.78f, 1.0f) * IslandDemoMenuManager.SfxVolume);
        }

        // Har zarbada daraxt tanasini sekin-asta haqiqiy V-shaklida o'yib borish:
        InitializeCarvingIfNeeded(hitPoint);
        ApplyAxeNotchCarve(hitPoint, hitNormal);

        // Har zarbada yog'och qirindilari va payraxalar uchib chiqishi:
        SurvivalAxe.SpawnWoodChips(hitPoint, hitNormal);
        SpawnChopSplinters(hitPoint, lastChopOutwardDir);

        // Oxirgi zarbalarda daraxt chopilgan tomonga qarama-qarshi biroz og'adi:
        float chopProgress = Mathf.Clamp01((float)(maxHealth - Mathf.Max(0, currentHealth)) / Mathf.Max(1, maxHealth));
        if (currentHealth > 0 && chopProgress >= 0.50f)
        {
            float leanAngle = Mathf.Lerp(1.8f, 6.2f, (chopProgress - 0.50f) / 0.50f);
            Vector3 leanAxis = Vector3.Cross(Vector3.up, -lastChopOutwardDir);
            if (leanAxis.sqrMagnitude > 0.001f)
            {
                leanRotation = Quaternion.AngleAxis(leanAngle, leanAxis.normalized);
            }
        }

        // 6 ta zarbadan keyin qulash (avval silkinishni to'liq to'xtatamiz -> sakrash va driftni yo'qotadi):
        if (currentHealth <= 0)
        {
            if (shakeCoroutine != null)
            {
                StopCoroutine(shakeCoroutine);
                shakeCoroutine = null;
            }
            isShaking = false;
            transform.position = basePosition;
            transform.rotation = leanRotation * baseRotation;
            StartCoroutine(FallAndDropRoutine(hitNormal));
            return;
        }

        // Daraxtning chayqalishi:
        if (shakeCoroutine != null)
        {
            StopCoroutine(shakeCoroutine);
            transform.position = basePosition;
            transform.rotation = leanRotation * baseRotation;
        }
        shakeCoroutine = StartCoroutine(ShakeTreeRoutine());
    }

    private static bool IsLikelyFoliageFilter(MeshFilter mf)
    {
        if (mf == null) return true;
        string n = mf.gameObject.name.ToLower();
        if (n.Contains("leaf") || n.Contains("leaves") || n.Contains("foliage") || n.Contains("needle") || n.Contains("canopy") || n.Contains("frond"))
        {
            return true;
        }
        Renderer r = mf.GetComponent<Renderer>();
        if (r != null && r.sharedMaterials != null)
        {
            bool hasWoodMat = false;
            bool hasLeafMat = false;
            for (int i = 0; i < r.sharedMaterials.Length; i++)
            {
                Material m = r.sharedMaterials[i];
                if (m == null) continue;
                string mn = m.name.ToLower();
                if (mn.Contains("bark") || mn.Contains("trunk") || mn.Contains("wood")) hasWoodMat = true;
                if (mn.Contains("leaf") || mn.Contains("leaves") || mn.Contains("foliage") || mn.Contains("needle") || mn.Contains("crown")) hasLeafMat = true;
            }
            if (hasLeafMat && !hasWoodMat) return true;
        }
        return false;
    }

    private void InitializeCarvingIfNeeded(Vector3 hitPoint)
    {
        if (carvingInitialized) return;
        carvingInitialized = true;

        lockedChopLocalY = Mathf.Clamp(hitPoint.y - transform.position.y, 0.65f, 1.35f);
        float chopWorldY = transform.position.y + lockedChopLocalY;
        Vector3 treePos = transform.position;

        float minAllowedRadius = (treeSizeTier == 2) ? 0.42f : 0.16f;
        float maxAllowedRadius = (treeSizeTier == 2) ? 0.85f : (treeSizeTier == 1 ? 0.50f : 0.36f);

        Vector2 anchorXZ = new Vector2(treePos.x, treePos.z);
        CapsuleCollider trunkCol = GetComponent<CapsuleCollider>();
        if (trunkCol != null)
        {
            Vector3 colWorld = transform.TransformPoint(trunkCol.center);
            Vector2 colXZ = new Vector2(colWorld.x, colWorld.z);
            if (Vector2.Distance(colXZ, anchorXZ) <= 0.6f)
            {
                anchorXZ = colXZ;
            }
        }

        double sumX = 0.0;
        double sumZ = 0.0;
        int bandCount = 0;
        List<Vector3> bandPoints = new List<Vector3>();

        float scanRad = Mathf.Min(maxAllowedRadius * 1.35f, treeSizeTier == 2 ? 1.25f : 0.72f);
        float scanRadSq = scanRad * scanRad;
        MeshFilter[] allFilters = GetComponentsInChildren<MeshFilter>(true);
        for (int pass = 0; pass < 2 && carvableMeshes.Count == 0; pass++)
        {
            bool allowFoliage = (pass == 1);
            for (int f = 0; f < allFilters.Length; f++)
            {
                MeshFilter mf = allFilters[f];
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                if (carvedNotchObj != null && mf.transform.IsChildOf(carvedNotchObj.transform)) continue;
                if (!allowFoliage && IsLikelyFoliageFilter(mf)) continue;

                Vector3[] srcVerts = mf.sharedMesh.vertices;
                Matrix4x4 l2w = mf.transform.localToWorldMatrix;
                int localInBand = 0;

                for (int i = 0; i < srcVerts.Length; i++)
                {
                    Vector3 w = l2w.MultiplyPoint3x4(srcVerts[i]);
                    if (Mathf.Abs(w.y - chopWorldY) <= 0.45f)
                    {
                        float dx = w.x - anchorXZ.x;
                        float dz = w.z - anchorXZ.y;
                        if (dx * dx + dz * dz <= scanRadSq)
                        {
                            localInBand++;
                        }
                    }
                }

                if (localInBand < 18) continue;

                Mesh clone = Instantiate(mf.sharedMesh);
                clone.name = mf.sharedMesh.name + "_CarvedInstance";
                mf.sharedMesh = clone;
                Vector3[] clonedVerts = clone.vertices;

                carvableMeshes.Add(new CarvableMeshEntry
                {
                    filter = mf,
                    clonedMesh = clone,
                    vertices = clonedVerts
                });

                for (int i = 0; i < clonedVerts.Length; i++)
                {
                    Vector3 w = l2w.MultiplyPoint3x4(clonedVerts[i]);
                    if (Mathf.Abs(w.y - chopWorldY) <= 0.45f)
                    {
                        float dx = w.x - anchorXZ.x;
                        float dz = w.z - anchorXZ.y;
                        if (dx * dx + dz * dz <= scanRadSq)
                        {
                            sumX += w.x;
                            sumZ += w.z;
                            bandCount++;
                            bandPoints.Add(w);
                        }
                    }
                }
            }
        }

        if (bandCount > 0)
        {
            Vector2 rawCenter = new Vector2((float)(sumX / bandCount), (float)(sumZ / bandCount));
            Vector2 offsetFromAnchor = rawCenter - anchorXZ;
            if (offsetFromAnchor.magnitude > 0.18f)
            {
                rawCenter = anchorXZ + offsetFromAnchor.normalized * 0.18f;
            }

            var dists = new List<float>(bandPoints.Count);
            for (int i = 0; i < bandPoints.Count; i++)
            {
                float dx = bandPoints[i].x - rawCenter.x;
                float dz = bandPoints[i].z - rawCenter.y;
                dists.Add(Mathf.Sqrt(dx * dx + dz * dz));
            }
            dists.Sort();
            float medianR = dists[dists.Count / 2];

            Vector3 centerWorld = new Vector3(rawCenter.x, chopWorldY, rawCenter.y);
            cachedTrunkLocalOffset = transform.InverseTransformPoint(centerWorld);
            estimatedTrunkRadius = Mathf.Clamp(medianR, minAllowedRadius, maxAllowedRadius);
        }
        else
        {
            Vector3 fallbackCenter = new Vector3(anchorXZ.x, chopWorldY, anchorXZ.y);
            cachedTrunkLocalOffset = transform.InverseTransformPoint(fallbackCenter);
            estimatedTrunkRadius = Mathf.Clamp(measuredTrunkRadius * 0.72f, minAllowedRadius, maxAllowedRadius);
        }

        Vector3 centerW = transform.TransformPoint(cachedTrunkLocalOffset);
        float flatHitDist = Vector2.Distance(new Vector2(hitPoint.x, hitPoint.z), new Vector2(centerW.x, centerW.z));
        float trunkMinR = Mathf.Max(0.14f, measuredTrunkRadius * 0.65f);
        float trunkMaxR = Mathf.Max(trunkMinR + 0.04f, measuredTrunkRadius * 1.05f);
        float candidateR = (flatHitDist > 0.10f && flatHitDist < maxAllowedRadius * 1.25f)
            ? Mathf.Lerp(estimatedTrunkRadius, flatHitDist, 0.55f)
            : estimatedTrunkRadius;
        lockedNotchRadius = Mathf.Clamp(candidateR, trunkMinR, trunkMaxR);
    }

    private void ApplyAxeNotchCarve(Vector3 hitPoint, Vector3 hitNormal)
    {
        Vector3 trunkCenterWorld = transform.TransformPoint(cachedTrunkLocalOffset);

        Vector3 outwardDir = new Vector3(hitPoint.x - trunkCenterWorld.x, 0f, hitPoint.z - trunkCenterWorld.z);
        if (outwardDir.sqrMagnitude < 0.0025f)
        {
            outwardDir = new Vector3(hitNormal.x, 0f, hitNormal.z);
        }
        if (outwardDir.sqrMagnitude < 0.0025f)
        {
            outwardDir = lastChopOutwardDir;
        }
        outwardDir.Normalize();
        lastChopOutwardDir = outwardDir;

        float chopProgress = Mathf.Clamp01((float)(maxHealth - Mathf.Max(0, currentHealth)) / Mathf.Max(1, maxHealth));
        float halfH = Mathf.Lerp(0.055f, 0.135f, chopProgress);
        float stepPush = lockedNotchRadius * (0.95f / Mathf.Max(1, maxHealth));
        float minProj = -lockedNotchRadius * 0.25f;

        for (int m = 0; m < carvableMeshes.Count; m++)
        {
            CarvableMeshEntry entry = carvableMeshes[m];
            if (entry == null || entry.filter == null || entry.clonedMesh == null) continue;

            Matrix4x4 l2w = entry.filter.transform.localToWorldMatrix;
            Matrix4x4 w2l = entry.filter.transform.worldToLocalMatrix;
            Vector3[] verts = entry.vertices;
            bool changed = false;

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 wPos = l2w.MultiplyPoint3x4(verts[i]);
                float dy = Mathf.Abs(wPos.y - trunkCenterWorld.y);
                if (dy >= halfH) continue;

                Vector3 radial = new Vector3(wPos.x - trunkCenterWorld.x, 0f, wPos.z - trunkCenterWorld.z);
                float rDist = radial.magnitude;
                if (rDist < 0.03f || rDist > lockedNotchRadius * 1.45f) continue;

                float sideDot = Vector3.Dot(radial / rDist, outwardDir);
                if (sideDot <= -0.15f) continue;

                float vProfile = 1.0f - (dy / halfH);
                float hProfile = Mathf.SmoothStep(-0.15f, 0.65f, sideDot);
                float proj = Vector3.Dot(radial, outwardDir);
                float targetProj = Mathf.Max(minProj, proj - stepPush * vProfile * hProfile);
                float delta = proj - targetProj;

                if (delta > 0.0001f)
                {
                    wPos -= outwardDir * delta;
                    verts[i] = w2l.MultiplyPoint3x4(wPos);
                    changed = true;
                }
            }

            if (changed)
            {
                entry.clonedMesh.vertices = verts;
                entry.clonedMesh.RecalculateNormals();
                entry.clonedMesh.RecalculateBounds();
            }
        }

        UpdateFreshWoodNotchVisual(trunkCenterWorld, outwardDir, chopProgress, halfH);
    }

    private static void EnsureFreshWoodNotchMaterials()
    {
        if (cachedFreshWoodNotchMat != null && cachedInnerCreviceMat != null) return;
        Shader urpLit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard", "Diffuse");
        Texture2D cutTex = IslandAssetRegistry.Load<Texture2D>("Assets/Medieval_house_lite/Textures/wood1/wood1_BaseColor.png");

        if (cachedFreshWoodNotchMat == null)
        {
            Color freshColor = new Color(0.96f, 0.84f, 0.62f);
            cachedFreshWoodNotchMat = new Material(urpLit);
            cachedFreshWoodNotchMat.name = "Tree_FreshWood_NotchMat";
            cachedFreshWoodNotchMat.color = freshColor;
            if (cachedFreshWoodNotchMat.HasProperty("_BaseColor")) cachedFreshWoodNotchMat.SetColor("_BaseColor", freshColor);
            if (cachedFreshWoodNotchMat.HasProperty("_Smoothness")) cachedFreshWoodNotchMat.SetFloat("_Smoothness", 0.16f);
            if (cutTex != null)
            {
                cachedFreshWoodNotchMat.mainTexture = cutTex;
                if (cachedFreshWoodNotchMat.HasProperty("_BaseMap")) cachedFreshWoodNotchMat.SetTexture("_BaseMap", cutTex);
            }
        }

        if (cachedInnerCreviceMat == null)
        {
            Color innerColor = new Color(0.62f, 0.44f, 0.24f);
            cachedInnerCreviceMat = new Material(urpLit);
            cachedInnerCreviceMat.name = "Tree_InnerCrevice_NotchMat";
            cachedInnerCreviceMat.color = innerColor;
            if (cachedInnerCreviceMat.HasProperty("_BaseColor")) cachedInnerCreviceMat.SetColor("_BaseColor", innerColor);
            if (cachedInnerCreviceMat.HasProperty("_Smoothness")) cachedInnerCreviceMat.SetFloat("_Smoothness", 0.10f);
            if (cutTex != null)
            {
                cachedInnerCreviceMat.mainTexture = cutTex;
                if (cachedInnerCreviceMat.HasProperty("_BaseMap")) cachedInnerCreviceMat.SetTexture("_BaseMap", cutTex);
            }
        }
    }

    private void UpdateFreshWoodNotchVisual(Vector3 trunkCenterWorld, Vector3 outwardDir, float chopProgress, float halfH)
    {
        EnsureFreshWoodNotchMaterials();

        if (carvedNotchObj == null)
        {
            carvedNotchObj = new GameObject("Carved_Wood_Notch");
            carvedNotchObj.transform.SetParent(transform, false);
            MeshFilter mf = carvedNotchObj.AddComponent<MeshFilter>();
            MeshRenderer mr = carvedNotchObj.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new Material[] { cachedFreshWoodNotchMat, cachedInnerCreviceMat };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            carvedNotchMesh = new Mesh();
            carvedNotchMesh.name = "Carved_V_Notch_Mesh";
            mf.sharedMesh = carvedNotchMesh;
        }

        Vector3 ws = transform.lossyScale;
        carvedNotchObj.transform.localScale = new Vector3(
            1f / Mathf.Max(0.01f, Mathf.Abs(ws.x)),
            1f / Mathf.Max(0.01f, Mathf.Abs(ws.y)),
            1f / Mathf.Max(0.01f, Mathf.Abs(ws.z))
        );
        carvedNotchObj.transform.localPosition = cachedTrunkLocalOffset;
        carvedNotchObj.transform.localRotation = Quaternion.Inverse(transform.rotation) * Quaternion.LookRotation(outwardDir, Vector3.up);

        RebuildCarvedVNotchMesh(carvedNotchMesh, lockedNotchRadius, halfH, chopProgress);
    }

    private static void RebuildCarvedVNotchMesh(Mesh mesh, float radius, float halfH, float chopProgress)
    {
        const int segs = 10;
        const int rows = 5; // 0: botLip, 1: botGroove, 2: midApex, 3: topGroove, 4: topLip
        int cols = segs + 1;

        Vector3[] verts = new Vector3[cols * rows];
        Vector2[] uvs = new Vector2[verts.Length];

        float arcHalf = Mathf.Lerp(0.34f, 0.72f, chopProgress);
        float cutDepth = radius * Mathf.Lerp(0.22f, 0.68f, chopProgress);

        for (int i = 0; i <= segs; i++)
        {
            float u = i / (float)segs;
            // +arcHalf -> -arcHalf so i increases from viewer-left (+X) to viewer-right (-X)
            float angle = Mathf.Lerp(arcHalf, -arcHalf, u);
            float sinA = Mathf.Sin(angle);
            float cosA = Mathf.Cos(angle);
            float edgeWeight = Mathf.Max(0f, Mathf.Sin(u * Mathf.PI));

            float edgeH = Mathf.Max(0.006f, halfH * Mathf.Pow(edgeWeight, 0.65f));
            float rAtU = radius * Mathf.Lerp(0.96f, 1.04f, Mathf.Pow(edgeWeight, 0.45f));
            float outerZ = cosA * rAtU;
            float outerX = sinA * rAtU;
            float apexZ = Mathf.Max(-radius * 0.15f, outerZ - cutDepth * edgeWeight);
            float apexX = outerX * (1.0f - 0.16f * edgeWeight);

            Vector3 botLip = new Vector3(outerX, -edgeH, outerZ);
            Vector3 topLip = new Vector3(outerX, +edgeH, outerZ);
            Vector3 midApex = new Vector3(apexX, 0f, apexZ);
            Vector3 botGroove = Vector3.Lerp(midApex, botLip, 0.25f);
            Vector3 topGroove = Vector3.Lerp(midApex, topLip, 0.25f);

            int c = i;
            verts[0 * cols + c] = botLip;
            verts[1 * cols + c] = botGroove;
            verts[2 * cols + c] = midApex;
            verts[3 * cols + c] = topGroove;
            verts[4 * cols + c] = topLip;

            uvs[0 * cols + c] = new Vector2(u * 1.5f, 0.0f);
            uvs[1 * cols + c] = new Vector2(u * 1.5f, 0.35f);
            uvs[2 * cols + c] = new Vector2(u * 1.5f, 0.5f);
            uvs[3 * cols + c] = new Vector2(u * 1.5f, 0.65f);
            uvs[4 * cols + c] = new Vector2(u * 1.5f, 1.0f);
        }

        // Submesh 0: outer bright sapwood slopes (row 0-1 and row 3-4)
        // Submesh 1: inner shaded V-groove crevice (row 1-2 and row 2-3)
        int[] outerTris = new int[segs * 2 * 6];
        int[] innerTris = new int[segs * 2 * 6];
        int oi = 0;
        int ii = 0;

        for (int i = 0; i < segs; i++)
        {
            // Band 0 -> 1 (lower slope)
            int r00 = 0 * cols + i;
            int r01 = 1 * cols + i;
            outerTris[oi++] = r00;     outerTris[oi++] = r01;     outerTris[oi++] = r00 + 1;
            outerTris[oi++] = r00 + 1; outerTris[oi++] = r01;     outerTris[oi++] = r01 + 1;

            // Band 3 -> 4 (upper slope)
            int r30 = 3 * cols + i;
            int r31 = 4 * cols + i;
            outerTris[oi++] = r30;     outerTris[oi++] = r31;     outerTris[oi++] = r30 + 1;
            outerTris[oi++] = r30 + 1; outerTris[oi++] = r31;     outerTris[oi++] = r31 + 1;

            // Band 1 -> 2 (lower crevice)
            int r10 = 1 * cols + i;
            int r11 = 2 * cols + i;
            innerTris[ii++] = r10;     innerTris[ii++] = r11;     innerTris[ii++] = r10 + 1;
            innerTris[ii++] = r10 + 1; innerTris[ii++] = r11;     innerTris[ii++] = r11 + 1;

            // Band 2 -> 3 (upper crevice)
            int r20 = 2 * cols + i;
            int r21 = 3 * cols + i;
            innerTris[ii++] = r20;     innerTris[ii++] = r21;     innerTris[ii++] = r20 + 1;
            innerTris[ii++] = r20 + 1; innerTris[ii++] = r21;     innerTris[ii++] = r21 + 1;
        }

        mesh.Clear();
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.subMeshCount = 2;
        mesh.SetTriangles(outerTris, 0);
        mesh.SetTriangles(innerTris, 1);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
    }

    private static void SpawnChopSplinters(Vector3 hitPoint, Vector3 outwardDir)
    {
        if (cachedSplinterMat == null)
        {
            Shader s = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard", "Diffuse");
            cachedSplinterMat = new Material(s);
            cachedSplinterMat.name = "WoodSplinter_SharedMat";
            cachedSplinterMat.color = new Color(0.90f, 0.75f, 0.48f);
            cachedSplinterMat.enableInstancing = true;
        }
        if (cachedSplinterCubeMesh == null)
        {
            GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cachedSplinterCubeMesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(temp);
        }

        int count = Random.Range(5, 8);
        int batchIndex = splinterBatchCursor;
        splinterBatchCursor = (splinterBatchCursor + 1) % SPLINTER_BATCHES;
        PooledSplinter[] batch = splinterPool[batchIndex];
        if (batch == null)
        {
            batch = new PooledSplinter[SPLINTERS_PER_BATCH];
            splinterPool[batchIndex] = batch;
        }

        for (int i = 0; i < count; i++)
        {
            PooledSplinter sp = batch[i];
            if (sp == null || sp.body == null)
            {
                sp = CreatePooledSplinter();
                batch[i] = sp;
            }

            // To'liq reset: joy, aylanish, masshtab:
            sp.transform.SetPositionAndRotation(
                hitPoint + outwardDir * 0.06f + Random.insideUnitSphere * 0.12f,
                Random.rotation);
            sp.transform.localScale = new Vector3(Random.Range(0.02f, 0.045f), Random.Range(0.01f, 0.025f), Random.Range(0.06f, 0.13f));

            Vector3 burst = outwardDir * Random.Range(1.8f, 3.8f) + Vector3.up * Random.Range(1.2f, 2.8f) + Random.insideUnitSphere * 1.4f;
            sp.Launch(burst, Random.insideUnitSphere * 22f, 1.5f);
        }
    }

    private static PooledSplinter CreatePooledSplinter()
    {
        GameObject go = new GameObject("Yog'och_Payraxasi");
        MeshFilter mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = cachedSplinterCubeMesh;
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = cachedSplinterMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        Rigidbody rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.08f;

        PooledSplinter ps = go.AddComponent<PooledSplinter>();
        ps.body = rb;
        go.SetActive(false);
        return ps;
    }

    IEnumerator ShakeTreeRoutine()
    {
        isShaking = true;
        float elapsed = 0f;
        float dur = 0.28f;
        Vector3 rockAxis = Vector3.Cross(Vector3.up, -lastChopOutwardDir);
        if (rockAxis.sqrMagnitude < 0.001f) rockAxis = transform.right;
        rockAxis.Normalize();

        while (elapsed < dur)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / dur;
            float damp = (1f - t);
            float wobble = Mathf.Sin(t * Mathf.PI * 5f) * 2.2f * damp;
            float shakeX = Random.Range(-0.04f, 0.04f) * damp;
            float shakeZ = Random.Range(-0.04f, 0.04f) * damp;
            transform.position = basePosition + new Vector3(shakeX, 0f, shakeZ);
            transform.rotation = Quaternion.AngleAxis(wobble, rockAxis) * leanRotation * baseRotation;
            yield return null;
        }

        transform.position = basePosition;
        transform.rotation = leanRotation * baseRotation;
        isShaking = false;
        shakeCoroutine = null;
    }

    IEnumerator FallAndDropRoutine(Vector3 hitNormal)
    {
        isDestroyed = true;

        // HAQIQIY daraxt yiqilish ovozi (daraxt yo'qolsa ham ovoz kesilib qolmaydi!):
        if (treeFallClip != null)
        {
            PlayDetached3DSound(treeFallClip, basePosition + Vector3.up * 2.0f, 1.0f * IslandDemoMenuManager.SfxVolume, Random.Range(0.92f, 1.06f));
        }

        // Yiqilayotganda o'yinchini itarib yubormasligi uchun colliderlarni o'chiramiz:
        if (treeColliders != null)
        {
            foreach (var c in treeColliders)
            {
                if (c != null) c.enabled = false;
            }
        }

        // Daraxt chopilgan o'yiq tomondan qarama-qarshi yo'nalishga qulashi (Fizikaviy real yiqilish):
        Vector3 fallDir = (lastChopOutwardDir.sqrMagnitude > 0.05f) ? -lastChopOutwardDir : -hitNormal;
        fallDir.y = 0;
        if (fallDir.sqrMagnitude < 0.05f)
        {
            fallDir = transform.forward;
        }
        fallDir.Normalize();

        Terrain activeT = Terrain.activeTerrain;
        float startY = activeT != null ? activeT.SampleHeight(basePosition) + activeT.transform.position.y : basePosition.y;
        Vector3 landProbe = basePosition + fallDir * 6.0f;
        float endY = activeT != null ? activeT.SampleHeight(landProbe) + activeT.transform.position.y : startY;
        float slopeDeg = Mathf.Atan2(endY - startY, 6.0f) * Mathf.Rad2Deg;
        float fallAngle = Mathf.Clamp(88f - slopeDeg, 60f, 108f);

        float cutPivotH = Mathf.Clamp(lockedChopLocalY > 0f ? lockedChopLocalY : 0.65f, 0.55f, 0.95f);
        Vector3 cutPivotWorld = basePosition + Vector3.up * cutPivotH;
        Vector3 startRelPivot = basePosition - cutPivotWorld;

        float elapsed = 0f;
        float fallDur = treeSizeTier == 2 ? 2.05f : (treeSizeTier == 1 ? 1.65f : 1.35f);
        Quaternion startRot = transform.rotation;
        Vector3 fallAxis = Vector3.Cross(Vector3.up, fallDir).normalized;
        Quaternion fullDelta = Quaternion.AngleAxis(fallAngle, fallAxis);
        Quaternion targetRot = fullDelta * baseRotation;

        // Daraxt qulashni boshlagan zahoti o'rnida haqiqiy kesilgan to'nka (stump) qoladi:
        SpawnTreeStump();

        while (elapsed < fallDur)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / fallDur);
            // Gravitatsiya tezlashuvi (kesik joyidan ajralib chiqib to'nka ichiga kirib ketmasdan yiqiladi):
            float ease = t * t * (0.4f + 0.6f * t);
            Quaternion curDelta = Quaternion.Slerp(Quaternion.identity, fullDelta, ease);
            transform.rotation = Quaternion.Slerp(startRot, targetRot, ease);
            transform.position = cutPivotWorld + (curDelta * startRelPivot) + fallDir * (0.24f * ease) + Vector3.down * (0.14f * ease * ease);
            yield return null;
        }

        // Daraxt yerga gursillab tushgan paytdagi HAQIQIY qulash ovozi:
        if (treeCrashClip != null)
        {
            float crashPitch = treeSizeTier == 2 ? Random.Range(0.72f, 0.84f) : Random.Range(0.88f, 1.05f);
            PlayDetached3DSound(treeCrashClip, basePosition + fallDir * 3.0f, 1.0f * IslandDemoMenuManager.SfxVolume, crashPitch);
        }

        // Yerga tushganda yog'och qirindilari va g'o'lalarni yiqilgan tana bo'ylab chiqarish:
        SurvivalAxe.SpawnWoodChips(basePosition + fallDir * 2.8f, Vector3.up);
        SpawnWoodLogs(basePosition, fallDir);
        if (IslandPerformanceOptimizer.Instance != null)
        {
            IslandPerformanceOptimizer.Instance.MarkTreesDirty();
        }

        // Kesilgan daraxtni sahnadan yo'qotish:
        Destroy(gameObject);
    }

    private static Material cachedBarkStumpMat;
    private static Material cachedCutTopMat;
    private static Mesh cachedSingleRootedStumpMesh;
    private static Mesh cachedCutTopDiskMesh;

    /// <summary>
    /// Daraxt kesilganda o'rnida BITTA HAQIQIY TOMIRLI TO'NKA (Single Rooted Tree Stump) qoladi!
    /// (16 ta mayda grid emas — ildizlari yerga yoyilgan haqiqiy po'stloqli bitta to'nka va yangi kesilgan yog'och yuzasi!)
    /// </summary>
    void SpawnTreeStump()
    {
        Vector3 rootPos = transform.position;
        Terrain activeT = Terrain.activeTerrain;
        if (activeT != null)
        {
            rootPos.y = activeT.SampleHeight(rootPos) + activeT.transform.position.y;
        }

        EnsureStumpAssets();

        GameObject stumpRoot = new GameObject("Kesilgan_Daraxt_Tonkasi");
        stumpRoot.transform.position = new Vector3(rootPos.x, rootPos.y - 0.06f, rootPos.z);
        stumpRoot.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        float tierScale = treeSizeTier == 2 ? 1.75f : (treeSizeTier == 1 ? 1.32f : 1.0f);
        float scaleVar = Random.Range(0.88f, 1.16f) * tierScale;
        stumpRoot.transform.localScale = new Vector3(scaleVar, Random.Range(0.85f, 1.15f) * Mathf.Lerp(1f, tierScale, 0.5f), scaleVar);

        // 1. Ildizli va po'stloqli asosiy to'nka tanasi:
        GameObject bodyObj = new GameObject("Stump_Rooted_Bark");
        bodyObj.transform.SetParent(stumpRoot.transform, false);
        MeshFilter mf = bodyObj.AddComponent<MeshFilter>();
        MeshRenderer mr = bodyObj.AddComponent<MeshRenderer>();
        mf.sharedMesh = cachedSingleRootedStumpMesh;
        mr.sharedMaterial = cachedBarkStumpMat;

        // 2. Yuqoridagi yangi kesilgan och-jigarrang yog'och halqali yuzasi (Cut Cross-Section):
        GameObject topObj = new GameObject("Stump_Cut_Top");
        topObj.transform.SetParent(stumpRoot.transform, false);
        topObj.transform.localPosition = new Vector3(0f, 0.62f, 0f);
        MeshFilter tmf = topObj.AddComponent<MeshFilter>();
        MeshRenderer tmr = topObj.AddComponent<MeshRenderer>();
        tmf.sharedMesh = cachedCutTopDiskMesh;
        tmr.sharedMaterial = cachedCutTopMat;

        CapsuleCollider col = stumpRoot.AddComponent<CapsuleCollider>();
        col.radius = 0.34f * Mathf.Clamp(tierScale * 0.78f, 1f, 1.45f);
        col.height = 0.72f;
        col.center = new Vector3(0f, 0.34f, 0f);

        // Suv quyilganda sekin-asta haqiqiy daraxtga aylanib qayta o'sishi uchun:
        WaterableTreeStump growStump = stumpRoot.AddComponent<WaterableTreeStump>();
        growStump.originalTreeName = treeName;
        growStump.originalTreeScale = transform.localScale;
        growStump.sourcePrefabPath = sourcePrefabPath;
    }

    private static void EnsureStumpAssets()
    {
        Shader urpLit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard", "Diffuse");

        if (cachedBarkStumpMat == null)
        {
            cachedBarkStumpMat = new Material(urpLit);
            cachedBarkStumpMat.color = new Color(0.76f, 0.68f, 0.58f);
            cachedBarkStumpMat.SetFloat("_Smoothness", 0.08f);
            Texture2D barkTex = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1.png");
            Texture2D barkNorm = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1_Normal.png");
            if (barkTex != null) { cachedBarkStumpMat.SetTexture("_BaseMap", barkTex); cachedBarkStumpMat.mainTexture = barkTex; }
            if (barkNorm != null) { cachedBarkStumpMat.SetTexture("_BumpMap", barkNorm); cachedBarkStumpMat.EnableKeyword("_NORMALMAP"); }
        }

        if (cachedCutTopMat == null)
        {
            cachedCutTopMat = new Material(urpLit);
            cachedCutTopMat.color = new Color(0.82f, 0.66f, 0.44f);
            cachedCutTopMat.SetFloat("_Smoothness", 0.14f);
            Texture2D cutTex = IslandAssetRegistry.Load<Texture2D>("Assets/Medieval_house_lite/Textures/wood1/wood1_BaseColor.png");
            if (cutTex != null) { cachedCutTopMat.SetTexture("_BaseMap", cutTex); cachedCutTopMat.mainTexture = cutTex; }
        }

        if (cachedSingleRootedStumpMesh == null)
        {
            cachedSingleRootedStumpMesh = BuildSingleRootedStumpMesh(24, 8, 0.34f, 0.62f);
        }

        if (cachedCutTopDiskMesh == null)
        {
            cachedCutTopDiskMesh = BuildCutTopDiskMesh(24, 0.335f);
        }
    }

    private static Mesh BuildSingleRootedStumpMesh(int segRadial, int segHeight, float topRadius, float height)
    {
        Vector3[] verts = new Vector3[(segRadial + 1) * (segHeight + 1)];
        Vector2[] uvs = new Vector2[verts.Length];

        for (int j = 0; j <= segHeight; j++)
        {
            float v = j / (float)segHeight; // 0 = yer/ildizlar, 1 = bolta kesgan yuqori chet
            float y = v * height;
            // Pastda 5 ta yirik ildiz (root buttresses) yerga qarab tabiiy yoyilib chiqadi!
            float rootSpread = Mathf.Pow(1.0f - v, 2.3f);

            for (int i = 0; i <= segRadial; i++)
            {
                float u = i / (float)segRadial;
                float ang = u * Mathf.PI * 2f;

                float rootLobe = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(ang * 5f + 0.4f)), 1.6f) * 0.36f
                               + Mathf.Pow(Mathf.Max(0f, Mathf.Sin(ang * 3f - 0.7f)), 2.0f) * 0.18f;
                float barkBump = Mathf.Sin(ang * 11f + v * 5f) * 0.015f;
                float r = topRadius + rootSpread * (0.14f + rootLobe) + barkBump;

                // Kesilgan yuqori chetda biroz tabiiy qiyalik:
                float slantedY = y + (v > 0.85f ? Mathf.Cos(ang) * 0.035f * ((v - 0.85f) / 0.15f) : 0f);

                int idx = j * (segRadial + 1) + i;
                verts[idx] = new Vector3(Mathf.Cos(ang) * r, slantedY, Mathf.Sin(ang) * r);
                uvs[idx] = new Vector2(u * 2.5f, v * 1.4f);
            }
        }

        int[] tris = new int[segRadial * segHeight * 6];
        int ti = 0;
        for (int j = 0; j < segHeight; j++)
        {
            for (int i = 0; i < segRadial; i++)
            {
                int r1 = j * (segRadial + 1) + i;
                int r2 = (j + 1) * (segRadial + 1) + i;
                tris[ti++] = r1;     tris[ti++] = r2;     tris[ti++] = r1 + 1;
                tris[ti++] = r1 + 1; tris[ti++] = r2;     tris[ti++] = r2 + 1;
            }
        }

        Mesh m = new Mesh();
        m.name = "Single_Rooted_Tree_Stump";
        m.vertices = verts;
        m.uv = uvs;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private static Mesh BuildCutTopDiskMesh(int segRadial, float radius)
    {
        Vector3[] verts = new Vector3[segRadial + 2];
        Vector2[] uvs = new Vector2[verts.Length];
        verts[0] = new Vector3(0f, 0.005f, 0f);
        uvs[0] = new Vector2(0.5f, 0.5f);

        for (int i = 0; i <= segRadial; i++)
        {
            float u = i / (float)segRadial;
            float ang = u * Mathf.PI * 2f;
            float r = radius + Mathf.Sin(ang * 11f + 5f) * 0.014f;
            float y = Mathf.Cos(ang) * 0.035f;
            verts[i + 1] = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
            uvs[i + 1] = new Vector2(0.5f + Mathf.Cos(ang) * 0.5f, 0.5f + Mathf.Sin(ang) * 0.5f);
        }

        int[] tris = new int[segRadial * 3];
        for (int i = 0; i < segRadial; i++)
        {
            tris[i * 3] = 0;
            tris[i * 3 + 1] = i + 2;
            tris[i * 3 + 2] = i + 1;
        }

        Mesh m = new Mesh();
        m.name = "Stump_Cut_Top_Disk";
        m.vertices = verts;
        m.uv = uvs;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private static Material cachedWoodLogMat;

    private static Material GetWoodLogMaterial()
    {
        if (cachedWoodLogMat == null)
        {
            Shader s = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard", "Diffuse");
            cachedWoodLogMat = new Material(s);
            cachedWoodLogMat.name = "WoodLog_BarkMat";
            cachedWoodLogMat.color = new Color(0.55f, 0.38f, 0.22f);
            cachedWoodLogMat.enableInstancing = true;

            Texture2D barkTex = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1.png");
            Texture2D barkNorm = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1_Normal.png");
            if (barkTex != null) cachedWoodLogMat.mainTexture = barkTex;
            if (barkNorm != null) cachedWoodLogMat.SetTexture("_BumpMap", barkNorm);
        }
        return cachedWoodLogMat;
    }

    void SpawnWoodLogs(Vector3 basePos, Vector3 fallDir)
    {
        EnsureStumpAssets();
        Material woodMat = GetWoodLogMaterial();
        Terrain activeT = Terrain.activeTerrain;

        for (int k = ActiveDroppedLogs.Count - 1; k >= 0; k--)
        {
            if (ActiveDroppedLogs[k] == null) ActiveDroppedLogs.RemoveAt(k);
        }

        float logThickness = treeSizeTier == 2 ? 1.36f : (treeSizeTier == 1 ? 1.18f : 1.0f);
        float spacing = 1.35f * logThickness;
        int logWoodAmt = Mathf.Max(1, woodPerLog);
        Vector3 sideAxis = Vector3.Cross(Vector3.up, fallDir).normalized;

        for (int i = 0; i < dropLogCount; i++)
        {
            while (ActiveDroppedLogs.Count >= MAX_DROPPED_LOGS)
            {
                GameObject oldest = ActiveDroppedLogs[0];
                ActiveDroppedLogs.RemoveAt(0);
                if (oldest != null) Destroy(oldest);
            }

            GameObject log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            log.name = $"Yog'och_G'o'la_{i + 1}";

            float alongDist = 1.65f + i * spacing;
            float lateral = Random.Range(-0.42f, 0.42f);
            Vector3 spawnPos = basePos + fallDir * alongDist + sideAxis * lateral;
            float groundY = activeT != null ? activeT.SampleHeight(spawnPos) + activeT.transform.position.y : basePos.y;
            spawnPos.y = groundY + 0.28f * logThickness;

            float baseYaw = Mathf.Atan2(fallDir.x, fallDir.z) * Mathf.Rad2Deg + Random.Range(-14f, 14f);
            log.transform.position = spawnPos;
            log.transform.localScale = new Vector3(0.32f * logThickness, 0.65f * logThickness, 0.32f * logThickness);
            log.transform.rotation = Quaternion.Euler(0f, baseYaw, 0f) * Quaternion.Euler(90f, 0f, 0f);

            log.GetComponent<Renderer>().sharedMaterial = woodMat;

            // G'o'laning ikki uchiga kesilgan och yog'och qopqog'ini qo'shish (real kesilgan g'o'la ko'rinishi):
            if (cachedCutTopDiskMesh != null && cachedCutTopMat != null)
            {
                float capScale = 0.5f / 0.335f;
                GameObject topCap = new GameObject("Log_End_Top");
                topCap.transform.SetParent(log.transform, false);
                topCap.transform.localPosition = new Vector3(0f, 1.005f, 0f);
                topCap.transform.localScale = new Vector3(capScale, 1f, capScale);
                topCap.AddComponent<MeshFilter>().sharedMesh = cachedCutTopDiskMesh;
                topCap.AddComponent<MeshRenderer>().sharedMaterial = cachedCutTopMat;

                GameObject botCap = new GameObject("Log_End_Bottom");
                botCap.transform.SetParent(log.transform, false);
                botCap.transform.localPosition = new Vector3(0f, -1.005f, 0f);
                botCap.transform.localRotation = Quaternion.Euler(180f, 0f, 0f);
                botCap.transform.localScale = new Vector3(capScale, 1f, capScale);
                botCap.AddComponent<MeshFilter>().sharedMesh = cachedCutTopDiskMesh;
                botCap.AddComponent<MeshRenderer>().sharedMaterial = cachedCutTopMat;
            }

            // Tabiiy og'ir g'o'la fizikasi (otilib uchib ketmaydi va qiyalikdan pastga dumalab ketmaydi):
            Rigidbody rb = log.AddComponent<Rigidbody>();
            rb.mass = 5.0f;
            rb.linearDamping = 1.6f;
            rb.angularDamping = 3.4f;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            rb.linearVelocity = Vector3.up * 0.45f + fallDir * 0.35f + new Vector3(Random.Range(-0.25f, 0.25f), 0f, Random.Range(-0.25f, 0.25f));
            rb.angularVelocity = Random.insideUnitSphere * 0.8f;

            // [E] bilan yig'ib olinadigan resurs:
            CollectibleResource res = log.AddComponent<CollectibleResource>();
            res.resourceType = CollectibleResource.ResourceType.Wood;
            res.resourceName = "Yog'och G'o'lasi";
            res.amount = logWoodAmt;

            log.AddComponent<DroppedLogSettler>();
            ActiveDroppedLogs.Add(log);
        }
    }
}

public class DroppedLogSettler : MonoBehaviour
{
    private float age = 0f;
    private bool settled = false;

    void Update()
    {
        age += Time.deltaTime;
        if (!settled && age >= 4.5f)
        {
            settled = true;
            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = true;
                rb.detectCollisions = true;
            }
        }
        if (age >= 300f)
        {
            Destroy(gameObject);
        }
    }
}

/// <summary>
/// Pool'dagi yog'och payraxasi: vaqt tugagach tezligini nolga tushirib SetActive(false) qiladi (Destroy yo'q).
/// </summary>
public class PooledSplinter : MonoBehaviour
{
    public Rigidbody body;
    private float remaining = 0f;

    public void Launch(Vector3 velocity, Vector3 angularVelocity, float lifetime)
    {
        remaining = lifetime;
        enabled = true;
        gameObject.SetActive(true);
        body.isKinematic = false;
        body.linearVelocity = velocity;
        body.angularVelocity = angularVelocity;
        body.WakeUp();
    }

    void Update()
    {
        remaining -= Time.deltaTime;
        if (remaining <= 0f)
        {
            if (body != null)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            gameObject.SetActive(false);
        }
    }
}
