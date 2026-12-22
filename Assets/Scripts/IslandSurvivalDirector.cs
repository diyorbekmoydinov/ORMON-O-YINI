using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Orol Jonli Omon Qolish Rejissyori (Island Survival Director):
/// 1. O'YINCHI QAYERDA BO'LSA, KECHKI PAYT ZOMBILAR AYNAN O'SHA YERDA PAYDO BO'LADI (Dynamic Night Horde Director).
/// 2. OROL BO'YLAB 10 TA QADIMIY XAZINA SANDIG'I (Loot Chests: Malham, Bolta kuchaytirgich, Yog'och, Tosh) yaratadi.
/// 3. [Q] TUGMASI BILAN DORIVOR MALHAM ICHIB JON TIKLASH + O'YINNI QIZIQARLI QILUVCHI XABARLAR VA KOMPAS!
/// </summary>
public class IslandSurvivalDirector : MonoBehaviour
{
    public static IslandSurvivalDirector Instance { get; private set; }

    public Vector3 biggestMountainPos;

    private bool worldContentSpawned = false;
    private float nightSpawnTimer = 6.0f;
    private int survivedNights = 0;
    private bool wasNightLastFrame = false;

    private FirstPersonPlayerController player;
    private AudioSource directorAudio;
    private AudioClip lootClip;
    private AudioClip healClip;
    private AudioClip roarClip;

