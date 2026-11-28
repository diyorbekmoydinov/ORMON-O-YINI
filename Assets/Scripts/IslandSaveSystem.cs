using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Orol Omon Qolish — O'yinni Saqlash va Davom Ettirish Tizimi (Save & Load System):
/// - O'yinchining joylashuvi, joni, oltin/tilla tangalari, yog'och, tosh, baliq, dori-malhamlari,
///   qurollari (nayzalar, tuzoqlar), bolta, suv chelagi, sutka vaqti, kvest bosqichi
///   va qurilgan uylar/devorlarni to'liq saqlaydi va yuklaydi.
/// - Asosiy menyuda "DAVOM ETTIRISH" va "BOSHIDAN O'YNASH" tugmalari orqali boshqariladi.
/// - Har 3 daqiqada avtomatik saqlaydi (Auto-Save) va [ESC] bosilganda ham saqlash imkonini beradi.
/// </summary>
public class IslandSaveSystem : MonoBehaviour
{
    public static IslandSaveSystem Instance { get; private set; }

    private const string SAVE_FILE_NAME = "IslandSurvival_Save.json";
    private const string PREFS_SAVE_KEY = "ISLAND_SAVE_DATA_JSON";
    private const string PREFS_HAS_SAVE_KEY = "HAS_ISLAND_SAVE_FLAG";

    private float autoSaveTimer = 180f; // Har 3 daqiqada avto-saqlash
    public static bool isNewGameRequested = false;

    [System.Serializable]
    public class SavedPieceData
    {
        public int pieceType;
        public float px, py, pz;
        public float rx, ry, rz, rw;
    }

    [System.Serializable]
    public class SavedChestData
    {
        public float px, py, pz;
        public bool hasPos;        // Yangi saqlashlarda true (pozitsiya bo'yicha moslash uchun)
        public bool isGrandChest;  // Oqsoqol uyidagi katta sandiqmi?
        public int wood;
        public int stone;
        public int gold;
        public int fish;
        public int rawFish;
        public int rawMeat;
        public int cookedMeat;
        public int herbs;
        public int spears;
        public int traps;
        public int standingTorches;
        public int wallTorches;
        public bool hasBucket;
        public int bucketWater;
        public int bucketLevel = 1;
    }

    [System.Serializable]
    public class SavedTrapData
    {
        public float px, py, pz;
        public float rx, ry, rz, rw;
        public int remainingUses;
        public float lifetime;
    }

    [System.Serializable]
    public class SavedTorchData
    {
        public float px, py, pz;
    }

    [System.Serializable]
    public class SavedWallTorchData
    {
        public float px, py, pz;
        public float nx, ny, nz;
    }

    [System.Serializable]
    public class SaveData
    {
        public int version = 1;
        public string saveDateFormatted = "";
        public string summaryText = "";

        // O'yinchi holati:
        public float posX = 785f, posY = 3.6f, posZ = 1075f;
        public float rotY = 0f;
        public int playerHealth = 200;
        public int maxPlayerHealth = 200;
        public int goldCoins = 0;
        public int woodCount = 0;
        public int stoneCount = 0;
        public int fishCount = 0;
        public int rawMeatCount = 0;
        public int healingHerbs = 0;
        public int axeBonusDamage = 0;
        public int titansDefeated = 0;
        public int monstersDefeated = 0;
        public int backpackLevel = 1;
        public bool isDogTamedByFish = false;
        public bool hasFlint = false;
        public bool hasAxe = false;
        public bool hasTorch = false;
        public bool isTorchLit = false;
        public float torchBurnRemaining = -1f;
        public bool hasRestedInCabin = false;
        public bool hasVisitedVillage = false;
        public bool hasWatchedHermitCinematic = false;

        // Qurollar va anjomlar:
        public int spearCount = 0;
        public int trapCount = 1;
        public int parachuteSpeedLevel = 1;
        public bool hasParachutePacked = false;
        public int parachuteCount = 0;
        public int balloonSpeedLevel = 1;

        // Suv chelagi:
        public bool hasBucket = false;
        public int waterCharges = 0;
        public int bucketCapacityLevel = 1;

        // Dunyo va atmosfera:
        public float timeOfDay = 7.5f;
        public int weatherType = 0;

        // Kvestlar:
        public int questStageIndex = 0;
        public bool[] questsCompleted;

        // Hayotiy ko'rsatkichlar va sirli xatlar:
        public float hunger = 100f;
        public float thirst = 100f;
        public int cookedFishCount = 1;
        public int cookedMeatCount = 0;
        public int nightCount = 0;
        public int notesReadCount = 0;
        public int dreamMemoriesUnlocked = 0;

        // Qurilgan baza detallari:
        public List<SavedPieceData> pieces = new List<SavedPieceData>();

        // Saqlash sandiqlari:
        public List<SavedChestData> chests = new List<SavedChestData>();

        // Yerga o'rnatilgan tikanli himoya tuzoqlari:
        public List<SavedTrapData> placedTraps = new List<SavedTrapData>();

        // O'rnatilgan qo'riqlash mash'alalari:
        public int standingTorchCount = 0;
        public List<SavedTorchData> standingTorches = new List<SavedTorchData>();

        // Uylar devori va chetiga yopishtirilgan kichik mash'alalar:
        public int wallTorchCount = 0;
        public List<SavedWallTorchData> wallTorches = new List<SavedWallTorchData>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject go = new GameObject("IslandSaveSystem");
        go.AddComponent<IslandSaveSystem>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    void Update()
    {
        // O'yin ketayotganda fonda har 3 daqiqada avtomatik saqlash (faqat o'yinchi avval saqlagan bo'lsa):
        if (IslandDemoMenuManager.Instance != null && IslandDemoMenuManager.Instance.currentState == IslandDemoMenuManager.MenuState.Playing)
        {
            autoSaveTimer -= Time.unscaledDeltaTime;
            if (autoSaveTimer <= 0f)
            {
                autoSaveTimer = 180f;
                if (HasSavedGame())
                {
                    SaveGame(false); // Sokin fonda saqlash
                }
            }
        }
    }

