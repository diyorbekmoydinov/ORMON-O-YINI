using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Orol Omon Qolish va Qochish Kvest Tizimi (Island Survival & Escape Quest System).
/// - 5 ta ketma-ket qiziqarli missiya va topshiriqlar.
/// - Ekranning yuqori o'ng burchagidagi qulay Kvest Paneli (Quest HUD).
/// - Topshiriq bajarilganda g'alaba ovozlari va ekrandagi yorqin xabarlar.
/// </summary>
public class IslandQuestSystem : MonoBehaviour
{
    public static IslandQuestSystem Instance { get; private set; }

    [System.Serializable]
    public class QuestStage
    {
        public int stageId;
        public string title;
        public string description;
        public string hint;
        public bool isCompleted;
    }

    [Header("Faol Kvestlar Ro'yxati")]
    public List<QuestStage> quests = new List<QuestStage>();
    public int currentStageIndex = 0;
    public bool showQuestHUD = true; // O'yinda kvestlar doimo o'yinchiga ko'rinib turishi uchun

    private GUIStyle headerStyle;
    private GUIStyle titleStyle;
    private GUIStyle descStyle;
    private GUIStyle hintStyle;
    private GUIStyle completedStyle;
    private Texture2D hudBgTex;
    private AudioSource questAudio;

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        InitializeQuests();
        SetupAudio();
    }

    public static void EnsureSystemAtRuntime()
    {
        if (Instance != null) return;
        GameObject qObj = GameObject.Find("Orol_Kvest_Tizimi");
        if (qObj == null) qObj = new GameObject("Orol_Kvest_Tizimi");
        if (qObj.GetComponent<IslandQuestSystem>() == null)
        {
            qObj.AddComponent<IslandQuestSystem>();
        }
    }

    void InitializeQuests()
    {
        quests.Clear();

        // 1-MISSIYA:
        quests.Add(new QuestStage
        {
            stageId = 1,
            title = Loc.T("1-QADAM: Orol Oqsoqolini Topish", "STEP 1: Find the Island Elder", "ШАГ 1: Найти Старейшину острова"),
            description = Loc.T("O'rmon ichidagi qadimiy yog'och uyni qidirib toping va oqsoqol bilan uchrashing.", "Find the ancient wooden cabin in the forest and meet the Elder.", "Найдите древнюю деревянную хижину в лесу и встретьтесь со Старейшиной."),
            hint = Loc.T("Kulbaga kirib [E] tugmasi orqali Oqsoqol bilan uchrashing. Zombilardan ehtiyot bo'ling!", "Enter the cabin and press [E] to talk to the Elder. Beware of zombies!", "Войдите в хижину и нажмите [E]. Остерегайтесь зомби!"),
            isCompleted = false
        });

        // 2-MISSIYA:
        quests.Add(new QuestStage
        {
            stageId = 2,
            title = Loc.T("2-QADAM: Omon Qolish Boltasini Olish", "STEP 2: Take the Survival Axe", "ШАГ 2: Взять топор выживания"),
            description = Loc.T("Oqsoqolning uyi oldidagi yog'och kundaga sanchilgan Omon Qolish Boltasini oling.", "Retrieve the Survival Axe embedded in the log stump outside the Elder's cabin.", "Заберите топор выживания из пня перед домом Старейшины."),
            hint = Loc.T("Kundaga suqilgan boltaga qarab [E] tugmasini bosing.", "Look at the axe in the stump and press [E].", "Посмотрите на топор в пне и нажмите [E]."),
            isCompleted = false
        });

        // 3-MISSIYA:
        quests.Add(new QuestStage
        {
            stageId = 3,
            title = Loc.T("3-QADAM: Tog' Cho'qqisiga Zipline Trosi", "STEP 3: Ride Zipline to Summit", "ШАГ 3: Зиплайн на вершину горы"),
            description = Loc.T("O'rmon etagidagi Zipline stansiyasini toping va po'lat tros orqali tog' cho'qqisiga chiqing.", "Find the Zipline base station by the woods and ride the steel cable to the mountain summit.", "Найдите станцию зиплайна у леса и поднимитесь на вершину горы."),
            hint = Loc.T("Stansiya platformasiga chiqib, [E] tugmasi bilan ko'tarilma dastagini ushlang.", "Step onto the platform and press [E] to grab the zipline handle.", "Встаньте на платформу и нажмите [E], чтобы зацепиться за трос."),
            isCompleted = false
        });

        // 4-MISSIYA:
        quests.Add(new QuestStage
        {
            stageId = 4,
            title = Loc.T("4-QADAM: Qutqaruv Mayoqini Yoqish", "STEP 4: Light the Rescue Beacon", "ШАГ 4: Зажечь спасательный маяк"),
            description = Loc.T("Tog' cho'qqisidagi qadimiy qutqaruv gulxanini yoqing va kemalarga signal yuboring.", "Light the ancient signal beacon on the summit to alert passing ships.", "Зажгите древний сигнальный маяк на вершине горы для кораблей."),
            hint = Loc.T("Mehrob ustidagi mayoqqa yaqinlashib [E] tugmasini bosing.", "Approach the stone brazier on the altar and press [E].", "Подойдите к каменному алтарю маяка и нажмите [E]."),
            isCompleted = false
        });

        // 5-MISSIYA:
        quests.Add(new QuestStage
        {
            stageId = 5,
            title = Loc.T("5-QADAM: Qutqaruv Kemasi Bilan Qochish", "STEP 5: Escape on Rescue Ship", "ШАГ 5: Сбежать на спасательном корабле"),
            description = Loc.T("Qutqaruv mayoqi yoqilgach, xaritada [M] orolning G'arbiy sohiliga kelgan Qutqaruv Kemasini toping!", "Once the beacon is lit, check the map [M] and reach the Rescue Ship on the West shore!", "Когда маяк зажжён, найдите на карте [M] корабль у западного берега!"),
            hint = Loc.T("G'arbiy sohildagi Qutqaruv Kemasiga borib [E] tugmasini bosing.", "Head to the Rescue Ship on the West shore and press [E] to board.", "Доберитесь до спасательного корабля на западном берегу и нажмите [E]."),
            isCompleted = false
        });

        if (HermitIntroCinematic.Instance != null && HermitIntroCinematic.Instance.hasPlayedIntro)
        {
            quests[0].isCompleted = true;
        }

        // Agar o'yinchida bolta allaqachon bo'lsa, 2-kvestni avtomatik yakunlash:
        FirstPersonPlayerController p = FirstPersonPlayerController.Instance;
        if (p != null && p.hasAxe)
        {
            quests[1].isCompleted = true;
        }

        RecomputeCurrentStageIndex();
    }

    private void RecomputeCurrentStageIndex()
    {
        currentStageIndex = quests.Count;
        for (int i = 0; i < quests.Count; i++)
        {
            if (!quests[i].isCompleted)
            {
                currentStageIndex = i;
                break;
            }
        }
    }

    public void ResetAllQuests()
    {
        currentStageIndex = 0;
        InitializeQuests();
        for (int i = 0; i < quests.Count; i++)
        {
            quests[i].isCompleted = false;
        }
        currentStageIndex = 0;
    }

    public void RestoreQuestState(bool[] completedFlags, int savedStageIdx, int savedTitans = 0)
    {
        if (quests == null || quests.Count == 0) InitializeQuests();

        for (int i = 0; i < quests.Count; i++)
        {
            if (completedFlags != null && i < completedFlags.Length)
            {
                quests[i].isCompleted = completedFlags[i];
            }
            else
            {
                quests[i].isCompleted = (i < savedStageIdx);
            }
        }

        RecomputeCurrentStageIndex();
    }

    void SetupAudio()
    {
        questAudio = gameObject.AddComponent<AudioSource>();
        questAudio.spatialBlend = 0f;
        questAudio.volume = 0.85f;
        questAudio.playOnAwake = false;
    }

    void Update()
    {
        // [Tab] tugmasi bilan Kvest HUD panelini ko'rsatish/yashirish:
        if (Input.GetKeyDown(KeyCode.Tab))
        {
            showQuestHUD = !showQuestHUD;
        }

        if (quests == null || quests.Count < 2) return;

        // 1-kvest tekshiruvi: Oqsoqol bilan uchrashilganmi?
        if (!quests[0].isCompleted)
        {
            HermitAutonomousAI hermit = HermitAutonomousAI.Instance;
            bool introDone = (HermitIntroCinematic.Instance != null && HermitIntroCinematic.Instance.hasPlayedIntro);
            if (introDone || (hermit != null && hermit.currentQuestIndex > 0))
            {
                CompleteQuestByIndex(0);
            }
        }

        // 2-kvest tekshiruvi: Bolta olinganmi?
        if (!quests[1].isCompleted)
        {
            FirstPersonPlayerController p = FirstPersonPlayerController.Instance;
            if (p != null && p.hasAxe)
            {
                CompleteQuestByIndex(1);
            }
        }
    }

    /// <summary>
    /// Oqsoqol bilan uchrashilganda chaqiriladi:
    /// </summary>
    public void OnHermitMet()
    {
        CompleteQuestByIndex(0);
    }

    /// <summary>
    /// Bolta olinganda chaqiriladi:
    /// </summary>
    public void OnAxeCollected()
    {
        CompleteQuestByIndex(1);
    }

    /// <summary>
    /// Zipline ishlatilganda chaqiriladi:
    /// </summary>
    public void OnZiplineUsed()
    {
        CompleteQuestByIndex(2);
    }

    /// <summary>
    /// Mayoq yoqilganda chaqiriladi:
    /// </summary>
    public void OnBeaconLit()
    {
        if (MountainZiplineSystem.Instance == null || !MountainZiplineSystem.Instance.enableRescueBeacon) return;
        CompleteQuestByIndex(3);
    }

    /// <summary>
    /// Paraplan parvozi boshlanganda:
    /// </summary>
    public void OnGliderFlightStarted()
    {
        // Parvoz davom etmoqda
    }

    /// <summary>
    /// Paraplan bilan xavfsiz qo'nganda chaqiriladi:
    /// </summary>
    public void OnGliderFlightCompleted()
    {
        CompleteQuestByIndex(4);
    }

    public static void GetLocalizedQuestText(int stageId, out string locTitle, out string locDesc, out string locHint)
    {
        switch (stageId)
        {
            case 1:
                locTitle = Loc.T("1-QADAM: Orol Oqsoqolini Topish", "STEP 1: Find the Island Hermit", "ШАГ 1: Найти Старейшину острова");
                locDesc = Loc.T("O'rmon ichidagi qadimiy yog'och uyni qidirib toping va oqsoqol bilan uchrashing.", "Find the timber cabin in the forest and meet the Hermit.", "Найдите деревянную хижину в лесу и познакомьтесь со Старейшиной.");
                locHint = Loc.T("Kulbaga kirib [E] tugmasi orqali Oqsoqol bilan uchrashing. Zombilardan ehtiyot bo'ling!", "Enter the cabin and press [E] to meet the Hermit. Watch out for zombies!", "Войдите в хижину и нажмите [E] у Старейшины. Остерегайтесь зомби!");
                break;
            case 2:
                locTitle = Loc.T("2-QADAM: Omon Qolish Boltasini Olish", "STEP 2: Claim the Survival Axe", "ШАГ 2: Взять топор выживания");
                locDesc = Loc.T("Oqsoqolning uyi oldidagi yog'och kundaga sanchilgan Omon Qolish Boltasini oling.", "Retrieve the Survival Axe embedded in the chopping block outside the Hermit's cabin.", "Заберите топор выживания, воткнутый в пень перед хижиной Старейшины.");
                locHint = Loc.T("Kundaga suqilgan boltaga qarab [E] tugmasini bosing.", "Aim at the axe on the stump and press [E].", "Посмотрите на топор в пне и нажмите [E].");
                break;
            case 3:
                locTitle = Loc.T("3-QADAM: Tog' Cho'qqisiga Zipline Trosi", "STEP 3: Ride Zipline to Mountain Peak", "ШАГ 3: Зиплайн на вершину горы");
                locDesc = Loc.T("O'rmon etagidagi Zipline stansiyasini toping va po'lat tros orqali tog' cho'qqisiga chiqing.", "Find the forest Zipline station and ride the steel cable to the mountain peak.", "Найдите станцию зиплайна у подножия и поднимитесь по тросу на вершину.");
                locHint = Loc.T("Stansiya platformasiga chiqib, [E] tugmasi bilan ko'tarilma dastagini ushlang.", "Step onto the wooden deck and press [E] to ride.", "Встаньте на платформу и нажмите [E], чтобы поехать.");
                break;
            case 4:
                locTitle = Loc.T("4-QADAM: Qutqaruv Mayoqini Yoqish", "STEP 4: Light Rescue Signal Beacon", "ШАГ 4: Зажечь сигнальный маяк");
                locDesc = Loc.T("Tog' cho'qqisidagi qadimiy qutqaruv gulxanini yoqing va kemalarga signal yuboring.", "Light the ancient beacon atop the mountain peak.", "Зажгите древний сигнальный костёр на вершине.");
                locHint = Loc.T("Mehrob ustidagi mayoqqa yaqinlashib [E] tugmasini bosing.", "Approach the stone brazier and press [E].", "Подойдите к алтарю маяка и нажмите [E].");
                break;
            default:
                locTitle = Loc.T("5-QADAM: Qutqaruv Kemasi Bilan Qochish", "STEP 5: Escape on Rescue Ship", "ШАГ 5: Спасение на корабле");
                locDesc = Loc.T("Qutqaruv mayoqi yoqilgach, xaritada [M] orolning G'arbiy sohiliga kelgan Qutqaruv Kemasini toping!", "Check [M] map to locate the Rescue Ship off the Western cove!", "Найдите на карте [M] спасательный корабль у западного берега!");
                locHint = Loc.T("G'arbiy sohildagi Qutqaruv Kemasiga borib [E] tugmasini bosing.", "Swim/reach the Rescue Ship and press [E] to board.", "Доберитесь до корабля и нажмите [E].");
                break;
        }
    }

    public void CompleteQuestByIndex(int index)
    {
        if (quests == null || index < 0 || index >= quests.Count) return;
        if (quests[index].isCompleted) return;

        quests[index].isCompleted = true;
        GetLocalizedQuestText(quests[index].stageId, out string completedTitle, out _, out _);

        // Tovush va ekrandagi xabar:
        PlayFanfareSound();
        FirstPersonPlayerController p = FirstPersonPlayerController.Instance;
        if (p != null)
        {
            p.ShowNotification(
                Loc.T($"<color=#FFD700>🏆 <b>MISSIYA BAJARILDI!</b>\n{completedTitle}</color>",
                      $"<color=#FFD700>🏆 <b>MISSION COMPLETED!</b>\n{completedTitle}</color>",
                      $"<color=#FFD700>🏆 <b>МИССИЯ ВЫПОЛНЕНА!</b>\n{completedTitle}</color>"), 4.5f);
        }

        RecomputeCurrentStageIndex();

        bool beaconEnabled = MountainZiplineSystem.Instance != null && MountainZiplineSystem.Instance.enableRescueBeacon;
        if (!beaconEnabled && currentStageIndex >= 3)
        {
            if (p != null)
            {
                p.ShowNotification(
                    Loc.T("<color=#00FF7F>🏔️ Hozirgi barcha kvestlar yakunlandi! Orolni erkin o'rganing, uy quring va xazinalar toping!</color>",
                          "<color=#00FF7F>🏔️ All current quests completed! Explore the island freely, build your base, and find treasures!</color>",
                          "<color=#00FF7F>🏔️ Все текущие задания выполнены! Свободно исследуйте остров, стройте базу и ищите сокровища!</color>"), 6.0f);
            }
            return;
        }

        if (currentStageIndex < quests.Count)
        {
            GetLocalizedQuestText(quests[currentStageIndex].stageId, out string nextTitle, out _, out _);
            StartCoroutine(ShowNextQuestDelayed(nextTitle, 3.0f));
        }
        else if (p != null)
        {
            p.ShowNotification(
                Loc.T("<color=#00FF7F>🎉 <b>BARCHA MISSIYALAR MUVAFFAQIYATLI YAKUNLANDI!</b> Siz orol qahramoniga aylandingiz — endi Qutqaruv Kemasiga chiqing!</color>",
                      "<color=#00FF7F>🎉 <b>ALL MISSIONS COMPLETE!</b> You conquered the island — board the Rescue Ship!</color>",
                      "<color=#00FF7F>🎉 <b>ВСЕ МИССИИ ЗАВЕРШЕНЫ!</b> Садитесь на спасательный корабль!</color>"), 8.0f);
        }
    }

    public void CompleteCurrentQuest()
    {
        CompleteQuestByIndex(currentStageIndex);
    }

    IEnumerator ShowNextQuestDelayed(string title, float delay)
    {
        yield return new WaitForSeconds(delay);
        FirstPersonPlayerController p = FirstPersonPlayerController.Instance;
        if (p != null)
        {
            p.ShowNotification(
                Loc.T($"<color=#00FFFF>📜 <b>YANGI MISSIYA:</b>\n{title}</color>",
                      $"<color=#00FFFF>📜 <b>NEW MISSION:</b>\n{title}</color>",
                      $"<color=#00FFFF>📜 <b>НОВОЕ ЗАДАНИЕ:</b>\n{title}</color>"), 4.0f);
        }
    }

    void PlayFanfareSound()
    {
        if (questAudio == null) return;
        AudioClip clip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_QuestComplete.wav")
                      ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_CoinTrade.wav")
                      ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HitSound.wav");
        if (clip != null)
        {
            questAudio.pitch = 1.0f;
            questAudio.PlayOneShot(clip, 0.80f * IslandDemoMenuManager.SfxVolume);
        }
    }

    void OnGUI()
    {
        // Foydalanuvchi talabi: Missiyalar paneli o'chirildi (Sandbox omon qolish rejimi)
        return;
    }

    void InitStyles()
    {
        if (hudBgTex == null)
        {
            hudBgTex = new Texture2D(1, 1);
            hudBgTex.SetPixel(0, 0, Color.white);
            hudBgTex.Apply();
        }

        if (headerStyle == null)
        {
            headerStyle = new GUIStyle();
            headerStyle.fontSize = 14;
            headerStyle.fontStyle = FontStyle.Bold;
            headerStyle.normal.textColor = new Color(1.0f, 0.85f, 0.25f);
        }

        if (titleStyle == null)
        {
            titleStyle = new GUIStyle();
            titleStyle.fontSize = 13;
            titleStyle.fontStyle = FontStyle.Bold;
            titleStyle.normal.textColor = Color.white;
            titleStyle.wordWrap = true;
        }

        if (descStyle == null)
        {
            descStyle = new GUIStyle();
            descStyle.fontSize = 11;
            descStyle.normal.textColor = new Color(0.85f, 0.88f, 0.92f);
            descStyle.wordWrap = true;
        }

        if (hintStyle == null)
        {
            hintStyle = new GUIStyle();
            hintStyle.fontSize = 11;
            hintStyle.fontStyle = FontStyle.Italic;
            hintStyle.normal.textColor = new Color(0.4f, 0.85f, 1.0f);
            hintStyle.wordWrap = true;
        }

        if (completedStyle == null)
        {
            completedStyle = new GUIStyle();
            completedStyle.fontSize = 10;
            completedStyle.normal.textColor = new Color(0.7f, 0.7f, 0.7f);
        }
    }
}