    private readonly List<AncientLootChest> lootChests = new List<AncientLootChest>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandSurvivalDirector");
        obj.AddComponent<IslandSurvivalDirector>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        directorAudio = gameObject.AddComponent<AudioSource>();
        directorAudio.spatialBlend = 0f;
        directorAudio.volume = 0.75f;
        lootClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ChestOpen.ogg")
                ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HitSound.wav");
        healClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_DrinkWater.wav") ?? lootClip;
        roarClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/RealZombie_Roar.wav");
    }

    void Update()
    {
        if (IslandDemoMenuManager.IsMenuOpen || IslandDreamArenaSystem.IsDreamActive) return;

        if (player == null)
        {
            player = FirstPersonPlayerController.Instance;
            if (player == null) player = FindAnyObjectByType<FirstPersonPlayerController>();
            if (player == null) return;
        }

        // Orolga tushganda (yoki Terrain tayyor bo'lganda) Tog' Devlari va Xazina Sandiqlarini FAQAT BIR MARTA yaratish:
        if (!worldContentSpawned && Terrain.activeTerrain != null)
        {
            worldContentSpawned = true; // Har qanday holatda qayta aylanib qolmasligi uchun OLDIN true qilinadi!
            SpawnMountainTitansAndLoot(Terrain.activeTerrain);
        }

        // [Q] tugmasi bilan Dorivor Malham ichib tezkor jon tiklash (+45 HP):
        if (!player.isOnShipDeck && !IslandBackpackUI.IsBackpackOpen && Input.GetKeyDown(KeyCode.Q))
        {
            UseHealingHerb();
        }

        // [E] tugmasi bilan yaqin Xazina Sandig'ini ochish:
        HandleLootChestsInteraction();

        // Kun/Tun o'zgarishini kuzatish (Omon qolingan tunlar hisobi):
        bool isNight = (DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight);
        if (wasNightLastFrame && !isNight && !player.isOnShipDeck)
        {
            survivedNights++;
            player.ShowNotification(Loc.T(
                $"<color=#FFD700>☀️ TONG OTDI! Siz {survivedNights}-tundan omon qoldingiz! (+2 Yog'och mukofot)</color>",
                $"<color=#FFD700>☀️ DAWN BROKE! You survived Night {survivedNights}! (+2 Wood bonus)</color>",
                $"<color=#FFD700>☀️ НАСТУПИЛ РАССВЕТ! Вы пережили ночь {survivedNights}! (+2 Дерева в награду)</color>"
            ), 5.0f);
            player.woodCount += 2;
        }
        wasNightLastFrame = isNight;

        // KECHKI PAYT O'YINCHI QAYERDA BO'LSA, ZOMBILAR AYNAN O'SHA YERDA PAYDO BO'LADI:
        if (isNight && !player.isOnShipDeck && !HermitIntroCinematic.isCinematicPlaying)
        {
            // Tunda Oqsoqol uyi atrofida oddiy zombilar bosqini va o'yinchi yonida tezkor paydo bo'lish:
            if (!hasNightRaidSpawnedTonight)
            {
                hasNightRaidSpawnedTonight = true;
                nightSpawnTimer = 1.5f;
                SpawnNightZombieRaid(Terrain.activeTerrain);
            }

            nightSpawnTimer -= Time.deltaTime;
            if (nightSpawnTimer <= 0f)
            {
                nightSpawnTimer = Random.Range(6.0f, 10.0f);
                SpawnOrRelocateNightZombiesNearPlayer();
            }
        }
        else if (!isNight)
        {
            hasNightRaidSpawnedTonight = false;
        }
    }

    public void UseHealingHerb()
    {
        if (player == null) return;
        if (player.healingHerbs <= 0)
        {
            player.ShowNotification(Loc.T(
                "<color=#FF6666>🌿 Dorivor malham qolmagan! Xazina sandiqlari yoki maxluqlardan toping.</color>",
                "<color=#FF6666>🌿 No healing herbs left! Find more in chests or from monsters.</color>",
                "<color=#FF6666>🌿 Лечебные травы закончились! Ищите в сундуках или у монстров.</color>"
            ), 2.5f);
            return;
        }
        if (player.playerHealth >= player.maxPlayerHealth)
        {
            player.ShowNotification(Loc.T(
                $"<color=#88EEFF>❤️ Joningiz allaqachon to'liq ({player.playerHealth}/{player.maxPlayerHealth})!</color>",
                $"<color=#88EEFF>❤️ Your health is already full ({player.playerHealth}/{player.maxPlayerHealth})!</color>",
                $"<color=#88EEFF>❤️ Ваше здоровье уже полное ({player.playerHealth}/{player.maxPlayerHealth})!</color>"
            ), 2.0f);
            return;
        }

        player.healingHerbs--;
        player.playerHealth = Mathf.Min(player.maxPlayerHealth, player.playerHealth + 45);
        AudioClip sfxClip = healClip != null ? healClip : lootClip;
        if (sfxClip != null && directorAudio != null)
        {
            directorAudio.pitch = 1.05f;
            directorAudio.PlayOneShot(sfxClip, 0.85f * IslandDemoMenuManager.SfxVolume);
        }
        player.ShowNotification(Loc.T(
            $"<color=#7CFC00>🌿 Dorivor malham ichildi! +45 HP (Qolgan malham: {player.healingHerbs})</color>",
            $"<color=#7CFC00>🌿 Used Healing Herb! +45 HP (Remaining: {player.healingHerbs})</color>",
            $"<color=#7CFC00>🌿 Применена лечебная трава! +45 HP (Осталось: {player.healingHerbs})</color>"
        ), 3.0f);
    }

    private Vector3 FindBiggestMountainFoothill(Terrain terrain)
    {
        // Avval butun orol relyefidan ENG BALAND tog' cho'qqisini topamiz:
        TerrainData td = terrain.terrainData;
        Vector3 tPos = terrain.transform.position;
        Vector3 bestPeak = new Vector3(450f, 40f, 450f);
        float maxH = -999f;

        if (td != null)
        {
            int samples = 40;
            for (int ix = 4; ix < samples - 4; ix++)
            {
                for (int iz = 4; iz < samples - 4; iz++)
                {
                    float wx = tPos.x + (ix / (float)samples) * td.size.x;
                    float wz = tPos.z + (iz / (float)samples) * td.size.z;
                    float h = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + tPos.y;
                    if (h > maxH)
                    {
                        maxH = h;
                        bestPeak = new Vector3(wx, h, wz);
                    }
                }
            }
        }

        // Eng katta tog' etagi (cho'qqidan oqsoqol uyi / sohil tomon 55m yurib qulay jang maydoni topamiz):
        Vector3 campRef = (IslandHermitCamp.Instance != null)
            ? IslandHermitCamp.Instance.transform.position
            : new Vector3(745f, 5f, 985f);

        Vector3 toCamp = (campRef - bestPeak);
        toCamp.y = 0f;
        if (toCamp.sqrMagnitude < 1f) toCamp = new Vector3(0.6f, 0f, 0.8f);
        toCamp.Normalize();

        Vector3 foothill = bestPeak + toCamp * 68f;
        foothill.y = terrain.SampleHeight(foothill) + tPos.y;
        return foothill;
    }

    private bool hasNightRaidSpawnedTonight = false;

    public void SpawnNightZombieRaid(Terrain terrain)
    {
        if (terrain == null) terrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (terrain == null) return;

        Vector3 campBase = (IslandHermitCamp.Instance != null)
            ? IslandHermitCamp.Instance.transform.position
            : new Vector3(745f, 5f, 985f);

        Vector3 raidPos = campBase + new Vector3(25f, 0f, 22f);
        for (int k = 0; k < 4; k++)
        {
            Vector3 mPos = raidPos + new Vector3(Random.Range(-10f, 10f), 0f, Random.Range(-10f, 10f));
            mPos.y = terrain.SampleHeight(mPos) + terrain.transform.position.y;
            SpawnSingleZombieAt(terrain, mPos);
        }

        if (player != null)
        {
            player.ShowNotification(Loc.T(
                "<color=#FF3333>⚠️ <b>TUNGI BOSQIN!</b> Zombilar oromgohga yaqinlashmoqda! Mash'ala yoqing — Oqsoqol va Bo'ron mudofaada!</color>",
                "<color=#FF3333>⚠️ <b>NIGHT RAID!</b> Zombies are closing in on the camp! Light torches — Elder and Storm are defending!</color>",
                "<color=#FF3333>⚠️ <b>НОЧНОЙ НАЛЁТ!</b> Зомби приближаются к лагерю! Зажгите факелы — Старейшина и Буря на защите!</color>"
            ), 5.5f);
        }
    }

    private void SpawnMountainTitansAndLoot(Terrain terrain)
    {
        biggestMountainPos = FindBiggestMountainFoothill(terrain);

        // 1. OROL BO'YLAB 16 TA QADIMIY XAZINA SANDIG'I (Loot Chests):
        SpawnAncientLootChests(terrain);

        // 1.5. OROLNING HAR XIL JOYLARIGA SOCHILGAN TILLA TANGALAR:
        SpawnScatteredGoldCoins(terrain);

        // 2. OROL BO'YLAB YIG'ILADIGAN TOSH VA QOYA BO'LAKLARI:
        SpawnIslandCollectibleStones(terrain);
    }

    private void SpawnIslandCollectibleStones(Terrain terrain)
    {
        Vector3 tPos = terrain.transform.position;
        Vector3 campBase = (IslandHermitCamp.Instance != null)
            ? IslandHermitCamp.Instance.transform.position
            : new Vector3(745f, 5f, 985f);

        GameObject rockFbx = IslandAssetRegistry.Load<GameObject>("Assets/ZNS3D/FREE_VEGETATION_PACK/MODELS/Rock_1.fbx");

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) urpLit = Shader.Find("Standard");
        Material stoneMat = new Material(urpLit);
        stoneMat.color = new Color(0.68f, 0.68f, 0.66f);
        stoneMat.SetFloat("_Smoothness", 0.12f);
        stoneMat.enableInstancing = true;
        Texture2D rockTex = IslandAssetRegistry.Load<Texture2D>("Assets/Medieval_house_lite/Textures/rock2/rock2_BaseColor.png");
        if (rockTex != null)
        {
            stoneMat.SetTexture("_BaseMap", rockTex);
            stoneMat.mainTexture = rockTex;
        }

        // Butun orol va o'rmon bo'ylab 220 ta tabiiy yig'iladigan tosh tarqatish (GPU Instanced — 0 FPS yuk):
        Vector3[] zones = new Vector3[]
        {
            new Vector3(785f, 0f, 1065f),                                  // Sohil bo'yi (25 ta)
            campBase,                                                      // Oqsoqol uyi va atrofi (35 ta)
            Vector3.Lerp(campBase, biggestMountainPos, 0.35f),             // Asosiy o'rmon (35 ta)
            Vector3.Lerp(campBase, biggestMountainPos, 0.68f),             // Daryo vodiysi va o'rmon ichi (35 ta)
            biggestMountainPos,                                            // Eng katta tog' etagi (35 ta)
            campBase + new Vector3(-130f, 0f, -90f),                       // G'arbiy o'rmon (28 ta)
            campBase + new Vector3(110f, 0f, -140f)                        // Sharqiy o'rmon (27 ta)
        };
        int[] counts = new int[] { 25, 35, 35, 35, 35, 28, 27 };
        float[] radii = new float[] { 48f, 75f, 95f, 105f, 100f, 110f, 110f };

        int totalIdx = 0;
        for (int z = 0; z < zones.Length; z++)
        {
            for (int i = 0; i < counts[z]; i++)
            {
                Vector2 rnd = Random.insideUnitCircle * radii[z];
                Vector3 sp = zones[z] + new Vector3(rnd.x, 0f, rnd.y);
                float y = terrain.SampleHeight(sp) + tPos.y;
                if (y < 1.2f) continue;

                // Oqsoqol uyi ichiga tushmasin:
                if (IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.IsPointInsideHouse(sp)) continue;

                totalIdx++;
                sp.y = y + 0.12f;

                GameObject stoneObj;
                bool isLarge = (totalIdx % 3 == 0);
                if (rockFbx != null)
                {
                    stoneObj = Instantiate(rockFbx, sp, Quaternion.Euler(Random.Range(-15f, 15f), Random.Range(0f, 360f), Random.Range(-15f, 15f)));
                    float s = isLarge ? Random.Range(0.45f, 0.62f) : Random.Range(0.28f, 0.42f);
                    stoneObj.transform.localScale = new Vector3(s, s * 0.72f, s);
                    foreach (var r in stoneObj.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r != null)
                        {
                            r.sharedMaterial = stoneMat;
                            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                            r.receiveShadows = false;
                        }
                    }
                    foreach (var c in stoneObj.GetComponentsInChildren<Collider>(true))
                    {
                        if (c != null) Destroy(c);
                    }
                }
                else
                {
                    stoneObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    stoneObj.transform.position = sp;
                    stoneObj.transform.rotation = Quaternion.Euler(Random.Range(0f, 45f), Random.Range(0f, 360f), 0f);
                    float s = isLarge ? Random.Range(0.65f, 0.85f) : Random.Range(0.42f, 0.58f);
                    stoneObj.transform.localScale = new Vector3(s, s * 0.65f, s * 0.85f);
                    Renderer sr = stoneObj.GetComponent<Renderer>();
                    sr.sharedMaterial = stoneMat;
                    sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    sr.receiveShadows = false;
                    Destroy(stoneObj.GetComponent<Collider>());
                }

                stoneObj.name = $"Yigiladigan_Orol_Toshi_{totalIdx}";

                SphereCollider col = stoneObj.AddComponent<SphereCollider>();
                col.radius = 0.65f;

                CollectibleResource res = stoneObj.AddComponent<CollectibleResource>();
                res.resourceType = CollectibleResource.ResourceType.Stone;
                res.resourceName = isLarge ? "Katta Qoya Toshi" : "Orol Toshi";
                res.amount = isLarge ? 3 : 2;
            }
        }
    }

    private void SpawnOrRelocateNightZombiesNearPlayer()
    {
        Terrain t = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (t == null || player == null) return;

        Vector3 pPos = player.transform.position;
        int nearbyCount = 0;
        List<IslandMonsterAI> farDormant = new List<IslandMonsterAI>();

        var all = IslandMonsterAI.AllActiveMonsters;
        for (int i = 0; i < all.Count; i++)
        {
            IslandMonsterAI m = all[i];
            if (m == null || m.currentState == IslandMonsterAI.MonsterState.Dead) continue;
            float d = Vector3.Distance(m.transform.position, pPos);
            if (d <= 55f)
            {
                nearbyCount++;
            }
            else if (d > 85f && !m.isCursedZoneResident)
            {
                farDormant.Add(m);
            }
        }

        int desiredNearby = Application.isMobilePlatform ? 6 : 10; // Telefonda 60 FPS uchun muvozanatli, PC da 10 ta
        int maxTotalMonsters = Application.isMobilePlatform ? 24 : 42;
        int toPlace = Mathf.Clamp(desiredNearby - nearbyCount, 0, 5); // Bir marta max 5 ta (avval 3)
        if (toPlace <= 0) return;

        int placed = 0;
        for (int k = 0; k < toPlace; k++)
        {
            if (!TryFindValidNightSpawnPos(t, pPos, out Vector3 spawnPos)) continue;

            if (farDormant.Count > 0)
            {
                // Uzoqdagi uxlab yotgan zombini o'yinchi yoniga ko'chiramiz (FPS uchun juda yengil!):
                IslandMonsterAI m = farDormant[farDormant.Count - 1];
                farDormant.RemoveAt(farDormant.Count - 1);
                CharacterController cc = m.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                m.transform.position = spawnPos;
                m.transform.LookAt(new Vector3(pPos.x, spawnPos.y, pPos.z));
                if (cc != null) cc.enabled = true;
                placed++;
            }
            else if (all.Count < maxTotalMonsters)
            {
                if (SpawnSingleZombieAt(t, spawnPos) != null) placed++;
            }
        }

        if (placed > 0 && roarClip != null && directorAudio != null)
        {
            directorAudio.pitch = Random.Range(0.85f, 1.05f);
            directorAudio.PlayOneShot(roarClip, 0.35f * IslandDemoMenuManager.SfxVolume);
        }
    }

    private bool TryFindValidNightSpawnPos(Terrain terrain, Vector3 centerPos, out Vector3 validPos)
    {
        validPos = Vector3.zero;
        Vector3 tPos = terrain.transform.position;
        var fires = Campfire.AllCampfires;

        for (int attempt = 0; attempt < 16; attempt++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float dist = Random.Range(24f, 42f);
            Vector3 cand = centerPos + new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);
            float y = terrain.SampleHeight(cand) + tPos.y;
            cand.y = y + 0.08f;

            // Suv ustida paydo bo'lmasin:
            if (y < 1.2f) continue;

            // Oqsoqol uyi ichida paydo bo'lmasin:
            if (IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.IsPointInsideHouse(cand)) continue;

            // O'yinchi qurgan uy va himoya to'siqlari ichida paydo bo'lmasin:
            if (IslandBaseBuildingSystem.Instance != null && IslandBaseBuildingSystem.Instance.IsPointNearPlayerBuilding(cand, 5.5f)) continue;

            // Yonayotgan gulxan ichida paydo bo'lmasin:
            bool nearFire = false;
            for (int f = 0; f < fires.Count; f++)
            {
                if (fires[f] != null && fires[f].isLit && Vector3.Distance(cand, fires[f].transform.position) < fires[f].warmthRadius + 4f)
                {
                    nearFire = true;
                    break;
                }
            }
            if (nearFire) continue;

            validPos = cand;
            return true;
        }
        return false;
    }

    private GameObject SpawnSingleZombieAt(Terrain terrain, Vector3 pos)
    {
        string[] prefabs = new string[]
        {
            "Assets/Zombie/Prefabs/Zombie1.prefab",
            "Assets/Zombie/Prefabs/Zombie2.prefab",
            "Assets/Zombie/Prefabs/Zombie3.prefab",
            "Assets/prefab/Ready_Zombie_BookHead.prefab",
            "Assets/BookHeadMonster/URP/Prefabs/BookHeadMonster_withBlood.prefab"
        };
        string path = prefabs[Random.Range(0, prefabs.Length)];
        GameObject pref = IslandAssetRegistry.Load<GameObject>(path);
        if (pref == null) return null;

        pos.y = terrain.SampleHeight(pos) + terrain.transform.position.y + 0.08f;
        GameObject obj = Instantiate(pref, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        obj.name = path.Contains("BookHead") ? "Dynamic_BookHead_Zombie" : "Dynamic_Night_Zombie";

        IslandMonsterAI ai = obj.GetComponent<IslandMonsterAI>();
        if (ai == null) ai = obj.AddComponent<IslandMonsterAI>();
        ai.chaseSpeed = 4.9f;
        ai.detectionRadius = 42f;
        return obj;
    }

    public static void BuildOpenableTreasureChestVisual(Transform parent, out Transform lidPivot, out GameObject goldPile, out Light interiorLight)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Texture2D chestTex = IslandAssetRegistry.Load<Texture2D>("Assets/Nokobot/ColonialShip/05_Textures/Boxes+TreasureBoxes.png");

        Material woodMat = new Material(urpLit);
        woodMat.color = chestTex != null ? new Color(0.88f, 0.78f, 0.66f) : new Color(0.42f, 0.25f, 0.11f);
        woodMat.SetFloat("_Smoothness", 0.22f);
        if (chestTex != null)
        {
            woodMat.SetTexture("_BaseMap", chestTex);
            woodMat.mainTexture = chestTex;
        }

        Material ironTrimMat = new Material(urpLit);
        ironTrimMat.color = new Color(0.78f, 0.60f, 0.22f);
        ironTrimMat.SetFloat("_Metallic", 0.85f);
        ironTrimMat.SetFloat("_Smoothness", 0.65f);

        Material goldCoinMat = new Material(urpLit);
        goldCoinMat.color = new Color(1.0f, 0.82f, 0.18f);
        goldCoinMat.SetFloat("_Metallic", 0.92f);
        goldCoinMat.SetFloat("_Smoothness", 0.82f);

        Material darkInteriorMat = new Material(urpLit);
        darkInteriorMat.color = new Color(0.14f, 0.08f, 0.04f);

        // 1. Ichki bo'shliqqa ega yog'och sandiq korpusi (4 devor + tub):
        GameObject body = new GameObject("Chest_Base");
        body.transform.SetParent(parent, false);

        CreateChestPart(body.transform, "Bottom", new Vector3(0f, 0.06f, 0f), new Vector3(1.10f, 0.12f, 0.70f), woodMat);
        CreateChestPart(body.transform, "InteriorBase", new Vector3(0f, 0.14f, 0f), new Vector3(0.96f, 0.04f, 0.56f), darkInteriorMat);
        CreateChestPart(body.transform, "Wall_Front", new Vector3(0f, 0.28f, 0.31f), new Vector3(1.10f, 0.42f, 0.08f), woodMat);
        CreateChestPart(body.transform, "Wall_Back", new Vector3(0f, 0.28f, -0.31f), new Vector3(1.10f, 0.42f, 0.08f), woodMat);
        CreateChestPart(body.transform, "Wall_Left", new Vector3(-0.51f, 0.28f, 0f), new Vector3(0.08f, 0.42f, 0.54f), woodMat);
        CreateChestPart(body.transform, "Wall_Right", new Vector3(0.51f, 0.28f, 0f), new Vector3(0.08f, 0.42f, 0.54f), woodMat);

        // Oltin/bronza tasma va qulf bezaklari:
        CreateChestPart(body.transform, "Band_Left", new Vector3(-0.36f, 0.28f, 0f), new Vector3(0.07f, 0.45f, 0.72f), ironTrimMat);
        CreateChestPart(body.transform, "Band_Right", new Vector3(0.36f, 0.28f, 0f), new Vector3(0.07f, 0.45f, 0.72f), ironTrimMat);
        CreateChestPart(body.transform, "Front_LockPlate", new Vector3(0f, 0.36f, 0.36f), new Vector3(0.18f, 0.18f, 0.04f), goldCoinMat);

        // 2. Ichidagi Tilla tangalar uyumi (sandiq ochilganda ko'zga tashlanadi):
        goldPile = new GameObject("Gold_Treasure_Pile");
        goldPile.transform.SetParent(body.transform, false);
        for (int c = 0; c < 9; c++)
        {
            float cx = ((c % 3) - 1) * 0.24f + Random.Range(-0.04f, 0.04f);
            float cz = ((c / 3) - 1) * 0.13f + Random.Range(-0.03f, 0.03f);
            float ch = 0.06f + (c % 2) * 0.04f;
            GameObject coinStack = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            coinStack.name = "GoldCoinStack_" + c;
            coinStack.transform.SetParent(goldPile.transform, false);
            coinStack.transform.localPosition = new Vector3(cx, 0.18f + ch, cz);
            coinStack.transform.localScale = new Vector3(0.16f, ch, 0.16f);
            coinStack.GetComponent<Renderer>().sharedMaterial = goldCoinMat;
            Destroy(coinStack.GetComponent<Collider>());
        }

        // 3. ORQA QISMIDAN OCHILADIGAN QOPQOQ (Chest_Lid_Pivot):
        GameObject pivot = new GameObject("Chest_Lid_Pivot");
        pivot.transform.SetParent(parent, false);
        pivot.transform.localPosition = new Vector3(0f, 0.49f, -0.35f);
        pivot.transform.localRotation = Quaternion.identity;
        lidPivot = pivot.transform;

        CreateChestPart(lidPivot, "Lid_Main", new Vector3(0f, 0.08f, 0.35f), new Vector3(1.12f, 0.16f, 0.72f), woodMat);
        CreateChestPart(lidPivot, "Lid_Dome", new Vector3(0f, 0.18f, 0.35f), new Vector3(1.06f, 0.12f, 0.50f), woodMat);
        CreateChestPart(lidPivot, "Lid_BandL", new Vector3(-0.36f, 0.13f, 0.35f), new Vector3(0.08f, 0.22f, 0.74f), ironTrimMat);
        CreateChestPart(lidPivot, "Lid_BandR", new Vector3(0.36f, 0.13f, 0.35f), new Vector3(0.08f, 0.22f, 0.74f), ironTrimMat);
        CreateChestPart(lidPivot, "Lid_Clasp", new Vector3(0f, 0.02f, 0.72f), new Vector3(0.14f, 0.14f, 0.04f), goldCoinMat);

        // 4. Qop-qorong'uda ham ko'rinadigan oltin chiroq:
        GameObject glow = new GameObject("Chest_Gold_Glow");
        glow.transform.SetParent(parent, false);
        glow.transform.localPosition = new Vector3(0f, 0.85f, 0f);
        interiorLight = glow.AddComponent<Light>();
        interiorLight.type = LightType.Point;
        interiorLight.color = new Color(1.0f, 0.82f, 0.25f);
        interiorLight.range = 7.5f;
        interiorLight.intensity = 2.6f;
        interiorLight.shadows = LightShadows.None;
    }

    private static void CreateChestPart(Transform parent, string partName, Vector3 localPos, Vector3 localScale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = partName;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPos;
        part.transform.localScale = localScale;
        part.GetComponent<Renderer>().sharedMaterial = mat;
        Destroy(part.GetComponent<Collider>());
    }

    private void SpawnAncientLootChests(Terrain terrain)
    {
        TerrainData td = terrain.terrainData;
        Vector3 campBase = (IslandHermitCamp.Instance != null) ? IslandHermitCamp.Instance.transform.position : new Vector3(745f, 5f, 985f);
        Vector3 tPos = terrain.transform.position;
        Vector3 tSize = td != null ? td.size : new Vector3(2500f, 650f, 2500f);
        Vector3 islandCenter = new Vector3(tPos.x + tSize.x * 0.5f, 0f, tPos.z + tSize.z * 0.5f);

        // Orolning yaqin, o'rta va ENG UZOQ hududlarida 16 ta Tilla Xazina Sandig'i:
        List<Vector3> spotList = new List<Vector3>
        {
            campBase + new Vector3(34f, 0f, -32f),
            campBase + new Vector3(-55f, 0f, -65f),
            Vector3.Lerp(campBase, biggestMountainPos, 0.35f) + new Vector3(18f, 0f, 0f),
            Vector3.Lerp(campBase, biggestMountainPos, 0.65f) + new Vector3(-24f, 0f, 16f),
            biggestMountainPos + new Vector3(32f, 0f, 24f),
            biggestMountainPos + new Vector3(-36f, 0f, -24f),
        };

        // Xarita bo'ylab uzoq g'arb, janub, janubi-sharq va tog' etaklariga qo'shimcha 10 ta uzoq Tilla sandig'i:
        float span = Mathf.Min(tSize.x, tSize.z) * 0.36f;
        for (int attempt = 0; attempt < 220 && spotList.Count < 16; attempt++)
        {
            Vector2 rnd = Random.insideUnitCircle.normalized * Random.Range(span * 0.42f, span * 0.92f);
            Vector3 cand = islandCenter + new Vector3(rnd.x, 0f, rnd.y);

            if (cand.x < tPos.x + 200f || cand.x > tPos.x + tSize.x - 200f ||
                cand.z < tPos.z + 200f || cand.z > tPos.z + tSize.z - 200f)
                continue;
            if (Vector2.Distance(new Vector2(cand.x, cand.z), new Vector2(campBase.x, campBase.z)) < 210f)
                continue;

            float y = terrain.SampleHeight(cand) + tPos.y;
            if (y < 3.2f || y > 95f) continue;

            if (td != null)
            {
                float nx = (cand.x - tPos.x) / tSize.x;
                float nz = (cand.z - tPos.z) / tSize.z;
                if (td.GetSteepness(nx, nz) > 34f) continue;
            }

            bool tooClose = false;
            for (int k = 0; k < spotList.Count; k++)
            {
                if (Vector2.Distance(new Vector2(spotList[k].x, spotList[k].z), new Vector2(cand.x, cand.z)) < 95f)
                {
                    tooClose = true;
                    break;
                }
            }
            if (tooClose) continue;
            spotList.Add(cand);
        }

        GameObject chestPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Nokobot/ColonialShip/02_Prefabs/Extra Items/Treasure_Chest.prefab");
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        for (int i = 0; i < spotList.Count; i++)
        {
            Vector3 sp = spotList[i];
            float y = terrain.SampleHeight(sp) + tPos.y;
            if (y < 1.8f) continue;
            sp.y = y + 0.02f;

            GameObject obj;
            Transform lidPivot = null;
            if (chestPrefab != null)
            {
                obj = Instantiate(chestPrefab, sp, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                obj.name = $"Qadimiy_Xazina_Sandigi_{i + 1}";
                obj.transform.localScale = Vector3.one * 1.15f;

                foreach (var rend in obj.GetComponentsInChildren<Renderer>(true))
                {
                    if (rend == null) continue;
                    Material[] mats = rend.sharedMaterials;
                    bool changed = false;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        Material mat = mats[m];
                        if (mat == null) continue;
                        string sn = mat.shader != null ? mat.shader.name : "";
                        if (urpLit != null && !sn.StartsWith("Universal Render Pipeline/") && !sn.StartsWith("Custom/"))
                        {
                            Material fixedMat = new Material(urpLit);
                            Texture tex = mat.mainTexture;
                            if (tex != null) { fixedMat.SetTexture("_BaseMap", tex); fixedMat.mainTexture = tex; }
                            fixedMat.color = mat.color;
                            fixedMat.enableInstancing = true;
                            mats[m] = fixedMat;
                            changed = true;
                        }
                    }
                    if (changed) rend.sharedMaterials = mats;
                }

                lidPivot = obj.transform.Find("Chest_Lid_Pivot") ?? obj.transform.Find("Lid") ?? obj.transform.Find("Top") ?? obj.transform.Find("Chest_Lid");
            }
            else
            {
                obj = new GameObject($"Qadimiy_Xazina_Sandigi_{i + 1}");
                obj.transform.position = sp;
                obj.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                BuildOpenableTreasureChestVisual(obj.transform, out lidPivot, out _, out _);
            }

            if (obj.GetComponent<Collider>() == null)
            {
                BoxCollider col = obj.AddComponent<BoxCollider>();
                col.center = new Vector3(0f, 0.34f, 0f);
                col.size = new Vector3(1.15f, 0.72f, 0.78f);
            }

            GameObject glowObj = new GameObject("Chest_Gold_Glow");
            glowObj.transform.SetParent(obj.transform, false);
            glowObj.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            Light glowLight = glowObj.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = new Color(1.0f, 0.84f, 0.32f);
            glowLight.range = 6.5f;
            glowLight.intensity = 1.4f;
            glowLight.shadows = LightShadows.None;

            float distFromCamp = Vector2.Distance(new Vector2(sp.x, sp.z), new Vector2(campBase.x, campBase.z));
            AncientLootChest chest = obj.AddComponent<AncientLootChest>();
            chest.chestIndex = i + 1;
            chest.glowLight = glowLight;
            chest.lidPivot = lidPivot;
            chest.goldReward = (distFromCamp > 360f) ? Random.Range(22, 33) : (distFromCamp > 180f ? Random.Range(15, 22) : Random.Range(10, 15));
            lootChests.Add(chest);
        }
    }

    private void SpawnScatteredGoldCoins(Terrain terrain)
    {
        if (terrain == null || terrain.terrainData == null) return;

        TerrainData td = terrain.terrainData;
        Vector3 tPos = terrain.transform.position;
        Vector3 tSize = td.size;
        Vector3 islandCenter = new Vector3(tPos.x + tSize.x * 0.5f, 0f, tPos.z + tSize.z * 0.5f);
        Vector3 campBase = (IslandHermitCamp.Instance != null) ? IslandHermitCamp.Instance.transform.position : new Vector3(745f, 5f, 985f);
        Vector3 beachBase = (ShipwreckIntroManager.Instance != null) ? ShipwreckIntroManager.Instance.beachWakePos : new Vector3(788f, 3.5f, 1075f);

        List<Vector3> coinSpots = new List<Vector3>();

        // 6 ta boshlang'ichga yaqin sohil va o'rmon yo'laklaridagi tangalar:
        Vector3[] starterSeeds = new Vector3[]
        {
            beachBase + new Vector3(16f, 0f, -18f),
            beachBase + new Vector3(-24f, 0f, -12f),
            campBase + new Vector3(24f, 0f, 18f),
            campBase + new Vector3(-30f, 0f, 22f),
            campBase + new Vector3(12f, 0f, -45f),
            Vector3.Lerp(beachBase, campBase, 0.5f) + new Vector3(-18f, 0f, 8f)
        };

        for (int i = 0; i < starterSeeds.Length; i++)
        {
            Vector3 p = starterSeeds[i];
            float y = terrain.SampleHeight(p) + tPos.y;
            if (y >= 2.1f && y <= 95f)
            {
                p.y = y + 0.14f;
                coinSpots.Add(p);
            }
        }

        // 36 ta orolning hamma qismiga (o'rmonlar, tepaliklar, sohillar va vodiylarga) tarqalgan tangalar:
        float span = Mathf.Min(tSize.x, tSize.z) * 0.40f;
        for (int attempt = 0; attempt < 420 && coinSpots.Count < 42; attempt++)
        {
            Vector2 dir = Random.insideUnitCircle.normalized;
            float rad = Random.Range(55f, span);
            Vector3 cand = islandCenter + new Vector3(dir.x * rad, 0f, dir.y * rad);

            if (cand.x < tPos.x + 170f || cand.x > tPos.x + tSize.x - 170f ||
                cand.z < tPos.z + 170f || cand.z > tPos.z + tSize.z - 170f)
                continue;

            float y = terrain.SampleHeight(cand) + tPos.y;
            if (y < 2.2f || y > 96f) continue;

            float nx = (cand.x - tPos.x) / tSize.x;
            float nz = (cand.z - tPos.z) / tSize.z;
            if (td.GetSteepness(nx, nz) > 34f) continue;

            bool tooClose = false;
            for (int k = 0; k < coinSpots.Count; k++)
            {
                if (Vector2.Distance(new Vector2(coinSpots[k].x, coinSpots[k].z), new Vector2(cand.x, cand.z)) < 28f)
                {
                    tooClose = true;
                    break;
                }
            }
            if (tooClose) continue;

            cand.y = y + 0.14f;
            coinSpots.Add(cand);
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material coinMat = new Material(urpLit);
        coinMat.color = new Color(1.0f, 0.84f, 0.18f);
        coinMat.SetFloat("_Metallic", 0.94f);
        coinMat.SetFloat("_Smoothness", 0.86f);
        coinMat.EnableKeyword("_EMISSION");
        coinMat.SetColor("_EmissionColor", new Color(0.95f, 0.72f, 0.12f) * 0.55f);

        GameObject coinContainer = new GameObject("Orol_Tilla_Tangalari");
        AudioClip coinPickupClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_CoinTrade.wav")
                                ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Pickup.ogg")
                                ?? lootClip;

        for (int i = 0; i < coinSpots.Count; i++)
        {
            GameObject root = new GameObject($"Orol_Tilla_Tangasi_{i + 1}");
            root.transform.SetParent(coinContainer.transform, false);
            root.transform.position = coinSpots[i];

            for (int c = 0; c < 3; c++)
            {
                GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                disc.name = "GoldCoin_" + c;
                disc.transform.SetParent(root.transform, false);
                disc.transform.localPosition = new Vector3((c - 1) * 0.08f, 0.06f + c * 0.03f, (c % 2 == 0 ? 0.05f : -0.05f));
                disc.transform.localRotation = Quaternion.Euler(c == 1 ? 76f : 12f, c * 42f, 0f);
                disc.transform.localScale = new Vector3(0.32f, 0.025f, 0.32f);
                disc.GetComponent<Renderer>().sharedMaterial = coinMat;
                Destroy(disc.GetComponent<Collider>());
            }

            IslandGoldCoinPickup pickup = root.AddComponent<IslandGoldCoinPickup>();
            pickup.basePos = coinSpots[i];
            pickup.goldAmount = Random.Range(2, 6);
            pickup.pickupClip = coinPickupClip;
        }
    }

    private void HandleLootChestsInteraction()
    {
        if (player == null || player.isOnShipDeck) return;
        for (int i = 0; i < lootChests.Count; i++)
        {
            AncientLootChest c = lootChests[i];
            if (c == null || c.isOpened) continue;
            float dist = Vector3.Distance(player.transform.position, c.transform.position);
            if (dist <= 3.2f)
            {
                AncientLootChest chest = c;
                IslandInteractionFocus.RegisterCandidate(
                    "ancient_chest_" + chest.GetEntityId(),
                    Loc.T(
                        "💰 [E] Qadimiy Xazina Sandig'ini Ochish",
                        "💰 [E] Open Ancient Treasure Chest",
                        "💰 [E] Открыть древний сундук с сокровищами"
                    ),
                    chest.transform.position + Vector3.up * 0.45f,
                    3.2f,
                    0.5f,
                    false,
                    dist,
                    0.5f,
                    () => chest.OpenChest(player, directorAudio, lootClip));
            }
        }
    }

    void OnGUI()
    {
        // Ekranni mutlaqo toza saqlash: barcha statistika va vazifalar [ESC] Nastroyka menyusida aniq ko'rsatiladi!
    }
}

