using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Orol Ichidagi Qariya Yashovchi va Uning Logeri (Island Hermit & Camp System).
/// - Orolning sokin ichki vodiysida yashovchi Oqsoqol (Hermit) va uning sodiq iti (Dog).
/// - Qorong'u tushganda lagerni himoyalovchi gulxan avtomatik ravishda charog'on alanga oladi.
/// - O'yinchi yaqinlashganda qariya bilan o'zbek tilida suhbatlashish [E], orol sirlari va omon qolish bo'yicha maslahatlar olish.
/// - Tashqi modellar yuklanganda (masalan Asset Store yoki Mixamo'dan) 'customHermitPrefab' va 'customDogPrefab' ga sudrab tashlash kifoya.
/// </summary>
public class IslandHermitCamp : MonoBehaviour
{
    public static IslandHermitCamp Instance { get; private set; }

    [Header("Maxsus 3D Modellar (Asset Store yoki Mixamo'dan)")]
    public GameObject customHermitPrefab;
    public GameObject customDogPrefab;
    public GameObject customHousePrefab;

    [Header("Lager Ob'ektlari")]
    public GameObject hermitObject;
    public HermitCompanionDog dogComponent;
    public Campfire campCampfire;
    public Transform houseTransform { get; private set; }

    [Header("Suhbat va Holat")]
    public float interactionDistance = 3.5f;
    private int dialogueIndex = 0;
    private bool hasGivenStarterSupplies = false;

    private Animator hermitAnimator;
    private Transform hermitTransform;
    private Vector3 dayHermitPos;
    private Vector3 nightHermitPos;

