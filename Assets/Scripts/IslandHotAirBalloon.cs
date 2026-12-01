using UnityEngine;

/// <summary>
/// Orol Havo Shari (Rideable Hot Air Balloon).
/// - Oqsoqol uyi yaqinidagi ochiq maydonda joylashadi (Xaritada [M] "🎈 Havo Shari" deb ko'rinadi).
/// - [E] bilan savatga chiqib, butun orol uzra va narigi tomonidagi eng katta tog'ga 20 soniyada uchib borish mumkin!
/// - Boshqaruv:
///   [Space] — Olovni yoqib yuqoriga ko'tarilish
///   [C] / [LeftCtrl] — Pastga tushish va qo'nish
///   [W / A / S / D] — Istalgan yo'nalishda uchish (18 m/s)
///   [E] — Savatdan chiqish (xavfsiz qo'nish)
/// </summary>
public class IslandHotAirBalloon : MonoBehaviour
{
    public static IslandHotAirBalloon Instance { get; private set; }
    public static bool IsPlayerFlying => Instance != null && Instance.isPlayerInside;

    public static bool IsNearBalloon(Vector3 pos, float threshold = 28.0f)
    {
        if (Instance == null) return false;
        Vector3 bPos = Instance.transform.position;
        float dx = pos.x - bPos.x;
        float dz = pos.z - bPos.z;
        return (dx * dx + dz * dz) <= (threshold * threshold);
    }

    [Header("Haqiqiy Issiq Havo Uchish Fizikasi")]
    public int balloonSpeedLevel = 1; // 1=19m/s, 2=30m/s, 3=44m/s+Turbo, 4=62m/s+Turbo
    public float horizontalSpeed = 19.0f;
    public float climbSpeed = 9.5f;
    public float maxAltitudeAboveGround = 145.0f;
    public float ambientAirTemp = 24.0f;
    public float neutralBuoyancyTemp = 68.0f; // 68°C dan oshganda haqiqiy ko'tarilish kuchi paydo bo'ladi!
    public float maxAirTemp = 128.0f;

    public bool isPlayerInside = false;
    public bool HasHermitAboard { get; private set; }
    public bool HasDogAboard { get; private set; }

    [Header("Oqsoqol Ruxsati va Yoqilg'i")]
    public bool isBalloonUnlocked = true; // Do'kon soddalashtirilgani uchun havo shari boshidan tayyor!

    public void UnlockBalloon()
    {
        isBalloonUnlocked = true;
        PlayerPrefs.SetInt("HotAirBalloonUnlocked", 1);
        PlayerPrefs.Save();
    }

    [Header("Tashqi Haqiqiy 3D Model (Ixtiyoriy)")]
    public GameObject customBalloonPrefab;

