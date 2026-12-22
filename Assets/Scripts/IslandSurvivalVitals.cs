using UnityEngine;

/// <summary>
/// Orol Hayotiy Ko'rsatkichlari, Ovqat Pishirish va Qonli Tun Tizimi:
/// - Ochlik (Hunger) va Chanqoqlik (Thirst) — faqat orolda sekin kamayadi.
/// - Yonayotgan gulxan yonida [R] bilan tutilgan baliqni pishirish -> Qovurilgan Baliq!
/// - [V] tugmasi bilan Qovurilgan Baliqni yeyish (+45 Ochlik, +25 Jon).
/// - Daryo yoki suv yaqinida [E] bilan toza suv ichish (+50 Chanqoqlik).
/// - Jon 35 dan tushganda haqiqiy yurak urishi tovushi (Heartbeat.wav) + qizil puls.
/// - Har 3-tunda "QONLI TUN" (Blood Moon): qip-qizil osmon, kuchliroq maxluqlar va tonggacha omon qolganga katta mukofot!
/// </summary>
public class IslandSurvivalVitals : MonoBehaviour
{
    public static IslandSurvivalVitals Instance { get; private set; }
    public static bool IsBloodMoonActive => Instance != null && Instance.isBloodMoon;

    [Header("Hayotiy Ko'rsatkichlar")]
    public float hunger = 100f;
    public float thirst = 100f;
    public int cookedFishCount = 0; // Kema halokatida cho'ntak bo'sh bo'ladi
    public int cookedMeatCount = 0; // Gulxanda qovurilgan kiyik/to'ng'iz go'shti
    public int nightCount = 0;
    public bool isBloodMoon = false;

    private FirstPersonPlayerController player;
    private AudioSource vitalsAudio;
    private AudioSource heartbeatSource;
    private AudioSource heartbeatFastSource;
    private AudioClip cookClip;
    private AudioClip eatClip;
    private AudioClip drinkClip;
    private AudioClip heartbeatClip;
    private AudioClip heartbeatFastClip;
    private AudioClip thunderClip;
    private float combatAdrenaline = 0f;

    private float starveTickTimer = 0f;
    private bool wasNight = false;

    private Texture2D barBgTex;
    private Texture2D hungerFillTex;
    private Texture2D thirstFillTex;
    private Texture2D redVignetteTex;
    private GUIStyle labelStyle;
    private GUIStyle bloodBannerStyle;

    // 0%–100% va HUD raqamlari uchun oldindan keshlangan satrlar (OnGUI da 0 B GC):
    private static readonly string[] PercentStrings = BuildPercentStrings();
    private int cachedHudHp = int.MinValue;
    private string cachedHudHpStr = "0";
    private int cachedHudBagUsed = -1;
    private int cachedHudBagCap = -1;
    private string cachedHudBagStr = "0/0";
    private int cachedDogStripLang = -1;
    private bool cachedDogStripMobile = false;
    private string cachedDogStripStr = "";

    private static string[] BuildPercentStrings()
    {
        string[] arr = new string[101];
        for (int i = 0; i <= 100; i++)
        {
            arr[i] = i.ToString() + "%";
        }
        return arr;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandSurvivalVitals");
        obj.AddComponent<IslandSurvivalVitals>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        vitalsAudio = gameObject.AddComponent<AudioSource>();
        vitalsAudio.spatialBlend = 0f;
        vitalsAudio.volume = 1.0f;

        heartbeatSource = gameObject.AddComponent<AudioSource>();
        heartbeatSource.spatialBlend = 0f;
        heartbeatSource.loop = true;
        heartbeatSource.volume = 0f;

        heartbeatFastSource = gameObject.AddComponent<AudioSource>();
        heartbeatFastSource.spatialBlend = 0f;
        heartbeatFastSource.loop = true;
        heartbeatFastSource.volume = 0f;

        cookClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_CookSizzle.wav")
                ?? IslandAssetRegistry.Load<AudioClip>("Assets/Vefects/Free Fire VFX URP/Audio/SFX_FireSmall_L.wav");
        eatClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_EatFish.ogg")
               ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Pickup.ogg");
        drinkClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_DrinkWater.wav")
                 ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Water_1.wav");
        heartbeatClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Heartbeat.wav");
        heartbeatFastClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_HeartbeatFast.wav") ?? heartbeatClip;
        thunderClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Thunder.ogg")
                   ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/ThunderRumble.wav");

        if (heartbeatClip != null) heartbeatSource.clip = heartbeatClip;
        if (heartbeatFastClip != null) heartbeatFastSource.clip = heartbeatFastClip;
    }