public class AncientLootChest : MonoBehaviour
{
    public static readonly List<AncientLootChest> AllChests = new List<AncientLootChest>();

    void OnEnable() { if (!AllChests.Contains(this)) AllChests.Add(this); }
    void OnDisable() { AllChests.Remove(this); }
    void OnDestroy() { AllChests.Remove(this); }

    public int chestIndex;
    public int goldReward = 15;
    public bool isOpened = false;
    public Light glowLight;
    public Transform lidPivot;
    public GameObject goldPileObj;

    public void OpenChest(FirstPersonPlayerController player, AudioSource sfx, AudioClip clip)
    {
        if (isOpened || player == null) return;
        isOpened = true;

        int bonusWood = Random.Range(3, 7);
        int bonusStone = Random.Range(2, 6);
        int bonusHerbs = Random.Range(1, 3);
        int bonusGold = Mathf.Max(10, goldReward);
        bool hasAxeUpgrade = (chestIndex % 4 == 1);

        player.goldCoins += bonusGold;
        player.woodCount += bonusWood;
        player.stoneCount += bonusStone;
        player.healingHerbs += bonusHerbs;

        string msg = Loc.T(
            $"<color=#FFD700>💰 XAZINA SANDIG'I OCHILDI! +{bonusGold} Tilla tanga, +{bonusWood} Yog'och, +{bonusStone} Tosh, +{bonusHerbs} Malham",
            $"<color=#FFD700>💰 TREASURE CHEST OPENED! +{bonusGold} Gold Coins, +{bonusWood} Wood, +{bonusStone} Stones, +{bonusHerbs} Herbs",
            $"<color=#FFD700>💰 СУНДУК ОТКРЫТ! +{bonusGold} Золота, +{bonusWood} Дерева, +{bonusStone} Камней, +{bonusHerbs} Трав"
        );
        if (hasAxeUpgrade)
        {
            player.axeBonusDamage += 15;
            msg += Loc.T(" va ⚔️ +15 BOLTA O'TKIRLASH TOSHI", " and ⚔️ +15 AXE WHETSTONE", " и ⚔️ +15 ТОЧИЛЬНЫЙ КАМЕНЬ");
        }
        msg += Loc.T(" (Oqsoqolda parashyutni tezlashtiring!)</color>", " (Upgrade your parachute at the Elder's!)</color>", " (Улучшите парашют у Старейшины!)</color>");

        player.ShowNotification(msg, 5.5f);
        if (sfx != null && clip != null)
        {
            sfx.pitch = 1.0f;
            sfx.PlayOneShot(clip, 0.95f * IslandDemoMenuManager.SfxVolume);
        }

        StartCoroutine(AnimateChestLidOpen());
    }

