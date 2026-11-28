using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Kema Halokati va Kirish Kinematikasi (Shipwreck Intro & Ocean Voyage Manager).
/// - O'yin boshlanganda o'yinchi TO'G'RIDAN-TO'G'RI KEMA USTIDA (Cheksiz ochiq dengizda) boshlaydi!
/// - Kema sokin moviy okean bo'ylab to'liq 30 DAQIQA (1800 soniya) suzib boradi.
/// - O'yinchi kemani shturvaldan boshqarishi [E], palubada erkin yurishi [W,A,S,D] va sakrashi [Space] mumkin.
/// - [Space] tugmasi kinematikani aslo to'xtatmaydi, faqat personaj sakrashi uchun xizmat qiladi.
/// - Agar o'yinchi kutishni xohlamasa, [B] (Bo'ron) tugmasini bosib bo'ron va to'lqinni darhol chaqirishi mumkin.
/// - 30 daqiqa to'lgach (yoki [B] bosilgach), bahaybat to'lqin kemani urib ag'daradi.
/// - Qahramonimiz baland, quruq, go'zal orol sohilidagi qumda ko'zini ochadi (orol hech qachon suv ostida qolmaydi!).
/// - Kema qirg'oq bo'yida to'xtaydi va unga chiqish uchun maxsus trap va [F2] tugmasi ishlaydi!
/// - [F1] tugmasi: Kema sayohatini istalgan vaqtda qaytadan boshlash.
/// - [F2] tugmasi: Kema palubasi va orol sohili o'rtasida o'tish (chiqish / tushish).
/// </summary>
public class ShipwreckIntroManager : MonoBehaviour
{
    public static ShipwreckIntroManager Instance { get; private set; }

    [Header("Asosiy Ob'ektlar")]
    public GameObject shipObject;
    public GameObject oceanObject;
    public FirstPersonPlayerController player;
    public ShipFloatingPhysics shipPhysics;

    [Header("Holat va Sayohat Vaqti")]
    public bool isCinematicPlaying = false;
    public bool isVoyageOrCrashFogActive { get; private set; } = false;
    private Terrain hiddenVoyageTerrain;
    private bool savedTerrainHeightmap = true;
    private bool savedTerrainFoliage = true;
    public float calmVoyageDuration = 1800.0f; // Sokin dengiz sayohati (To'liq 30 daqiqa = 1800 soniya)
    public float screenFadeAlpha = 0f;
    [Header("Beach Wake-Up Cinematic Animation")]
    public float eyelidCloseAmount = 0.0f; // 1.0 = qovoqlar to'liq yumuq, 0.0 = to'liq ochiq
    public float eyeBlurAmount = 0.0f;     // Bosh aylanishi va ko'z xiraligi
    public bool isWakingUpOnBeach = false;
    private string cinematicMessage = "";
    private GUIStyle cachedCinematicMsgStyle;
    private Renderer oceanRenderer;
    private Vector2 waterUvOffset = Vector2.zero;

    [Header("Dam Olish va Halokat")]
    public bool hasPlayerRestedOnSofa = false;
    public float postRestDelay = 75.0f; // 1-2 minut (75 soniya)

    public void OnPlayerRestedOnSofa()
    {
        hasPlayerRestedOnSofa = true;
    }

    [Header("Ovozlar")]
    public AudioClip oceanAmbienceClip;
    public AudioClip thunderClip;
    public AudioClip waveCrashClip;
    private AudioSource oceanAudio;
    private AudioSource sfxAudio;
    private AudioSource shipCrashAudio;
    private AudioSource stormWindAudio;
    private AudioSource stormRainAudio;

    private AudioClip shipRamCrashClip;
    private AudioClip shipDestroyedClip;
    private AudioClip shipWoodCreakClip;
    private AudioClip shipImpactSmashClip;
    private AudioClip shipHullHitClip;
    private AudioClip shipWoodCrack1Clip;
    private AudioClip shipWoodCrack2Clip;
    private AudioClip shipPlankBreak1Clip;
    private AudioClip shipPlankBreak2Clip;
    private AudioClip stormWindClip;
    private AudioClip stormRainClip;

    // Bo'ron komponentlari:
    private Light mainSunLight;
    private Color originalSunColor;
    private float originalSunIntensity;
    private ParticleSystem rainParticles;

    // Ochiq dengiz boshlang'ich koordinatasi (Orol sohilidan 1300 metr uzoqda, chuqur okean o'rtasida):
    public Vector3 openOceanStartPos = new Vector3(830.0f, -0.45f, 2500.0f);

    // Kemaning baland orol sohilidagi halokat koordinatasi (Qirg'oq riffida, palubasi suvdan baland va quruq):
    public Vector3 beachShipPos = new Vector3(830.0f, 1.35f, 1170.0f);
    public Quaternion beachShipRot = Quaternion.Euler(4.5f, -148.0f, 8.5f);

    // O'yinchining sohil qumida uyg'onish nuqtasi (Baland, mutlaqo quruq oltinrang sohil qumi Y >= 3.2m):
    public Vector3 beachWakePos = new Vector3(785.0f, 3.6f, 1075.0f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void PurgeAccidentalSceneDuplicates()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid() || !activeScene.isLoaded) return;

