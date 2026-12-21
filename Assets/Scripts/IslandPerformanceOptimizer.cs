using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// O'yin grafikasi va unumdorligini nazorat qiluvchi Dinamik Sifat va Optimizatsiya Tizimi:
/// - 3 ta sifat darajasi: TEZ (60 FPS), STANDART (Tiniq 60 FPS), ULTRA (Haqiqiy Reallik, 4K relyef, SMAA, Ultra Soya).
/// - Unity 6 URP (UniversalRenderPipelineAsset) soya masofasi, kaskad, MSAA va RenderScale ni bevosita boshqaradi.
/// - Daraxtlar, toshlar va maysalar masofasini kadrlar bo'ylab bo'lib-bo'lib (time-sliced) boshqarib, mikro-qotishlarni (stutter) yo'qotadi.
/// </summary>
public class IslandPerformanceOptimizer : MonoBehaviour
{
    public static IslandPerformanceOptimizer Instance { get; private set; }

    public int currentPreset = 1; // 0 = TEZ (60 FPS), 1 = STANDART, 2 = ULTRA

    private float sweepTimer = 0.5f;
    private float auxCullTimer = 0.45f;
    private FirstPersonPlayerController player;

    private float treeCullDist = 280f;
    private float stoneCullDist = 120f;
    private float grassCullDist = 85f;

    private Light[] cachedPointLights;
    private readonly List<Light> dynamicRegisteredLights = new List<Light>();

    public void RegisterDynamicLight(Light l)
    {
        if (l == null || l.type == LightType.Directional) return;
        if (l.shadows != LightShadows.None) l.shadows = LightShadows.None;
        if (!dynamicRegisteredLights.Contains(l))
        {
            dynamicRegisteredLights.Add(l);
        }
    }
    private readonly List<GameObject> cachedTrees = new List<GameObject>();
    private readonly List<GameObject> cachedStones = new List<GameObject>();
    private readonly List<GameObject> cachedGrass = new List<GameObject>();
    private bool treesDirty = true;

    private int treeCursor = 0;
    private int stoneCursor = 0;
    private int grassCursor = 0;

    private GameObject cachedTreeContainer;
    private GameObject cachedGrassContainer;

#if UNITY_EDITOR
    private bool capturedOriginalUrp = false;
    private float origRenderScale = 0.85f;
    private float origShadowDist = 60f;
    private int origShadowCascades = 2;
    private int origMsaa = 2;
#endif

    public void MarkTreesDirty()
    {
        treesDirty = true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandPerformanceOptimizer");
        obj.AddComponent<IslandPerformanceOptimizer>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        bool isMobile = Application.isMobilePlatform;
        bool isIntegratedGPU = SystemInfo.graphicsDeviceName.Contains("Intel") ||
                               SystemInfo.graphicsDeviceName.Contains("Iris") ||
                               SystemInfo.graphicsDeviceName.Contains("UHD") ||
                               SystemInfo.graphicsDeviceName.Contains("Vega") ||
                               SystemInfo.graphicsMemorySize <= 2048;

        bool isHighEndDiscreteGPU = !isMobile && !isIntegratedGPU && SystemInfo.graphicsMemorySize >= 4096;
        int defaultPreset = (isMobile || isIntegratedGPU) ? 0 : (isHighEndDiscreteGPU ? 2 : 1);
        if (isMobile)
        {
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Application.targetFrameRate = 60;
            QualitySettings.globalTextureMipmapLimit = 1;
            if (PlayerPrefs.GetInt("IslandDemo_GfxPreset_MobileInit", 0) == 0)
            {
                PlayerPrefs.SetInt("IslandDemo_GfxPreset_MobileInit", 1);
                PlayerPrefs.SetInt("IslandDemo_GfxPreset", 0);
                PlayerPrefs.Save();
            }
        }
        else if (isHighEndDiscreteGPU && PlayerPrefs.GetInt("IslandDemo_GfxPreset_RTXUpgradeV1", 0) == 0)
        {
            PlayerPrefs.SetInt("IslandDemo_GfxPreset_RTXUpgradeV1", 1);
            PlayerPrefs.SetInt("IslandDemo_GfxPreset", 2);
            PlayerPrefs.Save();
        }
        currentPreset = PlayerPrefs.GetInt("IslandDemo_GfxPreset", defaultPreset);
        ApplyPreset(currentPreset);
    }