    void Update()
    {
        if (IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen)
        {
            if (heartbeatSource != null && heartbeatSource.isPlaying) heartbeatSource.Pause();
            if (heartbeatFastSource != null && heartbeatFastSource.isPlaying) heartbeatFastSource.Pause();
            return;
        }

        if (player == null)
        {
            player = FirstPersonPlayerController.Instance;
            if (player == null) player = FindAnyObjectByType<FirstPersonPlayerController>();
            return;
        }

        if (player.isOnShipDeck || player.isIntroCutsceneActive || IslandDreamArenaSystem.IsDreamActive)
        {
            combatAdrenaline = 0f;
            if (heartbeatSource != null && heartbeatSource.isPlaying) heartbeatSource.Stop();
            if (heartbeatFastSource != null && heartbeatFastSource.isPlaying) heartbeatFastSource.Stop();
            return;
        }

        float dt = Time.deltaTime;

        // 1. Ochlik va Chanqoqlikning sekin va tabiiy kamayishi (~20 daqiqa davom etadi):
        hunger = Mathf.Max(0f, hunger - 0.075f * dt);
        thirst = Mathf.Max(0f, thirst - 0.095f * dt);

        if (hunger <= 0.1f || thirst <= 0.1f)
        {
            starveTickTimer += dt;
            if (starveTickTimer >= 4.0f)
            {
                starveTickTimer = 0f;
                player.playerHealth = Mathf.Max(1, player.playerHealth - 2);
                string warn = (hunger <= 0.1f)
                    ? Loc.T(
                        "<color=#FF7744>🍖 Qorningiz juda och! Gulxanda baliq qovurib [V] bilan yeng!</color>",
                        "<color=#FF7744>🍖 You are starving! Cook fish at a campfire and eat with [V]!</color>",
                        "<color=#FF7744>🍖 Вы умираете от голода! Пожарьте рыбу на костре и съешьте [V]!</color>"
                    )
                    : Loc.T(
                        "<color=#66CCFF>💧 Juda chanqadingiz! Daryo yoki suv bo'yida [F] bilan suv iching!</color>",
                        "<color=#66CCFF>💧 Very thirsty! Drink water near a river or shore with [F]!</color>",
                        "<color=#66CCFF>💧 Сильная жажда! Попейте у реки или берега клавишей [F]!</color>"
                    );
                player.ShowNotification(warn, 3.0f);
            }
        }
        else if (hunger > 70f && thirst > 70f && player.playerHealth < player.maxPlayerHealth)
        {
            // To'q va chanqog'i qongan o'yinchining joni asta tiklanadi:
            starveTickTimer += dt;
            if (starveTickTimer >= 3.0f)
            {
                starveTickTimer = 0f;
                player.playerHealth = Mathf.Min(player.maxPlayerHealth, player.playerHealth + 1);
            }
        }

        // 2. [V] — Qovurilgan baliqni yeyish:
        if (!IslandBackpackUI.IsBackpackOpen && Input.GetKeyDown(KeyCode.V))
        {
            EatCookedFish();
        }

        // 3. Yonayotgan Gulxan yonida [R] bilan xom baliqni qovurish:
        CheckCampfireCooking();

        // 4. Daryo / Sayoz suvda [E] bilan toza suv ichish:
        CheckWaterDrinking();

        // 5. Jon kamayganda (<= 35 HP) haqiqiy yurak urishi tovushi:
        UpdateHeartbeatAudio(dt);

        // 6. QONLI TUN (Blood Moon) — Har 3-tunda!
        UpdateBloodMoonCycle();
    }

