using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Divanda Uxlash — Haqiqiy Atmosferik "Xotiralar So'qmog'i" (Surreal Orol va Kema Xotiralari Missiyasi):
/// - O'yinchi divanga [E] bilan o'tirib, [Z] tugmasi bilan uxlaganda ishga tushadi.
/// - Tushda qahramonning qo'lida va yonida hech qanday qurol yoki buyum bo'lmaydi (zombilar yo'q!).
/// - Shafaq va tuman qo'ynida muallaq qolgan HAQIQIY o'yin obidalari: halokatga uchragan Yelkanli Kema,
///   bandargoh yog'och iskalasi, qoyatosh supalar, suzib yuruvchi yog'och sollar, Oqsoqol kulbasi va qarag'aylar,
///   havo shari, aylanuvchi siniq kema machtalari, suriluvchi kema yuk qutilari va Cho'qqidagi Qutqaruv Mayog'i!
/// - Agar tumanli tubsizlikka tushib ketsa — darhol cho'chib divanda uyg'onib ketadi!
/// - Qutqaruv Mayog'igacha yetib borsa — navbatdagi sirli xotira ochiladi, tong otadi (07:00) va salomatlik 100% tiklanadi.
/// </summary>
public class IslandDreamArenaSystem : MonoBehaviour
{
    public static IslandDreamArenaSystem Instance { get; private set; }
    public static bool IsDreamActive => Instance != null && Instance.isDreamSequenceRunning;

    public static readonly Vector3 COURSE_ORIGIN = new Vector3(780f, 1850f, 700f);
    public const float COURSE_LENGTH = 190f;

    [Header("Xotiralar Holati")]
    public int dreamMemoriesUnlocked = 0;

    [Header("Tushdagi Sirli Uchrashuv (Ixtiyoriy 3D Model)")]
    public GameObject customEvilHagPrefab;

    private bool isDreamSequenceRunning = false;
    private bool isParkourActive = false;
    private bool fellOffClouds = false;
    private bool reachedFinish = false;
    private bool earlyWakeRequested = false;
    private bool midMemoryShown = false;

    // Cho'qqidagi Chol va Yovuz Kampir uchrashuvi holati:
    private bool visionDialogueTriggered = false;
    private bool visionVanishing = false;
    private bool visionVanished = false;
    private Coroutine visionVanishCoroutine;
    private GameObject visionRoot;
    private GameObject visionCholObj;
    private GameObject visionKampirObj;
    private Vector3 visionWorldCenter;
    private Quaternion cholBaseMeetingRot;
    private Quaternion kampirBaseMeetingRot;
    private Transform cholSpine, cholHead, cholLeftArm, cholRightArm;
    private Transform kampirSpine, kampirHead, kampirLeftArm, kampirRightArm;
    private Light visionAuraLight;
    private ParticleSystem visionVanishSmokePS;
    private ParticleSystem visionVanishEmberPS;
    private static Material s_dreamHermitMat;
    private static Material s_hagSkinClothMat;
    private static Material s_hagDarkCloakMat;
    private static Material s_hagHairMat;
    private static Material s_hagGlowMat;
    private static Material s_elderBeardMat;
    private AudioClip sfxHermitWhisper;
    private AudioClip sfxVisionVanish;

    private Vector3 savedReturnPos;
    private Quaternion savedReturnRot;
    private int savedRealHealth;
    private float savedCamFarClip = -1f;
    private bool worldVisualsHidden = false;
    private readonly List<Terrain> hiddenTerrains = new List<Terrain>(4);
    private readonly List<Renderer> hiddenOceanRenderers = new List<Renderer>(4);

    private GameObject courseRoot;
    private Vector3 finishPortalWorldPos;
    private Transform finishRingSpin;
    private Vector3 externalPushVelocity = Vector3.zero;

    private readonly List<DreamMovingCloud> movingClouds = new List<DreamMovingCloud>(8);
    private readonly List<DreamWindSweeper> windSweepers = new List<DreamWindSweeper>(6);
    private readonly List<DreamSlidingBumper> slidingBumpers = new List<DreamSlidingBumper>(6);
    private readonly List<DreamFloatingProp> floatingProps = new List<DreamFloatingProp>(12);

    private static Material s_weatheredPlankMat;
    private static Material s_darkTimberMat;
    private static Material s_cliffStoneMat;
    private static Material s_forgedIronMat;
    private static Material s_crateWoodMat;
    private static Material s_watchtowerMat;
    private static Material s_amberGlowMat;
    private static Material s_beaconBeamMat;
    private static Material s_abyssMistFloorMat;
    private static Material s_volumetricMistMat;
    private static Material s_goldenEmberMat;
    private static Texture2D s_softBeamTex;

    private AudioSource dreamAudio;
    private AudioSource dreamWindLoop;
    private AudioClip sfxWindWhoosh;
    private AudioClip sfxQuestWin;
    private AudioClip sfxJump;
    private AudioClip sfxShipFoghorn;

    private float fadeAlpha = 0f;
    private Color fadeColor = new Color(0.04f, 0.06f, 0.12f, 1f);
    private string memorySubtitle = "";
    private float memorySubtitleTimer = 0f;
    private string currentMemoryTitle = "";
    private string cachedMidMemoryLine = "";

    private GUIStyle titleStyle;
    private GUIStyle progressStyle;
    private GUIStyle subtitleStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticMaterials()
    {
        s_weatheredPlankMat = null;
        s_darkTimberMat = null;
        s_cliffStoneMat = null;
        s_forgedIronMat = null;
        s_crateWoodMat = null;
        s_watchtowerMat = null;
        s_amberGlowMat = null;
        s_beaconBeamMat = null;
        s_abyssMistFloorMat = null;
        s_volumetricMistMat = null;
        s_goldenEmberMat = null;
        s_softBeamTex = null;
        s_dreamHermitMat = null;
        s_hagSkinClothMat = null;
        s_hagDarkCloakMat = null;
        s_hagHairMat = null;
        s_hagGlowMat = null;
        s_elderBeardMat = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject go = new GameObject("IslandDreamArenaSystem");
        go.AddComponent<IslandDreamArenaSystem>();
    }

    public static IslandDreamArenaSystem EnsureExists()
    {
        if (Instance == null) AutoBootstrap();
        return Instance;
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        dreamAudio = gameObject.AddComponent<AudioSource>();
        dreamAudio.spatialBlend = 0f;
        dreamAudio.playOnAwake = false;

        dreamWindLoop = gameObject.AddComponent<AudioSource>();
        dreamWindLoop.spatialBlend = 0f;
        dreamWindLoop.loop = true;
        dreamWindLoop.playOnAwake = false;
        dreamWindLoop.volume = 0f;
        dreamWindLoop.clip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_WindLoop.ogg");

        sfxWindWhoosh = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ParachuteOpen.wav")
                     ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/JumpSound.wav");
        sfxQuestWin = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_QuestComplete.wav")
                   ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_CoinTrade.wav");
        sfxJump = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/JumpSound.wav");
        sfxShipFoghorn = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ShipFoghorn.ogg");
        sfxHermitWhisper = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HermitVoice_NightWarning.wav")
                        ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HermitVoice_Advice1.wav");
        sfxVisionVanish = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Thunder.ogg")
                       ?? sfxWindWhoosh;
    }

    public void ApplyObstacleKnockback(Vector3 horizontalImpulse)
    {
        externalPushVelocity = horizontalImpulse;
        PlayDreamOneShot(sfxJump, 0.78f, 0.82f);
    }

    public void PlayDreamOneShot(AudioClip clip, float baseVol, float pitch = 1.0f)
    {
        if (dreamAudio == null || clip == null) return;
        dreamAudio.pitch = pitch;
        dreamAudio.PlayOneShot(clip, Mathf.Clamp01(baseVol) * IslandDemoMenuManager.SfxVolume);
    }

    public void ResetMemoriesForNewGame()
    {
        dreamMemoriesUnlocked = 0;
    }

    public void OnPlayerDefeatedInDream()
    {
        if (!isDreamSequenceRunning) return;
        fellOffClouds = true;
    }

    void Update()
    {
        if (!isDreamSequenceRunning) return;

        float dt = Time.deltaTime;
        if (memorySubtitleTimer > 0f)
        {
            memorySubtitleTimer -= dt;
        }

        if (dreamWindLoop != null && dreamWindLoop.isPlaying)
        {
            dreamWindLoop.volume = 0.28f * IslandDemoMenuManager.SfxVolume;
        }

        if (finishRingSpin != null)
        {
            finishRingSpin.Rotate(Vector3.up, 38f * dt, Space.Self);
        }

        // 1. Muallaq yodgorlik obyektlari va suzuvchi sollarni yangilash:
        for (int i = 0; i < floatingProps.Count; i++)
        {
            if (floatingProps[i] != null) floatingProps[i].TickFloat(dt);
        }
        for (int i = 0; i < movingClouds.Count; i++)
        {
            if (movingClouds[i] != null) movingClouds[i].TickPlatform(dt);
        }

        if (!isParkourActive) return;

        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (player == null) return;

        for (int i = 0; i < windSweepers.Count; i++)
        {
            if (windSweepers[i] != null) windSweepers[i].TickSweeper(dt, player, this);
        }
        for (int i = 0; i < slidingBumpers.Count; i++)
        {
            if (slidingBumpers[i] != null) slidingBumpers[i].TickBumper(dt, player, this);
        }

        CharacterController cc = player.GetComponent<CharacterController>();

        // 2. O'yinchi suzuvchi yog'och sol ustida turgan bo'lsa, sol bilan birga silliq siljitish:
        if (cc != null && cc.enabled)
        {
            if (Physics.Raycast(player.transform.position + Vector3.up * 0.25f, Vector3.down, out RaycastHit floorHit, 1.55f, ~0, QueryTriggerInteraction.Ignore))
            {
                DreamMovingCloud raft = floorHit.collider.GetComponent<DreamMovingCloud>();
                if (raft != null && raft.FrameDelta.sqrMagnitude > 0.000001f)
                {
                    cc.Move(raft.FrameDelta);
                }
            }

            // To'siq turtkisi (machta yoki yuk qutisi zarbasi):
            if (externalPushVelocity.sqrMagnitude > 0.05f)
            {
                cc.Move(externalPushVelocity * dt);
                externalPushVelocity = Vector3.Lerp(externalPushVelocity, Vector3.zero, dt * 5.5f);
            }
        }

        Vector3 pPos = player.transform.position;

        // 3. Yo'lning yarmiga (Oqsoqol kulbasi xotirasi yoniga) yetganda 2-xotira satrini ko'rsatish:
        if (!midMemoryShown && (pPos.z - COURSE_ORIGIN.z) >= COURSE_LENGTH * 0.46f)
        {
            midMemoryShown = true;
            ShowMemorySubtitle(cachedMidMemoryLine, 5.4f);
        }

        // 3.5. Oxirgi to'siqlarga yetganda Chol va Yovuz Kampirning sirli suhbatini ko'rsatish:
        if (!visionDialogueTriggered && !visionVanished && (pPos.z - COURSE_ORIGIN.z) >= 158.0f)
        {
            visionDialogueTriggered = true;
            if (sfxHermitWhisper != null)
            {
                PlayDreamOneShot(sfxHermitWhisper, 0.50f, 0.88f);
            }
            ShowMemorySubtitle(GetSecretMeetingDialogue(dreamMemoriesUnlocked), 6.8f);
        }

        // 3.6. O'yinchi marraga chiqib Chol va Yovuz Kampirning oldiga yaqinlashganda — ular yo'qolmaydi,
        // aksincha hayratda qolib o'yinchiga buriladi va personaj darhol tushdan uyg'onib ketadi!
        if (!visionVanishing && !visionVanished && visionRoot != null)
        {
            float relZ = pPos.z - COURSE_ORIGIN.z;
            if ((relZ >= 184.6f && Vector3.Distance(pPos, visionWorldCenter) <= 4.8f) || Vector3.Distance(pPos, finishPortalWorldPos) <= 4.5f)
            {
                visionVanishing = true;
                visionVanishCoroutine = StartCoroutine(VisionClimaxWakeRoutine(player));
            }
        }

        // 4. Tumanli tubsizlikka tushib ketsa — darhol cho'chib uyg'onib ketadi!
        if (pPos.y < COURSE_ORIGIN.y - 8.5f)
        {
            fellOffClouds = true;
            isParkourActive = false;
            PlayDreamOneShot(sfxWindWhoosh, 0.90f, 1.05f);
            return;
        }

        // 5. Zaxira tekshiruv: agar o'yinchi bevosita mayog'ga tegib ulgurgan bo'lsa uyg'onadi:
        if (visionVanished && !visionVanishing && Vector3.Distance(pPos, finishPortalWorldPos) <= 4.3f)
        {
            reachedFinish = true;
            isParkourActive = false;
            PlayDreamOneShot(sfxQuestWin, 0.95f, 1.0f);
            return;
        }

        // [Backspace] bilan istalgan vaqtda o'z xohishi bilan uyg'onish:
        if (Input.GetKeyDown(KeyCode.Backspace))
        {
            earlyWakeRequested = true;
            isParkourActive = false;
        }
    }

    void LateUpdate()
    {
        if (!isDreamSequenceRunning || !isParkourActive) return;
        if (visionRoot == null || !visionRoot.activeSelf || visionVanished || visionVanishing) return;

        // Chol va Yovuz Kampir o'yinchi yaqinlashguncha yuzma-yuz qizg'in suhbatlashib turishadi:
        float t = Time.time;
        if (cholSpine != null)
        {
            cholSpine.localRotation = Quaternion.Euler(4f + Mathf.Sin(t * 2.1f) * 3f, Mathf.Sin(t * 1.4f) * 4f, 0f);
        }
        if (cholHead != null)
        {
            cholHead.localRotation = Quaternion.Euler(Mathf.Sin(t * 3.4f) * 6f, Mathf.Sin(t * 1.9f) * 8f, 0f);
        }
        if (cholLeftArm != null)
        {
            float gesture = 0.5f + 0.5f * Mathf.Sin(t * 2.8f);
            cholLeftArm.localRotation = Quaternion.Euler(-38f * gesture, 18f, -26f - 14f * gesture);
        }

        if (kampirSpine != null)
        {
            // Kampir bukchaygan va suhbat chog'ida oldinga egilib-qimirlab turadi:
            kampirSpine.localRotation = Quaternion.Euler(20f + Mathf.Sin(t * 2.7f + 1.1f) * 4.5f, Mathf.Sin(t * 1.7f) * 5f, 0f);
        }
        if (kampirHead != null)
        {
            kampirHead.localRotation = Quaternion.Euler(-8f + Mathf.Sin(t * 4.2f) * 7f, Mathf.Sin(t * 2.4f) * 9f, 0f);
        }
        if (kampirLeftArm != null)
        {
            float point = 0.5f + 0.5f * Mathf.Sin(t * 3.9f + 0.8f);
            kampirLeftArm.localRotation = Quaternion.Euler(-48f * point - 12f, -15f, 24f + 16f * point);
        }
        if (kampirRightArm != null)
        {
            float shake = Mathf.Sin(t * 3.2f) * 7f;
            kampirRightArm.localRotation = Quaternion.Euler(-16f + shake, 0f, 18f);
        }
    }

    public void BeginSofaSleepAndDream(BuiltInteractiveSofa sofa)
    {
        if (isDreamSequenceRunning) return;
        FirstPersonPlayerController player = FirstPersonPlayerController.Instance ?? FindAnyObjectByType<FirstPersonPlayerController>();
        if (player == null || player.isIntroCutsceneActive || player.isOnShipDeck) return;

        if (sofa != null)
        {
            savedReturnPos = sofa.transform.position + sofa.transform.forward * 1.18f + Vector3.up * 0.15f;
            savedReturnRot = Quaternion.Euler(0f, sofa.transform.eulerAngles.y, 0f);
        }
        else
        {
            savedReturnPos = player.transform.position;
            savedReturnRot = player.transform.rotation;
        }

        StartCoroutine(DreamMemoryTrailRoutine(player));
    }