        GameObject[] roots = activeScene.GetRootGameObjects();
        HashSet<string> rootNames = new HashSet<string>(roots.Length);
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] != null) rootNames.Add(roots[i].name);
        }

        bool hasCoreDuplicate = rootNames.Contains("Orol_Yelkanli_Kemasi (1)")
                             || rootNames.Contains("FirstPerson_Player (1)")
                             || rootNames.Contains("Orol_Terrain (1)")
                             || rootNames.Contains("Kema_Halokati_Tizimi (1)");
        if (!hasCoreDuplicate) return;

        int removed = 0;
        for (int i = 0; i < roots.Length; i++)
        {
            GameObject go = roots[i];
            if (go == null) continue;

            string baseName = null;
            if (go.name.EndsWith(" (1)")) baseName = go.name.Substring(0, go.name.Length - 4);
            else if (go.name.EndsWith(" (2)")) baseName = go.name.Substring(0, go.name.Length - 4);

            if (!string.IsNullOrEmpty(baseName) && rootNames.Contains(baseName))
            {
                go.SetActive(false);
                Destroy(go);
                removed++;
            }
        }

        if (removed > 0)
        {
            Debug.Log($"[ShipwreckIntroManager] Removed {removed} accidental duplicate root scene objects.");
        }
    }

    void Awake()
    {
        PurgeAccidentalSceneDuplicates();
        if (gameObject.name.EndsWith(" (1)") || gameObject.name.EndsWith(" (2)"))
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
            return;
        }
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        calmVoyageDuration = 60.0f; // 60 soniya (1 daqiqa) sokin suzish, so'ngra tabiiy bo'ron va halokat
    }

    public static Vector3 EnsureDryBeachPosition(Vector3 targetPos, Vector3 inlandDir, float minDryY = 3.0f)
    {
        Vector3 pos = targetPos;
        float y = SampleIslandElevation(pos.x, pos.z);
        int maxSteps = 40;
        while (y < minDryY && maxSteps-- > 0)
        {
            pos += inlandDir * 1.5f; // Suvdan uzoqroqqa, quruq qumloq ichkariga siljitish
            y = SampleIslandElevation(pos.x, pos.z);
        }
        pos.y = y;
        return pos;
    }

    public void UpdateBeachCoordinates()
    {
        Terrain t = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (t != null)
        {
            Vector3 beach = FindBeachShorePosition(t);
            beachWakePos = beach;

            // Kema sayozlikdagi rifda, palubasi to'lqinlardan baland va quruq holatda sohilga qarab yonboshlab o'tiradi:
            beachShipPos = new Vector3(830.0f, 1.35f, 1170.0f);
            beachShipRot = Quaternion.Euler(4.5f, -148.0f, 8.5f);
        }
        else
        {
            beachWakePos = new Vector3(785.0f, 3.6f, 1075.0f);
            beachShipPos = new Vector3(830.0f, 1.35f, 1170.0f);
            beachShipRot = Quaternion.Euler(4.5f, -148.0f, 8.5f);
        }
    }

    public static Vector3 FindBeachShorePosition(Terrain terrain)
    {
        Vector3 defaultBeach = new Vector3(788.0f, 3.5f, 1075.0f);
        if (terrain == null) return defaultBeach;

        Vector3 terrainPos = terrain.transform.position;
        // Kema halokatga uchragan joyga qaragan quruq sohil qumi (X=788, Z=1075):
        Vector3 beachPos = new Vector3(788.0f, 0f, 1075.0f);
        float y = terrain.SampleHeight(beachPos) + terrainPos.y;
        if (y < 2.5f || y > 15f)
        {
            beachPos = EnsureDryBeachPosition(beachPos, new Vector3(-0.40f, 0f, -0.91f).normalized, 3.2f);
        }
        else
        {
            beachPos.y = y;
        }
        return beachPos;
    }

    void Start()
    {
        player = FirstPersonPlayerController.Instance ?? FindAnyObjectByType<FirstPersonPlayerController>();
        FindSunLight();
        SetupShipAndOcean();
        UpdateBeachCoordinates();

        // Ufq masofasini tuman devorini to'liq qamrab oladigan qilib sozlaymiz:
        if (Camera.main != null)
        {
            Camera.main.farClipPlane = 2600f;
        }

        // Agar avval saqlangan o'yin mavjud bo'lsa, o'yinchi "DAVOM ETTIRISH" orqali o'zining saqlangan joyidan boshlaydi!
        // Yangi kema sayohati faqat saqlangan o'yin bo'lmaganda yoki "Boshidan o'ynash" tanlanganda boshlanadi:
        if (!IslandSaveSystem.HasSavedGame())
        {
            StartCoroutine(FullGameIntroVoyageRoutine());
        }
        else
        {
            SetShipGroundedOnBeach();
        }
    }

    void FindSunLight()
    {
        GameObject sunObj = GameObject.Find("Directional Light");
        if (sunObj != null)
        {
            mainSunLight = sunObj.GetComponent<Light>();
            if (mainSunLight != null)
            {
                originalSunColor = mainSunLight.color;
                originalSunIntensity = mainSunLight.intensity;
            }
        }
    }

    public void SetupShipAndOcean()
    {
        // 0. Baland, quruq orol va chuqur dengiz relyefini tekshirish (Suv orolni qoplamasligi uchun):
        EnsureRadialIslandAtRuntime();

        // 1. To'lqinli Okean Suvini yaratish yoki yangilash (10,000m x 10,000m bepoyon okean):
        if (oceanObject == null) oceanObject = GameObject.Find("Okean_Suvi");

        if (oceanObject == null)
        {
            oceanObject = new GameObject("Okean_Suvi");
        }

        // RealisticOceanWater (3D Gerstner Wave & Dual-layer Ocean) komponentini ulash:
        RealisticOceanWater row = oceanObject.GetComponent<RealisticOceanWater>();
        if (row == null) row = oceanObject.AddComponent<RealisticOceanWater>();
        row.SetupRealisticOcean();

        oceanRenderer = oceanObject.GetComponent<Renderer>();

        // To'qnashuvni o'chirish (o'yinchi va kema suvda erkin harakatlanishi uchun):
        Collider oceanCol = oceanObject.GetComponent<Collider>();
        if (oceanCol != null) Destroy(oceanCol);

        // 1.1. Tiniq dengizdagi baliqlar to'dasi va akula (Ocean Life & Ecosystem):
        OceanLifeManager.EnsureOceanLife();

        // 2. Kema ob'ektini tekshirish:
        if (shipObject == null)
        {
            shipObject = GameObject.Find("Orol_Yelkanli_Kemasi");
        }

        if (shipObject == null)
        {
            GameObject shipPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Nokobot/ColonialShip/02_Prefabs/Colonial Ship.prefab");
            if (shipPrefab != null)
            {
                shipObject = Instantiate(shipPrefab, openOceanStartPos, Quaternion.Euler(0f, 180f, 0f));
                shipObject.name = "Orol_Yelkanli_Kemasi";
            }
        }

        if (shipObject != null)
        {
            shipPhysics = shipObject.GetComponent<ShipFloatingPhysics>();
            if (shipPhysics == null) shipPhysics = shipObject.AddComponent<ShipFloatingPhysics>();
            shipPhysics.enabled = true;
            shipPhysics.isSailing = true;
            shipPhysics.sailSpeed = 4.2f;

            ShipWalkableDeck deck = shipObject.GetComponent<ShipWalkableDeck>();
            if (deck == null) deck = shipObject.AddComponent<ShipWalkableDeck>();
            deck.EnsureDeckColliders();

            // Ekranda ko'ndalang osilib turuvchi xunuk arqonlarni ("Ropes") va havoda muallaq uchburchak yelkanlarni ("Jib_back_sails") o'chirish:
            Transform ropes = shipObject.transform.Find("Ropes");
            if (ropes != null) ropes.gameObject.SetActive(false);
            Transform jibSails = shipObject.transform.Find("Jib_back_sails");
            if (jibSails != null) jibSails.gameObject.SetActive(false);
            foreach (Transform ch in shipObject.GetComponentsInChildren<Transform>(true))
            {
                if (ch != null && (ch.name.Equals("Ropes", System.StringComparison.OrdinalIgnoreCase) ||
                                   ch.name.Equals("Jib_back_sails", System.StringComparison.OrdinalIgnoreCase)))
                {
                    ch.gameObject.SetActive(false);
                }
            }

            // Kema yelkanlarining shamolda to'lqinlanishi va jonli harakati (Sail fluttering & billowing):
            ShipSailsWindMotion sailsMotion = shipObject.GetComponent<ShipSailsWindMotion>();
            if (sailsMotion == null) sailsMotion = shipObject.AddComponent<ShipSailsWindMotion>();
            sailsMotion.InitializeSails();

            if (!isCinematicPlaying)
            {
                ApplyShipwreckDamageAndDebris(shipObject);
            }
        }

        // Boshlang'ich okean koordinatasini kema tagiga o'rnatish:
        Vector3 initialCenter = (shipObject != null) ? shipObject.transform.position : ((player != null) ? player.transform.position : Vector3.zero);
        oceanObject.transform.position = new Vector3(initialCenter.x, 0.0f, initialCenter.z);

        SetupRainParticles();
    }

    void SetupRainParticles()
    {
        if (rainParticles == null)
        {
            GameObject rainObj = new GameObject("Storm_Rain_FX");
            rainObj.transform.SetParent(transform);
            rainParticles = rainObj.AddComponent<ParticleSystem>();
            var main = rainParticles.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = 0.9f;
            main.startSpeed = 35f;
            main.startSize = 0.08f;
            main.startColor = new Color(0.75f, 0.85f, 0.95f, 0.65f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = rainParticles.emission;
            emission.rateOverTime = 850f;

            var shape = rainParticles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(50f, 1f, 50f);

            var vel = rainParticles.velocityOverLifetime;
            vel.enabled = true;
            vel.x = -8f;
            vel.y = -32f;
            vel.z = -12f;

            rainObj.SetActive(false);
        }

        // Ovoz manbalarini yuklash va sozlash:
        if (oceanAmbienceClip == null) oceanAmbienceClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_OceanWaves.ogg")
                                                        ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/OceanAmbience.wav");
        if (thunderClip == null) thunderClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Thunder.ogg")
                                            ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/ThunderRumble.wav");
        if (waveCrashClip == null) waveCrashClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_WaveCrash.ogg")
                                                ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/TreeFall.wav");
        if (oceanAudio == null)
        {
            oceanAudio = GetComponent<AudioSource>();
            if (oceanAudio == null) oceanAudio = gameObject.AddComponent<AudioSource>();
            oceanAudio.playOnAwake = false;
            oceanAudio.loop = true;
            oceanAudio.volume = 0f;
            oceanAudio.spatialBlend = 0f;
            if (oceanAmbienceClip != null)
            {
                oceanAudio.clip = oceanAmbienceClip;
            }
        }
        // Orol ichida (o'rmon va quruqlikda) fon audiosi aslo yangramasligi uchun to'xtatish:
        if (oceanAudio != null)
        {
            oceanAudio.Stop();
            oceanAudio.volume = 0f;
        }
        foreach (AudioSource a in GetComponents<AudioSource>())
        {
            if (a != null && a.clip == oceanAmbienceClip)
            {
                a.Stop();
                a.volume = 0f;
            }
        }

        if (sfxAudio == null)
        {
            sfxAudio = gameObject.AddComponent<AudioSource>();
            sfxAudio.playOnAwake = false;
            sfxAudio.spatialBlend = 0f;
            sfxAudio.volume = 1.0f;
        }

        if (shipCrashAudio == null)
        {
            shipCrashAudio = gameObject.AddComponent<AudioSource>();
            shipCrashAudio.playOnAwake = false;
            shipCrashAudio.spatialBlend = 0f;
            shipCrashAudio.volume = 1.0f;
        }

        shipRamCrashClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ShipRamCrash.ogg");
        shipDestroyedClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ShipDestroyed.ogg");
        shipWoodCreakClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ShipWoodCreak.ogg");
        shipImpactSmashClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ShipImpactSmash.ogg");
        shipHullHitClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ShipHullHit.ogg");
        shipWoodCrack1Clip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ShipWoodCrack_1.ogg");
        shipWoodCrack2Clip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ShipWoodCrack_2.ogg");
        shipPlankBreak1Clip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ShipPlankBreak_1.ogg");
        shipPlankBreak2Clip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ShipPlankBreak_2.ogg");
        stormWindClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_WindLoop.ogg");
        stormRainClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_RainLoop.mp3");

        if (stormWindAudio == null)
        {
            stormWindAudio = gameObject.AddComponent<AudioSource>();
            stormWindAudio.playOnAwake = false;
            stormWindAudio.loop = true;
            stormWindAudio.spatialBlend = 0f;
            stormWindAudio.volume = 0f;
            if (stormWindClip != null) stormWindAudio.clip = stormWindClip;
        }

        if (stormRainAudio == null)
        {
            stormRainAudio = gameObject.AddComponent<AudioSource>();
            stormRainAudio.playOnAwake = false;
            stormRainAudio.loop = true;
            stormRainAudio.spatialBlend = 0f;
            stormRainAudio.volume = 0f;
            if (stormRainClip != null) stormRainAudio.clip = stormRainClip;
        }
    }

    private void PlayShipCrashSfx(AudioClip clip, float volume, float pitchMin = 0.92f, float pitchMax = 1.08f)
    {
        if (clip == null) return;
        AudioSource target = shipCrashAudio != null ? shipCrashAudio : sfxAudio;
        if (target == null) return;
        target.pitch = Random.Range(pitchMin, pitchMax);
        target.PlayOneShot(clip, Mathf.Clamp01(volume) * IslandDemoMenuManager.SfxVolume);
    }

    private void UpdateStormLoop(AudioSource src, float targetVol, float rampRate)
    {
        if (src == null || src.clip == null) return;
        if (targetVol > 0.005f && !src.isPlaying) src.Play();
        src.volume = Mathf.MoveTowards(src.volume, targetVol, Time.deltaTime * rampRate);
        if (targetVol <= 0.001f && src.volume <= 0.005f && src.isPlaying)
        {
            src.volume = 0f;
            src.Stop();
        }
    }

    private void StopStormLoops()
    {
        if (stormWindAudio != null)
        {
            stormWindAudio.Stop();
            stormWindAudio.volume = 0f;
        }
        if (stormRainAudio != null)
        {
            stormRainAudio.Stop();
            stormRainAudio.volume = 0f;
        }
    }

    void Update()
    {
        if (player == null) player = FirstPersonPlayerController.Instance ?? FindAnyObjectByType<FirstPersonPlayerController>();

        // Kinematika o'ynamayotgan bo'lsa (personaj orolda yursa), ShipwreckIntroManager okean va bo'ron ovozi mutlaqo o'chirilgan bo'lsin:
        if (!isCinematicPlaying)
        {
            if (oceanAudio != null && oceanAudio.isPlaying)
            {
                oceanAudio.Stop();
                oceanAudio.volume = 0f;
            }
            StopStormLoops();
        }

        // [F1] — Sayohatni qaytadan boshlash:
        if (Input.GetKeyDown(KeyCode.F1) && !isCinematicPlaying)
        {
            StopAllCoroutines();
            StartCoroutine(FullGameIntroVoyageRoutine());
        }

        // [F2] — Kema palubasiga chiqish yoki orol sohiliga tushish:
        if (Input.GetKeyDown(KeyCode.F2))
        {
            TogglePlayerShipBoarding();
        }
    }

    private static readonly Color StormFogColor = new Color(0.07f, 0.10f, 0.15f);

    private static void ApplyIntroFog(FogMode mode, Color color, float density)
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = mode;
        RenderSettings.fogColor = color;
        RenderSettings.fogDensity = density;
    }

    public void SetIslandVisualsHiddenForVoyage(bool hide)
    {
        isVoyageOrCrashFogActive = hide;
        if (hide)
        {
            Terrain t = hiddenVoyageTerrain != null ? hiddenVoyageTerrain : (Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>());
            if (t != null)
            {
                if (hiddenVoyageTerrain != t)
                {
                    savedTerrainHeightmap = t.drawHeightmap;
                    savedTerrainFoliage = t.drawTreesAndFoliage;
                    hiddenVoyageTerrain = t;
                }
                t.drawHeightmap = false;
                t.drawTreesAndFoliage = false;
            }
        }
        else
        {
            if (hiddenVoyageTerrain != null)
            {
                hiddenVoyageTerrain.drawHeightmap = savedTerrainHeightmap;
                hiddenVoyageTerrain.drawTreesAndFoliage = savedTerrainFoliage;
                hiddenVoyageTerrain = null;
            }
            Terrain active = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
            if (active != null && !IslandDreamArenaSystem.IsDreamActive)
            {
                active.drawHeightmap = true;
                active.drawTreesAndFoliage = true;
            }
        }
    }

    void OnDisable()
    {
        if (isVoyageOrCrashFogActive)
        {
            SetIslandVisualsHiddenForVoyage(false);
        }
    }

    void LateUpdate()
    {
        UpdateOceanFollow();
    }

    /// <summary>
    /// Okean yuzasi doimo qahramon va kema ostida bo'lishini ta'minlash (Endless Dynamic Ocean Follow):
    /// - Qayerga suzib bormang yoki yurmang, okean hech qachon tugamaydi!
    /// - Suv sathi mutlaqo qat'iy Y = 0.0m da turadi, faqat gorizontal (X, Z) ergashadi.
    /// - To'lqinlarning oqishi va quyosh nurlarida mavjlanishi UV offset orqali doimiy harakatda bo'ladi.
    /// </summary>
    void UpdateOceanFollow()
    {
        if (oceanObject == null) return;

        bool followShip = (RealisticOceanWater.Instance == null || RealisticOceanWater.Instance.currentMode == RealisticOceanWater.OceanMode.OpenOceanVoyage)
                       && player != null && player.isOnShipDeck && shipObject != null;
        if (followShip)
        {
            // Ochiq dengizda sayohat paytida: okean kema bilan birga cheksiz ergashadi:
            Vector3 center = shipObject.transform.position;
            oceanObject.transform.position = new Vector3(center.x, 0.0f, center.z);
        }
        else
        {
            oceanObject.transform.position = Vector3.zero;
        }

        if (oceanRenderer != null && oceanRenderer.material != null)
        {
            waterUvOffset += new Vector2(0.035f, 0.025f) * Time.deltaTime;
            if (oceanRenderer.material.HasProperty("_BumpMap"))
            {
                oceanRenderer.material.SetTextureOffset("_BumpMap", waterUvOffset);
            }
            if (oceanRenderer.material.HasProperty("_BaseMap"))
            {
                oceanRenderer.material.SetTextureOffset("_BaseMap", waterUvOffset * 0.5f);
            }
        }
    }

    /// <summary>
    /// Halokatga uchragan kema yonidagi kafolatlangan quruq oltinrang sohil nuqtasini qaytaradi.
    /// </summary>
    public Vector3 GetDryShoreDisembarkPosition()
    {
        Vector3 shipPos = shipObject != null ? shipObject.transform.position : beachShipPos;
        Vector3 toShore = beachWakePos - shipPos;
        toShore.y = 0f;
        if (toShore.sqrMagnitude < 0.01f) toShore = new Vector3(-0.42f, 0f, -0.90f);
        toShore.Normalize();

        Vector3 safeShore = EnsureDryBeachPosition(shipPos + toShore * 15.0f, toShore, 1.35f);
        safeShore.y = Mathf.Max(safeShore.y, SampleIslandElevation(safeShore.x, safeShore.z)) + 0.15f;
        return safeShore;
    }

    /// <summary>
    /// O'yinchini kema palubasiga chiqarish yoki sohilga tushirish (Tezkor trap):
    /// </summary>
    public void TogglePlayerShipBoarding()
    {
        if (player == null || shipObject == null) return;

        if (player.isOnShipDeck)
        {
            player.DisembarkWreckedShipToBeach();
        }
        else
        {
            player.BoardWreckedShipDeck();
        }
    }

    /// <summary>
    /// O'yinchini kemaning asosiy palubasiga (Main Deck) to'g'ridan-to'g'ri taxtalar ustiga qat'iy joylashtirish:
    /// </summary>
    public void PlacePlayerOnShipHelm()
    {
        if (shipObject == null || player == null) return;

        // O'yinchini kemaning OCHIQ asosiy palubasiga qo'yamiz (Asosiy taxtalar Floor Y=3.45m, Z=+8m - ochiq paluda o'rtasi):
        player.shipLocalDeckPos = new Vector3(0f, 3.45f, 8.0f);
        player.deckJumpY = 0f;
        player.deckJumpVelocity = 0f;
        player.isOnShipDeck = true;
        player.wasOnShipDeck = true;
        player.isIntroCutsceneActive = false;
        player.ResetVelocity();
        player.SyncShipDeckPosition(shipObject.transform);
        player.transform.rotation = Quaternion.Euler(0f, shipObject.transform.eulerAngles.y, 0f);

        // Okeanni darhol kema ostiga joylashtirish:
        if (oceanObject != null)
        {
            oceanObject.transform.position = new Vector3(shipObject.transform.position.x, 0.0f, shipObject.transform.position.z);
        }

        if (shipPhysics != null)
        {
            shipPhysics.ResetPositionTracking();
        }
    }

    /// <summary>
    /// Yangi o'yin boshlanganda kemadagi sayohatni to'liq boshlash:
    /// </summary>
    public void StartIntroVoyage()
    {
        StopAllCoroutines();
        StartCoroutine(FullGameIntroVoyageRoutine());
    }

    /// <summary>
    /// Saqlangan o'yin yuklanganda kemani orol sohiliga barqaror joylashtirish:
    /// </summary>
    public void SetShipGroundedOnBeach()
    {
        StopAllCoroutines();
        isCinematicPlaying = false;
        SetIslandVisualsHiddenForVoyage(false);
        UpdateBeachCoordinates();
        if (shipObject != null)
        {
            shipObject.transform.position = beachShipPos;
            shipObject.transform.rotation = beachShipRot;
            if (shipPhysics != null)
            {
                shipPhysics.enabled = true;
                shipPhysics.isWreckedOnBeach = true;
                shipPhysics.wreckedPosition = beachShipPos;
                shipPhysics.wreckedRotation = beachShipRot;
                shipPhysics.sailSpeed = 0f;
                shipPhysics.isSailing = false;
                shipPhysics.SetStormMode(false);
                shipPhysics.ResetPositionTracking();
            }
            ShipWalkableDeck deck = shipObject.GetComponent<ShipWalkableDeck>();
            if (deck != null)
            {
                deck.EnsureDeckColliders();
                deck.SetGangwayActive(false);
            }
        }
        if (mainSunLight != null)
        {
            mainSunLight.color = originalSunColor;
            mainSunLight.intensity = originalSunIntensity;
        }
    }

    /// <summary>
    /// To'liq Kirish Kinematikasi (Sokin Sayohat -> Tabiiy Bo'ron -> Ulkan To'lqin -> Halokat -> Baland Orolda Uyg'onish):
    /// - 50 soniya ochiq dengizda erkin boshqariladigan sayohat (yoki istalgan payt [B] / [BO'SHLIQ] bosib darhol o'tish).
    /// - Bo'ron -> To'lqinlar -> Kema korpusi yorilib cho'kishi -> Hushdan ketish -> Orolda ko'z ochish.
    /// </summary>
    public IEnumerator FullGameIntroVoyageRoutine()
    {
        isCinematicPlaying = true;
        SetIslandVisualsHiddenForVoyage(true);
        calmVoyageDuration = 60.0f; // 60 soniya (1 daqiqa) sokin erkin suzish va boshqaruv

        // Ochiq dengiz sayohatida quyoshli osmon va ufq tumani — halokatdan oldin orol mutlaqo ko'rinmaydi:
        if (mainSunLight != null)
        {
            mainSunLight.color = new Color(1.0f, 0.95f, 0.85f);
            mainSunLight.intensity = 1.45f;
            mainSunLight.transform.rotation = Quaternion.Euler(42f, -30f, 0f);
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.42f, 0.62f, 0.88f);
        RenderSettings.ambientEquatorColor = new Color(0.58f, 0.68f, 0.78f);
        RenderSettings.ambientGroundColor = new Color(0.14f, 0.22f, 0.30f);
        RenderSettings.ambientLight = RenderSettings.ambientEquatorColor;
        RenderSettings.ambientIntensity = 1.0f;
        ApplyIntroFog(FogMode.ExponentialSquared, new Color(0.68f, 0.80f, 0.90f), 0.0028f);

        // 0. Kemani chuqur ochiq dengizga (Z = 2500) qo'yish va o'yinchini kema palubasiga chiqarish:
        if (shipObject != null)
        {
            shipObject.transform.position = openOceanStartPos;
            shipObject.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            if (shipPhysics != null)
            {
                shipPhysics.enabled = true;
                shipPhysics.isWreckedOnBeach = false;
                shipPhysics.isControlLost = false;
                shipPhysics.SetStormMode(false);
                shipPhysics.isSailing = true;
                shipPhysics.sailSpeed = 4.5f;
            }

            RestoreUndamagedShip(shipObject);

            ShipWalkableDeck deck = shipObject.GetComponent<ShipWalkableDeck>();
            if (deck != null)
            {
                deck.EnsureDeckColliders();
                deck.SetGangwayActive(false); // Ochiq okeanda suzayotganda trap butunlay yashiriladi!
            }

            ShipSailsWindMotion sailsMotion = shipObject.GetComponent<ShipSailsWindMotion>();
            if (sailsMotion == null) sailsMotion = shipObject.AddComponent<ShipSailsWindMotion>();
            sailsMotion.InitializeSails();
        }
        PlacePlayerOnShipHelm();

        if (oceanObject != null)
        {
            oceanObject.transform.position = new Vector3(openOceanStartPos.x, 0.0f, openOceanStartPos.z);
        }

        // Haqiqiy 3D to'lqinlarni kema atrofida yoqish:
        if (RealisticOceanWater.Instance != null)
        {
            RealisticOceanWater.Instance.SetOpenOceanMode(openOceanStartPos);
            RealisticOceanWater.Instance.waveHeightMultiplier = 1.35f;
            RealisticOceanWater.Instance.waveSpeed = 1.8f;
        }

        // 1. SOKIN DENGIZ SAYOHATI:
        if (oceanAudio != null && !oceanAudio.isPlaying) oceanAudio.Play();
        if (oceanAudio != null) oceanAudio.volume = 0.65f * IslandDemoMenuManager.AmbientVolume;

        hasPlayerRestedOnSofa = false;

        // O'yinchi kema palubasida bemalol yuradi, shturvalni boshqarib istalgan joyga suzishi mumkin:
        float calmTimer = 0f;
        float calmMaxDuration = 60.0f; // 60 soniya (1 daqiqa) sokin erkin sayohat

        while (calmTimer < calmMaxDuration && !hasPlayerRestedOnSofa)
        {
            calmTimer += Time.deltaTime;

            // Faqat [B] bosilsa darhol bo'ron va orolga o'tish (Space esa palubada sakrash uchun):
            bool skipRequested = Input.GetKeyDown(KeyCode.B);
#if ENABLE_INPUT_SYSTEM
            if (!skipRequested && UnityEngine.InputSystem.Keyboard.current != null)
            {
                skipRequested = UnityEngine.InputSystem.Keyboard.current.bKey.wasPressedThisFrame;
            }
#endif
            if (skipRequested)
            {
                cinematicMessage = "⚡ <b>BO'RON KEMA SARI BOSTIRIB KELMOQDA!</b>";
                yield return new WaitForSeconds(0.8f);
                break;
            }

            if (shipObject != null)
            {
                float distToIsland = Vector3.Distance(new Vector3(shipObject.transform.position.x, 0f, shipObject.transform.position.z), new Vector3(745f, 0f, 985f));
                if (distToIsland < 450f)
                {
                    cinematicMessage = "⛈️ <b>UFQDAN VAHIMALI DOVUL BOSTIRIB KELMOQDA!</b> Bo'ron to'lqinlari kemani olib ketmoqda...";
                    yield return new WaitForSeconds(1.5f);
                    break;
                }
            }

            if (calmTimer < calmMaxDuration - 5.0f)
            {
                cinematicMessage = "⛵ <b>SOKIN OKEAN SAYOHATI</b>\n[W, A, S, D] Palubada yurish | Shturval oldida <b>[E]</b> Kema boshqaruvi | <b>[B] Bo'ronga o'tish</b>";
            }
            else
            {
                cinematicMessage = "☁️ <b>OSMON QORAYMOQDA!</b> Qora bo'ron bulutlari kema ustiga bostirib kelmoqda...";
            }

            if (RealisticOceanWater.Instance != null && shipObject != null)
            {
                RealisticOceanWater.Instance.transform.position = new Vector3(shipObject.transform.position.x, 0f, shipObject.transform.position.z);
            }

            yield return null;
        }

        // Agar divanga yotib dam olgan bo'lsa, darhol bo'ron boshlanadi:
        if (hasPlayerRestedOnSofa)
        {
            cinematicMessage = "☁️ <b>OSMONNI QOP-QORA BULUTLAR QOPLAMOQDA!</b>";
            yield return new WaitForSeconds(1.2f);
        }

        // =========================================================================
        // 2-BOSQICH: TABIIY BO'RON — OSMON QORAYADI, YOMG'IR VA SHIDDATLI OQIM KEMANI OROLGA HAYDAYDI (6 soniya):
        // =========================================================================
        cinematicMessage = "⛈️ <b>BO'RON SHIDDATI KUCHAYMOQDA!</b> Qora dovul kemani noma'lum orol tomon haydamoqda...";

        ApplyIntroFog(FogMode.Exponential, StormFogColor, 0.005f);
        Color startSunColor = mainSunLight != null ? mainSunLight.color : Color.white;
        float startSunInt = mainSunLight != null ? mainSunLight.intensity : 1.2f;
        Color startAmbient = RenderSettings.ambientLight;
        Color startSkyAmb = RenderSettings.ambientSkyColor;
        Color startEqAmb = RenderSettings.ambientEquatorColor;
        Color startGrdAmb = RenderSettings.ambientGroundColor;

        if (rainParticles != null)
        {
            rainParticles.gameObject.SetActive(true);
            rainParticles.transform.position = player.transform.position + Vector3.up * 18f;
            rainParticles.Play();
        }

        if (sfxAudio != null && thunderClip != null)
        {
            sfxAudio.PlayOneShot(thunderClip, 0.9f * IslandDemoMenuManager.SfxVolume);
        }
        PlayShipCrashSfx(shipWoodCreakClip, 0.72f, 0.80f, 0.94f);

        Vector3 stormStartPos = (shipObject != null) ? shipObject.transform.position : openOceanStartPos;
        Vector3 stormEndPos = new Vector3(830.0f, -0.45f, 1750.0f);

        float cloudDur = 6.0f;
        float cloudEl = 0f;
        float creakTimer = Random.Range(1.7f, 2.5f);
        float lightningTimer = Random.Range(2.2f, 3.8f);
        bool didMidCrack = false;

        while (cloudEl < cloudDur)
        {
            cloudEl += Time.deltaTime;
            float k = Mathf.Clamp01(cloudEl / cloudDur);
            float smoothK = Mathf.SmoothStep(0f, 1f, k);

            ApplyIntroFog(
                FogMode.Exponential,
                Color.Lerp(new Color(0.28f, 0.34f, 0.42f), StormFogColor, k),
                Mathf.Lerp(0.005f, 0.025f, k));
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(startSkyAmb, new Color(0.09f, 0.11f, 0.17f), k);
            RenderSettings.ambientEquatorColor = Color.Lerp(startEqAmb, new Color(0.12f, 0.14f, 0.20f), k);
            RenderSettings.ambientGroundColor = Color.Lerp(startGrdAmb, new Color(0.04f, 0.05f, 0.08f), k);
            RenderSettings.ambientLight = Color.Lerp(startAmbient, new Color(0.12f, 0.14f, 0.20f), k);
            if (mainSunLight != null)
            {
                mainSunLight.color = Color.Lerp(startSunColor, new Color(0.20f, 0.24f, 0.32f), k);
                mainSunLight.intensity = Mathf.Lerp(startSunInt, 0.28f, k);
            }

            UpdateStormLoop(stormWindAudio, Mathf.Lerp(0f, 0.42f, k) * IslandDemoMenuManager.AmbientVolume, 0.35f);
            UpdateStormLoop(stormRainAudio, Mathf.Lerp(0f, 0.36f, k) * IslandDemoMenuManager.AmbientVolume, 0.30f);

            // Kemani bo'ron oqimi bilan orol tomon (Z: 2500 -> 1750) shiddat bilan haydash:
            if (shipPhysics != null)
            {
                shipPhysics.CurrentCenterPos = Vector3.Lerp(stormStartPos, stormEndPos, smoothK);
                shipPhysics.sailSpeed = Mathf.Lerp(4.5f, 16.0f, k);
            }

            if (RealisticOceanWater.Instance != null && shipObject != null)
            {
                RealisticOceanWater.Instance.transform.position = new Vector3(shipObject.transform.position.x, 0f, shipObject.transform.position.z);
                RealisticOceanWater.Instance.waveHeightMultiplier = Mathf.Lerp(1.35f, 2.6f, k);
                RealisticOceanWater.Instance.waveSpeed = Mathf.Lerp(1.8f, 2.6f, k);
            }
            if (rainParticles != null && player != null)
            {
                rainParticles.transform.position = player.transform.position + Vector3.up * 18f;
            }

            creakTimer -= Time.deltaTime;
            if (creakTimer <= 0f)
            {
                creakTimer = Random.Range(1.7f, 2.5f);
                PlayShipCrashSfx(shipWoodCreakClip, Random.Range(0.62f, 0.78f), 0.78f, 0.96f);
            }
            if (!didMidCrack && cloudEl >= 3.0f)
            {
                didMidCrack = true;
                PlayShipCrashSfx(shipWoodCrack1Clip, 0.72f, 0.88f, 1.00f);
            }

            lightningTimer -= Time.deltaTime;
            if (lightningTimer <= 0f && mainSunLight != null)
            {
                lightningTimer = Random.Range(2.2f, 3.8f);
                StartCoroutine(LightningFlashRoutine());
            }

            yield return null;
        }

        // =========================================================================
        // 3-BOSQICH: BOSHQARUV YO'QOLISHI VA ULKAN TO'LQINLARNING KEMAGA URILISHI (8.5 soniya):
        // =========================================================================
        if (shipPhysics != null)
        {
            shipPhysics.SetStormMode(true);
            shipPhysics.isControlLost = true; // Shturval o'z-o'zidan aylana boshlaydi, boshqaruv butkul yo'qoladi!
            shipPhysics.isPlayerSteering = false;
        }

        if (sfxAudio != null && waveCrashClip != null)
        {
            sfxAudio.PlayOneShot(waveCrashClip, 0.95f * IslandDemoMenuManager.SfxVolume);
        }
        PlayShipCrashSfx(shipHullHitClip, 0.90f, 0.88f, 0.98f);
        PlayShipCrashSfx(shipWoodCrack1Clip, 0.85f, 0.90f, 1.02f);

        cinematicMessage = "⚠️ <b>VAHIMALI BO'RON TO'LQINLARI SHTURVALNI YULIB KETDI!</b>\n<color=#FF5555>Kema boshqaruvi butunlay yo'qoldi!</color> Ulkan to'lqinlar kemani qirg'oq qoyalariga surmoqda!";

        Camera mainCam = Camera.main;
        Vector3 camBaseLocalPos = (mainCam != null) ? mainCam.transform.localPosition : Vector3.zero;

        Vector3 approachStartPos = (shipObject != null) ? shipObject.transform.position : stormEndPos;
        Vector3 nearReefPos = new Vector3(830.0f, -0.45f, 1240.0f); // Sohil rifidan 70m oldinda

        float stormWaveDur = 6.5f;
        float stormWaveEl = 0f;
        float waveSlamTimer = Random.Range(1.35f, 2.0f);
        lightningTimer = Random.Range(2.2f, 3.8f);

        while (stormWaveEl < stormWaveDur)
        {
            stormWaveEl += Time.deltaTime;
            float k = Mathf.Clamp01(stormWaveEl / stormWaveDur);
            float smoothK = Mathf.SmoothStep(0f, 1f, k);

            ApplyIntroFog(FogMode.Exponential, StormFogColor, Mathf.Lerp(0.025f, 0.028f, k));

            UpdateStormLoop(stormWindAudio, 0.52f * IslandDemoMenuManager.AmbientVolume, 0.45f);
            UpdateStormLoop(stormRainAudio, 0.46f * IslandDemoMenuManager.AmbientVolume, 0.45f);

            // Kema qirg'oq rifiga yaqinlashadi (Z: 1750 -> 1240):
            if (shipPhysics != null)
            {
                shipPhysics.CurrentCenterPos = Vector3.Lerp(approachStartPos, nearReefPos, smoothK);
                shipPhysics.sailSpeed = Mathf.Lerp(16.0f, 22.0f, k);
            }

            if (RealisticOceanWater.Instance != null && shipObject != null)
            {
                RealisticOceanWater.Instance.transform.position = new Vector3(shipObject.transform.position.x, 0f, shipObject.transform.position.z);
                RealisticOceanWater.Instance.waveHeightMultiplier = Mathf.Lerp(2.6f, 3.8f, k);
                RealisticOceanWater.Instance.waveSpeed = Mathf.Lerp(2.6f, 3.5f, k);
            }
            if (rainParticles != null && player != null)
            {
                rainParticles.transform.position = player.transform.position + Vector3.up * 18f;
            }

            // Kuchli bo'ron chayqalishi va silkinish:
            if (mainCam != null)
            {
                float shake = Mathf.Lerp(0.04f, 0.16f, k);
                mainCam.transform.localPosition = camBaseLocalPos + new Vector3(
                    (Random.value - 0.5f) * shake,
                    (Random.value - 0.5f) * shake,
                    0f
                );
            }

            waveSlamTimer -= Time.deltaTime;
            if (waveSlamTimer <= 0f)
            {
                waveSlamTimer = Random.Range(1.35f, 2.0f);
                AudioClip slamClip = (Random.value < 0.55f && shipHullHitClip != null) ? shipHullHitClip : waveCrashClip;
                PlayShipCrashSfx(slamClip, Random.Range(0.75f, 0.92f), 0.82f, 0.98f);
                PlayShipCrashSfx(shipWoodCreakClip, 0.72f, 0.76f, 0.94f);
                AudioClip crackClip = (Random.value < 0.5f) ? shipWoodCrack1Clip : shipWoodCrack2Clip;
                PlayShipCrashSfx(crackClip, 0.78f, 0.85f, 1.04f);
            }

            lightningTimer -= Time.deltaTime;
            if (lightningTimer <= 0f && mainSunLight != null)
            {
                lightningTimer = Random.Range(2.2f, 3.8f);
                StartCoroutine(LightningFlashRoutine());
            }

            yield return null;
        }

        // =========================================================================
        // 4-BOSQICH: KEMA OROL SOHILI VA QOYALARIGA KELIB URILIB HALOKATGA UCHRAYDI (7.5 soniya):
        // =========================================================================
        cinematicMessage = "💥 <b>XAVF! OROLNING QOYALI RIFI! KEMA QURUQLIKKA URILDI!</b>";

        if (player != null)
        {
            player.isIntroCutsceneActive = true;
        }

        PlayShipCrashSfx(shipRamCrashClip, 1.0f, 0.94f, 1.02f);
        PlayShipCrashSfx(shipImpactSmashClip, 0.95f, 0.90f, 1.02f);
        PlayShipCrashSfx(shipPlankBreak1Clip, 0.92f, 0.88f, 1.00f);
        if (sfxAudio != null)
        {
            if (waveCrashClip != null) sfxAudio.PlayOneShot(waveCrashClip, 0.88f * IslandDemoMenuManager.SfxVolume);
            if (thunderClip != null) sfxAudio.PlayOneShot(thunderClip, 0.82f * IslandDemoMenuManager.SfxVolume);
        }

        if (shipPhysics != null)
        {
            shipPhysics.isSailing = false;
            shipPhysics.enabled = false; // To'qnashuv va rifga o'tirish traektoriyasini aniq boshqarish
        }

        Vector3 crashStartPos = (shipObject != null) ? shipObject.transform.position : nearReefPos;
        Quaternion crashStartRot = (shipObject != null) ? shipObject.transform.rotation : Quaternion.Euler(0f, 180f, 0f);

        Vector3 playerLocalInShip = (shipObject != null && player != null)
            ? shipObject.transform.InverseTransformPoint(player.transform.position)
            : new Vector3(0f, 4.5f, -5f);

        float crashDur = 5.5f;
        float crashEl = 0f;
        bool didCrack1 = false;
        bool didCrack2 = false;
        bool didCrack3 = false;
        bool didCrack4 = false;
        lightningTimer = Random.Range(2.2f, 3.8f);

        while (crashEl < crashDur)
        {
            crashEl += Time.deltaTime;
            float k = Mathf.Clamp01(crashEl / crashDur);
            float ease = Mathf.SmoothStep(0f, 1f, k);

            ApplyIntroFog(FogMode.Exponential, StormFogColor, 0.028f);

            if (!didCrack1 && crashEl >= 0.70f)
            {
                didCrack1 = true;
                PlayShipCrashSfx(shipDestroyedClip, 0.98f, 0.94f, 1.00f);
                PlayShipCrashSfx(shipPlankBreak2Clip, 0.90f, 0.90f, 1.02f);
            }
            if (!didCrack2 && crashEl >= 1.65f)
            {
                didCrack2 = true;
                PlayShipCrashSfx(shipHullHitClip, 0.92f, 0.82f, 0.90f);
                PlayShipCrashSfx(shipWoodCrack1Clip, 0.88f, 0.88f, 0.98f);
            }
            if (!didCrack3 && crashEl >= 2.45f)
            {
                didCrack3 = true;
                PlayShipCrashSfx(waveCrashClip, 0.94f, 0.92f, 1.02f);
                PlayShipCrashSfx(shipPlankBreak1Clip, 0.86f, 0.84f, 0.94f);
                PlayShipCrashSfx(shipWoodCreakClip, 0.84f, 0.72f, 0.80f);
            }
            if (!didCrack4 && crashEl >= 3.45f)
            {
                didCrack4 = true;
                PlayShipCrashSfx(shipWoodCrack2Clip, 0.75f, 0.76f, 0.84f);
                PlayShipCrashSfx(shipImpactSmashClip, 0.68f, 0.74f, 0.82f);
            }

            if (shipObject != null)
            {
                // Kema qirg'oq rifiga (beachShipPos: 830, -0.45, 1170) kelib uriladi va mayin ko'tarilib qoyaga o'tiradi:
                float surgeWave = Mathf.Sin(crashEl * 3.5f) * (0.8f * (1f - k));
                Vector3 currentSurgePos = Vector3.Lerp(crashStartPos, beachShipPos, ease);
                currentSurgePos.y += surgeWave;
                shipObject.transform.position = currentSurgePos;

                // Urilish natijasida kema burni qoyaga chiqib, 10 daraja yonboshga egiladi (beachShipRot):
                shipObject.transform.rotation = Quaternion.Slerp(crashStartRot, beachShipRot, ease);

                // O'yinchini urilgan palubada ushlab turish:
                if (player != null)
                {
                    player.SyncShipDeckPosition(shipObject.transform);
                }
            }

            // Qattiq to'qnashuv va zarba silkinishi (Crash Impact Shake):
            if (mainCam != null)
            {
                float shake = Mathf.Lerp(0.35f, 0.03f, k);
                mainCam.transform.localPosition = camBaseLocalPos + new Vector3(
                    (Random.value - 0.5f) * shake,
                    (Random.value - 0.5f) * shake,
                    0f
                );
            }

            if (k > 0.40f)
            {
                cinematicMessage = "🌊 <b>Ulkan to'lqin palubani yuvib ketdi! Qattiq zarbadan hushdan ketdingiz...</b>";
            }

            // Zarbadan keyin ekran asta qorong'ulashadi:
            if (k > 0.55f)
            {
                screenFadeAlpha = Mathf.Clamp01((k - 0.55f) / 0.45f);
            }

            float stormFade = (1f - screenFadeAlpha) * IslandDemoMenuManager.AmbientVolume;
            UpdateStormLoop(stormWindAudio, 0.48f * stormFade, 0.8f);
            UpdateStormLoop(stormRainAudio, 0.42f * stormFade, 0.8f);

            lightningTimer -= Time.deltaTime;
            if (lightningTimer <= 0f && mainSunLight != null)
            {
                lightningTimer = Random.Range(2.2f, 3.8f);
                StartCoroutine(LightningFlashRoutine());
            }

            yield return null;
        }

        screenFadeAlpha = 1.0f;
        if (mainCam != null) mainCam.transform.localPosition = camBaseLocalPos;
        if (rainParticles != null) rainParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        // Bo'ron okean ovozini to'xtatish:
        if (oceanAudio != null)
        {
            oceanAudio.Stop();
            oceanAudio.volume = 0f;
        }
        StopStormLoops();

        // =========================================================================
        // 5-BOSQICH: QORA EKRAN VA HUSHDAN KETISH (1.8 soniya):
        // =========================================================================
        cinematicMessage = "... (Kema orol qoyalariga urilib parchalandi. Siz sohil qumida hushdan ketdingiz) ...";
        yield return new WaitForSeconds(1.8f);

        // =========================================================================
        // 6-BOSQICH: BALAND VA QURUQ OROL SOHILIDA KO'Z OCHIB UYG'ONISH (Wake Up on Island Shore):
        // =========================================================================
        SetIslandVisualsHiddenForVoyage(false);
        UpdateBeachCoordinates();
        if (RealisticOceanWater.Instance != null)
        {
            RealisticOceanWater.Instance.SetIslandShoreMode();
            RealisticOceanWater.Instance.waveHeightMultiplier = 1.0f;
            RealisticOceanWater.Instance.waveSpeed = 1.6f;
        }
        if (mainSunLight != null)
        {
            mainSunLight.color = originalSunColor;
            mainSunLight.intensity = originalSunIntensity;
            mainSunLight.transform.rotation = Quaternion.Euler(45f, -30f, 0f);
        }
        if (DayNightAtmosphereController.Instance != null)
        {
            DayNightAtmosphereController.Instance.ApplyLightingAndAtmosphere();
        }
        else
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.00018f;
        }

        // Kema endi o'zi urilgan va halokatga uchragan orol rifi (beachShipPos)da turadi:
        if (shipObject != null)
        {
            ApplyShipwreckDamageAndDebris(shipObject);
        }

        // O'yinchini baland quruq sohil qumi ustiga joylashtirish (suvdan mutlaqo uzoqda Y >= 3.2m):
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        Vector3 wakeOceanDir = (beachShipPos - beachWakePos).normalized;
        wakeOceanDir.y = 0f;
        if (wakeOceanDir.sqrMagnitude < 0.01f) wakeOceanDir = new Vector3(0.40f, 0f, 0.91f).normalized;
        Vector3 wakeInlandDir = -wakeOceanDir;

        beachWakePos = EnsureDryBeachPosition(beachWakePos, wakeInlandDir, 3.2f);
        player.transform.position = beachWakePos + Vector3.up * 0.20f;
        Quaternion lookOcean = Quaternion.LookRotation(wakeOceanDir);
        player.transform.rotation = Quaternion.Euler(0f, lookOcean.eulerAngles.y, 0f); // Qat'iy tik holatda kema va okeanga qarab turadi

        Terrain wakeTerrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (wakeTerrain != null)
        {
            TerrainCollider tc = wakeTerrain.GetComponent<TerrainCollider>();
            if (tc != null) tc.enabled = true;
        }

        Physics.SyncTransforms();
        if (cc != null) cc.enabled = true;
        player.isOnShipDeck = false;
        player.isInWater = false;
        player.isSwimming = false;
        player.isIntroCutsceneActive = true; // Sohilda ko'z ochish davomida faqat kinematik qarash ishlaydi
        if (IslandRealismEnhancer.Instance != null)
        {
            IslandRealismEnhancer.Instance.RefreshGroveCullingNow();
        }
        if (mainCam != null) mainCam.transform.localPosition = camBaseLocalPos;

        // Sohil bo'ylab kema qoldiqlari (bochkalar, sandiqlar)ni to'kish:
        SpawnBeachShipDebris(beachWakePos);

        // Bo'ron okean audiosini o'chirish:
        if (oceanAudio != null)
        {
            oceanAudio.Stop();
            oceanAudio.volume = 0f;
        }

        // Orol Oqsoqoli uyni ichkarisida stolda o'tiradi, iti esa tashqarida qo'riqlaydi.
        IslandHermitCamp camp = IslandHermitCamp.Instance ?? FindAnyObjectByType<IslandHermitCamp>();
        if (camp == null)
        {
            EnsureHermitCampAtRuntime(Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>());
            camp = IslandHermitCamp.Instance;
        }

        // =========================================================================
        // KINEMATIK SOHILDA KO'Z OCHISH VA O'RNIDAN TURISH ANIMATSIYASI (Beach Wake-Up Cinematic)
        // 1. Qum ustida boshni yonboshlatib yotish (kamera Y = 0.22m, burchak -16 daraja)
        // 2. 1-marta ko'z ochilib (qovoqlar qiya ochilib qum ko'rinadi) va qamashib yumilishi
        // 3. 2-marta ko'z kengroq ochilib, bosh ko'tarilishi (dengiz va majaqlangan kema ko'rinishi)
        // 4. O'rnidan tik turish animatsiyasi (Y: 0.22m -> 1.62m, bosh chayqalishi va qaddini rostlash)
        // =========================================================================
        isWakingUpOnBeach = true;
        eyelidCloseAmount = 1.0f;
        screenFadeAlpha = 0f;
        eyeBlurAmount = 1.0f;

        Vector3 lyingLocalPos = new Vector3(0.0f, 0.22f, 0.10f);
        Quaternion lyingLocalRot = Quaternion.Euler(14.0f, -22.0f, -16.0f);

        if (mainCam != null)
        {
            mainCam.transform.localPosition = lyingLocalPos;
            mainCam.transform.localRotation = lyingLocalRot;
        }

        cinematicMessage = "... (Mayin to'lqin shovqini... og'ir nafas olish) ...";
        yield return new WaitForSeconds(1.8f);

        // 1-BOSQICH: BIRINCHI KO'Z QISIB OCHILISHI (Xira qum, yorug'likdan qamashish):
        cinematicMessage = "👁️ 'Ko'zlarim... og'riyapti... Men qayerdaman?'";
        float wakeT = 0f;
        float wakeDur = 1.8f;
        while (wakeT < wakeDur)
        {
            wakeT += Time.deltaTime;
            float f = wakeT / wakeDur;
            eyelidCloseAmount = Mathf.Lerp(1.0f, 0.45f, Mathf.SmoothStep(0f, 1f, f));
            eyeBlurAmount = Mathf.Lerp(1.0f, 0.55f, f);

            if (mainCam != null)
            {
                mainCam.transform.localRotation = Quaternion.Slerp(lyingLocalRot, Quaternion.Euler(10.0f, -15.0f, -10.0f), f);
            }
            yield return null;
        }

        // Ko'z qamashib yana chala yumiladi:
        wakeT = 0f;
        wakeDur = 0.85f;
        while (wakeT < wakeDur)
        {
            wakeT += Time.deltaTime;
            float f = wakeT / wakeDur;
            eyelidCloseAmount = Mathf.Lerp(0.45f, 0.92f, Mathf.SmoothStep(0f, 1f, f));
            yield return null;
        }
        eyelidCloseAmount = 0.95f;
        yield return new WaitForSeconds(0.35f);

        // 2-BOSQICH: IKKINCHI KO'Z OCHILISHI (Dengiz to'lqinlari va sohil ko'rinishi):
        cinematicMessage = "🏝️ 'Sohil qumi... Bo'ron to'xtabdimi?!'";
        wakeT = 0f;
        wakeDur = 2.2f;
        while (wakeT < wakeDur)
        {
            wakeT += Time.deltaTime;
            float f = wakeT / wakeDur;
            eyelidCloseAmount = Mathf.Lerp(0.95f, 0.15f, Mathf.SmoothStep(0f, 1f, f));
            eyeBlurAmount = Mathf.Lerp(0.55f, 0.20f, f);

            if (mainCam != null)
            {
                Vector3 p = Vector3.Lerp(lyingLocalPos, new Vector3(0f, 0.45f, 0.12f), f);
                Quaternion r = Quaternion.Slerp(Quaternion.Euler(10f, -15f, -10f), Quaternion.Euler(4f, -6f, -3f), f);
                mainCam.transform.localPosition = p;
                mainCam.transform.localRotation = r;
            }
            yield return null;
        }

        // 3-BOSQICH: O'RNIDAN TIK TURISH (Bosh chayqalishi, qaddini rostlash):
        cinematicMessage = "👀 'Kema... Kema sohil qoyalariga urilib parchalanibdi!'";
        wakeT = 0f;
        wakeDur = 2.8f;
        Vector3 curMidPos = (mainCam != null) ? mainCam.transform.localPosition : lyingLocalPos;
        Quaternion curMidRot = (mainCam != null) ? mainCam.transform.localRotation : Quaternion.identity;

        while (wakeT < wakeDur)
        {
            wakeT += Time.deltaTime;
            float f = wakeT / wakeDur;
            float smoothF = Mathf.SmoothStep(0f, 1f, f);

            eyelidCloseAmount = Mathf.Lerp(0.15f, 0.0f, f);
            eyeBlurAmount = Mathf.Lerp(0.20f, 0.0f, f);

            // Bosh aylanishi va mayin tebranish (Dizziness wobble):
            float wobbleY = Mathf.Sin(wakeT * 5.0f) * 0.025f * (1.0f - f);
            float wobbleRoll = Mathf.Sin(wakeT * 4.5f) * 2.2f * (1.0f - f);

            if (mainCam != null)
            {
                Vector3 targetPos = new Vector3(camBaseLocalPos.x, camBaseLocalPos.y + wobbleY, camBaseLocalPos.z);
                mainCam.transform.localPosition = Vector3.Lerp(curMidPos, targetPos, smoothF);

                Quaternion targetRot = Quaternion.Euler(0f, 0f, wobbleRoll);
                mainCam.transform.localRotation = Quaternion.Slerp(curMidRot, targetRot, smoothF);
            }
            yield return null;
        }

        // 4-BOSQICH: TIK TURIB ATROFGA QARASH VA OMON QOLISHGA KIRISHISH:
        eyelidCloseAmount = 0.0f;
        eyeBlurAmount = 0.0f;
        isWakingUpOnBeach = false;

        if (mainCam != null)
        {
            mainCam.transform.localPosition = camBaseLocalPos;
            mainCam.transform.localRotation = Quaternion.identity;
        }

        cinematicMessage = "🏝️ 'Men tirikman! Sohil ortidagi tepalikda yog'och kulba va tutun ko'rinmoqda...'";
        yield return new WaitForSeconds(3.2f);

        cinematicMessage = "";
        isCinematicPlaying = false;
        isWakingUpOnBeach = false;
        player.isIntroCutsceneActive = false; // Omon qolish panellari va erkin boshqaruv to'liq yoqiladi!
        player.isOnShipDeck = false;
        player.ResetCameraPitch(0f);

        if (IslandQuestSystem.Instance != null)
        {
            IslandQuestSystem.Instance.showQuestHUD = true;
        }

        player.ShowNotification(Loc.T(
            "<color=#7CFC00>🏝️ Sohilda o'zimga keldim! Kema qoldiqlaridagi boltani ol va omon qol!</color>",
            "<color=#7CFC00>🏝️ Came to on the shore! Grab an axe from the wreckage and survive!</color>",
            "<color=#7CFC00>🏝️ Пришёл в себя на берегу! Возьми топор у обломков и выживи!</color>"
        ), 6.5f);
    }

    /// <summary>
    /// Kema halokatga uchraganda uning korpusi, ustunlari, yelkanlarini buzilgan holatga keltirish
    /// va kema atrofidagi sohil va sayoz suvga sachralgan qoldiqlar (bochkalar, sandiqlar, taxtalar)ni to'kish.
    /// </summary>
    public void ApplyShipwreckDamageAndDebris(GameObject ship)
    {
        if (ship == null) ship = shipObject;
        if (ship == null) return;

        UpdateBeachCoordinates();

        ship.transform.position = beachShipPos;
        ship.transform.rotation = beachShipRot;

        if (shipPhysics != null)
        {
            shipPhysics.isWreckedOnBeach = true;
            shipPhysics.wreckedPosition = beachShipPos;
            shipPhysics.wreckedRotation = beachShipRot;
            shipPhysics.isSailing = false;
            shipPhysics.sailSpeed = 0f;
            shipPhysics.SetStormMode(false);
            shipPhysics.ResetPositionTracking();
        }

        // 1. USTUNLARNING SINISHI VA EGILISHI (Broken & Tilted Masts):
        Transform foreMast = ship.transform.Find("fore_mast");
        if (foreMast != null)
        {
            foreMast.localRotation = Quaternion.Euler(16.5f, -9.0f, -22.5f);
        }

        Transform mast01 = ship.transform.Find("Mast_01");
        if (mast01 != null)
        {
            mast01.localRotation = Quaternion.Euler(-9.0f, 12.0f, 9.5f);
        }

        // 2. YELKANLARNING YIRTILISHI VA SHOLVIRASHI (Torn & Sagging Sails):
        Transform sail01 = null;
        Transform sail02 = null;
        Transform jib = null;
        foreach (Transform ch in ship.GetComponentsInChildren<Transform>(true))
        {
            if (ch.name.Equals("Sail_01", System.StringComparison.OrdinalIgnoreCase)) sail01 = ch;
            else if (ch.name.Equals("Sail_02", System.StringComparison.OrdinalIgnoreCase)) sail02 = ch;
            else if (ch.name.Equals("Jib_back_sails", System.StringComparison.OrdinalIgnoreCase)) jib = ch;
        }

        if (sail01 != null)
        {
            sail01.localRotation = Quaternion.Euler(26.0f, -12.0f, 16.0f);
            sail01.localScale = new Vector3(0.92f, 0.44f, 0.84f);
        }
        if (sail02 != null)
        {
            sail02.localRotation = Quaternion.Euler(15.0f, 6.0f, -13.0f);
            sail02.localScale = new Vector3(0.94f, 0.56f, 0.88f);
        }
        if (jib != null)
        {
            jib.localRotation = Quaternion.Euler(-18.0f, 14.0f, -10.0f);
            jib.gameObject.SetActive(false);
        }

        ShipSailsWindMotion sailsMotion = ship.GetComponent<ShipSailsWindMotion>();
        if (sailsMotion != null)
        {
            sailsMotion.isWrecked = true;
            sailsMotion.InitializeSails();
        }

        ShipWalkableDeck deck = ship.GetComponent<ShipWalkableDeck>();
        if (deck != null)
        {
            deck.EnsureDeckColliders();
        }

        // 3. Kema urilgan burnidan mayin tutun va yog'och g'ichirlash ovozi:
        GameObject oldSmoke = GameObject.Find("Kema_Halokat_Tutuni"); if (oldSmoke != null) Destroy(oldSmoke);
        EnsureShipCreakAudio(ship);

        // 4. Sohil va sayoz suv bo'ylab qoldiqlarni to'kish:
        SpawnBeachShipDebris(beachWakePos);
    }

    /// <summary>
    /// Ochiq okeanda suzish boshlanganda kemani butun, toza va to'g'ri holatga qaytarish:
    /// </summary>
    public void RestoreUndamagedShip(GameObject ship)
    {
        if (ship == null) return;

        Transform foreMast = ship.transform.Find("fore_mast");
        if (foreMast != null) foreMast.localRotation = Quaternion.identity;

        Transform mast01 = ship.transform.Find("Mast_01");
        if (mast01 != null) mast01.localRotation = Quaternion.identity;

        Transform sail01 = null;
        Transform sail02 = null;
        Transform jib = null;
        foreach (Transform ch in ship.GetComponentsInChildren<Transform>(true))
        {
            if (ch.name.Equals("Sail_01", System.StringComparison.OrdinalIgnoreCase)) sail01 = ch;
            else if (ch.name.Equals("Sail_02", System.StringComparison.OrdinalIgnoreCase)) sail02 = ch;
            else if (ch.name.Equals("Jib_back_sails", System.StringComparison.OrdinalIgnoreCase)) jib = ch;
        }

        if (sail01 != null)
        {
            sail01.localRotation = Quaternion.identity;
            sail01.localScale = Vector3.one;
        }
        if (sail02 != null)
        {
            sail02.localRotation = Quaternion.identity;
            sail02.localScale = Vector3.one;
        }
        if (jib != null)
        {
            jib.localRotation = Quaternion.identity;
            jib.gameObject.SetActive(false);
        }

        ShipSailsWindMotion sailsMotion = ship.GetComponent<ShipSailsWindMotion>();
        if (sailsMotion != null)
        {
            sailsMotion.isWrecked = false;
            sailsMotion.InitializeSails();
        }
    }

    private void EnsureShipCreakAudio(GameObject ship)
    {
        if (ship == null) return;
        Transform existing = ship.transform.Find("Ship_Creak_Audio");
        if (existing != null) return;

        GameObject creakObj = new GameObject("Ship_Creak_Audio");
        creakObj.transform.SetParent(ship.transform, false);
        creakObj.transform.localPosition = new Vector3(0f, 6.0f, 0f);

        AudioSource creakSrc = creakObj.AddComponent<AudioSource>();
        creakSrc.spatialBlend = 1.0f;
        creakSrc.maxDistance = 65f;
        creakSrc.minDistance = 5f;
        creakSrc.loop = false;
        creakSrc.playOnAwake = false;
        creakSrc.volume = 0.5f;

        AudioClip clip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ShipWoodCreak.ogg")
                      ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Wood_1.wav");
        ShipWreckCreakAmbient creakAmbient = creakObj.AddComponent<ShipWreckCreakAmbient>();
        creakAmbient.source = creakSrc;
        creakAmbient.clip = clip;
    }

    /// <summary>
    /// Sohilda kemadan to'kilgan qoldiqlar (bochkalar, sandiqlar, bolta, resurslar, singan taxtalar)ni to'kish:
    /// </summary>
    void SpawnBeachShipDebris(Vector3 beachPos)
    {
        Vector3 oceanDir = (beachShipPos - beachWakePos).normalized;
        oceanDir.y = 0f;
        if (oceanDir.sqrMagnitude < 0.01f) oceanDir = new Vector3(0.40f, 0f, 0.91f).normalized;
        Vector3 inlandDir = -oceanDir;
        Vector3 sideDir = Vector3.Cross(Vector3.up, oceanDir).normalized;

        // 1. Bolta sohilda yotmaydi! Oqsoqol uydagi sahna tugagandan so'ng personaj qo'liga o'zi topshiradi:
        GameObject stump = GameObject.Find("Yog'och_Kunda");
        if (stump != null) stump.SetActive(false);
        GameObject axe = GameObject.Find("Omon_Qolish_Boltasi");
        if (axe != null && axe.transform.parent == null) axe.SetActive(false);

        // 2. Chaqmoqtosh — Kunda yonidagi quruq sohil qumida:
        GameObject flint = GameObject.Find("Chaqmoqtosh");
        if (flint != null)
        {
            Vector3 rawFlintPos = beachPos + oceanDir * 1.8f + sideDir * 1.5f;
            Vector3 flintPos = EnsureDryBeachPosition(rawFlintPos, inlandDir, 3.0f);
            flintPos.y += 0.08f;
            flint.transform.position = flintPos;
        }

        // 3. Toshlar butun orol bo'ylab IslandStoneDistributionSystem orqali tabiiy sochildi.
        // Sohildagi barcha toshlarni bu yerga yig'ib qo'yish to'xtatildi!

        GameObject barrelPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Nokobot/ColonialShip/02_Prefabs/Extra Items/Barrel_Rum.prefab")
                               ?? IslandAssetRegistry.Load<GameObject>("Assets/Nokobot/ColonialShip/02_Prefabs/Extra Items/Barrel_Simple.prefab");

        GameObject chestPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Nokobot/ColonialShip/02_Prefabs/Extra Items/Treasure_Chest.prefab");

        Terrain activeT = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();

        // 4. Kema atrofidagi sayoz suv va sohil qumiga sachilib ketgan bochkalar (Sayoz to'lqinda qalquvchi):
        for (int i = 0; i < 6; i++)
        {
            float frac = (float)i / 5.0f;
            Vector3 rawPos = Vector3.Lerp(beachShipPos, beachPos, frac * 0.75f);
            rawPos += sideDir * (((i % 2 == 0) ? 1f : -1f) * (3.0f + i * 1.1f));

            if (activeT != null) rawPos.y = Mathf.Max(activeT.SampleHeight(rawPos) + activeT.transform.position.y + 0.25f, 0.15f);
            else rawPos.y = Mathf.Max(SampleIslandElevation(rawPos.x, rawPos.z) + 0.25f, 0.15f);

            GameObject existingB = GameObject.Find($"Kema_Bochkasi_{i + 1}");
            if (existingB != null)
            {
                existingB.transform.position = rawPos;
            }
            else if (barrelPrefab != null)
            {
                GameObject b = Instantiate(barrelPrefab, rawPos, Quaternion.Euler(Random.Range(-15, 20), Random.Range(0, 360), Random.Range(-15, 20)));
                b.name = $"Kema_Bochkasi_{i + 1}";
                b.AddComponent<BoxCollider>();
                if (rawPos.y <= 0.6f)
                {
                    b.AddComponent<FloatingWreckageBob>();
                }
            }
        }

        // 5. Halokatga uchragan interaktiv Kema Xazina Sandig'i:
        if (chestPrefab != null)
        {
            Vector3 rawChestPos = beachPos + inlandDir * 2.8f + sideDir * 2.4f;
            Vector3 cPos = EnsureDryBeachPosition(rawChestPos, inlandDir, 3.0f);
            if (activeT != null) cPos.y = activeT.SampleHeight(cPos) + activeT.transform.position.y + 0.25f;
            else cPos.y = SampleIslandElevation(cPos.x, cPos.z) + 0.25f;

            GameObject existingC = GameObject.Find("Kema_Sandig'i");
            if (existingC == null)
            {
                GameObject c = Instantiate(chestPrefab, cPos, Quaternion.Euler(0, Random.Range(20, 160), 0));
                c.name = "Kema_Sandig'i";
                c.AddComponent<BoxCollider>();
                c.AddComponent<ShipwreckChestInteractable>();
            }
            else
            {
                existingC.transform.position = cPos;
                if (existingC.GetComponent<ShipwreckChestInteractable>() == null)
                {
                    existingC.AddComponent<ShipwreckChestInteractable>();
                }
            }
        }

        // 6. Singan kema yog'och taxtalari (14 ta yig'iladigan [E] resurs):
        Material shipWoodMat = IslandAssetRegistry.Load<Material>("Assets/Nokobot/ColonialShip/04_Materials/Floor+Wheel.mat");
        SpawnBrokenShipPlanks(beachShipPos, beachPos, shipWoodMat);
    }

    private void SpawnBrokenShipPlanks(Vector3 shipPos, Vector3 beachPos, Material woodMat)
    {
        Terrain activeT = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        Vector3 oceanDir = (shipPos - beachPos).normalized;
        oceanDir.y = 0f;
        Vector3 sideDir = Vector3.Cross(Vector3.up, oceanDir).normalized;

        for (int i = 0; i < 14; i++)
        {
            string plankName = $"Singan_Kema_Taxtasi_{i + 1}";
            if (GameObject.Find(plankName) != null) continue;

            float frac = (float)i / 13f;
            Vector3 center = Vector3.Lerp(shipPos, beachPos, frac);
            float sideOff = ((i % 2 == 0) ? 1f : -1f) * (2.2f + (i * 0.75f));
            Vector3 pos = center + sideDir * sideOff;

            if (activeT != null)
            {
                float gh = activeT.SampleHeight(pos) + activeT.transform.position.y;
                pos.y = Mathf.Max(gh + 0.05f, 0.15f);
            }
            else
            {
                pos.y = Mathf.Max(SampleIslandElevation(pos.x, pos.z) + 0.05f, 0.15f);
            }

            GameObject plank = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plank.name = plankName;
            plank.transform.position = pos;
            plank.transform.rotation = Quaternion.Euler(Random.Range(-8f, 10f), Random.Range(0f, 360f), Random.Range(-14f, 14f));
            plank.transform.localScale = new Vector3(0.35f, 0.08f, 1.6f);

            if (woodMat != null)
            {
                Renderer r = plank.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = woodMat;
            }

            BoxCollider bc = plank.GetComponent<BoxCollider>();
            if (bc != null) bc.size = new Vector3(1.2f, 1.0f, 1.2f); // Oson terish uchun kengroq hitbox

            CollectibleResource cr = plank.AddComponent<CollectibleResource>();
            cr.resourceType = CollectibleResource.ResourceType.Wood;
            cr.resourceName = "Singan Kema Taxtasi";
            cr.amount = 2;

            if (pos.y <= 0.6f)
            {
                plank.AddComponent<FloatingWreckageBob>();
            }
        }
    }

    /// <summary>
    /// Haqiqiy Tabiiy Okean Tsunamisi (Seamless Curling Ocean Wave — to'rtburchak kublarsiz!):
    /// - Ikki cheti okean sathiga silliq qo'shilib ketuvchi keng organik suv devori (380m).
    /// - Pastdan chuqur moviy -> o'rtada zumrad-firuza -> tepada tabiiy ko'pikli to'lqin toji teksturasi.
    /// - Dinamik harakatlanuvchi suv mavjlari va yumshoq dumaloq dengiz bug'i zarrachalari.
    /// </summary>
    public GameObject CreateRealisticTsunamiWave(Transform shipTr)
    {
        GameObject waveRoot = new GameObject("Haqiqiy_Ulkan_Tsunami_To'lqin");

        MeshFilter mf = waveRoot.AddComponent<MeshFilter>();
        MeshRenderer mr = waveRoot.AddComponent<MeshRenderer>();

        int segX = 64;
        int segY = 48;
        float width = 380.0f;
        float peakHeight = 32.0f;
        float curlForward = 13.5f;

        Vector3[] verts = new Vector3[(segX + 1) * (segY + 1)];
        Vector2[] uvs = new Vector2[verts.Length];

        for (int j = 0; j <= segY; j++)
        {
            float v = (float)j / segY;
            for (int i = 0; i <= segX; i++)
            {
                float u = (float)i / segX;
                int idx = j * (segX + 1) + i;

                float x = (u - 0.5f) * width;

                // Ikki cheti keskin to'rtburchak bo'lib qolmasligi uchun okean sathiga silliq pasayadi:
                float edgeTaper = Mathf.Pow(Mathf.Sin(u * Mathf.PI), 0.72f);
                // Tabiiy notekis to'lqin tizmasi (bir nechta tabiiy tepaliklar):
                float crestVar = 0.82f + 0.28f * Mathf.PerlinNoise(u * 4.5f + 3.7f, 1.2f);
                float localH = peakHeight * edgeTaper * crestVar;
                float localCurl = curlForward * edgeTaper * crestVar;

                // Yoy shaklida kema tomon egilgan old front:
                float arcBack = (1.0f - edgeTaper) * 26.0f;

                float y;
                float z;
                if (v < 0.74f)
                {
                    // Okeandan silliq ko'tariluvchi egri suv devori (S-curve):
                    float t = v / 0.74f;
                    float curve = Mathf.Pow(t, 2.15f);
                    y = -2.5f + curve * (localH + 2.5f);
                    z = (1.0f - t) * (95.0f * (0.45f + 0.55f * edgeTaper)) + arcBack;
                }
                else
                {
                    // Oldinga buralib tushuvchi haqiqiy okean toji (Curling Barrel Lip):
                    float lipT = (v - 0.74f) / 0.26f;
                    float angle = lipT * Mathf.PI * 0.92f;
                    y = localH + Mathf.Sin(angle) * (5.2f * edgeTaper) - (lipT * lipT * 4.2f * edgeTaper);
                    z = -Mathf.Sin(lipT * Mathf.PI * 0.65f) * localCurl - lipT * 4.5f * edgeTaper + arcBack;
                }

                // Organik suv mavjlari va to'lqin burmalari:
                float ripple1 = (Mathf.PerlinNoise(x * 0.032f + 11.4f, v * 4.2f) - 0.5f) * 2.8f * edgeTaper;
                float ripple2 = (Mathf.PerlinNoise(x * 0.085f + 4.1f, v * 9.5f) - 0.5f) * 0.9f * edgeTaper;
                y += ripple1 + ripple2;
                z += ripple1 * 0.65f;

                verts[idx] = new Vector3(x, y, z);
                // U gorizontal takrorlanadi, V esa 0 (asos) -> 1 (ko'pikli toj) aniq xaritaga moslanadi:
                uvs[idx] = new Vector2(u * 4.0f, v);
            }
        }

        int quadCount = segX * segY;
        int[] tris = new int[quadCount * 12];
        int tIdx = 0;

        for (int j = 0; j < segY; j++)
        {
            for (int i = 0; i < segX; i++)
            {
                int r1 = j * (segX + 1) + i;
                int r2 = (j + 1) * (segX + 1) + i;

                tris[tIdx++] = r1;     tris[tIdx++] = r2;     tris[tIdx++] = r1 + 1;
                tris[tIdx++] = r1 + 1; tris[tIdx++] = r2;     tris[tIdx++] = r2 + 1;
                tris[tIdx++] = r1 + 1; tris[tIdx++] = r2;     tris[tIdx++] = r1;
                tris[tIdx++] = r2 + 1; tris[tIdx++] = r2;     tris[tIdx++] = r1 + 1;
            }
        }

        Mesh waveMesh = new Mesh();
        waveMesh.name = "Realistic_Tsunami_Mesh";
        waveMesh.vertices = verts;
        waveMesh.uv = uvs;
        waveMesh.triangles = tris;
        waveMesh.RecalculateNormals();
        waveMesh.RecalculateTangents();
        waveMesh.RecalculateBounds();
        mf.sharedMesh = waveMesh;

        // Haqiqiy ko'pikli okean to'lqini teksturasi (pastda chuqur ko'k -> o'rtada firuza -> tepada oq dengiz ko'pigi):
        Texture2D waveColorTex = BuildOceanWaveTexture(256, 256);

        Shader urpLit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard", "Diffuse");
        Material waveMat = new Material(urpLit);
        waveMat.name = "Realistic_Tsunami_WaterMat";
        waveMat.SetTexture("_BaseMap", waveColorTex);
        waveMat.mainTexture = waveColorTex;
        waveMat.color = Color.white;
        waveMat.SetFloat("_Smoothness", 0.90f);
        waveMat.SetFloat("_Metallic", 0.04f);

        Texture2D normTex = IslandAssetRegistry.Load<Texture2D>("Assets/Vefects/Free Fire VFX URP/Textures/T_VFX_Noise_Normal_01.tga");
        if (normTex != null)
        {
            waveMat.EnableKeyword("_NORMALMAP");
            waveMat.SetTexture("_BumpMap", normTex);
            waveMat.SetFloat("_BumpScale", 1.35f);
            waveMat.SetTextureScale("_BumpMap", new Vector2(10f, 6f));
        }
        mr.sharedMaterial = waveMat;

        // To'lqin yuzasidagi suv va ko'pikni tirik qilib siljituvchi yengil animator:
        TsunamiWaterScroller scroller = waveRoot.AddComponent<TsunamiWaterScroller>();
        scroller.waterMat = waveMat;

        // Yumshoq dumaloq dengiz purkagich tumani (to'rtburchak kublarsiz va pushti kvadratsiz!):
        GameObject sprayObj = new GameObject("Tsunami_Spray_Particles");
        sprayObj.transform.SetParent(waveRoot.transform, false);
        sprayObj.transform.localPosition = new Vector3(0f, peakHeight * 0.88f, -curlForward * 0.75f);
        ParticleSystem ps = sprayObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(10f, 20f);
        main.startSize = new ParticleSystem.MinMaxCurve(4.5f, 9.5f);
        main.startColor = new Color(0.88f, 0.95f, 0.99f, 0.34f);
        main.gravityModifier = 0.45f;
        main.maxParticles = 320;

        var em = ps.emission;
        em.rateOverTime = 110f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(width * 0.55f, 3.0f, 5.0f);

        var psr = sprayObj.GetComponent<ParticleSystemRenderer>();
        if (psr != null)
        {
            Shader pShader = IslandAssetRegistry.FindTransparentShader();
            if (pShader != null)
            {
                Material mistMat = new Material(pShader);
                Texture2D softDisc = BuildSoftMistDiscTexture(64);
                if (mistMat.HasProperty("_BaseMap")) mistMat.SetTexture("_BaseMap", softDisc);
                mistMat.mainTexture = softDisc;
                mistMat.color = new Color(0.92f, 0.97f, 1.0f, 0.42f);
                if (mistMat.HasProperty("_BaseColor")) mistMat.SetColor("_BaseColor", mistMat.color);
                if (mistMat.HasProperty("_UseVertexColor")) mistMat.SetFloat("_UseVertexColor", 1f);
                if (mistMat.HasProperty("_SrcBlend")) mistMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (mistMat.HasProperty("_DstBlend")) mistMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (mistMat.HasProperty("_ZWrite")) mistMat.SetInt("_ZWrite", 0);
                mistMat.renderQueue = 3000;
                psr.material = mistMat;
            }
        }

        return waveRoot;
    }

    private Texture2D BuildOceanWaveTexture(int w, int h)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, true);
        tex.wrapModeU = TextureWrapMode.Repeat;
        tex.wrapModeV = TextureWrapMode.Clamp;

        Color deepAbyss = new Color(0.02f, 0.11f, 0.22f);
        Color stormSea = new Color(0.04f, 0.24f, 0.36f);
        Color translucentTurq = new Color(0.11f, 0.46f, 0.54f);
        Color whiteFoam = new Color(0.92f, 0.96f, 0.99f);

        Color[] cols = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            float v = y / (float)(h - 1);
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                // Davriy (choksiz) Perlin shovqini:
                float ang = u * Mathf.PI * 2f;
                float nx = Mathf.Cos(ang) * 2.2f + 5.0f;
                float nz = Mathf.Sin(ang) * 2.2f + 5.0f;
                float n1 = Mathf.PerlinNoise(nx + v * 3.5f, nz + v * 6.0f);
                float n2 = Mathf.PerlinNoise(nx * 2.7f - v * 7.0f, nz * 2.7f + v * 11.0f);
                float foamNoise = n1 * 0.65f + n2 * 0.35f;

                Color baseCol;
                if (v < 0.48f)
                    baseCol = Color.Lerp(deepAbyss, stormSea, v / 0.48f);
                else if (v < 0.78f)
                    baseCol = Color.Lerp(stormSea, translucentTurq, (v - 0.48f) / 0.30f);
                else
                    baseCol = Color.Lerp(translucentTurq, whiteFoam, (v - 0.78f) / 0.22f);

                // To'lqin yuzasida ko'pik izlari va toj qismida tabiiy qalin oq dengiz ko'pigi:
                float streakMask = Mathf.SmoothStep(0.56f, 0.78f, foamNoise) * Mathf.Clamp01((v - 0.25f) * 1.4f);
                float crestFoamMask = Mathf.SmoothStep(0.68f, 0.88f, v + (foamNoise - 0.5f) * 0.26f);
                float finalFoam = Mathf.Clamp01(Mathf.Max(streakMask * 0.55f, crestFoamMask));

                Color finalCol = Color.Lerp(baseCol, whiteFoam, finalFoam);
                finalCol.a = 1f;
                cols[y * w + x] = finalCol;
            }
        }
        tex.SetPixels(cols);
        tex.Apply();
        return tex;
    }

    private Texture2D BuildSoftMistDiscTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] cols = new Color[size * size];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Pow(Mathf.Clamp01(1f - d), 2.2f);
                cols[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(cols);
        tex.Apply();
        return tex;
    }

    IEnumerator LightningFlashRoutine()
    {
        if (mainSunLight == null) yield break;

        mainSunLight.intensity = 2.8f;
        mainSunLight.color = Color.white;

        if (sfxAudio != null && thunderClip != null)
        {
            sfxAudio.PlayOneShot(thunderClip, 0.85f * IslandDemoMenuManager.SfxVolume);
        }

        yield return new WaitForSeconds(0.12f);
        if (!isVoyageOrCrashFogActive) yield break;

        mainSunLight.intensity = 0.25f;
        mainSunLight.color = new Color(0.22f, 0.32f, 0.44f);
    }

    void OnGUI()
    {
        // 1. Sohilda ko'z ochilish animatsiyasi (Yuqori va pastki qovoqlar ochilishi):
        if (isWakingUpOnBeach && eyelidCloseAmount > 0.001f)
        {
            Color prevCol = GUI.color;
            float close = Mathf.Clamp01(eyelidCloseAmount);

            // Yuqori qovoq (Top eyelid):
            float topH = (Screen.height * 0.5f) * close;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, topH), Texture2D.whiteTexture);

            // Pastki qovoq (Bottom eyelid):
            float botH = (Screen.height * 0.5f) * close;
            GUI.DrawTexture(new Rect(0, Screen.height - botH, Screen.width, botH), Texture2D.whiteTexture);

            // Ko'z qamashishi va xiralik (Blur & Vignette darkness):
            if (eyeBlurAmount > 0.01f || close > 0.35f)
            {
                float vigAlpha = Mathf.Max(eyeBlurAmount * 0.6f, (close - 0.35f) * 1.5f);
                GUI.color = new Color(0f, 0f, 0f, Mathf.Clamp01(vigAlpha * 0.70f));
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            }
            GUI.color = prevCol;
        }
        else if (screenFadeAlpha > 0.001f)
        {
            // Standart qora parda (Fade to black):
            Color prevCol = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, screenFadeAlpha);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = prevCol;
        }

        // 2. Kinematik Titrlar va Voqealar Xabari:
        if (!string.IsNullOrEmpty(cinematicMessage))
        {
            string localizedMsg = Loc.Auto(cinematicMessage);
            if (cachedCinematicMsgStyle == null)
            {
                cachedCinematicMsgStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 17,
                    fontStyle = FontStyle.Bold,
                    wordWrap = true
                };
                cachedCinematicMsgStyle.normal.textColor = new Color(1f, 0.92f, 0.45f);
            }

            float w = Mathf.Min(Screen.width * 0.88f, 960f);
            float msgH = cachedCinematicMsgStyle.CalcHeight(new GUIContent(localizedMsg), w);
            float h = Mathf.Max(54f, msgH + 24f);
            float x = (Screen.width - w) * 0.5f;
            float y = Screen.height * 0.72f;

            GUI.color = new Color(0.04f, 0.05f, 0.08f, 0.88f);
            GUI.DrawTexture(new Rect(x - 20, y - 6, w + 40, h + 12), Texture2D.whiteTexture);

            GUI.color = new Color(1.0f, 0.85f, 0.35f, 0.92f);
            GUI.Box(new Rect(x - 20, y - 6, w + 40, h + 12), GUIContent.none);

            GUI.color = Color.white;
            GUI.Label(new Rect(x, y + 4f, w, h - 8f), localizedMsg, cachedCinematicMsgStyle);
        }

        // Yuqori chap burchakdagi boshqaruv eslatmasi ekrandan olib tashlandi
    }

    /// <summary>
    /// BALAND VA MUTLAQO QURUQ OROL RELYEFINI O'YINDA AVTOMATIK TIKLASH:
    /// - Markaz (0-45m): Y = +16.0m dan +14.5m gacha (baland yashil qir).
    /// - O'rmon (45-90m): Y = +14.5m dan +10.0m gacha.
    /// - Maysazor (90-140m): Y = +10.0m dan +4.5m gacha.
    /// - Qumli sohil (140-195m): Y = +4.5m dan +0.25m gacha (keng, issiq qumli sohil).
    /// - Okean suvi Y = 0.0m da, shu sababli suv OROLNI HECH QACHON QOPLAY OLMAYDI!
    /// </summary>
    public void EnsureRadialIslandAtRuntime()
    {
        // 1. Agar sahnada allaqachon Free Island Collection (yoki boshqa Terrain) o'rnatilgan bo'lsa:
        Terrain activeT = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (activeT != null)
        {
            // Relyef balandligi juda noto'g'ri bo'lsa (masalan Y = 437 yoki Y > 100) faqat shunda tuzatamiz.
            // Agar terrain allaqachon to'g'ri joyda tursa (Y oralig'i [-50, 50]) uni harakatlaRMAYmiz!
            TerrainData data = activeT.terrainData;
            if (data != null)
            {
                float curY = activeT.transform.position.y;
                // Faqat terrain Y juda noto'g'ri bo'lsa (100m dan yuqori yoki -100m dan past) tuzatamiz:
                if (curY > 100f || curY < -100f)
                {
                    activeT.transform.position = new Vector3(-data.size.x * 0.5f, -32.0f, -data.size.z * 0.5f);
                    Debug.Log($"[ShipwreckIntroManager] Terrain Y={curY} noto'g'ri edi, -32.0f ga tuzatildi.");
                }
                // Agar terrain X, Z o'qi ham juda noto'g'ri bo'lsa:
                else if (Mathf.Abs(activeT.transform.position.x + data.size.x * 0.5f) > 500f ||
                         Mathf.Abs(activeT.transform.position.z + data.size.z * 0.5f) > 500f)
                {
                    activeT.transform.position = new Vector3(-data.size.x * 0.5f, curY, -data.size.z * 0.5f);
                }
            }

            // URP Terrain Lit Materialini himoyalash — sahnada allaqachon bor materialni aslo null qilmaymiz (.exe Build'da yer buzilmasligi uchun!):
            if (activeT.materialTemplate == null)
            {
                Shader terrainShader = IslandAssetRegistry.TryGetShader("Universal Render Pipeline/Terrain/Lit");
                if (terrainShader != null) activeT.materialTemplate = new Material(terrainShader);
            }
            TerrainCollider activeTc = activeT.GetComponent<TerrainCollider>();
            if (activeTc == null) activeTc = activeT.gameObject.AddComponent<TerrainCollider>();
            activeTc.terrainData = activeT.terrainData;
            activeTc.enabled = true;
            activeT.drawInstanced = true;
            activeT.heightmapPixelError = 10;
            activeT.basemapDistance = 320f;
            activeT.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Eski procedural bo'laklarni tozalash:
            string[] oldProcedural = new string[] { "Ground_Arena", "Orol_Qirgoq_Qumi", "Orol_Markazi_Maysa", "Orol_Sohil_Qumi", "Okean_Tubi_Chuqur" };
            foreach (var n in oldProcedural)
            {
                GameObject old = GameObject.Find(n);
                if (old != null) Destroy(old);
            }

            // 90+ ta zich 3D daraxtzor mavjudligini ta'minlash:
            EnsureDenseIslandForestAtRuntime(activeT, beachWakePos);

            // Orol Oqsoqoli va Kuchukchasi Logeri (Hermit Camp) mavjudligini ta'minlash:
            if (IslandHermitCamp.Instance == null)
            {
                EnsureHermitCampAtRuntime(activeT);
            }

            // Orol Tashlandiq Qishlog'i (Yuklangan bir nechta uylar va qadimiy minora):
            EnsureIslandSettlementAtRuntime(activeT);

            // Orol Tog' Daryosi (Haqiqiy oqib tushuvchi shaffof daryo):
            EnsureIslandRiverAtRuntime();

            // Orol Maxluqlari va Zombilarini ta'minlash (Yangi yuklangan Zombie va BookHead):
            EnsureIslandMonstersAtRuntime(activeT, beachWakePos);

            // Orol yashil maysalari va o'tloqlarini tiklash (3D Grass):
            EnsureIslandGrassAtRuntime(activeT, beachWakePos);
            CleanUnderwaterGrassAndPaintSeabed(activeT);

            // Tog' Trosli Ko'tarilma (Zipline) va Paraplan tizimini ishga tushirish:
            MountainZiplineSystem.EnsureSystemAtRuntime();

            // Orol Kvest va Missiyalar tizimini ishga tushirish:
            IslandQuestSystem.EnsureSystemAtRuntime();

            // Jonli Tabiat va Qushlar muhitini ishga tushirish:
            IslandWildlifeAmbiance.EnsureAmbianceAtRuntime();

            // Soya atlasini xatolardan tozalash:
            DisablePunctualShadows();

            // Kun va Tun hamda Qorong'ulik nazoratchisini ishga tushirish:
            if (DayNightAtmosphereController.Instance == null)
            {
                GameObject dayNight = GameObject.Find("Kun_Tun_Atmosfera_Nazoratchisi");
                if (dayNight == null) dayNight = new GameObject("Kun_Tun_Atmosfera_Nazoratchisi");
                if (dayNight.GetComponent<DayNightAtmosphereController>() == null)
                {
                    dayNight.AddComponent<DayNightAtmosphereController>();
                }
            }

            return;
        }

        // 2. Yangi yuklangan Free Island 3D Terrainini avtomatik yuklash:
        string terrainPath = "Assets/Free Island Collection/Environment/Terrain/Terrains/Terrain 1.asset";
        TerrainData td = IslandAssetRegistry.Load<TerrainData>(terrainPath);
        if (td != null)
        {
            GameObject terrainObj = new GameObject("Orol_Terrain");
            Terrain t = terrainObj.AddComponent<Terrain>();
            TerrainCollider tc = terrainObj.AddComponent<TerrainCollider>();
            t.terrainData = td;
            tc.terrainData = td;

            if (t.materialTemplate == null)
            {
                Shader terrainShader = IslandAssetRegistry.TryGetShader("Universal Render Pipeline/Terrain/Lit");
                if (terrainShader != null) t.materialTemplate = new Material(terrainShader);
            }

            t.drawInstanced = true;
            t.heightmapPixelError = 1;
            t.basemapDistance = 2000f;
            t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;

            terrainObj.transform.position = new Vector3(-td.size.x * 0.5f, -32.0f, -td.size.z * 0.5f);

            // Eski procedural bo'laklarni tozalash:
            string[] old = new string[] { "Ground_Arena", "Orol_Qirgoq_Qumi", "Orol_Markazi_Maysa", "Orol_Sohil_Qumi", "Okean_Tubi_Chuqur" };
            foreach (var n in old)
            {
                GameObject o = GameObject.Find(n);
                if (o != null) Destroy(o);
            }
            return;
        }

        // 3. Zaxira: Agar Terrain topilmasa, baland radial relyef qurish:
        string[] oldNames = new string[] { "Ground_Arena", "Orol_Qirgoq_Qumi", "Orol_Markazi_Maysa", "Orol_Sohil_Qumi", "Okean_Tubi_Chuqur" };
        foreach (var n in oldNames)
        {
            GameObject old = GameObject.Find(n);
            if (old != null) Destroy(old);
        }

        Shader s = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard", "Diffuse");

        // 1. Yashil Orol Qirlari va O'rmon Hududi (Radius 0m dan 140m gacha, Balandlik +16.0m dan +4.5m gacha):
        Material groundMat = new Material(s);
        groundMat.color = new Color(0.28f, 0.58f, 0.24f); // To'q zumrad yashil maysa
        groundMat.SetFloat("_Smoothness", 0.15f);
        CreateRadialTerrainMesh("Orol_Markazi_Maysa", 
            new float[] { 0f, 25f, 55f, 90f, 115f, 140f }, 
            new float[] { 16.0f, 15.5f, 13.5f, 10.0f, 7.2f, 4.5f }, 
            groundMat, 64);

        // 2. Keng Qumli Sohil va Qirg'oq (Radius 140m dan 215m gacha, Balandlik +4.5m dan -1.8m gacha):
        Material sandMat = new Material(s);
        sandMat.color = new Color(0.90f, 0.82f, 0.60f); // Issiq oltinrang qum
        sandMat.SetFloat("_Smoothness", 0.20f);
        CreateRadialTerrainMesh("Orol_Sohil_Qumi", 
            new float[] { 140f, 155f, 172f, 185f, 195f, 205f, 215f }, 
            new float[] { 4.5f, 3.2f, 1.85f, 0.85f, 0.25f, -0.65f, -1.80f }, 
            sandMat, 64);

        // 3. Chuqur Okean Tubi (Radius 215m dan 600m gacha, Chuqurlik -1.8m dan -40.0m gacha):
        Material seabedMat = new Material(s);
        seabedMat.color = new Color(0.10f, 0.18f, 0.25f);
        seabedMat.SetFloat("_Smoothness", 0.10f);
        CreateRadialTerrainMesh("Okean_Tubi_Chuqur", 
            new float[] { 215f, 260f, 330f, 440f, 600f }, 
            new float[] { -1.8f, -7.5f, -16.0f, -28.0f, -40.0f }, 
            seabedMat, 64);
    }

    /// <summary>
    /// Haqiqiy 3D Orol sohili va chuqur okean tubi uchun radial qiya relyef yaratuvchi (Island & Seabed Mesh Generator):
    /// </summary>
    public static GameObject CreateRadialTerrainMesh(string name, float[] radii, float[] heights, Material mat, int segments = 64)
    {
        GameObject obj = new GameObject(name);
        obj.transform.position = Vector3.zero;

        Mesh mesh = new Mesh();
        mesh.name = name + "_Mesh";

        int ringCount = radii.Length;
        int vertCount = ringCount * (segments + 1);
        Vector3[] vertices = new Vector3[vertCount];
        Vector2[] uvs = new Vector2[vertCount];

        for (int r = 0; r < ringCount; r++)
        {
            float rad = radii[r];
            float h = heights[r];

            for (int s = 0; s <= segments; s++)
            {
                float angle = (s % segments) * (Mathf.PI * 2f / segments);
                float x = Mathf.Cos(angle) * rad;
                float z = Mathf.Sin(angle) * rad;

                int vertIdx = r * (segments + 1) + s;
                vertices[vertIdx] = new Vector3(x, h, z);
                uvs[vertIdx] = new Vector2(x * 0.035f, z * 0.035f);
            }
        }

        int quadCount = (ringCount - 1) * segments;
        int[] triangles = new int[quadCount * 6];
        int tIdx = 0;

        for (int r = 0; r < ringCount - 1; r++)
        {
            for (int s = 0; s < segments; s++)
            {
                int currentInner = r * (segments + 1) + s;
                int nextInner = currentInner + 1;
                int currentOuter = (r + 1) * (segments + 1) + s;
                int nextOuter = currentOuter + 1;

                triangles[tIdx++] = currentInner;
                triangles[tIdx++] = currentOuter;
                triangles[tIdx++] = nextInner;

                triangles[tIdx++] = nextInner;
                triangles[tIdx++] = currentOuter;
                triangles[tIdx++] = nextOuter;
            }
        }

        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        MeshFilter mf = obj.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;

        MeshRenderer mr = obj.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;

        MeshCollider mc = obj.AddComponent<MeshCollider>();
        mc.sharedMesh = mesh;

        return obj;
    }

    /// <summary>
    /// X va Z koordinatalari bo'yicha orol yuzasining haqiqiy balandligini hisoblash (Terrain Elevation Sampler):
    /// </summary>
    public static float SampleIslandElevation(float x, float z)
    {
        Terrain t = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (t != null && t.terrainData != null)
        {
            Vector3 tp = t.transform.position;
            Vector3 ts = t.terrainData.size;
            if (x < tp.x || x > tp.x + ts.x || z < tp.z || z > tp.z + ts.z)
            {
                return -15.0f;
            }
            return t.SampleHeight(new Vector3(x, 0f, z)) + tp.y;
        }

        float r = Mathf.Sqrt(x * x + z * z);
        if (r <= 25f) return Mathf.Lerp(16.0f, 15.5f, r / 25f);
        if (r <= 55f) return Mathf.Lerp(15.5f, 13.5f, (r - 25f) / 30f);
        if (r <= 90f) return Mathf.Lerp(13.5f, 10.0f, (r - 55f) / 35f);
        if (r <= 115f) return Mathf.Lerp(10.0f, 7.2f, (r - 90f) / 25f);
        if (r <= 140f) return Mathf.Lerp(7.2f, 4.5f, (r - 115f) / 25f);
        if (r <= 155f) return Mathf.Lerp(4.5f, 3.2f, (r - 140f) / 15f);
        if (r <= 172f) return Mathf.Lerp(3.2f, 1.85f, (r - 155f) / 17f);
        if (r <= 185f) return Mathf.Lerp(1.85f, 0.85f, (r - 172f) / 13f);
        if (r <= 195f) return Mathf.Lerp(0.85f, 0.25f, (r - 185f) / 10f);
        if (r <= 205f) return Mathf.Lerp(0.25f, -0.65f, (r - 195f) / 10f);
        if (r <= 215f) return Mathf.Lerp(-0.65f, -1.80f, (r - 205f) / 10f);
        if (r <= 330f) return Mathf.Lerp(-1.80f, -16.0f, (r - 215f) / 115f);
        return Mathf.Lerp(-16.0f, -40.0f, Mathf.Clamp01((r - 330f) / 270f));
    }

    public static void DisablePunctualShadows()
    {
        Light[] allLights = FindObjectsByType<Light>(FindObjectsInactive.Include);
        if (allLights == null) return;
        foreach (Light l in allLights)
        {
            if (l == null) continue;
            if (l.type != LightType.Directional)
            {
                l.shadows = LightShadows.None;
            }
        }
    }

    public static void EnsureDenseIslandForestAtRuntime(Terrain terrain, Vector3 beachPos)
    {
        if (terrain == null) return;

        ChoppableTree[] existing = FindObjectsByType<ChoppableTree>();
        bool needsRespawn = (existing == null || existing.Length < 1100);

        if (needsRespawn && existing != null && existing.Length < 1100)
        {
            foreach (var t in existing)
            {
                if (t != null) Destroy(t.gameObject);
            }
        }
        else if (!needsRespawn)
        {
            return;
        }

        string[] prefabPaths = new string[]
        {
            "Assets/ZNS3D/PLANE_TREE/PREFABS/Plane_Tree.prefab",
            "Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Oak_Tree.prefab",
            "Assets/ForestVision/Optimized/Opt_ForestTree_1.prefab",
            "Assets/ForestVision/Optimized/Opt_Pine Tree.prefab"
        };

        System.Collections.Generic.List<GameObject> loaded = new System.Collections.Generic.List<GameObject>();
        foreach (string p in prefabPaths)
        {
            GameObject pr = IslandAssetRegistry.Load<GameObject>(p);
            if (pr != null) loaded.Add(pr);
        }

        if (loaded.Count == 0) return;

        GameObject container = GameObject.Find("Orol_Ormoni_Daraxtlar");
        if (container == null) container = new GameObject("Orol_Ormoni_Daraxtlar");

        Vector3 shipPos = new Vector3(830.0f, -0.45f, 1170.0f);
        Vector3 oceanDir = (shipPos - beachPos).normalized;
        oceanDir.y = 0f;
        if (oceanDir.sqrMagnitude < 0.01f) oceanDir = new Vector3(0.40f, 0f, 0.91f).normalized;
        Vector3 inlandDir = -oceanDir;
        Vector3 sideDir = Vector3.Cross(Vector3.up, oceanDir);

        Vector3 islandCenter = new Vector3(680f, 0f, 740f);
        int spawned = 0;

        // 1. Sohil ortidagi asosiy tropik o'rmon va qirg'oq bo'yi (450 ta daraxt):
        for (int i = 0; i < 450; i++)
        {
            float fwd = 35.0f + (i * 0.95f);
            float side = (((i % 9) - 4) * 22f) + Mathf.Sin(i * 1.6f) * 45f;
            Vector3 worldPos = beachPos + inlandDir * fwd + sideDir * side;
            if (SpawnSingleTree(worldPos, terrain, loaded[spawned % loaded.Count], spawned, container.transform))
            {
                spawned++;
            }
        }

        // 2. Daryo vodiysi, qishloq atrofi va orol markazi bo'ylab (Yam-yashil qalin o'rmon - 450 ta daraxt):
        for (int i = 0; i < 450; i++)
        {
            float angle = i * 0.17f;
            float rad = 40f + (i * 0.85f);
            Vector3 worldPos = islandCenter + new Vector3(Mathf.Cos(angle) * rad, 0f, Mathf.Sin(angle) * rad);
            if (SpawnSingleTree(worldPos, terrain, loaded[spawned % loaded.Count], spawned, container.transform))
            {
                spawned++;
            }
        }

        // 3. Tog' yonbag'irlari va archazorlar (Baland ignabargli qarag'aylar - Opt_Pine Tree - 350 ta daraxt):
        GameObject pinePrefab = loaded[loaded.Count - 1]; // Opt_Pine Tree
        for (int i = 0; i < 350; i++)
        {
            float rx = Random.Range(320f, 680f);
            float rz = Random.Range(320f, 680f);
            Vector3 worldPos = new Vector3(rx, 0f, rz);
            if (SpawnSingleTree(worldPos, terrain, pinePrefab, spawned, container.transform, 16f, 105f))
            {
                spawned++;
            }
        }

        // 4. Sharqiy, g'arbiy va janubiy qirlar (Orol bo'ylab yam-yashil daraxtzorlar - 380 ta daraxt):
        for (int i = 0; i < 380; i++)
        {
            float angle = (float)i / 380f * Mathf.PI * 2f;
            float r = Random.Range(140f, 420f);
            Vector3 worldPos = islandCenter + new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
            if (SpawnSingleTree(worldPos, terrain, loaded[spawned % loaded.Count], spawned, container.transform))
            {
                spawned++;
            }
        }
    }

    static bool SpawnSingleTree(Vector3 pos, Terrain terrain, GameObject prefab, int index, Transform parent, float minY = 4.0f, float maxY = 115.0f)
    {
        if (terrain == null || prefab == null) return false;
        float worldY = terrain.SampleHeight(pos) + terrain.transform.position.y;
        if (worldY < minY || worldY > maxY) return false;
        if (pos.z > 1018f) return false; // Sohil qumiga daraxt kirmaydi

        pos.y = worldY;
        GameObject treeObj = Instantiate(prefab, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), parent);
        treeObj.name = $"Orol_Daraxti_{index + 1}";
        treeObj.transform.localScale = Vector3.one * Random.Range(0.85f, 1.25f);