    private IEnumerator AnimateChestLidOpen()
    {
        if (glowLight != null)
        {
            glowLight.intensity = 4.2f;
        }

        if (lidPivot != null)
        {
            Quaternion startRot = lidPivot.localRotation;
            Quaternion endRot = Quaternion.Euler(-108f, 0f, 0f);
            float t = 0f;
            while (t < 0.45f)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / 0.45f);
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                lidPivot.localRotation = Quaternion.Slerp(startRot, endRot, ease);
                yield return null;
            }
            lidPivot.localRotation = endRot;
        }
        else
        {
            transform.localRotation *= Quaternion.Euler(-10f, 6f, 0f);
        }

        yield return new WaitForSeconds(0.25f);

        Vector3 startScale = transform.localScale;
        float fadeT = 0f;
        while (fadeT < 0.25f)
        {
            fadeT += Time.deltaTime;
            float u = Mathf.Clamp01(fadeT / 0.25f);
            transform.localScale = Vector3.Lerp(startScale, startScale * 0.05f, u);
            if (glowLight != null) glowLight.intensity = Mathf.Lerp(4.2f, 0f, u);
            yield return null;
        }

        Destroy(gameObject);
    }
}

public class IslandGoldCoinPickup : MonoBehaviour
{
    public Vector3 basePos;
    public int goldAmount = 3;
    public AudioClip pickupClip;
    private bool collected = false;
    private float phaseOffset;

