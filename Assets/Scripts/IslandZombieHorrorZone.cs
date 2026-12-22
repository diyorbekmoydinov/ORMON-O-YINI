using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Orolning maxsus LA'NATLANGAN O'LIKLAR O'RMONI (Zombilar Zonasi) va PC Video / Kino Rejimi tizimi.
/// - Kunduzi ham, tunda ham doimiy faol 10 ta vahshiy zombi (Alpha Brute Boss, Feral Runner, Stalker).
/// - Qonli-qorong'u tuman, kirish darvozasi, mash'ala o'choqlari, la'natlangan qurbongoh va vahimali tovushlar.
/// - [F6] — Video olish uchun to'g'ridan-to'g'ri Zombilar Zonasi darvozasi oldiga o'tish.
/// - [F10] — Kino/Video Rejimi (barcha HUD tugmalarini toza yashirish/ko'rsatish).
/// </summary>
public class IslandZombieHorrorZone : MonoBehaviour
{
    public static IslandZombieHorrorZone Instance { get; private set; }
    public static float CurrentHorrorBlend { get; private set; }
    public static bool IsCinemaHudHidden { get; private set; }

    public Vector3 ZoneCenter { get; private set; }
    public Vector3 EntranceGatePos { get; private set; }
    public float ZoneRadius = 66f;
    public bool ZoneReady { get; private set; }

    private readonly List<IslandMonsterAI> zoneZombies = new List<IslandMonsterAI>();
    private readonly List<Light> flickerLights = new List<Light>();
    private readonly List<float> flickerBaseIntensities = new List<float>();

    private bool wasInsideZone = false;
    private float zoneBannerTimer = 0f;
    private float respawnCheckTimer = 18f;
    private float distantRoarTimer = 8f;
    private float cinemaToastTimer = 0f;
    private string cinemaToastText = "";

    private AudioSource droneAudio;
    private AudioSource distantSfxAudio;
    private AudioClip roarClip;
    private AudioClip generatedDroneClip;