    private void EatCookedFish()
    {
        if (cookedMeatCount > 0)
        {
            cookedMeatCount--;
            hunger = Mathf.Min(100f, hunger + 60f);
            player.playerHealth = Mathf.Min(player.maxPlayerHealth, player.playerHealth + 32);
            PlayEatAudio();
            player.ShowNotification(
                Loc.T($"<color=#7CFC00>🥩 Mazali qovurilgan go'sht yedingiz! (+60 Ochlik, +32 Jon | Qoldi: {cookedMeatCount})</color>",
                      $"<color=#7CFC00>🥩 Ate delicious grilled meat! (+60 Hunger, +32 HP | Left: {cookedMeatCount})</color>",
                      $"<color=#7CFC00>🥩 Вы съели жареное мясо! (+60 Сытости, +32 Здоровья | Осталось: {cookedMeatCount})</color>"), 3.2f);
            HermitCompanionDog.Instance?.NotifyPlayerAteMeatNearDog(player.transform.position);
            return;
        }
        if (cookedFishCount <= 0)
        {
            player.ShowNotification(
                Loc.T("<color=#FF8844>🍗 Qovurilgan baliq yoki go'sht yo'q! Ovlang va gulxan yonida [E] bilan pishiring!</color>",
                      "<color=#FF8844>🍗 No cooked fish or meat! Hunt and grill at a campfire with [E]!</color>",
                      "<color=#FF8844>🍗 Нет жареной рыбы или мяса! Поохотьтесь и пожарьте у костра [E]!</color>"), 3.0f);
            return;
        }
        cookedFishCount--;
        hunger = Mathf.Min(100f, hunger + 48f);
        player.playerHealth = Mathf.Min(player.maxPlayerHealth, player.playerHealth + 25);
        PlayEatAudio();
        player.ShowNotification(
            Loc.T($"<color=#7CFC00>🍗 Mazali qovurilgan baliq yedingiz! (+48 Ochlik, +25 Jon | Qoldi: {cookedFishCount})</color>",
                  $"<color=#7CFC00>🍗 Ate delicious grilled fish! (+48 Hunger, +25 HP | Left: {cookedFishCount})</color>",
                  $"<color=#7CFC00>🍗 Вы съели жареную рыбу! (+48 Сытости, +25 Здоровья | Осталось: {cookedFishCount})</color>"), 3.2f);
    }

    public bool EatCookedFishFromUI()
    {
        if (cookedFishCount <= 0 || player == null) return false;
        cookedFishCount--;
        hunger = Mathf.Min(100f, hunger + 48f);
        player.playerHealth = Mathf.Min(player.maxPlayerHealth, player.playerHealth + 25);
        PlayEatAudio();
        player.ShowNotification(
            Loc.T($"<color=#7CFC00>🍗 Qovurilgan baliq yedingiz! (+48 Ochlik, +25 Jon | Qoldi: {cookedFishCount})</color>",
                  $"<color=#7CFC00>🍗 Ate grilled fish! (+48 Hunger, +25 HP | Left: {cookedFishCount})</color>",
                  $"<color=#7CFC00>🍗 Вы съели жареную рыбу! (+48 Сытости, +25 Здоровья | Осталось: {cookedFishCount})</color>"), 3.0f);
        return true;
    }

