using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Orol bo'ylab Yig'iladigan Toshlar Tizimi (Island Stone Distribution System).
/// - Toshlar orolning barcha hududlariga (sohil qumlari, o'rmon yo'llari, daryo bo'ylari, tog' va qoyalar etagiga)
///   tabiiy ravishda sochildi.
/// - O'yinchi istalgan tosh yoniga kelib [E] tugmasi bilan terib olishi mumkin (+1 Tosh).
/// - Terilgan toshlar orqali Gulxan qurish, olov yoqish, tosh bolta va qurilish poydevorlari yasash mumkin.
/// </summary>
public class IslandStoneDistributionSystem : MonoBehaviour
{
    public static IslandStoneDistributionSystem Instance { get; private set; }

    private const int TOTAL_ISLAND_STONES = 75;
    private static readonly List<GameObject> activeStones = new List<GameObject>();
    private static Material s_stoneFallbackMat;
    private bool stonesDistributed = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject go = new GameObject("Orol_Toshlar_Tizimi");
        go.AddComponent<IslandStoneDistributionSystem>();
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

    void Update()
    {
        if (!stonesDistributed && !IslandDemoMenuManager.IsMenuOpen)
        {
            stonesDistributed = true;
            DistributeStonesAcrossIsland();
        }
    }

    public static void EnsureDistributedNow()
    {
        if (Instance != null && !Instance.stonesDistributed)
        {
            Instance.stonesDistributed = true;
            DistributeStonesAcrossIsland();
        }
    }

    public static void DistributeStonesAcrossIsland()
    {
        Terrain terrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (terrain == null) return;

        // Sohilda bir joyga yig'ilib qolgan eski qator toshlarni tozalash:
        CleanOldClumpedStones();

        // Agar orolda toshlar yetarli bo'lsa, qayta yaratmaymiz:
        int currentCount = 0;
        CollectibleResource[] existingRes = FindObjectsByType<CollectibleResource>(FindObjectsInactive.Exclude);
        for (int i = 0; i < existingRes.Length; i++)
        {
            if (existingRes[i] != null && existingRes[i].resourceType == CollectibleResource.ResourceType.Stone)
            {
                currentCount++;
            }
        }

        if (currentCount >= 40) return;

        GameObject rockPrefab = IslandAssetRegistry.Load<GameObject>("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Rock_1.prefab")
                             ?? IslandAssetRegistry.Load<GameObject>("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Rock_2.prefab");

        if (s_stoneFallbackMat == null)
        {
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");
            s_stoneFallbackMat = new Material(litShader);
            s_stoneFallbackMat.color = new Color(0.48f, 0.47f, 0.44f);
            s_stoneFallbackMat.SetFloat("_Smoothness", 0.15f);
            s_stoneFallbackMat.enableInstancing = true;
        }
        Material stoneMat = s_stoneFallbackMat;

        Transform stoneParent = new GameObject("Orol_Yoyilgan_Toshlari").transform;

        // Orolning 4 ta tabiiy xududi koordinata chegaralari:
        // 1. Tog' va Qoyalar etagi (Mountain foothills & rocky slopes):
        SpawnZoneStones(terrain, stoneParent, rockPrefab, stoneMat, 22, 660f, 940f, 820f, 1060f, 5.0f, 38.0f);

        // 2. O'rmon ichi, yo'lkalar va daraxtzorlar (Forest clearings & trails):
        SpawnZoneStones(terrain, stoneParent, rockPrefab, stoneMat, 24, 710f, 890f, 1040f, 1260f, 3.5f, 22.0f);

        // 3. Daryo bo'ylari va suv kechuvlari (Riverbanks & streams):
        SpawnZoneStones(terrain, stoneParent, rockPrefab, stoneMat, 15, 750f, 860f, 960f, 1180f, 2.0f, 14.0f);

        // 4. Sohil qumlari va qirg'oq toshlari (Sandy shores & pebble beaches):
        SpawnZoneStones(terrain, stoneParent, rockPrefab, stoneMat, 14, 690f, 920f, 1160f, 1340f, 0.45f, 3.8f);

        Debug.Log($"[IslandStoneDistributionSystem] Orol bo'ylab {activeStones.Count} ta yig'iladigan tosh tabiiy sochildi.");
    }

    private static void CleanOldClumpedStones()
    {
        // Kema sohilidagi eski tor qatorga terilgan toshlarni tozalash:
        CollectibleResource[] all = FindObjectsByType<CollectibleResource>(FindObjectsInactive.Exclude);
        foreach (var r in all)
        {
            if (r == null || r.resourceType != CollectibleResource.ResourceType.Stone) continue;
            // Agar sohil boshlanish nuqtasida (<2m) juda zich to'planib qolgan bo'lsa:
            if (r.name.StartsWith("Orol_Toshi_") && r.transform.position.z > 1030f && r.transform.position.z < 1055f && r.transform.position.x > 760f && r.transform.position.x < 780f)
            {
                Destroy(r.gameObject);
            }
        }
    }

    private static void SpawnZoneStones(Terrain t, Transform parent, GameObject prefab, Material fallbackMat, int count, float minX, float maxX, float minZ, float maxZ, float minY, float maxY)
    {
        int spawned = 0;
        int attempts = 0;
        while (spawned < count && attempts++ < count * 8)
        {
            float rx = Random.Range(minX, maxX);
            float rz = Random.Range(minZ, maxZ);
            float ry = t.SampleHeight(new Vector3(rx, 0f, rz)) + t.transform.position.y;

            if (ry < minY || ry > maxY) continue;

            // Qora dengiz tubiga (0 dan pastga) tushmasligi kerak:
            if (ry < 0.35f) continue;

            Vector3 pos = new Vector3(rx, ry + 0.08f, rz);

            GameObject stoneObj;
            if (prefab != null)
            {
                stoneObj = Instantiate(prefab, pos, Quaternion.Euler(Random.Range(-15f, 15f), Random.Range(0f, 360f), Random.Range(-15f, 15f)), parent);
                stoneObj.transform.localScale = Vector3.one * Random.Range(0.25f, 0.42f);
            }
            else
            {
                stoneObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                stoneObj.transform.SetParent(parent);
                stoneObj.transform.position = pos;
                stoneObj.transform.rotation = Quaternion.Euler(Random.Range(-20f, 20f), Random.Range(0f, 360f), Random.Range(-20f, 20f));
                stoneObj.transform.localScale = new Vector3(Random.Range(0.35f, 0.55f), Random.Range(0.20f, 0.35f), Random.Range(0.35f, 0.55f));
                stoneObj.GetComponent<Renderer>().sharedMaterial = fallbackMat;
            }

            stoneObj.name = $"Tosh_Tabiiy_{activeStones.Count + 1}";

            // Kollayder:
            Collider col = stoneObj.GetComponent<Collider>();
            if (col == null)
            {
                SphereCollider sc = stoneObj.AddComponent<SphereCollider>();
                sc.radius = 0.45f;
            }

            // Resurs komponenti:
            CollectibleResource res = stoneObj.GetComponent<CollectibleResource>();
            if (res == null) res = stoneObj.AddComponent<CollectibleResource>();
            res.resourceType = CollectibleResource.ResourceType.Stone;
            res.resourceName = "Tosh";
            res.amount = 1;

            activeStones.Add(stoneObj);
            spawned++;
        }
    }
}