    void Start()
    {
        RefreshCachesAndOptimize();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
#if UNITY_EDITOR
        RestoreEditorUrpAssetDefaults();
#endif
    }

#if UNITY_EDITOR
    private void RestoreEditorUrpAssetDefaults()
    {
        if (!capturedOriginalUrp) return;
        UniversalRenderPipelineAsset urp = (QualitySettings.renderPipeline as UniversalRenderPipelineAsset)
                                        ?? (GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset);
        if (urp != null)
        {
            urp.renderScale = origRenderScale;
            urp.shadowDistance = origShadowDist;
            urp.shadowCascadeCount = origShadowCascades;
            urp.msaaSampleCount = origMsaa;
        }
    }
#endif

    /// <summary>
    /// Grafika sifatini tanlash: 0 = TEZ, 1 = STANDART, 2 = ULTRA (Haqiqiy Reallik).
    /// </summary>
    public void ApplyPreset(int preset)
    {
        currentPreset = Mathf.Clamp(preset, 0, 2);

        IslandDemoMenuManager.ApplySavedFrameTiming();

        switch (currentPreset)
        {
            case 0: // ⚡ TEZ (Android telefon, Intel Iris Xe va noutbuk GPU uchun silliq 60 FPS)
                QualitySettings.shadows = UnityEngine.ShadowQuality.HardOnly;
                QualitySettings.shadowDistance = Application.isMobilePlatform ? 36.0f : 32.0f;
                QualitySettings.shadowCascades = 1;
                QualitySettings.pixelLightCount = 1;
                QualitySettings.softParticles = false;
                QualitySettings.realtimeReflectionProbes = false;
                QualitySettings.lodBias = Application.isMobilePlatform ? 0.75f : 0.85f;
                QualitySettings.antiAliasing = 0;

                treeCullDist = Application.isMobilePlatform ? 135f : 180f;
                stoneCullDist = Application.isMobilePlatform ? 55f : 65f;
                grassCullDist = Application.isMobilePlatform ? 30f : 42f;
                break;

            case 1: // ⭐ STANDART (Tiniq tasvir, mayin soyalar va barqaror 60 FPS)
                QualitySettings.shadows = UnityEngine.ShadowQuality.All;
                QualitySettings.shadowDistance = 85.0f;
                QualitySettings.shadowCascades = 2;
                QualitySettings.pixelLightCount = 2;
                QualitySettings.softParticles = true;
                QualitySettings.realtimeReflectionProbes = false;
                QualitySettings.lodBias = 1.0f;
                QualitySettings.antiAliasing = 2;

                treeCullDist = 280f;
                stoneCullDist = 115f;
                grassCullDist = 85f;
                break;

            case 2: // 🔥 ULTRA (Yuqori sifatli soya, 2x MSAA / FXAA va muvozanatli masofa)
                QualitySettings.shadows = UnityEngine.ShadowQuality.All;
                QualitySettings.shadowDistance = 120.0f;
                QualitySettings.shadowCascades = 3;
                QualitySettings.pixelLightCount = 3;
                QualitySettings.softParticles = true;
                QualitySettings.realtimeReflectionProbes = false;
                QualitySettings.lodBias = 1.45f;
                QualitySettings.antiAliasing = 2;

                treeCullDist = 380f;
                stoneCullDist = 140f;
                grassCullDist = 95f;
                break;
        }

        ApplyUrpPipelineQuality();
        ApplyTerrainQuality();
        ApplyCameraQuality();
    }