    public bool EatCookedMeatFromUI()
    {
        if (cookedMeatCount <= 0 || player == null) return false;
        cookedMeatCount--;
        hunger = Mathf.Min(100f, hunger + 60f);
        player.playerHealth = Mathf.Min(player.maxPlayerHealth, player.playerHealth + 32);
        PlayEatAudio();
        player.ShowNotification(
            Loc.T($"<color=#7CFC00>🥩 Qovurilgan go'sht yedingiz! (+60 Ochlik, +32 Jon | Qoldi: {cookedMeatCount})</color>",
                  $"<color=#7CFC00>🥩 Ate grilled meat! (+60 Hunger, +32 HP | Left: {cookedMeatCount})</color>",
                  $"<color=#7CFC00>🥩 Вы съели жареное мясо! (+60 Сытости, +32 Здоровья | Осталось: {cookedMeatCount})</color>"), 3.0f);
        HermitCompanionDog.Instance?.NotifyPlayerAteMeatNearDog(player.transform.position);
        return true;
    }

    private void PlayEatAudio()
    {
        if (vitalsAudio != null)
        {
            if (eatClip == null)
            {
                eatClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_EatFish.ogg")
                       ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Pickup.ogg");
            }
            if (eatClip != null)
            {
                vitalsAudio.pitch = Random.Range(0.94f, 1.06f);
                vitalsAudio.PlayOneShot(eatClip, 1.0f * IslandDemoMenuManager.SfxVolume);
            }
        }
        else if (player != null)
        {
            player.GetComponent<PlayerSoundSystem>()?.PlayEatFish();
        }
    }

    private void CheckCampfireCooking()
    {
        if (!Input.GetKeyDown(KeyCode.R)) return;
        if (IslandBaseBuildingSystem.IsBuildMode || IslandBackpackUI.IsBackpackOpen || IslandCargoStorage.IsAnyStorageOpen) return;

        Campfire nearFire = null;
        float bestD = 3.8f;
        for (int i = 0; i < Campfire.AllCampfires.Count; i++)
        {
            Campfire cf = Campfire.AllCampfires[i];
            if (cf == null) continue;
            float d = Vector3.Distance(player.transform.position, cf.transform.position);
            if (d < bestD && (cf.isLit || cf.HasReadyFood))
            {
                bestD = d;
                nearFire = cf;
            }
        }

        if (nearFire == null) return;

        if (nearFire.HasReadyFood)
        {
            nearFire.TryCollectReadyFoodToBag(player);
        }
        else if (nearFire.isLit && (player.rawMeatCount > 0 || player.fishCount > 0))
        {
            nearFire.TryPlaceRawFoodFromPlayer(player);
        }
    }

    private void CheckWaterDrinking()
    {
        bool nearFreshWater = IslandWaterBucketSystem.IsAtWaterShoreline(player.transform.position);

        if (nearFreshWater)
        {
            if (thirst < 100f)
            {
                player.SetInteractionPrompt(
                    Loc.T("💧 [F] Qirg'oqdan Muzdek Suv Ichish (Chanqoqlikni qondirish)",
                          "💧 [F] Drink Cool Water at Shoreline (Restore Thirst)",
                          "💧 [F] Попить прохладной воды у берега (Утолить жажду)"), 0.2f);
                if (Input.GetKeyDown(KeyCode.F))
                {
                    thirst = Mathf.Min(100f, thirst + 55f);
                    if (vitalsAudio != null && drinkClip != null)
                    {
                        vitalsAudio.pitch = 1.05f;
                        vitalsAudio.PlayOneShot(drinkClip, 0.85f * IslandDemoMenuManager.SfxVolume);
                    }
                    player.ShowNotification(
                        Loc.T("<color=#55DDFF>💧 Qirg'oqdan toza suv ichdingiz! (+55 Chanqoqlik)</color>",
                              "<color=#55DDFF>💧 Drank cool fresh water at the shore! (+55 Thirst)</color>",
                              "<color=#55DDFF>💧 Вы напились прохладной воды у берега! (+55 Жажды)</color>"), 3.0f);
                }
            }
        }
    }

    public static void NotifyCombatEvent(float boost = 0.85f)
    {
        if (Instance == null) return;
        Instance.combatAdrenaline = Mathf.Max(Instance.combatAdrenaline, Mathf.Clamp01(boost));
    }