    private FirstPersonPlayerController player;
    private Terrain cachedTerrain;
    private Transform flameVisual;
    private GameObject vefectsBurnerFire;
    private readonly System.Collections.Generic.List<GameObject> hiddenWhileRidingObjs = new System.Collections.Generic.List<GameObject>(4);
    private Light burnerLight;
    private AudioSource burnerAudio;
    private Vector3 velocity;
    private float currentAirTemp = 32.0f;
    private float fogBoundaryNotifyCooldown = 0f;
    private bool initialized = false;
    private GUIStyle flightHudStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("Orol_Havo_Shari");
        obj.AddComponent<IslandHotAirBalloon>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        isBalloonUnlocked = true;
        ApplySpeedLevelStats();
    }

    public float GetSpeedForLevel(int lv)
    {
        switch (Mathf.Clamp(lv, 1, 4))
        {
            case 1: return 19.0f;
            case 2: return 30.0f;
            case 3: return 44.0f;
            default: return 62.0f;
        }
    }

    public int GetNextSpeedUpgradeCost()
    {
        switch (balloonSpeedLevel)
        {
            case 1: return 15;
            case 2: return 30;
            case 3: return 50;
            default: return 0;
        }
    }

    public void ApplySpeedLevelStats()
    {
        balloonSpeedLevel = Mathf.Clamp(balloonSpeedLevel, 1, 4);
        switch (balloonSpeedLevel)
        {
            case 1:
                horizontalSpeed = 19.0f;
                climbSpeed = 9.5f;
                break;
            case 2:
                horizontalSpeed = 30.0f;
                climbSpeed = 13.5f;
                break;
            case 3:
                horizontalSpeed = 44.0f;
                climbSpeed = 18.0f;
                break;
            case 4:
                horizontalSpeed = 62.0f;
                climbSpeed = 23.0f;
                break;
        }
    }

    public void UpgradeBalloonSpeed()
    {
        if (balloonSpeedLevel >= 4) return;
        balloonSpeedLevel = Mathf.Clamp(balloonSpeedLevel + 1, 1, 4);
        ApplySpeedLevelStats();
        if (PlayerParachuteSystem.Instance != null)
        {
            PlayerParachuteSystem.Instance.parachuteSpeedLevel = balloonSpeedLevel;
            PlayerParachuteSystem.Instance.ApplySpeedLevelStats();
        }
        if (player != null)
        {
            string turboNote = (balloonSpeedLevel >= 3) ? " + [Shift] TURBO!" : "";
            player.ShowNotification(Loc.T(
                $"<color=#FFD700>🎈 <b>HAVO SHARI KUCHAYTIRILDI (Lv.{balloonSpeedLevel}/4)!</b>\nYangi uchish tezligi: <b>{horizontalSpeed:F0} m/s</b>{turboNote}</color>",
                $"<color=#FFD700>🎈 <b>HOT AIR BALLOON UPGRADED (Lv.{balloonSpeedLevel}/4)!</b>\nNew flight speed: <b>{horizontalSpeed:F0} m/s</b>{turboNote}</color>",
                $"<color=#FFD700>🎈 <b>ВОЗДУШНЫЙ ШАР УЛУЧШЕН (Ур.{balloonSpeedLevel}/4)!</b>\nНовая скорость: <b>{horizontalSpeed:F0} м/с</b>{turboNote}</color>"
            ), 5.0f);
        }
    }

    public void ResetBalloonForNewGame()
    {
        isPlayerInside = false;
        SetOverheadBurnerVisible(true);
        DisembarkCompanionsSafely();
        velocity = Vector3.zero;
        currentAirTemp = ambientAirTemp;
        balloonSpeedLevel = 1;
        ApplySpeedLevelStats();
        if (cachedTerrain == null) cachedTerrain = Terrain.activeTerrain;
        if (cachedTerrain != null) PlaceOnSafeMeadow(cachedTerrain);
    }

    void Update()
    {
        if (IslandDemoMenuManager.IsMenuOpen) return;

        if (player == null)
        {
            player = FirstPersonPlayerController.Instance;
            if (player == null) player = FindAnyObjectByType<FirstPersonPlayerController>();
        }

        if (!initialized && Terrain.activeTerrain != null)
        {
            initialized = true;
            cachedTerrain = Terrain.activeTerrain;
            PlaceOnSafeMeadow(cachedTerrain);
            BuildVisualHotAirBalloon();
            SetupBurnerAudio();
        }

        if (!initialized || player == null) return;

        if (!isPlayerInside)
        {
            // Agar Havo Shari parashyutda sakralgandan keyin havoda qolgan bo'lsa, havosi sovib SEKIN-ASTA YERGA QO'NADI!
            float gY = cachedTerrain != null
                ? (cachedTerrain.SampleHeight(transform.position) + cachedTerrain.transform.position.y)
                : 0f;
            float targetLandY = Mathf.Max(gY + 0.08f, 0.35f);

            // Faqat chindan suv ustida (dengizda) qolib ketgan bo'lsagina [R] bilan chaqirish ko'rsatiladi; sohil/yerga o'zi uchib ketmaydi!
            bool isOverWater = (gY < 0.15f);

            if (transform.position.y > targetLandY + 0.05f)
            {
                currentAirTemp = Mathf.MoveTowards(currentAirTemp, ambientAirTemp, 18.0f * Time.deltaTime);
                velocity.x = Mathf.Lerp(velocity.x, 0f, Time.deltaTime * 1.6f);
                velocity.z = Mathf.Lerp(velocity.z, 0f, Time.deltaTime * 1.6f);
                velocity.y = Mathf.Lerp(velocity.y, -6.2f, Time.deltaTime * 2.0f);

                Vector3 p = transform.position + velocity * Time.deltaTime;
                float nextGY = cachedTerrain != null
                    ? (cachedTerrain.SampleHeight(p) + cachedTerrain.transform.position.y)
                    : 0f;
                float nextLandY = Mathf.Max(nextGY + 0.08f, 0.35f);
                if (p.y <= nextLandY)
                {
                    p.y = nextLandY;
                    velocity = Vector3.zero;
                    if (HasHermitAboard || HasDogAboard)
                    {
                        transform.position = p;
                        DisembarkCompanionsSafely();
                    }
                }
                transform.position = p;
            }
            else
            {
                velocity = Vector3.zero;
                if (HasHermitAboard || HasDogAboard)
                {
                    DisembarkCompanionsSafely();
                }
            }

            // Yerga tushgan holda mayin shamolda chayqalib turadi:
            float sway = Mathf.Sin(Time.time * 1.1f) * 2.0f;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(sway * 0.35f, transform.eulerAngles.y, sway), Time.deltaTime * 3f);

            if (flameVisual != null) flameVisual.localScale = Vector3.Lerp(flameVisual.localScale, new Vector3(0.16f, 0.22f, 0.16f), Time.deltaTime * 4f);
            if (vefectsBurnerFire != null) vefectsBurnerFire.transform.localScale = Vector3.Lerp(vefectsBurnerFire.transform.localScale, Vector3.one * 0.05f, Time.deltaTime * 4f);
            if (burnerLight != null) burnerLight.intensity = Mathf.Lerp(burnerLight.intensity, 1.1f, Time.deltaTime * 4f);
            if (burnerAudio != null && burnerAudio.isPlaying) burnerAudio.volume = Mathf.Lerp(burnerAudio.volume, 0.06f, Time.deltaTime * 3f);

            if (!player.isOnShipDeck && !player.isIntroCutsceneActive)
            {
                float dist = Vector3.Distance(player.transform.position, transform.position + Vector3.up * 1.0f);

                // 1. Agar havo shari suvda qolib ketgan bo'lsa, arqon bilan qirg'oqqa tortib olish:
                if (dist <= 60.0f && isOverWater)
                {
                    player.SetInteractionPrompt(Loc.T(
                        "🎈 [R] Havo Sharini Qirg'oqqa Qaytarish (Quruqlikka Tortish)",
                        "🎈 [R] Pull Hot Air Balloon Back to Shore",
                        "🎈 [R] Подтянуть воздушный шар к берегу"
                    ), 0.2f);
                    if (Input.GetKeyDown(KeyCode.R))
                    {
                        RecallBalloonToShore();
                    }
                }

                // 2. Savatga chiqish (faqat shar tomoniga qaraganda va yaqin turganda ishlaydi, yerda yotgan buyumlarga xalaqit bermaydi):
                float boardRange = isOverWater ? 6.5f : 5.2f;
                if (dist <= boardRange)
                {
                    Vector3 basketFocusPos = transform.position + Vector3.up * 1.1f;
                    if (isBalloonUnlocked)
                    {
                        IslandInteractionFocus.RegisterCandidate(
                            "hot_air_balloon",
                            Loc.T(
                                "🎈 [E] Havo Shariga Chiqish (Orol uzra erkin uchish)",
                                "🎈 [E] Board Hot Air Balloon (Free Island Flight)",
                                "🎈 [E] Сесть в воздушный шар (Свободный полёт)"
                            ),
                            basketFocusPos,
                            boardRange,
                            0.72f,
                            false,
                            dist,
                            -2.0f,
                            () => EnterBalloon());
                    }
                    else
                    {
                        IslandInteractionFocus.RegisterCandidate(
                            "hot_air_balloon_locked",
                            Loc.T(
                                "🔒 [Qulflangan] Havo Shari Oqsoqolniki! Uni uchirish uchun Oqsoqoldan ruxsat/yoqilg'i oling.",
                                "🔒 [Locked] The Balloon belongs to the Elder! Get permission/fuel from him to fly.",
                                "🔒 [Закрыто] Воздушный шар принадлежит Старейшине! Получите разрешение или топливо у него."
                            ),
                            basketFocusPos,
                            boardRange,
                            0.72f,
                            false,
                            dist,
                            -2.0f,
                            null);
                    }
                }
            }
        }
        else
        {
            HandleBalloonFlight();
        }
    }

    void LateUpdate()
    {
        if (isPlayerInside && player != null)
        {
            if (hiddenWhileRidingObjs.Count > 0 && hiddenWhileRidingObjs[0] != null && hiddenWhileRidingObjs[0].activeSelf)
            {
                SetOverheadBurnerVisible(false);
            }
            // O'yinchini ixcham savatda pastki manzarani bemalol ko'radigan balandlikda ushlab turish:
            player.transform.position = transform.TransformPoint(new Vector3(0f, 0.56f, 0.26f));
        }

        if (HasHermitAboard && HermitAutonomousAI.Instance != null)
        {
            HermitAutonomousAI.Instance.transform.position = transform.TransformPoint(new Vector3(-0.45f, 0.22f, -0.32f));
            HermitAutonomousAI.Instance.transform.rotation = transform.rotation;
        }

        if (HasDogAboard && HermitCompanionDog.Instance != null)
        {
            HermitCompanionDog.Instance.transform.position = transform.TransformPoint(new Vector3(0.45f, 0.22f, -0.32f));
            HermitCompanionDog.Instance.transform.rotation = transform.rotation;
        }
    }

    private void PlaceOnSafeMeadow(Terrain terrain)
    {
        // Oqsoqol uyi yaqinidagi daraxtsiz, tekis ochiq maydonni tanlash:
        Vector3 campPos = (IslandHermitCamp.Instance != null)
            ? IslandHermitCamp.Instance.transform.position
            : new Vector3(745f, 5f, 985f);

        Vector3[] offsets = new Vector3[]
        {
            new Vector3(19.0f, 0f, -11.0f),
            new Vector3(-18.0f, 0f, -14.0f),
            new Vector3(24.0f, 0f, 6.0f),
            new Vector3(14.0f, 0f, -22.0f),
            new Vector3(-22.0f, 0f, 6.0f)
        };

        TerrainData td = terrain.terrainData;
        Vector3 tPos = terrain.transform.position;
        Vector3 tSize = td != null ? td.size : Vector3.one;
        ChoppableTree[] allTrees = FindObjectsByType<ChoppableTree>();

        Vector3 bestPos = campPos + offsets[0];
        float bestScore = float.MaxValue;

        for (int i = 0; i < offsets.Length; i++)
        {
            Vector3 cand = campPos + offsets[i];
            float y = terrain.SampleHeight(cand) + tPos.y;
            if (y < 2.2f) continue;

            float steep = 0f;
            if (td != null)
            {
                float nx = Mathf.Clamp01((cand.x - tPos.x) / Mathf.Max(1f, tSize.x));
                float nz = Mathf.Clamp01((cand.z - tPos.z) / Mathf.Max(1f, tSize.z));
                steep = td.GetSteepness(nx, nz);
            }

            int nearbyTrees = 0;
            if (allTrees != null)
            {
                for (int t = 0; t < allTrees.Length; t++)
                {
                    if (allTrees[t] == null) continue;
                    Vector3 tp = allTrees[t].transform.position;
                    float dx = tp.x - cand.x;
                    float dz = tp.z - cand.z;
                    if (dx * dx + dz * dz < 81f) nearbyTrees++;
                }
            }

            float score = nearbyTrees * 100f + steep;
            if (score < bestScore)
            {
                bestScore = score;
                bestPos = cand;
            }
        }

        float bestY = terrain.SampleHeight(bestPos) + tPos.y;
        transform.position = new Vector3(bestPos.x, bestY + 0.08f, bestPos.z);
        ClearTreesAroundBalloonPad(transform.position, terrain, 8.5f);
    }

    private static void ClearTreesAroundBalloonPad(Vector3 center, Terrain terrain, float radius)
    {
        float rSq = radius * radius;

        // 1. Kesiladigan ChoppableTree daraxtlarini savat atrofidagi 8.5m maydondan tozalash:
        ChoppableTree[] allTrees = FindObjectsByType<ChoppableTree>();
        if (allTrees != null)
        {
            for (int i = 0; i < allTrees.Length; i++)
            {
                if (allTrees[i] == null) continue;
                Vector3 tp = allTrees[i].transform.position;
                float dx = tp.x - center.x;
                float dz = tp.z - center.z;
                if (dx * dx + dz * dz <= rSq)
                {
                    Destroy(allTrees[i].gameObject);
                }
            }
        }

        // 2. TerrainData ichidagi daraxt nusxalarini (treeInstances) tozalash:
        if (terrain != null && terrain.terrainData != null)
        {
            TerrainData td = terrain.terrainData;
            TreeInstance[] instances = td.treeInstances;
            if (instances != null && instances.Length > 0)
            {
                Vector3 tPos = terrain.transform.position;
                Vector3 tSize = td.size;
                var kept = new System.Collections.Generic.List<TreeInstance>(instances.Length);
                bool changed = false;
                for (int i = 0; i < instances.Length; i++)
                {
                    float wx = tPos.x + instances[i].position.x * tSize.x;
                    float wz = tPos.z + instances[i].position.z * tSize.z;
                    float dx = wx - center.x;
                    float dz = wz - center.z;
                    if (dx * dx + dz * dz <= rSq)
                    {
                        changed = true;
                        continue;
                    }
                    kept.Add(instances[i]);
                }
                if (changed)
                {
                    td.SetTreeInstances(kept.ToArray(), false);
                }
            }
        }

        // 3. Sahna/biom konteynerlaridagi boshqa daraxt/butalarni tozalash:
        string[] containerNames = { "Orol_Ormoni_Daraxtlar", "Orol_Tabiat_Zonalari" };
        for (int c = 0; c < containerNames.Length; c++)
        {
            GameObject cont = GameObject.Find(containerNames[c]);
            if (cont == null) continue;
            Renderer[] rends = cont.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < rends.Length; r++)
            {
                if (rends[r] == null) continue;
                Transform tr = rends[r].transform;
                float dx = tr.position.x - center.x;
                float dz = tr.position.z - center.z;
                if (dx * dx + dz * dz <= rSq)
                {
                    rends[r].gameObject.SetActive(false);
                }
            }
        }
    }

    public void RecallBalloonToShore()
    {
        if (player == null) return;
        Vector3 safePos = player.transform.position + player.transform.forward * 4.2f;
        if (cachedTerrain != null)
        {
            float gy = cachedTerrain.SampleHeight(safePos) + cachedTerrain.transform.position.y;
            safePos.y = Mathf.Max(gy + 0.08f, 2.0f);
        }
        else
        {
            safePos.y = Mathf.Max(safePos.y, 2.0f);
        }
        transform.position = safePos;
        velocity = Vector3.zero;
        currentAirTemp = ambientAirTemp;
        player.ShowNotification(Loc.T(
            "<color=#FFD700>🎈 <b>HAVO SHARI QIRG'OQQA QAYTARILDI!</b>\nArqon yordamida xavfsiz quruqlikka tortib olindi.</color>",
            "<color=#FFD700>🎈 <b>BALLOON PULLED BACK TO SHORE!</b>\nSafely reeled onto dry land with the rope.</color>",
            "<color=#FFD700>🎈 <b>ШАР ПОДТЯНУТ К БЕРЕГУ!</b>\nБезопасно вытянут на сушу канатом.</color>"
        ), 4.0f);
    }

    private void EnterBalloon()
    {
        isPlayerInside = true;
        SetOverheadBurnerVisible(false);
        velocity = Vector3.zero;
        currentAirTemp = neutralBuoyancyTemp; // Neytral holat: tugma bosmaguncha o'zidan-o'zi ko'tarilmaydi!

        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        player.isOnShipDeck = false;
        player.isInWater = false;
        player.isSwimming = false;
        player.transform.position = transform.TransformPoint(new Vector3(0f, 0.56f, 0.26f));
        player.ApplyActiveHotbarSlot();

        HasHermitAboard = false;
        HasDogAboard = false;
        if (HermitCompanionDog.Instance != null && HermitCompanionDog.Instance.IsFollowingPlayer)
        {
            HasDogAboard = true;
            HermitCompanionDog.Instance.SetRidingBalloon(true);
        }

        if (burnerAudio != null && !burnerAudio.isPlaying) burnerAudio.Play();

        string squadNote = HasDogAboard
            ? Loc.T("\n🐶 Sodiq itingiz Bo'ron ham katta savatga chiqdi!", "\n🐶 Your loyal dog Storm also boarded the large basket!", "\n🐶 Ваша верная собака Буря тоже села в корзину!")
            : "";

        player.ShowNotification(Loc.T(
            $"<color=#FFD700>🎈 <b>KATTA HAVO SHARI!</b> [Space] bosib tursangiz ko'tariladi | [C] pastga tushish | [WASD] uchish | [F] parashyutda sakrash!{squadNote}</color>",
            $"<color=#FFD700>🎈 <b>LARGE HOT AIR BALLOON!</b> Hold [Space] to rise | [C] descend | [WASD] fly | [F] parachute jump!{squadNote}</color>",
            $"<color=#FFD700>🎈 <b>БОЛЬШОЙ ВОЗДУШНЫЙ ШАР!</b> Удерж. [Space] вверх | [C] вниз | [WASD] полёт | [F] прыжок с парашютом!{squadNote}</color>"
        ), 6.5f);
    }

    private void SkydiveFromBalloon()
    {
        // Parashyut mavjudligini qat'iy tekshirish:
        if (PlayerParachuteSystem.Instance == null || (!PlayerParachuteSystem.Instance.hasParachutePacked && PlayerParachuteSystem.Instance.parachuteCount <= 0))
        {
            if (player != null)
            {
                player.ShowNotification(Loc.T(
                    "<color=#FF4444>⚠️ <b>PARASHYUTINGIZ YO'Q!</b> Parashyutni faqat Orol Oqsoqolidan ([B] do'konida) sotib olishingiz mumkin. Halok bo'lmaslik uchun [C] bilan pastga tushing!</color>",
                    "<color=#FF4444>⚠️ <b>NO PARACHUTE!</b> You can only buy a parachute from the Elder's shop [B]. Hold [C] to descend safely!</color>",
                    "<color=#FF4444>⚠️ <b>НЕТ ПАРАШЮТА!</b> Парашют можно купить только у Старейшины [B]. Спуститесь клавишей [C]!</color>"
                ), 4.5f);
            }
            return;
        }

        isPlayerInside = false;
        SetOverheadBurnerVisible(true);
        Vector3 jumpPos = transform.position + transform.right * 1.65f + Vector3.down * 0.4f;

        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        player.transform.position = jumpPos;
        Physics.SyncTransforms();
        if (cc != null) cc.enabled = true;
        player.ApplyActiveHotbarSlot();

        // Olingan haqiqiy parashyutdan foydalaniladi (forceOpen = false):
        PlayerParachuteSystem.Instance.OpenParachute(false);
    }

    private void ExitBalloon()
    {
        isPlayerInside = false;
        SetOverheadBurnerVisible(true);
        velocity = Vector3.zero;

        float groundY = transform.position.y;
        if (cachedTerrain != null)
        {
            groundY = cachedTerrain.SampleHeight(transform.position) + cachedTerrain.transform.position.y;
        }

        // Havo sharini ham yerga xavfsiz qo'ndirish:
        Vector3 exitPos = transform.position + transform.right * 2.45f;
        if (cachedTerrain != null)
        {
            float egY = cachedTerrain.SampleHeight(exitPos) + cachedTerrain.transform.position.y;
            float landY = Mathf.Max(groundY + 0.08f, 0.35f);
            exitPos.y = Mathf.Max(egY + 0.25f, 0.50f);
            transform.position = new Vector3(transform.position.x, landY, transform.position.z);
        }
        currentAirTemp = ambientAirTemp;

        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        player.transform.position = exitPos;
        Physics.SyncTransforms();
        if (cc != null) cc.enabled = true;
        player.ApplyActiveHotbarSlot();

        DisembarkCompanionsSafely();

        player.ShowNotification(Loc.T(
            "<color=#7CFC00>🎈 Havo sharidan muvaffaqiyatli qo'ndingiz!</color>",
            "<color=#7CFC00>🎈 Successfully landed and exited the balloon!</color>",
            "<color=#7CFC00>🎈 Вы успешно приземлились на воздушном шаре!</color>"
        ), 3.0f);
    }

    private void DisembarkCompanionsSafely()
    {
        if (HasHermitAboard && HermitAutonomousAI.Instance != null)
        {
            Vector3 ep = transform.position + transform.right * 3.8f + transform.forward * 1.0f;
            if (cachedTerrain != null)
            {
                ep.y = Mathf.Max(cachedTerrain.SampleHeight(ep) + cachedTerrain.transform.position.y + 0.05f, 0.40f);
            }
            HermitAutonomousAI.Instance.transform.position = ep;
            HermitAutonomousAI.Instance.SetRidingBalloon(false);
        }
        if (HasDogAboard && HermitCompanionDog.Instance != null)
        {
            Vector3 dp = transform.position - transform.right * 3.8f + transform.forward * 1.0f;
            if (cachedTerrain != null)
            {
                dp.y = Mathf.Max(cachedTerrain.SampleHeight(dp) + cachedTerrain.transform.position.y + 0.05f, 0.40f);
            }
            HermitCompanionDog.Instance.transform.position = dp;
            HermitCompanionDog.Instance.SetRidingBalloon(false);
        }
        HasHermitAboard = false;
        HasDogAboard = false;
    }

    private void HandleBalloonFlight()
    {
        float groundY = 0f;
        if (cachedTerrain != null)
        {
            groundY = cachedTerrain.SampleHeight(transform.position) + cachedTerrain.transform.position.y;
        }
        float currentAlt = Mathf.Max(0f, transform.position.y - groundY);

        // [F] — Balandlikdan PARASHYUT BILAN SAKRASH (Skydive):
        if (Input.GetKeyDown(KeyCode.F))
        {
            if (PlayerParachuteSystem.Instance == null || (!PlayerParachuteSystem.Instance.hasParachutePacked && PlayerParachuteSystem.Instance.parachuteCount <= 0))
            {
                player.ShowNotification(Loc.T(
                    "<color=#FF4444>⚠️ <b>PARASHYUTINGIZ YO'Q!</b> Parashyut faqat Orol Oqsoqolining [B] do'konida sotiladi. Bo'shliqqa sakrab halok bo'lmang, [C] bilan pastga tushing!</color>",
                    "<color=#FF4444>⚠️ <b>NO PARACHUTE!</b> Sold only at the Elder's shop [B]. Don't jump without one—hold [C] to descend!</color>",
                    "<color=#FF4444>⚠️ <b>НЕТ ПАРАШЮТА!</b> Продаётся только в лавке [B]. Не прыгайте без него — снижайтесь клавишей [C]!</color>"
                ), 4.5f);
                return;
            }

            if (currentAlt < 5.0f)
            {
                player.ShowNotification(Loc.T(
                    "<color=yellow>⚠️ Hali yetarlicha baland emassiz. Sakrash uchun kamida 5 metr balandlik kerak.</color>",
                    "<color=yellow>⚠️ Not high enough yet. You need at least 5m altitude to skydive.</color>",
                    "<color=yellow>⚠️ Слишком низко! Для прыжка нужно минимум 5 м высоты.</color>"
                ), 2.5f);
                return;
            }

            SkydiveFromBalloon();
            return;
        }

        if (Input.GetKeyDown(KeyCode.E) || IslandMobileControls.ConsumeInteract())
        {
            IslandInteractionFocus.ConsumeThisFrame();
            if (currentAlt > 6.0f)
            {
                player.ShowNotification(Loc.T(
                    $"<color=#FFD700>⚠️ Hali balandasiz ({currentAlt:F0}m)! Xavfsiz chiqish uchun [C] bilan yerga qo'ning yoki parashyutingiz bo'lsa [F] bilan sakrang!</color>",
                    $"<color=#FFD700>⚠️ Still too high ({currentAlt:F0}m)! Descend with [C] to exit safely, or skydive with [F] if you have a parachute!</color>",
                    $"<color=#FFD700>⚠️ Слишком высоко ({currentAlt:F0} м)! Спуститесь [C] или прыгните с парашютом [F]!</color>"
                ), 3.5f);
            }
            else
            {
                ExitBalloon();
            }
            return;
        }

        float dt = Time.deltaTime;
        float h = Input.GetAxisRaw("Horizontal");
        float v = Input.GetAxisRaw("Vertical");
        bool firingBurner = Input.GetKey(KeyCode.Space);
        bool ventingAir = Input.GetKey(KeyCode.C) || Input.GetKey(KeyCode.LeftControl);
        if (IslandMobileControls.IsMobileUIActive)
        {
            Vector2 mobMove = IslandMobileControls.MoveInput;
            if (mobMove.sqrMagnitude > 0.01f)
            {
                h = mobMove.x;
                v = mobMove.y;
            }
            if (IslandMobileControls.IsJumpHeld) firingBurner = true;
            if (IslandMobileControls.IsCrouchHeld) ventingAir = true;
        }

        // ANIQ TUGMALI BOSHQARUV:
        // Faqat [Space] bosib turilganda tepaga ko'tariladi, [C]/[Ctrl] bosilganda tushadi, qo'yib yuborilganda joyida muallaq turadi!
        float targetVertVel = 0f;
        ApplySpeedLevelStats();
        if (firingBurner)
        {
            targetVertVel = climbSpeed;
            currentAirTemp = Mathf.MoveTowards(currentAirTemp, maxAirTemp, 45.0f * dt);
        }
        else if (ventingAir)
        {
            targetVertVel = -8.0f;
            currentAirTemp = Mathf.MoveTowards(currentAirTemp, ambientAirTemp, 45.0f * dt);
        }
        else
        {
            targetVertVel = 0f;
            currentAirTemp = Mathf.MoveTowards(currentAirTemp, neutralBuoyancyTemp, 35.0f * dt);
        }

        velocity.y = Mathf.Lerp(velocity.y, targetVertVel, dt * 5.0f);
        if (Mathf.Abs(velocity.y) < 0.05f && !firingBurner && !ventingAir)
        {
            velocity.y = 0f;
        }

        // Kamera qaragan gorizontal yo'nalishda + balandlik shamoli bilan uchish:
        Transform camTr = player.cameraTransform != null ? player.cameraTransform : player.transform;
        Vector3 fwd = camTr.forward; fwd.y = 0f; if (fwd.sqrMagnitude > 0.001f) fwd.Normalize();
        Vector3 right = camTr.right; right.y = 0f; if (right.sqrMagnitude > 0.001f) right.Normalize();

        float altWindFactor = Mathf.Clamp01(currentAlt / 12.0f); // Yerda turganda siljimaydi, havoga ko'tarilgach tez uchadi!
        bool turboActive = balloonSpeedLevel >= 3 && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
        float turboBonus = turboActive ? (balloonSpeedLevel >= 4 ? 20.0f : 14.0f) : 0f;
        float effHorizSpeed = horizontalSpeed + turboBonus;
        Vector3 targetHorizVel = (fwd * v + right * h).normalized * (effHorizSpeed * (0.25f + 0.75f * altWindFactor));
        velocity.x = Mathf.Lerp(velocity.x, targetHorizVel.x, dt * 2.2f);
        velocity.z = Mathf.Lerp(velocity.z, targetHorizVel.z, dt * 2.2f);

        Vector3 nextPos = transform.position + velocity * dt;

        // Suv qirg'oqlarigacha bemalol uchib boradi; faqat qirg'oqdan ancha naridagi Quyuq Tuman chegarasidan o'tib keta olmaydi:
        if (fogBoundaryNotifyCooldown > 0f) fogBoundaryNotifyCooldown -= dt;
        float maxFlightR = IslandRealismEnhancer.MAX_FLIGHT_BEFORE_FOG_RADIUS;
        float softSlowStartR = maxFlightR - 95f;
        float nextMetricDist = IslandRealismEnhancer.EvaluateIslandFogMetric(nextPos.x, nextPos.z);
        float nextGroundCheck = cachedTerrain != null ? (cachedTerrain.SampleHeight(nextPos) + cachedTerrain.transform.position.y) : -10f;

        if (nextGroundCheck < -0.5f && nextMetricDist > softSlowStartR && nextMetricDist > 0.01f)
        {
            Vector2 radialOut = IslandRealismEnhancer.EvaluateIslandFogOutwardNormal(nextPos.x, nextPos.z);
            float outSpeed = Vector2.Dot(new Vector2(velocity.x, velocity.z), radialOut);

            if (nextMetricDist >= maxFlightR)
            {
                float ang = Mathf.Atan2(nextPos.z, nextPos.x);
                float allowedWorldR = maxFlightR * IslandRealismEnhancer.EvaluateSquircleContourScale(ang);
                Vector2 flatDir = new Vector2(nextPos.x, nextPos.z).normalized;
                nextPos.x = flatDir.x * allowedWorldR;
                nextPos.z = flatDir.y * allowedWorldR;

                if (outSpeed > 0f)
                {
                    velocity.x -= radialOut.x * outSpeed;
                    velocity.z -= radialOut.y * outSpeed;
                }
                // Quyuq tuman ichidan esayotgan qarshi shamol sharni sekin orol tomonga qaytaradi:
                velocity.x -= radialOut.x * (6.5f * dt);
                velocity.z -= radialOut.y * (6.5f * dt);

                if (fogBoundaryNotifyCooldown <= 0f && player != null)
                {
                    fogBoundaryNotifyCooldown = 4.5f;
                    player.ShowNotification(Loc.T(
                        "<color=#B0BEC5>🌫️ <b>Daryo / okean narigi tomonidagi quyuq tuman va kuchli shamol!</b> Havo shari bu tumandan nariga o'ta olmaydi.</color>",
                        "<color=#B0BEC5>🌫️ <b>Dense fog & headwinds past the coast!</b> The balloon cannot fly beyond this mist.</color>",
                        "<color=#B0BEC5>🌫️ <b>Густой туман и встречный ветер за берегом!</b> Воздушный шар не может лететь дальше.</color>"
                    ), 3.2f);
                }
            }
            else if (outSpeed > 0f)
            {
                // Tumanga yaqinlashganda silliq sekinlashish:
                float damp = Mathf.Clamp01((nextMetricDist - softSlowStartR) / (maxFlightR - softSlowStartR));
                velocity.x -= radialOut.x * (outSpeed * damp * dt * 4.5f);
                velocity.z -= radialOut.y * (outSpeed * damp * dt * 4.5f);
            }
        }

        // Yer ustidan minimal va maksimal balandlik chegaralari:
        float nextGroundY = cachedTerrain != null ? (cachedTerrain.SampleHeight(nextPos) + cachedTerrain.transform.position.y) : 0f;
        float minAllowedY = Mathf.Max(nextGroundY + 0.12f, 0.45f);
        float maxAllowedY = nextGroundY + maxAltitudeAboveGround;

        if (nextPos.y < minAllowedY)
        {
            nextPos.y = minAllowedY;
            if (velocity.y < 0f) velocity.y = 0f;
            if (!firingBurner)
            {
                velocity.x *= 0.85f;
                velocity.z *= 0.85f;
            }
        }
        else if (nextPos.y > maxAllowedY)
        {
            nextPos.y = maxAllowedY;
            if (velocity.y > 0f) velocity.y = 0f;
        }

        transform.position = nextPos;

        // Tabiiy mayatnik chayqalishi va burilish egilishi:
        float sway = Mathf.Sin(Time.time * 1.4f) * 1.6f;
        float tiltZ = Mathf.Clamp(-Vector3.Dot(velocity, right) * 0.48f + sway, -9f, 9f);
        float tiltX = Mathf.Clamp(Vector3.Dot(velocity, fwd) * 0.48f, -9f, 9f);
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(tiltX, 0f, tiltZ), dt * 2.6f);

        // Haqiqiy olov gorelkasi VFX va ovozi ([Space] bosilganda kuchli alangalanadi!):
        float flameBoost = firingBurner ? 1.0f : 0.18f;
        if (flameVisual != null)
        {
            float flick = 0.88f + Mathf.PerlinNoise(Time.time * 16f, 0f) * 0.30f;
            Vector3 targetFlame = new Vector3(0.32f + flameBoost * 0.30f, (0.40f + flameBoost * 1.45f) * flick, 0.32f + flameBoost * 0.30f);
            flameVisual.localScale = Vector3.Lerp(flameVisual.localScale, targetFlame, dt * 11f);
        }
        if (vefectsBurnerFire != null)
        {
            float vScale = firingBurner ? 0.38f : 0.05f;
            vefectsBurnerFire.transform.localScale = Vector3.Lerp(vefectsBurnerFire.transform.localScale, Vector3.one * vScale, dt * 8f);
        }
        if (burnerLight != null)
        {
            burnerLight.intensity = Mathf.Lerp(burnerLight.intensity, firingBurner ? 8.5f : 2.0f, dt * 8f);
        }
        if (burnerAudio != null)
        {
            burnerAudio.volume = Mathf.Lerp(burnerAudio.volume, firingBurner ? 0.88f : 0.15f, dt * 6f);
            burnerAudio.pitch = Mathf.Lerp(burnerAudio.pitch, firingBurner ? 1.32f : 0.82f, dt * 5f);
        }
    }

    private void SetupBurnerAudio()
    {
        burnerAudio = gameObject.AddComponent<AudioSource>();
        burnerAudio.spatialBlend = 0.6f;
        burnerAudio.minDistance = 4f;
        burnerAudio.maxDistance = 30f;
        burnerAudio.loop = true;
        burnerAudio.volume = 0.12f;

        AudioClip fireClip = IslandAssetRegistry.Load<AudioClip>("Assets/Vefects/Free Fire VFX URP/Audio/SFX_FireMedium_L.wav");
        if (fireClip == null) fireClip = IslandAssetRegistry.Load<AudioClip>("Assets/Vefects/Free Fire VFX URP/Audio/SFX_FireSmall_L.wav");
        if (fireClip != null)
        {
            burnerAudio.clip = fireClip;
            burnerAudio.Play();
        }
    }

    private void BuildVisualHotAirBalloon()
    {
        // 0. Agar foydalanuvchi tashqi haqiqiy 3D Havo Shari modelini yuklagan bo'lsa, avtomatik o'shani ishlatamiz:
        GameObject loadedModel = customBalloonPrefab;
        if (loadedModel == null)
        {
            string[] candidatePaths = new string[]
            {
                "Assets/UNDERPOLY - Free Hot-Air Balloons/Models/Prefabs/V1_HotAirBalloon_1.prefab",
                "Assets/UNDERPOLY - Free Hot-Air Balloons/Models/Prefabs/V1_HotAirBalloon_0.prefab",
                "Assets/UNDERPOLY - Free Hot-Air Balloons/Models/Prefabs/V1_HotAirBalloon_2.prefab"
            };
            for (int i = 0; i < candidatePaths.Length; i++)
            {
                loadedModel = IslandAssetRegistry.Load<GameObject>(candidatePaths[i]);
                if (loadedModel != null) break;
            }
        }

        if (loadedModel != null)
        {
            GameObject visual = Instantiate(loadedModel, transform);
            visual.name = "Real_3D_HotAirBalloon_Model";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;

            // Model balandligini ixcham va qulay ~12.6 metrga moslash (savat devori bel sathida bo'lib, pastki manzara 100% ochiq ko'rinadi!):
            Renderer[] rends = visual.GetComponentsInChildren<Renderer>(true);
            if (rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                if (b.size.y > 0.01f)
                {
                    float scaleFactor = 12.6f / b.size.y;
                    visual.transform.localScale *= scaleFactor;
                    // Qayta chegarani hisoblab pastki nuqtasini savat poliga keltirish:
                    b = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                    visual.transform.position += new Vector3(0f, transform.position.y - b.min.y, 0f);
                }

                IslandUiShared.FixMaterialsToURP(visual);
            }

            // Prefab ichidagi osilib turgan "Burners" (gorelka/spirallar) qismini topib ro'yxatga olamiz —
            // o'yinchi savatga chiqqanda kamera ichiga tushib pastki ko'rinishni aslo to'sib qo'ymaydi!
            hiddenWhileRidingObjs.Clear();
            Transform[] allChildren = visual.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allChildren.Length; i++)
            {
                Transform ch = allChildren[i];
                if (ch == null || ch == visual.transform) continue;
                string n = ch.name.ToLowerInvariant();
                if (n.Contains("burner") || n.Contains("coil") || n.Contains("flame") || n.Contains("nozzle"))
                {
                    hiddenWhileRidingObjs.Add(ch.gameObject);
                }
            }

            // Ichki gorelka olovi va nuri (uchish paytida ko'rinishni to'smasligi uchun olov obyekti ham ro'yxatga qo'shiladi):
            GameObject lightHolder = new GameObject("Burner_Light");
            lightHolder.transform.SetParent(transform, false);
            lightHolder.transform.localPosition = new Vector3(0f, 4.15f, 0f);
            burnerLight = lightHolder.AddComponent<Light>();
            burnerLight.type = LightType.Point;
            burnerLight.color = new Color(1.0f, 0.56f, 0.15f);
            burnerLight.range = 14.0f;
            burnerLight.intensity = 1.6f;
            burnerLight.shadows = LightShadows.None;

            GameObject firePrefab = IslandAssetRegistry.Load<GameObject>("Assets/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Small_Smoke.prefab")
                                 ?? IslandAssetRegistry.Load<GameObject>("Assets/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Medium.prefab");
            if (firePrefab != null)
            {
                vefectsBurnerFire = Instantiate(firePrefab, lightHolder.transform);
                vefectsBurnerFire.name = "Balloon_Burner_RealFire_VFX";
                vefectsBurnerFire.transform.localPosition = Vector3.zero;
                vefectsBurnerFire.transform.localScale = Vector3.one * 0.06f;
                hiddenWhileRidingObjs.Add(vefectsBurnerFire);
            }
            SetOverheadBurnerVisible(!isPlayerInside);
            return;
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) urpLit = Shader.Find("Standard");

        Material wickerMat = new Material(urpLit) { color = new Color(0.46f, 0.28f, 0.13f), enableInstancing = true };
        wickerMat.SetFloat("_Smoothness", 0.12f);

        Material ropeMat = new Material(urpLit) { color = new Color(0.68f, 0.58f, 0.40f), enableInstancing = true };
        Material metalMat = new Material(urpLit) { color = new Color(0.25f, 0.25f, 0.28f), enableInstancing = true };
        metalMat.SetFloat("_Metallic", 0.85f);

        Material redStripeMat = new Material(urpLit) { color = new Color(0.84f, 0.16f, 0.12f), enableInstancing = true };
        Material goldStripeMat = new Material(urpLit) { color = new Color(0.95f, 0.72f, 0.14f), enableInstancing = true };
        Material creamStripeMat = new Material(urpLit) { color = new Color(0.94f, 0.90f, 0.80f), enableInstancing = true };

        // 1. Ixcham va past hoshiyali qulay savat (1.95m x 1.95m, devor balandligi 0.72m — pastki orol bemalol ko'rinadi!):
        CreatePart("Basket_Floor", PrimitiveType.Cube, new Vector3(0f, 0.10f, 0f), Vector3.zero, new Vector3(1.95f, 0.18f, 1.95f), wickerMat, true);
        CreatePart("Basket_Wall_N", PrimitiveType.Cube, new Vector3(0f, 0.48f, 0.92f), Vector3.zero, new Vector3(1.95f, 0.62f, 0.10f), wickerMat, false);
        CreatePart("Basket_Wall_S", PrimitiveType.Cube, new Vector3(0f, 0.48f, -0.92f), Vector3.zero, new Vector3(1.95f, 0.62f, 0.10f), wickerMat, false);
        CreatePart("Basket_Wall_E", PrimitiveType.Cube, new Vector3(0.92f, 0.48f, 0f), Vector3.zero, new Vector3(0.10f, 0.62f, 1.95f), wickerMat, false);
        CreatePart("Basket_Wall_W", PrimitiveType.Cube, new Vector3(-0.92f, 0.48f, 0f), Vector3.zero, new Vector3(0.10f, 0.62f, 1.95f), wickerMat, false);

        // 2. 4 ta burchak arqoni:
        Vector3[] corners = new Vector3[]
        {
            new Vector3(0.88f, 0f, 0.88f),
            new Vector3(-0.88f, 0f, 0.88f),
            new Vector3(0.88f, 0f, -0.88f),
            new Vector3(-0.88f, 0f, -0.88f)
        };
        for (int i = 0; i < corners.Length; i++)
        {
            Vector3 c = corners[i];
            CreatePart($"Balloon_Rope_{i}", PrimitiveType.Cylinder,
                new Vector3(c.x * 1.08f, 2.55f, c.z * 1.08f),
                new Vector3(c.z * 5f, 0f, -c.x * 5f),
                new Vector3(0.05f, 1.85f, 0.05f), ropeMat, false);
        }

        // 3. Olov gorelkasi:
        GameObject burnerRing = CreatePart("Burner_Ring", PrimitiveType.Cylinder, new Vector3(0f, 3.65f, 0f), Vector3.zero, new Vector3(0.58f, 0.12f, 0.58f), metalMat, false);

        Material flameMat = new Material(urpLit);
        flameMat.color = new Color(1.0f, 0.52f, 0.08f);
        flameMat.EnableKeyword("_EMISSION");
        flameMat.SetColor("_EmissionColor", new Color(1.0f, 0.45f, 0.05f) * 3.8f);

        GameObject flameObj = CreatePart("Burner_Flame", PrimitiveType.Capsule, new Vector3(0f, 3.95f, 0f), Vector3.zero, new Vector3(0.28f, 0.45f, 0.28f), flameMat, false);
        flameVisual = flameObj.transform;

        hiddenWhileRidingObjs.Clear();
        hiddenWhileRidingObjs.Add(burnerRing);
        hiddenWhileRidingObjs.Add(flameObj);

        GameObject fallbackLightObj = new GameObject("Burner_Light");
        fallbackLightObj.transform.SetParent(transform, false);
        fallbackLightObj.transform.localPosition = new Vector3(0f, 4.15f, 0f);
        burnerLight = fallbackLightObj.AddComponent<Light>();
        burnerLight.type = LightType.Point;
        burnerLight.color = new Color(1.0f, 0.56f, 0.15f);
        burnerLight.range = 14.0f;
        burnerLight.intensity = 1.8f;
        burnerLight.shadows = LightShadows.None;
        SetOverheadBurnerVisible(!isPlayerInside);

        // 4. Ixcham Havo Shari gumbazi:
        CreatePart("Balloon_Core", PrimitiveType.Sphere, new Vector3(0f, 8.2f, 0f), Vector3.zero, new Vector3(6.8f, 8.0f, 6.8f), creamStripeMat, false);
        CreatePart("Balloon_Throat", PrimitiveType.Cylinder, new Vector3(0f, 4.55f, 0f), Vector3.zero, new Vector3(2.4f, 0.85f, 2.4f), goldStripeMat, false);

        for (int i = 0; i < 8; i++)
        {
            float ang = i * 45f;
            float rad = ang * Mathf.Deg2Rad;
            Material stripeMat = (i % 2 == 0) ? redStripeMat : goldStripeMat;
            CreatePart($"Balloon_Stripe_{i}", PrimitiveType.Sphere,
                new Vector3(Mathf.Cos(rad) * 1.05f, 8.25f, Mathf.Sin(rad) * 1.05f),
                new Vector3(0f, -ang, 0f),
                new Vector3(5.1f, 7.9f, 2.0f), stripeMat, false);
        }
    }

    private void SetOverheadBurnerVisible(bool visible)
    {
        for (int i = 0; i < hiddenWhileRidingObjs.Count; i++)
        {
            GameObject go = hiddenWhileRidingObjs[i];
            if (go != null && go.activeSelf != visible)
            {
                go.SetActive(visible);
            }
        }
    }

    private GameObject CreatePart(string partName, PrimitiveType type, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat, bool keepCollider)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = partName;
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.Euler(localEuler);
        go.transform.localScale = localScale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        if (!keepCollider)
        {
            Collider c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
        }
        return go;
    }

    void OnGUI()
    {
        if (!isPlayerInside || IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen) return;

        if (flightHudStyle == null)
        {
            flightHudStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                richText = true,
                padding = new RectOffset(14, 14, 6, 6)
            };
            flightHudStyle.normal.textColor = new Color(1f, 0.95f, 0.72f);
        }

        float groundY = cachedTerrain != null ? (cachedTerrain.SampleHeight(transform.position) + cachedTerrain.transform.position.y) : 0f;
        float alt = Mathf.Max(0f, transform.position.y - groundY);

        string vSign = velocity.y >= 0f ? "+" : "";
        bool turboNow = balloonSpeedLevel >= 3 && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
        float liveSpd = horizontalSpeed + (turboNow ? (balloonSpeedLevel >= 4 ? 20f : 14f) : 0f);
        string turboHint = balloonSpeedLevel >= 3 ? "  •  [Shift] Turbo" : "";
        string hudText = Loc.T(
            $"🎈 <b>HAVO SHARI Lv.{balloonSpeedLevel} ({liveSpd:F0} m/s)</b>  |  🌡️ <b>{currentAirTemp:F0}°C</b>  |  📏 <b>{alt:F0}m</b> ({vSign}{velocity.y:F1} m/s)  |  [Space] Olov  •  [C] Tushish  •  [WASD] Uchish{turboHint}  •  <b>[F] Parashyut</b>  •  [E] Qo'nish",
            $"🎈 <b>BALLOON Lv.{balloonSpeedLevel} ({liveSpd:F0} m/s)</b>  |  🌡️ <b>{currentAirTemp:F0}°C</b>  |  📏 <b>{alt:F0}m</b> ({vSign}{velocity.y:F1} m/s)  |  [Space] Burner  •  [C] Descend  •  [WASD] Fly{turboHint}  •  <b>[F] Parachute</b>  •  [E] Land",
            $"🎈 <b>ШАР Lv.{balloonSpeedLevel} ({liveSpd:F0} м/с)</b>  |  🌡️ <b>{currentAirTemp:F0}°C</b>  |  📏 <b>{alt:F0}м</b> ({vSign}{velocity.y:F1} м/с)  |  [Space] Огонь  •  [C] Вниз  •  [WASD] Полёт{turboHint}  •  <b>[F] Парашют</b>  •  [E] Сесть");

        float maxW = Mathf.Max(320f, Screen.width - 24f);
        Vector2 calc = flightHudStyle.CalcSize(new GUIContent(hudText));
        bool needWrap = (calc.x + 28f) > maxW;
        flightHudStyle.wordWrap = needWrap;
        float w = needWrap ? maxW : Mathf.Max(760f, calc.x + 28f);
        float h = needWrap ? 58f : 40f;
        GUI.Box(new Rect((Screen.width - w) * 0.5f, 16f, w, h), hudText, flightHudStyle);
    }
}