    private void ApplyUrpPipelineQuality()
    {
        UniversalRenderPipelineAsset urp = (QualitySettings.renderPipeline as UniversalRenderPipelineAsset)
                                        ?? (GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset);
        if (urp == null) return;

#if UNITY_EDITOR
        if (!capturedOriginalUrp)
        {
            capturedOriginalUrp = true;
            origRenderScale = urp.renderScale;
            origShadowDist = urp.shadowDistance;
            origShadowCascades = urp.shadowCascadeCount;
            origMsaa = urp.msaaSampleCount;
        }
#endif

        if (currentPreset == 0)
        {
            urp.renderScale = Application.isMobilePlatform ? 0.78f : 0.82f;
            urp.shadowDistance = Application.isMobilePlatform ? 36f : 32f;
            urp.shadowCascadeCount = 1;
            urp.msaaSampleCount = 1;
        }
        else if (currentPreset == 1)
        {
            urp.renderScale = 1.0f;
            urp.shadowDistance = 85f;
            urp.shadowCascadeCount = 2;
            urp.msaaSampleCount = 2;
        }
        else
        {
            urp.renderScale = 1.0f;
            urp.shadowDistance = 120f;
            urp.shadowCascadeCount = 3;
            urp.msaaSampleCount = 2;
        }
    }