    private void UpdateHeartbeatAudio(float dt)
    {
        float threat = 0f;
        Vector3 pPos = player.transform.position;
        bool insideSafeShelter =
            (IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.IsPlayerInsideHouse(pPos)) ||
            (IslandBaseBuildingSystem.Instance != null && IslandBaseBuildingSystem.Instance.IsPointInsidePlayerHouse(pPos, 0.1f));

        if (!insideSafeShelter)
        {
            for (int i = 0; i < IslandMonsterAI.AllActiveMonsters.Count; i++)
            {
                IslandMonsterAI m = IslandMonsterAI.AllActiveMonsters[i];
                if (m == null || !m.IsActiveAndVisible || m.currentState == IslandMonsterAI.MonsterState.Dead) continue;

                float dist = Vector3.Distance(pPos, m.transform.position);
                if ((m.currentState == IslandMonsterAI.MonsterState.Attack ||
                     m.currentState == IslandMonsterAI.MonsterState.HeadlessFrenzy) && dist <= 7.5f)
                {
                    threat = Mathf.Max(threat, Mathf.Lerp(1.0f, 0.65f, Mathf.InverseLerp(2.2f, 7.5f, dist)));
                }
                else if (m.currentState == IslandMonsterAI.MonsterState.Chase && dist <= 5.5f)
                {
                    threat = Mathf.Max(threat, Mathf.Lerp(0.92f, 0.55f, Mathf.InverseLerp(2.0f, 5.5f, dist)));
                }
            }
        }
        else
        {
            combatAdrenaline = Mathf.MoveTowards(combatAdrenaline, 0f, dt * 0.65f);
        }

        if (threat > combatAdrenaline)
        {
            combatAdrenaline = Mathf.MoveTowards(combatAdrenaline, threat, dt * 3.8f);
        }
        else
        {
            combatAdrenaline = Mathf.MoveTowards(combatAdrenaline, 0f, dt * 0.32f);
        }

        // Yurak urishi FAQAT zombilar bilan jang ketayotganda tez uradi (past jonda yoki tinch holatda urmaydi):
        float fastTarget = 0f;
        float targetPitch = 1.08f;
        if (!insideSafeShelter && combatAdrenaline >= 0.22f)
        {
            float intensity = Mathf.InverseLerp(0.22f, 1.0f, combatAdrenaline);
            fastTarget = Mathf.Lerp(0.36f, 0.88f, intensity) * IslandDemoMenuManager.SfxVolume;
            targetPitch = Mathf.Lerp(1.06f, 1.24f, intensity);
        }

        UpdateHeartbeatChannel(heartbeatSource, 0f, 1.0f, dt);
        UpdateHeartbeatChannel(heartbeatFastSource, fastTarget, targetPitch, dt);
    }

    private void UpdateHeartbeatChannel(AudioSource src, float targetVol, float targetPitch, float dt)
    {
        if (src == null || src.clip == null) return;
        if (targetVol > 0.005f)
        {
            if (!src.isPlaying) src.Play();
            src.volume = Mathf.Lerp(src.volume, targetVol, dt * 4.5f);
            src.pitch = Mathf.Lerp(src.pitch, targetPitch, dt * 4.0f);
        }
        else if (src.isPlaying)
        {
            src.volume = Mathf.Lerp(src.volume, 0f, dt * 4.0f);
            if (src.volume < 0.015f)
            {
                src.volume = 0f;
                src.Stop();
            }
        }
    }