    void Start()
    {
        phaseOffset = Random.Range(0f, Mathf.PI * 2f);
        if (basePos == Vector3.zero) basePos = transform.position;
    }

    void Update()
    {
        if (collected) return;

        transform.position = basePos + Vector3.up * (0.06f * Mathf.Sin(Time.time * 2.4f + phaseOffset));
        transform.Rotate(0f, 65f * Time.deltaTime, 0f);

        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (player == null || player.isOnShipDeck || IslandDemoMenuManager.IsMenuOpen) return;

        float dist = Vector3.Distance(player.transform.position, transform.position);
        if (dist <= 1.55f)
        {
            Collect(player);
            return;
        }

        if (dist <= 3.1f)
        {
            IslandInteractionFocus.RegisterCandidate(
                "gold_coin_" + GetEntityId(),
                Loc.T(
                    $"🪙 [E] Tilla Tanga Olish (+{goldAmount})",
                    $"🪙 [E] Pick Up Gold Coin (+{goldAmount})",
                    $"🪙 [E] Подобрать золотую монету (+{goldAmount})"
                ),
                transform.position + Vector3.up * 0.2f,
                3.1f,
                0.5f,
                false,
                dist,
                0.6f,
                () => Collect(player));
        }
    }

    private void Collect(FirstPersonPlayerController player)
    {
        if (collected || player == null) return;
        collected = true;
        player.goldCoins += goldAmount;
        if (pickupClip != null)
        {
            AudioSource.PlayClipAtPoint(pickupClip, transform.position, 0.85f * IslandDemoMenuManager.SfxVolume);
        }
        player.ShowNotification(Loc.T(
            $"<color=#FFD700>🪙 +{goldAmount} Tilla tanga topildi! (Jami: {player.goldCoins})</color>",
            $"<color=#FFD700>🪙 +{goldAmount} Gold Coins found! (Total: {player.goldCoins})</color>",
            $"<color=#FFD700>🪙 +{goldAmount} Золотых монет найдено! (Всего: {player.goldCoins})</color>"
        ), 2.6f);
        Destroy(gameObject);
    }
}