#if UNITY_EDITOR
        UnityEditor.GameObjectUtility.RemoveMonoBehavioursWithMissingScript(treeObj);
        foreach (Transform tr in treeObj.GetComponentsInChildren<Transform>(true))
        {
            UnityEditor.GameObjectUtility.RemoveMonoBehavioursWithMissingScript(tr.gameObject);
        }
#endif

        ChoppableTree ct = treeObj.GetComponent<ChoppableTree>();
        if (ct == null) ct = treeObj.AddComponent<ChoppableTree>();
        ct.treeName = $"Orol Daraxti {index + 1}";
        ct.maxHealth = 6;
        ct.currentHealth = 6;
        ct.dropLogCount = 3;

        // GPU Instancing va Soya optimizatsiyasi (900 ta daraxtda ham 60 FPS saqlab qolish uchun!):
        bool castShadow = (index % 4 == 0);
        foreach (Renderer r in treeObj.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            r.shadowCastingMode = castShadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var mats = r.sharedMaterials;
            for (int m = 0; m < mats.Length; m++)
            {
                if (mats[m] != null) mats[m].enableInstancing = true;
            }
        }

        ChoppableTree.EnsureSolidTrunkCollider(treeObj);
        return true;
    }

    public static void EnsureHermitCampAtRuntime(Terrain terrain)
    {
        if (terrain == null) return;
        GameObject camp = GameObject.Find("Orol_Oqsoqoli_Logeri");
        if (camp == null)
        {
            camp = new GameObject("Orol_Oqsoqoli_Logeri");
            camp.AddComponent<IslandHermitCamp>();
        }
        else if (camp.GetComponent<IslandHermitCamp>() == null)
        {
            camp.AddComponent<IslandHermitCamp>();
        }

        Vector3 campPos = new Vector3(745f, 0f, 985f);
        campPos.y = terrain.SampleHeight(campPos) + terrain.transform.position.y;
        camp.transform.position = campPos;
        camp.transform.rotation = Quaternion.Euler(0f, 45f, 0f);
    }

    public static void EnsureIslandMonstersAtRuntime(Terrain terrain, Vector3 beachPos)
    {
        if (terrain == null) return;
        IslandMonsterAI[] existing = FindObjectsByType<IslandMonsterAI>(FindObjectsInactive.Include);
        if (existing != null && existing.Length >= 28) return;

        // Haqiqiy insoniy qiyofadagi zombilar (Humanoid Zombies & BookHead):
        string[] monsterPrefabs = new string[]
        {
            "Assets/Zombie/Prefabs/Zombie1.prefab",
            "Assets/Zombie/Prefabs/Zombie2.prefab",
            "Assets/Zombie/Prefabs/Zombie3.prefab",
            "Assets/prefab/Ready_Zombie_BookHead.prefab"
        };

        Vector3 inlandDir = new Vector3(-0.40f, 0f, -0.91f).normalized;
        Vector3 sideDir = Vector3.Cross(Vector3.up, inlandDir).normalized;

        int count = (existing != null) ? existing.Length : 0;
        for (int i = count; i < 16; i++)
        {
            string pPath = monsterPrefabs[i % monsterPrefabs.Length];
            GameObject prefab = IslandAssetRegistry.Load<GameObject>(pPath);
            if (prefab == null) continue;

            // Orolning keng o'rmon hududlarida, qishloq xarobalari, adirlar va sohil bo'yida to'dalar qilib joylashtirish:
            float offFwd = 35f + ((i % 7) * 22f);
            float offSide = ((i % 2 == 0) ? 1f : -1f) * (18f + ((i / 2) * 14f));
            Vector3 spawnPos = beachPos + inlandDir * offFwd + sideDir * offSide;
            spawnPos.y = terrain.SampleHeight(spawnPos) + terrain.transform.position.y;

            GameObject monsterObj = Instantiate(prefab, spawnPos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            bool isBookHeadPrefab = pPath.IndexOf("BookHead", System.StringComparison.OrdinalIgnoreCase) >= 0;
            monsterObj.name = isBookHeadPrefab ? $"Orol_BookHead_Maxluqi_{i + 1}" : $"Orol_Xavfli_Maxluqi_{i + 1}";

            IslandMonsterAI ai = monsterObj.GetComponent<IslandMonsterAI>();
            if (ai == null) ai = monsterObj.AddComponent<IslandMonsterAI>();
            ai.chaseSpeed = 4.85f;
            ai.detectionRadius = 38.0f;
            ai.attackDistance = 2.0f;
            ai.attackDamage = 20;
            // Eslatma: FPS qotmasligi uchun 28 ta alohida PointLight olib tashlandi!
        }
    }

    /// <summary>
    /// Orolning yashil o'tloqlari va kulba atrofiga tabiiy 3D maysalar (Grass_1..4) ekish:
    /// </summary>
    public static void EnsureIslandGrassAtRuntime(Terrain terrain, Vector3 beachPos)
    {
        if (terrain == null) return;
        if (GameObject.Find("Orol_Yashil_Maysalar") != null) return;

        string[] grassPaths = new string[]
        {
            "Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Grass_1.prefab",
            "Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Grass_2.prefab",
            "Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Grass_3.prefab",
            "Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Grass_4.prefab"
        };

        List<GameObject> grassPrefabs = new List<GameObject>();
        foreach (string p in grassPaths)
        {
            GameObject gp = IslandAssetRegistry.Load<GameObject>(p);
            if (gp != null) grassPrefabs.Add(gp);
        }
        if (grassPrefabs.Count == 0) return;

        GameObject grassRoot = new GameObject("Orol_Yashil_Maysalar");
        Vector3 campPos = (IslandHermitCamp.Instance != null) ? IslandHermitCamp.Instance.transform.position : (beachPos + new Vector3(-25f, 0f, -65f));

        // 115 ta yengil, soyasiz 3D maysa tutamlarini kulba va o'rmon o'tloqlariga ekish (yuqori FPS!):
        for (int i = 0; i < 115; i++)
        {
            Vector2 rnd = Random.insideUnitCircle * 95f;
            Vector3 pos = campPos + new Vector3(rnd.x, 0f, rnd.y);

            // Kulba ichiga maysa o'sib chiqmasligi uchun:
            if (IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.IsPointInsideHouse(pos)) continue;

            float groundY = terrain.SampleHeight(pos) + terrain.transform.position.y;
            if (groundY < 2.2f) continue; // Sohil qumi va suv ostida o'smaydi

            pos.y = groundY - 0.03f;
            GameObject gPrefab = grassPrefabs[i % grassPrefabs.Count];
            GameObject grassObj = Instantiate(gPrefab, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), grassRoot.transform);
            float s = Random.Range(1.0f, 1.65f);
            grassObj.transform.localScale = new Vector3(s, s * Random.Range(0.95f, 1.25f), s);

            // FPS qotmasligi uchun maysa soyalari va colliderlarini o'chiramiz:
            foreach (var col in grassObj.GetComponentsInChildren<Collider>(true)) Destroy(col);
            foreach (var r in grassObj.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }
    }

    private static Terrain s_CleanedSeabedTerrain;

    /// <summary>
    /// Suv ostida va ho'l sohil chizig'ida o'sib qolgan yashil maysalar hamda terrain o't teksturasini tozalab,
    /// haqiqiy qumli va toshloq dengiz tubiga (sandy/pebbly seabed) aylantiradi.
    /// </summary>
    public static void CleanUnderwaterGrassAndPaintSeabed(Terrain terrain)
    {
        if (terrain == null || terrain.terrainData == null) return;
        if (s_CleanedSeabedTerrain == terrain) return;
        s_CleanedSeabedTerrain = terrain;

        TerrainData td = terrain.terrainData;
        Vector3 tPos = terrain.transform.position;
        Vector3 tSize = td.size;

        // A) Suv ostida yoki ho'l qirg'oqda turgan barcha 3D maysa ob'ektlarini olib tashlash:
        Transform[] allTransforms = FindObjectsByType<Transform>(FindObjectsInactive.Exclude);
        for (int i = 0; i < allTransforms.Length; i++)
        {
            Transform tr = allTransforms[i];
            if (tr == null) continue;
            string n = tr.name;
            if (n.StartsWith("Grass_1") || n.StartsWith("Grass_2") || n.StartsWith("Grass_3") || n.StartsWith("Grass_4"))
            {
                // Faqat prefab ildizini tekshiramiz (ichki Leaf bolalarini emas):
                if (n.Contains("_Leaf")) continue;
                float groundY = terrain.SampleHeight(tr.position) + tPos.y;
                if (groundY < 2.2f || tr.position.y < 2.2f)
                {
                    Destroy(tr.gameObject);
                }
            }
        }

        int hmRes = td.heightmapResolution;
        float[,] hm = (hmRes > 1) ? td.GetHeights(0, 0, hmRes, hmRes) : null;

        // B) Terrain ichidagi Detail Grass (mayda 3D maysalar) ni suv ostida butunlay o'chirish:
        if (hm != null && td.detailPrototypes != null && td.detailPrototypes.Length > 0 && td.detailWidth > 0 && td.detailHeight > 0)
        {
            int dw = td.detailWidth;
            int dh = td.detailHeight;
            for (int layer = 0; layer < td.detailPrototypes.Length; layer++)
            {
                int[,] det = td.GetDetailLayer(0, 0, dw, dh, layer);
                bool detChanged = false;
                for (int dz = 0; dz < dh; dz++)
                {
                    int hz = Mathf.Clamp(Mathf.RoundToInt((dz / (float)Mathf.Max(1, dh - 1)) * (hmRes - 1)), 0, hmRes - 1);
                    for (int dx = 0; dx < dw; dx++)
                    {
                        if (det[dz, dx] == 0) continue;
                        int hx = Mathf.Clamp(Mathf.RoundToInt((dx / (float)Mathf.Max(1, dw - 1)) * (hmRes - 1)), 0, hmRes - 1);
                        float worldY = tPos.y + hm[hz, hx] * tSize.y;
                        if (worldY < 2.2f)
                        {
                            det[dz, dx] = 0;
                            detChanged = true;
                        }
                    }
                }
                if (detChanged)
                {
                    td.SetDetailLayer(0, 0, layer, det);
                }
            }
        }

        // C) Terrain splatmapidagi suv osti (va sayoz qirg'oq) yashil maysa qatlamlarini qum va mayda toshga almashtirish:
        int layers = td.alphamapLayers;
        if (hm != null && layers >= 2 && td.terrainLayers != null && td.terrainLayers.Length >= 2)
        {
            int sandIdx = -1;
            int dirtIdx = -1;
            bool[] isGrassLayer = new bool[layers];
            bool anyGrassLayer = false;

            for (int l = 0; l < layers; l++)
            {
                TerrainLayer tl = (l < td.terrainLayers.Length) ? td.terrainLayers[l] : null;
                string ln = (tl != null && !string.IsNullOrEmpty(tl.name)) ? tl.name.ToLowerInvariant() : "";
                if (ln.Contains("sand"))
                {
                    if (sandIdx < 0) sandIdx = l;
                }
                else if (ln.Contains("dirt") || ln.Contains("cliff") || ln.Contains("rock"))
                {
                    if (dirtIdx < 0) dirtIdx = l;
                }

                if (ln.Contains("grass") || ln.Contains("moss"))
                {
                    isGrassLayer[l] = true;
                    anyGrassLayer = true;
                }
            }

            if (sandIdx < 0) sandIdx = 0;
            if (anyGrassLayer)
            {
                int aw = td.alphamapWidth;
                int ah = td.alphamapHeight;
                float[,,] alpha = td.GetAlphamaps(0, 0, aw, ah);
                bool dirty = false;

                for (int az = 0; az < ah; az++)
                {
                    int hz = Mathf.Clamp(Mathf.RoundToInt((az / (float)Mathf.Max(1, ah - 1)) * (hmRes - 1)), 0, hmRes - 1);
                    for (int ax = 0; ax < aw; ax++)
                    {
                        int hx = Mathf.Clamp(Mathf.RoundToInt((ax / (float)Mathf.Max(1, aw - 1)) * (hmRes - 1)), 0, hmRes - 1);
                        float worldY = tPos.y + hm[hz, hx] * tSize.y;
                        if (worldY >= 1.60f) continue;

                        float grassSum = 0f;
                        for (int l = 0; l < layers; l++)
                        {
                            if (isGrassLayer[l]) grassSum += alpha[az, ax, l];
                        }
                        if (grassSum <= 0.01f) continue;

                        float removeFactor = (worldY <= 0.45f)
                            ? 1.0f
                            : Mathf.Clamp01((1.60f - worldY) / (1.60f - 0.45f));

                        float totalRemoved = 0f;
                        for (int l = 0; l < layers; l++)
                        {
                            if (isGrassLayer[l] && alpha[az, ax, l] > 0f)
                            {
                                float removed = alpha[az, ax, l] * removeFactor;
                                alpha[az, ax, l] -= removed;
                                totalRemoved += removed;
                            }
                        }

                        if (totalRemoved > 0.001f)
                        {
                            if (worldY < -0.60f && dirtIdx >= 0 && dirtIdx != sandIdx)
                            {
                                alpha[az, ax, sandIdx] += totalRemoved * 0.70f;
                                alpha[az, ax, dirtIdx] += totalRemoved * 0.30f;
                            }
                            else
                            {
                                alpha[az, ax, sandIdx] += totalRemoved;
                            }

                            float sum = 0f;
                            for (int l = 0; l < layers; l++) sum += alpha[az, ax, l];
                            if (sum > 0.0001f)
                            {
                                float inv = 1.0f / sum;
                                for (int l = 0; l < layers; l++) alpha[az, ax, l] *= inv;
                            }
                            dirty = true;
                        }
                    }
                }

                if (dirty)
                {
                    td.SetAlphamaps(0, 0, alpha);
                }
            }
        }
    }

    /// <summary>
    /// Foydalanuvchi yuklagan uylar (Medieval House va Biskupin Tower) orqali orolda tashlandiq qishloq yaratish:
    /// </summary>
    public static void EnsureIslandSettlementAtRuntime(Terrain terrain)
    {
        if (terrain == null) return;
        if (GameObject.Find("Orol_Tashlandiq_Qishlogi") != null) return;

        GameObject villageRoot = new GameObject("Orol_Tashlandiq_Qishlogi");

        GameObject medHousePrefab = IslandAssetRegistry.Load<GameObject>("Assets/Medieval_house_lite/Prefabs/medieval_house_lite_v2.prefab");
        GameObject towerPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Models/Biskupin_Tower/Biskupin_Tower.fbx");
        Texture2D towerTex = IslandAssetRegistry.Load<Texture2D>("Assets/Models/Biskupin_Tower/color_palette.png");
        Shader urpLit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard", "Diffuse");

        // 1. Qirg'oq Uyi (Coastal Fisherman Lodge) - sohil va o'rmon oralig'idagi yo'lda:
        if (medHousePrefab != null)
        {
            Vector3 p1 = new Vector3(720f, 0f, 945f);
            p1.y = terrain.SampleHeight(p1) + terrain.transform.position.y;
            GameObject h1 = Instantiate(medHousePrefab, p1, Quaternion.Euler(0f, 48f, 0f), villageRoot.transform);
            h1.name = "Tashlandiq_Qirg'oq_Uyi";
            h1.transform.localScale = Vector3.one * 0.95f;
            SetupCleanHouseColliders(h1, new Vector3(10f, 8f, 8f));
            AddWarmHouseLantern(h1, new Vector3(0f, 2.5f, -2.5f));

            // 2. O'rmon Qishloq Uyi (Forest Cottage) - o'rmon tozaligi va daraxtzor ichida:
            Vector3 p2 = new Vector3(785f, 0f, 1010f);
            p2.y = terrain.SampleHeight(p2) + terrain.transform.position.y;
            GameObject h2 = Instantiate(medHousePrefab, p2, Quaternion.Euler(0f, -65f, 0f), villageRoot.transform);
            h2.name = "Tashlandiq_O'rmon_Uyi";
            h2.transform.localScale = Vector3.one * 0.95f;
            SetupCleanHouseColliders(h2, new Vector3(10f, 8f, 8f));
            AddWarmHouseLantern(h2, new Vector3(0f, 2.5f, -2.5f));

            // 3. Janubiy Qoya Uyi (South Ridge House):
            Vector3 p3 = new Vector3(765f, 0f, 925f);
            p3.y = terrain.SampleHeight(p3) + terrain.transform.position.y;
            GameObject h3 = Instantiate(medHousePrefab, p3, Quaternion.Euler(0f, 120f, 0f), villageRoot.transform);
            h3.name = "Tashlandiq_Tog'_Uyi";
            h3.transform.localScale = Vector3.one * 0.90f;
            SetupCleanHouseColliders(h3, new Vector3(10f, 8f, 8f));
            AddWarmHouseLantern(h3, new Vector3(0f, 2.5f, -2.5f));
        }

        // 4. Qadimiy Yog'och Qo'riq Minorasi (Biskupin Watchtower):
        if (towerPrefab != null)
        {
            Vector3 pt = new Vector3(705f, 0f, 985f);
            pt.y = terrain.SampleHeight(pt) + terrain.transform.position.y;
            GameObject tower = Instantiate(towerPrefab, pt, Quaternion.Euler(0f, 28f, 0f), villageRoot.transform);
            tower.name = "Qadimiy_Qo'riq_Minorasi";
            tower.transform.localScale = Vector3.one * 0.45f;

            if (towerTex != null && urpLit != null)
            {
                if (s_watchtowerMat == null)
                {
                    s_watchtowerMat = new Material(urpLit);
                    s_watchtowerMat.SetTexture("_BaseMap", towerTex);
                    s_watchtowerMat.SetFloat("_Smoothness", 0.15f);
                    s_watchtowerMat.enableInstancing = true;
                }
                foreach (var r in tower.GetComponentsInChildren<Renderer>(true))
                {
                    r.sharedMaterial = s_watchtowerMat;
                }
            }

            SetupCleanHouseColliders(tower, new Vector3(7f, 18f, 7f));
            AddWarmHouseLantern(tower, new Vector3(0f, 9.5f, 0f));
        }
    }

    private static Material s_watchtowerMat;

    private static void SetupCleanHouseColliders(GameObject root, Vector3 boxSize)
    {
        // Mayda sticking/tiqilish chaqiruvchi kollayderlarni tozalab, silliq BoxCollider o'rnatamiz:
        foreach (var c in root.GetComponentsInChildren<Collider>())
        {
            Destroy(c);
        }
        BoxCollider bc = root.AddComponent<BoxCollider>();
        bc.size = boxSize;
        bc.center = new Vector3(0f, boxSize.y * 0.5f, 0f);
    }

    private static void AddWarmHouseLantern(GameObject parent, Vector3 localPos)
    {
        GameObject lamp = new GameObject("Warm_Lantern");
        lamp.transform.SetParent(parent.transform, false);
        lamp.transform.localPosition = localPos;
        Light lt = lamp.AddComponent<Light>();
        lt.type = LightType.Point;
        lt.color = new Color(1.0f, 0.72f, 0.35f);
        lt.range = 10.0f;
        lt.intensity = 1.8f;
        lt.shadows = LightShadows.None;
    }

    public static void EnsureIslandRiverAtRuntime()
    {
        if (IslandRiverSystem.Instance != null || GameObject.Find("Orol_Haqiqiy_Daryosi") != null) return;
        GameObject riverObj = new GameObject("Orol_Haqiqiy_Daryosi");
        riverObj.AddComponent<IslandRiverSystem>();
    }
}