    private void UpdateBloodMoonCycle()
    {
        bool isNight = (DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight);

        if (isNight && !wasNight)
        {
            nightCount++;
            // Har 3-tunda (3, 6, 9...) QONLI TUN (Blood Moon) hodisasi!
            if (nightCount % 3 == 0)
            {
                isBloodMoon = true;
                RenderSettings.fog = true;
                RenderSettings.fogColor = new Color(0.28f, 0.03f, 0.03f);
                RenderSettings.ambientLight = new Color(0.32f, 0.06f, 0.06f);
                if (vitalsAudio != null && thunderClip != null) vitalsAudio.PlayOneShot(thunderClip, 1.0f * IslandDemoMenuManager.SfxVolume);
                player.ShowNotification(
                    Loc.T("<color=#FF2222>🔴 <b>QONLI TUN BOSHLANDI!</b> Maxluqlar g'azabga keldi! Gulxan va tuzoqlaringiz yonida tonggacha omon qoling!</color>",
                          "<color=#FF2222>🔴 <b>BLOOD MOON BEGUN!</b> Monsters are enraged! Survive by your campfire and traps until dawn!</color>",
                          "<color=#FF2222>🔴 <b>КРОВАВАЯ ЛУНА НАЧАЛАСЬ!</b> Монстры в ярости! Держитесь у костра и ловушек до рассвета!</color>"),
                    7.5f);
            }
        }
        else if (!isNight && wasNight && isBloodMoon)
        {
            isBloodMoon = false;
            player.woodCount += 10;
            player.healingHerbs += 3;
            player.axeBonusDamage += 25;
            player.ShowNotification(
                Loc.T("<color=#FFD700>🏆 <b>QONLI TUNDAN OMON QOLDINGIZ!</b> Mukofot: +25 Qurol Kuchi, +10 Yog'och, +3 Malham!</color>",
                      "<color=#FFD700>🏆 <b>YOU SURVIVED THE BLOOD MOON!</b> Reward: +25 Weapon Power, +10 Wood, +3 Herbs!</color>",
                      "<color=#FFD700>🏆 <b>ВЫ ПЕРЕЖИЛИ КРОВАВУЮ ЛУНУ!</b> Награда: +25 Урона, +10 Дерева, +3 Лекарства!</color>"),
                6.5f);
        }

        if (isBloodMoon && isNight)
        {
            RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, new Color(0.26f, 0.03f, 0.03f), Time.deltaTime * 2f);
        }