    // SRP Batcher va xotira uchun umumiy keshlangan materiallar (har safar .material klonlanmaydi):
    private static Material s_campWoodMat;
    private static Material s_campThatchMat;
    private static Material s_realBarkBenchMat;
    private static Material s_realStumpMat;
    private static Material s_realAxeMat;
    private static Material s_hermitMat;
    private static Material s_whiteBeardMat;
    private static Material s_woodStaffMat;
    private static Material s_cloakMat;
    private static Material s_furTrimMat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticMaterials()
    {
        s_campWoodMat = null;
        s_campThatchMat = null;
        s_realBarkBenchMat = null;
        s_realStumpMat = null;
        s_realAxeMat = null;
        s_hermitMat = null;
        s_whiteBeardMat = null;
        s_woodStaffMat = null;
        s_cloakMat = null;
        s_furTrimMat = null;
    }

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        if (customHermitPrefab == null)
        {
            customHermitPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Models/Ch39_Hermit.fbx");
            if (customHermitPrefab == null)
            {
                customHermitPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Survivalist/Prefab/URP.prefab");
            }
        }
        if (customDogPrefab == null)
        {
            customDogPrefab = IslandAssetRegistry.Load<GameObject>("Assets/RSG_DogsPack/HDRP/Prefabs/P_GermanShepherd.prefab");
        }
        if (customHousePrefab == null)
        {
            customHousePrefab = IslandAssetRegistry.Load<GameObject>("Assets/Medieval_house_lite/Prefabs/medieval_house_lite_v2.prefab");
            if (customHousePrefab == null)
            {
                customHousePrefab = IslandAssetRegistry.Load<GameObject>("Assets/Models/FantasyHouse/model/LOD0_fantasy_house.fbx");
            }
        }
        try { BuildCampEnvironment(); } catch (System.Exception ex) { Debug.LogError($"[HermitCamp] Error in BuildCampEnvironment: {ex}"); }
        try { SetupHermitCharacter(); } catch (System.Exception ex) { Debug.LogError($"[HermitCamp] Error in SetupHermitCharacter: {ex}"); }
        try { SetupDogCompanion(); } catch (System.Exception ex) { Debug.LogError($"[HermitCamp] Error in SetupDogCompanion: {ex}"); }
    }

    /// <summary>
    /// Qariyaning mustahkam o'rta asr qasri (uy), o'rindiq, toshli gulxan va zaxira qutilarini qurish:
    /// </summary>
    void BuildCampEnvironment()
    {
        Shader s = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard", "Diffuse");

        if (s_campWoodMat == null)
        {
            s_campWoodMat = new Material(s);
            s_campWoodMat.color = new Color(0.44f, 0.28f, 0.15f);
            s_campWoodMat.SetFloat("_Smoothness", 0.15f);
            s_campWoodMat.enableInstancing = true;
        }
        Material woodMat = s_campWoodMat;

        if (s_campThatchMat == null)
        {
            s_campThatchMat = new Material(s);
            s_campThatchMat.color = new Color(0.68f, 0.55f, 0.32f);
            s_campThatchMat.enableInstancing = true;
        }
        Material thatchMat = s_campThatchMat;

        // Eski yoki vaqtinchalik uylarni tozalash:
        Transform oldFantasy = transform.Find("Hermit_Custom_FantasyHouse");
        if (oldFantasy != null) Destroy(oldFantasy.gameObject);
        Transform oldMed = transform.Find("Hermit_Medieval_House");
        if (oldMed != null) Destroy(oldMed.gameObject);
        Transform oldShelter = transform.Find("Hermit_Shelter");
        if (oldShelter != null) Destroy(oldShelter.gameObject);

        // 1. Oqsoqolning Katta va Mustahkam Uyi (Medieval Manor House):
        if (customHousePrefab != null)
        {
            GameObject house = Instantiate(customHousePrefab, transform);
            house.name = "Hermit_Medieval_House";
            houseTransform = house.transform;

            // Haqiqiy keng, baland va shinam qasr o'lchami:
            float houseScale = 1.55f;
            house.transform.localScale = Vector3.one * houseScale;
            house.transform.localPosition = new Vector3(-6.5f, 0.0f, 3.5f);
            house.transform.localRotation = Quaternion.Euler(0f, 135f, 0f);

            // Barcha materiallarni URP Lit ga to'g'rilash (Pushti/xato shaderlarni oldini olish):
            IslandUiShared.FixMaterialsToURP(house);

            // Eshikni (wall_wood_door1) xona ichiga 95 gradus chiroyli ochib qo'yish va to'siqsiz kirishni ta'minlash:
            foreach (var tr in house.GetComponentsInChildren<Transform>(true))
            {
                if (tr.name.Contains("wall_wood_door1") || tr.name.ToLower().Contains("door1"))
                {
                    tr.localRotation = Quaternion.Euler(0f, 95f, 0f);
                    Collider dc = tr.GetComponent<Collider>();
                    if (dc != null) Destroy(dc);
                    break;
                }
            }

            // Zinapoya (steps2) ustiga CharacterController tiqilmasdan ravon chiqishi uchun silliq ko'rinmas rampa:
            GameObject rampObj = new GameObject("Entrance_Smooth_Ramp");
            rampObj.transform.SetParent(house.transform, false);
            rampObj.transform.localPosition = new Vector3(-2.63f, 0.18f, 2.70f);
            rampObj.transform.localRotation = Quaternion.Euler(18f, 0f, 0f);
            BoxCollider rampCol = rampObj.AddComponent<BoxCollider>();
            rampCol.size = new Vector3(2.2f, 0.08f, 1.8f);

            // === UY ICHIDAGI SHINAM VA XAVFSIZ JIXOZLAR (Cozy Safe Sanctuary) ===
            BuildHouseInterior(house);
        }
        else
        {
            // 1. Yog'och Chayla (Lean-To Shelter - fallback):
            GameObject shelterRoot = new GameObject("Hermit_Shelter");
            shelterRoot.transform.SetParent(transform, false);
            shelterRoot.transform.localPosition = new Vector3(-2.8f, 0f, 1.8f);
            shelterRoot.transform.localRotation = Quaternion.Euler(0f, 35f, 0f);

            CreatePillar(shelterRoot.transform, new Vector3(-1.4f, 1.3f, -1.2f), woodMat);
            CreatePillar(shelterRoot.transform, new Vector3(1.4f, 1.3f, -1.2f), woodMat);
            CreatePillar(shelterRoot.transform, new Vector3(-1.4f, 0.8f, 1.2f), woodMat);
            CreatePillar(shelterRoot.transform, new Vector3(1.4f, 0.8f, 1.2f), woodMat);

            GameObject roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
            roof.name = "Shelter_Roof";
            roof.transform.SetParent(shelterRoot.transform, false);
            roof.transform.localPosition = new Vector3(0f, 2.2f, 0.1f);
            roof.transform.localRotation = Quaternion.Euler(22f, 0f, 0f);
            roof.transform.localScale = new Vector3(3.4f, 0.12f, 3.2f);
            roof.GetComponent<Renderer>().sharedMaterial = thatchMat;

            GameObject bed = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bed.name = "Straw_Bed";
            bed.transform.SetParent(shelterRoot.transform, false);
            bed.transform.localPosition = new Vector3(0f, 0.18f, 0.3f);
            bed.transform.localScale = new Vector3(1.6f, 0.30f, 2.2f);
            bed.GetComponent<Renderer>().sharedMaterial = thatchMat;

            IslandCargoStorage.EnsureHermitHouseGrandStorageChest(shelterRoot.transform, 0.0f, IslandUiShared.FixMaterialsToURP);
        }

        // 2. Katta Toshli Gulxan (Hermit's Main Campfire - uydan xavfsiz va qulay masofada ochiq maydonda):
        GameObject fireObj = new GameObject("Hermit_Campfire");
        fireObj.transform.SetParent(transform, false);
        fireObj.transform.localPosition = new Vector3(3.2f, 0.05f, -1.5f);
        campCampfire = fireObj.AddComponent<Campfire>();
        campCampfire.warmthRadius = 7.5f;
        campCampfire.healRatePerSecond = 4.0f;
        campCampfire.remainingFuel = 99999f; // Qariya gulxani hech qachon tugamaydi

        // 3. Haqiqiy po'stloq teksturali yog'och o'rindiq (Log Bench):
        if (s_realBarkBenchMat == null || s_realBarkBenchMat.shader == null)
        {
            s_realBarkBenchMat = new Material(s);
            s_realBarkBenchMat.color = Color.white;
            if (s_realBarkBenchMat.HasProperty("_BaseColor")) s_realBarkBenchMat.SetColor("_BaseColor", new Color(0.88f, 0.80f, 0.72f));
            Texture2D benchBark = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1.png");
            Texture2D benchNorm = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1_Normal.png");
            if (benchBark != null)
            {
                s_realBarkBenchMat.mainTexture = benchBark;
                if (s_realBarkBenchMat.HasProperty("_BaseMap")) s_realBarkBenchMat.SetTexture("_BaseMap", benchBark);
            }
            if (benchNorm != null)
            {
                if (s_realBarkBenchMat.HasProperty("_BumpMap")) s_realBarkBenchMat.SetTexture("_BumpMap", benchNorm);
                if (s_realBarkBenchMat.HasProperty("_BumpScale")) s_realBarkBenchMat.SetFloat("_BumpScale", 0.7f);
                s_realBarkBenchMat.EnableKeyword("_NORMALMAP");
            }
            s_realBarkBenchMat.SetFloat("_Smoothness", 0.16f);
            s_realBarkBenchMat.enableInstancing = true;
        }
        Material realBarkBenchMat = s_realBarkBenchMat;

        GameObject bench = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        bench.name = "Log_Bench";
        bench.transform.SetParent(transform, false);
        Terrain campTerrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        Vector3 benchWorld = transform.TransformPoint(new Vector3(3.0f, 0f, -3.55f));
        float benchGroundY = campTerrain != null ? (campTerrain.SampleHeight(benchWorld) + campTerrain.transform.position.y) : benchWorld.y;
        bench.transform.position = new Vector3(benchWorld.x, benchGroundY + 0.19f, benchWorld.z);
        bench.transform.rotation = transform.rotation * Quaternion.Euler(0f, 0f, 90f);
        bench.transform.localScale = new Vector3(0.42f, 1.15f, 0.42f);
        bench.GetComponent<Renderer>().sharedMaterial = realBarkBenchMat;

        // 4. Haqiqiy Yog'och To'nka va Sanchilgan Omon Qolish Boltasi (Chopping Block & Embedded Survival Axe):
        SpawnHermitChoppingStumpWithAxe(realBarkBenchMat);
    }

    /// <summary>
    /// Yangi o'yin boshlanganda yoki saqlash yuklanganda o'yinchida bolta bo'lmasa, kundadagi boltani tiklash:
    /// </summary>
    public void EnsureChoppingStumpAxe()
    {
        if (FirstPersonPlayerController.Instance != null && FirstPersonPlayerController.Instance.hasAxe)
        {
            OnAxePickedUp();
            return;
        }

        Transform stump = transform.Find("Hermit_Chopping_Stump");
        if (stump != null)
        {
            SurvivalAxe existing = stump.GetComponentInChildren<SurvivalAxe>(true);
            if (existing != null)
            {
                existing.gameObject.SetActive(true);
                return;
            }
        }

        SpawnHermitChoppingStumpWithAxe(s_realBarkBenchMat);
    }

    /// <summary>
    /// Orol Oqsoqoli gulxani va yog'och o'rindiq (Log Bench) oldida sanchilgan omon qolish boltasi:
    /// O'yinchi uzoqdan ham yaqqol ko'radigan qilib haqiqiy daraxt to'nkasiga sanchilgan.
    /// </summary>
    void SpawnHermitChoppingStumpWithAxe(Material fallbackWoodMat)
    {
        // O'yinchi boltani allaqachon olgan bo'lsa (hatto boshqa slotni ushlab turganda ham) qayta yaratmaymiz:
        if (FirstPersonPlayerController.Instance != null && FirstPersonPlayerController.Instance.hasAxe) return;

        Transform oldStump = transform.Find("Hermit_Chopping_Stump");
        if (oldStump != null) Destroy(oldStump.gameObject);
        Transform oldLogAxe = transform.Find("Hermit_Log_Axe");
        if (oldLogAxe != null) Destroy(oldLogAxe.gameObject);
        Transform oldCampAxe = transform.Find("Omon_Qolish_Boltasi");
        if (oldCampAxe != null) Destroy(oldCampAxe.gameObject);

        // Lagerda faqat BITTA yagona haqiqiy Omon Qolish Boltasi bo'ladi — gulxan va o'rindiqdan ajratilgan to'nka ustida:
        SpawnChoppingStumpWithAxe(transform, new Vector3(4.65f, 0f, -2.05f), fallbackWoodMat);
    }

    /// <summary>
    /// Gulxan va uy oralig'ida aniq ko'rinadigan haqiqiy 3D o'tin yorish to'nkasi va unga sanchilgan bolta:
    /// </summary>
    GameObject SpawnChoppingStumpWithAxe(Transform campParent, Vector3 localPos, Material woodMat)
    {
        Terrain t = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        Vector3 worldAnchor = campParent.TransformPoint(localPos);
        if (t != null)
        {
            worldAnchor.y = t.SampleHeight(worldAnchor) + t.transform.position.y;
            localPos = campParent.InverseTransformPoint(worldAnchor);
        }

        // 1. Haqiqiy Michal Sekela (axes.prefab) to'nka + sanchilgan bolta modeli:
        GameObject axePrefab = IslandAssetRegistry.Load<GameObject>("Assets/Michal Sekela/Axes prop/Prefabs/axes.prefab")
                            ?? IslandAssetRegistry.Load<GameObject>("Assets/Michal Sekela/Axes prop/Models/axes.FBX");
        if (axePrefab != null)
        {
            GameObject stumpRoot = Instantiate(axePrefab, campParent);
            stumpRoot.name = "Hermit_Chopping_Stump";
            stumpRoot.transform.position = worldAnchor;
            stumpRoot.transform.rotation = campParent.rotation * Quaternion.Euler(0f, 35f, 0f);
            stumpRoot.transform.localScale = Vector3.one;

            foreach (var cam in stumpRoot.GetComponentsInChildren<Camera>(true)) Destroy(cam.gameObject);
            foreach (var lgt in stumpRoot.GetComponentsInChildren<Light>(true)) Destroy(lgt.gameObject);
            foreach (var col in stumpRoot.GetComponentsInChildren<Collider>(true)) Destroy(col);

            Shader lit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard", "Diffuse");
            Transform woodLow = FindChildRecursive(stumpRoot.transform, "Wood_low") ?? FindChildRecursive(stumpRoot.transform, "Wood");
            Transform axesLow = FindChildRecursive(stumpRoot.transform, "Axes_low") ?? FindChildRecursive(stumpRoot.transform, "Axes");

            if (woodLow != null)
            {
                if (s_realStumpMat == null || s_realStumpMat.shader == null)
                {
                    Texture2D woodTex = IslandAssetRegistry.Load<Texture2D>("Assets/Michal Sekela/Axes prop/Textures/wood_Color.png");
                    Texture2D woodBump = IslandAssetRegistry.Load<Texture2D>("Assets/Michal Sekela/Axes prop/Textures/wood_Bump.png");
                    s_realStumpMat = new Material(lit);
                    s_realStumpMat.name = "Hermit_Real_Stump_URP";
                    s_realStumpMat.color = Color.white;
                    if (s_realStumpMat.HasProperty("_BaseColor")) s_realStumpMat.SetColor("_BaseColor", Color.white);
                    if (woodTex != null)
                    {
                        s_realStumpMat.mainTexture = woodTex;
                        if (s_realStumpMat.HasProperty("_BaseMap")) s_realStumpMat.SetTexture("_BaseMap", woodTex);
                    }
                    if (woodBump != null)
                    {
                        if (s_realStumpMat.HasProperty("_BumpMap")) s_realStumpMat.SetTexture("_BumpMap", woodBump);
                        if (s_realStumpMat.HasProperty("_BumpScale")) s_realStumpMat.SetFloat("_BumpScale", 0.75f);
                        s_realStumpMat.EnableKeyword("_NORMALMAP");
                    }
                    if (s_realStumpMat.HasProperty("_Smoothness")) s_realStumpMat.SetFloat("_Smoothness", 0.24f);
                    s_realStumpMat.enableInstancing = true;
                }
                Material realStumpMat = s_realStumpMat;

                foreach (var r in woodLow.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null) continue;
                    Material[] ms = r.sharedMaterials;
                    if (ms == null || ms.Length == 0) r.sharedMaterial = realStumpMat;
                    else
                    {
                        for (int m = 0; m < ms.Length; m++) ms[m] = realStumpMat;
                        r.sharedMaterials = ms;
                    }
                    if (r.GetComponent<Collider>() == null) r.gameObject.AddComponent<CapsuleCollider>();
                }
            }

            if (axesLow != null)
            {
                axesLow.gameObject.SetActive(true);
                if (s_realAxeMat == null || s_realAxeMat.shader == null)
                {
                    Texture2D axeTex = IslandAssetRegistry.Load<Texture2D>("Assets/Michal Sekela/Axes prop/Textures/axes_Color.png");
                    Texture2D axeBump = IslandAssetRegistry.Load<Texture2D>("Assets/Michal Sekela/Axes prop/Textures/axes_bump.png");
                    s_realAxeMat = new Material(lit);
                    s_realAxeMat.name = "Hermit_Embedded_Axe_URP";
                    s_realAxeMat.color = Color.white;
                    if (s_realAxeMat.HasProperty("_BaseColor")) s_realAxeMat.SetColor("_BaseColor", Color.white);
                    if (axeTex != null)
                    {
                        s_realAxeMat.mainTexture = axeTex;
                        if (s_realAxeMat.HasProperty("_BaseMap")) s_realAxeMat.SetTexture("_BaseMap", axeTex);
                    }
                    if (axeBump != null)
                    {
                        if (s_realAxeMat.HasProperty("_BumpMap")) s_realAxeMat.SetTexture("_BumpMap", axeBump);
                        if (s_realAxeMat.HasProperty("_BumpScale")) s_realAxeMat.SetFloat("_BumpScale", 0.65f);
                        s_realAxeMat.EnableKeyword("_NORMALMAP");
                    }
                    if (s_realAxeMat.HasProperty("_Metallic")) s_realAxeMat.SetFloat("_Metallic", 0.30f);
                    if (s_realAxeMat.HasProperty("_Smoothness")) s_realAxeMat.SetFloat("_Smoothness", 0.48f);
                    s_realAxeMat.enableInstancing = true;
                }
                Material realAxeMat = s_realAxeMat;

                foreach (var r in axesLow.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null) continue;
                    r.enabled = true;
                    Material[] ms = r.sharedMaterials;
                    if (ms == null || ms.Length == 0) r.sharedMaterial = realAxeMat;
                    else
                    {
                        for (int m = 0; m < ms.Length; m++) ms[m] = realAxeMat;
                        r.sharedMaterials = ms;
                    }
                    if (r.GetComponent<Collider>() == null) r.gameObject.AddComponent<BoxCollider>();
                }

                SurvivalAxe sa = axesLow.GetComponent<SurvivalAxe>();
                if (sa == null) sa = axesLow.gameObject.AddComponent<SurvivalAxe>();
                sa.axeName = "Omon Qolish Boltasi";
            }

            if (woodLow != null)
            {
                Bounds localWb = ComputeMeshBounds(stumpRoot.transform, woodLow);
                if (localWb.size.y > 0.0001f)
                {
                    float sFactor = Mathf.Clamp(0.58f / localWb.size.y, 0.0005f, 20f);
                    stumpRoot.transform.localScale = Vector3.one * sFactor;
                }
                Bounds worldWb = ComputeWorldMeshBounds(woodLow);
                stumpRoot.transform.position += new Vector3(
                    worldAnchor.x - worldWb.center.x,
                    (worldAnchor.y - 0.02f) - worldWb.min.y,
                    worldAnchor.z - worldWb.center.z);
            }

            if (axesLow != null)
            {
                Bounds axeWb = ComputeWorldMeshBounds(axesLow);
                Vector3 axeFocus = axeWb.size.sqrMagnitude > 0.0001f ? axeWb.center + Vector3.up * 0.16f : axesLow.position + Vector3.up * 0.20f;

                GameObject glow = new GameObject("Axe_Glow");
                glow.transform.SetParent(stumpRoot.transform, true);
                glow.transform.position = axeFocus;
                Light l = glow.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1.0f, 0.85f, 0.45f);
                l.range = 3.2f;
                l.intensity = 1.15f;
                l.shadows = LightShadows.None;
            }

            else
            {
                GameObject axeFallback = SurvivalAxe.CreateSurvivalAxeObject();
                if (axeFallback != null)
                {
                    axeFallback.name = "Omon_Qolish_Boltasi";
                    axeFallback.transform.SetParent(stumpRoot.transform, true);
                    axeFallback.transform.position = new Vector3(worldAnchor.x, worldAnchor.y + 0.80f, worldAnchor.z);
                    axeFallback.transform.rotation = campParent.rotation * Quaternion.Euler(120f, 30f, 0f);
                    axeFallback.transform.localScale = Vector3.one * 1.05f;
                    IslandUiShared.FixMaterialsToURP(axeFallback);
                }
            }

            return stumpRoot;
        }

        // Zaxira Kunda (agar axes.prefab topilmasa):
        GameObject fallbackStump = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        fallbackStump.name = "Hermit_Chopping_Stump";
        fallbackStump.transform.SetParent(campParent, false);
        fallbackStump.transform.localPosition = new Vector3(localPos.x, localPos.y + 0.30f, localPos.z);
        fallbackStump.transform.localScale = new Vector3(0.68f, 0.30f, 0.68f);
        if (woodMat != null) fallbackStump.GetComponent<Renderer>().sharedMaterial = woodMat;
        IslandUiShared.FixMaterialsToURP(fallbackStump);

        GameObject axeOnStump = SurvivalAxe.CreateSurvivalAxeObject();
        if (axeOnStump != null)
        {
            axeOnStump.name = "Omon_Qolish_Boltasi";
            axeOnStump.transform.SetParent(fallbackStump.transform, true);
            axeOnStump.transform.position = campParent.TransformPoint(new Vector3(localPos.x, localPos.y + 0.84f, localPos.z));
            axeOnStump.transform.rotation = campParent.rotation * Quaternion.Euler(120f, 30f, 0f);
            axeOnStump.transform.localScale = Vector3.one * 1.05f;
            IslandUiShared.FixMaterialsToURP(axeOnStump);
        }

        return fallbackStump;
    }

    private static Bounds ComputeMeshBounds(Transform spaceRoot, Transform target)
    {
        Bounds b = new Bounds(Vector3.zero, Vector3.zero);
        bool has = false;
        Matrix4x4 inv = spaceRoot.worldToLocalMatrix;
        foreach (MeshFilter mf in target.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 m = inv * mf.transform.localToWorldMatrix;
            Vector3 c = mb.center;
            Vector3 e = mb.extents;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 pt = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                        if (!has) { b = new Bounds(pt, Vector3.zero); has = true; }
                        else b.Encapsulate(pt);
                    }
        }
        return b;
    }

    private static Bounds ComputeWorldMeshBounds(Transform target)
    {
        Bounds b = new Bounds(target.position, Vector3.zero);
        bool has = false;
        foreach (MeshFilter mf in target.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 m = mf.transform.localToWorldMatrix;
            Vector3 c = mb.center;
            Vector3 e = mb.extents;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 pt = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                        if (!has) { b = new Bounds(pt, Vector3.zero); has = true; }
                        else b.Encapsulate(pt);
                    }
        }
        return b;
    }

    /// <summary>
    /// O'yinchi bolta sug'urib olganida faqat bolta meshini tozalash — daraxt to'nkasi (Wood_low) o'rnida qoladi!
    /// </summary>
    public void OnAxePickedUp()
    {
        FirstPersonPlayerController player = FirstPersonPlayerController.Instance ?? FindAnyObjectByType<FirstPersonPlayerController>();
        GameObject held = (player != null) ? player.survivalAxeObj : null;

        Transform logAxe = transform.Find("Hermit_Log_Axe");
        if (logAxe != null && logAxe.gameObject != held && (held == null || !held.transform.IsChildOf(logAxe)))
        {
            Destroy(logAxe.gameObject);
        }

        Transform campAxe = transform.Find("Omon_Qolish_Boltasi");
        if (campAxe != null && campAxe.gameObject != held && (held == null || !held.transform.IsChildOf(campAxe)))
        {
            Destroy(campAxe.gameObject);
        }

        Transform stump = transform.Find("Hermit_Chopping_Stump");
        if (stump != null)
        {
            Transform stumpAxe = FindChildRecursive(stump, "Axes_low")
                              ?? FindChildRecursive(stump, "Axes")
                              ?? stump.Find("Omon_Qolish_Boltasi");
            if (stumpAxe != null && stumpAxe.gameObject != held)
            {
                Destroy(stumpAxe.gameObject);
            }
            Transform glow = FindChildRecursive(stump, "Axe_Glow");
            if (glow != null)
            {
                Destroy(glow.gameObject);
            }
        }
    }

    void CreatePillar(Transform parent, Vector3 localPos, Material mat)
    {
        GameObject p = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        p.transform.SetParent(parent, false);
        p.transform.localPosition = localPos;
        p.transform.localScale = new Vector3(0.24f, 1.25f, 0.24f);
        p.GetComponent<Renderer>().sharedMaterial = mat;
    }

    void BuildHouseInterior(GameObject house)
    {
        float floorY = 0.34f; // Medieval House poli sathi

        // Foydalanuvchi talabiga binoan: Uy ichida faqat shoti (narvon) qoladi, qolgan barcha mebel va narsalar olib tashlandi!
        GameObject roomLight = new GameObject("House_Chandelier_Ambient_Light");
        roomLight.transform.SetParent(house.transform, false);
        roomLight.transform.localPosition = new Vector3(-1.2f, floorY + 2.2f, 0.5f);
        Light rl = roomLight.AddComponent<Light>();
        rl.type = LightType.Point;
        rl.color = new Color(1.0f, 0.85f, 0.55f);
        rl.range = 16.0f;
        rl.intensity = 2.0f;
        rl.shadows = LightShadows.None;

        // Kinematikani uyga ulash:
        if (house.GetComponent<HermitIntroCinematic>() == null)
        {
            house.AddComponent<HermitIntroCinematic>();
        }

        // Oqsoqol uyi ichida Katta Omon Qolish Sandig'ini o'rnatish:
        IslandCargoStorage.EnsureHermitHouseGrandStorageChest(house.transform, floorY, IslandUiShared.FixMaterialsToURP);
    }

    /// <summary>
    /// O'yinchi yoki obyekt uy ichida ekanligini aniqlash (Maxluqlar uy ichiga kirmasligi va o'yinchi xavfsiz bo'lishi uchun):
    /// </summary>
    public bool IsPlayerInsideHouse(Vector3 playerWorldPos)
    {
        return IsPointInsideHouse(playerWorldPos);
    }

    public bool IsPointInsideHouse(Vector3 worldPos)
    {
        if (houseTransform == null) return false;
        Vector3 local = houseTransform.InverseTransformPoint(worldPos);
        // Aniq ichki xona chegarasi (eshik ortidagi haqiqiy xona, zinalar va tashqi ayvon emas):
        // Eshik Z = 2.47f da, xonaga kirish Z <= 2.1f:
        return (local.x >= -4.5f && local.x <= 1.5f &&
                local.z >= -1.8f && local.z <= 2.1f &&
                local.y >= 0.05f && local.y <= 3.5f);
    }

    public bool TryGetCabinFloorY(Vector3 worldPos, out float floorY)
    {
        floorY = 0f;
        if (houseTransform == null) return false;
        Vector3 local = houseTransform.InverseTransformPoint(worldPos);
        if (local.x >= -4.8f && local.x <= 1.8f &&
            local.z >= -2.0f && local.z <= 2.55f &&
            local.y >= -0.6f && local.y <= 3.5f)
        {
            floorY = houseTransform.TransformPoint(new Vector3(local.x, 0.34f, local.z)).y;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Orol Oqsoqoli (Hermit NPC) 3D qahramonini yaratish va haqiqiy inson terisi/ranglarini o'rnatish:
    /// </summary>
    void SetupHermitCharacter()
    {
        if (customHermitPrefab == null)
        {
            customHermitPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Models/Ch39_Hermit.fbx");
            if (customHermitPrefab == null)
            {
                customHermitPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Survivalist/Prefab/URP.prefab");
            }
        }

        if (hermitObject == null)
        {
            if (customHermitPrefab != null)
            {
                hermitObject = Instantiate(customHermitPrefab, transform);
            }
            else
            {
                hermitObject = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                hermitObject.transform.SetParent(transform, false);
            }
            hermitObject.name = "Island_Hermit_NPC";
        }

        hermitTransform = hermitObject.transform;
        Vector3 worldDay = transform.TransformPoint(new Vector3(1.8f, 0f, 1.5f));
        Terrain tTerrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (tTerrain != null)
        {
            worldDay.y = tTerrain.SampleHeight(worldDay) + tTerrain.transform.position.y;
        }
        hermitTransform.position = worldDay;
        dayHermitPos = hermitTransform.localPosition;
        nightHermitPos = new Vector3(-1.5f, 0.36f, 0.5f);
        hermitTransform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        hermitTransform.localScale = Vector3.one;

        if (s_hermitMat == null)
        {
            Shader urpLit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");
            s_hermitMat = new Material(urpLit);
            Texture diff = IslandAssetRegistry.Load<Texture>("Assets/Models/Ch39_Textures/Ch39_1001_Diffuse.png");
            Texture norm = IslandAssetRegistry.Load<Texture>("Assets/Models/Ch39_Textures/Ch39_1001_Normal.png");
            if (diff != null) s_hermitMat.SetTexture("_BaseMap", diff);
            if (norm != null) { s_hermitMat.SetTexture("_BumpMap", norm); s_hermitMat.EnableKeyword("_NORMALMAP"); }
            s_hermitMat.enableInstancing = true;
        }
        Material hermitMat = s_hermitMat;
        if (hermitMat != null)
        {
            foreach (var r in hermitObject.GetComponentsInChildren<Renderer>(true))
            {
                r.sharedMaterial = hermitMat;
            }
        }

        // Animator va insoniy animatsiyalarni (Swagger Walk & Idle) tekshirish:
        hermitAnimator = hermitObject.GetComponent<Animator>();
        if (hermitAnimator == null) hermitAnimator = hermitObject.AddComponent<Animator>();
        hermitAnimator.applyRootMotion = false;
        hermitAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        var animCtrl = IslandAssetRegistry.Load<RuntimeAnimatorController>("Assets/Animations/PlayerAnimator.controller");
        if (animCtrl != null) hermitAnimator.runtimeAnimatorController = animCtrl;

        Object[] hermitAssets = IslandAssetRegistry.LoadAll("Assets/Models/Ch39_Hermit.fbx");
        foreach (var sub in hermitAssets)
        {
            if (sub is Avatar av)
            {
                hermitAnimator.avatar = av;
                break;
            }
        }
        if (hermitAnimator.avatar == null)
        {
            hermitAssets = IslandAssetRegistry.LoadAll("Assets/Models/Breathing_Idle.fbx");
            foreach (var sub in hermitAssets)
            {
                if (sub is Avatar av)
                {
                    hermitAnimator.avatar = av;
                    break;
                }
            }
        }

        // Kollayder:
        CapsuleCollider cc = hermitObject.GetComponent<CapsuleCollider>();
        if (cc == null) cc = hermitObject.AddComponent<CapsuleCollider>();
        cc.radius = 0.35f;
        cc.height = 1.85f;
        cc.center = new Vector3(0f, 0.92f, 0f);

        // MUSTAQIL INSONIY HARAKAT SUN'IY IDROKI (Autonomous Living Human AI):
        HermitAutonomousAI ai = hermitObject.GetComponent<HermitAutonomousAI>();
        if (ai == null) ai = hermitObject.AddComponent<HermitAutonomousAI>();
        ai.Initialize(transform);
    }

    /// <summary>
    /// Qahramonga haqiqiy orol oqsoqoli / donishmand bobo xususiyatlarini o'rnatish:
    /// - Oppoq uzun oq soqol va mo'ylov (White flowing beard & mustache)
    /// - Qariya hassasi (Walking staff - qo'lida)
    /// - Sayyohlik to'ni / yopinchig'i (Traveler fur cloak)
    /// - Bosh kiyimi (Elder cowl/cap)
    /// </summary>
    void AttachElderVisualDetails(GameObject root, Shader s)
    {
        // 1. Kerakli suyaklar yoki transformlarni topish:
        Transform headBone = FindChildRecursive(root.transform, "Head");
        Transform rightHandBone = FindChildRecursive(root.transform, "RightHand");
        Transform spineBone = FindChildRecursive(root.transform, "Spine2") ?? FindChildRecursive(root.transform, "Spine");

        // Materiallar (statik keshlangan + sharedMaterial):
        if (s_whiteBeardMat == null)
        {
            s_whiteBeardMat = new Material(s);
            s_whiteBeardMat.color = new Color(0.94f, 0.94f, 0.96f); // Kumushrang oppoq soqol
            s_whiteBeardMat.SetFloat("_Smoothness", 0.05f);
            s_whiteBeardMat.enableInstancing = true;
        }
        Material whiteBeardMat = s_whiteBeardMat;

        if (s_woodStaffMat == null)
        {
            s_woodStaffMat = new Material(s);
            s_woodStaffMat.color = new Color(0.38f, 0.22f, 0.12f); // Tabiiy daraxt hassasi
            s_woodStaffMat.SetFloat("_Smoothness", 0.20f);
            s_woodStaffMat.enableInstancing = true;
        }
        Material woodStaffMat = s_woodStaffMat;

        if (s_cloakMat == null)
        {
            s_cloakMat = new Material(s);
            s_cloakMat.color = new Color(0.24f, 0.18f, 0.14f); // Issiq jigar rang to'n
            s_cloakMat.enableInstancing = true;
        }
        Material cloakMat = s_cloakMat;

        if (s_furTrimMat == null)
        {
            s_furTrimMat = new Material(s);
            s_furTrimMat.color = new Color(0.85f, 0.82f, 0.75f); // Mo'ynali yoqa
            s_furTrimMat.enableInstancing = true;
        }
        Material furTrimMat = s_furTrimMat;

        // A) BOSH VA SOQOL:
        Transform headParent = headBone != null ? headBone : root.transform;
        Vector3 headLocalOffset = (headBone != null) ? Vector3.zero : new Vector3(0f, 1.55f, 0f);

        GameObject elderBeardRoot = new GameObject("Oqsoqol_Soqoli_Va_Mo'ylovi");
        elderBeardRoot.transform.SetParent(headParent, false);
        elderBeardRoot.transform.localPosition = headLocalOffset;

        // Asosiy uzun soqol (Beard main):
        GameObject mainBeard = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        mainBeard.name = "Long_White_Beard";
        mainBeard.transform.SetParent(elderBeardRoot.transform, false);
        if (headBone != null)
        {
            mainBeard.transform.localPosition = new Vector3(0f, -0.04f, 0.12f);
            mainBeard.transform.localRotation = Quaternion.Euler(20f, 0f, 0f);
            mainBeard.transform.localScale = new Vector3(0.16f, 0.22f, 0.12f);
        }
        else
        {
            mainBeard.transform.localPosition = new Vector3(0f, -0.15f, 0.22f);
            mainBeard.transform.localRotation = Quaternion.Euler(15f, 0f, 0f);
            mainBeard.transform.localScale = new Vector3(0.26f, 0.35f, 0.20f);
        }
        mainBeard.GetComponent<Renderer>().sharedMaterial = whiteBeardMat;

        // Mo'ylov (Mustache):
        GameObject mustache = GameObject.CreatePrimitive(PrimitiveType.Cube);
        mustache.name = "White_Mustache";
        mustache.transform.SetParent(elderBeardRoot.transform, false);
        if (headBone != null)
        {
            mustache.transform.localPosition = new Vector3(0f, 0.05f, 0.14f);
            mustache.transform.localScale = new Vector3(0.18f, 0.04f, 0.05f);
        }
        else
        {
            mustache.transform.localPosition = new Vector3(0f, 0.02f, 0.26f);
            mustache.transform.localScale = new Vector3(0.28f, 0.06f, 0.08f);
        }
        mustache.GetComponent<Renderer>().sharedMaterial = whiteBeardMat;

        // Bosh kiyimi (Qariya qalpog'i / Cowl):
        GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        cap.name = "Elder_Cowl";
        cap.transform.SetParent(elderBeardRoot.transform, false);
        if (headBone != null)
        {
            cap.transform.localPosition = new Vector3(0f, 0.12f, -0.02f);
            cap.transform.localScale = new Vector3(0.24f, 0.18f, 0.26f);
        }
        else
        {
            cap.transform.localPosition = new Vector3(0f, 0.24f, 0f);
            cap.transform.localScale = new Vector3(0.48f, 0.30f, 0.48f);
        }
        cap.GetComponent<Renderer>().sharedMaterial = cloakMat;

        // B) QARIYA HASSASI (Walking Staff - qo'lida):
        Transform handParent = rightHandBone != null ? rightHandBone : root.transform;
        GameObject staff = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        staff.name = "Oqsoqol_Hassasi";
        staff.transform.SetParent(handParent, false);
        if (rightHandBone != null)
        {
            staff.transform.localPosition = new Vector3(0.04f, 0.05f, -0.25f);
            staff.transform.localRotation = Quaternion.Euler(75f, 0f, 0f);
            staff.transform.localScale = new Vector3(0.045f, 0.85f, 0.045f);
        }
        else
        {
            staff.transform.localPosition = new Vector3(0.45f, 0.75f, 0.25f);
            staff.transform.localScale = new Vector3(0.06f, 0.85f, 0.06f);
        }
        staff.GetComponent<Renderer>().sharedMaterial = woodStaffMat;

        // Hassaning egri boshi (Staff knob):
        GameObject staffKnob = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        staffKnob.name = "Staff_Knob";
        staffKnob.transform.SetParent(staff.transform, false);
        staffKnob.transform.localPosition = new Vector3(0f, 1.05f, 0f);
        staffKnob.transform.localScale = new Vector3(1.6f, 0.16f, 1.6f);
        staffKnob.GetComponent<Renderer>().sharedMaterial = woodStaffMat;

        // C) ISSIQ TO'N / YOPINCHIQ (Elder Cloak & Fur Collar):
        Transform spineParent = spineBone != null ? spineBone : root.transform;
        GameObject cloak = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cloak.name = "Elder_Cloak";
        cloak.transform.SetParent(spineParent, false);
        if (spineBone != null)
        {
            cloak.transform.localPosition = new Vector3(0f, -0.15f, -0.12f);
            cloak.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
            cloak.transform.localScale = new Vector3(0.46f, 0.80f, 0.06f);
        }
        else
        {
            cloak.transform.localPosition = new Vector3(0f, 0.85f, -0.22f);
            cloak.transform.localRotation = Quaternion.Euler(6f, 0f, 0f);
            cloak.transform.localScale = new Vector3(0.65f, 1.10f, 0.08f);
        }
        cloak.GetComponent<Renderer>().sharedMaterial = cloakMat;

        // Mo'ynali yoqa (Fur collar):
        GameObject furCollar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        furCollar.name = "Fur_Collar";
        furCollar.transform.SetParent(cloak.transform, false);
        furCollar.transform.localPosition = new Vector3(0f, 0.52f, 0.10f);
        furCollar.transform.localScale = new Vector3(1.1f, 0.12f, 1.4f);
        furCollar.GetComponent<Renderer>().sharedMaterial = furTrimMat;

        // Barcha yangi dekoratsiyalarning kollayderlarini olib tashlash (personaj harakatiga xalal bermasligi uchun):
        foreach (var col in elderBeardRoot.GetComponentsInChildren<Collider>()) Destroy(col);
        foreach (var col in staff.GetComponentsInChildren<Collider>()) Destroy(col);
        foreach (var col in cloak.GetComponentsInChildren<Collider>()) Destroy(col);
    }

    Transform FindChildRecursive(Transform parent, string namePattern)
    {
        if (parent == null) return null;
        if (parent.name.IndexOf(namePattern, System.StringComparison.OrdinalIgnoreCase) >= 0)
            return parent;

        for (int i = 0; i < parent.childCount; i++)
        {
            Transform found = FindChildRecursive(parent.GetChild(i), namePattern);
            if (found != null) return found;
        }
        return null;
    }

    /// <summary>
    /// Sodiq It (Dog Companion)ni lagerga joylashtirish:
    /// </summary>
    void SetupDogCompanion()
    {
        GameObject dogObj = new GameObject("Hermit_Sodiq_It_Boron");
        dogObj.transform.SetParent(transform, false);
        Vector3 localP = new Vector3(1.8f, 0f, -3.2f);
        dogObj.transform.localPosition = localP;
        dogObj.transform.localRotation = Quaternion.Euler(0f, 35f, 0f);

        // Relyef yuzasiga qat'iy tekislash (qum ostiga kirib ketmasligi uchun):
        Terrain t = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (t != null)
        {
            Vector3 worldP = dogObj.transform.position;
            worldP.y = t.SampleHeight(worldP) + t.transform.position.y;
            dogObj.transform.position = worldP;
        }

        dogComponent = dogObj.AddComponent<HermitCompanionDog>();
        dogComponent.customDogPrefab = customDogPrefab;
    }

    void Update()
    {
        // Tunda lager gulxani charog'on yonishi (kunduzi ham o'chirilmaydi — ovqat pishirish va isinish uchun doim tayyor):
        if (campCampfire != null)
        {
            campCampfire.remainingFuel = Mathf.Max(campCampfire.remainingFuel, 99999f);
            bool isNight = (DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight);
            if (isNight && !campCampfire.isLit)
            {
                campCampfire.ReigniteFire();
            }
        }
    }

    void TriggerHermitDialogue(FirstPersonPlayerController player)
    {
        if (hermitObject != null)
        {
            var ai = hermitObject.GetComponent<HermitAutonomousAI>();
            if (ai != null)
            {
                ai.TriggerDialogue(player);
                return;
            }
        }

        string[] dialogues = new string[]
        {
            Loc.T(
                "<color=#FFD700>👴 <b>Orol Oqsoqoli:</b></color> 'Xush ko'ribmiz, o'g'lim! Demak, o'sha bahaybat kemadan omon qolgan yolg'iz sen ekansan-da... Men ko'p yillar muqaddam shu yerda halokatga uchrab, sodiq itim Bo'ron bilan shu kulbada yashab kelaman.'",
                "<color=#FFD700>👴 <b>Island Elder:</b></color> 'Welcome, son! So you are the sole survivor from that great ship... Years ago I washed ashore here too and have lived in this cabin with my loyal dog Storm.'",
                "<color=#FFD700>👴 <b>Старейшина:</b></color> 'Добро пожаловать, сынок! Значит, ты единственный выживший с того огромного корабля... Много лет назад я тоже потерпел крушение и с тех пор живу здесь со своим верным псом Бурей.'"
            ),
            Loc.T(
                "<color=#FFD700>👴 <b>Orol Oqsoqoli:</b></color> 'Bu orol kunduzi tinch va so'lim, lekin tunda mutlaqo o'zgaradi! Qorong'u tushganda o'rmon qa'ridan dahshatli BookHead maxluqlari uyg'onadi. Ulardan faqat bitta narsa — <b>OLOV</b> asraydi!'",
                "<color=#FFD700>👴 <b>Island Elder:</b></color> 'This island is calm by day, but completely changes at night! When darkness falls, terrifying BookHead monsters awaken in the deep forest. Only one thing protects you — <b>FIRE</b>!'",
                "<color=#FFD700>👴 <b>Старейшина:</b></color> 'Днём остров тихий и спокойный, но ночью всё меняется! С наступлением темноты из чащи выходят жуткие монстры. От них спасает только одно — <b>ОГОНЬ</b>!'"
            ),
            Loc.T(
                "<color=#FFD700>👴 <b>Orol Oqsoqoli:</b></color> 'Mana, senga olov yoqish uchun bir nechta quruq yog'ochlar. [T] bilan gulxan yoqishing yoki [H] bilan qo'lingga yonuvchi mash'ala olishing mumkin. Olov bor joyga maxluqlar aslo yaqinlasholmaydi!'",
                "<color=#FFD700>👴 <b>Island Elder:</b></color> 'Here is some dry wood to start a fire. Press [T] to build a campfire or [H] to hold a burning torch. Monsters can never get near fire!'",
                "<color=#FFD700>👴 <b>Старейшина:</b></color> 'Вот немного сухих дров для огня. Нажми [T], чтобы разжечь костёр, или [H], чтобы взять горящий факел. К огню монстры не подойдут!'"
            ),
            Loc.T(
                "<color=#FFD700>👴 <b>Orol Oqsoqoli:</b></color> 'Kechasi mening gulxanim hech qachon o'chmaydi. Agar o'rmonda qorong'u tushsa, tezda mening lagerimga qayt — Bo'ron ikkalamiz seni himoya qilamiz!'",
                "<color=#FFD700>👴 <b>Island Elder:</b></color> 'At night my campfire never goes out. If darkness catches you in the forest, hurry back to my camp — Storm and I will protect you!'",
                "<color=#FFD700>👴 <b>Старейшина:</b></color> 'Ночью мой костёр никогда не гаснет. Если в лесу застанет темнота, беги обратно в мой лагерь — мы с Бурей защитим тебя!'"
            )
        };

        string msg = dialogues[dialogueIndex % dialogues.Length];
        player.ShowNotification(msg, 6.0f);

        // Birinchi suhbatda o'yinchiga bepul yog'och va omon qolish buyumlari sovg'a qilinadi:
        if (!hasGivenStarterSupplies)
        {
            hasGivenStarterSupplies = true;
            player.woodCount += 4;
            player.stoneCount += 3;
            player.hasFlint = true;
            player.ShowNotification(Loc.T(
                "<color=#7CFC00>🎁 <b>Sovg'a:</b> Oqsoqol sizga 4 ta Yog'och, 3 ta Tosh va Chaqmoqtosh berdi! [T] Gulxan yoqish, [H] Mash'ala olish.</color>",
                "<color=#7CFC00>🎁 <b>Gift:</b> The Elder gave you 4 Wood, 3 Stones, and Flint! [T] Campfire, [H] Torch.</color>",
                "<color=#7CFC00>🎁 <b>Подарок:</b> Старейшина дал вам 4 Дерева, 3 Камня и Кремень! [T] Костёр, [H] Факел.</color>"
            ), 5.0f);
        }

        dialogueIndex++;
    }
}
