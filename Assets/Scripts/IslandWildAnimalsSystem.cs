using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Orolning nargi tomonida (O'rmon va yaylovlarda) ko'plab Kiyik va Yovvoyi To'ng'iz podalarini yaratadi.
/// Har bir hayvon jonli AI bilan harakatlanadi, o'yinchi yaqinlashganda qochadi va Xaritada jonli ko'rinadi.
/// </summary>
public class IslandWildAnimalsSystem : MonoBehaviour
{
    public static IslandWildAnimalsSystem Instance { get; private set; }

    public static readonly List<Vector3> AllHerdCenters = new List<Vector3>();

    public Vector3 WildlifeZoneCenter { get; private set; } = new Vector3(420f, 8f, 440f);
    public int TotalDeerCount { get; private set; }
    public int TotalBoarCount { get; private set; }
    public bool WildlifeSpawned => spawned;

    private bool spawned = false;
    private float cullTimer = 0.6f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        AllHerdCenters.Clear();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandWildAnimalsSystem");
        obj.AddComponent<IslandWildAnimalsSystem>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        AllHerdCenters.Clear();
    }

    void Update()
    {
        if (IslandDemoMenuManager.IsMenuOpen) return;

        if (!spawned && Terrain.activeTerrain != null)
        {
            spawned = true;
            SpawnFarIslandWildlife(Terrain.activeTerrain);
        }

        // 32 ta hayvon uchun GPU/Animator yukini nolga tushirish (100m dan uzoqdagilarning Animator'i vaqtincha to'xtaydi, lekin pozitsiyasi xaritada jonli yuraveradi):
        cullTimer -= Time.deltaTime;
        if (cullTimer <= 0f)
        {
            cullTimer = 0.8f;
            FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
            if (player == null) return;

            bool onShip = player.isOnShipDeck;
            Vector3 pPos = player.transform.position;
            float animSq = 95f * 95f;

            var animals = IslandWildAnimalAI.AllActiveAnimals;
            for (int i = 0; i < animals.Count; i++)
            {
                IslandWildAnimalAI a = animals[i];
                if (a == null) continue;
                Animator anim = a.GetComponentInChildren<Animator>();
                if (anim == null) continue;
                bool activeAnim = !onShip && a.IsAlive && (a.transform.position - pPos).sqrMagnitude <= animSq;
                if (anim.enabled != activeAnim) anim.enabled = activeAnim;
            }
        }
    }

    private void SpawnFarIslandWildlife(Terrain terrain)
    {
        TerrainData td = terrain.terrainData;
        if (td == null) return;

        Vector3 tPos = terrain.transform.position;
        Vector3 tSize = td.size;
        Vector3 islandCenter = new Vector3(tPos.x + tSize.x * 0.5f, 0f, tPos.z + tSize.z * 0.5f);

        Vector3 campRef = (IslandHermitCamp.Instance != null)
            ? IslandHermitCamp.Instance.transform.position
            : new Vector3(745f, 5f, 985f);

        // Orolning nargi tomonini aniqlash (Oqsoqol lageridan orol markazi orqali qarama-qarshi yarim shar):
        Vector3 farDir = (islandCenter - campRef);
        farDir.y = 0f;
        if (farDir.sqrMagnitude < 1f) farDir = new Vector3(-0.6f, 0f, -0.8f);
        farDir.Normalize();
        Vector3 farRight = new Vector3(-farDir.z, 0f, farDir.x);

        // Quruq, tog' etagi va o'rmonli mos hududlarni qidirish (suvda va tik qoyada chiqmasin):
        AllHerdCenters.Clear();
        List<Vector3> deerHerds = CollectHabitats(terrain, islandCenter, farDir, farRight, campRef, desiredCount: 2, forwardBias: 0.15f, minHeight: 28f);
        List<Vector3> lowlandDeer = CollectHabitats(terrain, islandCenter, farDir, farRight, campRef, desiredCount: 4 - deerHerds.Count, forwardBias: 0.20f, minHeight: 4.5f, existing: deerHerds);
        deerHerds.AddRange(lowlandDeer);
        List<Vector3> boarHerds = CollectHabitats(terrain, islandCenter, farDir, farRight, campRef, desiredCount: 4, forwardBias: -0.05f, minHeight: 4.5f, existing: deerHerds);

        AllHerdCenters.AddRange(deerHerds);
        AllHerdCenters.AddRange(boarHerds);

        if (deerHerds.Count > 0)
        {
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < deerHerds.Count; i++) sum += deerHerds[i];
            WildlifeZoneCenter = sum / deerHerds.Count;
        }

        GameObject deerPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Models/Deer/deer.fbx");
        GameObject boarPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Wild Boar/Prefabs/URP/HD/Wild_Boar.prefab");

        GameObject root = new GameObject("Orol_Yovvoyi_Hayvonlari");

        // 1. KIYIK PODALARI (18 ta kiyik — 4 ta podada):
        int[] deerPerHerd = { 5, 5, 4, 4 };
        for (int h = 0; h < deerHerds.Count; h++)
        {
            int count = deerPerHerd[h % deerPerHerd.Length];
            for (int k = 0; k < count; k++)
            {
                Vector3 pos = OffsetValidGround(terrain, deerHerds[h], 18f);
                GameObject obj = SpawnAnimalObject(deerPrefab, IslandWildAnimalAI.AnimalSpecies.Deer, pos, root.transform, TotalDeerCount + 1);
                if (obj != null)
                {
                    IslandWildAnimalAI ai = obj.GetComponent<IslandWildAnimalAI>();
                    ai.herdId = h + 1;
                    ai.herdHomeCenter = deerHerds[h];
                    ai.herdRoamRadius = 46f;
                    TotalDeerCount++;
                }
            }
        }

        // 2. YOVVOYI TO'NG'IZ GURUHLARI (14 ta to'ng'iz — 4 ta guruhda):
        int[] boarPerHerd = { 4, 4, 3, 3 };
        for (int h = 0; h < boarHerds.Count; h++)
        {
            int count = boarPerHerd[h % boarPerHerd.Length];
            for (int k = 0; k < count; k++)
            {
                Vector3 pos = OffsetValidGround(terrain, boarHerds[h], 15f);
                GameObject obj = SpawnAnimalObject(boarPrefab, IslandWildAnimalAI.AnimalSpecies.WildBoar, pos, root.transform, TotalBoarCount + 1);
                if (obj != null)
                {
                    IslandWildAnimalAI ai = obj.GetComponent<IslandWildAnimalAI>();
                    ai.herdId = 10 + h;
                    ai.herdHomeCenter = boarHerds[h];
                    ai.herdRoamRadius = 38f;
                    TotalBoarCount++;
                }
            }
        }
    }

    private List<Vector3> CollectHabitats(
        Terrain terrain,
        Vector3 center,
        Vector3 farDir,
        Vector3 farRight,
        Vector3 campRef,
        int desiredCount,
        float forwardBias,
        float minHeight = 4.5f,
        List<Vector3> existing = null)
    {
        List<Vector3> found = new List<Vector3>();
        if (desiredCount <= 0) return found;
        TerrainData td = terrain.terrainData;
        Vector3 tPos = terrain.transform.position;
        Vector3 tSize = td.size;
        float span = Mathf.Min(tSize.x, tSize.z) * 0.40f;

        for (int attempt = 0; attempt < 260 && found.Count < desiredCount; attempt++)
        {
            float fwdDist = Random.Range(span * (-0.15f + forwardBias), span * 0.85f);
            float sideDist = Random.Range(-span * 0.82f, span * 0.82f);
            Vector3 cand = center + farDir * fwdDist + farRight * sideDist;

            // Terren chegarasidan kamida 200m ichkarida ushlash (to'g'ri burchak qirg'oqqa chiqmasin):
            if (cand.x < tPos.x + 200f || cand.x > tPos.x + tSize.x - 200f ||
                cand.z < tPos.z + 200f || cand.z > tPos.z + tSize.z - 200f)
                continue;

            // Oqsoqol uyi va boshlang'ich sohil lageridan kamida 220m narida ("orolni nargi tamonida"):
            if (Vector2.Distance(new Vector2(cand.x, cand.z), new Vector2(campRef.x, campRef.z)) < 220f)
                continue;

            float h = terrain.SampleHeight(cand) + tPos.y;
            float activeMinH = (attempt > 180) ? 4.5f : minHeight;
            if (h < activeMinH || h > 125f) continue;

            float nx = (cand.x - tPos.x) / tSize.x;
            float nz = (cand.z - tPos.z) / tSize.z;
            float slope = td.GetSteepness(nx, nz);
            if (slope > 31f) continue;

            // Podalar bir-biriga haddan tashqari yaqin tushmasin:
            bool tooClose = false;
            for (int i = 0; i < found.Count; i++)
            {
                if (Vector2.Distance(new Vector2(found[i].x, found[i].z), new Vector2(cand.x, cand.z)) < 85f)
                {
                    tooClose = true;
                    break;
                }
            }
            if (!tooClose && existing != null)
            {
                for (int i = 0; i < existing.Count; i++)
                {
                    if (Vector2.Distance(new Vector2(existing[i].x, existing[i].z), new Vector2(cand.x, cand.z)) < 75f)
                    {
                        tooClose = true;
                        break;
                    }
                }
            }
            if (tooClose) continue;

            cand.y = h;
            found.Add(cand);
        }

        // Agar relyef juda baland/murakkab bo'lsa, yumshoqroq fallback:
        if (found.Count == 0 && (existing == null || existing.Count == 0))
        {
            Vector3 fb = center + farDir * (span * 0.35f);
            fb.y = terrain.SampleHeight(fb) + tPos.y;
            found.Add(fb);
        }
        return found;
    }

    private Vector3 OffsetValidGround(Terrain terrain, Vector3 center, float radius)
    {
        Vector3 tPos = terrain.transform.position;
        for (int i = 0; i < 10; i++)
        {
            Vector2 rnd = Random.insideUnitCircle * radius;
            Vector3 p = center + new Vector3(rnd.x, 0f, rnd.y);
            float h = terrain.SampleHeight(p) + tPos.y;
            if (h >= 2.5f && h <= 135f)
            {
                p.y = h;
                return p;
            }
        }
        center.y = terrain.SampleHeight(center) + tPos.y;
        return center;
    }

    private GameObject SpawnAnimalObject(GameObject prefab, IslandWildAnimalAI.AnimalSpecies species, Vector3 pos, Transform parent, int idx)
    {
        if (prefab == null) return null;

        GameObject obj = Instantiate(prefab, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), parent);
        obj.name = species == IslandWildAnimalAI.AnimalSpecies.Deer
            ? $"Orol_Kiyigi_{idx}"
            : $"Orol_Tongizi_{idx}";

        float scale = (species == IslandWildAnimalAI.AnimalSpecies.Deer)
            ? Random.Range(0.92f, 1.15f)
            : Random.Range(0.90f, 1.16f);
        obj.transform.localScale *= scale;

        // Harakat va ov urishi uchun yumshoq Capsule/Box Collider:
        if (obj.GetComponentInChildren<Collider>() == null)
        {
            BoxCollider box = obj.AddComponent<BoxCollider>();
            box.center = species == IslandWildAnimalAI.AnimalSpecies.Deer
                ? new Vector3(0f, 0.92f, 0f)
                : new Vector3(0f, 0.56f, 0f);
            box.size = species == IslandWildAnimalAI.AnimalSpecies.Deer
                ? new Vector3(0.95f, 1.65f, 2.05f)
                : new Vector3(0.88f, 1.05f, 1.65f);
        }

        // Eski RigidBody bo'lsa kinematic qilib qo'yamiz, shunda hayvon ag'anab uchib ketmaydi:
        Rigidbody[] rbs = obj.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < rbs.Length; i++)
        {
            if (rbs[i] != null)
            {
                rbs[i].isKinematic = true;
                rbs[i].useGravity = false;
            }
        }

        IslandWildAnimalAI ai = obj.AddComponent<IslandWildAnimalAI>();
        ai.species = species;
        return obj;
    }
}