    private static string GetSaveFilePath()
    {
        return Path.Combine(Application.persistentDataPath, SAVE_FILE_NAME);
    }

    /// <summary>
    /// Avval saqlangan o'yin mavjudmi?
    /// </summary>
    public static bool HasSavedGame()
    {
        string path = GetSaveFilePath();
        if (IsNonEmptyFile(path) || IsNonEmptyFile(path + ".bak")) return true;
        return PlayerPrefs.GetInt(PREFS_HAS_SAVE_KEY, 0) == 1 && PlayerPrefs.HasKey(PREFS_SAVE_KEY);
    }

    /// <summary>
    /// Asosiy menyuda saqlangan o'yin haqida qisqacha ma'lumot:
    /// </summary>
    public static string GetShortSummary()
    {
        SaveData data = LoadDataFromStorage();
        if (data == null) return "";
        string timeStr = data.timeOfDay > 0f
            ? Loc.FormatTimeString(data.timeOfDay)
            : Loc.T("07:30 (Tong)", "07:30 (Dawn)", "07:30 (Рассвет)");
        return $"{timeStr} | HP {data.playerHealth} | {Loc.T("Oltin", "Gold", "Золото")}: {data.goldCoins} | {Loc.T("Yog'och", "Wood", "Дерево")}: {data.woodCount}";
    }

    /// <summary>
    /// Saqlangan o'yin sanasi:
    /// </summary>
    public static string GetSaveDateString()
    {
        SaveData data = LoadDataFromStorage();
        if (data == null) return "";
        return data.saveDateFormatted;
    }