/// <summary>
/// Tsunami to'lqini yuzasidagi suv va ko'pik normal-xaritasini jonli siljituvchi yengil komponent.
/// </summary>
public class TsunamiWaterScroller : MonoBehaviour
{
    public Material waterMat;

    void Update()
    {
        if (waterMat == null) return;
        float t = Time.time;
        waterMat.SetTextureOffset("_BaseMap", new Vector2(t * 0.08f, 0f));
        if (waterMat.HasProperty("_BumpMap"))
        {
            waterMat.SetTextureOffset("_BumpMap", new Vector2(t * 0.22f, -t * 0.35f));
        }
    }
}

/// <summary>
/// Sohildagi halokatga uchragan kemada vaqt-vaqti bilan haqiqiy yog'och g'ichirlashi ovozini chaluvchi komponent.
/// </summary>
public class ShipWreckCreakAmbient : MonoBehaviour
{
    public AudioSource source;
    public AudioClip clip;
    private float nextCreakTimer = 2.5f;

    void Update()
    {
        if (source == null || clip == null || IslandDemoMenuManager.IsMenuOpen) return;
        nextCreakTimer -= Time.deltaTime;
        if (nextCreakTimer <= 0f)
        {
            nextCreakTimer = Random.Range(5.0f, 11.0f);
            source.pitch = Random.Range(0.78f, 0.96f);
            source.PlayOneShot(clip, 0.42f * IslandDemoMenuManager.AmbientVolume);
        }
    }
}