    private void GetMemoryContent(int memoryIndex, out string title, out string introLine, out string midLine, out string finalLine)
    {
        int idx = ((memoryIndex % 5) + 5) % 5;
        switch (idx)
        {
            case 0:
                title = Loc.T("1-XOTIRA: TUMANLI BANDARGOH VA HALOKAT KEMASI", "MEMORY I: THE FOGGY HARBOR & SHIPWRECK", "ПАМЯТЬ I: ТУМАННАЯ ГАВАНЬ И КРУШЕНИЕ");
                introLine = Loc.T(
                    "💭 Ko'zlaringiz yumildi... Yomg'irli bandargoh iskalasida kimdir qo'lingizga eski xarita tutqazib:\n«Bu orolga borma, u yerda vaqt to'xtab qolgan...» deb pichirlagani yodingizga tushdi.",
                    "💭 Your eyes close... On a misty harbor pier, someone pressed an old map into your hand:\n'Do not sail to that island—time stands frozen there...'",
                    "💭 Глаза закрываются... На туманном причале кто-то вложил вам в руку старую карту:\n«Не плыви на тот остров — время там застыло...»");
                midLine = Loc.T(
                    "💭 Tuman orasidan ovoz keldi: «Baribir kemaga chiqding... Chunki yo'qolgan otangning izini qidirayotgan eding!»",
                    "💭 A voice echoes through the mist: 'Yet you boarded anyway... searching for your vanished father!'",
                    "💭 Сквозь туман звучит голос: «И всё же ты взошёл на корабль... потому что искал пропавшего отца!»");
                finalLine = Loc.T(
                    "✨ Haqiqat ochildi: Siz bu sayohatga tasodifan chiqmagansiz — cho'ntagingizda shu orolning koordinatasi bo'lgan!",
                    "✨ Truth unlocked: You never sailed by accident—this island's coordinates were in your coat all along!",
                    "✨ Истина открыта: вы плыли не случайно — координаты острова были у вас с самого начала!");
                break;

            case 1:
                title = Loc.T("2-XOTIRA: BOLALIKDAGI CHIZMA VA QUTQARUV MAYOG'I", "MEMORY II: CHILDHOOD SKETCH & THE BEACON", "ПАМЯТЬ II: ДЕТСКИЙ РИСУНОК И МАЯК");
                introLine = Loc.T(
                    "💭 Unutilgan bolalik xonasi... Stol ustida xuddi shu oroldagi qarag'ayli qoya va mayoq chizmasi turibdi!\nSiz bu orolni halokatdan yillar oldin tushingizda ko'rgansiz...",
                    "💭 A forgotten childhood room... On the desk lies a sketch of this exact mountain cliff and beacon!\nYou saw this island in dreams years before the shipwreck...",
                    "💭 Забытая комната детства... На столе лежит рисунок этой самой скалы и маяка!\nВы видели этот остров во сне за годы до крушения...");
                midLine = Loc.T(
                    "💭 Shamol shiviri: «Shimoliy cho'qqidagi mayoq olovi — tuman ortidan qutqaruv kemasini chaqiruvchi yagona kalit...»",
                    "💭 Whisper on the wind: 'The beacon flame atop the summit is the only signal that pierces the fog...'",
                    "💭 Шёпот ветра: «Огонь маяка на вершине — единственный сигнал, пробивающий туман...»");
                finalLine = Loc.T(
                    "✨ Haqiqat ochildi: Tog' cho'qqisidagi qutqaruv mayog'ini qurgan inson sizning oilangizga bog'liq bo'lgan!",
                    "✨ Truth unlocked: Whoever built the rescue beacon on the summit was tied to your own family!",
                    "✨ Истина открыта: человек, построивший маяк на вершине, был связан с вашей семьёй!");
                break;

            case 2:
                title = Loc.T("3-XOTIRA: YO'QOLGAN EKSPEDITSIYA IZIDAN", "MEMORY III: THE VANISHED EXPEDITION", "ПАМЯТЬ III: ПРОПАВШАЯ ЭКСПЕДИЦИЯ");
                introLine = Loc.T(
                    "💭 Eski kompas aylanmoqda... O'n yil avval otangiz boshchiligidagi kema aynan shu tumanli qoyalarda g'oyib bo'lgan edi!",
                    "💭 An old compass spins... Ten years ago, your father's ship vanished among these very misty cliffs!",
                    "💭 Старый компас вращается... Десять лет назад корабль вашего отца исчез среди этих туманных скал!");
                midLine = Loc.T(
                    "💭 Siniq machtalar orasidan otangizning ovozi keldi: «Oldinga intil, o'g'lim... Mayoq oloviga yet!»",
                    "💭 Your father's voice rings past the broken masts: 'Keep moving forward... Reach the beacon flame!'",
                    "💭 Сквозь сломанные мачты звучит голос отца: «Иди вперёд, сынок... Доберись до огня маяка!»");
                finalLine = Loc.T(
                    "✨ Haqiqat ochildi: Otangiz tirik qolganlarni qutqarish uchun orolda 5 ta maxfiy kundalik sahifasini qoldirgan!",
                    "✨ Truth unlocked: Your father left 5 hidden journal pages across the island so survivors could escape!",
                    "✨ Истина открыта: отец оставил на острове 5 страниц дневника, чтобы выжившие смогли спастись!");
                break;

            case 3:
                title = Loc.T("4-XOTIRA: OROL OQSOQOLINING KULBASI", "MEMORY IV: THE ELDER'S CABIN SECRET", "ПАМЯТЬ IV: ТАЙНА ХИЖИНЫ СТАРЕЙШИНЫ");
                introLine = Loc.T(
                    "💭 Gulxan yorug'ida ikki siluet... Yoshroq Orol Oqsoqoli sizning otangiz bilan bir kemada suzgan safdosh bo'lgan!",
                    "💭 Two silhouettes by firelight... A younger Island Elder sailed alongside your father on that first voyage!",
                    "💭 Два силуэта у костра... Молодой Старейшина плыл вместе с вашим отцом в той экспедиции!");
                midLine = Loc.T(
                    "💭 Oqsoqolning shiviri: «Seni kulbam yonida ko'rgan zahotim tanidim... Sen uning farzandisan!»",
                    "💭 The Elder's whisper: 'The moment you approached my cabin, I knew your eyes... You are his child!'",
                    "💭 Шёпот Старейшины: «Едва ты подошёл к моей хижине, я узнал тебя... Ты его дитя!»");
                finalLine = Loc.T(
                    "✨ Haqiqat ochildi: Orol Oqsoqoli otangizga bergan va'dasi tufayli sizni asrab kelgan!",
                    "✨ Truth unlocked: The Elder has been watching over you to honor an oath sworn to your father!",
                    "✨ Истина открыта: Старейшина оберегал вас ради клятвы, данной вашему отцу!");
                break;

            default:
                title = Loc.T("5-XOTIRA: QUTQARUV KEMASI VA TONG", "MEMORY V: THE RESCUE SHIP & DAWN", "ПАМЯТЬ V: СПАСАТЕЛЬНЫЙ КОРАБЛЬ И РАССВЕТ");
                introLine = Loc.T(
                    "💭 Shafaq nuri tumanni yorib o'tmoqda... «O'tmish parchalari birlashdi — endi qutulish yo'li aniq!»",
                    "💭 Twilight rays pierce the harbor mist... 'Every fragment of your past is clear at last!'",
                    "💭 Лучи заката пробивают туман... «Все осколки прошлого наконец сложились воедино!»");
                midLine = Loc.T(
                    "💭 So'nggi dovon: «Cho'qqidagi Qutqaruv Mayog'iga yetib bor — ufqda Qutqaruv Kemasi kutmoqda!»",
                    "💭 Final stretch: 'Reach the Summit Rescue Beacon—the Rescue Ship awaits on the horizon!'",
                    "💭 Последний рубеж: «Доберись до Спасательного Маяка — на горизонте ждёт Корабль!»");
                finalLine = Loc.T(
                    "✨ Barcha 5 xotira to'liq ochildi! Qalbingiz yengil va ruhingiz tetik!",
                    "✨ All 5 memories fully unlocked! Your mind and spirit are whole again!",
                    "✨ Все 5 воспоминаний открыты! Ваш дух полон сил и ясности!");
                break;
        }
    }

    private IEnumerator DreamMemoryTrailRoutine(FirstPersonPlayerController player)
    {
        isDreamSequenceRunning = true;
        isParkourActive = false;
        fellOffClouds = false;
        reachedFinish = false;
        earlyWakeRequested = false;
        midMemoryShown = false;
        externalPushVelocity = Vector3.zero;

        if (IslandBackpackUI.Instance != null && IslandBackpackUI.IsBackpackOpen)
        {
            IslandBackpackUI.Instance.SetBackpackOpen(false);
        }

        savedRealHealth = player.playerHealth;

        // Tushda qo'lda va ekranda hech qanday buyum ko'rinmasligi uchun yangilash:
        player.ApplyActiveHotbarSlot();

        GetMemoryContent(dreamMemoriesUnlocked, out currentMemoryTitle, out string introLine, out cachedMidMemoryLine, out string finalLine);

        // 1. Yumshoq ko'z yumilishi:
        player.isIntroCutsceneActive = true;
        fadeColor = new Color(0.04f, 0.06f, 0.11f, 1f);
        ShowMemorySubtitle(introLine, 5.8f);
        PlayDreamOneShot(sfxWindWhoosh, 0.50f, 0.82f);

        float t = 0f;
        while (t < 1.6f)
        {
            t += Time.deltaTime;
            fadeAlpha = Mathf.SmoothStep(0f, 1f, t / 1.6f);
            yield return null;
        }
        fadeAlpha = 1f;

        // 2. Xotiralar so'qmog'ini qurish, pastdagi orol va dengizni yashirish:
        BuildOrEnsureMemoryCourse();
        courseRoot.SetActive(true);
        ResetVisionEncounter();
        SetIslandAndOceanBelowVisible(false, player);

        // Tush paytida oltin quyosh botishi (17:20) — quyosh ufqdan 13 gradus balandda bo'lib, yog'och taxtalar, kema va qoyalarni iliq oltin nur bilan yoritadi!
        float savedTimeOfDay = DayNightAtmosphereController.Instance != null ? DayNightAtmosphereController.Instance.timeOfDay : 10f;
        if (DayNightAtmosphereController.Instance != null)
        {
            DayNightAtmosphereController.Instance.SetTime(17.32f);
        }

        if (dreamWindLoop != null && dreamWindLoop.clip != null)
        {
            dreamWindLoop.volume = 0.28f * IslandDemoMenuManager.SfxVolume;
            dreamWindLoop.Play();
        }
        if (sfxShipFoghorn != null)
        {
            PlayDreamOneShot(sfxShipFoghorn, 0.36f, 0.86f);
        }

        TeleportPlayerSafe(player, COURSE_ORIGIN + new Vector3(0f, 1.25f, 0f), Quaternion.identity);
        player.ApplyActiveHotbarSlot();

        yield return new WaitForSeconds(0.85f);

        // 3. Ko'z ochilishi va Xotiralar So'qmog'i boshlanishi:
        player.isIntroCutsceneActive = false;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        isParkourActive = true;

        player.ShowNotification(Loc.T(
            "<color=#FFD580>🧭 <b>TUSH XOTIRASI: TUMANLI BANDARGOHDAN QUTQARUV MAYOG'IGACHA!</b></color>\n<color=#FFE8B0>[WASD + Shift + Space] bilan kema qoldiqlari, sollar va qoyalardan o'tib Cho'qqi Mayog'iga yeting!</color>",
            "<color=#FFD580>🧭 <b>DREAM MEMORY: FROM THE WRECKED PIER TO THE RESCUE BEACON!</b></color>\n<color=#FFE8B0>Cross shipwreck planks, drifting rafts, and cliffs to reach the Summit Beacon! Fall and you wake up!</color>",
            "<color=#FFD580>🧭 <b>ПАМЯТЬ СНА: ОТ ПРИЧАЛА ДО СПАСАТЕЛЬНОГО МАЯКА!</b></color>\n<color=#FFE8B0>Пройдите через обломки корабля, плоты и скалы до Маяка! Упадёте в туман — проснётесь!</color>"
        ), 5.4f);

        t = 0f;
        while (t < 1.25f)
        {
            t += Time.deltaTime;
            fadeAlpha = 1f - Mathf.SmoothStep(0f, 1f, t / 1.25f);
            yield return null;
        }
        fadeAlpha = 0f;

        // 4. O'yinchi mayoqqa yetguncha yoki tumanli jarlikka tushib ketguncha kutish:
        while (isParkourActive && !fellOffClouds && !reachedFinish && !earlyWakeRequested)
        {
            if (DayNightAtmosphereController.Instance != null)
            {
                DayNightAtmosphereController.Instance.timeOfDay = 17.32f;
            }
            yield return null;
        }

        isParkourActive = false;

        // 5. Yakuniy o'tish:
        if (reachedFinish)
        {
            dreamMemoriesUnlocked++;
            ShowMemorySubtitle(finalLine, 4.6f);
            if (sfxShipFoghorn != null) PlayDreamOneShot(sfxShipFoghorn, 0.48f, 0.95f);
            fadeColor = new Color(1.0f, 0.92f, 0.74f, 1f);
            yield return new WaitForSeconds(1.6f);
        }
        else if (fellOffClouds)
        {
            fadeColor = new Color(0.10f, 0.14f, 0.22f, 1f); // Tuman qa'riga tushib cho'chib uyg'onish
        }
        else
        {
            fadeColor = new Color(0.05f, 0.07f, 0.12f, 1f);
        }

        player.isIntroCutsceneActive = true;
        float fadeDur = fellOffClouds ? 0.55f : 1.0f;
        t = 0f;
        while (t < fadeDur)
        {
            t += Time.deltaTime;
            fadeAlpha = Mathf.SmoothStep(0f, 1f, t / fadeDur);
            yield return null;
        }
        fadeAlpha = 1f;

        // 6. Tush olamini yopish, pastdagi orol va dengiz ko'rinishini tiklash, o'yinchini divan yoniga qaytarish:
        if (visionVanishCoroutine != null)
        {
            StopCoroutine(visionVanishCoroutine);
            visionVanishCoroutine = null;
        }
        visionVanishing = false;
        if (dreamWindLoop != null && dreamWindLoop.isPlaying) dreamWindLoop.Stop();
        if (courseRoot != null) courseRoot.SetActive(false);
        SetIslandAndOceanBelowVisible(true, player);
        externalPushVelocity = Vector3.zero;
        isDreamSequenceRunning = false;

        if (DayNightAtmosphereController.Instance != null)
        {
            bool wasNightBefore = (savedTimeOfDay >= 19.5f || savedTimeOfDay < 5.5f);
            DayNightAtmosphereController.Instance.SetTime(7.0f); // Yorug' tong 07:00
            if (wasNightBefore && IslandSurvivalVitals.Instance != null)
            {
                IslandSurvivalVitals.Instance.nightCount++;
                IslandSurvivalVitals.Instance.isBloodMoon = false;
            }
        }

        TeleportPlayerSafe(player, savedReturnPos, savedReturnRot);
        HealAndRewardOnWake(player, reachedFinish, fellOffClouds);
        ShipwreckIntroManager.Instance?.OnPlayerRestedOnSofa();

        yield return new WaitForSeconds(0.35f);
        player.isIntroCutsceneActive = false;
        memorySubtitleTimer = 0f;

        // Haqiqiy dunyodagi qo'ldagi buyumlarni qayta ko'rsatish:
        player.ApplyActiveHotbarSlot();

        t = 0f;
        while (t < 1.1f)
        {
            t += Time.deltaTime;
            fadeAlpha = 1f - Mathf.SmoothStep(0f, 1f, t / 1.1f);
            yield return null;
        }
        fadeAlpha = 0f;

        if (reachedFinish)
        {
            int shownCount = Mathf.Clamp(dreamMemoriesUnlocked, 1, 99);
            player.ShowNotification(Loc.T(
                $"<color=#7CFC00>🌅 <b>QUTQARUV MAYOG'I YOQILDI! Xayrli tong — tetik uyg'ondingiz!</b></color>\n<color=#FFE066>🧠 Xotira ochildi: {shownCount}/5  •  ❤️ Jon 100% tiklandi  •  +25 Tilla va +1 Malham!</color>",
                $"<color=#7CFC00>🌅 <b>RESCUE BEACON REACHED! Good morning — you woke refreshed!</b></color>\n<color=#FFE066>🧠 Memory unlocked: {shownCount}/5  •  ❤️ Health 100%  •  +25 Gold & +1 Salve!</color>",
                $"<color=#7CFC00>🌅 <b>МАЯК ДОСТИГНУТ! Доброе утро — вы проснулись полным сил!</b></color>\n<color=#FFE066>🧠 Память открыта: {shownCount}/5  •  ❤️ Здоровье 100%  •  +25 Золота и +1 Бальзам!</color>"
            ), 6.0f);
        }
        else if (fellOffClouds)
        {
            player.ShowNotification(Loc.T(
                "<color=#80D8FF>😮‍💨 <b>Tumanli tubsizlikka tushib ketib, cho'chib divanda uyg'ondingiz!</b></color>\n<color=#7CFC00>🌅 Tong otdi va joningiz tiklandi. Yana uxlab Xotiralar So'qmog'idan o'tib ko'ring!</color>",
                "<color=#80D8FF>😮‍💨 <b>You plunged into the misty abyss and jolted awake on the sofa!</b></color>\n<color=#7CFC00>🌅 Morning has come and health recovered. Sleep again to finish the Memory Trail!</color>",
                "<color=#80D8FF>😮‍💨 <b>Вы сорвались в туманную бездну и резко проснулись на диване!</b></color>\n<color=#7CFC00>🌅 Наступило утро, здоровье восстановлено. Попробуйте пройти Тропу Памяти снова!</color>"
            ), 5.2f);
        }
        else
        {
            player.ShowNotification(Loc.T(
                "<color=#7CFC00>🌅 Divanda uxlab tetik uyg'ondingiz! Tong otdi va joningiz 100% tiklandi.</color>",
                "<color=#7CFC00>🌅 You woke up refreshed on the sofa! Morning has arrived and health is 100%.</color>",
                "<color=#7CFC00>🌅 Вы проснулись отдохнувшим на диване! Наступило утро, здоровье 100%.</color>"
            ), 4.0f);
        }
    }