    private Texture2D bannerBgTex;
    private GUIStyle bannerTitleStyle;
    private GUIStyle bannerSubStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        CurrentHorrorBlend = 0f;
        IsCinemaHudHidden = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandZombieHorrorZone");
        obj.AddComponent<IslandZombieHorrorZone>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        CurrentHorrorBlend = 0f;
        IsCinemaHudHidden = false;
    }

    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
            CurrentHorrorBlend = 0f;
            IsCinemaHudHidden = false;
        }
        if (generatedDroneClip != null) Destroy(generatedDroneClip);
    }

    void Update()
    {
        if (IslandDemoMenuManager.IsMenuOpen) return;

        if (!ZoneReady && Terrain.activeTerrain != null)
        {
            InitializeHorrorZone(Terrain.activeTerrain);
        }

        // [F10] — Video yozish uchun toza Kino Rejimi (HUD yashirish/ko'rsatish):
        if (!Application.isMobilePlatform && !IslandWorldMap.IsMapOpen && !IslandMultiplayerUI.IsOpen && Input.GetKeyDown(KeyCode.F10))
        {
            ToggleCinemaHud();
        }

        // [F6] — Tezkor video olish uchun Zombilar Zonasi kirish darvozasiga o'tish:
        if (!Application.isMobilePlatform && ZoneReady && !IslandWorldMap.IsMapOpen && !IslandMultiplayerUI.IsOpen &&
            !IslandBackpackUI.IsBackpackOpen && !IslandWeaponAndCraftSystem.IsCraftMenuOpen && Input.GetKeyDown(KeyCode.F6))
        {
            TeleportPlayerToZoneEntrance();
        }

        if (cinemaToastTimer > 0f) cinemaToastTimer -= Time.unscaledDeltaTime;
        if (zoneBannerTimer > 0f) zoneBannerTimer -= Time.deltaTime;
        if (!ZoneReady) return;

        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (player == null || player.isOnShipDeck || player.isIntroCutsceneActive || IslandDreamArenaSystem.IsDreamActive)
        {
            CurrentHorrorBlend = Mathf.MoveTowards(CurrentHorrorBlend, 0f, Time.deltaTime * 2.5f);
            UpdateHorrorAudio(0f);
            return;
        }

        float distFlat = Vector2.Distance(
            new Vector2(player.transform.position.x, player.transform.position.z),
            new Vector2(ZoneCenter.x, ZoneCenter.z));

        float targetBlend = 1f - Mathf.InverseLerp(ZoneRadius * 0.78f, ZoneRadius + 32f, distFlat);
        CurrentHorrorBlend = Mathf.MoveTowards(CurrentHorrorBlend, targetBlend, Time.deltaTime * 0.85f);

        bool insideNow = distFlat <= ZoneRadius + 6f;
        if (insideNow && !wasInsideZone)
        {
            wasInsideZone = true;
            zoneBannerTimer = 5.0f;
            if (roarClip != null && distantSfxAudio != null)
            {
                distantSfxAudio.pitch = 0.72f;
                distantSfxAudio.PlayOneShot(roarClip, 0.72f * IslandDemoMenuManager.SfxVolume);
            }
        }
        else if (!insideNow && distFlat > ZoneRadius + 24f)
        {
            wasInsideZone = false;
        }

        UpdateFlickerLights(distFlat);
        UpdateHorrorAudio(CurrentHorrorBlend);
        MaintainZoneZombiePack(distFlat);
    }

    public void ToggleCinemaHud()
    {
        IsCinemaHudHidden = !IsCinemaHudHidden;
        cinemaToastTimer = 2.0f;
        cinemaToastText = IsCinemaHudHidden
            ? Loc.T("🎬 KINO / VIDEO REJIMI YOQILDI — HUD yashirildi ([F10] qaytaradi)",
                    "🎬 CINEMA / VIDEO MODE ON — HUD hidden ([F10] restores)",
                    "🎬 КИНО-РЕЖИМ ВКЛЮЧЁН — интерфейс скрыт ([F10] вернуть)")
            : Loc.T("🖥️ Oddiy HUD qaytarildi ([F10])",
                    "🖥️ Standard HUD restored ([F10])",
                    "🖥️ Интерфейс возвращён ([F10])");
    }

    public void TeleportPlayerToZoneEntrance()
    {
        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        Terrain terrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (player == null || terrain == null || !ZoneReady) return;
        if (player.isOnShipDeck || player.isIntroCutsceneActive)
        {
            player.ShowNotification(Loc.T(
                "<color=#FFCC66>⏳ Avval orolga tushing, so'ng [F6] bilan Zombilar Zonasiga o'ting!</color>",
                "<color=#FFCC66>⏳ Reach the island shore first, then press [F6] for the Zombie Zone!</color>",
                "<color=#FFCC66>⏳ Сначала высадитесь на остров, затем нажмите [F6]!</color>"
            ), 3.0f);
            return;
        }

        Vector3 outDir = (EntranceGatePos - ZoneCenter);
        outDir.y = 0f;
        if (outDir.sqrMagnitude < 0.01f) outDir = Vector3.forward;
        outDir.Normalize();

        Vector3 spawnSpot = EntranceGatePos + outDir * 9.5f;
        spawnSpot.y = terrain.SampleHeight(spawnSpot) + terrain.transform.position.y + 1.15f;

        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        player.transform.position = spawnSpot;
        Vector3 lookDir = (ZoneCenter - spawnSpot);
        lookDir.y = 0f;
        if (lookDir.sqrMagnitude > 0.01f)
        {
            player.transform.rotation = Quaternion.LookRotation(lookDir.normalized);
        }
        if (cc != null) cc.enabled = true;

        zoneBannerTimer = 4.8f;
        if (roarClip != null && distantSfxAudio != null)
        {
            distantSfxAudio.pitch = 0.68f;
            distantSfxAudio.PlayOneShot(roarClip, 0.85f * IslandDemoMenuManager.SfxVolume);
        }
        player.ShowNotification(Loc.T(
            "<color=#FF4444>💀 <b>ZOMBILAR ZONASI DARVOZASI!</b> Oldinga yuring — [N] bilan tun qilsangiz yanada dahshatli bo'ladi!</color>",
            "<color=#FF4444>💀 <b>ZOMBIE ZONE ENTRANCE!</b> Step inside — press [N] for dark night horror!</color>",
            "<color=#FF4444>💀 <b>ВХОД В ЗОНУ ЗОМБИ!</b> Идите вперёд — нажмите [N] для жуткой ночи!</color>"
        ), 5.0f);
    }

    private void InitializeHorrorZone(Terrain terrain)
    {
        ZoneReady = true;
        roarClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/RealZombie_Roar.wav");

        ZoneCenter = FindCursedZoneLocation(terrain);
        Vector3 campBase = (IslandHermitCamp.Instance != null)
            ? IslandHermitCamp.Instance.transform.position
            : new Vector3(745f, 5f, 985f);

        Vector3 towardCamp = campBase - ZoneCenter;
        towardCamp.y = 0f;
        if (towardCamp.sqrMagnitude < 0.1f) towardCamp = Vector3.forward;
        towardCamp.Normalize();

        Vector3 gatePos = ZoneCenter + towardCamp * (ZoneRadius * 0.82f);
        gatePos.y = terrain.SampleHeight(gatePos) + terrain.transform.position.y;
        EntranceGatePos = gatePos;

        BuildHorrorEnvironment(terrain, towardCamp);
        SetupHorrorAudio();
        SpawnZoneZombiePack(terrain, 10);
    }

    private Vector3 FindCursedZoneLocation(Terrain terrain)
    {
        TerrainData td = terrain.terrainData;
        Vector3 tPos = terrain.transform.position;
        Vector3 tSize = td != null ? td.size : new Vector3(2500f, 650f, 2500f);
        Vector3 islandCenter = new Vector3(tPos.x + tSize.x * 0.5f, 0f, tPos.z + tSize.z * 0.5f);
        Vector3 campBase = (IslandHermitCamp.Instance != null)
            ? IslandHermitCamp.Instance.transform.position
            : new Vector3(745f, 5f, 985f);

        Vector3 inlandDir = (islandCenter - campBase);
        inlandDir.y = 0f;
        if (inlandDir.sqrMagnitude < 1f) inlandDir = new Vector3(-0.7f, 0f, -0.7f);
        inlandDir.Normalize();

        Vector3 best = campBase + inlandDir * 200f;
        float bestScore = -99999f;

        // Oqsoqol lageridan 165m..275m masofada 100% quruq va o'rmonli vahimali vodiyni topish:
        for (int i = 0; i < 64; i++)
        {
            float angleDeg = -85f + (i % 16) * (170f / 15f);
            float dist = 165f + (i / 16) * 34f;
            Vector3 dir = Quaternion.Euler(0f, angleDeg, 0f) * inlandDir;
            Vector3 cand = campBase + dir * dist;

            if (cand.x < tPos.x + 220f || cand.x > tPos.x + tSize.x - 220f ||
                cand.z < tPos.z + 220f || cand.z > tPos.z + tSize.z - 220f)
                continue;

            float y = terrain.SampleHeight(cand) + tPos.y;
            if (y < 7.0f || y > 52.0f) continue;

            // Zona atrofidagi barcha 4 tomon quruqlikda ekanini tekshirish:
            float yN = terrain.SampleHeight(cand + new Vector3(0f, 0f, 44f)) + tPos.y;
            float yS = terrain.SampleHeight(cand + new Vector3(0f, 0f, -44f)) + tPos.y;
            float yE = terrain.SampleHeight(cand + new Vector3(44f, 0f, 0f)) + tPos.y;
            float yW = terrain.SampleHeight(cand + new Vector3(-44f, 0f, 0f)) + tPos.y;
            if (yN < 3.8f || yS < 3.8f || yE < 3.8f || yW < 3.8f) continue;

            float steep = 15f;
            if (td != null)
            {
                float nx = (cand.x - tPos.x) / tSize.x;
                float nz = (cand.z - tPos.z) / tSize.z;
                steep = td.GetSteepness(nx, nz);
            }
            if (steep > 25f) continue;

            float score = 100f - steep * 2.2f - Mathf.Abs(dist - 205f) * 0.25f - Mathf.Abs(y - 16f) * 0.5f;
            if (score > bestScore)
            {
                bestScore = score;
                best = new Vector3(cand.x, y, cand.z);
            }
        }

        best.y = terrain.SampleHeight(best) + tPos.y;
        return best;
    }

    private void BuildHorrorEnvironment(Terrain terrain, Vector3 towardCamp)
    {
        Shader urpLit = IslandAssetRegistry.TryGetShader("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Shader urpUnlit = IslandAssetRegistry.TryGetShader("Universal Render Pipeline/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");

        Material charredWoodMat = new Material(urpLit) { enableInstancing = true };
        charredWoodMat.color = new Color(0.11f, 0.09f, 0.08f);
        charredWoodMat.SetFloat("_Smoothness", 0.08f);

        Material bloodStoneMat = new Material(urpLit) { enableInstancing = true };
        bloodStoneMat.color = new Color(0.18f, 0.14f, 0.14f);
        bloodStoneMat.SetFloat("_Smoothness", 0.18f);

        Material bloodBannerMat = new Material(urpLit) { enableInstancing = true };
        bloodBannerMat.color = new Color(0.46f, 0.04f, 0.04f);
        bloodBannerMat.SetFloat("_Smoothness", 0.12f);

        Material emberGlowMat = new Material(urpUnlit);
        emberGlowMat.color = new Color(2.4f, 0.28f, 0.08f, 1f);
        if (emberGlowMat.HasProperty("_BaseColor")) emberGlowMat.SetColor("_BaseColor", new Color(2.4f, 0.28f, 0.08f, 1f));

        GameObject root = new GameObject("LaNatlangan_Zombilar_Zonasi");
        root.transform.position = ZoneCenter;

        // 1. KIRISH DARVOZASI (Cursed Horror Entrance Gate):
        Vector3 right = Vector3.Cross(Vector3.up, towardCamp).normalized;
        GameObject gateObj = new GameObject("Zombilar_Kirish_Darvozasi");
        gateObj.transform.SetParent(root.transform, false);
        gateObj.transform.position = EntranceGatePos;
        gateObj.transform.rotation = Quaternion.LookRotation(-towardCamp, Vector3.up);

        // Ikki yon qoraygan ustun va yuqori xoch to'sin:
        CreateProp(PrimitiveType.Cylinder, gateObj.transform, "Gate_Pillar_L", new Vector3(-3.3f, 2.6f, 0f), new Vector3(0.52f, 2.8f, 0.52f), Quaternion.Euler(0f, 0f, -4f), charredWoodMat, true);
        CreateProp(PrimitiveType.Cylinder, gateObj.transform, "Gate_Pillar_R", new Vector3(3.3f, 2.6f, 0f), new Vector3(0.52f, 2.8f, 0.52f), Quaternion.Euler(0f, 0f, 4f), charredWoodMat, true);
        CreateProp(PrimitiveType.Cube, gateObj.transform, "Gate_TopBeam", new Vector3(0f, 5.15f, 0f), new Vector3(8.2f, 0.42f, 0.46f), Quaternion.Euler(0f, 0f, 2.5f), charredWoodMat, false);

        // Osilib turgan qonli bayroqlar va ogohlantiruvchi nayzalar:
        CreateProp(PrimitiveType.Cube, gateObj.transform, "BloodBanner_L", new Vector3(-2.1f, 4.1f, 0.1f), new Vector3(0.55f, 1.55f, 0.05f), Quaternion.Euler(4f, 0f, -6f), bloodBannerMat, false);
        CreateProp(PrimitiveType.Cube, gateObj.transform, "BloodBanner_R", new Vector3(2.1f, 4.1f, 0.1f), new Vector3(0.55f, 1.55f, 0.05f), Quaternion.Euler(-3f, 0f, 5f), bloodBannerMat, false);

        // Kirish yonida 2 ta yonuvchi qonli-olovli mash'ala o'choqlari (Braziers):
        BuildBrazier(gateObj.transform, new Vector3(-4.4f, 0f, 1.4f), bloodStoneMat, emberGlowMat, new Color(1.0f, 0.30f, 0.08f), 19f, 5.2f);
        BuildBrazier(gateObj.transform, new Vector3(4.4f, 0f, 1.4f), bloodStoneMat, emberGlowMat, new Color(1.0f, 0.30f, 0.08f), 19f, 5.2f);

        // 2. MARKAZIY LA'NATLANGAN QURBONGОH (Cursed Blood Altar):
        GameObject altarObj = new GameObject("Cursed_Blood_Altar");
        altarObj.transform.SetParent(root.transform, false);
        altarObj.transform.position = ZoneCenter;

        CreateProp(PrimitiveType.Cylinder, altarObj.transform, "Altar_Base", new Vector3(0f, 0.35f, 0f), new Vector3(4.6f, 0.38f, 4.6f), Quaternion.identity, bloodStoneMat, true);
        CreateProp(PrimitiveType.Cube, altarObj.transform, "Altar_Slab", new Vector3(0f, 1.05f, 0f), new Vector3(2.2f, 0.95f, 1.4f), Quaternion.identity, bloodStoneMat, true);
        CreateProp(PrimitiveType.Sphere, altarObj.transform, "Altar_CrimsonCore", new Vector3(0f, 1.85f, 0f), new Vector3(0.65f, 0.85f, 0.65f), Quaternion.identity, emberGlowMat, false);

        GameObject altarLightObj = new GameObject("Altar_Horror_Light");
        altarLightObj.transform.SetParent(altarObj.transform, false);
        altarLightObj.transform.localPosition = new Vector3(0f, 2.5f, 0f);
        Light altarLight = altarLightObj.AddComponent<Light>();
        altarLight.type = LightType.Point;
        altarLight.color = new Color(1.0f, 0.14f, 0.08f);
        altarLight.range = 28f;
        altarLight.intensity = 7.5f;
        altarLight.shadows = LightShadows.None;
        flickerLights.Add(altarLight);
        flickerBaseIntensities.Add(7.5f);

        // Markaz atrofida 6 ta qiya qora qoya ustunlari:
        for (int p = 0; p < 6; p++)
        {
            float ang = (p / 6f) * Mathf.PI * 2f;
            Vector3 pWorld = ZoneCenter + new Vector3(Mathf.Cos(ang) * 9.5f, 0f, Mathf.Sin(ang) * 9.5f);
            pWorld.y = terrain.SampleHeight(pWorld) + terrain.transform.position.y;
            float h = Random.Range(3.2f, 4.8f);
            Quaternion rot = Quaternion.LookRotation((ZoneCenter - pWorld).normalized) * Quaternion.Euler(Random.Range(-14f, -6f), Random.Range(-15f, 15f), 0f);
            GameObject mono = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mono.name = "Cursed_Monolith_" + p;
            mono.transform.SetParent(root.transform, true);
            mono.transform.position = pWorld + Vector3.up * (h * 0.42f);
            mono.transform.rotation = rot;
            mono.transform.localScale = new Vector3(Random.Range(0.95f, 1.35f), h, Random.Range(0.85f, 1.25f));
            mono.GetComponent<Renderer>().sharedMaterial = bloodStoneMat;
        }

        // 3. ZONA BO'YLAB QORAYGAN O'LIK DARAXTLAR VA OGOHLANTIRISH QOZIQLARI:
        Random.State prevState = Random.state;
        Random.InitState(66613);
        for (int s = 0; s < 26; s++)
        {
            float ang = (s / 26f) * Mathf.PI * 2f + Random.Range(-0.12f, 0.12f);
            float r = (s < 14) ? Random.Range(ZoneRadius * 0.72f, ZoneRadius * 0.94f) : Random.Range(15f, ZoneRadius * 0.65f);
            Vector3 pos = ZoneCenter + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
            if (Vector3.Distance(pos, EntranceGatePos) < 9.5f) continue;

            pos.y = terrain.SampleHeight(pos) + terrain.transform.position.y;
            if (pos.y < 2.5f) continue;

            if (s % 2 == 0)
            {
                // Qiyshaygan xoch/qoziq totemi:
                GameObject stake = new GameObject("Horror_Totem_" + s);
                stake.transform.SetParent(root.transform, true);
                stake.transform.position = pos;
                stake.transform.rotation = Quaternion.Euler(Random.Range(-10f, 10f), Random.Range(0f, 360f), Random.Range(-12f, 12f));
                CreateProp(PrimitiveType.Cylinder, stake.transform, "Pole", new Vector3(0f, 1.55f, 0f), new Vector3(0.20f, 1.7f, 0.20f), Quaternion.identity, charredWoodMat, false);
                CreateProp(PrimitiveType.Cube, stake.transform, "CrossBar", new Vector3(0f, 2.35f, 0f), new Vector3(1.45f, 0.16f, 0.16f), Quaternion.Euler(0f, 0f, Random.Range(-14f, 14f)), charredWoodMat, false);
                if (s % 6 == 0)
                {
                    CreateProp(PrimitiveType.Cube, stake.transform, "Rag", new Vector3(0.35f, 1.85f, 0f), new Vector3(0.28f, 0.82f, 0.04f), Quaternion.identity, bloodBannerMat, false);
                }
            }
            else
            {
                // Kuygan o'lik daraxt tanasi va quruq shoxlar:
                GameObject deadTree = new GameObject("Dead_Cursed_Tree_" + s);
                deadTree.transform.SetParent(root.transform, true);
                deadTree.transform.position = pos;
                deadTree.transform.rotation = Quaternion.Euler(Random.Range(-7f, 7f), Random.Range(0f, 360f), Random.Range(-7f, 7f));
                float trunkH = Random.Range(4.5f, 7.2f);
                CreateProp(PrimitiveType.Cylinder, deadTree.transform, "Trunk", new Vector3(0f, trunkH * 0.5f, 0f), new Vector3(0.45f, trunkH * 0.5f, 0.45f), Quaternion.identity, charredWoodMat, true);
                CreateProp(PrimitiveType.Cylinder, deadTree.transform, "BranchA", new Vector3(0.75f, trunkH * 0.72f, 0f), new Vector3(0.16f, 1.4f, 0.16f), Quaternion.Euler(0f, 0f, -46f), charredWoodMat, false);
                CreateProp(PrimitiveType.Cylinder, deadTree.transform, "BranchB", new Vector3(-0.65f, trunkH * 0.80f, 0.25f), new Vector3(0.14f, 1.25f, 0.14f), Quaternion.Euler(22f, 0f, 42f), charredWoodMat, false);
            }
        }
        Random.state = prevState;

        // 4. YER BO'YLAB SUDRALUVCHI VAHIMALI TUMAN VA CHO'G' ZARRALARI:
        BuildGroundHorrorMist(root.transform);
    }

    private void BuildBrazier(Transform parent, Vector3 localPos, Material stoneMat, Material emberMat, Color lightCol, float range, float intensity)
    {
        GameObject b = new GameObject("Horror_Brazier");
        b.transform.SetParent(parent, false);
        b.transform.localPosition = localPos;

        CreateProp(PrimitiveType.Cylinder, b.transform, "Stand", new Vector3(0f, 0.75f, 0f), new Vector3(0.48f, 0.78f, 0.48f), Quaternion.identity, stoneMat, true);
        CreateProp(PrimitiveType.Cylinder, b.transform, "Bowl", new Vector3(0f, 1.45f, 0f), new Vector3(0.88f, 0.22f, 0.88f), Quaternion.identity, stoneMat, false);
        CreateProp(PrimitiveType.Sphere, b.transform, "FlameCore", new Vector3(0f, 1.72f, 0f), new Vector3(0.48f, 0.62f, 0.48f), Quaternion.identity, emberMat, false);

        GameObject lo = new GameObject("Brazier_Light");
        lo.transform.SetParent(b.transform, false);
        lo.transform.localPosition = new Vector3(0f, 2.25f, 0f);
        Light l = lo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = lightCol;
        l.range = range;
        l.intensity = intensity;
        l.shadows = LightShadows.None;
        flickerLights.Add(l);
        flickerBaseIntensities.Add(intensity);
    }

    private void BuildGroundHorrorMist(Transform parent)
    {
        GameObject mistObj = new GameObject("Cursed_Ground_Mist");
        mistObj.transform.SetParent(parent, false);
        mistObj.transform.localPosition = new Vector3(0f, 1.8f, 0f);

        ParticleSystem ps = mistObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(7.0f, 11.0f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.75f);
        main.startSize = new ParticleSystem.MinMaxCurve(9.0f, 16.0f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.16f, 0.04f, 0.05f, 0.22f),
            new Color(0.08f, 0.09f, 0.11f, 0.20f));
        main.maxParticles = 44;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var em = ps.emission;
        em.rateOverTime = 5.5f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = ZoneRadius * 0.75f;
        shape.rotation = new Vector3(90f, 0f, 0f);

        var colLife = ps.colorOverLifetime;
        colLife.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(new Color(0.20f, 0.05f, 0.06f), 0f), new GradientColorKey(new Color(0.10f, 0.08f, 0.10f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.24f, 0.28f), new GradientAlphaKey(0.18f, 0.72f), new GradientAlphaKey(0f, 1f) }
        );
        colLife.color = grad;

        ParticleSystemRenderer pr = mistObj.GetComponent<ParticleSystemRenderer>();
        Shader softSh = IslandAssetRegistry.TryGetShader("Custom/SoftParticleURP")
                     ?? Shader.Find("Custom/SoftParticleURP")
                     ?? IslandAssetRegistry.TryGetShader("Universal Render Pipeline/Particles/Unlit")
                     ?? Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (softSh != null)
        {
            Material mistMat = new Material(softSh);
            mistMat.color = new Color(1f, 1f, 1f, 0.45f);
            pr.sharedMaterial = mistMat;
        }
    }

    private static void CreateProp(PrimitiveType type, Transform parent, string name, Vector3 localPos, Vector3 localScale, Quaternion localRot, Material mat, bool keepCollider)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;
        go.transform.localScale = localScale;
        Renderer r = go.GetComponent<Renderer>();
        if (r != null)
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        if (!keepCollider)
        {
            Collider c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
        }
    }

    private void SpawnZoneZombiePack(Terrain terrain, int count)
    {
        string bloodBookHead = "Assets/BookHeadMonster/URP/Prefabs/BookHeadMonster_withBlood.prefab";
        string readyBookHead = "Assets/prefab/Ready_Zombie_BookHead.prefab";
        string[] standardZombies =
        {
            "Assets/Zombie/Prefabs/Zombie1.prefab",
            "Assets/Zombie/Prefabs/Zombie2.prefab",
            "Assets/Zombie/Prefabs/Zombie3.prefab"
        };

        for (int i = 0; i < count; i++)
        {
            IslandMonsterAI.ZombieArchetype role;
            string prefabPath;

            if (i < 2)
            {
                role = IslandMonsterAI.ZombieArchetype.AlphaBrute;
                prefabPath = bloodBookHead;
            }
            else if (i < 6)
            {
                role = IslandMonsterAI.ZombieArchetype.FeralRunner;
                prefabPath = standardZombies[i % standardZombies.Length];
            }
            else
            {
                role = IslandMonsterAI.ZombieArchetype.Stalker;
                prefabPath = (i % 3 == 0) ? readyBookHead : standardZombies[i % standardZombies.Length];
            }

            GameObject pref = IslandAssetRegistry.Load<GameObject>(prefabPath);
            if (pref == null && prefabPath == bloodBookHead)
                pref = IslandAssetRegistry.Load<GameObject>(readyBookHead);
            if (pref == null)
                pref = IslandAssetRegistry.Load<GameObject>(standardZombies[0]);
            if (pref == null) continue;

            // Zombilarni kirish darvozasidan bir oz ichkarida tarqatib joylashtirish (dramatik kadr uchun!):
            Vector3 spawnPos = ZoneCenter;
            for (int attempt = 0; attempt < 18; attempt++)
            {
                float rad = (role == IslandMonsterAI.ZombieArchetype.AlphaBrute)
                    ? Random.Range(6f, 22f)
                    : Random.Range(14f, ZoneRadius * 0.72f);
                float ang = Random.Range(0f, Mathf.PI * 2f);
                Vector3 cand = ZoneCenter + new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
                if (Vector3.Distance(cand, EntranceGatePos) < 16f) continue;

                float y = terrain.SampleHeight(cand) + terrain.transform.position.y;
                if (y < 2.2f) continue;
                spawnPos = new Vector3(cand.x, y + 0.08f, cand.z);
                break;
            }

            GameObject obj = Instantiate(pref, spawnPos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            obj.name = $"CursedZone_{role}_{i + 1}";

            IslandMonsterAI ai = obj.GetComponent<IslandMonsterAI>();
            if (ai == null) ai = obj.AddComponent<IslandMonsterAI>();
            ai.isCursedZoneResident = true;
            ai.homeZoneCenter = ZoneCenter;
            ai.homeZoneRadius = ZoneRadius - 6f;
            ai.detectionRadius = 46f;
            ai.ConfigureArchetype(role);
            zoneZombies.Add(ai);
        }
    }

    private void MaintainZoneZombiePack(float distPlayerToCenter)
    {
        respawnCheckTimer -= Time.deltaTime;
        if (respawnCheckTimer > 0f) return;
        respawnCheckTimer = 28f;

        int alive = 0;
        for (int i = zoneZombies.Count - 1; i >= 0; i--)
        {
            if (zoneZombies[i] == null || zoneZombies[i].currentState == IslandMonsterAI.MonsterState.Dead)
            {
                zoneZombies.RemoveAt(i);
            }
            else
            {
                alive++;
            }
        }

        if (alive < 5 && distPlayerToCenter > 36f && Terrain.activeTerrain != null)
        {
            SpawnZoneZombiePack(Terrain.activeTerrain, Mathf.Min(4, 10 - alive));
        }
    }

    private void UpdateFlickerLights(float distToCenter)
    {
        bool lightsActive = distToCenter < ZoneRadius + 75f;
        for (int i = 0; i < flickerLights.Count; i++)
        {
            Light l = flickerLights[i];
            if (l == null) continue;
            if (l.enabled != lightsActive) l.enabled = lightsActive;
            if (!lightsActive) continue;

            float wave = 0.84f + 0.16f * Mathf.Sin(Time.time * (5.2f + i * 1.7f)) * Mathf.Cos(Time.time * 2.9f + i);
            l.intensity = flickerBaseIntensities[i] * wave;
        }
    }

    private void SetupHorrorAudio()
    {
        droneAudio = gameObject.AddComponent<AudioSource>();
        droneAudio.spatialBlend = 0f;
        droneAudio.loop = true;
        droneAudio.volume = 0f;
        generatedDroneClip = BuildProceduralHorrorDroneClip();
        droneAudio.clip = generatedDroneClip;
        droneAudio.Play();

        distantSfxAudio = gameObject.AddComponent<AudioSource>();
        distantSfxAudio.spatialBlend = 0f;
        distantSfxAudio.loop = false;
        distantSfxAudio.volume = 0.65f;
    }

    private static AudioClip BuildProceduralHorrorDroneClip()
    {
        int sampleRate = 22050;
        int length = sampleRate * 4;
        float[] data = new float[length];
        for (int i = 0; i < length; i++)
        {
            float t = (float)i / sampleRate;
            float env = 0.82f + 0.18f * Mathf.Sin(t * Mathf.PI * 0.5f);
            float sub = Mathf.Sin(2f * Mathf.PI * 44f * t) * 0.34f
                      + Mathf.Sin(2f * Mathf.PI * 65.5f * t) * 0.22f
                      + Mathf.Sin(2f * Mathf.PI * 98f * t + Mathf.Sin(t * 1.5f)) * 0.12f;
            float wind = (Mathf.PerlinNoise(t * 2.4f, 0.3f) - 0.5f) * 0.24f;
            data[i] = Mathf.Clamp((sub + wind) * env * 0.45f, -0.8f, 0.8f);
        }
        AudioClip clip = AudioClip.Create("HorrorZoneDrone", length, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private void UpdateHorrorAudio(float blend)
    {
        if (droneAudio != null)
        {
            droneAudio.volume = blend * 0.42f * IslandDemoMenuManager.SfxVolume;
        }

        if (blend > 0.35f && roarClip != null && distantSfxAudio != null)
        {
            distantRoarTimer -= Time.deltaTime;
            if (distantRoarTimer <= 0f)
            {
                distantRoarTimer = Random.Range(11f, 20f);
                distantSfxAudio.pitch = Random.Range(0.62f, 0.84f);
                distantSfxAudio.PlayOneShot(roarClip, 0.30f * blend * IslandDemoMenuManager.SfxVolume);
            }
        }
    }

    void OnGUI()
    {
        if (IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen) return;

        if (bannerBgTex == null)
        {
            bannerBgTex = IslandUiShared.MakeTex(new Color(0.06f, 0.01f, 0.02f, 0.78f));
            bannerTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 23,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                richText = true
            };
            bannerTitleStyle.normal.textColor = new Color(1.0f, 0.26f, 0.22f);

            bannerSubStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                richText = true
            };
            bannerSubStyle.normal.textColor = new Color(0.95f, 0.82f, 0.76f);
        }

        if (cinemaToastTimer > 0f && !string.IsNullOrEmpty(cinemaToastText))
        {
            float a = Mathf.Clamp01(cinemaToastTimer / 0.6f);
            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, a);
            Rect r = new Rect((Screen.width - 480f) * 0.5f, 18f, 480f, 32f);
            GUI.DrawTexture(r, bannerBgTex);
            GUI.Label(r, cinemaToastText, bannerSubStyle);
            GUI.color = prev;
        }

        if (IsCinemaHudHidden) return;

        if (zoneBannerTimer > 0f)
        {
            float alpha = Mathf.Clamp01(zoneBannerTimer / 0.8f);
            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            float bw = Mathf.Min(640f, Screen.width - 40f);
            float bx = (Screen.width - bw) * 0.5f;
            float by = 56f;
            GUI.DrawTexture(new Rect(bx, by, bw, 64f), bannerBgTex);
            GUI.color = new Color(0.88f, 0.12f, 0.10f, 0.85f * alpha);
            GUI.DrawTexture(new Rect(bx, by, bw, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(bx, by + 62f, bw, 2f), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 1f, 1f, alpha);

            GUI.Label(new Rect(bx, by + 6f, bw, 30f),
                Loc.T("☠️  LA'NATLANGAN O'LIKLAR O'RMONI  ☠️",
                      "☠️  CURSED DEAD FOREST  ☠️",
                      "☠️  ПРОКЛЯТЫЙ ЛЕС МЕРТВЕЦОВ  ☠️"), bannerTitleStyle);
            GUI.Label(new Rect(bx, by + 35f, bw, 22f),
                Loc.T("Zombilar Zonasi — Vahshiy yuguruvchilar va Qonli Boss hududi!",
                      "Zombie Zone — Feral Runners and Alpha Brute territory!",
                      "Зона Зомби — территория диких бегунов и Кровавого Босса!"), bannerSubStyle);
            GUI.color = prev;
        }
    }
}