    private void ApplyTerrainQuality()
    {
        Terrain t = Terrain.activeTerrain;
        if (t == null) return;

        t.drawInstanced = true;

        if (currentPreset == 2)
        {
            t.heightmapPixelError = 3.0f;
            t.basemapDistance = 750f;
            t.detailObjectDistance = 110f;
            t.treeDistance = 950f;
            t.treeBillboardDistance = 180f;
            t.shadowCastingMode = ShadowCastingMode.Off;
        }
        else if (currentPreset == 1)
        {
            t.heightmapPixelError = 3.5f;
            t.basemapDistance = 450f;
            t.detailObjectDistance = 80f;
            t.treeDistance = 600f;
            t.treeBillboardDistance = 125f;
            t.shadowCastingMode = ShadowCastingMode.Off;
        }
        else
        {
            t.heightmapPixelError = Application.isMobilePlatform ? 3.5f : 5.0f;
            t.basemapDistance = 260f;
            t.detailObjectDistance = 36f;
            t.treeDistance = 260f;
            t.treeBillboardDistance = 75f;
            t.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    private void ApplyCameraQuality()
    {
        Camera mainCam = Camera.main;
        if (mainCam == null) return;

        if (Application.isMobilePlatform)
        {
            // Android OpenGLES3 depth-bufer aniqligi uchun (suv quruq maysa ustiga chiqib ketmasligi uchun):
            mainCam.nearClipPlane = 0.28f;
            mainCam.farClipPlane = 3600f;
        }
        else
        {
            mainCam.farClipPlane = 4500f;
        }

        UniversalAdditionalCameraData camData = mainCam.GetComponent<UniversalAdditionalCameraData>();
        if (camData == null) camData = mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();

        if (camData != null)
        {
            camData.renderPostProcessing = true;

            if (currentPreset == 2)
            {
                camData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            }
            else if (currentPreset == 1)
            {
                camData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            }
            else
            {
                camData.antialiasing = AntialiasingMode.None;
            }
        }
    }

    void Update()
    {
        sweepTimer -= Time.unscaledDeltaTime;
        if (sweepTimer <= 0f)
        {
            sweepTimer = 30.0f;
            RefreshCachesAndOptimize();
        }

        // Har kadrda bo'lib-bo'lib (time-sliced) daraxt/tosh/o't masofasini tekshirish — 0 mikro-qotish!
        RunIncrementalDistanceCulling();

        auxCullTimer -= Time.unscaledDeltaTime;
        if (auxCullTimer <= 0f)
        {
            auxCullTimer = 0.55f;
            RunLightAndMonsterCulling();
        }
    }

    private void RefreshCachesAndOptimize()
    {
        Light[] allLights = FindObjectsByType<Light>(FindObjectsInactive.Exclude);
        List<Light> pts = new List<Light>(allLights.Length);
        for (int i = 0; i < allLights.Length; i++)
        {
            Light l = allLights[i];
            if (l == null) continue;
            if (l.type != LightType.Directional)
            {
                if (l.shadows != LightShadows.None) l.shadows = LightShadows.None;
                string lName = l.gameObject.name;
                if (lName == "Monster_Eye_Glow") continue;
                pts.Add(l);
            }
        }
        for (int i = dynamicRegisteredLights.Count - 1; i >= 0; i--)
        {
            Light dl = dynamicRegisteredLights[i];
            if (dl == null)
            {
                dynamicRegisteredLights.RemoveAt(i);
                continue;
            }
            if (!pts.Contains(dl)) pts.Add(dl);
        }
        cachedPointLights = pts.ToArray();

        if (cachedTreeContainer == null) cachedTreeContainer = GameObject.Find("Orol_Ormoni_Daraxtlar");
        if (cachedTreeContainer != null)
        {
            bool hasNullTree = false;
            if (!treesDirty && cachedTrees.Count == cachedTreeContainer.transform.childCount)
            {
                for (int i = 0; i < cachedTrees.Count; i++)
                {
                    if (cachedTrees[i] == null) { hasNullTree = true; break; }
                }
            }
            if (treesDirty || hasNullTree || cachedTrees.Count != cachedTreeContainer.transform.childCount)
            {
                cachedTrees.Clear();
                int cc = cachedTreeContainer.transform.childCount;
                for (int i = 0; i < cc; i++)
                {
                    Transform ch = cachedTreeContainer.transform.GetChild(i);
                    if (ch != null) cachedTrees.Add(ch.gameObject);
                }
                treesDirty = false;
            }
        }

        if (cachedGrassContainer == null) cachedGrassContainer = GameObject.Find("Orol_Yashil_Maysalar");
        if (cachedGrassContainer != null && cachedGrass.Count != cachedGrassContainer.transform.childCount)
        {
            cachedGrass.Clear();
            int cc = cachedGrassContainer.transform.childCount;
            for (int i = 0; i < cc; i++)
            {
                Transform ch = cachedGrassContainer.transform.GetChild(i);
                if (ch != null) cachedGrass.Add(ch.gameObject);
            }
        }

        if (cachedStones.Count == 0)
        {
            CollectibleResource[] allRes = FindObjectsByType<CollectibleResource>(FindObjectsInactive.Exclude);
            for (int i = 0; i < allRes.Length; i++)
            {
                if (allRes[i] != null && allRes[i].resourceType == CollectibleResource.ResourceType.Stone)
                {
                    cachedStones.Add(allRes[i].gameObject);
                }
            }
        }

        ApplyTerrainQuality();
    }

    private void RunIncrementalDistanceCulling()
    {
        if (player == null)
        {
            player = FirstPersonPlayerController.Instance;
            if (player == null) return;
        }

        bool onShip = player.isOnShipDeck;
        if (cachedGrassContainer != null && cachedGrassContainer.activeSelf)
        {
            cachedGrassContainer.SetActive(false);
        }
        if (onShip)
        {
            if (cachedTreeContainer != null && cachedTreeContainer.activeSelf) cachedTreeContainer.SetActive(false);
            return;
        }
        else
        {
            if (cachedTreeContainer != null && !cachedTreeContainer.activeSelf) cachedTreeContainer.SetActive(true);
        }

        Vector3 pPos = player.transform.position;
        bool airborne = pPos.y > 38f || IslandHotAirBalloon.IsPlayerFlying;
        int remainingToggleBudget = airborne
            ? ((currentPreset == 2) ? 20 : 12)
            : ((currentPreset == 2) ? 14 : 8); // Har kadrda ko'pi bilan 8-20 ta MeshCollider yoqilib/o'chadi -> silliq 60 FPS!

        // 1. Daraxtlar (har kadrda 48 tasi, parvozda 64 tasi tekshiriladi):
        float activeTreeDist = airborne
            ? ((currentPreset == 2) ? Mathf.Max(treeCullDist, 680f) : ((currentPreset == 1) ? Mathf.Max(treeCullDist, 460f) : treeCullDist))
            : treeCullDist;
        float treeSq = activeTreeDist * activeTreeDist;
        int treeBatch = airborne ? 64 : 48;
        CullListSlice(cachedTrees, ref treeCursor, treeBatch, pPos, treeSq * 0.88f, treeSq * 1.18f, ref remainingToggleBudget);

        // 2. Toshlar (har kadrda 16 tasi tekshiriladi):
        float stoneSq = stoneCullDist * stoneCullDist;
        CullListSlice(cachedStones, ref stoneCursor, 16, pPos, stoneSq * 0.85f, stoneSq * 1.20f, ref remainingToggleBudget);
    }

    private static void CullListSlice(
        List<GameObject> list,
        ref int cursor,
        int batchCount,
        Vector3 playerPos,
        float nearSq,
        float farSq,
        ref int toggleBudget)
    {
        int total = list.Count;
        if (total == 0 || toggleBudget <= 0) return;

        int steps = Mathf.Min(total, batchCount);
        for (int s = 0; s < steps && toggleBudget > 0; s++)
        {
            if (cursor >= total) cursor = 0;
            GameObject go = list[cursor];
            cursor++;
            if (go == null) continue;

            float dSq = (go.transform.position - playerPos).sqrMagnitude;
            bool isAct = go.activeSelf;
            if (isAct && dSq > farSq)
            {
                go.SetActive(false);
                toggleBudget--;
            }
            else if (!isAct && dSq < nearSq)
            {
                go.SetActive(true);
                toggleBudget--;
            }
        }
    }

    private void RunLightAndMonsterCulling()
    {
        if (player == null) return;
        Vector3 pPos = player.transform.position;
        bool onShip = player.isOnShipDeck;

        float animSq = 55f * 55f;
        var all = IslandMonsterAI.AllActiveMonsters;
        for (int i = 0; i < all.Count; i++)
        {
            IslandMonsterAI m = all[i];
            if (m == null) continue;
            if (!m.TryGetComponent(out Animator anim) || anim == null) continue;
            bool shouldAnimate = !onShip && m.IsActiveAndVisible &&
                                 ((m.transform.position - pPos).sqrMagnitude <= animSq) &&
                                 (m.currentState != IslandMonsterAI.MonsterState.Dead);
            if (anim.enabled != shouldAnimate) anim.enabled = shouldAnimate;
        }

        if (cachedPointLights != null)
        {
            float lightDist = (currentPreset == 2) ? 65f : 42f;
            float lightSq = lightDist * lightDist;
            const float torchCullSq = 65f * 65f;
            for (int i = 0; i < cachedPointLights.Length; i++)
            {
                Light l = cachedPointLights[i];
                if (l == null) continue;
                string lName = l.gameObject.name;
                if (l.transform.IsChildOf(player.transform) || lName.Contains("Rescue_Ship")) continue;

                float dSq = (l.transform.position - pPos).sqrMagnitude;
                if (lName == "Torch_PointLight" || lName == "WallTorch_PointLight")
                {
                    // Mash'ala chiroqlari ~65m dan uzoqda faqat PointLight sifatida o'chadi (olov zarralari ko'rinishda qoladi):
                    if (onShip || dSq > torchCullSq)
                    {
                        if (l.enabled) l.enabled = false;
                    }
                    else
                    {
                        StandingPerimeterTorch st = l.GetComponentInParent<StandingPerimeterTorch>();
                        WallMountedTorch wt = (st == null) ? l.GetComponentInParent<WallMountedTorch>() : null;
                        if (st == null && wt == null && !l.enabled)
                        {
                            l.enabled = true;
                        }
                    }
                    continue;
                }

                bool activeLight = !onShip && (dSq <= lightSq);
                if (l.enabled != activeLight) l.enabled = activeLight;
            }
        }
        for (int i = dynamicRegisteredLights.Count - 1; i >= 0; i--)
        {
            Light dl = dynamicRegisteredLights[i];
            if (dl == null)
            {
                dynamicRegisteredLights.RemoveAt(i);
                continue;
            }
            if ((dl.transform.position - pPos).sqrMagnitude > 65f * 65f || onShip)
            {
                if (dl.enabled) dl.enabled = false;
            }
        }
    }
}