    private static bool IsNonEmptyFile(string p)
    {
        try
        {
            FileInfo fi = new FileInfo(p);
            return fi.Exists && fi.Length > 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static SaveData TryParseSaveFile(string p)
    {
        try
        {
            if (!File.Exists(p)) return null;
            string json = File.ReadAllText(p);
            if (string.IsNullOrWhiteSpace(json)) return null;
            return JsonUtility.FromJson<SaveData>(json);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[IslandSaveSystem] Save fayl o'qilmadi (" + Path.GetFileName(p) + "): " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Atomik saqlash: avval .tmp ga yozadi, so'ng File.Replace (eski save .bak ga zaxiralanadi) yoki File.Move.
    /// Yozish paytida o'yin o'chib qolsa ham asosiy save buzilmaydi.
    /// </summary>
    private static void WriteSaveFileAtomically(string path, string json)
    {
        string tmpPath = path + ".tmp";
        string bakPath = path + ".bak";

        File.WriteAllText(tmpPath, json);

        if (File.Exists(path))
        {
            try
            {
                File.Replace(tmpPath, path, bakPath, true);
            }
            catch (Exception)
            {
                // Zaxira usul: avval joriy save'ni .bak ga nusxalash, keyin .tmp ni ustiga yozish.
                File.Copy(path, bakPath, true);
                File.Copy(tmpPath, path, true);
                File.Delete(tmpPath);
            }
        }
        else
        {
            File.Move(tmpPath, path);
        }
    }

    private static SaveData LoadDataFromStorage()
    {
        try
        {
            string path = GetSaveFilePath();

            SaveData data = TryParseSaveFile(path);
            if (data != null) return data;

            // Asosiy save buzilgan yoki yo'q bo'lsa — .bak zaxira nusxadan tiklash:
            data = TryParseSaveFile(path + ".bak");
            if (data != null)
            {
                Debug.LogWarning("[IslandSaveSystem] Asosiy save buzilgan — .bak zaxira nusxadan tiklandi.");
                return data;
            }

            if (PlayerPrefs.HasKey(PREFS_SAVE_KEY))
            {
                string json = PlayerPrefs.GetString(PREFS_SAVE_KEY);
                if (!string.IsNullOrEmpty(json))
                {
                    return JsonUtility.FromJson<SaveData>(json);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[IslandSaveSystem] Save data o'qishda xatolik: " + ex.Message);
        }
        return null;
    }

    /// <summary>
    /// O'yinni to'liq saqlash:
    /// </summary>
    public static bool SaveGame(bool showNotification = true)
    {
        try
        {
            if (IslandDreamArenaSystem.IsDreamActive) return false;

            FirstPersonPlayerController player = FirstPersonPlayerController.Instance ?? UnityEngine.Object.FindAnyObjectByType<FirstPersonPlayerController>();
            if (player == null) return false;

            SaveData data = new SaveData();
            data.saveDateFormatted = DateTime.Now.ToString("dd.MM.yyyy HH:mm");

            // 1. O'yinchi holati:
            Vector3 pos = player.transform.position;
            data.posX = pos.x;
            data.posY = pos.y;
            data.posZ = pos.z;
            data.rotY = player.transform.eulerAngles.y;

            data.playerHealth = player.playerHealth;
            data.maxPlayerHealth = player.maxPlayerHealth;
            data.goldCoins = player.goldCoins;
            data.woodCount = player.woodCount;
            data.stoneCount = player.stoneCount;
            data.fishCount = player.fishCount;
            data.rawMeatCount = player.rawMeatCount;
            data.healingHerbs = player.healingHerbs;
            data.axeBonusDamage = player.axeBonusDamage;
            data.titansDefeated = player.titansDefeated;
            data.monstersDefeated = player.monstersDefeated;
            data.backpackLevel = player.backpackLevel;
            data.isDogTamedByFish = HermitCompanionDog.Instance != null && HermitCompanionDog.Instance.isTamedByFish;
            data.hasFlint = player.hasFlint;
            data.hasAxe = player.hasAxe;
            data.hasTorch = player.hasTorch;
            data.isTorchLit = player.isTorchLit;
            data.torchBurnRemaining = player.torchBurnRemaining;
            data.hasRestedInCabin = player.hasRestedInShipCabin;
            data.hasVisitedVillage = player.hasVisitedVillage;
            data.hasWatchedHermitCinematic = (HermitIntroCinematic.Instance != null && HermitIntroCinematic.Instance.hasPlayedIntro) || (PlayerPrefs.GetInt("HermitCinematicWatched", 0) == 1);

            // 2. Qurollar:
            if (IslandWeaponAndCraftSystem.Instance != null)
            {
                data.spearCount = IslandWeaponAndCraftSystem.Instance.spearCount;
                data.trapCount = IslandWeaponAndCraftSystem.Instance.trapCount;
            }
            if (PlayerParachuteSystem.Instance != null)
            {
                data.parachuteSpeedLevel = PlayerParachuteSystem.Instance.parachuteSpeedLevel;
                data.hasParachutePacked = PlayerParachuteSystem.Instance.hasParachutePacked;
                data.parachuteCount = PlayerParachuteSystem.Instance.parachuteCount;
            }
            if (IslandHotAirBalloon.Instance != null)
            {
                data.balloonSpeedLevel = IslandHotAirBalloon.Instance.balloonSpeedLevel;
            }

            // 3. Suv chelagi:
            if (IslandWaterBucketSystem.Instance != null)
            {
                data.hasBucket = IslandWaterBucketSystem.Instance.hasBucket;
                data.waterCharges = IslandWaterBucketSystem.Instance.waterCharges;
                data.bucketCapacityLevel = IslandWaterBucketSystem.Instance.bucketCapacityLevel;
            }

            // 4. Sutka vaqti va ob-havo:
            if (DayNightAtmosphereController.Instance != null)
            {
                data.timeOfDay = DayNightAtmosphereController.Instance.timeOfDay;
            }
            if (IslandWeatherSystem.Instance != null)
            {
                data.weatherType = (int)IslandWeatherSystem.Instance.CurrentWeather;
            }

            // 5. Kvestlar:
            if (IslandQuestSystem.Instance != null)
            {
                data.questStageIndex = IslandQuestSystem.Instance.currentStageIndex;
                var qList = IslandQuestSystem.Instance.quests;
                if (qList != null)
                {
                    data.questsCompleted = new bool[qList.Count];
                    for (int i = 0; i < qList.Count; i++)
                    {
                        data.questsCompleted[i] = qList[i].isCompleted;
                    }
                }
            }

            // 5.5 Hayotiy ko'rsatkichlar va kundalik xatlari:
            if (IslandSurvivalVitals.Instance != null)
            {
                data.hunger = IslandSurvivalVitals.Instance.hunger;
                data.thirst = IslandSurvivalVitals.Instance.thirst;
                data.cookedFishCount = IslandSurvivalVitals.Instance.cookedFishCount;
                data.cookedMeatCount = IslandSurvivalVitals.Instance.cookedMeatCount;
                data.nightCount = IslandSurvivalVitals.Instance.nightCount;
            }
            if (IslandMysteryAndFinale.Instance != null)
            {
                data.notesReadCount = IslandMysteryAndFinale.Instance.notesReadCount;
            }
            if (IslandDreamArenaSystem.Instance != null)
            {
                data.dreamMemoriesUnlocked = IslandDreamArenaSystem.Instance.dreamMemoriesUnlocked;
            }

            // 6. Qurilgan uylar va devorlar:
            if (IslandBaseBuildingSystem.Instance != null)
            {
                var pieces = IslandBaseBuildingSystem.Instance.GetPlacedPieces();
                if (pieces != null)
                {
                    for (int i = 0; i < pieces.Count; i++)
                    {
                        var p = pieces[i];
                        if (p == null) continue;
                        SavedPieceData sp = new SavedPieceData
                        {
                            pieceType = (int)p.pieceType,
                            px = p.transform.position.x,
                            py = p.transform.position.y,
                            pz = p.transform.position.z,
                            rx = p.transform.rotation.x,
                            ry = p.transform.rotation.y,
                            rz = p.transform.rotation.z,
                            rw = p.transform.rotation.w
                        };
                        data.pieces.Add(sp);
                    }
                }
            }

            // 7. Saqlash sandiqlari:
            var chests = IslandCargoStorage.AllStorageBoxes;
            if (chests != null)
            {
                for (int i = 0; i < chests.Count; i++)
                {
                    var c = chests[i];
                    if (c == null) continue;
                    SavedChestData sc = new SavedChestData
                    {
                        px = c.transform.position.x,
                        py = c.transform.position.y,
                        pz = c.transform.position.z,
                        hasPos = true,
                        isGrandChest = c.isHermitHouseGrandChest,
                        wood = c.storedWood,
                        stone = c.storedStone,
                        gold = c.storedGold,
                        fish = c.storedFish,
                        rawFish = c.storedRawFish,
                        rawMeat = c.storedRawMeat,
                        cookedMeat = c.storedCookedMeat,
                        herbs = c.storedHerbs,
                        spears = c.storedSpears,
                        traps = c.storedTraps,
                        standingTorches = c.storedStandingTorches,
                        wallTorches = c.storedWallTorches,
                        hasBucket = c.hasStoredBucket,
                        bucketWater = c.storedBucketWater,
                        bucketLevel = c.storedBucketLevel
                    };
                    data.chests.Add(sc);
                }
            }

            // 7.5 O'rnatilgan qo'riqlash mash'alalari:
            if (IslandStandingTorchSystem.Instance != null)
            {
                data.standingTorchCount = IslandStandingTorchSystem.Instance.torchInventoryCount;
                for (int i = 0; i < IslandStandingTorchSystem.AllPlacedTorches.Count; i++)
                {
                    StandingPerimeterTorch st = IslandStandingTorchSystem.AllPlacedTorches[i];
                    if (st == null) continue;
                    data.standingTorches.Add(new SavedTorchData
                    {
                        px = st.transform.position.x,
                        py = st.transform.position.y,
                        pz = st.transform.position.z
                    });
                }

                data.wallTorchCount = IslandStandingTorchSystem.Instance.wallTorchInventoryCount;
                for (int i = 0; i < IslandStandingTorchSystem.AllPlacedWallTorches.Count; i++)
                {
                    WallMountedTorch wt = IslandStandingTorchSystem.AllPlacedWallTorches[i];
                    if (wt == null) continue;
                    data.wallTorches.Add(new SavedWallTorchData
                    {
                        px = wt.transform.position.x,
                        py = wt.transform.position.y,
                        pz = wt.transform.position.z,
                        nx = wt.wallNormal.x,
                        ny = wt.wallNormal.y,
                        nz = wt.wallNormal.z
                    });
                }
            }

            // 7.6 Yerga o'rnatilgan tuzoqlar:
            var placedTraps = IslandWeaponAndCraftSystem.GetActiveTraps();
            for (int i = 0; i < placedTraps.Count; i++)
            {
                IslandSpikeTrap trap = placedTraps[i];
                if (trap == null) continue;
                Transform tt = trap.transform;
                data.placedTraps.Add(new SavedTrapData
                {
                    px = tt.position.x, py = tt.position.y, pz = tt.position.z,
                    rx = tt.rotation.x, ry = tt.rotation.y, rz = tt.rotation.z, rw = tt.rotation.w,
                    remainingUses = trap.RemainingUses,
                    lifetime = trap.RemainingLifetime
                });
            }

            // Qisqa xulosa:
            string timeStr = DayNightAtmosphereController.Instance != null ? DayNightAtmosphereController.Instance.GetFormattedTimeString() : Loc.T("Kunduz", "Day", "День");
            data.summaryText = $"{timeStr} | HP {data.playerHealth} | {data.goldCoins} | {data.woodCount}";

            // Faylga va PlayerPrefs'ga yozish:
            string json = JsonUtility.ToJson(data, true);
            string path = GetSaveFilePath();
            try
            {
                WriteSaveFileAtomically(path, json);
            }
            catch (Exception fileEx)
            {
                Debug.LogWarning("[IslandSaveSystem] Faylga atomik yozishda xatolik (PlayerPrefs zaxirasi saqlandi): " + fileEx.Message);
            }

            PlayerPrefs.SetString(PREFS_SAVE_KEY, json);
            PlayerPrefs.SetInt(PREFS_HAS_SAVE_KEY, 1);
            PlayerPrefs.Save();

            if (showNotification)
            {
                player.ShowNotification(
                    Loc.T("<color=#7CFC00>💾 <b>O'YIN MUVAFFAQIYATLI SAQLANDI!</b></color>",
                          "<color=#7CFC00>💾 <b>GAME SAVED SUCCESSFULLY!</b></color>",
                          "<color=#7CFC00>💾 <b>ИГРА УСПЕШНО СОХРАНЕНА!</b></color>"), 3.0f);
            }
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError("[IslandSaveSystem] O'yinni saqlashda xatolik: " + ex);
            return false;
        }
    }

    /// <summary>
    /// Saqlangan o'yinni yuklab o'yinni davom ettirish:
    /// </summary>
    public static bool LoadGame()
    {
        try
        {
            SaveData data = LoadDataFromStorage();
            if (data == null)
            {
                Debug.LogWarning("[IslandSaveSystem] Yuklash uchun saqlangan ma'lumot topilmadi!");
                return false;
            }

            FirstPersonPlayerController player = FirstPersonPlayerController.Instance ?? UnityEngine.Object.FindAnyObjectByType<FirstPersonPlayerController>();
            if (player == null) return false;

            // Kema sayohati intro kinematikasini boshqarish:
            if (data.posZ > 1400f)
            {
                // Agar saqlash paytida o'yinchi ochiq dengizdagi kemada bo'lgan bo'lsa, sayohat va bo'ron davom etadi:
                player.isOnShipDeck = true;
                player.isIntroCutsceneActive = false;
                if (ShipwreckIntroManager.Instance != null)
                {
                    ShipwreckIntroManager.Instance.StartIntroVoyage();
                }
            }
            else
            {
                // Agar o'yinchi orolda bo'lsa, kema rifda to'xtab turadi:
                if (ShipwreckIntroManager.Instance != null)
                {
                    ShipwreckIntroManager.Instance.SetShipGroundedOnBeach();
                }
                player.isIntroCutsceneActive = false;
                player.isOnShipDeck = false;
            }

            // 1. O'yinchi koordinatasini aniq saqlangan joyiga tiklash:
            CharacterController cc = player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            player.transform.position = new Vector3(data.posX, data.posY, data.posZ);
            player.transform.rotation = Quaternion.Euler(0f, data.rotY, 0f);
            Physics.SyncTransforms();

            if (cc != null) cc.enabled = true;
            player.velocity = Vector3.zero;

            // 2. Resurslar va ko'rsatkichlar:
            player.maxPlayerHealth = Mathf.Max(200, data.maxPlayerHealth);
            if (data.maxPlayerHealth > 0 && data.maxPlayerHealth <= 100 && data.playerHealth > 0)
            {
                player.playerHealth = Mathf.Clamp(data.playerHealth * 2, 1, player.maxPlayerHealth);
            }
            else
            {
                player.playerHealth = Mathf.Clamp(data.playerHealth > 0 ? data.playerHealth : player.maxPlayerHealth, 1, player.maxPlayerHealth);
            }
            player.goldCoins = data.goldCoins;
            player.woodCount = data.woodCount;
            player.stoneCount = data.stoneCount;
            player.fishCount = data.fishCount;
            player.rawMeatCount = data.rawMeatCount;
            player.healingHerbs = data.healingHerbs;
            player.axeBonusDamage = data.axeBonusDamage;
            player.titansDefeated = data.titansDefeated;
            player.monstersDefeated = data.monstersDefeated;
            player.backpackLevel = Mathf.Clamp(data.backpackLevel > 0 ? data.backpackLevel : 1, 1, 4);
            if (HermitCompanionDog.Instance != null)
            {
                HermitCompanionDog.Instance.isTamedByFish = data.isDogTamedByFish;
            }
            player.hasFlint = data.hasFlint;
            player.hasTorch = data.hasTorch;
            player.isTorchLit = data.hasTorch && data.isTorchLit;
            player.torchBurnRemaining = (data.torchBurnRemaining >= 0f)
                ? data.torchBurnRemaining
                : (data.hasTorch ? player.torchMaxBurnSeconds : 0f);
            if (player.torchBurnRemaining <= 0f) player.isTorchLit = false;
            player.SyncTorchVisualFlameState();
            player.hasRestedInShipCabin = data.hasRestedInCabin;
            player.hasVisitedVillage = data.hasVisitedVillage;

            // Boltani qo'lga berish (hech qachon to'nkadagi xom Axes_low FBX meshini to'g'ridan-to'g'ri qo'lga bermaymiz):
            if (data.hasAxe)
            {
                player.hasAxe = true;
                if (IslandHermitCamp.Instance != null)
                {
                    IslandHermitCamp.Instance.OnAxePickedUp();
                }
                if (player.survivalAxeObj == null)
                {
                    GameObject newAxe = SurvivalAxe.CreateSurvivalAxeObject();
                    if (newAxe != null)
                    {
                        player.EquipAxeToHand(newAxe);
                    }
                }
                else
                {
                    player.EquipAxeToHand(player.survivalAxeObj);
                }
            }
            else
            {
                player.hasAxe = false;
                if (player.survivalAxeObj != null)
                {
                    UnityEngine.Object.Destroy(player.survivalAxeObj);
                    player.survivalAxeObj = null;
                    player.survivalAxeComponent = null;
                }
                if (IslandHermitCamp.Instance != null)
                {
                    IslandHermitCamp.Instance.EnsureChoppingStumpAxe();
                }
            }

            // 3. Qurollar:
            if (IslandWeaponAndCraftSystem.Instance != null)
            {
                IslandWeaponAndCraftSystem.Instance.spearCount = data.spearCount;
                IslandWeaponAndCraftSystem.Instance.trapCount = data.trapCount;
            }
            if (PlayerParachuteSystem.Instance != null)
            {
                PlayerParachuteSystem.Instance.parachuteSpeedLevel = Mathf.Clamp(data.parachuteSpeedLevel <= 0 ? 1 : data.parachuteSpeedLevel, 1, 4);
                PlayerParachuteSystem.Instance.hasParachutePacked = data.hasParachutePacked;
                PlayerParachuteSystem.Instance.parachuteCount = Mathf.Max(0, data.parachuteCount);
                PlayerParachuteSystem.Instance.ApplySpeedLevelStats();
            }
            if (IslandHotAirBalloon.Instance != null)
            {
                IslandHotAirBalloon.Instance.balloonSpeedLevel = Mathf.Clamp(data.balloonSpeedLevel <= 0 ? 1 : data.balloonSpeedLevel, 1, 4);
                IslandHotAirBalloon.Instance.ApplySpeedLevelStats();
            }

            // 4. Suv chelagi:
            if (IslandWaterBucketSystem.Instance != null)
            {
                IslandWaterBucketSystem.Instance.RestoreBucketState(data.hasBucket, data.bucketCapacityLevel, data.waterCharges);
            }

            // 5. Sutka vaqti va ob-havo:
            if (DayNightAtmosphereController.Instance != null && data.timeOfDay > 0f)
            {
                DayNightAtmosphereController.Instance.timeOfDay = data.timeOfDay;
            }
            if (IslandWeatherSystem.Instance != null)
            {
                IslandWeatherSystem.Instance.SetWeather((IslandWeatherSystem.WeatherType)Mathf.Clamp(data.weatherType, 0, 3), true, false);
            }

            // 5.1 Oqsoqol kinematikasi holatini tiklash:
            if (data.hasWatchedHermitCinematic || PlayerPrefs.GetInt("HermitCinematicWatched", 0) == 1)
            {
                PlayerPrefs.SetInt("HermitCinematicWatched", 1);
                PlayerPrefs.Save();
                if (HermitIntroCinematic.Instance != null)
                {
                    HermitIntroCinematic.Instance.hasPlayedIntro = true;
                }
            }

            // 6. Kvestlar:
            if (IslandQuestSystem.Instance != null)
            {
                IslandQuestSystem.Instance.RestoreQuestState(data.questsCompleted, data.questStageIndex, data.titansDefeated);
            }

            // 6.5 Hayotiy ko'rsatkichlar va kundalik xatlari:
            if (IslandSurvivalVitals.Instance != null)
            {
                IslandSurvivalVitals.Instance.hunger = Mathf.Clamp(data.hunger, 0f, 100f);
                IslandSurvivalVitals.Instance.thirst = Mathf.Clamp(data.thirst, 0f, 100f);
                IslandSurvivalVitals.Instance.cookedFishCount = Mathf.Max(0, data.cookedFishCount);
                IslandSurvivalVitals.Instance.cookedMeatCount = Mathf.Max(0, data.cookedMeatCount);
                IslandSurvivalVitals.Instance.nightCount = Mathf.Max(0, data.nightCount);
                IslandSurvivalVitals.Instance.isBloodMoon = false;
            }
            if (IslandMysteryAndFinale.Instance != null)
            {
                IslandMysteryAndFinale.Instance.notesReadCount = Mathf.Max(0, data.notesReadCount);
            }
            IslandDreamArenaSystem.EnsureExists().dreamMemoriesUnlocked = Mathf.Max(0, data.dreamMemoriesUnlocked);

            // 7. Qurilgan uylar va devorlarni tiklash:
            if (IslandBaseBuildingSystem.Instance != null && data.pieces != null && data.pieces.Count > 0)
            {
                IslandBaseBuildingSystem.Instance.ClearAllPlacedPieces();
                for (int i = 0; i < data.pieces.Count; i++)
                {
                    var p = data.pieces[i];
                    Vector3 piecePos = new Vector3(p.px, p.py, p.pz);
                    Quaternion pieceRot = new Quaternion(p.rx, p.ry, p.rz, p.rw);
                    IslandBaseBuildingSystem.Instance.RestorePiece((IslandBaseBuildingSystem.PieceType)p.pieceType, piecePos, pieceRot);
                }
            }

            // 8. Sandiqlarni tiklash (indeksga emas, pozitsiya yaqinligi bo'yicha moslab; eski save'lar bilan mos):
            if (data.chests != null && data.chests.Count > 0)
            {
                var chests = IslandCargoStorage.AllStorageBoxes;
                var matchedChests = new HashSet<IslandCargoStorage>();
                for (int i = 0; i < data.chests.Count; i++)
                {
                    var sc = data.chests[i];
                    var c = FindChestForSave(sc, i, chests, matchedChests);
                    if (c == null) continue;
                    matchedChests.Add(c);

                    c.storedWood = Mathf.Max(0, sc.wood);
                    c.storedStone = Mathf.Max(0, sc.stone);
                    c.storedGold = Mathf.Max(0, sc.gold);
                    c.storedFish = Mathf.Max(0, sc.fish);
                    c.storedRawFish = Mathf.Max(0, sc.rawFish);
                    c.storedRawMeat = Mathf.Max(0, sc.rawMeat);
                    c.storedCookedMeat = Mathf.Max(0, sc.cookedMeat);
                    c.storedHerbs = Mathf.Max(0, sc.herbs);
                    c.storedSpears = Mathf.Max(0, sc.spears);
                    c.storedTraps = Mathf.Max(0, sc.traps);
                    c.storedStandingTorches = Mathf.Max(0, sc.standingTorches);
                    c.storedWallTorches = Mathf.Max(0, sc.wallTorches);

                    bool playerAlreadyCarriesBucket = (IslandWaterBucketSystem.Instance != null && IslandWaterBucketSystem.Instance.hasBucket);
                    c.hasStoredBucket = sc.hasBucket && !playerAlreadyCarriesBucket;
                    c.storedBucketWater = Mathf.Max(0, sc.bucketWater);
                    c.storedBucketLevel = Mathf.Clamp(sc.bucketLevel <= 0 ? 1 : sc.bucketLevel, 1, 3);
                    c.MarkDirty();
                }
            }

            // 8.2 O'rnatilgan tuzoqlarni tiklash:
            if (IslandWeaponAndCraftSystem.Instance != null)
            {
                IslandWeaponAndCraftSystem.Instance.ClearAllPlacedTraps();
                if (data.placedTraps != null)
                {
                    for (int i = 0; i < data.placedTraps.Count; i++)
                    {
                        SavedTrapData td = data.placedTraps[i];
                        IslandWeaponAndCraftSystem.Instance.RestorePlacedTrap(
                            new Vector3(td.px, td.py, td.pz),
                            new Quaternion(td.rx, td.ry, td.rz, td.rw),
                            td.remainingUses,
                            td.lifetime);
                    }
                }
            }

            // 8.5 Qo'riqlash mash'alalarini tiklash:
            if (IslandStandingTorchSystem.Instance != null)
            {
                IslandStandingTorchSystem.Instance.ClearAllPlacedTorches();
                IslandStandingTorchSystem.Instance.torchInventoryCount = Mathf.Max(0, data.standingTorchCount);
                if (data.standingTorches != null)
                {
                    for (int i = 0; i < data.standingTorches.Count; i++)
                    {
                        SavedTorchData td = data.standingTorches[i];
                        IslandStandingTorchSystem.Instance.SpawnStandingTorchAt(new Vector3(td.px, td.py, td.pz));
                    }
                }
                IslandStandingTorchSystem.Instance.wallTorchInventoryCount = Mathf.Max(0, data.wallTorchCount);
                if (data.wallTorches != null)
                {
                    for (int i = 0; i < data.wallTorches.Count; i++)
                    {
                        SavedWallTorchData wtd = data.wallTorches[i];
                        IslandStandingTorchSystem.Instance.SpawnWallTorchAt(
                            new Vector3(wtd.px, wtd.py, wtd.pz),
                            new Vector3(wtd.nx, wtd.ny, wtd.nz));
                    }
                }
            }

            player.ApplyActiveHotbarSlot();

            // Menyu holatini o'yin rejimiga o'tkazish:
            if (IslandDemoMenuManager.Instance != null)
            {
                IslandDemoMenuManager.Instance.SetMenuState(IslandDemoMenuManager.MenuState.Playing);
            }

            player.ShowNotification(
                Loc.T("<color=#7CFC00>✅ <b>SAQLANGAN O'YIN YUKLANDI!</b> Omon qolishni davom eting!</color>",
                      "<color=#7CFC00>✅ <b>SAVED GAME LOADED!</b> Continue surviving!</color>",
                      "<color=#7CFC00>✅ <b>СОХРАНЕНИЕ ЗАГРУЖЕНО!</b> Продолжайте выживание!</color>"), 4.0f);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError("[IslandSaveSystem] O'yinni yuklashda xatolik: " + ex);
            return false;
        }
    }

    /// <summary>
    /// Saqlangan sandiqqa mos sahnadagi sandiqni topish: avval pozitsiya yaqinligi bo'yicha,
    /// koordinatasiz eski save'larda esa eski usul (indeks) bo'yicha.
    /// </summary>
    private static IslandCargoStorage FindChestForSave(SavedChestData sc, int index, List<IslandCargoStorage> chests, HashSet<IslandCargoStorage> matched)
    {
        bool hasCoords = sc.hasPos || (Mathf.Abs(sc.px) + Mathf.Abs(sc.py) + Mathf.Abs(sc.pz)) > 0.01f;
        if (hasCoords)
        {
            Vector3 savedPos = new Vector3(sc.px, sc.py, sc.pz);
            IslandCargoStorage best = null;
            float bestSqr = float.MaxValue;
            for (int k = 0; k < chests.Count; k++)
            {
                var cand = chests[k];
                if (cand == null || matched.Contains(cand)) continue;
                if (sc.hasPos && cand.isHermitHouseGrandChest != sc.isGrandChest) continue;
                float sqr = (cand.transform.position - savedPos).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = cand;
                }
            }
            if (best != null && (bestSqr <= 144f || (sc.isGrandChest && best.isHermitHouseGrandChest)))
            {
                return best;
            }
        }

        // Eski save'lar (hasPos yo'q): oldingi indeks bo'yicha moslash:
        if (!sc.hasPos && index >= 0 && index < chests.Count)
        {
            var legacy = chests[index];
            if (legacy != null && !matched.Contains(legacy)) return legacy;
        }
        return null;
    }

    private static void SafeStep(string label, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Debug.LogError($"[IslandSaveSystem] StartNewGame ({label}): {ex}");
        }
    }

    /// <summary>
    /// Yangi o'yinni boshlash (boshidan o'ynash):
    /// - Saqlangan o'yinni tozalaydi va o'yinchini boshlang'ich sohilga yangi inventar bilan qo'yadi.
    /// </summary>
    public static void StartNewGame()
    {
        DeleteSave();

        FirstPersonPlayerController player = FirstPersonPlayerController.Instance ?? UnityEngine.Object.FindAnyObjectByType<FirstPersonPlayerController>();
        if (player != null)
        {
            CharacterController cc = player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            // Boshlang'ich sohil koordinatasi:
            Vector3 beachPos = (ShipwreckIntroManager.Instance != null) ? ShipwreckIntroManager.Instance.beachWakePos : new Vector3(785f, 3.6f, 1075f);
            player.transform.position = beachPos;
            player.transform.rotation = Quaternion.Euler(0f, 0f, 0f);

            if (cc != null) cc.enabled = true;

            // Boshlang'ich resurslar:
            player.playerHealth = 200;
            player.maxPlayerHealth = 200;
            player.goldCoins = 0; // Boshida 0 tilla tanga (orolni qidirib topiladi yoki resurs sotiladi)
            player.woodCount = 0;
            player.stoneCount = 0;
            player.fishCount = 0;
            player.rawMeatCount = 0;
            player.healingHerbs = 0;
            player.axeBonusDamage = 0;
            player.titansDefeated = 0;
            player.monstersDefeated = 0;
            player.backpackLevel = 1;
            if (HermitCompanionDog.Instance != null)
            {
                HermitCompanionDog.Instance.isTamedByFish = false;
                HermitCompanionDog.Instance.isFollowingPlayer = false;
                HermitCompanionDog.Instance.isRidingBalloon = false;
            }
            player.hasFlint = false;
            player.hasAxe = false;
            player.heldObject = null;
            if (player.survivalAxeObj != null)
            {
                UnityEngine.Object.Destroy(player.survivalAxeObj);
                player.survivalAxeObj = null;
                player.survivalAxeComponent = null;
            }
            if (IslandHermitCamp.Instance != null)
            {
                IslandHermitCamp.Instance.EnsureChoppingStumpAxe();
            }
            player.hasTorch = false;
            player.isTorchLit = false;
            player.torchBurnRemaining = 0f;
            player.SyncTorchVisualFlameState();
            player.EnsureSurvivalResources();
            player.hasRestedInShipCabin = false;
            player.hasVisitedVillage = false;
            player.currentOxygen = player.maxOxygen;
            player.velocity = Vector3.zero;

            // Qurollarni yangilash (kema halokatidan keyin bo'sh cho'ntak!):
            if (IslandWeaponAndCraftSystem.Instance != null)
            {
                IslandWeaponAndCraftSystem.Instance.spearCount = 0;
                IslandWeaponAndCraftSystem.Instance.trapCount = 0;
                IslandWeaponAndCraftSystem.Instance.ClearAllPlacedTraps();
            }
            if (IslandDreamArenaSystem.Instance != null)
            {
                IslandDreamArenaSystem.Instance.ResetMemoriesForNewGame();
            }
            if (IslandHotAirBalloon.Instance != null)
            {
                SafeStep("HotAirBalloon", () => IslandHotAirBalloon.Instance.ResetBalloonForNewGame());
            }

            // Hayotiy ko'rsatkichlarni tiklash:
            if (IslandSurvivalVitals.Instance != null)
            {
                IslandSurvivalVitals.Instance.hunger = 100f;
                IslandSurvivalVitals.Instance.thirst = 100f;
                IslandSurvivalVitals.Instance.cookedFishCount = 0;
                IslandSurvivalVitals.Instance.cookedMeatCount = 0;
                IslandSurvivalVitals.Instance.nightCount = 0;
                IslandSurvivalVitals.Instance.isBloodMoon = false;
            }

            // Suv chelagi:
            if (IslandWaterBucketSystem.Instance != null)
            {
                SafeStep("WaterBucket", () => IslandWaterBucketSystem.Instance.ResetBucketForNewGame());
            }

            // Sutka vaqti va ob-havo:
            if (DayNightAtmosphereController.Instance != null)
            {
                DayNightAtmosphereController.Instance.timeOfDay = 7.5f; // Tong 07:30
            }
            if (IslandWeatherSystem.Instance != null)
            {
                SafeStep("Weather", () => IslandWeatherSystem.Instance.SetWeather(IslandWeatherSystem.WeatherType.Clear, true, false));
            }

            // Kvestlarni, Final va Menyu holatlarini to'liq yangilash:
            if (IslandQuestSystem.Instance != null)
            {
                SafeStep("Quests", () => IslandQuestSystem.Instance.ResetAllQuests());
            }
            if (IslandMysteryAndFinale.Instance != null)
            {
                SafeStep("Finale", () => IslandMysteryAndFinale.Instance.ResetFinaleState());
            }
            if (MountainZiplineSystem.Instance != null)
            {
                SafeStep("Beacon", () => MountainZiplineSystem.Instance.ResetBeaconState());
            }
            SafeStep("DroppedLogs", () => ChoppableTree.ClearAllDroppedLogs());
            if (IslandDemoMenuManager.Instance != null)
            {
                SafeStep("MenuFlags", () => IslandDemoMenuManager.Instance.ResetSessionFlags());
            }
            SafeStep("Hotbar", () => player.SelectHotbarItemType(FirstPersonPlayerController.HotbarItemType.EmptyHand));

            // Qurilgan uylarni va Chol/It holatini tozalash:
            if (IslandBaseBuildingSystem.Instance != null)
            {
                SafeStep("BaseBuilding", () => IslandBaseBuildingSystem.Instance.ClearAllPlacedPieces());
            }
            if (HermitAutonomousAI.Instance != null)
            {
                SafeStep("HermitShelter", () => HermitAutonomousAI.Instance.ResetShelterForNewGame());
            }
            if (IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.dogComponent != null)
            {
                SafeStep("DogShelter", () => IslandHermitCamp.Instance.dogComponent.ResetShelterForNewGame());
            }

            // Qo'riqlash mash'alalarini tozalash:
            if (IslandStandingTorchSystem.Instance != null)
            {
                SafeStep("StandingTorches", () =>
                {
                    IslandStandingTorchSystem.Instance.torchInventoryCount = 0;
                    IslandStandingTorchSystem.Instance.wallTorchInventoryCount = 0;
                    IslandStandingTorchSystem.Instance.ClearAllPlacedTorches();
                });
            }

            // Saqlash sandig'ini boshlang'ich holatiga qaytarish:
            SafeStep("StorageChests", () =>
            {
                for (int i = 0; i < IslandCargoStorage.AllStorageBoxes.Count; i++)
                {
                    if (IslandCargoStorage.AllStorageBoxes[i] != null)
                        IslandCargoStorage.AllStorageBoxes[i].ResetToStarterState();
                }
            });

            // Oqsoqol kinematikasini yangi o'yin uchun qayta yoqish:
            PlayerPrefs.SetInt("HermitCinematicWatched", 0);
            PlayerPrefs.Save();
            if (HermitIntroCinematic.Instance != null)
            {
                HermitIntroCinematic.Instance.hasPlayedIntro = false;
            }

            // Parashyut tizimini tozalash (boshida parashyut bo'lmaydi — faqat Oqsoqoldan olinadi):
            if (PlayerParachuteSystem.Instance != null)
            {
                SafeStep("Parachute", () =>
                {
                    PlayerParachuteSystem.Instance.parachuteCount = 0;
                    PlayerParachuteSystem.Instance.hasParachutePacked = false;
                    PlayerParachuteSystem.Instance.parachuteTier = 1;
                    PlayerParachuteSystem.Instance.parachuteSpeedLevel = 1;
                    PlayerParachuteSystem.Instance.ApplySpeedLevelStats();
                });
            }

            // Boshidan o'ynash — ochiq okeandagi KEMADAN boshlanadi (foydalanuvchi talabi: "kemadan boshlash"):
            if (ShipwreckIntroManager.Instance != null)
            {
                SafeStep("ShipwreckIntro", () => ShipwreckIntroManager.Instance.StartIntroVoyage());
            }
            else
            {
                beachPos = new Vector3(785f, 3.6f, 1075f);
                player.transform.position = beachPos;
                player.transform.rotation = Quaternion.identity;
                player.isIntroCutsceneActive = false;
                player.isOnShipDeck = false;
            }

            player.ShowNotification(
                Loc.T("<color=#FFE066>⛵ <b>KEMA SAYOHATI BOSHLANDI!</b> Ochiq okean uzra suzmoqdasiz...</color>",
                      "<color=#FFE066>⛵ <b>SEA VOYAGE BEGUN!</b> Sailing across the open ocean...</color>",
                      "<color=#FFE066>⛵ <b>МОРСКОЕ ПУТЕШЕСТВИЕ НАЧАЛОСЬ!</b> Вы плывёте по открытому океану...</color>"), 5.0f);
        }

        if (IslandDemoMenuManager.Instance != null)
        {
            IslandDemoMenuManager.Instance.SetMenuState(IslandDemoMenuManager.MenuState.Playing);
        }
    }

    /// <summary>
    /// Saqlangan o'yin faylini o'chirish:
    /// </summary>
    public static void DeleteSave()
    {
        try
        {
            string path = GetSaveFilePath();
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
            if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp");
            PlayerPrefs.DeleteKey(PREFS_SAVE_KEY);
            PlayerPrefs.SetInt(PREFS_HAS_SAVE_KEY, 0);
            PlayerPrefs.Save();
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[IslandSaveSystem] DeleteSave xatolik: " + ex.Message);
        }
    }
}