        wasNight = isNight;
    }

    private Texture2D hudPanelTex;
    private Texture2D hudBorderTex;
    private Texture2D hudHintBgTex;
    private GUIStyle vitalsNameStyle;
    private GUIStyle vitalsValStyle;
    private GUIStyle hintStripStyle;

    private static Texture2D MakeTex(Color c) => IslandUiShared.MakeTex(c);

    private void EnsureStyles()
    {
        if (labelStyle != null && hudPanelTex != null) return;
        barBgTex = MakeTex(new Color(0.04f, 0.05f, 0.07f, 0.90f));
        hungerFillTex = MakeTex(new Color(0.83f, 0.54f, 0.16f, 0.96f));
        thirstFillTex = MakeTex(new Color(0.20f, 0.57f, 0.72f, 0.96f));
        redVignetteTex = MakeTex(new Color(0.75f, 0.02f, 0.02f, 1f));
        hudPanelTex = MakeTex(new Color(0.05f, 0.06f, 0.08f, 0.78f));
        hudBorderTex = MakeTex(new Color(0.68f, 0.53f, 0.30f, 0.50f));
        hudHintBgTex = MakeTex(new Color(0.05f, 0.06f, 0.08f, 0.60f));

        labelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        labelStyle.normal.textColor = new Color(0.78f, 0.24f, 0.22f, 1f);

        vitalsNameStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        vitalsNameStyle.normal.textColor = new Color(0.86f, 0.85f, 0.82f);

        vitalsValStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleRight
        };
        vitalsValStyle.normal.textColor = new Color(0.95f, 0.93f, 0.88f);

        hintStripStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        hintStripStyle.normal.textColor = new Color(0.86f, 0.84f, 0.78f, 0.88f);

        bloodBannerStyle = new GUIStyle(GUI.skin.box)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        bloodBannerStyle.normal.textColor = new Color(1f, 0.35f, 0.30f);
    }

    private void DrawVitalBar(float x, float y, float w, string title, float ratio, Color fillColor, string valStr)
    {
        ratio = Mathf.Clamp01(ratio);
        GUI.Label(new Rect(x, y - 1f, 68f, 15f), title, vitalsNameStyle);
        GUI.Label(new Rect(x + w - 46f, y - 1f, 46f, 15f), valStr, vitalsValStyle);

        Rect track = new Rect(x + 68f, y + 3f, w - 116f, 8f);
        GUI.DrawTexture(track, barBgTex);
        if (ratio > 0.01f)
        {
            Color p = GUI.color;
            GUI.color = fillColor;
            GUI.DrawTexture(new Rect(track.x + 1f, track.y + 1f, Mathf.Max(2f, (track.width - 2f) * ratio), track.height - 2f), Texture2D.whiteTexture);
            GUI.color = p;
        }
    }

    void OnGUI()
    {
        if (IslandZombieHorrorZone.IsCinemaHudHidden) return;
        if (IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen || HermitBarterShop.IsShopOpen ||
            IslandCargoStorage.IsAnyStorageOpen || IslandMysteryAndFinale.IsReadingNote || IslandBackpackUI.IsBackpackOpen ||
            IslandControlsGuideUI.IsGuideOpen || player == null) return;
        if (player.isOnShipDeck || player.isIntroCutsceneActive || IslandDreamArenaSystem.IsDreamActive) return;
        EnsureStyles();

        bool isMobileUi = IslandMobileControls.IsMobileUIActive;
        // 1. Chap-pastki (kompyuter) yoki Chap-yuqori (telefon) omon qolish ko'rsatkichlari:
        Rect vitalsRect = isMobileUi
            ? new Rect(Screen.safeArea.x + 14f, (Screen.height - Screen.safeArea.yMax) + 12f, 250f, 98f)
            : new Rect(22f, Screen.height - 118f, 232f, 96f);
        GUI.DrawTexture(vitalsRect, hudPanelTex);
        GUI.DrawTexture(new Rect(vitalsRect.x, vitalsRect.y, vitalsRect.width, 1f), hudBorderTex);
        GUI.DrawTexture(new Rect(vitalsRect.x, vitalsRect.yMax - 1f, vitalsRect.width, 1f), hudBorderTex);
        GUI.DrawTexture(new Rect(vitalsRect.x, vitalsRect.y, 1f, vitalsRect.height), hudBorderTex);
        GUI.DrawTexture(new Rect(vitalsRect.xMax - 1f, vitalsRect.y, 1f, vitalsRect.height), hudBorderTex);

        float vx = vitalsRect.x + 12f;
        float vw = vitalsRect.width - 24f;
        float hpRatio = player.maxPlayerHealth > 0 ? (float)player.playerHealth / player.maxPlayerHealth : 0f;
        if (player.playerHealth != cachedHudHp)
        {
            cachedHudHp = player.playerHealth;
            cachedHudHpStr = cachedHudHp.ToString();
        }
        int hungerPct = Mathf.Clamp(Mathf.CeilToInt(hunger), 0, 100);
        int thirstPct = Mathf.Clamp(Mathf.CeilToInt(thirst), 0, 100);
        DrawVitalBar(vx, vitalsRect.y + 9f, vw, Loc.T("JON", "HEALTH", "ЗДОР."), hpRatio, new Color(0.78f, 0.24f, 0.22f, 1f), cachedHudHpStr);
        DrawVitalBar(vx, vitalsRect.y + 30f, vw, Loc.T("OCHLIK", "HUNGER", "ГОЛОД"), hunger / 100f, new Color(0.83f, 0.54f, 0.16f, 1f), PercentStrings[hungerPct]);
        DrawVitalBar(vx, vitalsRect.y + 51f, vw, Loc.T("SUV", "THIRST", "ВОДА"), thirst / 100f, new Color(0.20f, 0.57f, 0.72f, 1f), PercentStrings[thirstPct]);

        int bagUsed = player.GetUsedBackpackSlots();
        int bagCap = player.GetBackpackCapacity();
        if (bagUsed != cachedHudBagUsed || bagCap != cachedHudBagCap)
        {
            cachedHudBagUsed = bagUsed;
            cachedHudBagCap = bagCap;
            cachedHudBagStr = $"{bagUsed}/{bagCap}";
        }
        float bagRatio = bagCap > 0 ? Mathf.Clamp01((float)bagUsed / bagCap) : 1f;
        Color bagCol = bagRatio >= 0.95f ? new Color(0.84f, 0.24f, 0.22f, 1f) : (bagRatio >= 0.75f ? new Color(0.88f, 0.56f, 0.16f, 1f) : new Color(0.28f, 0.72f, 0.44f, 1f));
        DrawVitalBar(vx, vitalsRect.y + 72f, vw, Loc.T("SUMKA", "BAG", "РЮКЗ."), bagRatio, bagCol, cachedHudBagStr);

        bool dogFollowing = HermitCompanionDog.Instance != null && HermitCompanionDog.Instance.IsFollowingPlayer;
        if (dogFollowing)
        {
            int curLang = (int)Loc.CurrentLanguage;
            if (curLang != cachedDogStripLang || isMobileUi != cachedDogStripMobile)
            {
                cachedDogStripLang = curLang;
                cachedDogStripMobile = isMobileUi;
                string who = Loc.T("Bo'ron (Hamroh)", "Storm (Companion)", "Буря (Спутник)");
                cachedDogStripStr = isMobileUi ? $"🐶 {who}" : $"🐶 [K] {who}";
            }
            float sqY = isMobileUi ? vitalsRect.yMax + 46f : vitalsRect.y - 26f;
            Rect sqRect = new Rect(vitalsRect.x, sqY, vitalsRect.width, 22f);
            GUI.DrawTexture(sqRect, hudHintBgTex);
            GUI.DrawTexture(new Rect(sqRect.x, sqRect.y, sqRect.width, 1f), hudBorderTex);
            GUI.DrawTexture(new Rect(sqRect.x, sqRect.yMax - 1f, sqRect.width, 1f), hudBorderTex);
            GUI.Label(sqRect, cachedDogStripStr, hintStripStyle);
        }

        // 2. O'ng-pastki ixcham boshqaruv eslatmasi (faqat kompyuterda):
        if (!isMobileUi && Screen.width >= 960f)
        {
            Rect hintRect = new Rect(Screen.width - 576f, Screen.height - 46f, 554f, 24f);
            GUI.DrawTexture(hintRect, hudHintBgTex);
            GUI.DrawTexture(new Rect(hintRect.x, hintRect.y, hintRect.width, 1f), hudBorderTex);
            GUI.Label(hintRect,
                Loc.T("[M] Xarita  |  [N] Tun  |  [F6] Zombilar Zonasi  |  [F10] Kino Rejimi  |  [F1] Yordam",
                      "[M] Map  |  [N] Night  |  [F6] Zombie Zone  |  [F10] Cinema Mode  |  [F1] Help",
                      "[M] Карта  |  [N] Ночь  |  [F6] Зона Зомби  |  [F10] Кино-режим  |  [F1] Помощь"),
                hintStripStyle);
        }

        // 3. Kam jonda qizil yurak urishi chetki miltillashi:
        float lowHpVignetteThresh = Mathf.Max(40f, player.maxPlayerHealth * 0.30f);
        if (player.playerHealth > 0 && player.playerHealth <= lowHpVignetteThresh)
        {
            float pulse = (0.5f + 0.5f * Mathf.Sin(Time.time * 7.5f)) * 0.22f * (1f - player.playerHealth / lowHpVignetteThresh);
            Color prev = GUI.color;
            GUI.color = new Color(1f, 0.1f, 0.1f, pulse);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, 18f), redVignetteTex);
            GUI.DrawTexture(new Rect(0, Screen.height - 18f, Screen.width, 18f), redVignetteTex);
            GUI.color = prev;
        }
    }
}