    void OnDestroy()
    {
        if (worldVisualsHidden)
        {
            SetIslandAndOceanBelowVisible(true, FirstPersonPlayerController.Instance);
        }
    }

    /// <summary>
    /// Tush vaqtida pastdagi orol relyefi, daraxtlar, dengiz suvi va okean tuman devorini 100% ko'rinmas qiladi;
    /// uyg'onganda barchasini asl holiga qaytaradi.
    /// </summary>
    private void SetIslandAndOceanBelowVisible(bool visible, FirstPersonPlayerController player)
    {
        Camera cam = (player != null && player.cameraTransform != null)
            ? player.cameraTransform.GetComponent<Camera>()
            : Camera.main;

        if (!visible)
        {
            if (worldVisualsHidden) return;
            worldVisualsHidden = true;

            hiddenTerrains.Clear();
            Terrain[] allTerrains = FindObjectsByType<Terrain>();
            for (int i = 0; i < allTerrains.Length; i++)
            {
                Terrain tr = allTerrains[i];
                if (tr != null && tr.drawHeightmap)
                {
                    tr.drawHeightmap = false;
                    tr.drawTreesAndFoliage = false;
                    hiddenTerrains.Add(tr);
                }
            }

            hiddenOceanRenderers.Clear();
            if (RealisticOceanWater.Instance != null)
            {
                Renderer[] oceanRends = RealisticOceanWater.Instance.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < oceanRends.Length; i++)
                {
                    if (oceanRends[i] != null && oceanRends[i].enabled)
                    {
                        oceanRends[i].enabled = false;
                        hiddenOceanRenderers.Add(oceanRends[i]);
                    }
                }
            }

            if (IslandRealismEnhancer.Instance != null)
            {
                IslandRealismEnhancer.Instance.SetOceanFogWallVisible(false);
            }

            if (cam != null)
            {
                savedCamFarClip = cam.farClipPlane;
                cam.farClipPlane = 950f;
            }
        }
        else
        {
            if (!worldVisualsHidden) return;
            worldVisualsHidden = false;

            for (int i = 0; i < hiddenTerrains.Count; i++)
            {
                if (hiddenTerrains[i] != null)
                {
                    hiddenTerrains[i].drawHeightmap = true;
                    hiddenTerrains[i].drawTreesAndFoliage = true;
                }
            }
            hiddenTerrains.Clear();

            for (int i = 0; i < hiddenOceanRenderers.Count; i++)
            {
                if (hiddenOceanRenderers[i] != null)
                {
                    hiddenOceanRenderers[i].enabled = true;
                }
            }
            hiddenOceanRenderers.Clear();

            if (IslandRealismEnhancer.Instance != null)
            {
                IslandRealismEnhancer.Instance.SetOceanFogWallVisible(true);
            }

            if (cam != null && savedCamFarClip > 50f)
            {
                cam.farClipPlane = savedCamFarClip;
                savedCamFarClip = -1f;
            }
        }
    }

    private void TeleportPlayerSafe(FirstPersonPlayerController player, Vector3 targetPos, Quaternion targetRot)
    {
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        player.transform.SetPositionAndRotation(targetPos, targetRot);
        player.velocity = Vector3.zero;
        Physics.SyncTransforms();
        if (cc != null) cc.enabled = true;
    }

    private void HealAndRewardOnWake(FirstPersonPlayerController player, bool wonCourse, bool fell)
    {
        player.playerHealth = fell
            ? Mathf.Max(savedRealHealth, Mathf.RoundToInt(player.maxPlayerHealth * 0.90f))
            : player.maxPlayerHealth;

        if (IslandSurvivalVitals.Instance != null)
        {
            IslandSurvivalVitals.Instance.hunger = Mathf.Clamp(IslandSurvivalVitals.Instance.hunger + 24f, 40f, 100f);
            IslandSurvivalVitals.Instance.thirst = Mathf.Clamp(IslandSurvivalVitals.Instance.thirst + 24f, 40f, 100f);
        }

        if (wonCourse)
        {
            player.goldCoins += 25;
            player.healingHerbs += 1;
        }
    }

    // =========================================================================
    // HAQIQIY PBR MATERIALLAR VA VOLUMETRIK TUMAN SHADERLARI:
    // =========================================================================

    private static Material CreatePbrMaterial(Shader urpLit, string matName, string baseTexPath, string normalTexPath, Color tint, float smoothness, float metallic, Vector2 tiling)
    {
        Material m = new Material(urpLit) { name = matName };
        m.color = tint;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);

        Texture2D baseTex = !string.IsNullOrEmpty(baseTexPath) ? IslandAssetRegistry.Load<Texture2D>(baseTexPath) : null;
        if (baseTex != null)
        {
            m.mainTexture = baseTex;
            m.mainTextureScale = tiling;
            if (m.HasProperty("_BaseMap"))
            {
                m.SetTexture("_BaseMap", baseTex);
                m.SetTextureScale("_BaseMap", tiling);
            }
        }

        Texture2D normTex = !string.IsNullOrEmpty(normalTexPath) ? IslandAssetRegistry.Load<Texture2D>(normalTexPath) : null;
        if (normTex != null && m.HasProperty("_BumpMap"))
        {
            m.SetTexture("_BumpMap", normTex);
            m.SetTextureScale("_BumpMap", tiling);
            m.EnableKeyword("_NORMALMAP");
        }

        m.enableInstancing = true;
        return m;
    }

    private static void EnsureDreamMaterials()
    {
        if (s_weatheredPlankMat != null) return;

        Shader urpLit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");
        Shader unlit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Unlit", "Unlit/Color", "Universal Render Pipeline/Lit");
        Shader softParticle = IslandAssetRegistry.FindShader("Custom/SoftParticleURP", "Universal Render Pipeline/Particles/Unlit", "Particles/Standard Unlit");

        s_weatheredPlankMat = CreatePbrMaterial(
            urpLit,
            "Dream_HarborPlank_Mat",
            "Assets/Medieval_house_lite/Textures/wood1/wood1_BaseColor.png",
            "Assets/Medieval_house_lite/Textures/wood1/wood1_Normal.png",
            new Color(0.76f, 0.66f, 0.54f),
            0.22f,
            0.0f,
            new Vector2(2f, 2f));

        s_darkTimberMat = CreatePbrMaterial(
            urpLit,
            "Dream_ShipMastTimber_Mat",
            "Assets/ForestVision/Materials/Barks/Textures/Barks_1.png",
            "Assets/ForestVision/Materials/Barks/Textures/Barks_1_Normal.png",
            new Color(0.62f, 0.50f, 0.38f),
            0.16f,
            0.0f,
            new Vector2(2f, 3f));

        s_cliffStoneMat = CreatePbrMaterial(
            urpLit,
            "Dream_CliffStone_Mat",
            "Assets/Medieval_house_lite/Textures/rock2/rock2_BaseColor.png",
            "Assets/Medieval_house_lite/Textures/rock2/rock2_Normal.png",
            new Color(0.66f, 0.68f, 0.72f),
            0.14f,
            0.0f,
            new Vector2(2f, 2f));

        s_forgedIronMat = CreatePbrMaterial(
            urpLit,
            "Dream_ForgedIron_Mat",
            "Assets/Medieval_house_lite/Textures/metals/metals_BaseColor.png",
            "Assets/Medieval_house_lite/Textures/metals/metals_Normal.png",
            new Color(0.45f, 0.47f, 0.52f),
            0.55f,
            0.82f,
            new Vector2(1f, 1f));

        s_crateWoodMat = CreatePbrMaterial(
            urpLit,
            "Dream_CargoCrate_Mat",
            "Assets/Nokobot/ColonialShip/05_Textures/Boxes+TreasureBoxes.png",
            null,
            new Color(0.88f, 0.78f, 0.64f),
            0.20f,
            0.05f,
            Vector2.one);

        Texture2D towerPalette = IslandAssetRegistry.Load<Texture2D>("Assets/Models/Biskupin_Tower/color_palette.png");
        s_watchtowerMat = new Material(urpLit) { name = "Dream_Watchtower_Mat" };
        if (towerPalette != null)
        {
            s_watchtowerMat.mainTexture = towerPalette;
            if (s_watchtowerMat.HasProperty("_BaseMap")) s_watchtowerMat.SetTexture("_BaseMap", towerPalette);
        }
        if (s_watchtowerMat.HasProperty("_Smoothness")) s_watchtowerMat.SetFloat("_Smoothness", 0.15f);
        s_watchtowerMat.enableInstancing = true;

        s_amberGlowMat = new Material(unlit) { name = "Dream_LanternAmber_Mat" };
        Color amb = new Color(1.0f, 0.76f, 0.30f);
        s_amberGlowMat.color = amb;
        if (s_amberGlowMat.HasProperty("_BaseColor")) s_amberGlowMat.SetColor("_BaseColor", amb);
        s_amberGlowMat.enableInstancing = true;

        s_abyssMistFloorMat = new Material(unlit) { name = "Dream_AbyssTwilightFloor_Mat" };
        Color abCol = new Color(0.16f, 0.20f, 0.29f);
        s_abyssMistFloorMat.color = abCol;
        if (s_abyssMistFloorMat.HasProperty("_BaseColor")) s_abyssMistFloorMat.SetColor("_BaseColor", abCol);

        // Yumshoq haqiqiy tuman (Smoke_Particle.png) va xotira uchqunlari materiallari:
        Texture2D smokeTex = IslandAssetRegistry.Load<Texture2D>("Assets/Textures/Fire/Smoke_Particle.png");
        s_volumetricMistMat = new Material(softParticle != null ? softParticle : unlit) { name = "Dream_VolumetricMist_Mat" };
        Color mistTint = new Color(0.62f, 0.70f, 0.84f, 0.34f);
        s_volumetricMistMat.color = mistTint;
        if (s_volumetricMistMat.HasProperty("_BaseColor")) s_volumetricMistMat.SetColor("_BaseColor", mistTint);
        if (smokeTex != null)
        {
            s_volumetricMistMat.mainTexture = smokeTex;
            if (s_volumetricMistMat.HasProperty("_BaseMap")) s_volumetricMistMat.SetTexture("_BaseMap", smokeTex);
        }

        Texture2D sparkTex = IslandAssetRegistry.Load<Texture2D>("Assets/Textures/Fire/Spark_Particle.png");
        s_goldenEmberMat = new Material(softParticle != null ? softParticle : unlit) { name = "Dream_MemoryEmbers_Mat" };
        Color embTint = new Color(1.0f, 0.84f, 0.42f, 0.85f);
        s_goldenEmberMat.color = embTint;
        if (s_goldenEmberMat.HasProperty("_BaseColor")) s_goldenEmberMat.SetColor("_BaseColor", embTint);
        if (sparkTex != null)
        {
            s_goldenEmberMat.mainTexture = sparkTex;
            if (s_goldenEmberMat.HasProperty("_BaseMap")) s_goldenEmberMat.SetTexture("_BaseMap", sparkTex);
        }

        // Mayoq osmon nuri uchun shaffof yumshoq ustun teksturasi (oddiy sariq tayoq bo'lib qolmasin!):
        s_softBeamTex = new Texture2D(32, 64, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.DontSave
        };
        for (int y = 0; y < 64; y++)
        {
            float v = y / 63f;
            float vFade = Mathf.Pow(1f - v, 1.6f) * Mathf.Clamp01(v * 8f);
            for (int x = 0; x < 32; x++)
            {
                s_softBeamTex.SetPixel(x, y, new Color(1.0f, 0.85f, 0.44f, vFade * 0.36f));
            }
        }
        s_softBeamTex.Apply();

        Shader transShader = IslandAssetRegistry.FindTransparentShader() ?? softParticle ?? unlit;
        s_beaconBeamMat = new Material(transShader) { name = "Dream_SoftBeaconShaft_Mat" };
        s_beaconBeamMat.mainTexture = s_softBeamTex;
        if (s_beaconBeamMat.HasProperty("_BaseMap")) s_beaconBeamMat.SetTexture("_BaseMap", s_softBeamTex);
        if (s_beaconBeamMat.HasProperty("_BaseColor")) s_beaconBeamMat.SetColor("_BaseColor", new Color(1.0f, 0.86f, 0.45f, 0.42f));
        if (s_beaconBeamMat.HasProperty("_SrcBlend")) s_beaconBeamMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (s_beaconBeamMat.HasProperty("_DstBlend")) s_beaconBeamMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        if (s_beaconBeamMat.HasProperty("_ZWrite")) s_beaconBeamMat.SetInt("_ZWrite", 0);
        if (s_beaconBeamMat.HasProperty("_Cull")) s_beaconBeamMat.SetInt("_Cull", (int)CullMode.Off);
        if (s_beaconBeamMat.HasProperty("_Surface")) s_beaconBeamMat.SetFloat("_Surface", 1f);
        s_beaconBeamMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        s_beaconBeamMat.renderQueue = 3015;
    }

    // =========================================================================
    // O'YINIMIZGA OID HAQIQIY 3D XOTIRA YO'LINI YARATISH:
    // =========================================================================

    private void BuildOrEnsureMemoryCourse()
    {
        if (courseRoot != null) return;
        EnsureDreamMaterials();

        movingClouds.Clear();
        windSweepers.Clear();
        slidingBumpers.Clear();
        floatingProps.Clear();

        courseRoot = new GameObject("Dream_Island_Memory_Course");
        courseRoot.transform.position = COURSE_ORIGIN;

        // Haqiqiy o'yin 3D prefablarini yuklash:
        GameObject[] rockPrefabs = new GameObject[]
        {
            IslandAssetRegistry.Load<GameObject>("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Rock_1.prefab"),
            IslandAssetRegistry.Load<GameObject>("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Rock_2.prefab"),
            IslandAssetRegistry.Load<GameObject>("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Rock_3.prefab"),
            IslandAssetRegistry.Load<GameObject>("Assets/ForestVision/Optimized/Rock_single.prefab")
        };
        GameObject rockGroupPrefab = IslandAssetRegistry.Load<GameObject>("Assets/ForestVision/Optimized/Rock_group.prefab");
        GameObject pinePrefab = IslandAssetRegistry.Load<GameObject>("Assets/ForestVision/Optimized/Opt_Pine Tree.prefab");
        GameObject oakPrefab = IslandAssetRegistry.Load<GameObject>("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Oak_Tree.prefab");
        GameObject shipPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Nokobot/ColonialShip/02_Prefabs/Colonial Ship.prefab");
        GameObject barrelRumPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Nokobot/ColonialShip/02_Prefabs/Extra Items/Barrel_Rum.prefab");
        GameObject barrelSimplePrefab = IslandAssetRegistry.Load<GameObject>("Assets/Nokobot/ColonialShip/02_Prefabs/Extra Items/Barrel_Simple.prefab");
        GameObject chestPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Nokobot/ColonialShip/02_Prefabs/Extra Items/Treasure_Chest.prefab");
        GameObject housePrefab = IslandAssetRegistry.Load<GameObject>("Assets/Medieval_house_lite/Prefabs/medieval_house_lite_v2.prefab");
        GameObject lamppostPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Medieval_house_lite/Prefabs/modular elements/lamppost.prefab");
        GameObject balloonPrefab = IslandAssetRegistry.Load<GameObject>("Assets/UNDERPOLY - Free Hot-Air Balloons/Models/Prefabs/V1_HotAirBalloon_1.prefab");
        GameObject watchtowerPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Models/Biskupin_Tower/Biskupin_Tower.fbx");
        GameObject smallFirePrefab = IslandAssetRegistry.Load<GameObject>("Assets/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Small.prefab");
        GameObject medFirePrefab = IslandAssetRegistry.Load<GameObject>("Assets/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Medium.prefab");

        // ---------------------------------------------------------------------
        // 0. START: BANDARGOH YOG'OCH ISKALASI VA HALOKAT KEMASI XOTIRASI (Z = 0..8m)
        // ---------------------------------------------------------------------
        GameObject startPier = CreateRockTimberPlatform(courseRoot.transform, "Start_Harbor_Pier", new Vector3(0f, 0f, 1.5f), new Vector2(8.6f, 9.6f), rockPrefabs[0], true, smallFirePrefab);
        CreateHarborTimberGate(courseRoot.transform, new Vector3(0f, 0f, 5.6f), 5.6f, 4.6f, smallFirePrefab, true);

        // Start iskala chetidagi bochkalar, fonus va xazina sandig'i (yo'lni to'smaydi):
        SpawnCleanDecor(barrelRumPrefab, startPier.transform, new Vector3(-3.3f, 0.02f, -2.6f), Quaternion.Euler(0f, 25f, 0f), Vector3.one * 1.05f);
        SpawnCleanDecor(barrelSimplePrefab, startPier.transform, new Vector3(-2.5f, 0.02f, -3.1f), Quaternion.Euler(0f, -40f, 0f), Vector3.one * 0.95f);
        SpawnCleanDecor(chestPrefab, startPier.transform, new Vector3(3.1f, 0.02f, -2.5f), Quaternion.Euler(0f, -125f, 0f), Vector3.one * 1.1f);
        SpawnCleanDecor(lamppostPrefab, startPier.transform, new Vector3(-3.5f, 0.0f, 2.8f), Quaternion.identity, Vector3.one * 0.95f);

        // ULKAN XOTIRA OBIDASI #1: Tuman qo'ynida qiyshayib muallaq turgan HALOKAT KEMASI (chap tomonda, yo'ldan xavfsiz masofada):
        if (shipPrefab != null)
        {
            GameObject wreckMemory = SpawnCleanDecor(
                shipPrefab,
                courseRoot.transform,
                new Vector3(-32f, -4.8f, 28f),
                Quaternion.Euler(14f, 136f, -17f),
                Vector3.one * 0.92f,
                true);
            wreckMemory.name = "Memory_Shipwreck_Silhouette";
            AddFloatingMotion(wreckMemory, 0.65f, 0.52f, 0.4f, 2.2f);
        }

        // O'ng tomonda tuman ichidagi suzuvchi qarag'ayli qoya orolchasi:
        BuildFloatingMemoryIslet(
            courseRoot.transform,
            "Memory_Forest_Islet_Right",
            new Vector3(31f, -2.4f, 38f),
            rockPrefabs[1] ?? rockGroupPrefab,
            pinePrefab,
            oakPrefab,
            null,
            barrelRumPrefab,
            smallFirePrefab,
            0.55f,
            1.3f);

        // ---------------------------------------------------------------------
        // 1-BOSQICH: KEMA PARCHALARI VA QOYA SUPALARI (Z = 11.5..48m)
        // ---------------------------------------------------------------------
        Vector3[] stage1Pads = new Vector3[]
        {
            new Vector3(0.0f,  0.5f, 11.5f),
            new Vector3(-2.2f, 1.1f, 17.5f),
            new Vector3(1.8f,  1.7f, 23.5f),
            new Vector3(-1.6f, 2.3f, 29.5f),
            new Vector3(2.2f,  3.0f, 35.5f),
            new Vector3(-0.8f, 3.6f, 41.5f),
            new Vector3(0.0f,  4.2f, 48.0f)
        };
        for (int i = 0; i < stage1Pads.Length; i++)
        {
            bool isStageEnd = (i == stage1Pads.Length - 1);
            float sz = isStageEnd ? 5.6f : 4.2f;
            GameObject rockSrc = rockPrefabs[i % 3];
            CreateRockTimberPlatform(courseRoot.transform, "Stage1_RockPlank_" + i, stage1Pads[i], new Vector2(sz, sz), rockSrc, isStageEnd, isStageEnd ? smallFirePrefab : null);
        }

        // ---------------------------------------------------------------------
        // 2-BOSQICH: SUZIB YURUVCHI YOG'OCH KEMA SOLLARI (Z = 55.5..80m)
        // ---------------------------------------------------------------------
        AddMovingRaft(new Vector3(0f, 4.5f, 55.5f), new Vector2(4.5f, 4.5f), new Vector3(3.4f, 0f, 0f), 1.35f, 0f, barrelRumPrefab);
        AddMovingRaft(new Vector3(0f, 5.0f, 63.5f), new Vector2(4.5f, 4.5f), new Vector3(-3.4f, 0f, 0f), 1.45f, 1.4f, null);
        AddMovingRaft(new Vector3(0f, 6.2f, 71.5f), new Vector2(4.6f, 4.6f), new Vector3(0f, 1.6f, 0f), 1.55f, 0.7f, barrelSimplePrefab);
        AddMovingRaft(new Vector3(0f, 6.8f, 80.0f), new Vector2(4.5f, 5.2f), new Vector3(2.8f, 0f, 2.2f), 1.30f, 2.1f, null);

        // ULKAN XOTIRA OBIDASI #2: Osmonda ohista suzib yurgan HAVO SHARI (chap tomonda):
        if (balloonPrefab != null)
        {
            GameObject dreamBalloon = SpawnCleanDecor(
                balloonPrefab,
                courseRoot.transform,
                new Vector3(-24f, 10.5f, 74f),
                Quaternion.Euler(0f, 35f, 0f),
                Vector3.one * 0.65f,
                true);
            dreamBalloon.name = "Memory_HotAirBalloon";
            AddFloatingMotion(dreamBalloon, 1.35f, 0.65f, 0.9f, 5.5f);
        }

        // O'RTA SUPA (Checkpoint 2 — Z = 89.5m): OQSOQOL KULBASI VA GULXAN XOTIRASI:
        GameObject midTerrace = CreateRockTimberPlatform(courseRoot.transform, "Mid_Elder_Terrace", new Vector3(0f, 7.2f, 89.5f), new Vector2(6.8f, 7.2f), rockPrefabs[2], true, smallFirePrefab);
        CreateHarborTimberGate(courseRoot.transform, new Vector3(0f, 7.2f, 92.2f), 5.2f, 4.4f, smallFirePrefab, true);
        SpawnCleanDecor(chestPrefab, midTerrace.transform, new Vector3(-2.6f, 0.02f, -2.2f), Quaternion.Euler(0f, 55f, 0f), Vector3.one);

        // ULKAN XOTIRA OBIDASI #3: O'ng tomonda muallaq qoyada OROL OQSOQOLINING UYI, QARAG'AYLAR VA GULXAN:
        BuildFloatingMemoryIslet(
            courseRoot.transform,
            "Memory_Elder_Cabin_Islet",
            new Vector3(30f, 6.2f, 90f),
            rockPrefabs[0] ?? rockGroupPrefab,
            pinePrefab,
            oakPrefab,
            housePrefab,
            barrelSimplePrefab,
            medFirePrefab,
            0.45f,
            2.4f);

        // ---------------------------------------------------------------------
        // 3-BOSQICH: AYLANUVCHI SINIQ KEMA MACHTALARI KO'PRIGI (Z = 96..136m)
        // ---------------------------------------------------------------------
        CreateRockTimberPlatform(courseRoot.transform, "MastBridge_1", new Vector3(0f, 7.4f, 102.5f), new Vector2(4.4f, 13.5f), rockPrefabs[1], false, null);
        CreateRockTimberPlatform(courseRoot.transform, "MastBridge_2", new Vector3(0f, 7.6f, 117.5f), new Vector2(4.4f, 13.5f), rockPrefabs[2], false, null);
        CreateRockTimberPlatform(courseRoot.transform, "MastBridge_3", new Vector3(0f, 7.8f, 131.0f), new Vector2(5.2f, 10.5f), rockPrefabs[0], true, smallFirePrefab);

        AddBrokenMastSweeper(new Vector3(0f, 7.4f, 102.5f), 4.6f, 82f);
        AddBrokenMastSweeper(new Vector3(0f, 7.6f, 116.5f), 4.8f, -96f);
        AddBrokenMastSweeper(new Vector3(0f, 7.8f, 129.5f), 4.8f, 108f);

        // Chap tomonda yana bir suzuvchi o'rmon qoyasi (yo'ldan ancha chetda):
        BuildFloatingMemoryIslet(
            courseRoot.transform,
            "Memory_Cliff_Pines_Left",
            new Vector3(-31f, 6.5f, 126f),
            rockPrefabs[2] ?? rockGroupPrefab,
            pinePrefab,
            null,
            null,
            chestPrefab,
            smallFirePrefab,
            0.50f,
            3.6f);

        // ---------------------------------------------------------------------
        // 4-BOSQICH: SURILUVCHI KEMA YUK QUTILARI VA CHO'QQI QOYALARI (Z = 139..177m)
        // ---------------------------------------------------------------------
        CreateRockTimberPlatform(courseRoot.transform, "CargoDeck_Walkway", new Vector3(0f, 8.2f, 148.0f), new Vector2(4.3f, 18.5f), rockPrefabs[2], false, null);
        AddSlidingCargoCrate(new Vector3(0f, 9.10f, 143.5f), 3.2f, 2.1f, 0f, barrelRumPrefab);
        AddSlidingCargoCrate(new Vector3(0f, 9.10f, 152.5f), 3.2f, 2.3f, Mathf.PI, barrelSimplePrefab);

        // Oxirgi ko'tariluvchi tog' qoya pog'onalari (marragacha qulay va bir tekis sakrash masofasi bilan):
        CreateRockTimberPlatform(courseRoot.transform, "SummitStep_1", new Vector3(-1.2f, 8.95f, 161.5f), new Vector2(4.6f, 4.6f), rockPrefabs[0], false, null);
        CreateRockTimberPlatform(courseRoot.transform, "SummitStep_2", new Vector3( 1.2f, 9.70f, 167.2f), new Vector2(4.6f, 4.6f), rockPrefabs[1], false, null);
        CreateRockTimberPlatform(courseRoot.transform, "SummitStep_3", new Vector3(-1.0f, 10.45f, 172.9f), new Vector2(4.6f, 4.6f), rockPrefabs[2], false, null);
        CreateRockTimberPlatform(courseRoot.transform, "SummitStep_4", new Vector3( 0.0f, 11.25f, 178.6f), new Vector2(4.8f, 4.8f), rockPrefabs[0], false, smallFirePrefab);

        // ---------------------------------------------------------------------
        // 5-BOSQICH: TOG' CHO'QQISIDAGI QUTQARUV MAYOG'I VA QO'RIQ MINORASI (Z = 182.25..197.75m)
        // ---------------------------------------------------------------------
        Vector3 finishLocal = new Vector3(0f, 12.0f, COURSE_LENGTH);
        GameObject summitSanctuary = CreateRockTimberPlatform(courseRoot.transform, "Finish_Summit_Beacon_Sanctuary", finishLocal, new Vector2(12.6f, 15.5f), rockPrefabs[0], true, smallFirePrefab);
        CreateHarborTimberGate(courseRoot.transform, finishLocal + new Vector3(0f, 0f, -5.2f), 6.8f, 5.4f, smallFirePrefab, true);

        // Mayoq orqasida ulug'vor Qadimiy Yog'och Qo'riq Minorasi (markaziy sahna ochiq qolishi uchun o'ng burchakka surilgan):
        if (watchtowerPrefab != null)
        {
            GameObject tower = SpawnCleanDecor(
                watchtowerPrefab,
                summitSanctuary.transform,
                new Vector3(4.2f, 0f, 5.8f),
                Quaternion.Euler(0f, 195f, 0f),
                Vector3.one,
                false);
            tower.name = "Summit_Memory_Watchtower";
            foreach (Renderer r in tower.GetComponentsInChildren<Renderer>(true))
            {
                r.sharedMaterial = s_watchtowerMat;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            FitStandingPropOnSurface(tower, summitSanctuary.transform, new Vector3(4.2f, 0f, 5.8f), 10.5f);
        }
        GameObject pLeft = SpawnCleanDecor(pinePrefab, summitSanctuary.transform, new Vector3(-4.8f, 0f, 4.6f), Quaternion.Euler(0f, 30f, 0f), Vector3.one);
        FitStandingPropOnSurface(pLeft, summitSanctuary.transform, new Vector3(-4.8f, 0f, 4.6f), 8.5f);
        GameObject pRight = SpawnCleanDecor(pinePrefab, summitSanctuary.transform, new Vector3(5.0f, 0f, 1.8f), Quaternion.Euler(0f, -55f, 0f), Vector3.one);
        FitStandingPropOnSurface(pRight, summitSanctuary.transform, new Vector3(5.0f, 0f, 1.8f), 8.8f);

        // SIRLI UCHRASHUV VAHIYI: Ohirgi to'siqdan sakrab chiqqanda CHOL VA YOVUZ KAMPIR ko'zga tashlanib turadi:
        BuildSummitSecretMeetingVision(summitSanctuary.transform, new Vector3(0f, 0.02f, -2.1f));

        // Markaziy Yonib Turgan QUTQARUV MAYOG'I GULXANI (Haqiqiy olov VFX + Tosh o'choq + Kompas halqasi):
        Vector3 beaconLocal = finishLocal + new Vector3(0f, 0f, 2.6f);
        BuildSummitRescueBeaconAltar(courseRoot.transform, beaconLocal, medFirePrefab ?? smallFirePrefab);

        // ULKAN XOTIRA OBIDASI #4: Mayoq ortidagi oltin shafaqda suzib kelayotgan QUTQARUV KEMASI:
        if (shipPrefab != null)
        {
            GameObject rescueVision = SpawnCleanDecor(
                shipPrefab,
                courseRoot.transform,
                finishLocal + new Vector3(32f, -2.0f, 32f),
                Quaternion.Euler(0f, -142f, 0f),
                Vector3.one * 0.95f,
                true);
            rescueVision.name = "Memory_Rescue_Ship_Horizon";
            AddFloatingMotion(rescueVision, 0.55f, 0.60f, 1.8f, 1.5f);
        }

        finishPortalWorldPos = COURSE_ORIGIN + beaconLocal + new Vector3(0f, 1.1f, 0f);

        // ---------------------------------------------------------------------
        // PASTDAGI CHEKSIZ HAQIQIY TUMAN DENGIZI VA XOTIRA UCHQUNLARI (0 oq sharlar!):
        // ---------------------------------------------------------------------
        BuildVolumetricAbyssMistAndEmbers(courseRoot.transform, rockPrefabs);
    }

    private GameObject CreateRockTimberPlatform(
        Transform parent,
        string name,
        Vector3 topCenterLocal,
        Vector2 sizeXZ,
        GameObject rockPrefab,
        bool addCornerTorches,
        GameObject fireVfxPrefab)
    {
        GameObject plat = new GameObject(name);
        plat.transform.SetParent(parent, false);
        plat.transform.localPosition = topCenterLocal;

        // Silliq tekis qadam qo'yish collideri (sakrashda 100% qulay va aniq):
        BoxCollider col = plat.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, -0.32f, 0f);
        col.size = new Vector3(sizeXZ.x, 0.64f, sizeXZ.y);

        // 1. Yuqori yog'och taxtalar (bandargoh va kema palubasi taxtalari):
        int plankCount = Mathf.Clamp(Mathf.RoundToInt(sizeXZ.x / 0.95f), 3, 9);
        float plankWidth = (sizeXZ.x / plankCount) * 0.93f;
        for (int p = 0; p < plankCount; p++)
        {
            float px = -sizeXZ.x * 0.5f + (p + 0.5f) * (sizeXZ.x / plankCount);
            float hJitter = ((p % 2 == 0) ? 0.0f : -0.012f);
            GameObject board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.name = "Deck_Plank_" + p;
            board.transform.SetParent(plat.transform, false);
            board.transform.localPosition = new Vector3(px, -0.08f + hJitter, 0f);
            board.transform.localScale = new Vector3(plankWidth, 0.16f, sizeXZ.y * 0.98f);
            Renderer br = board.GetComponent<Renderer>();
            br.sharedMaterial = s_weatheredPlankMat;
            br.shadowCastingMode = ShadowCastingMode.Off;
            Destroy(board.GetComponent<Collider>());
        }

        // Ko'ndalang yog'och to'sinlar (Cross-beams):
        for (int s = -1; s <= 1; s += 2)
        {
            GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
            beam.name = "Support_Beam";
            beam.transform.SetParent(plat.transform, false);
            beam.transform.localPosition = new Vector3(0f, -0.24f, s * (sizeXZ.y * 0.38f));
            beam.transform.localScale = new Vector3(sizeXZ.x * 1.02f, 0.20f, 0.30f);
            Renderer mr = beam.GetComponent<Renderer>();
            mr.sharedMaterial = s_darkTimberMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            Destroy(beam.GetComponent<Collider>());
        }

        // 2. Tagidagi haqiqiy 3D qoyatosh asos — aniq Renderer.bounds o'lchami bo'yicha taxta tagiga moslanadi (yo'lga aslo chiqib ketmaydi!):
        if (rockPrefab != null)
        {
            GameObject underRock = SpawnCleanDecor(
                rockPrefab,
                plat.transform,
                Vector3.zero,
                Quaternion.Euler(180f, (topCenterLocal.z * 37f) % 360f, 6f),
                Vector3.one,
                false);
            underRock.name = "Floating_Cliff_Base";
            FitRockUnderDeck(underRock, plat.transform, sizeXZ, 2.8f, -0.22f);
        }
        else
        {
            GameObject stoneBase = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stoneBase.transform.SetParent(plat.transform, false);
            stoneBase.transform.localPosition = new Vector3(0f, -0.68f, 0f);
            stoneBase.transform.localScale = new Vector3(sizeXZ.x * 0.82f, 0.85f, sizeXZ.y * 0.82f);
            Renderer sr = stoneBase.GetComponent<Renderer>();
            sr.sharedMaterial = s_cliffStoneMat;
            sr.shadowCastingMode = ShadowCastingMode.Off;
            Destroy(stoneBase.GetComponent<Collider>());
        }

        // 3. Muhim tayanch supalarda yonib turgan yog'och mash'alalar:
        if (addCornerTorches)
        {
            float tx = sizeXZ.x * 0.46f;
            float tz = sizeXZ.y * 0.42f;
            CreateStandingTorchPost(plat.transform, new Vector3(-tx, 0f, tz), fireVfxPrefab, false);
            CreateStandingTorchPost(plat.transform, new Vector3(tx, 0f, tz), fireVfxPrefab, false);
        }

        return plat;
    }

    private void CreateStandingTorchPost(Transform parent, Vector3 localBasePos, GameObject fireVfxPrefab, bool includePointLight)
    {
        GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        post.name = "Memory_Torch_Post";
        post.transform.SetParent(parent, false);
        post.transform.localPosition = localBasePos + new Vector3(0f, 0.85f, 0f);
        post.transform.localScale = new Vector3(0.14f, 0.85f, 0.14f);
        Renderer pr = post.GetComponent<Renderer>();
        pr.sharedMaterial = s_darkTimberMat;
        pr.shadowCastingMode = ShadowCastingMode.Off;
        Destroy(post.GetComponent<Collider>());

        GameObject brazier = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        brazier.transform.SetParent(parent, false);
        brazier.transform.localPosition = localBasePos + new Vector3(0f, 1.72f, 0f);
        brazier.transform.localScale = new Vector3(0.28f, 0.10f, 0.28f);
        Renderer br = brazier.GetComponent<Renderer>();
        br.sharedMaterial = s_forgedIronMat;
        br.shadowCastingMode = ShadowCastingMode.Off;
        Destroy(brazier.GetComponent<Collider>());

        if (fireVfxPrefab != null)
        {
            GameObject flame = Instantiate(fireVfxPrefab, parent);
            flame.name = "Torch_Flame_VFX";
            flame.transform.localPosition = localBasePos + new Vector3(0f, 1.80f, 0f);
            flame.transform.localScale = Vector3.one * 0.55f;
            StripAudioAndCollidersOnly(flame);
        }
        else
        {
            GameObject ember = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ember.transform.SetParent(parent, false);
            ember.transform.localPosition = localBasePos + new Vector3(0f, 1.86f, 0f);
            ember.transform.localScale = new Vector3(0.24f, 0.34f, 0.24f);
            Renderer er = ember.GetComponent<Renderer>();
            er.sharedMaterial = s_amberGlowMat;
            er.shadowCastingMode = ShadowCastingMode.Off;
            Destroy(ember.GetComponent<Collider>());
        }

        if (includePointLight)
        {
            GameObject lightGo = new GameObject("Torch_WarmLight");
            lightGo.transform.SetParent(parent, false);
            lightGo.transform.localPosition = localBasePos + new Vector3(0f, 2.05f, 0f);
            Light lt = lightGo.AddComponent<Light>();
            lt.type = LightType.Point;
            lt.color = new Color(1.0f, 0.72f, 0.32f);
            lt.range = 18f;
            lt.intensity = 2.6f;
            lt.shadows = LightShadows.None;
        }
    }

    private void CreateHarborTimberGate(Transform parent, Vector3 baseLocalPos, float width, float height, GameObject fireVfxPrefab, bool withWarmLight)
    {
        GameObject gate = new GameObject("Harbor_Timber_Gate");
        gate.transform.SetParent(parent, false);
        gate.transform.localPosition = baseLocalPos;

        float halfW = width * 0.5f;
        for (int s = -1; s <= 1; s += 2)
        {
            GameObject col = GameObject.CreatePrimitive(PrimitiveType.Cube);
            col.transform.SetParent(gate.transform, false);
            col.transform.localPosition = new Vector3(s * halfW, height * 0.5f, 0f);
            col.transform.localScale = new Vector3(0.42f, height, 0.42f);
            Renderer r = col.GetComponent<Renderer>();
            r.sharedMaterial = s_darkTimberMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            Destroy(col.GetComponent<Collider>());

            // Tosh poydevor:
            GameObject plinth = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plinth.transform.SetParent(gate.transform, false);
            plinth.transform.localPosition = new Vector3(s * halfW, 0.28f, 0f);
            plinth.transform.localScale = new Vector3(0.68f, 0.56f, 0.68f);
            Renderer pr = plinth.GetComponent<Renderer>();
            pr.sharedMaterial = s_cliffStoneMat;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            Destroy(plinth.GetComponent<Collider>());
        }

        // Yuqori yog'och to'sin + temir halqalar:
        GameObject lintel = GameObject.CreatePrimitive(PrimitiveType.Cube);
        lintel.transform.SetParent(gate.transform, false);
        lintel.transform.localPosition = new Vector3(0f, height + 0.18f, 0f);
        lintel.transform.localScale = new Vector3(width + 1.2f, 0.44f, 0.52f);
        Renderer lr = lintel.GetComponent<Renderer>();
        lr.sharedMaterial = s_weatheredPlankMat;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        Destroy(lintel.GetComponent<Collider>());

        CreateStandingTorchPost(gate.transform, new Vector3(-halfW, height * 0.55f, -0.28f), fireVfxPrefab, withWarmLight);
        CreateStandingTorchPost(gate.transform, new Vector3(halfW, height * 0.55f, -0.28f), fireVfxPrefab, false);
    }

    private void AddMovingRaft(Vector3 baseLocalPos, Vector2 sizeXZ, Vector3 moveOffset, float speed, float phase, GameObject cornerBarrelPrefab)
    {
        GameObject raft = new GameObject("Moving_Shipwreck_Raft");
        raft.transform.SetParent(courseRoot.transform, false);
        raft.transform.localPosition = baseLocalPos;

        BoxCollider col = raft.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, -0.26f, 0f);
        col.size = new Vector3(sizeXZ.x, 0.52f, sizeXZ.y);

        // Pastki suzuvchi xodalar (Logs):
        int logCount = 5;
        for (int i = 0; i < logCount; i++)
        {
            float lx = Mathf.Lerp(-sizeXZ.x * 0.42f, sizeXZ.x * 0.42f, i / (float)(logCount - 1));
            GameObject log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            log.transform.SetParent(raft.transform, false);
            log.transform.localPosition = new Vector3(lx, -0.28f, 0f);
            log.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            log.transform.localScale = new Vector3(0.42f, sizeXZ.y * 0.50f, 0.42f);
            Renderer lr = log.GetComponent<Renderer>();
            lr.sharedMaterial = s_darkTimberMat;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            Destroy(log.GetComponent<Collider>());
        }

        // Ustki paluba taxtalari:
        GameObject deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
        deck.transform.SetParent(raft.transform, false);
        deck.transform.localPosition = new Vector3(0f, -0.07f, 0f);
        deck.transform.localScale = new Vector3(sizeXZ.x * 0.96f, 0.14f, sizeXZ.y * 0.94f);
        Renderer dr = deck.GetComponent<Renderer>();
        dr.sharedMaterial = s_weatheredPlankMat;
        dr.shadowCastingMode = ShadowCastingMode.Off;
        Destroy(deck.GetComponent<Collider>());

        // Sol burchagida iliq fonus ustuni:
        Vector3 postPos = new Vector3(sizeXZ.x * 0.42f, 0f, sizeXZ.y * 0.40f);
        GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        post.transform.SetParent(raft.transform, false);
        post.transform.localPosition = postPos + new Vector3(0f, 0.55f, 0f);
        post.transform.localScale = new Vector3(0.11f, 0.55f, 0.11f);
        post.GetComponent<Renderer>().sharedMaterial = s_darkTimberMat;
        Destroy(post.GetComponent<Collider>());

        GameObject lantern = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        lantern.transform.SetParent(raft.transform, false);
        lantern.transform.localPosition = postPos + new Vector3(0f, 1.15f, 0f);
        lantern.transform.localScale = Vector3.one * 0.24f;
        lantern.GetComponent<Renderer>().sharedMaterial = s_amberGlowMat;
        Destroy(lantern.GetComponent<Collider>());

        if (cornerBarrelPrefab != null)
        {
            SpawnCleanDecor(cornerBarrelPrefab, raft.transform, new Vector3(-sizeXZ.x * 0.36f, 0.0f, -sizeXZ.y * 0.34f), Quaternion.Euler(0f, 32f, 0f), Vector3.one * 0.78f);
        }

        DreamMovingCloud mover = raft.AddComponent<DreamMovingCloud>();
        mover.Initialize(baseLocalPos, moveOffset, speed, phase);
        movingClouds.Add(mover);
    }

    private void AddBrokenMastSweeper(Vector3 centerLocalPos, float totalSpan, float degPerSec)
    {
        GameObject root = new GameObject("Broken_Ship_Mast_Sweeper");
        root.transform.SetParent(courseRoot.transform, false);
        root.transform.localPosition = centerLocalPos + new Vector3(0f, 0.50f, 0f);

        // Temir capstan g'altak markazi:
        GameObject hub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        hub.transform.SetParent(root.transform, false);
        hub.transform.localScale = new Vector3(0.68f, 0.46f, 0.68f);
        Renderer hr = hub.GetComponent<Renderer>();
        hr.sharedMaterial = s_forgedIronMat;
        hr.shadowCastingMode = ShadowCastingMode.Off;
        Destroy(hub.GetComponent<Collider>());

        // Aylanuvchi yog'och kema machtasi (xodasi):
        GameObject spar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        spar.transform.SetParent(root.transform, false);
        spar.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        spar.transform.localScale = new Vector3(0.28f, totalSpan * 0.5f, 0.28f);
        Renderer br = spar.GetComponent<Renderer>();
        br.sharedMaterial = s_darkTimberMat;
        br.shadowCastingMode = ShadowCastingMode.Off;
        Destroy(spar.GetComponent<Collider>());

        // Ikkala uchida ogohlantiruvchi cho'g' fonuslar:
        for (int s = -1; s <= 1; s += 2)
        {
            GameObject tip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            tip.transform.SetParent(root.transform, false);
            tip.transform.localPosition = new Vector3(0f, 0f, s * (totalSpan * 0.48f));
            tip.transform.localScale = Vector3.one * 0.32f;
            Renderer tr = tip.GetComponent<Renderer>();
            tr.sharedMaterial = s_amberGlowMat;
            tr.shadowCastingMode = ShadowCastingMode.Off;
            Destroy(tip.GetComponent<Collider>());
        }

        DreamWindSweeper sw = root.AddComponent<DreamWindSweeper>();
        sw.halfLength = totalSpan * 0.5f;
        sw.angularSpeed = degPerSec;
        windSweepers.Add(sw);
    }

    private void AddSlidingCargoCrate(Vector3 centerLocalPos, float travelHalfWidth, float speed, float phase, GameObject topBarrelPrefab)
    {
        GameObject crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
        crate.name = "Sliding_Ship_Cargo_Crate";
        crate.transform.SetParent(courseRoot.transform, false);
        crate.transform.localPosition = centerLocalPos;
        crate.transform.localScale = new Vector3(1.55f, 1.70f, 1.40f);
        Renderer r = crate.GetComponent<Renderer>();
        r.sharedMaterial = s_crateWoodMat;
        r.shadowCastingMode = ShadowCastingMode.Off;

        // Temir belbog' hoshiyasi:
        GameObject ironBand = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ironBand.transform.SetParent(crate.transform, false);
        ironBand.transform.localPosition = Vector3.zero;
        ironBand.transform.localScale = new Vector3(1.03f, 0.16f, 1.03f);
        Renderer ir = ironBand.GetComponent<Renderer>();
        ir.sharedMaterial = s_forgedIronMat;
        ir.shadowCastingMode = ShadowCastingMode.Off;
        Destroy(ironBand.GetComponent<Collider>());

        if (topBarrelPrefab != null)
        {
            SpawnCleanDecor(topBarrelPrefab, crate.transform, new Vector3(0f, 0.52f, 0f), Quaternion.Euler(0f, 20f, 90f), new Vector3(0.45f, 0.45f, 0.45f));
        }

        DreamSlidingBumper sb = crate.AddComponent<DreamSlidingBumper>();
        sb.Initialize(centerLocalPos, travelHalfWidth, speed, phase);
        slidingBumpers.Add(sb);
    }

    private void BuildFloatingMemoryIslet(
        Transform parent,
        string name,
        Vector3 localPos,
        GameObject rockPrefab,
        GameObject pinePrefab,
        GameObject oakPrefab,
        GameObject cabinPrefab,
        GameObject propPrefab,
        GameObject fireVfxPrefab,
        float bobAmp,
        float phase)
    {
        GameObject islet = new GameObject(name);
        islet.transform.SetParent(parent, false);
        islet.transform.localPosition = localPos;

        if (rockPrefab != null)
        {
            GameObject isletRock = SpawnCleanDecor(rockPrefab, islet.transform, Vector3.zero, Quaternion.Euler(180f, phase * 55f, 0f), Vector3.one);
            FitRockUnderDeck(isletRock, islet.transform, new Vector2(13.5f, 13.5f), 5.5f, -0.45f);
        }

        GameObject topSlab = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        topSlab.transform.SetParent(islet.transform, false);
        topSlab.transform.localPosition = new Vector3(0f, -0.35f, 0f);
        topSlab.transform.localScale = new Vector3(12.5f, 0.45f, 12.5f);
        Renderer sr = topSlab.GetComponent<Renderer>();
        sr.sharedMaterial = s_cliffStoneMat;
        sr.shadowCastingMode = ShadowCastingMode.Off;
        Destroy(topSlab.GetComponent<Collider>());

        if (cabinPrefab != null)
        {
            SpawnCleanDecor(cabinPrefab, islet.transform, new Vector3(1.2f, 0.05f, 0.6f), Quaternion.Euler(0f, -118f, 0f), Vector3.one * 0.78f);
        }
        if (pinePrefab != null)
        {
            SpawnCleanDecor(pinePrefab, islet.transform, new Vector3(-3.6f, 0.0f, 2.8f), Quaternion.Euler(0f, 25f, 0f), Vector3.one * 0.80f);
            SpawnCleanDecor(pinePrefab, islet.transform, new Vector3(3.8f, 0.0f, -3.2f), Quaternion.Euler(0f, 145f, 0f), Vector3.one * 0.72f);
        }
        if (oakPrefab != null && cabinPrefab == null)
        {
            SpawnCleanDecor(oakPrefab, islet.transform, new Vector3(0.4f, 0.0f, -1.2f), Quaternion.Euler(0f, 80f, 0f), Vector3.one * 0.75f);
        }
        if (propPrefab != null)
        {
            SpawnCleanDecor(propPrefab, islet.transform, new Vector3(-2.6f, 0.1f, -2.0f), Quaternion.Euler(0f, 40f, 0f), Vector3.one * 1.1f);
        }
        if (fireVfxPrefab != null)
        {
            GameObject campFlame = Instantiate(fireVfxPrefab, islet.transform);
            campFlame.transform.localPosition = new Vector3(-2.4f, 0.15f, -0.6f);
            campFlame.transform.localScale = Vector3.one * 0.95f;
            StripAudioAndCollidersOnly(campFlame);
        }

        AddFloatingMotion(islet, bobAmp, 0.48f, phase, 1.8f);
    }

    private void BuildSummitRescueBeaconAltar(Transform parent, Vector3 finishLocal, GameObject fireVfxPrefab)
    {
        GameObject altar = new GameObject("Summit_Rescue_Beacon_Altar");
        altar.transform.SetParent(parent, false);
        altar.transform.localPosition = finishLocal;

        // 1. Tosh gulxan halqasi:
        for (int i = 0; i < 10; i++)
        {
            float ang = (i / 10f) * Mathf.PI * 2f;
            GameObject st = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            st.transform.SetParent(altar.transform, false);
            st.transform.localPosition = new Vector3(Mathf.Cos(ang) * 1.55f, 0.22f, Mathf.Sin(ang) * 1.55f);
            st.transform.localScale = new Vector3(0.68f, 0.48f, 0.62f);
            Renderer r = st.GetComponent<Renderer>();
            r.sharedMaterial = s_cliffStoneMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            Destroy(st.GetComponent<Collider>());
        }

        // Piramida shaklida taxlangan mayoq o'tinlari:
        for (int i = 0; i < 6; i++)
        {
            float ang = (i / 6f) * 360f;
            GameObject log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            log.transform.SetParent(altar.transform, false);
            log.transform.localPosition = new Vector3(0f, 0.65f, 0f);
            log.transform.localRotation = Quaternion.Euler(28f, ang, 0f);
            log.transform.localScale = new Vector3(0.22f, 0.95f, 0.22f);
            Renderer lr = log.GetComponent<Renderer>();
            lr.sharedMaterial = s_darkTimberMat;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            Destroy(log.GetComponent<Collider>());
        }

        // 2. Haqiqiy gurillab yonayotgan Mayoq Olovi + iliq yorug'lik:
        if (fireVfxPrefab != null)
        {
            GameObject beaconFire = Instantiate(fireVfxPrefab, altar.transform);
            beaconFire.name = "Rescue_Beacon_Blaze";
            beaconFire.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            beaconFire.transform.localScale = Vector3.one * 1.85f;
            StripAudioAndCollidersOnly(beaconFire);
        }

        GameObject beaconLightObj = new GameObject("Summit_Beacon_WarmLight");
        beaconLightObj.transform.SetParent(altar.transform, false);
        beaconLightObj.transform.localPosition = new Vector3(0f, 2.8f, 0f);
        Light bl = beaconLightObj.AddComponent<Light>();
        bl.type = LightType.Point;
        bl.color = new Color(1.0f, 0.76f, 0.34f);
        bl.range = 32f;
        bl.intensity = 4.5f;
        bl.shadows = LightShadows.None;

        // 3. Osmonga ko'tariluvchi YUMSHOQ SHAFFOF MAYOQ NUR USTUNI (uzoqdagi startdan ham mayoq ko'rinib turadi):
        GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        shaft.name = "Beacon_Sky_LightShaft";
        shaft.transform.SetParent(altar.transform, false);
        shaft.transform.localPosition = new Vector3(0f, 18.0f, 0f);
        shaft.transform.localScale = new Vector3(2.2f, 17.5f, 2.2f);
        Renderer sr = shaft.GetComponent<Renderer>();
        sr.sharedMaterial = s_beaconBeamMat;
        sr.shadowCastingMode = ShadowCastingMode.Off;
        sr.receiveShadows = false;
        Destroy(shaft.GetComponent<Collider>());

        // 4. Mayoq tepasida ohista aylanuvchi Qadimiy Kompas / Astrolyabiya halqasi:
        GameObject ringHolder = new GameObject("Beacon_Compass_Ring");
        ringHolder.transform.SetParent(altar.transform, false);
        ringHolder.transform.localPosition = new Vector3(0f, 3.4f, 0f);
        finishRingSpin = ringHolder.transform;
        for (int k = 0; k < 8; k++)
        {
            float ang = (k / 8f) * Mathf.PI * 2f;
            GameObject spoke = GameObject.CreatePrimitive(PrimitiveType.Cube);
            spoke.transform.SetParent(finishRingSpin, false);
            spoke.transform.localPosition = new Vector3(Mathf.Cos(ang) * 1.85f, 0f, Mathf.Sin(ang) * 1.85f);
            spoke.transform.localRotation = Quaternion.Euler(0f, -ang * Mathf.Rad2Deg, 45f);
            spoke.transform.localScale = (k % 2 == 0) ? new Vector3(0.28f, 0.28f, 0.28f) : new Vector3(0.18f, 0.18f, 0.18f);
            Renderer gr = spoke.GetComponent<Renderer>();
            gr.sharedMaterial = (k % 2 == 0) ? s_amberGlowMat : s_forgedIronMat;
            gr.shadowCastingMode = ShadowCastingMode.Off;
            Destroy(spoke.GetComponent<Collider>());
        }
    }

    private string GetSecretMeetingDialogue(int memoryIndex)
    {
        switch (memoryIndex)
        {
            case 0:
                return Loc.T(
                    "YOVUZ KAMPIR: \"U uyg'onyapti... Qutqaruv mayog'iga yetishiga yo'l qo'yma!\"\nCHOL: \"Jim bo'l! Sirimizni bilib qolsa, hammasi barbod bo'ladi...\"",
                    "EVIL HAG: \"He is waking up... Do not let him reach the beacon!\"\nHERMIT: \"Quiet! If he uncovers our secret, everything is ruined...\"",
                    "ЗЛАЯ ВЕДЬМА: \"Он пробуждается... Не пускай его к маяку!\"\nСТАРИК: \"Тише! Узнает нашу тайну — всё рухнет...\"");
            case 1:
                return Loc.T(
                    "CHOL: \"Kema halokatini sen boshlaganding — endi menga nega kelding?\"\nYOVUZ KAMPIR: \"Tuman ortidagi bitim hali tugamadi, chol...\"",
                    "HERMIT: \"You brought on the shipwreck—why come back to me now?\"\nEVIL HAG: \"The pact beyond the mist is not over yet, old man...\"",
                    "СТАРИК: \"Это ты накликала крушение — зачем вернулась?\"\nЗЛАЯ ВЕДЬМА: \"Сделка за туманом ещё не окончена, старик...\"");
            case 2:
                return Loc.T(
                    "YOVUZ KAMPIR: \"Qonli oy tunida ichgan qasamingni unutdingmi?\"\nCHOL: \"U yaqinlashmoqda! Hoziroq g'oyib bo'l, ikkimizni ham fosh qilasan!\"",
                    "EVIL HAG: \"Have you forgotten the oath you swore beneath the blood moon?\"\nHERMIT: \"He is getting closer! Vanish now or you expose us both!\"",
                    "ЗЛАЯ ВЕДЬМА: \"Забыл клятву под кровавой луной?\"\nСТАРИК: \"Он всё ближе! Исчезай немедленно, иначе выдашь нас!\"");
            default:
                return Loc.T(
                    "YOVUZ KAMPIR: \"Vaqt tugayapti — suv ortidagi sir oshkor bo'lmoqda!\"\nCHOL: \"Tezroq ket, u cho'qqiga chiqib bo'ldi!\"",
                    "EVIL HAG: \"Time runs short—the secret beyond the waters is slipping out!\"\nHERMIT: \"Quickly, leave—he has nearly reached the summit!\"",
                    "ЗЛАЯ ВЕДЬМА: \"Время на исходе — тайна за водой вот-вот раскроется!\"\nСТАРИК: \"Уходи быстрее, он уже на вершине!\"");
        }
    }

    private void ResetVisionEncounter()
    {
        if (visionVanishCoroutine != null)
        {
            StopCoroutine(visionVanishCoroutine);
            visionVanishCoroutine = null;
        }

        visionDialogueTriggered = false;
        visionVanishing = false;
        visionVanished = false;

        if (visionRoot != null)
        {
            visionRoot.SetActive(true);
        }
        if (visionCholObj != null)
        {
            visionCholObj.transform.localScale = Vector3.one;
            visionCholObj.transform.localRotation = cholBaseMeetingRot;
        }
        if (visionKampirObj != null)
        {
            visionKampirObj.transform.localScale = Vector3.one * 0.92f;
            visionKampirObj.transform.localRotation = kampirBaseMeetingRot;
        }
        if (visionAuraLight != null)
        {
            visionAuraLight.color = new Color(0.72f, 0.34f, 0.96f);
            visionAuraLight.intensity = 4.2f;
            visionAuraLight.range = 13.0f;
        }
        if (visionVanishSmokePS != null)
        {
            visionVanishSmokePS.Clear(true);
        }
        if (visionVanishEmberPS != null)
        {
            visionVanishEmberPS.Clear(true);
        }
    }

    private IEnumerator VisionClimaxWakeRoutine(FirstPersonPlayerController player)
    {
        if (visionRoot == null)
        {
            visionVanished = true;
            visionVanishing = false;
            visionVanishCoroutine = null;
            reachedFinish = true;
            isParkourActive = false;
            yield break;
        }

        Vector3 playerWorldPos = player != null ? player.transform.position : visionWorldCenter - Vector3.forward * 4.5f;

        Quaternion cholStartWorldRot = visionCholObj != null ? visionCholObj.transform.rotation : Quaternion.identity;
        Quaternion kampirStartWorldRot = visionKampirObj != null ? visionKampirObj.transform.rotation : Quaternion.identity;

        Quaternion cholLookRot = cholStartWorldRot;
        if (visionCholObj != null)
        {
            Vector3 dir = playerWorldPos - visionCholObj.transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f) cholLookRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }

        Quaternion kampirLookRot = kampirStartWorldRot;
        if (visionKampirObj != null)
        {
            Vector3 dir = playerWorldPos - visionKampirObj.transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f) kampirLookRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }

        if (sfxHermitWhisper != null)
        {
            PlayDreamOneShot(sfxHermitWhisper, 0.65f, 1.04f);
        }

        // 1-faza (0.42s): Chol ham, Yovuz Kampir ham g'oyib bo'lmaydi — ikkalasi birga cho'chib o'yinchiga buriladi!
        float elapsed = 0f;
        const float startleDur = 0.42f;
        while (elapsed < startleDur)
        {
            elapsed += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / startleDur));

            if (visionCholObj != null)
                visionCholObj.transform.rotation = Quaternion.Slerp(cholStartWorldRot, cholLookRot, k);
            if (visionKampirObj != null)
                visionKampirObj.transform.rotation = Quaternion.Slerp(kampirStartWorldRot, kampirLookRot, k);

            if (cholHead != null)
                cholHead.localRotation = Quaternion.Slerp(cholHead.localRotation, Quaternion.Euler(-12f, 0f, 0f), k);
            if (kampirHead != null)
                kampirHead.localRotation = Quaternion.Slerp(kampirHead.localRotation, Quaternion.Euler(-14f, 0f, 0f), k);

            if (visionAuraLight != null)
            {
                visionAuraLight.intensity = Mathf.Lerp(4.2f, 8.2f, k);
                visionAuraLight.color = Color.Lerp(new Color(0.72f, 0.34f, 0.96f), new Color(1.0f, 0.52f, 0.92f), k);
            }
            yield return null;
        }

        // Hayrat va uyg'onish lahzasi — ular qarshida turgancha qahramonimiz tushidan uyg'onadi:
        PlayDreamOneShot(sfxVisionVanish, 0.85f, 1.05f);
        ShowMemorySubtitle(
            Loc.T(
                "CHOL: \"U... u hamma gapimizni eshitib qoldi!\"\nYOVUZ KAMPIR: \"Uyg'onib ketishiga yo'l qo'yma!!\"",
                "HERMIT: \"He... he overheard everything!\"\nEVIL HAG: \"Do not let him wake up!!\"",
                "СТАРИК: \"Он... он всё слышал!\"\nЗЛАЯ ВЕДЬМА: \"Не дай ему проснуться!!\""),
            5.2f);

        if (visionVanishSmokePS != null) visionVanishSmokePS.Emit(24);
        if (visionVanishEmberPS != null) visionVanishEmberPS.Emit(30);

        yield return new WaitForSeconds(1.25f);

        PlayDreamOneShot(sfxQuestWin, 0.95f, 1.0f);
        visionVanished = true;
        visionVanishing = false;
        visionVanishCoroutine = null;
        reachedFinish = true;
        isParkourActive = false;
    }

    private static void EnsureVisionMaterials()
    {
        if (s_dreamHermitMat != null) return;

        Shader urpLit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");

        s_dreamHermitMat = CreatePbrMaterial(
            urpLit,
            "Dream_CholHermit_Mat",
            "Assets/Models/Ch39_Textures/Ch39_1001_Diffuse.png",
            "Assets/Models/Ch39_Textures/Ch39_1001_Normal.png",
            new Color(0.92f, 0.88f, 0.82f),
            0.22f,
            0.0f,
            Vector2.one);

        s_hagSkinClothMat = CreatePbrMaterial(
            urpLit,
            "Dream_YovuzKampirBody_Mat",
            "Assets/Models/Ch39_Textures/Ch39_1001_Diffuse.png",
            "Assets/Models/Ch39_Textures/Ch39_1001_Normal.png",
            new Color(0.46f, 0.36f, 0.52f),
            0.18f,
            0.0f,
            Vector2.one);

        s_hagDarkCloakMat = new Material(urpLit) { name = "Dream_YovuzKampirCloak_Mat" };
        Color cloakCol = new Color(0.09f, 0.06f, 0.14f);
        s_hagDarkCloakMat.color = cloakCol;
        if (s_hagDarkCloakMat.HasProperty("_BaseColor")) s_hagDarkCloakMat.SetColor("_BaseColor", cloakCol);
        if (s_hagDarkCloakMat.HasProperty("_Smoothness")) s_hagDarkCloakMat.SetFloat("_Smoothness", 0.12f);

        s_hagHairMat = new Material(urpLit) { name = "Dream_YovuzKampirHair_Mat" };
        Color hairCol = new Color(0.56f, 0.56f, 0.62f);
        s_hagHairMat.color = hairCol;
        if (s_hagHairMat.HasProperty("_BaseColor")) s_hagHairMat.SetColor("_BaseColor", hairCol);
        if (s_hagHairMat.HasProperty("_Smoothness")) s_hagHairMat.SetFloat("_Smoothness", 0.10f);

        s_elderBeardMat = new Material(urpLit) { name = "Dream_CholBeard_Mat" };
        Color beardCol = new Color(0.84f, 0.85f, 0.88f);
        s_elderBeardMat.color = beardCol;
        if (s_elderBeardMat.HasProperty("_BaseColor")) s_elderBeardMat.SetColor("_BaseColor", beardCol);
        if (s_elderBeardMat.HasProperty("_Smoothness")) s_elderBeardMat.SetFloat("_Smoothness", 0.14f);

        s_hagGlowMat = new Material(urpLit) { name = "Dream_YovuzKampirGlow_Mat" };
        Color glowCol = new Color(0.86f, 0.20f, 0.96f);
        s_hagGlowMat.color = glowCol;
        if (s_hagGlowMat.HasProperty("_BaseColor")) s_hagGlowMat.SetColor("_BaseColor", glowCol);
        if (s_hagGlowMat.HasProperty("_EmissionColor"))
        {
            s_hagGlowMat.SetColor("_EmissionColor", glowCol * 2.6f);
            s_hagGlowMat.EnableKeyword("_EMISSION");
        }
    }

    private static Transform FindVisionBone(Transform root, params string[] names)
    {
        if (root == null) return null;
        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        foreach (string n in names)
        {
            for (int i = 0; i < all.Length; i++)
            {
                string tName = all[i].name;
                if (string.Equals(tName, n, System.StringComparison.OrdinalIgnoreCase) ||
                    tName.EndsWith(":" + n, System.StringComparison.OrdinalIgnoreCase) ||
                    tName.IndexOf(n, System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return all[i];
                }
            }
        }
        return null;
    }

    private static void SetupVisionCharacterAnimator(GameObject charObj)
    {
        if (charObj == null) return;
        RuntimeAnimatorController ctrl = IslandAssetRegistry.Load<RuntimeAnimatorController>("Assets/Animations/PlayerAnimator.controller");
        if (ctrl == null) return;

        Animator anim = charObj.GetComponent<Animator>();
        if (anim == null) anim = charObj.AddComponent<Animator>();
        if (anim.avatar == null)
        {
            Avatar av = IslandAssetRegistry.LoadAvatar("Assets/Models/Ch39_Hermit.fbx")
                     ?? IslandAssetRegistry.LoadAvatar("Assets/Models/Breathing_Idle.fbx");
            if (av != null) anim.avatar = av;
        }
        anim.runtimeAnimatorController = ctrl;
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        anim.Rebind();
        anim.Update(0f);

        if (anim.isInitialized)
        {
            AnimatorControllerParameter[] pars = anim.parameters;
            for (int i = 0; i < pars.Length; i++)
            {
                string p = pars[i].name;
                if (p == "IsGrounded") anim.SetBool(p, true);
                else if (p == "IsRunning" || p == "IsSprinting" || p == "IsCrouching" || p == "HasWeapon") anim.SetBool(p, false);
            }
            if (anim.HasState(0, Animator.StringToHash("Unarmed_Idle")))
            {
                anim.Play("Unarmed_Idle", 0, 0f);
            }
        }
    }

    private static GameObject CreateVisionDetail(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat, bool compensateRigScale = true)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = name;
        part.transform.SetParent(parent, false);
        float invScale = 1f;
        if (compensateRigScale && parent != null)
        {
            Vector3 ls = parent.lossyScale;
            float avg = (Mathf.Abs(ls.x) + Mathf.Abs(ls.y) + Mathf.Abs(ls.z)) / 3f;
            if (avg > 0.0001f && (avg < 0.2f || avg > 5.0f))
            {
                invScale = 1f / avg;
            }
        }
        part.transform.localPosition = localPos * invScale;
        part.transform.localRotation = Quaternion.Euler(localEuler);
        part.transform.localScale = localScale * invScale;
        Collider c = part.GetComponent<Collider>();
        if (c != null) Destroy(c);
        Renderer r = part.GetComponent<Renderer>();
        if (r != null)
        {
            if (mat != null) r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }
        return part;
    }

    private void BuildSummitSecretMeetingVision(Transform sanctuaryParent, Vector3 meetingLocalPos)
    {
        EnsureVisionMaterials();

        visionRoot = new GameObject("Summit_Secret_Meeting_Vision");
        visionRoot.transform.SetParent(sanctuaryParent, false);
        visionRoot.transform.localPosition = meetingLocalPos;
        visionWorldCenter = sanctuaryParent.TransformPoint(meetingLocalPos);

        GameObject hermitPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Models/Ch39_Hermit.fbx");

        // -----------------------------------------------------------------
        // 1. CHOL (Orol cholining vahiy timsoli — o'ng tomonda, kampirga yuzlangan):
        // -----------------------------------------------------------------
        cholBaseMeetingRot = Quaternion.Euler(0f, -104f, 0f);
        if (hermitPrefab != null)
        {
            visionCholObj = Instantiate(hermitPrefab, visionRoot.transform);
        }
        else
        {
            visionCholObj = new GameObject("Dream_Vision_Chol");
            visionCholObj.transform.SetParent(visionRoot.transform, false);
            CreateVisionDetail(PrimitiveType.Capsule, "Chol_BodyFallback", visionCholObj.transform, new Vector3(0f, 0.9f, 0f), Vector3.zero, new Vector3(0.45f, 0.85f, 0.45f), s_dreamHermitMat);
            CreateVisionDetail(PrimitiveType.Sphere, "Chol_HeadFallback", visionCholObj.transform, new Vector3(0f, 1.62f, 0f), Vector3.zero, new Vector3(0.28f, 0.30f, 0.28f), s_dreamHermitMat);
        }
        visionCholObj.name = "Dream_Vision_Chol";
        visionCholObj.transform.localPosition = new Vector3(1.25f, 0f, 0.15f);
        visionCholObj.transform.localRotation = cholBaseMeetingRot;
        visionCholObj.transform.localScale = Vector3.one;

        foreach (Collider c in visionCholObj.GetComponentsInChildren<Collider>(true)) Destroy(c);
        foreach (Rigidbody rb in visionCholObj.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
        foreach (AudioSource a in visionCholObj.GetComponentsInChildren<AudioSource>(true)) Destroy(a);
        foreach (Renderer r in visionCholObj.GetComponentsInChildren<Renderer>(true))
        {
            r.sharedMaterial = s_dreamHermitMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }
        SetupVisionCharacterAnimator(visionCholObj);

        cholSpine = FindVisionBone(visionCholObj.transform, "Spine2", "Spine1", "Spine");
        cholHead = FindVisionBone(visionCholObj.transform, "Head", "Chol_HeadFallback", "Neck");
        cholLeftArm = FindVisionBone(visionCholObj.transform, "LeftArm", "LeftUpperArm");
        cholRightArm = FindVisionBone(visionCholObj.transform, "RightArm", "RightUpperArm");
        Transform cholRightHand = FindVisionBone(visionCholObj.transform, "RightHand", "Hand_R");

        if (cholHead != null)
        {
            CreateVisionDetail(PrimitiveType.Sphere, "Chol_Beard", cholHead, new Vector3(0f, -0.05f, 0.08f), new Vector3(14f, 0f, 0f), new Vector3(0.11f, 0.19f, 0.08f), s_elderBeardMat);
            CreateVisionDetail(PrimitiveType.Capsule, "Chol_Mustache", cholHead, new Vector3(0f, 0.01f, 0.10f), new Vector3(0f, 0f, 90f), new Vector3(0.03f, 0.06f, 0.03f), s_elderBeardMat);
        }
        if (cholRightHand != null || cholSpine != null)
        {
            Transform staffParent = cholRightHand ?? visionCholObj.transform;
            Vector3 staffOffset = cholRightHand != null ? new Vector3(0f, -0.18f, 0.05f) : new Vector3(0.28f, 0.85f, 0.25f);
            CreateVisionDetail(PrimitiveType.Cylinder, "Chol_OakStaff", staffParent, staffOffset, new Vector3(8f, 0f, 0f), new Vector3(0.038f, 0.85f, 0.038f), s_darkTimberMat);
        }

        // -----------------------------------------------------------------
        // 2. YOVUZ KAMPIR (Qora-binafsha ridoli, uchli qalpoqli, sehrli asoli kampir):
        // -----------------------------------------------------------------
        kampirBaseMeetingRot = Quaternion.Euler(0f, 100f, 0f);
        bool usedCustomHag = customEvilHagPrefab != null;
        if (usedCustomHag)
        {
            visionKampirObj = Instantiate(customEvilHagPrefab, visionRoot.transform);
        }
        else if (hermitPrefab != null)
        {
            visionKampirObj = Instantiate(hermitPrefab, visionRoot.transform);
        }
        else
        {
            visionKampirObj = new GameObject("Dream_Vision_YovuzKampir");
            visionKampirObj.transform.SetParent(visionRoot.transform, false);
            CreateVisionDetail(PrimitiveType.Capsule, "Kampir_BodyFallback", visionKampirObj.transform, new Vector3(0f, 0.85f, 0f), Vector3.zero, new Vector3(0.42f, 0.78f, 0.42f), s_hagSkinClothMat);
            CreateVisionDetail(PrimitiveType.Sphere, "Kampir_HeadFallback", visionKampirObj.transform, new Vector3(0f, 1.54f, 0.04f), Vector3.zero, new Vector3(0.26f, 0.28f, 0.26f), s_hagSkinClothMat);
        }
        visionKampirObj.name = "Dream_Vision_YovuzKampir";
        visionKampirObj.transform.localPosition = new Vector3(-1.25f, 0f, -0.10f);
        visionKampirObj.transform.localRotation = kampirBaseMeetingRot;
        visionKampirObj.transform.localScale = Vector3.one * 0.92f;

        foreach (Collider c in visionKampirObj.GetComponentsInChildren<Collider>(true)) Destroy(c);
        foreach (Rigidbody rb in visionKampirObj.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
        foreach (AudioSource a in visionKampirObj.GetComponentsInChildren<AudioSource>(true)) Destroy(a);
        foreach (Renderer r in visionKampirObj.GetComponentsInChildren<Renderer>(true))
        {
            if (!usedCustomHag) r.sharedMaterial = s_hagSkinClothMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }
        if (!usedCustomHag)
        {
            SetupVisionCharacterAnimator(visionKampirObj);
        }

        kampirSpine = FindVisionBone(visionKampirObj.transform, "Spine2", "Spine1", "Spine");
        kampirHead = FindVisionBone(visionKampirObj.transform, "Head", "Kampir_HeadFallback", "Neck");
        kampirLeftArm = FindVisionBone(visionKampirObj.transform, "LeftArm", "LeftUpperArm");
        kampirRightArm = FindVisionBone(visionKampirObj.transform, "RightArm", "RightUpperArm");
        Transform kampirRightHand = FindVisionBone(visionKampirObj.transform, "RightHand", "Hand_R");

        if (!usedCustomHag)
        {
            // Yirtiq qora rido va bukchaygan yopinchiq:
            CreateVisionDetail(PrimitiveType.Cylinder, "Kampir_WitchSkirt", visionKampirObj.transform, new Vector3(0f, 0.46f, 0f), Vector3.zero, new Vector3(0.56f, 0.48f, 0.56f), s_hagDarkCloakMat);
            if (kampirSpine != null)
            {
                CreateVisionDetail(PrimitiveType.Sphere, "Kampir_HunchedCloak", kampirSpine, new Vector3(0f, 0.08f, -0.11f), new Vector3(12f, 0f, 0f), new Vector3(0.36f, 0.34f, 0.28f), s_hagDarkCloakMat);
                CreateVisionDetail(PrimitiveType.Cube, "Kampir_ShoulderShawl", kampirSpine, new Vector3(0f, 0.16f, -0.02f), Vector3.zero, new Vector3(0.46f, 0.09f, 0.24f), s_hagDarkCloakMat);
            }

            // Uchli sehrgar qalpoq, to'zg'igan kulrang sochlar va yaltiroq ko'zlar:
            if (kampirHead != null)
            {
                CreateVisionDetail(PrimitiveType.Cylinder, "Kampir_HatBrim", kampirHead, new Vector3(0f, 0.14f, 0.01f), new Vector3(-6f, 0f, 4f), new Vector3(0.46f, 0.018f, 0.46f), s_hagDarkCloakMat);
                CreateVisionDetail(PrimitiveType.Cylinder, "Kampir_HatBand", kampirHead, new Vector3(0f, 0.17f, 0.01f), new Vector3(-6f, 0f, 4f), new Vector3(0.22f, 0.032f, 0.22f), s_hagGlowMat);
                CreateVisionDetail(PrimitiveType.Cylinder, "Kampir_HatSpireLower", kampirHead, new Vector3(0f, 0.28f, -0.01f), new Vector3(-12f, 0f, 8f), new Vector3(0.16f, 0.14f, 0.16f), s_hagDarkCloakMat);
                CreateVisionDetail(PrimitiveType.Capsule, "Kampir_HatCrookedTip", kampirHead, new Vector3(0.03f, 0.42f, -0.07f), new Vector3(-32f, 0f, 18f), new Vector3(0.06f, 0.13f, 0.06f), s_hagDarkCloakMat);

                CreateVisionDetail(PrimitiveType.Capsule, "Kampir_HairLeft", kampirHead, new Vector3(-0.11f, -0.03f, -0.01f), new Vector3(8f, 0f, 14f), new Vector3(0.06f, 0.16f, 0.06f), s_hagHairMat);
                CreateVisionDetail(PrimitiveType.Capsule, "Kampir_HairRight", kampirHead, new Vector3(0.11f, -0.03f, -0.01f), new Vector3(8f, 0f, -14f), new Vector3(0.06f, 0.16f, 0.06f), s_hagHairMat);
                CreateVisionDetail(PrimitiveType.Cube, "Kampir_HookNose", kampirHead, new Vector3(0f, 0.02f, 0.12f), new Vector3(24f, 0f, 0f), new Vector3(0.026f, 0.026f, 0.07f), s_hagSkinClothMat);

                CreateVisionDetail(PrimitiveType.Sphere, "Kampir_EyeL", kampirHead, new Vector3(-0.036f, 0.055f, 0.095f), Vector3.zero, new Vector3(0.024f, 0.020f, 0.024f), s_hagGlowMat);
                CreateVisionDetail(PrimitiveType.Sphere, "Kampir_EyeR", kampirHead, new Vector3(0.036f, 0.055f, 0.095f), Vector3.zero, new Vector3(0.024f, 0.020f, 0.024f), s_hagGlowMat);
            }

            // Egri sehrli hasa va binafsha kristall sharcha:
            Transform hagStaffParent = kampirRightHand ?? visionKampirObj.transform;
            Vector3 hagStaffPos = kampirRightHand != null ? new Vector3(0f, -0.16f, 0.06f) : new Vector3(-0.26f, 0.82f, 0.26f);
            GameObject staffShaft = CreateVisionDetail(PrimitiveType.Cylinder, "Kampir_CursedStaff", hagStaffParent, hagStaffPos, new Vector3(10f, 0f, -6f), new Vector3(0.036f, 0.90f, 0.036f), s_darkTimberMat);
            CreateVisionDetail(PrimitiveType.Sphere, "Kampir_StaffOrb", staffShaft.transform, new Vector3(0f, 1.04f, 0f), Vector3.zero, new Vector3(2.4f, 0.11f, 2.4f), s_hagGlowMat);
        }

        // -----------------------------------------------------------------
        // 3. SIRLI UCHRASHUV BINAFSHA SHU'LASI VA G'OYIB BO'LISH TUTUNI/UCHQUNI:
        // -----------------------------------------------------------------
        GameObject auraGo = new GameObject("Vision_SecretAura_Light");
        auraGo.transform.SetParent(visionRoot.transform, false);
        auraGo.transform.localPosition = new Vector3(0f, 1.55f, 0f);
        visionAuraLight = auraGo.AddComponent<Light>();
        visionAuraLight.type = LightType.Point;
        visionAuraLight.color = new Color(0.72f, 0.34f, 0.96f);
        visionAuraLight.intensity = 4.2f;
        visionAuraLight.range = 13.0f;
        visionAuraLight.shadows = LightShadows.None;

        // G'oyib bo'lish VFX: san'atkorona dark-violet tuman va uchqunlar (sanctuaryParent ostida — visionRoot yopilganda ham sochilib turadi):
        GameObject smokeGo = new GameObject("Vision_Vanish_SmokeVFX");
        smokeGo.transform.SetParent(sanctuaryParent, false);
        smokeGo.transform.localPosition = meetingLocalPos + new Vector3(0f, 1.05f, 0f);
        visionVanishSmokePS = smokeGo.AddComponent<ParticleSystem>();
        var sMain = visionVanishSmokePS.main;
        sMain.playOnAwake = false;
        sMain.loop = false;
        sMain.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 2.1f);
        sMain.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.8f);
        sMain.startSize = new ParticleSystem.MinMaxCurve(0.8f, 2.0f);
        sMain.startColor = new Color(0.32f, 0.16f, 0.46f, 0.72f);
        sMain.simulationSpace = ParticleSystemSimulationSpace.World;
        sMain.maxParticles = 90;
        var sEm = visionVanishSmokePS.emission;
        sEm.rateOverTime = 0f;
        var sShape = visionVanishSmokePS.shape;
        sShape.shapeType = ParticleSystemShapeType.Sphere;
        sShape.radius = 1.25f;
        ParticleSystemRenderer sRend = smokeGo.GetComponent<ParticleSystemRenderer>();
        if (s_volumetricMistMat != null) sRend.sharedMaterial = s_volumetricMistMat;
        sRend.shadowCastingMode = ShadowCastingMode.Off;
        sRend.receiveShadows = false;

        GameObject sparkGo = new GameObject("Vision_Vanish_EmberVFX");
        sparkGo.transform.SetParent(sanctuaryParent, false);
        sparkGo.transform.localPosition = meetingLocalPos + new Vector3(0f, 1.15f, 0f);
        visionVanishEmberPS = sparkGo.AddComponent<ParticleSystem>();
        var eMain = visionVanishEmberPS.main;
        eMain.playOnAwake = false;
        eMain.loop = false;
        eMain.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
        eMain.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 4.8f);
        eMain.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.26f);
        eMain.startColor = new Color(0.86f, 0.34f, 1.0f, 0.96f);
        eMain.gravityModifier = -0.25f;
        eMain.simulationSpace = ParticleSystemSimulationSpace.World;
        eMain.maxParticles = 60;
        var eEm = visionVanishEmberPS.emission;
        eEm.rateOverTime = 0f;
        var eShape = visionVanishEmberPS.shape;
        eShape.shapeType = ParticleSystemShapeType.Sphere;
        eShape.radius = 1.1f;
        ParticleSystemRenderer eRend = sparkGo.GetComponent<ParticleSystemRenderer>();
        if (s_goldenEmberMat != null) eRend.sharedMaterial = s_goldenEmberMat;
        eRend.shadowCastingMode = ShadowCastingMode.Off;
        eRend.receiveShadows = false;
    }

    private void BuildVolumetricAbyssMistAndEmbers(Transform parent, GameObject[] rockPrefabs)
    {
        // 1. Tubsiz tuman qa'ri ko'rpa qatlami (orol va dengiz o'rniga chuqur shafaq-tuman tubsizligi):
        GameObject abyssFloor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        abyssFloor.name = "Abyss_Twilight_Floor";
        abyssFloor.transform.SetParent(parent, false);
        abyssFloor.transform.localPosition = new Vector3(0f, -34f, COURSE_LENGTH * 0.5f);
        abyssFloor.transform.localScale = new Vector3(2400f, 0.5f, 2400f);
        Renderer afR = abyssFloor.GetComponent<Renderer>();
        afR.sharedMaterial = s_abyssMistFloorMat;
        afR.shadowCastingMode = ShadowCastingMode.Off;
        afR.receiveShadows = false;
        Destroy(abyssFloor.GetComponent<Collider>());

        // 2. Haqiqiy volumetrik suzuvchi tuman qatlami (ParticleSystem — bittayam sun'iy oq shar yo'q!):
        GameObject mistGo = new GameObject("Volumetric_Harbor_Mist_Sea");
        mistGo.transform.SetParent(parent, false);
        mistGo.transform.localPosition = new Vector3(0f, -13.5f, COURSE_LENGTH * 0.5f);
        ParticleSystem mistPs = mistGo.AddComponent<ParticleSystem>();
        var main = mistPs.main;
        main.loop = true;
        main.prewarm = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(14f, 22f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(34f, 64f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new Color(0.55f, 0.64f, 0.78f, 0.28f);
        main.maxParticles = 160;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;

        var emission = mistPs.emission;
        emission.rateOverTime = 10f;

        var shape = mistPs.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(170f, 8f, COURSE_LENGTH + 90f);

        var colLife = mistPs.colorOverLifetime;
        colLife.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new GradientColorKey[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.42f, 0.25f),
                new GradientAlphaKey(0.42f, 0.75f),
                new GradientAlphaKey(0f, 1f)
            });
        colLife.color = new ParticleSystem.MinMaxGradient(g);

        ParticleSystemRenderer mistRend = mistGo.GetComponent<ParticleSystemRenderer>();
        mistRend.sharedMaterial = s_volumetricMistMat;
        mistRend.renderMode = ParticleSystemRenderMode.Billboard;
        mistRend.shadowCastingMode = ShadowCastingMode.Off;
        mistRend.receiveShadows = false;
        mistRend.maxParticleSize = 1.2f;

        // 3. Yo'l bo'ylab havoda ohista ko'tariluvchi Oltin Xotira Uchqunlari (Memory Embers):
        GameObject embersGo = new GameObject("Floating_Memory_Embers");
        embersGo.transform.SetParent(parent, false);
        embersGo.transform.localPosition = new Vector3(0f, 4.5f, COURSE_LENGTH * 0.5f);
        ParticleSystem embPs = embersGo.AddComponent<ParticleSystem>();
        var emMain = embPs.main;
        emMain.loop = true;
        emMain.prewarm = true;
        emMain.startLifetime = new ParticleSystem.MinMaxCurve(6f, 11f);
        emMain.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.75f);
        emMain.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.34f);
        emMain.startColor = new Color(1.0f, 0.84f, 0.42f, 0.85f);
        emMain.maxParticles = 140;
        emMain.simulationSpace = ParticleSystemSimulationSpace.Local;

        var emEmit = embPs.emission;
        emEmit.rateOverTime = 16f;

        var emShape = embPs.shape;
        emShape.shapeType = ParticleSystemShapeType.Box;
        emShape.scale = new Vector3(26f, 12f, COURSE_LENGTH + 20f);

        ParticleSystemRenderer embRend = embersGo.GetComponent<ParticleSystemRenderer>();
        embRend.sharedMaterial = s_goldenEmberMat;
        embRend.shadowCastingMode = ShadowCastingMode.Off;
        embRend.receiveShadows = false;

        // 4. Tuman ichidan uzoqda ko'rinib turuvchi muallaq qoyatosh cho'qqilar (yo'lakdan kamida 38m uzoqda va aniq cheklangan o'lchamda!):
        Random.State prevSeed = Random.state;
        Random.InitState(202611);
        for (int i = 0; i < 14; i++)
        {
            GameObject rp = rockPrefabs[i % 3];
            if (rp == null) continue;
            float side = (i % 2 == 0) ? 1f : -1f;
            float rx = side * Random.Range(38f, 74f);
            float ry = Random.Range(-16f, 6f);
            float rz = Random.Range(-10f, COURSE_LENGTH + 35f);
            float maxMeters = Random.Range(5.5f, 10.5f);
            GameObject distRock = SpawnCleanDecor(rp, parent, new Vector3(rx, ry, rz), Quaternion.Euler(Random.Range(-12f, 12f), Random.Range(0f, 360f), Random.Range(-10f, 10f)), Vector3.one);
            ClampInstanceMaxSpan(distRock, maxMeters);
        }
        Random.state = prevSeed;
    }

    /// <summary>
    /// Tosh modelining haqiqiy Renderer.bounds o'lchamini o'lchab, uni aynan yog'och paluba (deckSizeXZ)
    /// ostiga moslab sig'diradi — tosh hech qachon kattalashib yo'lni yoki keyingi zinani to'sib qo'ymaydi!
    /// </summary>
    private static void FitRockUnderDeck(GameObject inst, Transform platformTransform, Vector2 deckSizeXZ, float maxDepthY, float topClearanceLocalY)
    {
        if (inst == null || platformTransform == null) return;
        Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
        if (rends == null || rends.Length == 0) return;

        inst.transform.localScale = Vector3.one;
        inst.transform.localPosition = Vector3.zero;

        Bounds b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++)
        {
            if (rends[i] != null) b.Encapsulate(rends[i].bounds);
        }

        float curX = Mathf.Max(0.05f, b.size.x);
        float curY = Mathf.Max(0.05f, b.size.y);
        float curZ = Mathf.Max(0.05f, b.size.z);

        float sx = (deckSizeXZ.x * 0.85f) / curX;
        float sz = (deckSizeXZ.y * 0.85f) / curZ;
        float sy = maxDepthY / curY;
        float horiz = Mathf.Min(sx, sz);
        inst.transform.localScale = new Vector3(horiz, Mathf.Min(sy, horiz * 1.1f), horiz);

        Bounds bAfter = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++)
        {
            if (rends[i] != null) bAfter.Encapsulate(rends[i].bounds);
        }

        Vector3 desiredTopCenter = platformTransform.TransformPoint(new Vector3(0f, topClearanceLocalY, 0f));
        Vector3 currentTopCenter = new Vector3(bAfter.center.x, bAfter.max.y, bAfter.center.z);
        inst.transform.position += (desiredTopCenter - currentTopCenter);
    }

    private static void ClampInstanceMaxSpan(GameObject inst, float maxSpanMeters)
    {
        if (inst == null) return;
        Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
        if (rends == null || rends.Length == 0) return;

        Vector3 keepWorldPos = inst.transform.position;
        inst.transform.localScale = Vector3.one;

        Bounds b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++)
        {
            if (rends[i] != null) b.Encapsulate(rends[i].bounds);
        }

        float maxDim = Mathf.Max(0.1f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
        float scale = maxSpanMeters / maxDim;
        inst.transform.localScale = Vector3.one * scale;

        Bounds bAfter = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++)
        {
            if (rends[i] != null) bAfter.Encapsulate(rends[i].bounds);
        }
        inst.transform.position += (keepWorldPos - bAfter.center);
    }

    private static void FitStandingPropOnSurface(GameObject inst, Transform surfaceParent, Vector3 localFootPos, float targetHeightMeters)
    {
        if (inst == null || surfaceParent == null) return;
        Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
        if (rends == null || rends.Length == 0) return;

        inst.transform.localScale = Vector3.one;
        inst.transform.localPosition = Vector3.zero;

        Bounds b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++)
        {
            if (rends[i] != null) b.Encapsulate(rends[i].bounds);
        }

        float curH = Mathf.Max(0.1f, b.size.y);
        inst.transform.localScale = Vector3.one * (targetHeightMeters / curH);

        Bounds bAfter = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++)
        {
            if (rends[i] != null) bAfter.Encapsulate(rends[i].bounds);
        }

        Vector3 desiredFootWorld = surfaceParent.TransformPoint(localFootPos);
        Vector3 currentFootWorld = new Vector3(bAfter.center.x, bAfter.min.y, bAfter.center.z);
        inst.transform.position += (desiredFootWorld - currentFootWorld);
    }

    private GameObject SpawnCleanDecor(
        GameObject prefab,
        Transform parent,
        Vector3 localPos,
        Quaternion localRot,
        Vector3 localScale,
        bool addSubtleRimLight = false)
    {
        if (prefab == null) return null;
        GameObject inst = Instantiate(prefab, parent);
        inst.transform.localPosition = localPos;
        inst.transform.localRotation = localRot;
        inst.transform.localScale = localScale;

        // Barcha fizika/kollayder/skriptlarni tozalash — faqat sof 3D vizual yodgorlik sifatida ishlasin:
        foreach (MonoBehaviour mb in inst.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (mb != null) Destroy(mb);
        }
        foreach (Rigidbody rb in inst.GetComponentsInChildren<Rigidbody>(true))
        {
            if (rb != null) Destroy(rb);
        }
        foreach (Collider c in inst.GetComponentsInChildren<Collider>(true))
        {
            if (c != null) Destroy(c);
        }
        foreach (AudioSource a in inst.GetComponentsInChildren<AudioSource>(true))
        {
            if (a != null) Destroy(a);
        }
        foreach (Light l in inst.GetComponentsInChildren<Light>(true))
        {
            if (l != null) Destroy(l);
        }

        IslandUiShared.FixMaterialsToURP(inst);
        foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
        {
            if (r != null) r.shadowCastingMode = ShadowCastingMode.Off;
        }

        if (addSubtleRimLight)
        {
            GameObject rim = new GameObject("Memory_Silhouette_Light");
            rim.transform.SetParent(inst.transform, false);
            rim.transform.localPosition = new Vector3(0f, 5.5f, 0f);
            Light rl = rim.AddComponent<Light>();
            rl.type = LightType.Point;
            rl.color = new Color(1.0f, 0.78f, 0.42f);
            rl.range = 34f;
            rl.intensity = 2.8f;
            rl.shadows = LightShadows.None;
        }

        return inst;
    }

    private static void StripAudioAndCollidersOnly(GameObject root)
    {
        if (root == null) return;
        foreach (AudioSource a in root.GetComponentsInChildren<AudioSource>(true))
        {
            if (a != null) Destroy(a);
        }
        foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
        {
            if (c != null) Destroy(c);
        }
        foreach (Light l in root.GetComponentsInChildren<Light>(true))
        {
            if (l != null) Destroy(l);
        }
    }

    private void AddFloatingMotion(GameObject target, float bobAmp, float bobSpeed, float phase, float yawSwayDeg)
    {
        if (target == null) return;
        DreamFloatingProp fp = target.AddComponent<DreamFloatingProp>();
        fp.Initialize(target.transform.localPosition, target.transform.localRotation, bobAmp, bobSpeed, phase, yawSwayDeg);
        floatingProps.Add(fp);
    }

    private void ShowMemorySubtitle(string text, float duration)
    {
        memorySubtitle = text;
        memorySubtitleTimer = duration;
    }

    private void EnsureStyles()
    {
        if (titleStyle != null) return;

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 17,
            fontStyle = FontStyle.Bold,
            richText = true
        };
        titleStyle.normal.textColor = new Color(1.0f, 0.88f, 0.62f);

        progressStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            richText = true
        };
        progressStyle.normal.textColor = new Color(0.84f, 0.92f, 1.0f);

        subtitleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 17,
            fontStyle = FontStyle.Italic,
            wordWrap = true,
            richText = true
        };
        subtitleStyle.normal.textColor = Color.white;
    }

    void OnGUI()
    {
        if (!isDreamSequenceRunning) return;
        EnsureStyles();

        Color prev = GUI.color;

        if (isParkourActive && !IslandDemoMenuManager.IsMenuOpen)
        {
            float w = 630f;
            float h = 66f;
            float x = (Screen.width - w) * 0.5f;
            float y = 16f;

            GUI.color = new Color(0.06f, 0.08f, 0.14f, 0.84f);
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
            GUI.color = new Color(0.95f, 0.72f, 0.32f, 0.78f);
            GUI.DrawTexture(new Rect(x, y, w, 2f), Texture2D.whiteTexture);

            FirstPersonPlayerController p = FirstPersonPlayerController.Instance;
            float curZ = p != null ? (p.transform.position.z - COURSE_ORIGIN.z) : 0f;
            float pct = Mathf.Clamp01(curZ / COURSE_LENGTH);
            int remMeters = Mathf.Max(0, Mathf.RoundToInt(COURSE_LENGTH - curZ));

            // Progress chizig'i:
            GUI.color = new Color(1f, 1f, 1f, 0.14f);
            GUI.DrawTexture(new Rect(x + 24f, y + 54f, w - 48f, 5f), Texture2D.whiteTexture);
            GUI.color = new Color(1.0f, 0.78f, 0.28f, 0.95f);
            GUI.DrawTexture(new Rect(x + 24f, y + 54f, (w - 48f) * pct, 5f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(new Rect(x, y + 4f, w, 24f), "🧭 " + currentMemoryTitle, titleStyle);

            string infoTxt = Loc.T(
                $"🔥 Qutqaruv Mayog'igacha: {remMeters} m ({Mathf.RoundToInt(pct * 100f)}%)   •   [Space] Sakrash   •   [Backspace] Uyg'onish",
                $"🔥 Distance to Beacon: {remMeters} m ({Mathf.RoundToInt(pct * 100f)}%)   •   [Space] Jump   •   [Backspace] Wake Up",
                $"🔥 До Спасательного Маяка: {remMeters} м ({Mathf.RoundToInt(pct * 100f)}%)   •   [Space] Прыжок   •   [Backspace] Проснуться");
            GUI.Label(new Rect(x, y + 27f, w, 24f), infoTxt, progressStyle);
        }

        if (memorySubtitleTimer > 0f && !string.IsNullOrEmpty(memorySubtitle))
        {
            float alpha = Mathf.Clamp01(memorySubtitleTimer * 1.5f);
            float sw = Mathf.Min(780f, Screen.width - 80f);
            float sh = 86f;
            float sx = (Screen.width - sw) * 0.5f;
            float sy = Screen.height - 128f;

            GUI.depth = -110;
            GUI.color = new Color(0.04f, 0.06f, 0.12f, 0.88f * alpha);
            GUI.DrawTexture(new Rect(sx, sy, sw, sh), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Label(new Rect(sx + 18f, sy + 8f, sw - 36f, sh - 16f), memorySubtitle, subtitleStyle);
        }

        if (fadeAlpha > 0.001f)
        {
            GUI.depth = -120;
            GUI.color = new Color(fadeColor.r, fadeColor.g, fadeColor.b, Mathf.Clamp01(fadeAlpha));
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        }

        GUI.color = prev;
    }
}

public class DreamFloatingProp : MonoBehaviour
{
    private Vector3 basePos;
    private Quaternion baseRot;
    private float bobAmp;
    private float bobSpeed;
    private float phase;
    private float yawDeg;

    public void Initialize(Vector3 localPos, Quaternion localRot, float amp, float spd, float startPhase, float yawSway)
    {
        basePos = localPos;
        baseRot = localRot;
        bobAmp = amp;
        bobSpeed = spd;
        phase = startPhase;
        yawDeg = yawSway;
    }

    public void TickFloat(float dt)
    {
        phase += dt * bobSpeed;
        transform.localPosition = basePos + new Vector3(0f, Mathf.Sin(phase) * bobAmp, 0f);
        if (yawDeg > 0.01f)
        {
            transform.localRotation = baseRot * Quaternion.Euler(0f, Mathf.Sin(phase * 0.65f) * yawDeg, 0f);
        }
    }
}

public class DreamMovingCloud : MonoBehaviour
{
    public Vector3 FrameDelta { get; private set; }

    private Vector3 baseLocal;
    private Vector3 amplitude;
    private float speed;
    private float phase;

    public void Initialize(Vector3 startLocal, Vector3 moveAmp, float spd, float startPhase)
    {
        baseLocal = startLocal;
        amplitude = moveAmp;
        speed = spd;
        phase = startPhase;
    }

    public void TickPlatform(float dt)
    {
        Vector3 prevWorld = transform.position;
        phase += dt * speed;
        transform.localPosition = baseLocal + amplitude * Mathf.Sin(phase);
        FrameDelta = transform.position - prevWorld;
    }
}

public class DreamWindSweeper : MonoBehaviour
{
    public float halfLength = 2.3f;
    public float angularSpeed = 90f;
    private float hitCooldown = 0f;

    public void TickSweeper(float dt, FirstPersonPlayerController player, IslandDreamArenaSystem system)
    {
        transform.Rotate(Vector3.up, angularSpeed * dt, Space.Self);
        if (hitCooldown > 0f)
        {
            hitCooldown -= dt;
            return;
        }

        Vector3 pPos = player.transform.position;
        // O'yinchi baland sakragan bo'lsa machta tagidan o'tib ketadi!
        float dy = pPos.y - transform.position.y;
        if (dy > 0.48f || dy < -1.1f) return;

        Vector3 lineDir = transform.forward;
        Vector3 rel = pPos - transform.position;
        rel.y = 0f;
        float proj = Mathf.Clamp(Vector3.Dot(rel, lineDir), -halfLength, halfLength);
        Vector3 closest = lineDir * proj;
        float distSq = (rel - closest).sqrMagnitude;

        if (distSq <= 0.58f * 0.58f)
        {
            hitCooldown = 0.55f;
            Vector3 tangent = Vector3.Cross(Vector3.up, lineDir) * Mathf.Sign(angularSpeed * (proj >= 0f ? 1f : -1f));
            Vector3 push = (tangent.normalized + (rel - closest).normalized * 0.5f).normalized * 11.5f;
            push.y = 1.5f;
            system.ApplyObstacleKnockback(push);
        }
    }
}

public class DreamSlidingBumper : MonoBehaviour
{
    private Vector3 baseLocal;
    private float halfTravel;
    private float speed;
    private float phase;
    private float hitCooldown = 0f;

    public void Initialize(Vector3 startLocal, float travel, float spd, float startPhase)
    {
        baseLocal = startLocal;
        halfTravel = travel;
        speed = spd;
        phase = startPhase;
    }

    public void TickBumper(float dt, FirstPersonPlayerController player, IslandDreamArenaSystem system)
    {
        Vector3 prevPos = transform.position;
        phase += dt * speed;
        transform.localPosition = baseLocal + new Vector3(Mathf.Sin(phase) * halfTravel, 0f, 0f);
        Vector3 vel = (transform.position - prevPos) / Mathf.Max(0.001f, dt);

        if (hitCooldown > 0f)
        {
            hitCooldown -= dt;
            return;
        }

        Vector3 diff = player.transform.position - transform.position;
        if (Mathf.Abs(diff.y) < 1.35f && Mathf.Abs(diff.x) < 1.25f && Mathf.Abs(diff.z) < 1.15f)
        {
            hitCooldown = 0.50f;
            Vector3 pushDir = new Vector3(Mathf.Sign(vel.x != 0f ? vel.x : diff.x), 0.16f, 0f).normalized;
            system.ApplyObstacleKnockback(pushDir * 11.0f);
        }
    }
}
