using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Haqiqiy 1-Shaxs (True First-Person) Boshqaruvchisi.
/// - Omon qolish boltasi (Survival Axe) bilan daraxtlarni haqiqiy chopish.
/// - Bolta urilganda yog'och qirindilari uchishi va daraxt silkinishi.
/// - Qo'lga narsalarni olish, olib yurish, yerga qo'yish va otish tizimi.
/// - Bosh suyagi joyida (Soya to'liq odamdek ko'rinadi).
/// - Yurish, Yugurish, Sakrash va O'tirish (C / Ctrl).
/// </summary>
public class FirstPersonPlayerController : MonoBehaviour
{
    [Header("Harakat Sozlamalari")]
    public float walkSpeed = 4.5f;
    public float runSpeed = 8.5f;
    public float crouchSpeed = 2.2f;
    public float jumpHeight = 1.25f;
    public float gravity = -22.0f;

    [Header("O'tirish (Crouch)")]
    public float standHeight = 1.75f;
    public float crouchHeight = 1.15f;
    public float standCamY = 1.58f; // Tabiiy ko'z sathi (eshiklar va paluba bo'yicha to'g'ri insoniy nigoh)
    public float crouchCamY = 0.95f;
    [Range(0.2f, 0.5f)]
    public float standCamZ = 0.26f;
    [Range(0.2f, 0.6f)]
    public float crouchCamZ = 0.28f;
    public bool isCrouching = false;
    public bool isCrouchToggled = false;

    public void StandUp()
    {
        isCrouching = false;
        isCrouchToggled = false;
    }
    private float jumpBufferTimer = 0f;
    private float coyoteTimer = 0f;

    [Header("Sichqoncha Qarashi")]
    public float mouseSensitivity = 2.0f;
    public Transform cameraTransform;

    [Header("Qo'lga Olish va Bolta Tizimi")]
    public Transform holdPoint;
    public float pickupDistance = 3.5f;
    public float throwForce = 9.0f;
    public GameObject heldObject = null;
    private Rigidbody heldRb = null;
    private Collider heldCollider = null;

    [Header("Omon Qolish Boltasi")]
    public bool hasAxe = false;
    public GameObject survivalAxeObj = null;
    public SurvivalAxe survivalAxeComponent = null;

    [Header("Tezkor Uskunalar va Dinamik Inventar (Hotbar & Mouse Scroll)")]
    public int activeHotbarIndex = 0;

    public enum HotbarItemType
    {
        Axe = 0,
        Torch = 1,
        Stone = 2,
        Wood = 3,
        Fish = 4,
        Flint = 5,
        Bucket = 6,
        EmptyHand = 7,
        Spear = 8,
        StandingTorch = 9,
        WallTorch = 10
    }

    public struct HotbarSlotItem
    {
        public HotbarItemType type;
        public string name;
        public string icon;
        public int count;
        public string countStr;
        public string description;
    }

    // Qo'lda ushlab turiladigan 3D vizual buyumlar:
    private GameObject heldSpearVisual;
    private GameObject heldFishVisual;

    [Header("Birinchi Shaxs Buyum Ushlash Nuqtasi (Qo'lsiz, Faqat Buyumlar)")]
    public GameObject firstPersonHandArmObj;
    private readonly Vector3 baseHoldPointLocalPos = new Vector3(0.28f, -0.24f, 0.52f);
    private readonly Vector3 baseTorchLocalPos = new Vector3(0.32f, -0.30f, 0.56f);
    private bool isThrustingSpear = false;
    public bool IsSpearBusy => isThrustingSpear;
    private bool isThrowingArm = false;

    [Header("3D Qahramon Modeli va Animatori")]
    public Animator characterAnimator;
    public Transform characterBodyTransform;

    [Header("Omon Qolish & Resurslar")]
    public int woodCount = 0;
    public int stoneCount = 0;
    public int goldCoins = 0; // Pul / Tilla tangalar (Boshida 0 tanga, oroldan topiladi yoki resurs sotib ishlanadi)
    public int fishCount = 0; // Yangi tutilgan baliqlar zahirasi
    public int rawMeatCount = 0; // Ovlangan kiyik/to'ng'iz xom go'shti zahirasi
    public int healingHerbs = 0; // Kema halokatida 0 ta — oroldan yasaladi [K] yoki topiladi
    public int axeBonusDamage = 0; // Xazina va Tog' Devlaridan olinadigan bolta kuchaytirishi
    public int titansDefeated = 0; // Mag'lub etilgan ulkan Tog' Devlari soni
    public bool hasFlint = false; // Chaqmoqtosh (Olov yoquvchi vosita)
    public int playerHealth = 200;
    public int backpackLevel = 1; // 1 = 25 joy, 2 = 50 joy, 3 = 85 joy, 4 = 140 joy
    private float nextBackpackWarnTime = 0f;
    public int maxPlayerHealth = 200;
    public bool isBuildMenuOpen = false;

    public static FirstPersonPlayerController Instance { get; private set; }

    [Header("Kema va Kirish Kinematikasi")]
    public bool isOnShipDeck = false;
    public bool isIntroCutsceneActive = false;

    [Header("Kema Palubasidagi Barqaror Koordinata Tizimi")]
    public Vector3 shipLocalDeckPos = new Vector3(0f, 3.45f, 8.0f);
    public float deckJumpY = 0f;
    public float deckJumpVelocity = 0f;
    public float lastShipYaw = 180f;
    public bool wasOnShipDeck = false;
    private float shipDisembarkCooldown = 0f;

    [Header("Okean va Suv Tizimi (Water, Swimming & Drowning)")]
    public float waterLevel = 0.0f; // Okean suvi sathi
    public bool isInWater = false; // Oyoqlari suvda (Sayoz)
    public bool isSwimming = false; // Chuqur suvda suzmoqda
    public bool isHeadUnderwater = false; // Boshi/Kamerasi suv ostida
    public float swimSpeed = 3.8f;
    public float maxOxygen = 25.0f; // 25 soniyalik nafas zahirasi
    public float currentOxygen = 25.0f;
    private float customPromptTimer = 0f;
    private float oceanBarrierNotifyCooldown = 0f;

    private string lastNotificationText = "";
    private float notificationTimer = 0f;
    private float screenBloodTimer = 0f;
    private AudioSource audioSource;
    private PlayerSoundSystem soundSystem;

    private CharacterController controller;
    public float cameraPitch = 0f;
    public Vector3 velocity = Vector3.zero;
    private bool isGrounded = false;
    private static readonly RaycastHit[] shipGroundHitBuffer = new RaycastHit[16];

    // UpdateInteractionUI kesh o'zgaruvchilari (0 B GC va 0 GetComponent/kadr):
    private float interactScanTimer = 0f;
    private GameObject cachedInteractHeldObj = null;
    private SurvivalAxe cachedHeldAxe = null;
    private Collider cachedInteractCollider = null;
    private bool cachedInteractHoldingAxe = false;
    private int cachedInteractTargetKind = 0; // 0=None, 1=BuiltPiece, 2=Monster, 3=Shark, 4=WildAnimal, 5=Tree
    private BuiltStructurePiece cachedInteractBuiltPiece = null;
    private IslandMonsterAI cachedInteractMonster = null;
    private OceanReefShark cachedInteractShark = null;
    private IslandWildAnimalAI cachedInteractAnimal = null;
    private ChoppableTree cachedInteractTree = null;
    private static readonly RaycastHit[] s_axeRayBuffer = new RaycastHit[16];
    private Object cachedPromptTargetRef = null;
    private int cachedPromptKind = -1;
    private bool cachedPromptAxeMode = false;
    private int cachedPromptHp = int.MinValue;
    private int cachedPromptMaxHp = int.MinValue;
    private int cachedPromptExtra = int.MinValue;
    private int cachedPromptLang = -1;
    private bool cachedPromptVisible = false;
    private string cachedPromptString = "";

    public void ResetVelocity()
    {
        velocity = Vector3.zero;
    }

    // Qo'l suyaklari (Interaction):
    private Transform rightUpperArmBone;
    private float reachAmount = 0f;
    private bool isSwingingAxe = false;

    [Header("Mash'ala va Chaqmoqtosh Olov Tizimi (Torch & Flint Fire)")]
    public bool hasTorch = false;
    public bool isTorchLit = false;
    public bool isHoldingTorch = false;
    public float torchMaxBurnSeconds = 90f; // Qo'ldagi yog'och mash'ala ~90 soniya yonib keyin o'chadi!
    public float torchBurnRemaining = 0f;

    [Header("Chaqmoqtosh Animatsiya Sozlamalari (Ixtiyoriy Custom Hook)")]
    public Animator flintCustomAnimator = null;
    public string flintStrikeTriggerName = "StrikeFlint";
    public AnimationClip customFlintStrikeClip = null;
    public AudioClip customFlintStrikeSfx = null;

    private GameObject torchObj;
    private HandheldTorchFlicker torchFlickerComp;
    private bool isStrikingFlint = false;
    private GameObject flintRigRoot;
    private Transform flintLeftStoneTr;
    private Transform flintStrikerStoneTr;
    private ParticleSystem flintSparkPS;
    private Light flintSparkFlashLight;
    private static AudioClip[] s_flintStrikeClips;
    private static AudioClip s_torchHissOutClip;
    private static Material s_driftwoodBeachMat;
    private static Material s_beachStoneMat;
    private int cachedTorchSecsShown = -999;
    private bool cachedTorchLitBadgeState = false;
    private int cachedTorchLangState = -1;
    private string cachedTorchBadgeText = "";
    private string cachedTorchTitleSuffix = "";
    public bool showHUD = false; // Barcha panellar yashirilgan, faqat [Tab] bilan ko'rinadi

    // Interaksiya yozuvlari:
    private string currentInteractText = "";
    private bool showInteractText = false;
    public bool HasActiveInteraction => showInteractText;

    [Header("Omon Qolish Missiyalari")]
    public bool hasRestedInShipCabin = false;
    public bool hasVisitedVillage = false;
    public int monstersDefeated = 0;

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        isIntroCutsceneActive = false; // Boshlanishida harakat doimo erkin bo'ladi

        controller = GetComponent<CharacterController>();
        if (controller == null) controller = gameObject.AddComponent<CharacterController>();

        controller.height = standHeight;
        controller.radius = 0.35f;
        controller.center = new Vector3(0, standHeight * 0.5f, 0);
        controller.skinWidth = 0.035f; // Silliq sirpanish va burchaklarda qisilib qolmaslik
        controller.stepOffset = 0.55f; // Kema zinapoyalariga to'siqsiz chiqish
        controller.slopeLimit = 60.0f; // Qiya zinapoyalarda bemalol yurish
        controller.minMoveDistance = 0.0f; // Barcha mikrotitroqlarni yo'qotish

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
        }
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        audioSource.volume = 1.0f;

        soundSystem = GetComponent<PlayerSoundSystem>();
        if (soundSystem == null) soundSystem = gameObject.AddComponent<PlayerSoundSystem>();
        AudioListener.pause = false;

        // Sichqonchani ekranga qulflash:
        LockCursor(true);

        // Eski vaqtinchalik boshpanalarni tozalash:
        IslandShelter[] existingShelters = FindObjectsByType<IslandShelter>();
        foreach (var sh in existingShelters)
        {
            if (sh != null && !sh.isExistingProp && (sh.gameObject.name.StartsWith("Qurilgan_Boshpana") || sh.gameObject.name.StartsWith("Orol_Boshpanasi")))
            {
                Destroy(sh.gameObject);
            }
        }

        // Samoviy va tun ob'ektlarini tozalash:
        GameObject stars = GameObject.Find("Yulduzlar_Tizimi");
        if (stars != null) Destroy(stars);
        GameObject moon = GameObject.Find("Oy_Aylanish_Markazi");
        if (moon != null) Destroy(moon);

        // Kun va Tun hamda Atmosferik Qorong'ulik nazoratchisini ishga tushirish:
        if (DayNightAtmosphereController.Instance == null)
        {
            GameObject dayNightObj = GameObject.Find("Kun_Tun_Atmosfera_Nazoratchisi");
            if (dayNightObj == null) dayNightObj = new GameObject("Kun_Tun_Atmosfera_Nazoratchisi");
            if (dayNightObj.GetComponent<DayNightAtmosphereController>() == null)
            {
                dayNightObj.AddComponent<DayNightAtmosphereController>();
            }
        }

        // Kema halokatiga uchraganda o'yinchida hech narsa bo'lmaydi — sohildan yog'och va chaqmoqtosh topib olov yoqadi!
        EnsureSurvivalResources();
        hasTorch = false;
        hasFlint = false;
        isTorchLit = false;
        torchBurnRemaining = 0f;
        if (torchObj == null)
        {
            BuildVisualTorch();
            SyncTorchVisualFlameState();
            if (torchObj != null) torchObj.SetActive(false);
        }

        // Orol Qishlog'i va Maxluqlari:
        Terrain activeT = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (activeT != null)
        {
            ShipwreckIntroManager.EnsureIslandSettlementAtRuntime(activeT);
            ShipwreckIntroManager.EnsureIslandMonstersAtRuntime(activeT, transform.position);
        }

        // Kema Halokati va Okean tizimi:
        if (FindAnyObjectByType<ShipwreckIntroManager>() == null)
        {
            GameObject introObj = new GameObject("Kema_Halokati_Tizimi");
            introObj.AddComponent<ShipwreckIntroManager>();
        }

        // Kamerani ko'z sathiga qo'yish:
        if (cameraTransform == null && Camera.main != null)
        {
            cameraTransform = Camera.main.transform;
        }

        if (cameraTransform != null)
        {
            cameraTransform.SetParent(transform);
            cameraTransform.localPosition = new Vector3(0f, standCamY, standCamZ);
            cameraTransform.localRotation = Quaternion.identity;

            Camera cam = cameraTransform.GetComponent<Camera>();
            if (cam != null)
            {
                cam.nearClipPlane = 0.08f;
                cam.farClipPlane = 6000f; // Bepoyon okean ufqini ko'rsatish
                cam.fieldOfView = 70f;
            }

            // Narsalarni ushlab turish nuqtasi (Hold Point — qo'l kafti markaziga moslangan):
            if (holdPoint == null)
            {
                Transform existingHp = cameraTransform.Find("HoldPoint");
                if (existingHp != null)
                {
                    holdPoint = existingHp;
                }
                else
                {
                    GameObject hp = new GameObject("HoldPoint");
                    hp.transform.SetParent(cameraTransform, false);
                    hp.transform.localPosition = baseHoldPointLocalPos;
                    hp.transform.localRotation = Quaternion.identity;
                    holdPoint = hp.transform;
                }
            }
        }

        // Animator va modelni sozlash (Haqiqiy Inson Personaji):
        EnsureHumanCharacterVisuals();

        // Birinchi shaxs buyum ushlash nuqtasini sozlash (qo'lsiz, faqat ushlangan buyumlar):
        EnsureFirstPersonHandVisual();
        SelectHotbarItemType(HotbarItemType.EmptyHand);
    }

    void EnsureHumanCharacterVisuals()
    {
        GameObject charPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Models/character.fbx");
        if (charPrefab != null)
        {
            // Eski bot/mannequin modelini tekshirish:
            bool needsReplacement = false;
            if (characterBodyTransform == null)
            {
                needsReplacement = true;
            }
            else
            {
                if (characterBodyTransform.name.Contains("Breathing") || characterBodyTransform.name.Contains("Bot"))
                {
                    needsReplacement = true;
                }

                var smrs = characterBodyTransform.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (smrs == null || smrs.Length == 0)
                {
                    needsReplacement = true;
                }
                else
                {
                    foreach (var smr in smrs)
                    {
                        if (smr.name.Contains("Joints") || smr.name.Contains("Surface"))
                        {
                            needsReplacement = true;
                            break;
                        }
                    }
                }
            }

            if (needsReplacement)
            {
                // Eski bot tanasini o'chirish:
                Transform oldBody = transform.Find("Character_Body");
                if (oldBody != null) Destroy(oldBody.gameObject);

                foreach (Transform child in transform)
                {
                    if (child != cameraTransform && (child.name.Contains("Breathing") || child.name.Contains("Bot")))
                    {
                        Destroy(child.gameObject);
                    }
                }

                GameObject newBody = Instantiate(charPrefab, transform);
                newBody.name = "Character_Body";
                newBody.transform.localPosition = Vector3.zero;
                newBody.transform.localRotation = Quaternion.identity;
                newBody.transform.localScale = Vector3.one;

                characterBodyTransform = newBody.transform;
                characterAnimator = newBody.GetComponent<Animator>();
                if (characterAnimator == null) characterAnimator = newBody.AddComponent<Animator>();

                foreach (var asset in IslandAssetRegistry.LoadAll("Assets/Models/character.fbx"))
                {
                    if (asset is Avatar av && av.isValid)
                    {
                        characterAnimator.avatar = av;
                        break;
                    }
                }

                RuntimeAnimatorController animCtrl = IslandAssetRegistry.Load<RuntimeAnimatorController>("Assets/Animations/PlayerAnimator.controller");
                if (animCtrl != null) characterAnimator.runtimeAnimatorController = animCtrl;

                Material knightMat = IslandAssetRegistry.Load<Material>("Assets/Models/character_Textures/Knight_Player_URP.mat");
                if (knightMat != null)
                {
                    foreach (var smr in newBody.GetComponentsInChildren<SkinnedMeshRenderer>())
                    {
                        smr.sharedMaterial = knightMat;
                    }
                }
            }
        }

        if (characterAnimator == null)
        {
            characterAnimator = GetComponentInChildren<Animator>();
        }

        if (characterAnimator != null)
        {
            characterBodyTransform = characterAnimator.transform;

            if (characterAnimator.isHuman)
            {
                rightUpperArmBone = characterAnimator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            }

            // Birinchi shaxs kamerasiga personajning o'z tanasi (qizil sharf/elka/bo'yin) hech qachon to'sqinlik qilmasligi uchun:
            // Tanasini faqat soya tushiruvchi (ShadowsOnly) rejimga o'tkazamiz (qo'ldagi bolta va mash'ala kamera ichida ko'rinib qolaveradi!):
            HideBodyFromFirstPersonCamera();
        }
    }

    public void HideBodyFromFirstPersonCamera()
    {
        if (characterBodyTransform == null) return;
        foreach (var r in characterBodyTransform.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            if (cameraTransform != null && r.transform.IsChildOf(cameraTransform)) continue;
            string n = r.gameObject.name.ToLower();
            if (n.Contains("axe") || n.Contains("bolta") || n.Contains("torch") || n.Contains("mash") || n.Contains("flame")) continue;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        }
    }

    void Update()
    {
        if (notificationTimer > 0f)
        {
            notificationTimer -= Time.deltaTime;
        }
        if (shipDisembarkCooldown > 0f)
        {
            shipDisembarkCooldown -= Time.deltaTime;
        }

        // Kinematik sahna davomida o'yinchi harakatini muzlatish:
        if (isIntroCutsceneActive)
        {
            HandleCursorLock();
            HandleNightWarmth();
            return;
        }

        // 3-Missiya (Tashlandiq Qishloq va Biskupin Minorasiga tashrif):
        if (!hasVisitedVillage)
        {
            float dToVillage = Vector3.Distance(transform.position, new Vector3(715f, transform.position.y, 975f));
            if (dToVillage <= 42.0f)
            {
                hasVisitedVillage = true;
                ShowNotification(Loc.T(
                    "<color=#FFD700>🏰 <b>Qadimiy Qishloq Xarobalari va Biskupin Minorasini kashf etdingiz!</b>\nOrol oqsoqoli bergan 3-topshiriq bajarildi.</color>",
                    "<color=#FFD700>🏰 <b>You discovered the Ancient Village Ruins & Biskupin Tower!</b>\nElder Quest #3 completed.</color>",
                    "<color=#FFD700>🏰 <b>Вы открыли Древние Руины Деревни и Башню Бискупин!</b>\nЗадание #3 старейшины выполнено.</color>"
                ), 5.5f);
            }
        }

        bool uiBlockingControls = IslandWorldMap.IsMapOpen
                               || IslandWeaponAndCraftSystem.IsCraftMenuOpen
                               || IslandMysteryAndFinale.IsReadingNote
                               || HermitBarterShop.IsShopOpen
                               || IslandCargoStorage.IsAnyStorageOpen
                               || IslandBackpackUI.IsBackpackOpen
                               || IslandControlsGuideUI.IsGuideOpen
                               || IslandDemoMenuManager.IsMenuOpen;

        UpdateShipDeckState();
        HandleWaterPhysics();
        if (!uiBlockingControls) HandleCursorLock();
        if (!uiBlockingControls)
        {
            HandleMouseLook();
        }
        if (!IslandHotAirBalloon.IsPlayerFlying && !PlayerParachuteSystem.IsParachuting && !uiBlockingControls)
        {
            HandleCrouchInput();
            HandleMovement();
        }
        if (!uiBlockingControls)
        {
            HandleBuildInput();
            HandleHotbarScrollInput(); // Sichqoncha dumalog'i va raqamli klavishlar (1..8) orqali narsalarni almashtirish
            HandleTorchInput();
            HandleFishInput();
            HandlePickupAndInteraction();
            UpdateInteractionUI();
        }
        UpdateHeldTorchBurnTimer();
        HandleNightWarmth();

        // Xavfsizlik nazorati: Qo'lda maxluq kallasi yoki qismlari qolib ketmasligini kafolatlash:
        if (holdPoint != null && holdPoint.childCount > 0)
        {
            for (int i = holdPoint.childCount - 1; i >= 0; i--)
            {
                Transform ch = holdPoint.GetChild(i);
                if (ch != null && ch.gameObject != survivalAxeObj)
                {
                    string chName = ch.name.ToLower();
                    if (chName.Contains("head") || chName.Contains("skull") || chName.Contains("severed") || chName.Contains("monster") || chName.Contains("zombie") || chName.Contains("eye") || chName.Contains("nopickup"))
                    {
                        ch.SetParent(null);
                        Destroy(ch.gameObject);
                        if (heldObject == ch.gameObject) heldObject = null;
                    }
                }
            }
        }
    }

    void LateUpdate()
    {
        // 0. Birinchi shaxs qo'li va qurolning tabiiy nafas/yurish chayqalishi:
        UpdateFirstPersonHandPose();

        // 0. Kema palubasida bo'lganda kemaning barcha tebranishi va harakatidan so'ng 100% yakuniy sinxronlash:
        if (isOnShipDeck)
        {
            Transform shipTr = (ShipFloatingPhysics.Instance != null) ? ShipFloatingPhysics.Instance.transform : (ShipwreckIntroManager.Instance != null ? ShipwreckIntroManager.Instance.shipObject?.transform : null);
            if (shipTr != null)
            {
                SyncShipDeckPosition(shipTr);
                Vector3 deckEuler = transform.eulerAngles;
                if (Mathf.Abs(Mathf.DeltaAngle(0f, deckEuler.x)) > 0.05f || Mathf.Abs(Mathf.DeltaAngle(0f, deckEuler.z)) > 0.05f)
                {
                    transform.rotation = Quaternion.Euler(0f, deckEuler.y, 0f);
                }
                return;
            }
        }

        // Personaj hech qachon X/Z o'qida qiyshayib qolmasligi uchun qat'iy tik holatda saqlash:
        Vector3 curEuler = transform.eulerAngles;
        if (Mathf.Abs(Mathf.DeltaAngle(0f, curEuler.x)) > 0.05f || Mathf.Abs(Mathf.DeltaAngle(0f, curEuler.z)) > 0.05f)
        {
            transform.rotation = Quaternion.Euler(0f, curEuler.y, 0f);
        }

        // MUTLAQ YER OSTIGA KIRIB KETMASLIK HIMOYaSI (Titrashsiz barqaror fizika):
        Terrain activeTerrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (activeTerrain != null && !isOnShipDeck && !IslandHotAirBalloon.IsPlayerFlying)
        {
            float groundY = activeTerrain.SampleHeight(transform.position) + activeTerrain.transform.position.y;
            if (transform.position.y < groundY - 0.40f)
            {
                Vector3 p = transform.position;
                p.y = groundY + 0.05f;
                transform.position = p;
                if (velocity.y < 0f) velocity.y = 0f;
            }
        }

        // Cheksiz bo'shliqqa tushib ketganda avtomatik qaytarish:
        if (transform.position.y < -15.0f)
        {
            if (ShipwreckIntroManager.Instance != null && (transform.position.z > 1300f || ShipwreckIntroManager.Instance.isCinematicPlaying))
            {
                TriggerShipFallDeathAndRespawn();
            }
            else
            {
                transform.position = new Vector3(785.0f, 4.0f, 1075.0f);
                velocity = Vector3.zero;
            }
        }

        // Oddiy qo'l uzatish:
        if (rightUpperArmBone != null && reachAmount > 0.001f && !isSwingingAxe)
        {
            rightUpperArmBone.Rotate(Vector3.forward, reachAmount * 50f, Space.Self);
            rightUpperArmBone.Rotate(Vector3.right, reachAmount * 25f, Space.Self);
        }
    }

    void HandleMouseLook()
    {
        if (IslandDemoMenuManager.IsMenuOpen || IslandMultiplayerUI.IsOpen) return;

        float mouseX = 0f;
        float mouseY = 0f;

        if (IslandMobileControls.IsMobileUIActive)
        {
            Vector2 touchLook = IslandMobileControls.ConsumeLookDelta();
            mouseX = touchLook.x * mouseSensitivity * 0.16f;
            mouseY = touchLook.y * mouseSensitivity * 0.16f;
        }
        else
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                mouseX = Mouse.current.delta.x.ReadValue() * mouseSensitivity * 0.1f;
                mouseY = Mouse.current.delta.y.ReadValue() * mouseSensitivity * 0.1f;
            }
#endif
            if (mouseX == 0f && mouseY == 0f)
            {
                mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
                mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;
            }
        }

        transform.Rotate(Vector3.up * mouseX);

        cameraPitch -= mouseY;
        cameraPitch = Mathf.Clamp(cameraPitch, -65f, 75f);

        if (cameraTransform != null)
        {
            Vector3 shakeOffset = Vector3.zero;
            if (shakeDuration > 0f)
            {
                shakeDuration -= Time.deltaTime;
                shakeOffset = new Vector3(
                    Random.Range(-shakeIntensity, shakeIntensity) * 0.7f,
                    Random.Range(-shakeIntensity, shakeIntensity) * 0.5f,
                    0f
                );
                if (shakeDuration <= 0f) shakeIntensity = 0f;
            }
            cameraTransform.localEulerAngles = new Vector3(cameraPitch + shakeOffset.x, shakeOffset.y, 0f);
        }
        bool isWakingUp = ShipwreckIntroManager.Instance != null && ShipwreckIntroManager.Instance.isWakingUpOnBeach;
        if (!isWakingUp && cameraTransform != null)
        {
            Vector3 camEuler = cameraTransform.localEulerAngles;
            if (Mathf.Abs(Mathf.DeltaAngle(0f, camEuler.z)) > 0.05f)
            {
                cameraTransform.localEulerAngles = new Vector3(camEuler.x, camEuler.y, 0f);
            }
        }
    }

    [Header("Yer Qimirlashi va Dev Qadami Silkinishi")]
    private float shakeIntensity = 0f;
    private float shakeDuration = 0f;

    /// <summary>
    /// Ulkan Tog' Devi qadam tashlaganda yoki yerga zarba berganda kamerani silkitish:
    /// </summary>
    public void TriggerEarthquakeShake(float intensity, float duration)
    {
        shakeIntensity = Mathf.Max(shakeIntensity, intensity);
        shakeDuration = Mathf.Max(shakeDuration, duration);
    }

    /// <summary>
    /// Kamera pitch (tepa-past) burchagini tiklash (kinematikdan keyin):
    /// </summary>
    public void ResetCameraPitch(float pitch = 0f)
    {
        cameraPitch = pitch;
        if (cameraTransform != null)
        {
            cameraTransform.localEulerAngles = new Vector3(pitch, 0f, 0f);
        }
    }

    void HandleCrouchInput()
    {
        bool crouchToggle = false;
        bool crouchHold = false;

#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.cKey.wasPressedThisFrame) crouchToggle = true;
            crouchHold = kb.leftCtrlKey.isPressed;
        }
#endif
        if (Input.GetKeyDown(KeyCode.C)) crouchToggle = true;
        if (Input.GetKey(KeyCode.LeftControl)) crouchHold = true;
        if (IslandMobileControls.ConsumeCrouchToggle()) crouchToggle = true;

        if (crouchToggle)
        {
            isCrouchToggled = !isCrouchToggled;
        }

        // Qisilib qolmaslik: Ctrl qo'yib yuborilganda va C bosilmaganda personaj tik turadi:
        isCrouching = isCrouchToggled || crouchHold;

        float targetHeight = isCrouching ? crouchHeight : standHeight;
        float targetCamY = isCrouching ? crouchCamY : standCamY;
        float targetCamZ = isCrouching ? crouchCamZ : standCamZ;

        controller.height = Mathf.Lerp(controller.height, targetHeight, Time.deltaTime * 14f);
        controller.center = new Vector3(0, controller.height * 0.5f, 0);

        if (cameraTransform != null)
        {
            float curY = Mathf.Lerp(cameraTransform.localPosition.y, targetCamY, Time.deltaTime * 14f);
            float curZ = Mathf.Lerp(cameraTransform.localPosition.z, targetCamZ, Time.deltaTime * 14f);
            cameraTransform.localPosition = new Vector3(0f, curY, curZ);
        }

        if (characterBodyTransform != null)
        {
            characterBodyTransform.localPosition = Vector3.zero;
        }
    }

    public void BoardWreckedShipDeck()
    {
        if (ShipwreckIntroManager.Instance == null || ShipwreckIntroManager.Instance.shipObject == null) return;
        Transform shipTr = ShipwreckIntroManager.Instance.shipObject.transform;

        shipLocalDeckPos = new Vector3(0f, 3.45f, 4.0f);
        deckJumpY = 0f;
        deckJumpVelocity = 0f;
        isOnShipDeck = true;
        wasOnShipDeck = true;
        ResetVelocity();
        SyncShipDeckPosition(shipTr);
        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        ShowNotification(Loc.T(
            "<color=#7CFC00>⚓ Kema palubasiga chiqdingiz! Sohilga tushish uchun chetda [E] bosing yoki bortdan sakrang.</color>",
            "<color=#7CFC00>⚓ You boarded the ship deck! Press [E] at the edge to disembark or jump overboard.</color>",
            "<color=#7CFC00>⚓ Вы поднялись на палубу корабля! Нажмите [E] у края, чтобы сойти, или прыгните за борт.</color>"
        ), 3.8f);
    }

    public void DisembarkWreckedShipToBeach()
    {
        isOnShipDeck = false;
        wasOnShipDeck = false;
        shipDisembarkCooldown = 0.85f;
        deckJumpY = 0f;
        deckJumpVelocity = 0f;
        ResetVelocity();

        Vector3 dryShore = (ShipwreckIntroManager.Instance != null)
            ? ShipwreckIntroManager.Instance.GetDryShoreDisembarkPosition()
            : new Vector3(785.0f, 3.6f, 1075.0f);

        CharacterController cc = GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        transform.position = dryShore;
        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        if (cc != null) cc.enabled = true;

        ShowNotification(Loc.T(
            "<color=#FFD700>🏖️ Quruq sohilga tushdingiz.</color>",
            "<color=#FFD700>🏖️ You stepped onto dry shore.</color>",
            "<color=#FFD700>🏖️ Вы сошли на сухой берег.</color>"
        ), 2.8f);
    }

    public void DisembarkWreckedShipByJump(Transform shipTr, bool jumped, float maxWalkX)
    {
        if (shipTr == null)
        {
            DisembarkWreckedShipToBeach();
            return;
        }

        Vector3 localExit = shipLocalDeckPos;
        if (Mathf.Abs(localExit.x) >= maxWalkX - 2.6f || Mathf.Abs(localExit.x) >= Mathf.Abs(localExit.z) * 0.25f)
        {
            float sideSign = (localExit.x >= 0f) ? 1f : -1f;
            localExit.x = sideSign * (maxWalkX + 3.6f);
        }
        else
        {
            float zSign = (localExit.z >= 0f) ? 1f : -1f;
            localExit.z = (zSign > 0f ? 32.8f : -31.5f);
        }

        Vector3 outWorld = shipTr.TransformPoint(localExit);
        Terrain t = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        float groundY = t != null ? (t.SampleHeight(outWorld) + t.transform.position.y) : 1.0f;
        outWorld.y = Mathf.Max(groundY + 0.35f, transform.position.y + (jumped ? 0.55f : 0.05f));

        Vector3 outwardDir = outWorld - shipTr.position;
        outwardDir.y = 0f;
        if (outwardDir.sqrMagnitude < 0.01f) outwardDir = transform.forward;
        outwardDir.y = 0f;
        outwardDir.Normalize();

        isOnShipDeck = false;
        wasOnShipDeck = false;
        shipDisembarkCooldown = 1.4f;
        deckJumpY = 0f;
        deckJumpVelocity = 0f;
        ResetVelocity();

        CharacterController cc = GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        transform.position = outWorld;
        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        Physics.SyncTransforms();
        if (cc != null) cc.enabled = true;

        velocity = outwardDir * (jumped ? 4.2f : 2.2f) + Vector3.up * (jumped ? 3.5f : 0.4f);
        if (soundSystem != null && jumped) soundSystem.PlayJump(true, false);
        ShowNotification(Loc.T(
            "<color=#FFD700>🪜 Kemadan to'g'ridan-to'g'ri pastga sakradingiz!</color>",
            "<color=#FFD700>🪜 You jumped straight down from the ship!</color>",
            "<color=#FFD700>🪜 Вы спрыгнули прямо с корабля!</color>"
        ), 2.5f);
    }

    private void UpdateShipDeckState()
    {
        if (isIntroCutsceneActive) return;

        // 1. Agar sohil kinematikasida uyg'onayotgan bo'lsa:
        if (ShipwreckIntroManager.Instance != null && ShipwreckIntroManager.Instance.isWakingUpOnBeach)
        {
            if (isOnShipDeck)
            {
                isOnShipDeck = false;
                wasOnShipDeck = false;
                CharacterController cc = GetComponent<CharacterController>();
                if (cc != null && !cc.enabled) cc.enabled = true;
            }
            return;
        }

        // 2. Kinematika davomida kema orol sari suzib kelayotganda o'yinchi kema palubasida bo'ladi:
        if (ShipwreckIntroManager.Instance != null && ShipwreckIntroManager.Instance.isCinematicPlaying)
        {
            isOnShipDeck = true;
            return;
        }

        // 3. Ochiq okeanda suzish vaqti (Z > 1400m):
        if (transform.position.z > 1400f)
        {
            isOnShipDeck = true;
            return;
        }

        // 4. Orol sohiliga kelgan kema uchun dinamik paluba tekshiruvi:
        if (ShipwreckIntroManager.Instance != null && ShipwreckIntroManager.Instance.shipObject != null)
        {
            Transform shipTr = ShipwreckIntroManager.Instance.shipObject.transform;
            Vector3 localPos = shipTr.InverseTransformPoint(transform.position);
            bool isWreckedShip = (ShipwreckIntroManager.Instance == null || !ShipwreckIntroManager.Instance.isCinematicPlaying) && shipTr.position.z < 1400f;

            if (isWreckedShip)
            {
                // Kema ostidagi ichi bo'sh korpusga tushib qolishdan himoya:
                if (!isOnShipDeck && shipDisembarkCooldown <= 0f
                    && Mathf.Abs(localPos.x) < 5.5f && localPos.z > -22.0f && localPos.z < 24.0f && localPos.y < 1.15f)
                {
                    DisembarkWreckedShipToBeach();
                    return;
                }

                bool onDryDeck = (Mathf.Abs(localPos.x) <= 8.6f && localPos.z >= -31.5f && localPos.z <= 33.5f && localPos.y >= 2.75f && localPos.y <= 15.5f);
                if (onDryDeck && !isOnShipDeck && shipDisembarkCooldown <= 0f)
                {
                    isOnShipDeck = true;
                    wasOnShipDeck = false;
                }
                else if (!onDryDeck && isOnShipDeck && (ShipFloatingPhysics.Instance == null || !ShipFloatingPhysics.Instance.isPlayerSteering))
                {
                    isOnShipDeck = false;
                    wasOnShipDeck = false;
                    CharacterController cc = GetComponent<CharacterController>();
                    if (cc != null && !cc.enabled) cc.enabled = true;
                }

                // [E] tugmasi orqali kemaga chiqish va quruq sohilga tushish:
                if (!isOnShipDeck && shipDisembarkCooldown <= 0f)
                {
                    if (Mathf.Abs(localPos.x) <= 17.5f && localPos.z >= -36.0f && localPos.z <= 38.0f)
                    {
                        Vector3 nearestLocal = new Vector3(Mathf.Clamp(localPos.x, -6.5f, 6.5f), 3.6f, Mathf.Clamp(localPos.z, -24.0f, 24.0f));
                        Vector3 nearestDeckPoint = shipTr.TransformPoint(nearestLocal);
                        if (Vector3.Distance(transform.position, nearestDeckPoint) <= 18.0f)
                        {
                            IslandInteractionFocus.RegisterCandidate(
                                "wreck_ship_board",
                                Loc.T("⚓ [E] Kema palubasiga chiqish", "⚓ [E] Board Ship Deck", "⚓ [E] Подняться на палубу"),
                                nearestDeckPoint,
                                18.0f,
                                -0.35f,
                                false,
                                0f,
                                1.5f,
                                BoardWreckedShipDeck);
                        }
                    }
                }
                else if (isOnShipDeck && (ShipFloatingPhysics.Instance == null || !ShipFloatingPhysics.Instance.isPlayerSteering))
                {
                    if (Mathf.Abs(shipLocalDeckPos.x) >= 4.6f || shipLocalDeckPos.z >= 20.0f || shipLocalDeckPos.z <= -20.0f)
                    {
                        Vector3 lookTarget = transform.position + (cameraTransform != null ? cameraTransform.forward * 2.0f : transform.forward * 2.0f);
                        IslandInteractionFocus.RegisterCandidate(
                            "wreck_ship_disembark",
                            Loc.T("🪜 [Space] Narvondan sakrab tushish  |  [E] Sohilga tushish", "🪜 [Space] Jump Off Ladder  |  [E] Step Onto Shore", "🪜 [Space] Спрыгнуть с трапа  |  [E] Сойти на берег"),
                            lookTarget,
                            5.0f,
                            -1.0f,
                            false,
                            0f,
                            -5.0f,
                            DisembarkWreckedShipToBeach);
                    }
                }
            }
            else
            {
                bool onDeck = (Mathf.Abs(localPos.x) <= 8.8f && localPos.z >= -31.5f && localPos.z <= 33.5f && localPos.y >= 1.5f && localPos.y <= 18.0f);
                if (onDeck && !isOnShipDeck)
                {
                    isOnShipDeck = true;
                    wasOnShipDeck = false;
                }
                else if (!onDeck && isOnShipDeck && (ShipFloatingPhysics.Instance == null || !ShipFloatingPhysics.Instance.isPlayerSteering))
                {
                    isOnShipDeck = false;
                    wasOnShipDeck = false;
                    CharacterController cc = GetComponent<CharacterController>();
                    if (cc != null && !cc.enabled) cc.enabled = true;
                }
            }
        }
        else
        {
            if (isOnShipDeck)
            {
                isOnShipDeck = false;
                wasOnShipDeck = false;
                CharacterController cc = GetComponent<CharacterController>();
                if (cc != null && !cc.enabled) cc.enabled = true;
            }
        }
    }

    void HandleWaterPhysics()
    {
        // 0. Ochiq okeanda kema sayohati paytida (Z > 1300m yoki kinematikada):
        if (transform.position.z > 1300f || (ShipwreckIntroManager.Instance != null && ShipwreckIntroManager.Instance.isCinematicPlaying))
        {
            ShipwreckIntroManager sim = ShipwreckIntroManager.Instance;
            if (sim != null && sim.shipObject != null && !sim.isWakingUpOnBeach && !isOnShipDeck)
            {
                Transform shipTr = sim.shipObject.transform;
                Vector3 localPos = shipTr.InverseTransformPoint(transform.position);

                // Faqat kema bortidan ancha tashqariga va chuqur okeanga tushib ketgandagina qaytarish:
                bool isOutsideShipHull = (Mathf.Abs(localPos.x) > 10.5f) || (localPos.z < -34.0f) || (localPos.z > 36.0f) || (Vector3.Distance(transform.position, shipTr.position) > 48f);
                bool isUnderwaterOrBelowKeel = (transform.position.y <= waterLevel - 1.2f) || (localPos.y < -5.5f);
                if (isOutsideShipHull && isUnderwaterOrBelowKeel)
                {
                    TriggerShipFallDeathAndRespawn();
                    return;
                }
            }

            isOnShipDeck = true;
            isInWater = false;
            isSwimming = false;
            isHeadUnderwater = false;
            currentOxygen = maxOxygen;
            return;
        }

        // 1. Kema rifida yoki Havo Shari atrofida sayozlikda yurish (suv to'pig'i balandligida — suzish yoki cho'kish yo'q):
        if (IsInShipwreckZone(transform.position) || IslandHotAirBalloon.IsNearBalloon(transform.position, 28.0f))
        {
            isInWater = false;
            isSwimming = false;
            isHeadUnderwater = false;
            currentOxygen = maxOxygen;
            return;
        }

        // 2. Orol Sohili va Quruqlik holati (Dengizga o'tish to'silgan, kompyuter qotishining oldi olingan):
        if (!isOnShipDeck)
        {
            isInWater = false;
            isSwimming = false;
            if (isHeadUnderwater)
            {
                isHeadUnderwater = false;
                if (DayNightAtmosphereController.Instance != null)
                {
                    DayNightAtmosphereController.Instance.ApplyLightingAndAtmosphere();
                }
            }
            currentOxygen = maxOxygen;
        }
        else
        {
            if (isHeadUnderwater && DayNightAtmosphereController.Instance != null)
            {
                DayNightAtmosphereController.Instance.ApplyLightingAndAtmosphere();
            }
            isInWater = false;
            isSwimming = false;
            isHeadUnderwater = false;
            currentOxygen = maxOxygen;
        }

        // 3. Cheksizlikka tushib ketishdan mutlaq himoya (Safety Ocean Catchment):
        if (transform.position.y < -30.0f)
        {
            velocity.y = 8.0f;
            transform.position = new Vector3(transform.position.x, -18.0f, transform.position.z);
        }
    }

    /// <summary>
    /// Kema sayohati paytida kemadan suvga qulab tushganda o'lish va to'g'ridan-to'g'ri kemada qayta tirilish:
    /// </summary>
    public void TriggerShipFallDeathAndRespawn()
    {
        // Faqat orolda sohilida yotib uyg'onish kinematikasi vaqtida kemaga qaytarilmaydi:
        if (ShipwreckIntroManager.Instance != null && ShipwreckIntroManager.Instance.isWakingUpOnBeach)
        {
            isOnShipDeck = false;
            wasOnShipDeck = false;
            CharacterController pcc = GetComponent<CharacterController>();
            if (pcc != null && !pcc.enabled) pcc.enabled = true;
            return;
        }

        ShipwreckIntroManager sim = ShipwreckIntroManager.Instance;
        if (sim != null && sim.shipObject != null && (transform.position.z > 1300f || sim.isCinematicPlaying))
        {
            shipLocalDeckPos = new Vector3(0f, 3.45f, 8.0f);
            deckJumpY = 0f;
            deckJumpVelocity = 0f;
            isOnShipDeck = true;
            wasOnShipDeck = true;
            SyncShipDeckPosition(sim.shipObject.transform);
            transform.rotation = Quaternion.Euler(0f, sim.shipObject.transform.eulerAngles.y, 0f);
            lastShipYaw = sim.shipObject.transform.eulerAngles.y;
            velocity = Vector3.zero;
            isInWater = false;
            isSwimming = false;
            isHeadUnderwater = false;
            currentOxygen = maxOxygen;
            ShowNotification(Loc.T(
            "<color=#7CFC00>⚓ Kema palubasiga xavfsiz qaytarildingiz!</color>",
            "<color=#7CFC00>⚓ Safely returned to the ship deck!</color>",
            "<color=#7CFC00>⚓ Вы благополучно вернулись на палубу!</color>"
        ), 3.0f);
        }
        else
        {
            isOnShipDeck = false;
            wasOnShipDeck = false;
            CharacterController pcc = GetComponent<CharacterController>();
            if (pcc != null && !pcc.enabled) pcc.enabled = true;
        }
    }

    /// <summary>
    /// Kema palubasida o'yinchi harakatini mahalliy (local) koordinatalarda barqaror boshqarish.
    /// Kema qanchalik chayqalmasin, to'lqin urilmasin yoki tez suzmasin, o'yinchi hech qachon
    /// palubadan tushib ketmaydi, okeanga cho'kmaydi va kemadan orqada qolib ketmaydi!
    /// </summary>
    void HandleShipDeckMovement(Transform shipTr)
    {
        if (shipTr == null) return;

        // 1. Agar birinchi marta kema palubasiga chiqilayotgan bo'lsa:
        if (!wasOnShipDeck)
        {
            wasOnShipDeck = true;
            Vector3 curLocal = shipTr.InverseTransformPoint(transform.position);
            if (curLocal.y < 2.0f || curLocal.z < -32.0f || curLocal.z > 34.0f || Mathf.Abs(curLocal.x) > 9.0f)
            {
                shipLocalDeckPos = new Vector3(0f, 3.45f, 8.0f);
            }
            else
            {
                shipLocalDeckPos = curLocal;
            }
            lastShipYaw = shipTr.eulerAngles.y;
            deckJumpY = 0f;
            deckJumpVelocity = 0f;
        }

        // 2. Shturvalda turgan paytda to'liq barqarorlik (8.35m shturval kapitan platformasi sathi):
        if (ShipFloatingPhysics.Instance != null && ShipFloatingPhysics.Instance.isPlayerSteering)
        {
            isCrouching = false;
            isCrouchToggled = false;
            shipLocalDeckPos = new Vector3(0f, 8.35f, -22.50f);
            deckJumpY = 0f;
            deckJumpVelocity = 0f;
            SyncShipDeckPosition(shipTr);
            transform.rotation = Quaternion.Euler(0f, shipTr.eulerAngles.y, 0f);

            if (characterAnimator != null)
            {
                characterAnimator.SetBool("IsRunning", false);
                characterAnimator.SetBool("IsSprinting", false);
                characterAnimator.SetBool("IsGrounded", true);
            }
            if (soundSystem != null)
            {
                soundSystem.UpdateMovementAudio(true, false, false, false, true, false, false, 0f, 0f);
            }
            return;
        }

        // 3. Palubada erkin yurish uchun kiritmalarni o'qish:
        float horiz = 0f;
        float vert = 0f;
        bool isSprinting = false;
        bool jumpPressed = false;

#if ENABLE_INPUT_SYSTEM
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null)
        {
            if (kb.wKey.isPressed) vert += 1f;
            if (kb.sKey.isPressed) vert -= 1f;
            if (kb.dKey.isPressed) horiz += 1f;
            if (kb.aKey.isPressed) horiz -= 1f;
            isSprinting = kb.leftShiftKey.isPressed;
            jumpPressed = kb.spaceKey.wasPressedThisFrame;
        }
#endif
        if (horiz == 0f && vert == 0f)
        {
            horiz = Input.GetAxisRaw("Horizontal");
            vert = Input.GetAxisRaw("Vertical");
            if (!isSprinting) isSprinting = Input.GetKey(KeyCode.LeftShift);
            if (!jumpPressed) jumpPressed = Input.GetKeyDown(KeyCode.Space);
        }

        if (IslandMobileControls.IsMobileUIActive)
        {
            Vector2 mobMove = IslandMobileControls.MoveInput;
            if (mobMove.sqrMagnitude > 0.01f)
            {
                horiz = mobMove.x;
                vert = mobMove.y;
                if (IslandMobileControls.IsSprinting) isSprinting = true;
            }
            if (IslandMobileControls.ConsumeJump()) jumpPressed = true;
        }

        if (isCrouching)
        {
            isSprinting = false;
            jumpPressed = false;
        }

        // Kamera yo'nalishi bo'yicha kemaning mahalliy tekisligida harakatlanishi:
        Vector3 moveInput = (transform.forward * vert + transform.right * horiz);
        Vector3 localMoveDir = shipTr.InverseTransformDirection(moveInput);
        localMoveDir.y = 0f;
        if (localMoveDir.sqrMagnitude > 1f) localMoveDir.Normalize();

        Vector2 prevLocalXZ = new Vector2(shipLocalDeckPos.x, shipLocalDeckPos.z);
        float moveSpeed = isCrouching ? crouchSpeed : (isSprinting ? runSpeed : walkSpeed);
        shipLocalDeckPos.x += localMoveDir.x * moveSpeed * Time.deltaTime;
        shipLocalDeckPos.z += localMoveDir.z * moveSpeed * Time.deltaTime;

        // 4. Kema bortlari va halokat kemasidan sohilga chiqish (istalgan qismda erkin yurish):
        float maxWalkX = 8.2f;
        if (shipLocalDeckPos.z > 26.0f)
        {
            float tBow = Mathf.InverseLerp(26.0f, 32.5f, shipLocalDeckPos.z);
            maxWalkX = Mathf.Lerp(8.2f, 4.6f, tBow);
        }

        bool isWrecked = (ShipwreckIntroManager.Instance == null || !ShipwreckIntroManager.Instance.isCinematicPlaying) && shipTr.position.z < 1400f;
        if (isWrecked)
        {
            bool pushingOverSide = (Mathf.Abs(shipLocalDeckPos.x) >= maxWalkX - 0.05f &&
                                    Mathf.Sign(localMoveDir.x) == Mathf.Sign(shipLocalDeckPos.x) &&
                                    Mathf.Abs(localMoveDir.x) > 0.25f) ||
                                   shipLocalDeckPos.x > maxWalkX + 0.05f || shipLocalDeckPos.x < -(maxWalkX + 0.05f);
            bool jumpingAtRailOrLadder = jumpPressed && (Mathf.Abs(shipLocalDeckPos.x) >= maxWalkX - 2.6f || shipLocalDeckPos.z >= 26.5f || shipLocalDeckPos.z <= -26.5f);
            if (pushingOverSide || jumpingAtRailOrLadder)
            {
                DisembarkWreckedShipByJump(shipTr, jumpPressed, maxWalkX);
                return;
            }
        }

        shipLocalDeckPos.x = Mathf.Clamp(shipLocalDeckPos.x, -maxWalkX, maxWalkX);
        shipLocalDeckPos.z = Mathf.Clamp(shipLocalDeckPos.z, -30.5f, 32.5f);

        // 5. Paluba qavatlari balandligi va silliq zinapoyalar:
        float floorY = GetShipDeckFloorHeight(shipTr, shipLocalDeckPos.x, shipLocalDeckPos.z);

        // 6. Palubada sakrash fizikasi (Jump Physics):
        if (jumpPressed && deckJumpY <= 0.01f && !isCrouching)
        {
            deckJumpVelocity = 5.2f;
            if (soundSystem != null) soundSystem.PlayJump(true, false);
        }

        bool wasDeckAirborne = deckJumpY > 0.02f;
        float deckImpactVel = Mathf.Abs(deckJumpVelocity);
        if (deckJumpVelocity != 0f || deckJumpY > 0f)
        {
            deckJumpY += deckJumpVelocity * Time.deltaTime;
            deckJumpVelocity -= 18.0f * Time.deltaTime;
            if (deckJumpY <= 0f)
            {
                deckJumpY = 0f;
                deckJumpVelocity = 0f;
                if (wasDeckAirborne && soundSystem != null)
                {
                    soundSystem.PlayLand(Mathf.Max(4.8f, deckImpactVel), true, false);
                }
            }
        }

        shipLocalDeckPos.y = floorY + deckJumpY;

        // 7. O'yinchini kema koordinatasiga to'liq silliq joylashtirish:
        SyncShipDeckPosition(shipTr);

        // 8. Ovoz va animatsiyalar:
        float actualDeckDist = Vector2.Distance(prevLocalXZ, new Vector2(shipLocalDeckPos.x, shipLocalDeckPos.z));
        bool deckGrounded = deckJumpY <= 0.02f;
        bool isMoving = actualDeckDist > 0.001f;
        if (soundSystem != null)
        {
            soundSystem.UpdateMovementAudio(deckGrounded, isMoving, isSprinting, isCrouching, true, false, false, deckJumpVelocity, actualDeckDist);
        }

        if (characterAnimator != null)
        {
            characterAnimator.SetBool("IsRunning", isMoving);
            characterAnimator.SetBool("IsSprinting", isSprinting && isMoving);
            characterAnimator.SetBool("IsGrounded", deckGrounded);
        }
    }

    /// <summary>
    /// Kema bilan 100% mutlaq fazoviy sinxronlash (Titroqsiz va qat'iy joylashuv):
    /// </summary>
    public void SyncShipDeckPosition(Transform shipTr)
    {
        if (shipTr == null) return;

        Vector3 targetWorld = shipTr.TransformPoint(shipLocalDeckPos);
        CharacterController cc = GetComponent<CharacterController>();
        if (cc != null && cc.enabled)
        {
            cc.enabled = false;
        }
        transform.position = targetWorld;

        float curYaw = shipTr.eulerAngles.y;
        float deltaYaw = Mathf.DeltaAngle(lastShipYaw, curYaw);
        if (Mathf.Abs(deltaYaw) > 0.001f && Mathf.Abs(deltaYaw) < 30.0f)
        {
            transform.Rotate(0f, deltaYaw, 0f, Space.World);
        }
        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        lastShipYaw = curYaw;
    }

    /// <summary>
    /// Kemaning paluba sathlari, zinapoyalar va rampalarining aniq mahalliy balandligi:
    /// </summary>
    public static float GetShipDeckFloorHeight(Transform shipTr, float localX, float localZ)
    {
        return GetShipDeckFloorHeightAnalytical(localX, localZ);
    }

    public static float GetShipDeckFloorHeightAnalytical(float localX, float localZ)
    {
        float absX = Mathf.Abs(localX);
        bool isOnStairX = absX >= 3.8f; // Chap yoki o'ng haqiqiy zinapoyalar (|X| >= 3.8f dan 7.8f gacha)

        if (localZ <= -27.0f)
        {
            return 8.67f; // Poop deck (eng orqa ko'tarilgan platforma)
        }
        else if (localZ <= -25.0f)
        {
            float t = Mathf.InverseLerp(-25.0f, -27.0f, localZ);
            return Mathf.Lerp(7.11f, 8.67f, t); // Kichik orqa zinapoyalar
        }
        else if (localZ <= -20.0f)
        {
            // Shturval maydonchasi (Kapitan platformasi: |X| <= 1.6m va Z: -23.2m dan -21.0m gacha):
            if (absX <= 1.6f && localZ >= -23.2f && localZ <= -21.0f)
            {
                return 8.35f; // Kapitan shturval maydonchasida baland, g'ururli turadi!
            }
            // Quarterdeck palubasi taxtalari (bir tekis 7.11m sathi, sun'iy ko'tarilish yoki havoda qolish yo'q):
            return 7.11f;
        }
        else if (localZ < -14.1f)
        {
            // Paluba kengligi bo'ylab shturval maydoniga silliq ko'tarilish (-14.1m dan -20.0m gacha):
            float t = Mathf.InverseLerp(-14.1f, -20.0f, localZ);
            return Mathf.Lerp(3.45f, 7.11f, t);
        }
        else if (localZ <= 13.5f)
        {
            if (localX > 7.0f && localZ >= -0.5f && localZ <= 4.0f)
            {
                float gt = Mathf.Clamp01((localX - 7.0f) / 2.5f);
                return Mathf.Lerp(3.45f, 1.80f, gt); // Sohilga tushish trap/gangway rampasi
            }
            return 3.45f; // Asosiy paluba (Main Deck Floor taxtalari)
        }
        else if (localZ < 22.1f)
        {
            if (localZ <= 20.1f) return 3.45f;
            float t = Mathf.InverseLerp(20.1f, 22.1f, localZ);
            return Mathf.Lerp(3.45f, 5.01f, t); // Burun qismi zinapoyasi (Forecastle stairs)
        }
        else if (localZ <= 29.8f)
        {
            return 5.01f; // Burun maydonchasi (Forecastle platform)
        }
        else
        {
            float t = Mathf.InverseLerp(29.8f, 32.5f, localZ);
            return Mathf.Lerp(5.01f, 6.94f, t); // Burun uchi ko'tarilishi (Bow tip)
        }
    }

    void HandleMovement()
    {
        if (isSwimming)
        {
            // CHUQUR DENGIZDA SUZISH FIZIKASI (3D Wave Buoyancy & Swimming Motion):
            float h = 0f;
            float v = 0f;
            bool jumpDown = false;

#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed) v += 1f;
                if (kb.sKey.isPressed) v -= 1f;
                if (kb.dKey.isPressed) h += 1f;
                if (kb.aKey.isPressed) h -= 1f;
                jumpDown = kb.spaceKey.isPressed;
            }
#endif
            if (h == 0f && v == 0f)
            {
                h = Input.GetAxisRaw("Horizontal");
                v = Input.GetAxisRaw("Vertical");
                if (!jumpDown) jumpDown = Input.GetKey(KeyCode.Space);
            }
            if (IslandMobileControls.IsMobileUIActive)
            {
                Vector2 mobMove = IslandMobileControls.MoveInput;
                if (mobMove.sqrMagnitude > 0.01f)
                {
                    h = mobMove.x;
                    v = mobMove.y;
                }
                if (IslandMobileControls.IsJumpHeld) jumpDown = true;
            }

            Vector3 swimForward = cameraTransform != null ? cameraTransform.forward : transform.forward;
            Vector3 swimRight = cameraTransform != null ? cameraTransform.right : transform.right;
            Vector3 swimDir = (swimForward * v + swimRight * h).normalized;

            // Vertikal suzish (Yuqoriga [Space], sho'ng'ish [C/Ctrl], yoki suv yuzasida suzib turish):
            float waveH = RealisticOceanWater.GetWaveHeight(transform.position.x, transform.position.z, Time.time);
            float targetSurfaceY = waterLevel + waveH - 1.05f;
            float verticalSwim = 0f;
            if (jumpDown)
            {
                verticalSwim = 4.2f; // Yuqoriga tez suzib chiqish
            }
            else if (Input.GetKey(KeyCode.C) || Input.GetKey(KeyCode.LeftControl))
            {
                verticalSwim = -3.2f; // Sho'ng'ish
            }
            else
            {
                // Neytral suzish: Arximed kuchi o'yinchini to'lqin yuzasida barqaror ushlab turadi
                verticalSwim = Mathf.Clamp((targetSurfaceY - transform.position.y) * 4.5f, -3.0f, 6.0f);
            }

            velocity.y = verticalSwim;
            if (controller != null && controller.enabled && controller.gameObject.activeInHierarchy)
            {
                controller.Move((swimDir * swimSpeed + Vector3.up * velocity.y) * Time.deltaTime);
            }

            // Agar suzish paytida sohil qirg'og'iga yetib kelinsa, darhol quruqlikka chiqish:
            if (controller.isGrounded && transform.position.y > waterLevel - 1.30f)
            {
                isSwimming = false;
            }

            if (characterAnimator != null)
            {
                characterAnimator.SetBool("IsRunning", false);
                characterAnimator.SetBool("IsSprinting", false);
                characterAnimator.SetBool("IsGrounded", false);
            }

            // Suvda suzayotganda quloch otish va suv sachrash tovushlari:
            bool isSwimMoving = swimDir.sqrMagnitude > 0.01f || Mathf.Abs(verticalSwim) > 0.8f;
            if (soundSystem != null)
            {
                soundSystem.UpdateMovementAudio(false, isSwimMoving, false, false, false, true, true, velocity.y);
            }
            return;
        }

        // KEMA PALUBASIDA MUSTAHKAM VA TEBRANMAS HARAKAT:
        if (isOnShipDeck)
        {
            Transform shipTr = (ShipFloatingPhysics.Instance != null) ? ShipFloatingPhysics.Instance.transform : (ShipwreckIntroManager.Instance != null ? ShipwreckIntroManager.Instance.shipObject?.transform : null);
            if (shipTr != null)
            {
                HandleShipDeckMovement(shipTr);
                return;
            }
        }

        // Shturval boshqaruvi paytida personaj o'z-o'zidan harakatlanmasligi va narsalarga urilmasligi uchun:
        if (ShipFloatingPhysics.Instance != null && ShipFloatingPhysics.Instance.isPlayerSteering && isOnShipDeck)
        {
            velocity = Vector3.zero;
            if (characterAnimator != null)
            {
                characterAnimator.SetBool("IsRunning", false);
                characterAnimator.SetBool("IsSprinting", false);
                characterAnimator.SetBool("IsGrounded", true);
            }
            if (soundSystem != null)
            {
                soundSystem.UpdateMovementAudio(true, false, false, false, true, false, false, 0f, 0f);
            }
            return;
        }

                // 1. ISHONCHLI YERGA TEGISH VA QADAM TEKSHIRUVI (Robust Ground Check):
        // Relyefda mikrouzilish bo'lsa ham SphereCast orqali yerni aniq topadi:
        bool ccGrounded = controller.isGrounded;
        bool sphereGrounded = false;
        RaycastHit groundHit;
        float groundCheckDist = controller.skinWidth + 0.35f;
        Vector3 sphereOrigin = transform.position + Vector3.up * (controller.radius + 0.08f);
        if (Physics.SphereCast(sphereOrigin, controller.radius * 0.85f, Vector3.down, out groundHit, groundCheckDist, ~0, QueryTriggerInteraction.Ignore))
        {
            if (!groundHit.collider.transform.IsChildOf(transform) && groundHit.collider.transform != transform)
            {
                sphereGrounded = true;
            }
        }
        isGrounded = ccGrounded || sphereGrounded;

        // KEMADAGI TORTISH KUCHI VA YOPISHISH (Ship Sticky Gravity & Ground Snapping):
        if (isOnShipDeck)
        {
            controller.stepOffset = 0.65f;
            controller.slopeLimit = 75.0f;
            if (!isGrounded && velocity.y <= 0.1f)
            {
                int hitCount = Physics.RaycastNonAlloc(transform.position + Vector3.up * 0.25f, Vector3.down, shipGroundHitBuffer, 0.85f, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hitCount; i++)
                {
                    Collider hitCol = shipGroundHitBuffer[i].collider;
                    if (hitCol != null && !hitCol.transform.IsChildOf(transform) && hitCol.transform != transform)
                    {
                        isGrounded = true;
                        velocity.y = 0f;
                        break;
                    }
                }
            }
            else if (isGrounded && velocity.y < 0f)
            {
                velocity.y = 0f;
            }
        }
        else
        {
            controller.stepOffset = 0.45f;
            controller.slopeLimit = 55.0f;
        }

        // Yerda turganida pastga tortish tezligini chegaralash (Yerni tagiga botib ketishni 100% to'xtatadi!):
        if (isGrounded && velocity.y < 0 && !isOnShipDeck)
        {
            velocity.y = -2.5f;
        }
        if (isGrounded && !isOnShipDeck)
        {
            velocity.x = 0f;
            velocity.z = 0f;
        }
        else if (!isOnShipDeck)
        {
            velocity.x = Mathf.MoveTowards(velocity.x, 0f, 6.5f * Time.deltaTime);
            velocity.z = Mathf.MoveTowards(velocity.z, 0f, 6.5f * Time.deltaTime);
        }

        float horiz = 0f;
        float vert = 0f;
        bool isSprinting = false;
        bool jumpPressed = false;

#if ENABLE_INPUT_SYSTEM
        var kb2 = Keyboard.current;
        if (kb2 != null)
        {
            if (kb2.wKey.isPressed) vert += 1f;
            if (kb2.sKey.isPressed) vert -= 1f;
            if (kb2.dKey.isPressed) horiz += 1f;
            if (kb2.aKey.isPressed) horiz -= 1f;
            isSprinting = kb2.leftShiftKey.isPressed;
            if (kb2.spaceKey.wasPressedThisFrame) jumpPressed = true;
        }
#endif
        if (horiz == 0f && vert == 0f)
        {
            horiz = Input.GetAxisRaw("Horizontal");
            vert = Input.GetAxisRaw("Vertical");
        }
        if (!isSprinting) isSprinting = Input.GetKey(KeyCode.LeftShift);
        if (!jumpPressed) jumpPressed = Input.GetKeyDown(KeyCode.Space);

        if (IslandMobileControls.IsMobileUIActive)
        {
            Vector2 mobMove = IslandMobileControls.MoveInput;
            if (mobMove.sqrMagnitude > 0.01f)
            {
                horiz = mobMove.x;
                vert = mobMove.y;
                if (IslandMobileControls.IsSprinting) isSprinting = true;
            }
            if (IslandMobileControls.ConsumeJump()) jumpPressed = true;
        }

        // Jump buffer va Coyote time yangilash (Har qanday tezlikda Space bosilganda 100% sakraydi!):
        if (jumpPressed) jumpBufferTimer = 0.22f;
        else if (jumpBufferTimer > 0f) jumpBufferTimer -= Time.deltaTime;

        if (isGrounded) coyoteTimer = 0.18f;
        else if (coyoteTimer > 0f) coyoteTimer -= Time.deltaTime;

        // Sakrash harakati (Jump execution):
        if (jumpBufferTimer > 0f && (isGrounded || coyoteTimer > 0f))
        {
            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
            isCrouching = false;
            isCrouchToggled = false;
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
            if (soundSystem != null) soundSystem.PlayJump(isOnShipDeck, isInWater);
        }

        Vector3 move = (transform.forward * vert + transform.right * horiz).normalized;
        float speed = isCrouching ? crouchSpeed : (isSprinting ? runSpeed : walkSpeed);

        // Sayoz suvda (Wading) yurish tezligini sekinlashtirish:
        if (isInWater)
        {
            float immersionDepth = waterLevel - transform.position.y;
            float wadeSlowFactor = Mathf.Clamp01((immersionDepth - 0.1f) / 1.15f);
            speed = Mathf.Lerp(speed, speed * 0.45f, wadeSlowFactor);
        }

        velocity.y += gravity * Time.deltaTime;

        // Dengiz ichiga o'tishni to'suvchi xavfsizlik to'sig'i:
        EnforceShorelineOceanBarrier(ref move, ref velocity);

        // Kema palubasida gravitatsiyani boshqarish va o'z-o'zidan sirpanishni to'liq bartaraf qilish:
        if (isOnShipDeck && isGrounded && !jumpPressed)
        {
            velocity.y = 0f;
            if (move.sqrMagnitude < 0.001f)
            {
                move = Vector3.zero;
            }
        }

        // Zinapoyalardan tutilmasdan, qotib qolmasdan ravon chiqish uchun yagona harakat vektori:
        Vector3 prevWorldPos = transform.position;
        Vector3 finalMove = (move * speed) + velocity;
        if (controller != null && controller.enabled && controller.gameObject.activeInHierarchy)
        {
            controller.Move(finalMove * Time.deltaTime);
            ClampPositionToDryBeach();
        }

        float horizDist = Vector2.Distance(
            new Vector2(prevWorldPos.x, prevWorldPos.z),
            new Vector2(transform.position.x, transform.position.z));
        bool isMovingHoriz = move.sqrMagnitude > 0.01f && horizDist > 0.001f;
        if (soundSystem != null)
        {
            soundSystem.UpdateMovementAudio(isGrounded, isMovingHoriz, isSprinting, isCrouching, isOnShipDeck, isInWater, isSwimming, velocity.y, horizDist);
        }

        if (characterAnimator != null)
        {
            bool isMoving = isMovingHoriz && isGrounded;
            characterAnimator.SetBool("IsRunning", isMoving);
            characterAnimator.SetBool("IsSprinting", isSprinting && isMoving);
            characterAnimator.SetBool("IsGrounded", isGrounded);
        }
    }

    /// <summary>
    /// Kema halokati rif hududi (kema atrofidagi 52 metrli sohil va sayozlik).
    /// Bu hududda o'yinchi kemani barcha tomondan (sohil tomondan ham, dengiz tomondan "ag'idan" ham)
    /// bemalol aylanib yura oladi, korpusni ko'zdan kechiradi va zinalar orqali palubaga chiqa oladi.
    /// </summary>
    public static bool IsInShipwreckZone(Vector3 pos)
    {
        Vector3 shipPos = new Vector3(830.0f, -0.45f, 1170.0f);
        if (ShipwreckIntroManager.Instance != null && ShipwreckIntroManager.Instance.shipObject != null)
        {
            shipPos = ShipwreckIntroManager.Instance.shipObject.transform.position;
        }
        if (shipPos.z > 2500f) return false; // Ochiq okeanda suzayotganda emas

        float dx = pos.x - shipPos.x;
        float dz = pos.z - shipPos.z;
        return (dx * dx + dz * dz) <= (52.0f * 52.0f);
    }

    /// <summary>
    /// Kemada yoki kinoda bo'lganda sohil to'siqlaridan himoya:
    /// </summary>
    public bool IsSafeFromOceanClamp()
    {
        if (isOnShipDeck || isIntroCutsceneActive || IslandDreamArenaSystem.IsDreamActive) return true;
        if (transform.position.z > 1300f) return true;
        ShipwreckIntroManager intro = ShipwreckIntroManager.Instance;
        if (intro != null)
        {
            if (intro.isCinematicPlaying) return true;
            if (intro.shipObject != null && Vector3.Distance(transform.position, intro.shipObject.transform.position) < 55f) return true;
        }
        return false;
    }

    /// <summary>
    /// Personaj chuqur dengiz ichiga o'ta olmasligi uchun tabiiy qirg'oq to'sig'i (Shoreline Ocean Barrier).
    /// Personaj sohil qumida bemalol yura oladi, ammo chuqur dengizga kira olmaydi.
    /// Kema halokati rifida esa erkin aylanib yurish va palubaga chiqish mumkin!
    /// </summary>
    private void EnforceShorelineOceanBarrier(ref Vector3 move, ref Vector3 velocity)
    {
        // Ochiq okean sayohatida, kema yaqinida yoki kinematikada sohil to'sig'i mutlaqo ishlamaydi:
        if (IsSafeFromOceanClamp()) return;
        if (IsInShipwreckZone(transform.position)) return; // Kema atrofida to'siq yo'q!
        if (IslandHotAirBalloon.IsNearBalloon(transform.position, 28.0f)) return; // Havo shari atrofida to'siq yo'q!
        if (IslandRiverSystem.Instance != null && IslandRiverSystem.Instance.IsNearRiver(transform.position, 12.0f)) return;

        oceanBarrierNotifyCooldown -= Time.deltaTime;

        if (move.sqrMagnitude <= 0.001f) return;

        Vector3 pos = transform.position;
        float curElev = ShipwreckIntroManager.SampleIslandElevation(pos.x, pos.z);
        Vector3 testPos = pos + move.normalized * (walkSpeed * Time.deltaTime * 2.5f);
        if (IsInShipwreckZone(testPos)) return;
        if (IslandHotAirBalloon.IsNearBalloon(testPos, 28.0f)) return;
        if (IslandRiverSystem.Instance != null && IslandRiverSystem.Instance.IsNearRiver(testPos, 12.0f)) return;

        float nextElev = ShipwreckIntroManager.SampleIslandElevation(testPos.x, testPos.z);

        // Faqat chuqurroq dengiz tomon (-0.55m dan pastga) tushilayotgandagina to'sish; quruqlikka chiqish doim ochiq!
        if (nextElev <= -0.55f && nextElev < curElev - 0.01f)
        {
            Vector3 inlandDir = GetInlandDirection(pos);
            Vector3 seawardDir = -inlandDir;

            float seawardSpeed = Vector3.Dot(move, seawardDir);
            if (seawardSpeed > 0f)
            {
                move -= seawardDir * seawardSpeed;
            }

            // Agar qolgan sirpanish yo'nalishi ham chuqur suvga olib kirsa, magnit kabi tortmaslik uchun to'xtatamiz:
            if (move.sqrMagnitude > 0.001f)
            {
                Vector3 slideTest = pos + move.normalized * (walkSpeed * Time.deltaTime * 2.5f);
                if (ShipwreckIntroManager.SampleIslandElevation(slideTest.x, slideTest.z) <= -0.55f)
                {
                    move = Vector3.zero;
                }
            }

            if (oceanBarrierNotifyCooldown <= 0f)
            {
                oceanBarrierNotifyCooldown = 4.0f;
                ShowNotification(Loc.T(
                "<color=#4DEEEA>🌊 To'lqinlar juda kuchli! Qirg'oqdan dengizga o'tib bo'lmaydi.</color>",
                "<color=#4DEEEA>🌊 The waves are too strong! You cannot wade out past the surf.</color>",
                "<color=#4DEEEA>🌊 Волны слишком сильные! Зайти дальше в море нельзя.</color>"
            ), 2.5f);
            }
        }
    }

    /// <summary>
    /// Harakatdan so'ng personajning chuqur suvga tushib ketmasligini kafolatlovchi ehtiyot himoyasi:
    /// </summary>
    private void ClampPositionToDryBeach()
    {
        if (IsSafeFromOceanClamp()) return;
        if (IsInShipwreckZone(transform.position)) return;
        if (IslandHotAirBalloon.IsNearBalloon(transform.position, 28.0f)) return;
        if (IslandRiverSystem.Instance != null && IslandRiverSystem.Instance.IsNearRiver(transform.position, 12.0f)) return;

        Vector3 pos = transform.position;
        float groundY = ShipwreckIntroManager.SampleIslandElevation(pos.x, pos.z);

        if (groundY < -1.60f && pos.y < -1.20f)
        {
            Vector3 inland = GetInlandDirection(pos);
            if (ShipwreckIntroManager.SampleIslandElevation(pos.x + inland.x * 6f, pos.z + inland.z * 6f) > groundY &&
                controller != null && controller.enabled && controller.gameObject.activeInHierarchy)
            {
                velocity.x = 0f;
                velocity.z = 0f;
                controller.Move(inland * 3.0f * Time.deltaTime);
            }
        }
    }

    /// <summary>
    /// Relyef balandligi bo'yicha orol ichkarisi (eng baland quruqlik) yo'nalishini ishonchli aniqlash:
    /// </summary>
    public static Vector3 GetInlandDirection(Vector3 pos)
    {
        float curElev = ShipwreckIntroManager.SampleIslandElevation(pos.x, pos.z);
        float bestElev = curElev + 0.05f;
        Vector3 bestDir = Vector3.zero;

        for (int rIdx = 0; rIdx < 2; rIdx++)
        {
            float rad = (rIdx == 0) ? 10.0f : 24.0f;
            for (int i = 0; i < 8; i++)
            {
                float ang = i * (Mathf.PI * 0.25f);
                Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                float elev = ShipwreckIntroManager.SampleIslandElevation(pos.x + dir.x * rad, pos.z + dir.z * rad);
                if (elev > bestElev)
                {
                    bestElev = elev;
                    bestDir = dir;
                }
            }
        }

        if (bestDir.sqrMagnitude > 0.01f)
        {
            return bestDir.normalized;
        }

        Terrain t = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (t != null && t.terrainData != null)
        {
            Vector3 center = t.transform.position + new Vector3(t.terrainData.size.x * 0.5f, 0f, t.terrainData.size.z * 0.5f);
            Vector3 toCenter = new Vector3(center.x - pos.x, 0f, center.z - pos.z);
            if (toCenter.sqrMagnitude > 0.01f) return toCenter.normalized;
        }

        return Vector3.back;
    }

    void HandleBuildInput()
    {
        // [T] tugmasini bosib, barcha resurslar bo'lsa to'g'ridan-to'g'ri gulxan qo'yish:
        bool tPressed = false;

#if ENABLE_INPUT_SYSTEM
        if (UnityEngine.InputSystem.Keyboard.current != null)
        {
            if (UnityEngine.InputSystem.Keyboard.current.tKey.wasPressedThisFrame) tPressed = true;
        }
#endif
        if (Input.GetKeyDown(KeyCode.T)) tPressed = true;

        if (tPressed && !IslandDreamArenaSystem.IsDreamActive)
        {
            TryBuildCampfire();
        }
    }

    void TryBuildCampfire()
    {
        if (isStrikingFlint) return;

        // 1. Tosh va o'tin bo'lsa, gulxan qurib toshlarni chaqib olov yoqish mumkin (yoki mash'ala/chaqmoqtosh bilan):
        int woodCost = 4;
        int stoneCost = 3;
        bool hasFireSource = isHoldingTorch || hasFlint || stoneCount >= stoneCost;
        if (!hasFireSource)
        {
            ShowNotification(Loc.T(
                $"<color=red>⚠️ Gulxan yoqish uchun kamida {stoneCost} ta Tosh va {woodCost} ta Yog'och (yoki Chaqmoqtosh) kerak!</color>",
                $"<color=red>⚠️ Need at least {stoneCost} Stones & {woodCost} Wood (or Flint) to start a campfire!</color>",
                $"<color=red>⚠️ Для костра нужно минимум {stoneCost} Камня и {woodCost} Дерева (или Кремень)!</color>"
            ), 3.5f);
            return;
        }

        // 2. Resurslarni tekshirish:
        if (woodCount < woodCost || stoneCount < stoneCost)
        {
            ShowNotification(Loc.T(
                $"<color=red>⚠️ Gulxan uchun: 4 ta Yog'och ({woodCount}/4) va 3 ta Tosh ({stoneCount}/3) kerak!</color>",
                $"<color=red>⚠️ Campfire requires: 4 Wood ({woodCount}/4) and 3 Stones ({stoneCount}/3)!</color>",
                $"<color=red>⚠️ Для костра нужно: 4 Дерева ({woodCount}/4) и 3 Камня ({stoneCount}/3)!</color>"
            ), 3.2f);
            return;
        }

        // 3. Yaqin atrofda boshqa gulxan borligini tekshirish:
        Campfire[] existingFires = FindObjectsByType<Campfire>();
        foreach (var ef in existingFires)
        {
            if (ef != null && Vector3.Distance(transform.position, ef.transform.position) < 7.0f)
            {
                ShowNotification(Loc.T(
                "<color=red>⚠️ Bu yerda allaqachon gulxan bor! Boshqa joyga quring.</color>",
                "<color=red>⚠️ There is already a campfire here! Build somewhere else.</color>",
                "<color=red>⚠️ Здесь уже есть костёр! Постройте в другом месте.</color>"
            ), 3.0f);
                return;
            }
        }

        woodCount -= woodCost;
        stoneCount -= stoneCost;

        Vector3 spawnPos = transform.position + transform.forward * 2.2f;
        float groundY = transform.position.y;
        Terrain activeT = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (activeT != null && activeT.terrainData != null)
        {
            groundY = activeT.SampleHeight(spawnPos) + activeT.transform.position.y;
        }
        if (Physics.Raycast(new Vector3(spawnPos.x, transform.position.y + 1.5f, spawnPos.z), Vector3.down, out RaycastHit groundHit, 8.0f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (groundHit.collider.GetComponentInParent<FirstPersonPlayerController>() == null)
            {
                groundY = Mathf.Max(groundY, groundHit.point.y);
            }
        }
        spawnPos.y = groundY + 0.02f;

        GameObject campfireObj = new GameObject("Orol_Gulxani");
        campfireObj.transform.position = spawnPos;
        campfireObj.transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        Campfire cf = campfireObj.AddComponent<Campfire>();

        SurvivalAxe.SpawnWoodChips(spawnPos + Vector3.up * 0.3f, Vector3.up);
        PlayPickupSound();

        if (!isHoldingTorch)
        {
            StartCoroutine(DelayedCampfireFlintIgniteRoutine(cf));
        }
        else
        {
            ShowNotification(Loc.T(
                "<color=#FFD700>🔥 Gulxan qo'lingizdagi mash'ala alangasi bilan yoqildi!</color>",
                "<color=#FFD700>🔥 Campfire lit directly with your burning torch!</color>",
                "<color=#FFD700>🔥 Костёр зажжён пламенем вашего факела!</color>"
            ), 4.0f);
        }
    }

    private IEnumerator DelayedCampfireFlintIgniteRoutine(Campfire cf)
    {
        yield return null; // Campfire.Start() tugashini 1 kadr kutib, avval olobsiz holatga o'tkazamiz:
        if (cf != null)
        {
            cf.isLit = false;
            cf.ExtinguishFire(true);
            cf.remainingFuel = 85f;
        }
        yield return StartCoroutine(FlintStrikeIgniteRoutine(false, cf));
    }

    void TryBuildShelter()
    {
        int cost = 6;
        if (woodCount < cost)
        {
            ShowNotification(Loc.T(
                $"<color=red>[!] Boshpana uchun {cost} ta Yog'och kerak! (Sizda: {woodCount} ta)</color>",
                $"<color=red>[!] Shelter requires {cost} Wood! (You have: {woodCount})</color>",
                $"<color=red>[!] Для укрытия нужно {cost} Дерева! (У вас: {woodCount})</color>"
            ), 2.8f);
            return;
        }

        woodCount -= cost;

        Vector3 spawnPos = transform.position + transform.forward * 3.4f;
        spawnPos.y = 0f;

        GameObject shelterObj = new GameObject("Orol_Boshpanasi");
        shelterObj.transform.position = spawnPos;
        shelterObj.transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        shelterObj.AddComponent<IslandShelter>();

        SurvivalAxe.SpawnWoodChips(spawnPos + Vector3.up * 0.5f, Vector3.up);
        PlayPickupSound();
        ShowNotification(Loc.T(
            "<color=#7CFC00>🏕️ Boshpana qurildi! Ichiga kirib [E] bilan dam oling.</color>",
            "<color=#7CFC00>🏕️ Shelter built! Go inside and press [E] to rest.</color>",
            "<color=#7CFC00>🏕️ Укрытие построено! Зайдите внутрь и нажмите [E] для отдыха.</color>"
        ), 3.8f);
    }

    /// <summary>
    /// [H] Tugmasi — Quruq yog'och mash'alani qo'lga olish, Chaqmoqtosh bilan chaqib olov yoqish yoki chetga olish:
    /// </summary>
    void HandleTorchInput()
    {
        bool hPressed = false;
#if ENABLE_INPUT_SYSTEM
        if (UnityEngine.InputSystem.Keyboard.current != null)
        {
            if (UnityEngine.InputSystem.Keyboard.current.hKey.wasPressedThisFrame) hPressed = true;
        }
#endif
        if (Input.GetKeyDown(KeyCode.H)) hPressed = true;

        if (hPressed && !IslandDreamArenaSystem.IsDreamActive && !isStrikingFlint)
        {
            ToggleTorch();
        }
    }

    public void ToggleTorch()
    {
        if (isStrikingFlint) return;

        // 1. Agar o'yinchida hali mash'ala yog'ochi bo'lmasa:
        if (!hasTorch)
        {
            if (woodCount >= 1)
            {
                woodCount--;
                hasTorch = true;
                isTorchLit = false;
                torchBurnRemaining = torchMaxBurnSeconds;
                SelectHotbarItemType(HotbarItemType.Torch);

                if (CanStrikeFireWithFlint())
                {
                    TryIgniteHeldTorchWithFlint();
                }
                else
                {
                    ShowNotification(Loc.T(
                        "<color=#FFE082>🪵 Quruq yog'och mash'ala tayyorlandi! Endi sohildan <b>Chaqmoqtosh</b> (yoki 2 ta Tosh) topib [LMB / H] bilan chaqib yoqing!</color>",
                        "<color=#FFE082>🪵 Dry wooden stick readied! Now find <b>Flint</b> (or 2 Stones) on the shore and press [LMB / H] to spark fire!</color>",
                        "<color=#FFE082>🪵 Сухая палка готова! Найдите на берегу <b>Кремень</b> (или 2 Камня) и нажмите [ЛКМ / H], чтобы высечь огонь!</color>"
                    ), 4.5f);
                }
            }
            else
            {
                ShowNotification(Loc.T(
                    "<color=red>⚠️ Qo'lingizda mash'ala uchun yog'och yo'q! Sohildagi quruq shox va taxtalarni [E] bilan yig'ing.</color>",
                    "<color=red>⚠️ You have no wood for a torch! Gather dry driftwood branches on the shore [E].</color>",
                    "<color=red>⚠️ Нет дерева для факела! Соберите сухие ветки у берега [E].</color>"
                ), 3.5f);
            }
            return;
        }

        // 2. Agar hozir qo'lda mash'ala slotidan boshqa buyum turgan bo'lsa -> mash'alani qo'lga olamiz:
        if (GetCurrentHotbarItemType() != HotbarItemType.Torch)
        {
            SelectHotbarItemType(HotbarItemType.Torch);
            if (!isTorchLit && CanStrikeFireWithFlint())
            {
                TryIgniteHeldTorchWithFlint();
            }
            else if (!isTorchLit)
            {
                ShowNotification(Loc.T(
                    "<color=#FFE082>🪵 Qo'lingizdagi yog'och o'chiq! Chaqmoqtosh (yoki 2 ta Tosh) topib [LMB / H] bilan olov chaqing.</color>",
                    "<color=#FFE082>🪵 Your wooden stick is unlit! Find Flint (or 2 Stones) and press [LMB / H] to strike fire.</color>",
                    "<color=#FFE082>🪵 Деревянный факел не горит! Найдите Кремень (или 2 Камня) и нажмите [ЛКМ / H].</color>"
                ), 3.5f);
            }
            return;
        }

        // 3. Qo'lda allaqachon mash'ala turibdi: o'chiq bo'lsa chaqmoqtosh bilan yoqamiz, yoniq bo'lsa chetga olamiz:
        if (!isTorchLit)
        {
            TryIgniteHeldTorchWithFlint();
        }
        else
        {
            SelectHotbarItemType(HotbarItemType.EmptyHand);
            ShowNotification(Loc.T(
                "<color=yellow>🔦 Mash'ala sumkaga solindi [H].</color>",
                "<color=yellow>🔦 Torch stowed away [H].</color>",
                "<color=yellow>🔦 Факел убран [H].</color>"
            ), 2.0f);
        }
    }

    // =========================================================================
    // MASH'ALA VAQT BO'YICHA O'CHISHI VA CHAQMOQTOSH CHAQIB OLOV YOQISH ANIMATSIYASI
    // (Flint & Stone Spark Fire Ignition Animation — FirstPersonPlayerController)
    // =========================================================================

    public bool CanStrikeFireWithFlint()
    {
        return hasFlint || stoneCount >= 2;
    }

    private void UpdateHeldTorchBurnTimer()
    {
        if (!hasTorch || !isTorchLit) return;
        if (IslandDreamArenaSystem.IsDreamActive || isIntroCutsceneActive) return;

        // Suv ostiga sho'ng'iganda olov darhol vishillab o'chadi!
        if (isHeadUnderwater)
        {
            ExtinguishHeldTorch(true);
            return;
        }

        // Qo'lda tutib turilganda olov o'tinni yoqib tugatadi (ochiq yomg'irda tezroq o'chadi):
        if (GetCurrentHotbarItemType() == HotbarItemType.Torch)
        {
            float rainRate = 1.0f;
            if (IslandWeatherSystem.Instance != null && IslandWeatherSystem.Instance.RainIntensity > 0.18f && !IslandWeatherSystem.Instance.IsPlayerSheltered)
            {
                rainRate = 1.0f + IslandWeatherSystem.Instance.RainIntensity * 1.15f;
            }

            torchBurnRemaining -= Time.deltaTime * rainRate;
            if (torchFlickerComp != null)
            {
                torchFlickerComp.fuelRatio = Mathf.Clamp01(torchBurnRemaining / Mathf.Max(1f, torchMaxBurnSeconds));
            }

            if (torchBurnRemaining <= 0f)
            {
                ExtinguishHeldTorch(false);
            }
        }
    }

    public void ExtinguishHeldTorch(bool fromWater = false)
    {
        isTorchLit = false;
        if (!fromWater) torchBurnRemaining = 0f;
        SyncTorchVisualFlameState();
        ApplyActiveHotbarSlot();

        EnsureFlintAudioClips();
        if (audioSource != null && s_torchHissOutClip != null)
        {
            audioSource.pitch = 1.0f;
            audioSource.PlayOneShot(s_torchHissOutClip, 0.78f * IslandDemoMenuManager.SfxVolume);
        }

        if (torchFlickerComp != null && torchFlickerComp.outSmokePS != null)
        {
            torchFlickerComp.outSmokePS.Clear();
            torchFlickerComp.outSmokePS.Play();
        }

        if (fromWater)
        {
            ShowNotification(Loc.T(
                "<color=#80D8FF>💦 Suvda mash'ala olovi o'chib qoldi! Quruqlikka chiqib [LMB / H] bilan Chaqmoqtosh chaqing!</color>",
                "<color=#80D8FF>💦 Water extinguished your torch! Get ashore and press [LMB / H] to strike Flint!</color>",
                "<color=#80D8FF>💦 Вода потушила факел! Выйдите на берег и нажмите [ЛКМ / H], чтобы высечь огонь!</color>"
            ), 4.0f);
        }
        else
        {
            ShowNotification(Loc.T(
                "<color=#FF8A50>💨 <b>Qo'lingizdagi yog'och mash'ala yonib o'chdi!</b></color>\n<color=#FFE082>🪨 [Chap tugma / LMB] yoki [H] bosib Chaqmoqtosh bilan qayta chaqib olov yoqing!</color>",
                "<color=#FF8A50>💨 <b>Your wooden torch burned out!</b></color>\n<color=#FFE082>🪨 Press [Left Click / LMB] or [H] to strike Flint and relight the flame!</color>",
                "<color=#FF8A50>💨 <b>Деревянный факел догорел и потух!</b></color>\n<color=#FFE082>🪨 Нажмите [ЛКМ] или [H], чтобы высечь искру Кремнем и зажечь снова!</color>"
            ), 4.8f);
        }
    }

    public void SyncTorchVisualFlameState()
    {
        if (torchObj == null) return;
        if (torchFlickerComp == null) torchFlickerComp = torchObj.GetComponent<HandheldTorchFlicker>();
        if (torchFlickerComp == null) return;

        HotbarItemType curType = GetCurrentHotbarItemType();
        bool holdingPlaceableTorch = (curType == HotbarItemType.StandingTorch && IslandStandingTorchSystem.Instance != null && IslandStandingTorchSystem.Instance.torchInventoryCount > 0)
                                  || (curType == HotbarItemType.WallTorch && IslandStandingTorchSystem.Instance != null && IslandStandingTorchSystem.Instance.wallTorchInventoryCount > 0);
        bool litVisual = holdingPlaceableTorch || (hasTorch && isTorchLit);

        torchFlickerComp.fuelRatio = holdingPlaceableTorch
            ? 1.0f
            : Mathf.Clamp01(torchBurnRemaining / Mathf.Max(1f, torchMaxBurnSeconds));
        torchFlickerComp.SetLitState(litVisual);
    }

    public void TryIgniteHeldTorchWithFlint()
    {
        if (isStrikingFlint || !hasTorch || isTorchLit) return;

        if (isHeadUnderwater)
        {
            ShowNotification(Loc.T(
                "<color=red>⚠️ Suv ostida olov yoqib bo'lmaydi! Quruqlikka chiqing.</color>",
                "<color=red>⚠️ Cannot spark fire underwater! Reach dry land first.</color>",
                "<color=red>⚠️ Под водой нельзя развести огонь! Выйдите на сушу.</color>"
            ), 2.8f);
            return;
        }

        // Agar yonayotgan gulxan yonida bo'lsa — bevosita gulxandan tezkor yoqib olish ham mumkin:
        var fires = Campfire.AllCampfires;
        for (int i = 0; i < fires.Count; i++)
        {
            Campfire f = fires[i];
            if (f != null && f.isLit && Vector3.Distance(transform.position, f.transform.position) <= 3.2f)
            {
                if (torchBurnRemaining <= 1f)
                {
                    if (woodCount >= 1) { woodCount--; torchBurnRemaining = torchMaxBurnSeconds; }
                    else torchBurnRemaining = torchMaxBurnSeconds * 0.6f;
                }
                isTorchLit = true;
                SyncTorchVisualFlameState();
                ApplyActiveHotbarSlot();
                ShowNotification(Loc.T(
                    "<color=#FF9800>🔥 Yog'och mash'ala gulxan cho'g'idan yoqib olindi!</color>",
                    "<color=#FF9800>🔥 Wooden torch lit directly from the campfire embers!</color>",
                    "<color=#FF9800>🔥 Деревянный факел зажжён от углей костра!</color>"
                ), 3.0f);
                return;
            }
        }

        if (!CanStrikeFireWithFlint())
        {
            ShowNotification(Loc.T(
                "<color=red>⚠️ Olov chiqarish uchun <b>Chaqmoqtosh</b> (yoki kamida 2 ta Tosh) kerak! Sohildan [E] bilan toping.</color>",
                "<color=red>⚠️ You need <b>Flint</b> (or at least 2 Stones) to strike sparks! Search the shore [E].</color>",
                "<color=red>⚠️ Чтобы высечь искру, нужен <b>Кремень</b> (или 2 Камня)! Поищите на берегу [E].</color>"
            ), 3.8f);
            return;
        }

        StartCoroutine(FlintStrikeIgniteRoutine(true, null));
    }

    /// <summary>
    /// 1-SHAXS CHAQMOQTOSH CHAQIB UCHQUN VA OLOV PAYDO QILISH ANIMATSIYASI:
    /// - Ikki tosh (Chaqmoqtosh + Chaqish toshi) yog'och uchiga yaqinlashib 3 marta zarb bilan ishqalanadi.
    /// - Har zarbada haqiqiy tosh chaqilishi ovozi, uchqunlar favvorasi va qizil cho'g' chaqnashi ko'rinadi.
    /// - Agar Inspector'da flintCustomAnimator biriktirilgan bo'lsa, uni ham avtomatik ishga tushiradi!
    /// </summary>
    private IEnumerator FlintStrikeIgniteRoutine(bool igniteHeldTorch, Campfire targetCampfire)
    {
        isStrikingFlint = true;
        EnsureFlintStrikeRig();
        EnsureFlintAudioClips();

        if (igniteHeldTorch)
        {
            if (torchObj == null) BuildVisualTorch();
            if (torchObj != null) torchObj.SetActive(true);
            isTorchLit = false;
            SyncTorchVisualFlameState();
        }

        // Ixtiyoriy tashqi Animator trigger (agar foydalanuvchi Inspector orqali o'z animatsiyasini ulasa):
        if (flintCustomAnimator != null && !string.IsNullOrEmpty(flintStrikeTriggerName))
        {
            flintCustomAnimator.SetTrigger(flintStrikeTriggerName);
        }

        if (flintRigRoot != null) flintRigRoot.SetActive(true);

        Vector3 startTorchPos = (torchObj != null) ? torchObj.transform.localPosition : baseTorchLocalPos;
        Quaternion startTorchRot = (torchObj != null) ? torchObj.transform.localRotation : Quaternion.Euler(14f, -10f, 8f);

        // Mash'alani yoki chaqmoqtoshlarni ko'z o'ngiga (ekran markaziga yaqin) olib kelish:
        Vector3 centerTorchPos = igniteHeldTorch ? new Vector3(0.11f, -0.25f, 0.48f) : startTorchPos;
        Quaternion centerTorchRot = Quaternion.Euler(28f, -26f, 20f);

        Vector3 leftStoneHoldPos = igniteHeldTorch
            ? new Vector3(-0.04f, -0.02f, 0.44f)
            : new Vector3(-0.05f, -0.10f, 0.44f);
        Vector3 sparkLocalPos = leftStoneHoldPos + new Vector3(0.035f, -0.01f, 0.01f);
        if (flintSparkPS != null) flintSparkPS.transform.localPosition = sparkLocalPos;
        if (flintSparkFlashLight != null)
        {
            flintSparkFlashLight.transform.localPosition = sparkLocalPos;
            flintSparkFlashLight.enabled = false;
        }

        // 0-BOSQICH: Toshlarni ko'tarib tayyorlash (0.16s):
        float t = 0f;
        while (t < 0.16f)
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / 0.16f);
            if (igniteHeldTorch && torchObj != null)
            {
                torchObj.transform.localPosition = Vector3.Lerp(startTorchPos, centerTorchPos, k);
                torchObj.transform.localRotation = Quaternion.Slerp(startTorchRot, centerTorchRot, k);
            }
            if (flintLeftStoneTr != null)
            {
                flintLeftStoneTr.localPosition = Vector3.Lerp(leftStoneHoldPos + new Vector3(-0.18f, -0.22f, -0.05f), leftStoneHoldPos, k);
                flintLeftStoneTr.localRotation = Quaternion.Euler(18f, 34f, -14f);
            }
            if (flintStrikerStoneTr != null)
            {
                flintStrikerStoneTr.localPosition = Vector3.Lerp(leftStoneHoldPos + new Vector3(0.22f, -0.18f, -0.04f), leftStoneHoldPos + new Vector3(0.09f, 0.10f, -0.02f), k);
                flintStrikerStoneTr.localRotation = Quaternion.Euler(-22f, -30f, 24f);
            }
            yield return null;
        }

        // 3 MARTA CHAQMOQTOSH CHAQISH ZARBI (1-zarb: uchqun, 2-zarb: cho'g', 3-zarb: ALANGA!):
        for (int strike = 0; strike < 3; strike++)
        {
            Vector3 windUpPos = leftStoneHoldPos + new Vector3(0.095f, 0.115f + strike * 0.015f, -0.025f);
            Vector3 impactPos = leftStoneHoldPos + new Vector3(0.028f, 0.005f, 0.005f);
            Vector3 followPos = leftStoneHoldPos + new Vector3(-0.015f, -0.085f, 0.035f);

            // Zarbga ko'tarish:
            float upDur = (strike == 0) ? 0.10f : 0.12f;
            t = 0f;
            while (t < upDur)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, t / upDur);
                if (flintStrikerStoneTr != null)
                {
                    flintStrikerStoneTr.localPosition = Vector3.Lerp(flintStrikerStoneTr.localPosition, windUpPos, k);
                    flintStrikerStoneTr.localRotation = Quaternion.Euler(-34f, -28f, 32f);
                }
                yield return null;
            }

            // Keskin pastga ishqalab urish (CHINK!):
            float downDur = 0.065f;
            bool sparked = false;
            t = 0f;
            while (t < downDur)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / downDur);
                if (flintStrikerStoneTr != null)
                {
                    Vector3 cur = (k < 0.55f)
                        ? Vector3.Lerp(windUpPos, impactPos, k / 0.55f)
                        : Vector3.Lerp(impactPos, followPos, (k - 0.55f) / 0.45f);
                    flintStrikerStoneTr.localPosition = cur;
                    flintStrikerStoneTr.localRotation = Quaternion.Euler(Mathf.Lerp(-34f, 26f, k), -24f, Mathf.Lerp(32f, -12f, k));
                }

                if (!sparked && k >= 0.50f)
                {
                    sparked = true;
                    PlayFlintStrikeSound(strike);
                    if (flintSparkPS != null)
                    {
                        flintSparkPS.Emit(18 + strike * 14);
                    }
                    if (flintSparkFlashLight != null)
                    {
                        flintSparkFlashLight.enabled = true;
                        flintSparkFlashLight.intensity = 4.2f + strike * 1.8f;
                    }
                    if (igniteHeldTorch && torchFlickerComp != null && torchFlickerComp.emberMaterial != null)
                    {
                        float glow = (strike == 0) ? 0.65f : ((strike == 1) ? 1.55f : 2.6f);
                        torchFlickerComp.emberMaterial.SetColor("_EmissionColor", new Color(1.0f, 0.36f, 0.04f) * glow);
                    }
                    if (igniteHeldTorch && strike == 1 && torchFlickerComp != null && torchFlickerComp.outSmokePS != null)
                    {
                        torchFlickerComp.outSmokePS.Emit(6);
                    }
                }
                yield return null;
            }

            // Qisqa uchqun yorug'ligini so'ndirish va tebranish:
            float settleDur = (strike < 2) ? 0.11f : 0.08f;
            t = 0f;
            while (t < settleDur)
            {
                t += Time.deltaTime;
                if (flintSparkFlashLight != null)
                {
                    flintSparkFlashLight.intensity = Mathf.Lerp(flintSparkFlashLight.intensity, 0f, Time.deltaTime * 28f);
                }
                if (flintLeftStoneTr != null)
                {
                    float recoil = Mathf.Sin((1f - t / settleDur) * Mathf.PI) * 0.012f;
                    flintLeftStoneTr.localPosition = leftStoneHoldPos + new Vector3(-recoil, -recoil * 0.6f, 0f);
                }
                yield return null;
            }
            if (flintSparkFlashLight != null) flintSparkFlashLight.enabled = false;
        }

        // 3-ZARB YAKUNI — OLOV GURILLAB YONADI!
        if (igniteHeldTorch)
        {
            bool usedWood = false;
            if (torchBurnRemaining <= 1.0f)
            {
                if (woodCount >= 1)
                {
                    woodCount--;
                    torchBurnRemaining = torchMaxBurnSeconds;
                    usedWood = true;
                }
                else
                {
                    torchBurnRemaining = Mathf.Max(35f, torchMaxBurnSeconds * 0.45f);
                }
            }

            isTorchLit = true;
            SyncTorchVisualFlameState();
            ApplyActiveHotbarSlot();

            string fireStarterLabel = hasFlint
                ? Loc.T("Chaqmoqtosh", "Flint", "Кремнем")
                : Loc.T("ikki toshni chaqish", "striking two stones", "ударом двух камней");
            if (usedWood)
            {
                ShowNotification(Loc.T(
                    $"<color=#FF9800>🔥 <b>Olov {fireStarterLabel} bilan yoqildi!</b> (-1 Yog'och, yonish vaqti: {Mathf.RoundToInt(torchBurnRemaining)}s)</color>",
                    $"<color=#FF9800>🔥 <b>Torch lit with {fireStarterLabel}!</b> (-1 Wood, burn time: {Mathf.RoundToInt(torchBurnRemaining)}s)</color>",
                    $"<color=#FF9800>🔥 <b>Факел зажжён {fireStarterLabel}!</b> (-1 Дерево, горение: {Mathf.RoundToInt(torchBurnRemaining)}с)</color>"
                ), 3.8f);
            }
            else
            {
                ShowNotification(Loc.T(
                    $"<color=#FF9800>🔥 <b>Mash'ala {fireStarterLabel} bilan chaqib yoqildi!</b> ({Mathf.CeilToInt(torchBurnRemaining)}s olov zahirasi)</color>",
                    $"<color=#FF9800>🔥 <b>Torch sparked to life with {fireStarterLabel}!</b> ({Mathf.CeilToInt(torchBurnRemaining)}s burn time)</color>",
                    $"<color=#FF9800>🔥 <b>Факел высечен и зажжён {fireStarterLabel}!</b> (Горение: {Mathf.CeilToInt(torchBurnRemaining)}с)</color>"
                ), 3.6f);
            }
        }
        else if (targetCampfire != null)
        {
            targetCampfire.ReigniteFire();
            ShowNotification(Loc.T(
                "<color=#FFD700>🔥 Chaqmoqtosh uchqunlari o'tinlarga tushib, gulxan gurillab yondi!</color>",
                "<color=#FFD700>🔥 Flint sparks caught the dry tinder — the campfire roars to life!</color>",
                "<color=#FFD700>🔥 Искры кремня зажгли хворост — костёр ярко вспыхнул!</color>"
            ), 4.0f);
        }

        // Toshlarni silliq pastga tushirish va mash'alani o'ng qo'l holatiga qaytarish (0.20s):
        Vector3 curTorchPos = (torchObj != null) ? torchObj.transform.localPosition : baseTorchLocalPos;
        Quaternion curTorchRot = (torchObj != null) ? torchObj.transform.localRotation : Quaternion.Euler(14f, -10f, 8f);
        Quaternion restTorchRot = Quaternion.Euler(14f, -10f, 8f);

        t = 0f;
        while (t < 0.20f)
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / 0.20f);
            if (igniteHeldTorch && torchObj != null)
            {
                torchObj.transform.localPosition = Vector3.Lerp(curTorchPos, baseTorchLocalPos, k);
                torchObj.transform.localRotation = Quaternion.Slerp(curTorchRot, restTorchRot, k);
            }
            if (flintLeftStoneTr != null)
            {
                flintLeftStoneTr.localPosition = Vector3.Lerp(leftStoneHoldPos, leftStoneHoldPos + new Vector3(-0.20f, -0.26f, -0.06f), k);
            }
            if (flintStrikerStoneTr != null)
            {
                flintStrikerStoneTr.localPosition = Vector3.Lerp(leftStoneHoldPos, leftStoneHoldPos + new Vector3(0.20f, -0.26f, -0.06f), k);
            }
            yield return null;
        }

        if (flintRigRoot != null) flintRigRoot.SetActive(false);
        isStrikingFlint = false;
    }

    private void PlayFlintStrikeSound(int strikeIndex)
    {
        if (audioSource == null) return;
        EnsureFlintAudioClips();
        AudioClip clip = customFlintStrikeSfx != null
            ? customFlintStrikeSfx
            : (s_flintStrikeClips != null && s_flintStrikeClips.Length > 0
                ? s_flintStrikeClips[strikeIndex % s_flintStrikeClips.Length]
                : null);
        if (clip != null)
        {
            audioSource.pitch = 0.96f + strikeIndex * 0.06f;
            audioSource.PlayOneShot(clip, 0.88f * IslandDemoMenuManager.SfxVolume);
        }
    }

    private void EnsureFlintStrikeRig()
    {
        if (flintRigRoot != null || cameraTransform == null) return;

        flintRigRoot = new GameObject("FirstPerson_FlintStrike_Rig");
        flintRigRoot.transform.SetParent(cameraTransform, false);
        flintRigRoot.transform.localPosition = Vector3.zero;
        flintRigRoot.transform.localRotation = Quaternion.identity;

        Shader urpLit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");
        Shader softPart = IslandAssetRegistry.FindShader("Custom/SoftParticleURP", "Universal Render Pipeline/Particles/Unlit", "Particles/Standard Unlit");
        Texture2D rockTex = IslandAssetRegistry.Load<Texture2D>("Assets/Medieval_house_lite/Textures/rock2/rock2_BaseColor.png");
        Texture2D rockNorm = IslandAssetRegistry.Load<Texture2D>("Assets/Medieval_house_lite/Textures/rock2/rock2_Normal.png");

        Material flintDarkMat = new Material(urpLit) { name = "FP_Flint_Obsidian_Mat" };
        flintDarkMat.color = new Color(0.22f, 0.24f, 0.28f);
        if (flintDarkMat.HasProperty("_BaseColor")) flintDarkMat.SetColor("_BaseColor", flintDarkMat.color);
        if (rockTex != null)
        {
            flintDarkMat.mainTexture = rockTex;
            if (flintDarkMat.HasProperty("_BaseMap")) flintDarkMat.SetTexture("_BaseMap", rockTex);
        }
        if (rockNorm != null && flintDarkMat.HasProperty("_BumpMap"))
        {
            flintDarkMat.SetTexture("_BumpMap", rockNorm);
            flintDarkMat.EnableKeyword("_NORMALMAP");
        }
        if (flintDarkMat.HasProperty("_Metallic")) flintDarkMat.SetFloat("_Metallic", 0.72f);
        if (flintDarkMat.HasProperty("_Smoothness")) flintDarkMat.SetFloat("_Smoothness", 0.58f);

        Material strikerIronRockMat = new Material(flintDarkMat) { name = "FP_Striker_Pyrite_Mat" };
        strikerIronRockMat.color = new Color(0.42f, 0.39f, 0.35f);
        if (strikerIronRockMat.HasProperty("_BaseColor")) strikerIronRockMat.SetColor("_BaseColor", strikerIronRockMat.color);

        // Chap qo'ldagi qirrali qora Chaqmoqtosh:
        GameObject leftRoot = new GameObject("Left_Flint_Stone");
        leftRoot.transform.SetParent(flintRigRoot.transform, false);
        flintLeftStoneTr = leftRoot.transform;

        GameObject fCore = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        fCore.transform.SetParent(leftRoot.transform, false);
        fCore.transform.localScale = new Vector3(0.068f, 0.040f, 0.086f);
        fCore.GetComponent<Renderer>().sharedMaterial = flintDarkMat;
        fCore.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Destroy(fCore.GetComponent<Collider>());

        GameObject fEdge = GameObject.CreatePrimitive(PrimitiveType.Cube);
        fEdge.transform.SetParent(leftRoot.transform, false);
        fEdge.transform.localPosition = new Vector3(0.018f, 0.004f, 0.006f);
        fEdge.transform.localRotation = Quaternion.Euler(12f, 38f, 22f);
        fEdge.transform.localScale = new Vector3(0.052f, 0.024f, 0.064f);
        fEdge.GetComponent<Renderer>().sharedMaterial = flintDarkMat;
        fEdge.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Destroy(fEdge.GetComponent<Collider>());

        // O'ng qo'ldagi chaqish toshi (Striker Stone):
        GameObject rightRoot = new GameObject("Right_Striker_Stone");
        rightRoot.transform.SetParent(flintRigRoot.transform, false);
        flintStrikerStoneTr = rightRoot.transform;

        GameObject sCore = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sCore.transform.SetParent(rightRoot.transform, false);
        sCore.transform.localScale = new Vector3(0.062f, 0.048f, 0.078f);
        sCore.GetComponent<Renderer>().sharedMaterial = strikerIronRockMat;
        sCore.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Destroy(sCore.GetComponent<Collider>());

        // Yorqin oltin-olovrang uchqunlar tizimi (Sparks ParticleSystem):
        GameObject spGo = new GameObject("Flint_Sparks_VFX");
        spGo.transform.SetParent(flintRigRoot.transform, false);
        flintSparkPS = spGo.AddComponent<ParticleSystem>();
        var main = flintSparkPS.main;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.48f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.032f);
        main.gravityModifier = 1.9f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1.0f, 0.94f, 0.58f, 1f), new Color(1.0f, 0.52f, 0.12f, 1f));
        main.maxParticles = 120;

        var emit = flintSparkPS.emission;
        emit.enabled = false;

        var shape = flintSparkPS.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 38f;
        shape.radius = 0.015f;
        spGo.transform.localRotation = Quaternion.Euler(55f, 15f, 0f);

        Texture2D sparkTex = IslandAssetRegistry.Load<Texture2D>("Assets/Textures/Fire/Spark_Particle.png");
        Material sparkMat = new Material(softPart != null ? softPart : urpLit) { name = "FP_FlintSpark_Mat" };
        sparkMat.color = new Color(1.0f, 0.82f, 0.32f, 1f);
        if (sparkMat.HasProperty("_BaseColor")) sparkMat.SetColor("_BaseColor", sparkMat.color);
        if (sparkTex != null)
        {
            sparkMat.mainTexture = sparkTex;
            if (sparkMat.HasProperty("_BaseMap")) sparkMat.SetTexture("_BaseMap", sparkTex);
        }
        ParticleSystemRenderer psr = spGo.GetComponent<ParticleSystemRenderer>();
        psr.sharedMaterial = sparkMat;
        psr.renderMode = ParticleSystemRenderMode.Stretch;
        psr.velocityScale = 0.045f;
        psr.lengthScale = 1.8f;
        psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // Uchqun chaqnashi yorug'ligi (zulmatda toshlar va yog'ochni bir lahza yoritadi):
        GameObject flashObj = new GameObject("Flint_Spark_FlashLight");
        flashObj.transform.SetParent(flintRigRoot.transform, false);
        flintSparkFlashLight = flashObj.AddComponent<Light>();
        flintSparkFlashLight.type = LightType.Point;
        flintSparkFlashLight.color = new Color(1.0f, 0.68f, 0.24f);
        flintSparkFlashLight.range = 5.5f;
        flintSparkFlashLight.intensity = 5.0f;
        flintSparkFlashLight.shadows = LightShadows.None;
        flintSparkFlashLight.enabled = false;

        flintRigRoot.SetActive(false);
    }

    private static void EnsureFlintAudioClips()
    {
        if (s_flintStrikeClips != null && s_flintStrikeClips.Length == 3 && s_flintStrikeClips[0] != null) return;

        int sr = 44100;
        s_flintStrikeClips = new AudioClip[3];
        for (int c = 0; c < 3; c++)
        {
            int len = Mathf.RoundToInt(sr * (c == 2 ? 0.34f : 0.16f));
            float[] data = new float[len];
            uint rng = (uint)(918273 + c * 4411);
            float ringFreq1 = 3650f + c * 280f;
            float ringFreq2 = 6120f + c * 410f;

            for (int i = 0; i < len; i++)
            {
                float time = i / (float)sr;
                rng = rng * 1664525u + 1013904223u;
                float white = ((rng & 0xFFFF) / 32768f) - 1f;

                // O'tkir chaqmoqtosh "CHINK-KSHHH" uchqun zarbi:
                float clickEnv = Mathf.Exp(-time * 95f);
                float scrapeEnv = Mathf.Exp(-time * 28f) * Mathf.Clamp01(time * 220f);
                float metallicRing = (Mathf.Sin(time * ringFreq1 * Mathf.PI * 2f) * 0.55f +
                                      Mathf.Sin(time * ringFreq2 * Mathf.PI * 2f) * 0.35f) * clickEnv;
                float flintScrape = white * scrapeEnv * 0.62f;

                // 3-zarbda olov "VUUUSH" alanga olishi ham qo'shiladi:
                float flameWhoosh = 0f;
                if (c == 2 && time > 0.045f)
                {
                    float ft = time - 0.045f;
                    float wEnv = Mathf.Sin(Mathf.Clamp01(ft / 0.28f) * Mathf.PI);
                    flameWhoosh = (white * 0.32f + Mathf.Sin(ft * 210f * Mathf.PI * 2f) * 0.22f) * wEnv;
                }

                data[i] = Mathf.Clamp(metallicRing + flintScrape + flameWhoosh, -0.95f, 0.95f);
            }

            AudioClip clip = AudioClip.Create("Flint_Strike_Spark_" + c, len, 1, sr, false);
            clip.SetData(data, 0);
            s_flintStrikeClips[c] = clip;
        }

        // Mash'ala o'chgandagi qisqa cho'g' so'nish/tutun vishillashi:
        int hLen = Mathf.RoundToInt(sr * 0.32f);
        float[] hData = new float[hLen];
        uint hRng = 553199u;
        for (int i = 0; i < hLen; i++)
        {
            float time = i / (float)sr;
            hRng = hRng * 1664525u + 1013904223u;
            float w = ((hRng & 0xFFFF) / 32768f) - 1f;
            hData[i] = w * Mathf.Exp(-time * 11f) * 0.38f;
        }
        s_torchHissOutClip = AudioClip.Create("Torch_Extinguish_Hiss", hLen, 1, sr, false);
        s_torchHissOutClip.SetData(hData, 0);
    }

    void HandleFishInput()
    {
        // [F3] — Tutilgan baliqni iste'mol qilish (Gulxan yonida pishiriladi):
        if (Input.GetKeyDown(KeyCode.F3))
        {
            EatFish();
        }
    }

    public void CatchFish(string fishName)
    {
        fishCount++;
        PlayPickupSound();
        ApplyActiveHotbarSlot();
        string locFish = Loc.TranslateFishName(fishName);
        ShowNotification(Loc.T(
            $"<color=#00FFFF>🐟 <b>YANGI BALIQ TUTILDI ({locFish})!</b> [LMB] Hotbardan yeyish yoki Gulxan yonida [R] bilan qovurib [V] bilan yeng!</color>",
            $"<color=#00FFFF>🐟 <b>NEW FISH CAUGHT ({locFish})!</b> [LMB] Eat from hotbar, or cook at Campfire with [R] and eat with [V]!</color>",
            $"<color=#00FFFF>🐟 <b>ПОЙМАНА РЫБА ({locFish})!</b> [ЛКМ] Съесть из панели или пожарить у костра [R] и съесть [V]!</color>"
        ), 4.5f);
    }

    public void EatFish()
    {
        if (fishCount <= 0)
        {
            ShowNotification(Loc.T(
                "<color=yellow>⚠️ Sizda baliq yo'q! Dengizga suzib borib, [E] bilan baliq tuting.</color>",
                "<color=yellow>⚠️ You have no fish! Swim to the sea and catch one with [E].</color>",
                "<color=yellow>⚠️ У вас нет рыбы! Поплавайте в море и поймайте [E].</color>"
            ), 3.0f);
            return;
        }

        Campfire nearestFire = Object.FindAnyObjectByType<Campfire>();
        bool nearFire = (nearestFire != null && nearestFire.isLit && Vector3.Distance(transform.position, nearestFire.transform.position) <= nearestFire.warmthRadius + 1.2f);

        fishCount--;
        if (soundSystem != null)
        {
            soundSystem.PlayEatFish();
        }
        else if (audioSource != null)
        {
            AudioClip eatSfx = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_EatFish.ogg")
                            ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/LandSound.wav");
            if (eatSfx != null) audioSource.PlayOneShot(eatSfx, 1.0f * IslandDemoMenuManager.SfxVolume);
        }

        if (IslandSurvivalVitals.Instance != null)
        {
            IslandSurvivalVitals.Instance.hunger = Mathf.Min(100f, IslandSurvivalVitals.Instance.hunger + (nearFire ? 45f : 22f));
        }

        if (nearFire)
        {
            playerHealth = Mathf.Min(maxPlayerHealth, playerHealth + 50);
            ShowNotification(Loc.T(
                "<color=#7CFC00>🍲 <b>PISHIRILGAN BALIQ!</b> Gulxanda pishirib lazzat bilan yedingiz (+50 Jon tiklandi).</color>",
                "<color=#7CFC00>🍲 <b>COOKED FISH!</b> Enjoyed campfire-grilled fish (+50 Health restored).</color>",
                "<color=#7CFC00>🍲 <b>ЖАРЕНАЯ РЫБА!</b> Вкусно приготовлена на костре (+50 здоровья).</color>"
            ), 4.0f);
        }
        else
        {
            playerHealth = Mathf.Min(maxPlayerHealth, playerHealth + 20);
            ShowNotification(Loc.T(
                "<color=#00FFFF>🍣 <b>TIRIK / XOM BALIQ!</b> Baliqni xom yedingiz (+20 Jon tiklandi). Maslahat: Gulxan yonida pishirib yesangiz +50 beradi!</color>",
                "<color=#00FFFF>🍣 <b>RAW FISH!</b> Ate raw fish (+20 Health). Tip: Cook at a campfire for +50!</color>",
                "<color=#00FFFF>🍣 <b>СЫРАЯ РЫБА!</b> Съедена сырой (+20 здоровья). Совет: пожарьте на костре для +50!</color>"
            ), 4.0f);
        }
        ApplyActiveHotbarSlot();
    }

    void BuildVisualTorch()
    {
        if (cameraTransform == null) return;

        torchObj = new GameObject("Player_Handheld_Torch");
        torchObj.transform.SetParent(cameraTransform, false);
        // O'ng qo'l ko'rish maydonida tabiiy qiya burchakda:
        torchObj.transform.localPosition = baseTorchLocalPos;
        torchObj.transform.localRotation = Quaternion.Euler(14f, -10f, 8f);

        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");

        // 1. Haqiqiy po'stloqli yog'och dasta materiali:
        Texture2D barkTex = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1.png");
        Texture2D barkNorm = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1_Normal.png");
        Material woodMat = new Material(s);
        woodMat.color = new Color(0.58f, 0.40f, 0.24f);
        if (barkTex != null)
        {
            woodMat.mainTexture = barkTex;
            if (woodMat.HasProperty("_BaseMap")) woodMat.SetTexture("_BaseMap", barkTex);
        }
        if (barkNorm != null)
        {
            if (woodMat.HasProperty("_BumpMap")) woodMat.SetTexture("_BumpMap", barkNorm);
            if (woodMat.HasProperty("_BumpScale")) woodMat.SetFloat("_BumpScale", 0.75f);
            woodMat.EnableKeyword("_NORMALMAP");
        }
        woodMat.SetFloat("_Smoothness", 0.20f);

        // 2. Eskirgan charm tutqich materiali:
        Material leatherMat = new Material(s);
        leatherMat.color = new Color(0.22f, 0.13f, 0.08f);
        leatherMat.SetFloat("_Smoothness", 0.28f);

        // 3. Zarb qilingan temir qafas materiali:
        Material ironMat = new Material(s);
        ironMat.color = new Color(0.15f, 0.16f, 0.18f);
        ironMat.SetFloat("_Metallic", 0.85f);
        ironMat.SetFloat("_Smoothness", 0.44f);

        // 4. Qatron va moy shimdirilgan ko'mirlangan mato/bo'g'cha materiali:
        Texture2D charTex = IslandAssetRegistry.Load<Texture2D>("Assets/Medieval_house_lite/Textures/firewood/firewood_BaseColor.png");
        Texture2D charNorm = IslandAssetRegistry.Load<Texture2D>("Assets/Medieval_house_lite/Textures/firewood/firewood_Normal.png");
        Material clothPitchMat = new Material(s);
        clothPitchMat.color = new Color(0.24f, 0.16f, 0.11f);
        if (charTex != null)
        {
            clothPitchMat.mainTexture = charTex;
            if (clothPitchMat.HasProperty("_BaseMap")) clothPitchMat.SetTexture("_BaseMap", charTex);
        }
        if (charNorm != null)
        {
            if (clothPitchMat.HasProperty("_BumpMap")) clothPitchMat.SetTexture("_BumpMap", charNorm);
            if (clothPitchMat.HasProperty("_BumpScale")) clothPitchMat.SetFloat("_BumpScale", 0.8f);
            clothPitchMat.EnableKeyword("_NORMALMAP");
        }
        clothPitchMat.SetFloat("_Smoothness", 0.12f);

        // 5. Cho'g' yadrosi materiali (yondiruvchi emmissiv):
        Material emberMat = new Material(s);
        emberMat.color = new Color(1.0f, 0.42f, 0.08f);
        emberMat.EnableKeyword("_EMISSION");
        emberMat.SetColor("_EmissionColor", new Color(1.0f, 0.36f, 0.04f) * 2.4f);

        // Dastaning dumaloq pastki uchi (Pommel):
        GameObject pommel = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        pommel.name = "Torch_Pommel";
        pommel.transform.SetParent(torchObj.transform, false);
        pommel.transform.localPosition = new Vector3(0f, -0.24f, 0f);
        pommel.transform.localScale = new Vector3(0.044f, 0.036f, 0.044f);
        pommel.GetComponent<Renderer>().sharedMaterial = woodMat;
        Destroy(pommel.GetComponent<Collider>());

        // Asosiy yog'och sop (tapered bark shaft + upper neck):
        GameObject lowerStick = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        lowerStick.name = "Torch_Stick_Lower";
        lowerStick.transform.SetParent(torchObj.transform, false);
        lowerStick.transform.localPosition = new Vector3(0f, -0.04f, 0f);
        lowerStick.transform.localScale = new Vector3(0.036f, 0.22f, 0.036f);
        lowerStick.GetComponent<Renderer>().sharedMaterial = woodMat;
        Destroy(lowerStick.GetComponent<Collider>());

        GameObject upperNeck = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        upperNeck.name = "Torch_Stick_Upper";
        upperNeck.transform.SetParent(torchObj.transform, false);
        upperNeck.transform.localPosition = new Vector3(0f, 0.16f, 0f);
        upperNeck.transform.localScale = new Vector3(0.044f, 0.095f, 0.044f);
        upperNeck.GetComponent<Renderer>().sharedMaterial = woodMat;
        Destroy(upperNeck.GetComponent<Collider>());

        // Qo'lda ushlash joyidagi 5 qatlamli charm bog'lam:
        for (int g = 0; g < 5; g++)
        {
            GameObject wrap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wrap.name = $"Torch_Leather_Wrap_{g}";
            wrap.transform.SetParent(torchObj.transform, false);
            wrap.transform.localPosition = new Vector3(0f, -0.145f + g * 0.030f, 0f);
            wrap.transform.localRotation = Quaternion.Euler((g % 2 == 0) ? 6f : -6f, g * 28f, 4f);
            wrap.transform.localScale = new Vector3(0.043f, 0.013f, 0.043f);
            wrap.GetComponent<Renderer>().sharedMaterial = leatherMat;
            Destroy(wrap.GetComponent<Collider>());
        }

        // Temir halqa va 4 shoxli olovdon savati:
        GameObject collar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        collar.name = "Torch_Iron_Collar";
        collar.transform.SetParent(torchObj.transform, false);
        collar.transform.localPosition = new Vector3(0f, 0.22f, 0f);
        collar.transform.localScale = new Vector3(0.072f, 0.018f, 0.072f);
        collar.GetComponent<Renderer>().sharedMaterial = ironMat;
        Destroy(collar.GetComponent<Collider>());

        GameObject cup = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        cup.name = "Torch_Iron_Cup";
        cup.transform.SetParent(torchObj.transform, false);
        cup.transform.localPosition = new Vector3(0f, 0.25f, 0f);
        cup.transform.localScale = new Vector3(0.086f, 0.022f, 0.086f);
        cup.GetComponent<Renderer>().sharedMaterial = ironMat;
        Destroy(cup.GetComponent<Collider>());

        for (int p = 0; p < 4; p++)
        {
            float ang = p * 90f * Mathf.Deg2Rad;
            GameObject prong = GameObject.CreatePrimitive(PrimitiveType.Cube);
            prong.name = $"Torch_Iron_Prong_{p}";
            prong.transform.SetParent(torchObj.transform, false);
            prong.transform.localPosition = new Vector3(Mathf.Sin(ang) * 0.044f, 0.29f, Mathf.Cos(ang) * 0.044f);
            prong.transform.localRotation = Quaternion.Euler(Mathf.Cos(ang) * 14f, 0f, -Mathf.Sin(ang) * 14f);
            prong.transform.localScale = new Vector3(0.011f, 0.078f, 0.011f);
            prong.GetComponent<Renderer>().sharedMaterial = ironMat;
            Destroy(prong.GetComponent<Collider>());
        }

        // Dumaloq ko'p qatlamli moyli mato boshi (aslo kub emas!):
        Vector3[] headOffsets = new Vector3[]
        {
            new Vector3(0f, 0.275f, 0f),
            new Vector3(0.008f, 0.298f, -0.006f),
            new Vector3(-0.006f, 0.312f, 0.008f)
        };
        Vector3[] headScales = new Vector3[]
        {
            new Vector3(0.078f, 0.044f, 0.078f),
            new Vector3(0.072f, 0.042f, 0.072f),
            new Vector3(0.064f, 0.038f, 0.064f)
        };
        for (int h = 0; h < headOffsets.Length; h++)
        {
            GameObject rag = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            rag.name = $"Torch_Cloth_Layer_{h}";
            rag.transform.SetParent(torchObj.transform, false);
            rag.transform.localPosition = headOffsets[h];
            rag.transform.localRotation = Quaternion.Euler(h * 11f - 6f, h * 42f, h * 9f);
            rag.transform.localScale = headScales[h];
            rag.GetComponent<Renderer>().sharedMaterial = clothPitchMat;
            Destroy(rag.GetComponent<Collider>());
        }

        // Yonuvchi cho'g' bo'laklari:
        for (int e = 0; e < 3; e++)
        {
            GameObject coal = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            coal.name = $"Torch_Ember_Coal_{e}";
            coal.transform.SetParent(torchObj.transform, false);
            coal.transform.localPosition = new Vector3((e - 1) * 0.015f, 0.328f + (e % 2) * 0.012f, (1 - e) * 0.012f);
            coal.transform.localScale = new Vector3(0.038f, 0.028f, 0.038f);
            coal.GetComponent<Renderer>().sharedMaterial = emberMat;
            Destroy(coal.GetComponent<Collider>());
        }

        // Olov nuri (Warm Point Light - 24 metr atrofni yorqin yoritadi):
        GameObject lightObj = new GameObject("Torch_Light");
        lightObj.transform.SetParent(torchObj.transform, false);
        lightObj.transform.localPosition = new Vector3(0f, 0.38f, 0f);

        Light tLight = lightObj.AddComponent<Light>();
        tLight.type = LightType.Point;
        tLight.color = new Color(1.0f, 0.62f, 0.20f);
        tLight.range = 24.0f;
        tLight.intensity = 3.2f;
        tLight.shadows = LightShadows.None;

        // Oldinga yo'naltirilgan nurlar (15-25 metr oldindagi yo'lni va daraxtlarni aniq ko'rsatish uchun):
        GameObject spotObj = new GameObject("Torch_Forward_Beam");
        spotObj.transform.SetParent(torchObj.transform, false);
        spotObj.transform.localPosition = new Vector3(0f, 0.38f, 0f);
        spotObj.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);

        Light spot = spotObj.AddComponent<Light>();
        spot.type = LightType.Spot;
        spot.color = new Color(1.0f, 0.70f, 0.32f);
        spot.range = 28.0f;
        spot.spotAngle = 82f;
        spot.innerSpotAngle = 42f;
        spot.intensity = 2.6f;
        spot.shadows = LightShadows.None;

        // Vefects olov zarrachalari (Free Fire VFX):
        GameObject fx = null;
        GameObject vefectsFire = IslandAssetRegistry.Load<GameObject>("Assets/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Small.prefab")
                              ?? IslandAssetRegistry.Load<GameObject>("Assets/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Small_Smoke.prefab");
        if (vefectsFire != null)
        {
            fx = Instantiate(vefectsFire, torchObj.transform);
            fx.name = "Torch_Fire_Particles";
            fx.transform.localPosition = new Vector3(0f, 0.34f, 0f);
            fx.transform.localScale = Vector3.one * 0.52f;
        }

        // Mash'ala o'chgandagi va chaqmoqtosh chaqilgandagi ingichka kulrang tutun zarrachalari:
        GameObject smokeGo = new GameObject("Torch_Out_Smoke");
        smokeGo.transform.SetParent(torchObj.transform, false);
        smokeGo.transform.localPosition = new Vector3(0f, 0.35f, 0f);
        ParticleSystem outSmoke = smokeGo.AddComponent<ParticleSystem>();
        outSmoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var smMain = outSmoke.main;
        smMain.loop = false;
        smMain.playOnAwake = false;
        smMain.duration = 1.6f;
        smMain.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
        smMain.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.42f);
        smMain.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
        smMain.gravityModifier = -0.18f;
        smMain.simulationSpace = ParticleSystemSimulationSpace.World;
        smMain.startColor = new Color(0.58f, 0.58f, 0.60f, 0.42f);
        smMain.maxParticles = 32;
        var smEmit = outSmoke.emission;
        smEmit.rateOverTime = 14f;
        var smShape = outSmoke.shape;
        smShape.shapeType = ParticleSystemShapeType.Sphere;
        smShape.radius = 0.025f;
        Shader softPart = IslandAssetRegistry.FindShader("Custom/SoftParticleURP", "Universal Render Pipeline/Particles/Unlit", "Particles/Standard Unlit");
        Texture2D smokeTex = IslandAssetRegistry.Load<Texture2D>("Assets/Textures/Fire/Smoke_Particle.png");
        Material smokeMat = new Material(softPart != null ? softPart : s);
        smokeMat.color = new Color(0.65f, 0.65f, 0.68f, 0.40f);
        if (smokeTex != null)
        {
            smokeMat.mainTexture = smokeTex;
            if (smokeMat.HasProperty("_BaseMap")) smokeMat.SetTexture("_BaseMap", smokeTex);
        }
        ParticleSystemRenderer smRend = smokeGo.GetComponent<ParticleSystemRenderer>();
        smRend.sharedMaterial = smokeMat;
        smRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // Yonish ovozi:
        AudioSource a = torchObj.AddComponent<AudioSource>();
        a.spatialBlend = 0.5f;
        a.loop = true;
        a.playOnAwake = false;
        a.volume = 0.45f * IslandDemoMenuManager.SfxVolume;
        AudioClip fireClip = IslandAssetRegistry.Load<AudioClip>("Assets/Vefects/Free Fire VFX URP/Audio/SFX_FireSmall_L.wav");
        if (fireClip != null)
        {
            a.clip = fireClip;
        }

        HandheldTorchFlicker flicker = torchObj.AddComponent<HandheldTorchFlicker>();
        flicker.pointLight = tLight;
        flicker.spotLight = spot;
        flicker.emberMaterial = emberMat;
        flicker.fireAudio = a;
        flicker.fireParticlesObj = fx;
        flicker.outSmokePS = outSmoke;
        torchFlickerComp = flicker;
        flicker.SetLitState(isTorchLit);
    }

    private class HandheldTorchFlicker : MonoBehaviour
    {
        public Light pointLight;
        public Light spotLight;
        public Material emberMaterial;
        public AudioSource fireAudio;
        public GameObject fireParticlesObj;
        public ParticleSystem outSmokePS;
        public bool isFlameLit = false;
        public float fuelRatio = 1.0f;

        public void SetLitState(bool lit)
        {
            isFlameLit = lit;
            if (pointLight != null) pointLight.enabled = lit;
            if (spotLight != null) spotLight.enabled = lit;
            if (fireParticlesObj != null && fireParticlesObj.activeSelf != lit)
            {
                fireParticlesObj.SetActive(lit);
            }
            if (emberMaterial != null && !lit)
            {
                emberMaterial.SetColor("_EmissionColor", Color.black);
            }
            if (fireAudio != null)
            {
                if (lit)
                {
                    if (!fireAudio.isPlaying && fireAudio.clip != null) fireAudio.Play();
                }
                else if (fireAudio.isPlaying)
                {
                    fireAudio.Stop();
                }
            }
        }

        void OnEnable()
        {
            SetLitState(isFlameLit);
        }

        void Update()
        {
            if (!isFlameLit) return;

            // Yoqilg'i kam qolganda (oxirgi 20%) olov miltillab pasayadi:
            float lowFuelScale = Mathf.Lerp(0.38f, 1.0f, Mathf.Clamp01(fuelRatio / 0.22f));
            float n = Mathf.PerlinNoise(Time.time * 9.5f, 0.37f);
            float n2 = Mathf.PerlinNoise(0.83f, Time.time * 13.0f);
            float flicker = (0.84f + n * 0.28f + (n2 - 0.5f) * 0.10f) * lowFuelScale;

            if (pointLight != null)
            {
                pointLight.intensity = 3.2f * flicker;
                pointLight.range = Mathf.Lerp(11f, 24f, lowFuelScale);
                pointLight.color = Color.Lerp(new Color(1.0f, 0.54f, 0.16f), new Color(1.0f, 0.68f, 0.26f), n);
            }
            if (spotLight != null)
            {
                spotLight.intensity = 2.6f * (0.90f + n * 0.18f) * lowFuelScale;
            }
            if (fireParticlesObj != null)
            {
                fireParticlesObj.transform.localScale = Vector3.one * (0.52f * Mathf.Lerp(0.55f, 1.0f, lowFuelScale));
            }
            if (emberMaterial != null)
            {
                emberMaterial.SetColor("_EmissionColor", new Color(1.0f, 0.36f, 0.04f) * (2.0f + n * 1.1f) * lowFuelScale);
            }
            if (fireAudio != null)
            {
                fireAudio.volume = 0.45f * lowFuelScale * IslandDemoMenuManager.SfxVolume;
            }
        }
    }

    /// <summary>
    /// Qorong'u tushganda olovning iliqligi va shifobaxsh ta'siri:
    /// </summary>
    void HandleNightWarmth()
    {
        bool isNight = (DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight);
        if (!isNight) return;

        // 1. Qo'lida mash'ala bormi yoki yaqinida gulxan bormi?
        bool hasFireWarmth = isHoldingTorch;
        if (!hasFireWarmth)
        {
            var fires = Campfire.AllCampfires;
            for (int i = 0; i < fires.Count; i++)
            {
                Campfire f = fires[i];
                if (f != null && f.isLit && Vector3.Distance(transform.position, f.transform.position) <= f.warmthRadius)
                {
                    hasFireWarmth = true;
                    break;
                }
            }
        }

        // 2. Olov bor bo'lsa, joni (HP) tiklanadi:
        if (hasFireWarmth)
        {
            if (playerHealth < maxPlayerHealth)
            {
                playerHealth = Mathf.Min(maxPlayerHealth, Mathf.RoundToInt(playerHealth + Time.deltaTime * 1.5f));
            }
        }


    }

    void HandlePickupAndInteraction()
    {
        bool ePressed = false;
        bool gPressed = false;
        bool lmbPressed = false;

        bool uiBlocking = IslandMobileControls.IsMobileUIActive || IslandMultiplayerUI.IsOpen;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            if (Keyboard.current.eKey.wasPressedThisFrame) ePressed = true;
            if (Keyboard.current.gKey.wasPressedThisFrame) gPressed = true;
        }
        if (!uiBlocking && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) lmbPressed = true;
#endif
        if (Input.GetKeyDown(KeyCode.E)) ePressed = true;
        if (Input.GetKeyDown(KeyCode.G)) gPressed = true;
        if (!uiBlocking && Input.GetMouseButtonDown(0)) lmbPressed = true;

        if (IslandMobileControls.ConsumeInteract()) ePressed = true;
        if (IslandMobileControls.ConsumeDrop()) gPressed = true;
        if (IslandMobileControls.ConsumePrimaryAction()) lmbPressed = true;
        if (IslandBaseBuildingSystem.IsBuildMode || IslandMultiplayerUI.IsOpen) lmbPressed = false;

        // 0. Xavfsizlik: Maxluq boshi yoki qismlari qo'lda qolib ketmasligi uchun avtomatik tozalash:
        if (heldObject != null)
        {
            string heldLow = heldObject.name.ToLower();
            if (heldLow.Contains("head") || heldLow.Contains("severed") || heldLow.Contains("skull") || heldLow.Contains("monster") || heldLow.Contains("zombie"))
            {
                DropHeldObject(3.0f, false);
            }
        }

        // 1. [G] BOSILGANDA — AVVAL TO'SIQ/QURILMANI QAYTIB OLISH, AGAR BO'LMASA BOLTADAN TASHQARI OBYEKTNI ULOQTIRISH:
        if (gPressed)
        {
            if (IslandWaterBucketSystem.Instance != null && IslandWaterBucketSystem.Instance.isHoldingBucket)
            {
                return;
            }

            if (IslandBaseBuildingSystem.Instance != null && IslandBaseBuildingSystem.Instance.TryDismantleAimed(this))
            {
                return;
            }

            if (heldObject != null)
            {
                bool isAxe = (heldObject == survivalAxeObj || heldObject.GetComponent<SurvivalAxe>() != null || heldObject.GetComponentInChildren<SurvivalAxe>() != null);
                if (isAxe)
                {
                    return;
                }

                DropHeldObject(14.0f, false);
                ShowNotification(Loc.T(
                    "<color=#FF4500>🎯 Narsa uloqtirildi!</color>",
                    "<color=#FF4500>🎯 Object thrown!</color>",
                    "<color=#FF4500>🎯 Предмет брошен!</color>"
                ), 2.0f);
                return;
            }
        }

        // Qo'lda boshqa narsa (bochka, sandiq) ushlab turilgan bo'lsa, [E] bilan yerga silliq qo'yish:
        if (ePressed && heldObject != null && heldObject != survivalAxeObj && heldObject.GetComponent<SurvivalAxe>() == null)
        {
            IslandInteractionFocus.ConsumeThisFrame();
            DropHeldObject(1.5f, false);
            ShowNotification(Loc.T(
                "<color=yellow>Qo'ldagi buyum yerga qo'yildi.</color>",
                "<color=yellow>Held item placed on the ground.</color>",
                "<color=yellow>Предмет положен на землю.</color>"
            ), 2.0f);
            return;
        }

        // 3. AGAR QO'LDA BOLTA BO'LSA VA [LMB] BOSILSA — DARAХТ CHOPISH:
        bool holdingAxe = heldObject != null && (heldObject == survivalAxeObj || heldObject.GetComponent<SurvivalAxe>() != null);
        if (holdingAxe)
        {
            SurvivalAxe axe = survivalAxeComponent ?? heldObject.GetComponent<SurvivalAxe>();
            if (lmbPressed && !isSwingingAxe && axe != null)
            {
                StartCoroutine(ChopAxeSwingRoutine(axe));
                return;
            }
        }
        else if (heldObject == null && lmbPressed && !isHoldingTorch && !isThrustingSpear && !(heldSpearVisual != null && heldSpearVisual.activeSelf))
        {
            if (cameraTransform != null)
            {
                Ray ray = new Ray(cameraTransform.position, cameraTransform.forward);
                if (Physics.Raycast(ray, out RaycastHit hit, pickupDistance + 0.5f))
                {
                    ChoppableTree tree = hit.collider.GetComponentInParent<ChoppableTree>();
                    if (tree != null)
                    {
                        ShowNotification(Loc.T(
                            "<color=yellow>[!] Daraxtni kesish uchun Bolta kerak! [1] yoki sichqoncha g'ildiragi bilan boltani qo'lingizga oling.</color>",
                            "<color=yellow>[!] You need an Axe to chop trees! Select it with [1] or mouse wheel.</color>",
                            "<color=yellow>[!] Для рубки нужен топор! Выберите его клавишей [1] или колесом мыши.</color>"
                        ), 2.2f);
                        return;
                    }

                    IslandMonsterAI monster = hit.collider.GetComponentInParent<IslandMonsterAI>();
                    if (monster != null)
                    {
                        StartCoroutine(ReachArmRoutine());
                        return;
                    }
                }
            }
        }

        // 4. [E] BILAN KO'RINGAN OBYEKTLARNI MARKAZIY FOKUS ARBITRIGA RO'YXATDAN O'TKAZISH:
        if (heldObject == null || holdingAxe)
        {
            RegisterAimedInteractions(holdingAxe);
        }
    }

    private void RegisterAimedInteractions(bool holdingAxe)
    {
        if (cameraTransform == null) return;
        IslandInteractionFocus.EnsureExists();

        Ray ray = new Ray(cameraTransform.position, cameraTransform.forward);
        float maxRayDist = pickupDistance + 0.5f;
        bool hasDirectHit = Physics.Raycast(ray, out RaycastHit directHit, maxRayDist);

        if (hasDirectHit && TryRegisterFocusedCollider(directHit.collider, directHit.point, directHit.distance, holdingAxe, true))
        {
            return;
        }

        // Kichik yog'och, tosh, bolta yoki baliq nishondan biroz chetda qolsa ham tutib olish (SphereCast zaxirasi):
        RaycastHit[] sphereHits = Physics.SphereCastAll(ray, 0.28f, maxRayDist);
        if (sphereHits != null && sphereHits.Length > 0)
        {
            System.Array.Sort(sphereHits, (a, b) => a.distance.CompareTo(b.distance));
            bool directIsTerrain = hasDirectHit && (directHit.collider is TerrainCollider || directHit.collider.name.Contains("Terrain"));
            for (int i = 0; i < sphereHits.Length; i++)
            {
                RaycastHit sh = sphereHits[i];
                if (sh.collider == null) continue;
                if (hasDirectHit && !directIsTerrain && sh.distance > directHit.distance + 0.35f)
                {
                    continue;
                }

                if (TryRegisterFocusedCollider(sh.collider, sh.point, sh.distance, holdingAxe, false))
                {
                    return;
                }
            }
        }

        // Suvda suzayotganda yaqin oradagi baliqni qo'l bilan tutish:
        if (isSwimming || isInWater)
        {
            SwimmingFish nearFish = SwimmingFish.FindClosestFish(cameraTransform.position, 2.6f);
            if (nearFish != null)
            {
                SwimmingFish capturedFish = nearFish;
                string locCapFish = Loc.TranslateFishName(capturedFish.speciesName);
                IslandInteractionFocus.RegisterCandidate(
                    "near_fish_" + capturedFish.GetEntityId(),
                    Loc.T(
                        $"<color=#00FFFF>🐟 [E] {locCapFish}ni Tutish (Baliq ovi)</color>",
                        $"<color=#00FFFF>🐟 [E] Catch {locCapFish} (Fishing)</color>",
                        $"<color=#00FFFF>🐟 [E] Поймать: {locCapFish} (Рыбалка)</color>"
                    ),
                    capturedFish.transform.position,
                    2.6f,
                    0.25f,
                    false,
                    Vector3.Distance(cameraTransform.position, capturedFish.transform.position),
                    1.5f,
                    () => capturedFish.Catch(this));
            }
        }
    }

    private bool TryRegisterFocusedCollider(Collider col, Vector3 hitPoint, float hitDist, bool holdingAxe, bool allowLooseProps)
    {
        if (col == null) return false;

        ShipwreckChestInteractable shipChest = col.GetComponentInParent<ShipwreckChestInteractable>();
        if (shipChest != null && !shipChest.isOpened)
        {
            ShipwreckChestInteractable chest = shipChest;
            IslandInteractionFocus.RegisterCandidate(
                "ship_chest_" + chest.GetEntityId(),
                chest.GetPromptText(),
                chest.transform.position + Vector3.up * 0.35f,
                pickupDistance + 0.5f,
                -1f,
                true,
                hitDist,
                3.0f,
                () => chest.OpenChest(this));
            return true;
        }

        HermitAutonomousAI hermit = col.GetComponentInParent<HermitAutonomousAI>();
        if (hermit != null)
        {
            HermitAutonomousAI h = hermit;
            IslandInteractionFocus.RegisterCandidate(
                "hermit_talk",
                Loc.T(
                    "👴 [E] Orol Oqsoqoli bilan suhbat  |  🤝 [B] Do'kon  |  👥 [K] Birga yurish",
                    "👴 [E] Talk to Island Elder  |  🤝 [B] Shop  |  👥 [K] Follow Me",
                    "👴 [E] Поговорить со Старейшиной  |  🤝 [B] Лавка  |  👥 [K] Идти вместе"
                ),
                h.transform.position + Vector3.up * 1.35f,
                pickupDistance + 0.5f,
                -1f,
                true,
                hitDist,
                2.5f,
                () => h.TriggerDialogue(this));
            return true;
        }

        SwimmingFish rayFish = col.GetComponentInParent<SwimmingFish>();
        if (rayFish != null)
        {
            SwimmingFish fish = rayFish;
            string locFish = Loc.TranslateFishName(fish.speciesName);
            IslandInteractionFocus.RegisterCandidate(
                "ray_fish_" + fish.GetEntityId(),
                Loc.T(
                    $"<color=#00FFFF>🐟 [E] {locFish}ni Tutish (Baliq ovi)</color>",
                    $"<color=#00FFFF>🐟 [E] Catch {locFish} (Fishing)</color>",
                    $"<color=#00FFFF>🐟 [E] Поймать: {locFish} (Рыбалка)</color>"
                ),
                fish.transform.position,
                pickupDistance + 0.5f,
                -1f,
                true,
                hitDist,
                4.0f,
                () => fish.Catch(this));
            return true;
        }

        if (!holdingAxe)
        {
            SurvivalAxe axe = col.GetComponentInParent<SurvivalAxe>() ?? col.GetComponentInChildren<SurvivalAxe>();
            bool isStumpCollider = col.name.Contains("Wood_low") || col.name.Contains("Kunda") || col.name.Contains("Stump")
                || (col.transform.parent != null && col.transform.parent.name == "Hermit_Chopping_Stump");
            if (axe == null && allowLooseProps && isStumpCollider && col.transform.parent != null)
            {
                axe = col.transform.parent.GetComponentInChildren<SurvivalAxe>();
            }
            if (axe != null)
            {
                SurvivalAxe targetAxe = axe;
                IslandInteractionFocus.RegisterCandidate(
                    "pickup_axe_" + targetAxe.GetEntityId(),
                    Loc.T(
                        "🪓 [E] Sanchilgan Omon Qolish Boltasini sug'urib olish",
                        "🪓 [E] Pull Out Survival Axe",
                        "🪓 [E] Вытащить топор выживания"
                    ),
                    targetAxe.transform.position,
                    pickupDistance + 0.5f,
                    -1f,
                    true,
                    hitDist,
                    4.0f,
                    () => PickupAxe(targetAxe.gameObject));
                return true;
            }
            if (hasAxe && isStumpCollider)
            {
                IslandInteractionFocus.RegisterCandidate(
                    "pickup_axe_equip_slot1",
                    Loc.T(
                        "🪓 Bolta sizda! Qo'lga olish: [E] yoki [1]",
                        "🪓 Axe is in Slot [1]! Equip: [E] or [1]",
                        "🪓 Топор уже у вас! Взять: [E] или [1]"
                    ),
                    col.transform.position + Vector3.up * 0.45f,
                    pickupDistance + 0.5f,
                    -1f,
                    false,
                    hitDist,
                    2.5f,
                    () => SelectHotbarItemType(HotbarItemType.Axe));
                return true;
            }
        }

        CollectibleResource res = col.GetComponentInParent<CollectibleResource>();
        if (res != null)
        {
            CollectibleResource targetRes = res;
            string locRes = Loc.TranslateResourceName(targetRes.resourceName);
            IslandInteractionFocus.RegisterCandidate(
                "resource_" + targetRes.GetEntityId(),
                Loc.T(
                    $"[E] {locRes}ni Yig'ish (+{targetRes.amount})",
                    $"[E] Gather {locRes} (+{targetRes.amount})",
                    $"[E] Собрать: {locRes} (+{targetRes.amount})"
                ),
                targetRes.transform.position,
                pickupDistance + 0.5f,
                -1f,
                true,
                hitDist,
                4.2f,
                () => targetRes.Collect(this));
            return true;
        }

        Campfire cf = col.GetComponentInParent<Campfire>();
        if (cf != null)
        {
            Campfire targetFire = cf;
            string firePrompt = targetFire.GetContextualPrompt(this);
            IslandInteractionFocus.RegisterCandidate(
                "campfire_" + targetFire.GetEntityId(),
                firePrompt,
                targetFire.transform.position + Vector3.up * 0.38f,
                pickupDistance + 0.65f,
                -1f,
                true,
                hitDist,
                2.5f,
                () => InteractWithCampfire(targetFire));
            return true;
        }

        IslandShelter shelter = col.GetComponentInParent<IslandShelter>();
        if (shelter != null)
        {
            IslandShelter targetShelter = shelter;
            string shelterPrompt = targetShelter.GetInteractPrompt();
            IslandInteractionFocus.RegisterCandidate(
                "shelter_" + targetShelter.GetEntityId(),
                shelterPrompt,
                targetShelter.transform.position + Vector3.up * 0.5f,
                pickupDistance + 0.5f,
                -1f,
                true,
                hitDist,
                2.2f,
                () => targetShelter.Rest(this));
            return true;
        }

        if (!holdingAxe && allowLooseProps)
        {
            Rigidbody targetRb = col.GetComponent<Rigidbody>();
            if (targetRb != null && !targetRb.isKinematic &&
                col.GetComponentInParent<IslandHotAirBalloon>() == null &&
                col.GetComponentInParent<ChoppableTree>() == null &&
                col.GetComponentInParent<BuiltStructurePiece>() == null)
            {
                string oName = col.gameObject.name.ToLower();
                string pName = col.transform.root.name.ToLower();
                bool isMonsterOrGore = oName.Contains("severed") || oName.Contains("head") || oName.Contains("skull")
                    || oName.Contains("monster") || oName.Contains("zombie") || oName.Contains("blood") || oName.Contains("body")
                    || pName.Contains("monster") || pName.Contains("zombie") || oName.Contains("nopickup");

                if (!isMonsterOrGore && !oName.Contains("ground") && !oName.Contains("arena") && !oName.Contains("kunda") && !oName.Contains("terrain"))
                {
                    Collider capCol = col;
                    Rigidbody capRb = targetRb;
                    IslandInteractionFocus.RegisterCandidate(
                        "pickup_rb_" + capRb.GetEntityId(),
                        Loc.T(
                            $"[E] Qo'lga Olish: {capCol.gameObject.name}",
                            $"[E] Pick Up: {capCol.gameObject.name}",
                            $"[E] Взять: {capCol.gameObject.name}"
                        ),
                        capRb.transform.position,
                        pickupDistance + 0.5f,
                        -1f,
                        true,
                        hitDist,
                        1.8f,
                        () => StartCoroutine(PickupRoutine(capCol.gameObject, capRb, capCol)));
                    return true;
                }
            }
        }

        return false;
    }

    public void PickupAxe(GameObject axeObj)
    {
        if (axeObj == null) return;

        // Agar ob'ekt Hermit_Chopping_Stump yoki to'nkaga sanchilgan Axes_low bo'lsa:
        // FAQAT bolta (Axes_low) sug'urib olinadi — daraxt to'nkasi (Wood_low) yerida saqlanib qoladi!
        if (axeObj.name.Contains("Axes_low") || axeObj.name.Contains("Axes"))
        {
            Vector3 fxPos = axeObj.transform.position;
            Destroy(axeObj);
            SurvivalAxe.SpawnWoodChips(fxPos, Vector3.up);
            axeObj = SurvivalAxe.CreateSurvivalAxeObject();
        }
        else if (axeObj.name.Contains("Stump") || axeObj.name.Contains("Kunda") || axeObj.transform.Find("Wood_low") != null)
        {
            Transform embeddedAxe = FindDeepChild(axeObj.transform, "Axes_low") ?? FindDeepChild(axeObj.transform, "Omon_Qolish_Boltasi");
            Vector3 fxPos = embeddedAxe != null ? embeddedAxe.position : axeObj.transform.position;
            if (embeddedAxe != null) Destroy(embeddedAxe.gameObject);
            SurvivalAxe.SpawnWoodChips(fxPos, Vector3.up);
            axeObj = SurvivalAxe.CreateSurvivalAxeObject();
        }
        else if (axeObj.name.Contains("Hermit_Log_Axe"))
        {
            if (axeObj.transform.parent != null && axeObj.transform.parent.name.Contains("Hermit_Log_Axe"))
            {
                axeObj = axeObj.transform.parent.gameObject;
            }
        }

        // Lagerdagi qolgan barcha sanchilgan boltalarni tozalash (to'nkaga tegmasdan):
        if (IslandHermitCamp.Instance != null)
        {
            IslandHermitCamp.Instance.OnAxePickedUp();
        }

        if (hasAxe && heldObject != null && heldObject != axeObj)
        {
            // O'yinchida allaqachon bolta bo'lsa, ikkinchi boltani olish uning qurolini kuchaytiradi:
            if (survivalAxeComponent != null)
            {
                survivalAxeComponent.monsterDamage += 15;
            }
            PlayPickupSound();
            SurvivalAxe.SpawnWoodChips(axeObj.transform.position, Vector3.up);
            Destroy(axeObj);
            ShowNotification(Loc.T(
                "<color=#7CFC00>🪓 <b>BOLTA YANGILANDI VA O'TKIRLANDI!</b> (+15 Maxluqlarga Zarar Kuchaytirildi)</color>",
                "<color=#7CFC00>🪓 <b>AXE UPGRADED & SHARPENED!</b> (+15 Monster Damage)</color>",
                "<color=#7CFC00>🪓 <b>ТОПОР УЛУЧШЕН И ЗАТОЧЕН!</b> (+15 Урона монстрам)</color>"
            ), 4.0f);
            return;
        }

        survivalAxeObj = axeObj;
        survivalAxeComponent = axeObj.GetComponent<SurvivalAxe>();
        if (survivalAxeComponent == null) survivalAxeComponent = axeObj.GetComponentInChildren<SurvivalAxe>();
        hasAxe = true;
        activeHotbarIndex = 0; // Birinchi slot (Bolta) tanlanadi

        EquipAxeToHand(axeObj);
        PlayPickupSound();
        SurvivalAxe.SpawnWoodChips(axeObj.transform.position, Vector3.up);
        ShowNotification(Loc.T(
            "<color=#7CFC00>🪓 <b>OMON QOLISH BOLTASI OLINDI!</b> [LMB] Daraxt kesish / Zarba</color>",
            "<color=#7CFC00>🪓 <b>SURVIVAL AXE OBTAINED!</b> [LMB] Chop Trees / Strike</color>",
            "<color=#7CFC00>🪓 <b>ТОПОР ВЫЖИВАНИЯ ПОЛУЧЕН!</b> [ЛКМ] Рубить деревья / Удар</color>"
        ), 4.5f);
    }

    /// <summary>
    /// Orol Oqsoqoli kulbadagi sahnadan so'ng personaj qo'liga bevosita Omon Qolish Boltasini topshirishi:
    /// </summary>
    public void ReceiveAxeFromHermit()
    {
        hasAxe = true;
        activeHotbarIndex = 0;

        if (survivalAxeObj == null)
        {
            GameObject existingAxe = GameObject.Find("Omon_Qolish_Boltasi") ?? GameObject.Find("Hermit_Log_Axe");
            if (existingAxe != null)
            {
                existingAxe.SetActive(true);
                survivalAxeObj = existingAxe;
            }
            else
            {
                survivalAxeObj = SurvivalAxe.CreateSurvivalAxeObject();
            }
        }

        if (survivalAxeObj != null)
        {
            EquipAxeToHand(survivalAxeObj);
        }

        ShowNotification(Loc.T(
            "<color=#FFD700>🪓 <b>Omon Qolish Boltasi olindi!</b></color> - Oqsoqol senga omon qolish va uy qurish uchun qadimiy boltasini berdi.",
            "<color=#FFD700>🪓 <b>Survival Axe obtained!</b></color> - The Elder gave you his ancient axe to survive and build a shelter.",
            "<color=#FFD700>🪓 <b>Топор выживания получен!</b></color> - Старейшина передал вам свой древний топор для выживания и строительства."
        ), 6.5f);
    }

    public void EquipAxeToHand(GameObject axeObj)
    {
        if (axeObj == null) return;

        // Xom FBX bolta (Axes_low) yoki noto'g'ri masshtabli obyekt uzatilsa, uni 1:1 o'lchamdagi Omon Qolish Boltasiga almashtirish:
        if (axeObj.transform.Find("Axe_Visual") == null)
        {
            if (axeObj.name.Contains("Axes_low") || axeObj.name.Contains("Axes"))
            {
                Destroy(axeObj);
            }
            if (IslandHermitCamp.Instance != null)
            {
                IslandHermitCamp.Instance.OnAxePickedUp();
            }
            axeObj = SurvivalAxe.CreateSurvivalAxeObject();
            if (axeObj == null) return;
        }

        // Kunda (Wood_low) bo'lsa uni olib tashlash:
        Transform woodChild = axeObj.transform.Find("Wood_low") ?? axeObj.transform.Find("Wood");
        if (woodChild != null) woodChild.gameObject.SetActive(false);

        heldObject = axeObj;
        survivalAxeObj = axeObj;
        hasAxe = true;
        survivalAxeComponent = axeObj.GetComponent<SurvivalAxe>();
        if (survivalAxeComponent == null) survivalAxeComponent = axeObj.GetComponentInChildren<SurvivalAxe>();

        heldRb = axeObj.GetComponent<Rigidbody>();
        if (heldRb != null)
        {
            heldRb.isKinematic = true;
            heldRb.useGravity = false;
        }

        heldCollider = axeObj.GetComponent<Collider>();
        if (heldCollider == null) heldCollider = axeObj.GetComponentInChildren<Collider>();
        if (heldCollider != null && controller != null)
        {
            Physics.IgnoreCollision(controller, heldCollider, true);
        }

        // Qo'lda ushlab turganda kollayderlarni o'chirish:
        foreach (var col in axeObj.GetComponentsInChildren<Collider>())
        {
            col.enabled = false;
        }

        axeObj.SetActive(true);
        if (holdPoint != null)
        {
            // holdPoint doimo cameraTransform ga bog'langan va aniq 1-shaxs ko'rish maydonida turadi:
            if (holdPoint.parent != cameraTransform && cameraTransform != null)
            {
                holdPoint.SetParent(cameraTransform, false);
                holdPoint.localPosition = baseHoldPointLocalPos;
                holdPoint.localRotation = Quaternion.identity;
                holdPoint.localScale = Vector3.one;
            }

            axeObj.transform.SetParent(holdPoint, false);
            axeObj.transform.localScale = Vector3.one;

            // Aniq insoniy o'lchamdagi haqiqiy bolta (1:1 o'lcham):
            Transform visual = axeObj.transform.Find("Axe_Visual");
            if (visual != null)
            {
                visual.localScale = Vector3.one * 0.92f;
                visual.localPosition = Vector3.zero;
            }
            else
            {
                Transform axesLow = axeObj.transform.Find("Axes_low") ?? axeObj.transform.Find("Axes");
                if (axesLow != null)
                {
                    axesLow.localScale = Vector3.one * 0.92f;
                    axesLow.localPosition = Vector3.zero;
                }
            }

            // O'ng pastki ko'rish zonasida tig'i oldinga qarab aniq ko'rinadigan 1-shaxs pozitsiyasi:
            axeObj.transform.localPosition = new Vector3(0.02f, -0.06f, 0.12f);
            axeObj.transform.localRotation = Quaternion.Euler(8f, -22f, 10f);

            FixMaterialsToURP(axeObj);
        }

        if (heldSpearVisual != null) heldSpearVisual.SetActive(false);
        if (heldFishVisual != null) heldFishVisual.SetActive(false);
    }

    private bool TryFindAxeTargetHit(Ray ray, float maxDist, out RaycastHit bestHit, bool allowSphereFallback = true)
    {
        bestHit = default;
        float bestDist = float.MaxValue;
        bool found = false;

        int count = Physics.RaycastNonAlloc(ray, s_axeRayBuffer, maxDist, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            RaycastHit h = s_axeRayBuffer[i];
            Collider col = h.collider;
            if (col == null || col.transform.IsChildOf(transform)) continue;

            if (col.isTrigger)
            {
                if (col.GetComponentInParent<OceanReefShark>() == null &&
                    col.GetComponentInParent<SwimmingFish>() == null)
                {
                    continue;
                }
            }

            if (h.distance < bestDist)
            {
                bestDist = h.distance;
                bestHit = h;
                found = true;
            }
        }

        if (found || !allowSphereFallback) return found;

        int scCount = Physics.SphereCastNonAlloc(ray, 0.22f, s_axeRayBuffer, maxDist, ~0, QueryTriggerInteraction.Ignore);
        bestDist = float.MaxValue;
        for (int i = 0; i < scCount; i++)
        {
            RaycastHit h = s_axeRayBuffer[i];
            Collider col = h.collider;
            if (col == null || col.transform.IsChildOf(transform) || h.distance <= 0.001f) continue;

            if (col.GetComponentInParent<ChoppableTree>() == null &&
                col.GetComponentInParent<IslandMonsterAI>() == null &&
                col.GetComponentInParent<IslandWildAnimalAI>() == null)
            {
                continue;
            }

            if (h.distance < bestDist)
            {
                bestDist = h.distance;
                bestHit = h;
                found = true;
            }
        }
        return found;
    }

    IEnumerator ChopAxeSwingRoutine(SurvivalAxe axe)
    {
        isSwingingAxe = true;

        float dur = axe.swingSpeed;
        float elapsed = 0f;
        Vector3 defaultPos = baseHoldPointLocalPos;
        Quaternion defaultRot = Quaternion.identity;

        bool hasHit = false;

        while (elapsed < dur)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / dur;

            // Uch bosqichli real zarba (Orqaga tortilish -> Chopish -> Qaytish):
            float chopFactor;
            if (t < 0.22f)
            {
                // 1. Orqaga qayirish (Wind up):
                float p = t / 0.22f;
                chopFactor = -Mathf.Sin(p * Mathf.PI * 0.5f) * 0.35f;
            }
            else if (t < 0.55f)
            {
                // 2. Kuchli zarba (Chop forward-down):
                float p = (t - 0.22f) / 0.33f;
                chopFactor = Mathf.Lerp(-0.35f, 1.0f, Mathf.Pow(p, 1.8f));
            }
            else
            {
                // 3. Qaytish (Recovery):
                float p = (t - 0.55f) / 0.45f;
                chopFactor = Mathf.Lerp(1.0f, 0f, Mathf.SmoothStep(0f, 1f, p));
            }

            Vector3 swingOffset = new Vector3(-0.06f * chopFactor, -0.14f * chopFactor, 0.24f * chopFactor);
            Quaternion swingRot = Quaternion.Euler(48f * chopFactor, -10f * chopFactor, -15f * chopFactor);

            holdPoint.localPosition = defaultPos + swingOffset;
            holdPoint.localRotation = defaultRot * swingRot;

            if (rightUpperArmBone != null)
            {
                rightUpperArmBone.Rotate(Vector3.forward, chopFactor * 50f, Space.Self);
            }

            // Zarba yetib borgan payt (Blade impact):
            if (!hasHit && t >= 0.48f)
            {
                hasHit = true;
                Ray ray = new Ray(cameraTransform.position, cameraTransform.forward);
                if (TryFindAxeTargetHit(ray, pickupDistance + 0.8f, out RaycastHit hit))
                {
                    // 1. Oddiy maxluqqa zarba (Monster damage):
                    IslandMonsterAI monster = hit.collider.GetComponentInParent<IslandMonsterAI>();
                    if (monster != null)
                    {
                        int dmg = ((axe != null) ? axe.monsterDamage : 40) + axeBonusDamage;
                        monster.TakeDamage(dmg, hit.point, hit.normal);
                        IslandSurvivalVitals.NotifyCombatEvent(0.90f);
                        TriggerScreenBloodFlash();
                    }
                    else
                    {
                        IslandWildAnimalAI wildAnimal = hit.collider.GetComponentInParent<IslandWildAnimalAI>();
                        if (wildAnimal != null && wildAnimal.IsAlive)
                        {
                            int dmg = ((axe != null) ? axe.monsterDamage : 40) + axeBonusDamage;
                            wildAnimal.TakeDamage(dmg, hit.point, hit.normal, this);
                        }
                        else
                        {
                            // 1.5. Yirtqich Akulaga bolta bilan zarba:
                            OceanReefShark shark = hit.collider.GetComponentInParent<OceanReefShark>();
                            if (shark != null)
                            {
                                shark.TakeAxeHit(((axe != null) ? axe.monsterDamage : 45) + axeBonusDamage, this);
                            }
                        else
                        {
                            // 1.8. Suvda suzib yurgan baliqni bolta bilan tutish:
                            SwimmingFish fish = hit.collider.GetComponentInParent<SwimmingFish>();
                            if (fish != null)
                            {
                                fish.Catch(this);
                            }
                            else
                            {
                                // 2. Daraxtga zarba:
                                ChoppableTree tree = hit.collider.GetComponentInParent<ChoppableTree>();
                                if (tree != null)
                                {
                                    tree.HitTree(axe.chopDamage, hit.point, hit.normal);
                                }
                            }
                        }
                        }
                    }
                }
                else if (isSwimming || isInWater)
                {
                    // Suvda bolta silkitganda yaqin oradagi baliqni tutish:
                    SwimmingFish nearFish = SwimmingFish.FindClosestFish(cameraTransform.position + cameraTransform.forward * 1.5f, 2.4f);
                    if (nearFish != null)
                    {
                        nearFish.Catch(this);
                    }
                }
            }

            yield return null;
        }

        holdPoint.localPosition = defaultPos;
        holdPoint.localRotation = defaultRot;
        isSwingingAxe = false;
    }

    IEnumerator PickupRoutine(GameObject obj, Rigidbody rb, Collider col)
    {
        if (obj == null || rb == null) yield break;

        // Agar olingan narsa bolta bo'lsa, uni to'g'ridan-to'g'ri qurol sifatida qo'lga olamiz:
        SurvivalAxe axeComp = obj.GetComponentInParent<SurvivalAxe>() ?? obj.GetComponentInChildren<SurvivalAxe>();
        if (axeComp != null)
        {
            PickupAxe(axeComp.gameObject);
            yield break;
        }

        // Maxluqlar va zombilarning qismlari, kallalari hech qachon qo'lga olinmaydi:
        string checkName = obj.name.ToLower();
        if (checkName.Contains("head") || checkName.Contains("severed") || checkName.Contains("skull") 
            || checkName.Contains("monster") || checkName.Contains("zombie") || checkName.Contains("eye")
            || checkName.Contains("nopickup"))
        {
            yield break;
        }

        StartCoroutine(ReachArmRoutine());

        heldObject = obj;
        heldRb = rb;
        heldCollider = col;

        heldRb.isKinematic = true;
        heldRb.useGravity = false;

        if (heldCollider != null && controller != null)
        {
            Physics.IgnoreCollision(controller, heldCollider, true);
        }

        float elapsed = 0f;
        float dur = 0.22f;
        Vector3 startPos = obj.transform.position;
        Quaternion startRot = obj.transform.rotation;

        while (elapsed < dur)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / dur;
            obj.transform.position = Vector3.Lerp(startPos, holdPoint.position, t);
            obj.transform.rotation = Quaternion.Slerp(startRot, holdPoint.rotation, t);
            yield return null;
        }

        obj.transform.SetParent(holdPoint);
        obj.transform.localPosition = Vector3.zero;

        // Agar bolta bo'lsa, o'tkir tig'i TO'G'RIGA (daraxtga) qaraydi:
        if (obj.GetComponent<SurvivalAxe>() != null)
        {
            MeshFilter mf = obj.GetComponentInChildren<MeshFilter>();
            bool isExternalAxe = (mf != null && mf.sharedMesh != null && (mf.sharedMesh.name.ToLower().Contains("axe") || mf.sharedMesh.name.ToLower().Contains("low")))
                              || obj.transform.Find("AxeHandle") == null;

            if (isExternalAxe)
            {
                // Michal Sekela modeli: o'lchami 0.01f (1 metr), dasta kaftda, o'tkir po'lat tig'i to'g'riga (daraxtga) qaraydi:
                obj.transform.localScale = Vector3.one * 0.01f;
                obj.transform.localPosition = new Vector3(-0.25f, -0.82f, 1.02f);
                obj.transform.localRotation = Quaternion.Euler(-25f, -4f, -10f);
            }
            else
            {
                obj.transform.localPosition = new Vector3(0f, -0.06f, 0.05f);
                obj.transform.localRotation = Quaternion.Euler(16f, 0f, -6f);
            }
        }
        else
        {
            obj.transform.localRotation = Quaternion.identity;
        }
    }

    public void DropHeldObject(float force, bool addSpin = false)
    {
        if (heldObject == null) return;
        if (heldObject == survivalAxeObj || heldObject.GetComponent<SurvivalAxe>() != null || heldObject.GetComponentInChildren<SurvivalAxe>() != null)
        {
            return;
        }

        GameObject objToDrop = heldObject;
        heldObject.transform.SetParent(null);
        objToDrop.transform.localScale = Vector3.one;

        if (heldRb == null) heldRb = objToDrop.GetComponent<Rigidbody>();
        if (heldCollider == null) heldCollider = objToDrop.GetComponent<Collider>();
        if (heldCollider == null) heldCollider = objToDrop.GetComponentInChildren<Collider>();

        // Uloqtirilganda yoki tushirilganda kollayderlarni qayta faollashtirish:
        foreach (var c in objToDrop.GetComponentsInChildren<Collider>())
        {
            c.enabled = true;
        }

        if (heldRb != null)
        {
            heldRb.isKinematic = false;
            heldRb.useGravity = true;

            if (force > 0.1f)
            {
                heldRb.linearVelocity = (cameraTransform != null ? cameraTransform.forward : transform.forward) * force + Vector3.up * 2.5f;
                if (addSpin)
                {
                    heldRb.angularVelocity = (cameraTransform != null ? cameraTransform.right : transform.right) * 18.0f;
                }
            }
            else
            {
                heldRb.linearVelocity = controller.velocity * 0.5f;
            }
        }

        if (heldCollider != null && controller != null)
        {
            StartCoroutine(RestoreCollisionRoutine(heldCollider));
        }

        heldObject = null;
        heldRb = null;
        heldCollider = null;
    }

    IEnumerator RestoreCollisionRoutine(Collider col)
    {
        yield return new WaitForSeconds(0.4f);
        if (col != null && controller != null)
        {
            Physics.IgnoreCollision(controller, col, false);
        }
    }

    IEnumerator ReachArmRoutine()
    {
        float dur = 0.26f;
        float elapsed = 0f;

        while (elapsed < dur)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / dur;
            reachAmount = Mathf.Sin(t * Mathf.PI);
            yield return null;
        }

        reachAmount = 0f;
    }

    public void PlayEatFoodAudio()
    {
        if (soundSystem != null)
        {
            soundSystem.PlayEatFish();
            return;
        }
        if (audioSource != null)
        {
            AudioClip eatSfx = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_EatFish.ogg")
                            ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Pickup.ogg");
            if (eatSfx != null)
            {
                audioSource.pitch = Random.Range(0.94f, 1.06f);
                audioSource.PlayOneShot(eatSfx, 1.0f * IslandDemoMenuManager.SfxVolume);
            }
        }
    }

    public void InteractWithCampfire(Campfire cf)
    {
        if (cf == null) return;
        if (cf.HasReadyFood && cf.TryEatReadyFood(this))
        {
            return;
        }
        if (cf.isLit && cf.CanPlaceRawFood && (rawMeatCount > 0 || fishCount > 0))
        {
            if (cf.TryPlaceRawFoodFromPlayer(this)) return;
        }
        HandleCampfireInteraction(cf);
    }

    void HandleCampfireInteraction(Campfire cf)
    {
        if (cf == null) return;
        if (cf.isLit)
        {
            if (woodCount >= 1)
            {
                woodCount--;
                cf.AddFuel(1);
                PlayPickupSound();
                ShowNotification(Loc.T(
                    $"<color=#FFD700>🔥 Gulxanga o'tin tashlandi! Alanga kattalashdi — Daraja {cf.fireLevel}/4 ({Mathf.CeilToInt(cf.remainingFuel)}s)</color>",
                    $"<color=#FFD700>🔥 Added wood to campfire! Flame grew — Level {cf.fireLevel}/4 ({Mathf.CeilToInt(cf.remainingFuel)}s)</color>",
                    $"<color=#FFD700>🔥 Дрова брошены в костёр! Пламя усилилось — Ур. {cf.fireLevel}/4 ({Mathf.CeilToInt(cf.remainingFuel)}s)</color>"
                ), 3.5f);
            }
            else
            {
                ShowNotification(Loc.T(
                    "<color=red>⚠️ Gulxanga tashlash uchun yog'och kerak! Daraxt chopib oling.</color>",
                    "<color=red>⚠️ You need wood to feed the campfire! Chop a tree first.</color>",
                    "<color=red>⚠️ Нужны дрова для костра! Срубите дерево.</color>"
                ));
            }
        }
        else
        {
            if (isStrikingFlint) return;

            if (!isHoldingTorch && !CanStrikeFireWithFlint())
            {
                ShowNotification(Loc.T(
                    "<color=red>⚠️ O'chgan gulxanni yoqish uchun Chaqmoqtosh (yoki 2 ta Tosh, yoki yoniq mash'ala) kerak!</color>",
                    "<color=red>⚠️ Need Flint (or 2 Stones, or a lit torch) to relight the campfire!</color>",
                    "<color=red>⚠️ Для розжига потухшего костра нужен Кремень (или 2 Камня, или горящий факел)!</color>"
                ), 3.4f);
                return;
            }

            if (woodCount >= 1)
            {
                woodCount--;
                if (isHoldingTorch)
                {
                    cf.ReigniteFire();
                    PlayPickupSound();
                    ShowNotification(Loc.T(
                        "<color=#FFD700>🔥 O'chgan gulxan qo'lingizdagi mash'ala bilan qayta yoqildi!</color>",
                        "<color=#FFD700>🔥 Extinguished campfire relit with your torch!</color>",
                        "<color=#FFD700>🔥 Потухший костёр снова зажжён факелом!</color>"
                    ));
                }
                else
                {
                    StartCoroutine(FlintStrikeIgniteRoutine(false, cf));
                }
            }
            else
            {
                ShowNotification(Loc.T(
                    "<color=red>⚠️ Qayta yoqish uchun kamida 1 ta Yog'och kerak!</color>",
                    "<color=red>⚠️ Need at least 1 Wood to relight the campfire!</color>",
                    "<color=red>⚠️ Нужно хотя бы 1 Дерево, чтобы разжечь костёр!</color>"
                ));
            }
        }
    }

    public void ApplyFocusPrompt(string text)
    {
        currentInteractText = Loc.Auto(text);
        showInteractText = !string.IsNullOrEmpty(text);
    }

    void UpdateInteractionUI()
    {
        if (customPromptTimer > 0f)
        {
            customPromptTimer -= Time.deltaTime;
            showInteractText = true;
            return;
        }

        // Qo'ldagi bolta komponentini kesh orqali aniqlash (har kadrda GetComponent chaqirilmaydi):
        SurvivalAxe axe = null;
        if (heldObject != null)
        {
            if (heldObject == survivalAxeObj && survivalAxeComponent != null)
            {
                axe = survivalAxeComponent;
            }
            else
            {
                if (heldObject != cachedInteractHeldObj)
                {
                    cachedInteractHeldObj = heldObject;
                    cachedHeldAxe = heldObject.GetComponent<SurvivalAxe>();
                    if (survivalAxeComponent == null && cachedHeldAxe != null)
                    {
                        survivalAxeComponent = cachedHeldAxe;
                    }
                }
                axe = cachedHeldAxe;
            }

            // Boltadan boshqa buyum ushlab turganda:
            if (axe == null)
            {
                cachedInteractCollider = null;
                cachedInteractTargetKind = 0;
                cachedPromptVisible = false;
                showInteractText = false;
                return;
            }
        }
        else
        {
            cachedInteractHeldObj = null;
            cachedHeldAxe = null;
        }

        if (cameraTransform == null)
        {
            if (axe != null) showInteractText = false;
            return;
        }

        bool holdingAxe = (axe != null);
        interactScanTimer -= Time.deltaTime;

        // Nishonni har ~0.08 soniyada (yoki qo'ldagi holat o'zgarganda) tekshirish; collider o'zgarganda esa darhol kesh yangilanadi:
        if (interactScanTimer <= 0f || holdingAxe != cachedInteractHoldingAxe)
        {
            interactScanTimer = 0.08f;
            Ray ray = new Ray(cameraTransform.position, cameraTransform.forward);
            Collider hitCol = TryFindAxeTargetHit(ray, pickupDistance + 0.5f, out RaycastHit hit, false) ? hit.collider : null;

            if (hitCol != cachedInteractCollider || holdingAxe != cachedInteractHoldingAxe)
            {
                cachedInteractCollider = hitCol;
                cachedInteractHoldingAxe = holdingAxe;
                cachedInteractTargetKind = 0;
                cachedInteractBuiltPiece = null;
                cachedInteractMonster = null;
                cachedInteractShark = null;
                cachedInteractAnimal = null;
                cachedInteractTree = null;

                if (hitCol != null)
                {
                    cachedInteractBuiltPiece = hitCol.GetComponentInParent<BuiltStructurePiece>();
                    if (cachedInteractBuiltPiece != null)
                    {
                        cachedInteractTargetKind = 1;
                    }
                    else
                    {
                        cachedInteractMonster = hitCol.GetComponentInParent<IslandMonsterAI>();
                        if (cachedInteractMonster != null)
                        {
                            cachedInteractTargetKind = 2;
                        }
                        else
                        {
                            cachedInteractShark = hitCol.GetComponentInParent<OceanReefShark>();
                            if (cachedInteractShark != null)
                            {
                                cachedInteractTargetKind = 3;
                            }
                            else if (holdingAxe)
                            {
                                cachedInteractAnimal = hitCol.GetComponentInParent<IslandWildAnimalAI>();
                                if (cachedInteractAnimal != null)
                                {
                                    cachedInteractTargetKind = 4;
                                }
                            }

                            if (cachedInteractTargetKind == 0)
                            {
                                cachedInteractTree = hitCol.GetComponentInParent<ChoppableTree>();
                                if (cachedInteractTree != null)
                                {
                                    cachedInteractTargetKind = 5;
                                }
                            }
                        }
                    }
                }
            }
        }

        // Nishon tirikligini va joriy HP / holat qiymatlarini O(1) tekshirish (0 B GC):
        int effectiveKind = 0;
        Object targetRef = null;
        int curHp = 0;
        int maxHp = 0;
        int extraState = 0;

        switch (cachedInteractTargetKind)
        {
            case 1:
                if (cachedInteractBuiltPiece != null)
                {
                    effectiveKind = 1;
                    targetRef = cachedInteractBuiltPiece;
                    curHp = cachedInteractBuiltPiece.woodRefund;
                    extraState = (int)cachedInteractBuiltPiece.pieceType;
                }
                break;

            case 2:
                if (cachedInteractMonster != null)
                {
                    if (holdingAxe && cachedInteractMonster.currentState != IslandMonsterAI.MonsterState.Dead)
                    {
                        effectiveKind = 2;
                        targetRef = cachedInteractMonster;
                        curHp = cachedInteractMonster.currentHealth;
                        maxHp = cachedInteractMonster.maxHealth;
                        extraState = (cachedInteractMonster.currentState == IslandMonsterAI.MonsterState.HeadlessFrenzy) ? 1 : 0;
                    }
                    else if (!holdingAxe && cachedInteractMonster.IsActiveAndVisible)
                    {
                        effectiveKind = 2;
                        targetRef = cachedInteractMonster;
                    }
                }
                break;

            case 3:
                if (cachedInteractShark != null)
                {
                    effectiveKind = 3;
                    targetRef = cachedInteractShark;
                    curHp = holdingAxe ? cachedInteractShark.sharkHealth : 0;
                }
                break;

            case 4:
                if (holdingAxe && cachedInteractAnimal != null && cachedInteractAnimal.IsAlive)
                {
                    effectiveKind = 4;
                    targetRef = cachedInteractAnimal;
                    curHp = cachedInteractAnimal.currentHealth;
                    maxHp = cachedInteractAnimal.maxHealth;
                    extraState = (int)cachedInteractAnimal.species;
                }
                break;

            case 5:
                if (cachedInteractTree != null)
                {
                    effectiveKind = 5;
                    targetRef = cachedInteractTree;
                    extraState = (holdingAxe && cachedInteractTree.treeSizeTier >= 2) ? 1 : 0;
                }
                break;
        }

        if (effectiveKind == 0)
        {
            cachedPromptKind = 0;
            cachedPromptTargetRef = null;
            cachedPromptVisible = false;
            showInteractText = false;
            return;
        }

        int langId = (int)Loc.CurrentLanguage;
        bool needsTextRebuild =
            effectiveKind != cachedPromptKind ||
            targetRef != cachedPromptTargetRef ||
            holdingAxe != cachedPromptAxeMode ||
            curHp != cachedPromptHp ||
            maxHp != cachedPromptMaxHp ||
            extraState != cachedPromptExtra ||
            langId != cachedPromptLang;

        if (needsTextRebuild)
        {
            cachedPromptKind = effectiveKind;
            cachedPromptTargetRef = targetRef;
            cachedPromptAxeMode = holdingAxe;
            cachedPromptHp = curHp;
            cachedPromptMaxHp = maxHp;
            cachedPromptExtra = extraState;
            cachedPromptLang = langId;
            cachedPromptVisible = true;

            switch (effectiveKind)
            {
                case 1:
                {
                    string pName = IslandBaseBuildingSystem.GetPieceName(cachedInteractBuiltPiece.pieceType);
                    cachedPromptString = Loc.T(
                        $"<color=#7CFC00>♻️ <b>[G]</b> {pName}ni qaytarib olish (+{curHp} Yog'och)</color>",
                        $"<color=#7CFC00>♻️ <b>[G]</b> Dismantle {pName} (+{curHp} Wood)</color>",
                        $"<color=#7CFC00>♻️ <b>[G]</b> Разобрать: {pName} (+{curHp} Дерева)</color>"
                    );
                    break;
                }

                case 2:
                {
                    if (holdingAxe)
                    {
                        if (extraState == 1)
                        {
                            cachedPromptString = Loc.T(
                                "<color=#FF2222><b>⚠️ DIQQAT! Boshsiz maxluq jazavada chopmoqda!</b></color>",
                                "<color=#FF2222><b>⚠️ DANGER! Headless monster is charging in frenzy!</b></color>",
                                "<color=#FF2222><b>⚠️ ОПАСНО! Безголовый монстр в ярости атакует!</b></color>"
                            );
                        }
                        else
                        {
                            cachedPromptString = Loc.T(
                                $"<color=red>[LMB] Maxluqqa Bolta Bilan Zarba Berish ({curHp}/{maxHp} HP)</color>",
                                $"<color=red>[LMB] Strike Monster with Axe ({curHp}/{maxHp} HP)</color>",
                                $"<color=red>[ЛКМ] Ударить монстра топором ({curHp}/{maxHp} HP)</color>"
                            );
                        }
                    }
                    else
                    {
                        cachedPromptString = Loc.T(
                            "<color=red>[!] Xavf! Maxluqqa qarshi Bolta kerak! (Kundadagi boltani oling)</color>",
                            "<color=red>[!] Danger! You need an Axe against the monster! (Take the axe from the stump)</color>",
                            "<color=red>[!] Опасность! Против монстра нужен топор! (Возьмите топор с пня)</color>"
                        );
                    }
                    break;
                }

                case 3:
                {
                    if (holdingAxe)
                    {
                        cachedPromptString = Loc.T(
                            $"<color=#FF4444>🦈 [LMB] Bolta Bilan Akulaga Zarba Berish ({curHp} HP)</color>",
                            $"<color=#FF4444>🦈 [LMB] Strike Shark with Axe ({curHp} HP)</color>",
                            $"<color=#FF4444>🦈 [ЛКМ] Ударить акулу топором ({curHp} HP)</color>"
                        );
                    }
                    else
                    {
                        cachedPromptString = Loc.T(
                            "<color=#FF4444>🦈 ⚠️ Xavfli Akula! Qirg'oqqa suzing yoki bolta oling!</color>",
                            "<color=#FF4444>🦈 ⚠️ Dangerous Shark! Swim to shore or equip your axe!</color>",
                            "<color=#FF4444>🦈 ⚠️ Опасная акула! Плывите к берегу или возьмите топор!</color>"
                        );
                    }
                    break;
                }

                case 4:
                {
                    string animalName = (cachedInteractAnimal.species == IslandWildAnimalAI.AnimalSpecies.WildBoar)
                        ? Loc.T("Yovvoyi To'ng'iz", "Wild Boar", "Дикий Кабан")
                        : Loc.T("Kiyik", "Deer", "Олень");
                    cachedPromptString = Loc.T(
                        $"<color=#FFD700>🏹 [LMB] {animalName}ni Ovlash ({curHp}/{maxHp} HP)</color>",
                        $"<color=#FFD700>🏹 [LMB] Hunt {animalName} ({curHp}/{maxHp} HP)</color>",
                        $"<color=#FFD700>🏹 [ЛКМ] Охотиться на: {animalName} ({curHp}/{maxHp} HP)</color>"
                    );
                    break;
                }

                case 5:
                {
                    if (holdingAxe)
                    {
                        cachedPromptString = (extraState == 1)
                            ? Loc.T("[LMB] Ulkan Daraxtni Chopish", "[LMB] Chop Giant Tree", "[ЛКМ] Рубить гигантское дерево")
                            : Loc.T("[LMB] Daraxtni Chopish", "[LMB] Chop Tree", "[ЛКМ] Рубить дерево");
                    }
                    else
                    {
                        cachedPromptString = Loc.T(
                            "[!] Daraxtni kesish uchun Bolta kerak! (Kundadagi boltani sug'urib oling)",
                            "[!] You need an Axe to chop trees! (Pull the axe out of the stump)",
                            "[!] Чтобы рубить дерево, нужен топор! (Вытащите топор из пня)"
                        );
                    }
                    break;
                }
            }
        }

        showInteractText = cachedPromptVisible;
        if (cachedPromptVisible)
        {
            currentInteractText = cachedPromptString;
        }
    }

    void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    void HandleCursorLock()
    {
        if (IslandDemoMenuManager.IsMenuOpen) return;
        if (IslandMobileControls.IsMobileUIActive || IslandMultiplayerUI.IsOpen)
        {
            if (Cursor.lockState != CursorLockMode.None || !Cursor.visible) LockCursor(false);
            return;
        }

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            LockCursor(false);
        }
        else if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked && heldObject == null)
        {
            LockCursor(true);
        }
    }

    public const int STACK_WOOD = 20;
    public const int STACK_STONE = 20;
    public const int STACK_SPEAR = 10;
    public const int STACK_TRAP = 5;
    public const int STACK_TORCH_ITEM = 10;
    public const int STACK_FOOD_HERB = 10;

    public static int CountStacks(int count, int maxStack)
    {
        if (count <= 0) return 0;
        if (maxStack <= 1) return count;
        return (count + maxStack - 1) / maxStack;
    }

    public int GetBackpackCapacityForLevel(int level)
    {
        switch (Mathf.Clamp(level, 1, 4))
        {
            case 2: return 16;
            case 3: return 20;
            case 4: return 24;
            default: return 12;
        }
    }

    public int GetBackpackCapacity()
    {
        return GetBackpackCapacityForLevel(backpackLevel);
    }

    public int GetNextBackpackUpgradeCost()
    {
        int lv = Mathf.Clamp(backpackLevel, 1, 4);
        if (lv == 1) return 10;
        if (lv == 2) return 20;
        if (lv == 3) return 35;
        return 0;
    }

    public int GetUsedBackpackSlots()
    {
        int used = 0;
        if (hasAxe) used += 1;
        if (IslandWaterBucketSystem.Instance != null && IslandWaterBucketSystem.Instance.hasBucket) used += 1;

        used += CountStacks(woodCount, STACK_WOOD);
        used += CountStacks(stoneCount, STACK_STONE);

        if (IslandWeaponAndCraftSystem.Instance != null)
        {
            used += CountStacks(IslandWeaponAndCraftSystem.Instance.spearCount, STACK_SPEAR);
            used += CountStacks(IslandWeaponAndCraftSystem.Instance.trapCount, STACK_TRAP);
        }
        if (IslandStandingTorchSystem.Instance != null)
        {
            used += CountStacks(IslandStandingTorchSystem.Instance.torchInventoryCount, STACK_TORCH_ITEM);
            used += CountStacks(IslandStandingTorchSystem.Instance.wallTorchInventoryCount, STACK_TORCH_ITEM);
        }

        if (hasTorch) used += 1;
        used += CountStacks(fishCount, STACK_FOOD_HERB);
        if (IslandSurvivalVitals.Instance != null)
        {
            used += CountStacks(IslandSurvivalVitals.Instance.cookedFishCount, STACK_FOOD_HERB);
        }
        used += CountStacks(rawMeatCount, STACK_FOOD_HERB);
        if (IslandSurvivalVitals.Instance != null)
        {
            used += CountStacks(IslandSurvivalVitals.Instance.cookedMeatCount, STACK_FOOD_HERB);
        }
        used += CountStacks(healingHerbs, STACK_FOOD_HERB);

        if (PlayerParachuteSystem.Instance != null && (PlayerParachuteSystem.Instance.hasParachutePacked || PlayerParachuteSystem.Instance.parachuteCount > 0))
        {
            used += 1;
        }
        if (hasFlint) used += 1;
        if (goldCoins > 0) used += 1;

        return used;
    }

    public int GetRemainingBackpackSpace()
    {
        return Mathf.Max(0, GetBackpackCapacity() - GetUsedBackpackSlots());
    }

    public int GetMaxAddableForStack(int currentCount, int maxStack)
    {
        if (maxStack <= 1) return GetRemainingBackpackSpace();
        int partialRoom = (currentCount > 0 && (currentCount % maxStack) != 0)
            ? (maxStack - (currentCount % maxStack))
            : 0;
        return partialRoom + GetRemainingBackpackSpace() * maxStack;
    }

    public bool CanFitStackableItem(int currentCount, int addAmount, int maxStack)
    {
        return addAmount <= 0 || GetMaxAddableForStack(currentCount, maxStack) >= addAmount;
    }

    public bool CanFitInBackpack(int slotsNeeded)
    {
        return slotsNeeded <= 0 || GetRemainingBackpackSpace() >= slotsNeeded;
    }

    public void ShowBackpackFullWarning(int needed = 1)
    {
        if (Time.time < nextBackpackWarnTime) return;
        nextBackpackWarnTime = Time.time + 2.2f;

        int used = GetUsedBackpackSlots();
        int cap = GetBackpackCapacity();
        int free = Mathf.Max(0, cap - used);
        ShowNotification(Loc.T(
            $"<color=#FF7755>🎒 <b>SUMKA KATAKCHALARI TO'LDI ({used}/{cap})!</b></color> Bo'sh katak: {free} ta.\nOqsoqol do'konida <b>[B]</b> Tilla tanga evaziga yangi kataklar oching yoki <b>[Tab]</b> dan ortiqchasini olib tashlang!",
            $"<color=#FF7755>🎒 <b>BACKPACK CELLS FULL ({used}/{cap})!</b></color> Free cells: {free}.\nUnlock more cells with Gold at Elder's Shop <b>[B]</b> or drop items in <b>[Tab]</b>!",
            $"<color=#FF7755>🎒 <b>ЯЧЕЙКИ РЮКЗАКА ПОЛНЫ ({used}/{cap})!</b></color> Свободно ячеек: {free}.\nОткройте больше ячеек за золото в Лавке <b>[B]</b> или выбросьте лишнее в <b>[Tab]</b>!"
        ), 4.0f);
    }

    public void UpgradeBackpackCapacity()
    {
        if (backpackLevel >= 4) return;
        backpackLevel = Mathf.Clamp(backpackLevel + 1, 1, 4);
        int newCap = GetBackpackCapacity();
        int free = GetRemainingBackpackSpace();
        ShowNotification(Loc.T(
            $"<color=#7CFC00>🎒 <b>YANGI KATAKCHALAR OCHILDI (Lv.{backpackLevel})!</b></color>\nOchiq katakchalar: <b>{newCap} ta</b> | Hozir bo'sh: {free} ta katak.",
            $"<color=#7CFC00>🎒 <b>NEW BACKPACK CELLS UNLOCKED (Lv.{backpackLevel})!</b></color>\nUnlocked cells: <b>{newCap}</b> | Free now: {free} cells.",
            $"<color=#7CFC00>🎒 <b>ОТКРЫТЫ НОВЫЕ ЯЧЕЙКИ (Lv.{backpackLevel})!</b></color>\nОткрыто ячеек: <b>{newCap}</b> | Свободно: {free}."
        ), 4.5f);
    }

    public int TryAddResource(CollectibleResource.ResourceType type, int amount, string itemName)
    {
        if (type == CollectibleResource.ResourceType.Flint)
        {
            if (!hasFlint && !CanFitInBackpack(1))
            {
                ShowBackpackFullWarning(1);
                return 0;
            }
            AddResource(type, amount, itemName);
            return amount;
        }

        int curCount = (type == CollectibleResource.ResourceType.Wood) ? woodCount : stoneCount;
        int stackLim = (type == CollectibleResource.ResourceType.Wood) ? STACK_WOOD : STACK_STONE;
        int maxAdd = GetMaxAddableForStack(curCount, stackLim);
        if (maxAdd <= 0)
        {
            ShowBackpackFullWarning(1);
            return 0;
        }

        int added = Mathf.Min(amount, maxAdd);
        AddResource(type, added, itemName);
        if (added < amount)
        {
            ShowBackpackFullWarning(1);
        }
        return added;
    }

    public void AddResource(CollectibleResource.ResourceType type, int amount, string itemName)
    {
        string locName = Loc.TranslateResourceName(itemName);
        if (type == CollectibleResource.ResourceType.Wood)
        {
            woodCount += amount;
            if (!hasTorch)
            {
                hasTorch = true;
                isTorchLit = false;
                torchBurnRemaining = torchMaxBurnSeconds;
                ApplyActiveHotbarSlot();
                ShowNotification(Loc.T(
                    $"<color=#7CFC00>+ {amount} {locName} yig'ildi!</color>\n<color=#FFE082>🪵 Quruq yog'och tayoq olindi — [H] yoki Hotbardan qo'lga olib Chaqmoqtosh bilan [LMB] bosib olov yoqing!</color>",
                    $"<color=#7CFC00>+ {amount} {locName} collected!</color>\n<color=#FFE082>🪵 Dry wooden stick unlocked — equip with [H] and press [LMB] with Flint to spark fire!</color>",
                    $"<color=#7CFC00>+ {amount} {locName} собрано!</color>\n<color=#FFE082>🪵 Сухая палка получена — возьмите [H] и нажмите [ЛКМ] с Кремнем, чтобы высечь огонь!</color>"
                ), 4.8f);
            }
            else
            {
                ShowNotification(Loc.T(
                    $"<color=#7CFC00>+ {amount} {locName} yig'ildi!</color> (Jami: {woodCount} ta)",
                    $"<color=#7CFC00>+ {amount} {locName} collected!</color> (Total: {woodCount})",
                    $"<color=#7CFC00>+ {amount} {locName} собрано!</color> (Всего: {woodCount})"
                ));
            }
        }
        else if (type == CollectibleResource.ResourceType.Stone)
        {
            stoneCount += amount;
            ShowNotification(Loc.T(
                $"<color=#7CFC00>+ {amount} {locName} yig'ildi!</color> (Jami: {stoneCount} ta)",
                $"<color=#7CFC00>+ {amount} {locName} collected!</color> (Total: {stoneCount})",
                $"<color=#7CFC00>+ {amount} {locName} собрано!</color> (Всего: {stoneCount})"
            ));
        }
        else if (type == CollectibleResource.ResourceType.Flint)
        {
            hasFlint = true;
            ShowNotification(Loc.T(
                "<color=#FFD700>🪨 Chaqmoqtosh topildi! Endi [H] bilan yog'ochni qo'lga olib [LMB] bosib uchqun chiqarib olov yoqishingiz mumkin!</color>",
                "<color=#FFD700>🪨 Flint found! Press [H] to hold your wooden stick and [LMB] to strike sparks and light fire!</color>",
                "<color=#FFD700>🪨 Найден Кремень! Возьмите деревянную палку [H] и нажмите [ЛКМ], чтобы высечь огонь!</color>"
            ), 5.0f);
        }

        PlayPickupSound();
    }

    public void ShowNotification(string message, float duration = 2.5f)
    {
        lastNotificationText = Loc.Auto(message);
        notificationTimer = duration;
    }

    public void TriggerScreenBloodFlash()
    {
        screenBloodTimer = 0.85f;
    }

    public void SetInteractionPrompt(string text, float duration = 0.15f)
    {
        currentInteractText = Loc.Auto(text);
        showInteractText = true;
        customPromptTimer = duration;
    }

    public void TakeDamage(int damage)
    {
        if (IslandDreamArenaSystem.IsDreamActive && playerHealth - damage <= 0)
        {
            playerHealth = 1;
            TriggerScreenBloodFlash();
            if (soundSystem != null) soundSystem.PlayHurt();
            IslandDreamArenaSystem.Instance?.OnPlayerDefeatedInDream();
            return;
        }

        playerHealth = Mathf.Max(0, playerHealth - damage);
        TriggerScreenBloodFlash();
        if (soundSystem != null) soundSystem.PlayHurt();
        if (playerHealth <= 0)
        {
            ShowNotification(Loc.T(
                "<color=red>💀 Siz halok bo'ldingiz!</color>",
                "<color=red>💀 You died!</color>",
                "<color=red>💀 Вы погибли!</color>"
            ), 4f);
            IslandDemoMenuManager.ShowGameOver();
        }
    }

    public void PlayPickupSound()
    {
        if (audioSource != null)
        {
            AudioClip clip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Pickup.ogg")
                          ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HitSound.wav");
            if (clip != null)
            {
                audioSource.pitch = Random.Range(0.96f, 1.08f);
                audioSource.PlayOneShot(clip, 0.8f * IslandDemoMenuManager.SfxVolume);
            }
        }
    }

    private GUIStyle cachedOxStyle, cachedInteractStyle, cachedNotifStyle, cachedTitleStyle, cachedResStyle, cachedHpStyle, cachedTimeStyle, cachedHelpStyle;
    private GUIStyle cachedHotbarIconStyle, cachedHotbarNumStyle, cachedHotbarBadgeStyle, cachedHotbarTitleStyle;
    private readonly System.Collections.Generic.List<HotbarSlotItem> reusableHotbarList = new System.Collections.Generic.List<HotbarSlotItem>(12);

    private void EnsureGuiStyles()
    {
        if (cachedOxStyle != null && cachedHotbarTitleStyle != null) return;
        cachedOxStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 13, fontStyle = FontStyle.Bold };
        cachedOxStyle.normal.textColor = Color.white;

        cachedInteractStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 17, fontStyle = FontStyle.Bold };
        cachedInteractStyle.normal.textColor = new Color(1f, 0.92f, 0.25f);

        cachedNotifStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 16, fontStyle = FontStyle.Bold, wordWrap = true, richText = true };
        cachedNotifStyle.normal.textColor = Color.white;

        cachedTitleStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
        cachedTitleStyle.normal.textColor = new Color(0.95f, 0.85f, 0.65f);

        cachedResStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
        cachedResStyle.normal.textColor = Color.white;

        cachedHpStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Normal };
        cachedHpStyle.normal.textColor = new Color(1f, 0.45f, 0.45f);

        cachedTimeStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold };

        cachedHelpStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Normal };
        cachedHelpStyle.normal.textColor = new Color(1f, 1f, 1f, 0.85f);

        cachedHotbarIconStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 23 };
        cachedHotbarNumStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold };
        cachedHotbarBadgeStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 10,
            fontStyle = FontStyle.Bold
        };
        cachedHotbarTitleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 12, fontStyle = FontStyle.Bold };
        cachedHotbarTitleStyle.normal.textColor = new Color(0.92f, 0.82f, 0.56f);
    }

    // =========================================================================
    // TEZKOR USKUNALAR PANELI VA DINAMIK INVENTAR (Dynamic Hotbar & Mouse Scroll)
    // =========================================================================

    /// <summary>
    /// O'yinchining yonida REAL MAVJUD bo'lgan barcha buyumlarni dinamik to'plash.
    /// Faqat bor narsalar (soni > 0) ko'rinadi, yo'q narsalar aslo ko'rsatilmaydi!
    /// </summary>
    public System.Collections.Generic.List<HotbarSlotItem> GetActiveHotbarItems()
    {
        reusableHotbarList.Clear();
        var list = reusableHotbarList;

        // 1. Omon Qolish Boltasi (faqat haqiqatda mavjud bo'lsa):
        if (hasAxe)
        {
            list.Add(new HotbarSlotItem
            {
                type = HotbarItemType.Axe,
                name = Loc.T("Omon Qolish Boltasi", "Survival Axe", "Топор выживания"),
                icon = "🪓",
                count = 1,
                countStr = "1",
                description = ""
            });
        }

        // 1.5. Jangovar Nayza (faqat sumkada nayza mavjud bo'lsa):
        if (IslandWeaponAndCraftSystem.Instance != null && IslandWeaponAndCraftSystem.Instance.spearCount > 0)
        {
            int spCount = IslandWeaponAndCraftSystem.Instance.spearCount;
            list.Add(new HotbarSlotItem
            {
                type = HotbarItemType.Spear,
                name = Loc.T("Jangovar Nayza", "Combat Spear", "Боевое копьё"),
                icon = "🔱",
                count = spCount,
                countStr = spCount.ToString(),
                description = ""
            });
        }

        // 2. Yorituvchi Yog'och Mash'ala (yoniq yoki o'chiq yog'och):
        if (hasTorch)
        {
            RefreshCachedTorchStrings();
            list.Add(new HotbarSlotItem
            {
                type = HotbarItemType.Torch,
                name = isTorchLit
                    ? Loc.T("Yonayotgan Mash'ala", "Burning Torch", "Горящий факел")
                    : Loc.T("Quruq Yog'och Mash'ala", "Unlit Wooden Torch", "Потухший факел"),
                icon = isTorchLit ? "🔥" : "🪵",
                count = 1,
                countStr = cachedTorchBadgeText,
                description = ""
            });
        }

        // 2.5. Qo'riqlash Mash'alasi (Orol chetlariga va lager atrofiga o'rnatish):
        if (IslandStandingTorchSystem.Instance != null && IslandStandingTorchSystem.Instance.torchInventoryCount > 0)
        {
            int stCount = IslandStandingTorchSystem.Instance.torchInventoryCount;
            list.Add(new HotbarSlotItem
            {
                type = HotbarItemType.StandingTorch,
                name = Loc.T("Qo'riqlash Mash'alasi", "Standing Torch", "Сторожевой факел"),
                icon = "🏮",
                count = stCount,
                countStr = stCount.ToString(),
                description = ""
            });
        }

        // 2.6. Kichik Devor Mash'alasi (Uy devori va chetlariga yopishtirish):
        if (IslandStandingTorchSystem.Instance != null && IslandStandingTorchSystem.Instance.wallTorchInventoryCount > 0)
        {
            int wtCount = IslandStandingTorchSystem.Instance.wallTorchInventoryCount;
            list.Add(new HotbarSlotItem
            {
                type = HotbarItemType.WallTorch,
                name = Loc.T("Kichik Devor Mash'alasi", "Wall Torch", "Настенный факел"),
                icon = "🕯️",
                count = wtCount,
                countStr = wtCount.ToString(),
                description = ""
            });
        }

        // 3. Baliq (faqat soni > 0 bo'lsa):
        if (fishCount > 0)
        {
            list.Add(new HotbarSlotItem
            {
                type = HotbarItemType.Fish,
                name = Loc.T("Baliq", "Fish", "Рыба"),
                icon = "🐟",
                count = fishCount,
                countStr = fishCount.ToString(),
                description = ""
            });
        }

        // 7. Suv Chelagi:
        bool bucketOwned = (IslandWaterBucketSystem.Instance != null && IslandWaterBucketSystem.Instance.hasBucket);
        if (bucketOwned)
        {
            list.Add(new HotbarSlotItem
            {
                type = HotbarItemType.Bucket,
                name = Loc.T("Suv Chelagi", "Water Bucket", "Ведро воды"),
                icon = "🪣",
                count = IslandWaterBucketSystem.Instance.waterCharges,
                countStr = $"{IslandWaterBucketSystem.Instance.waterCharges}/{IslandWaterBucketSystem.Instance.maxWaterCharges}",
                description = ""
            });
        }

        // 8. Bo'sh Qo'llar (erkin harakatlanish uchun oxirgi slot):
        list.Add(new HotbarSlotItem
        {
            type = HotbarItemType.EmptyHand,
            name = Loc.T("Bo'sh Qo'llar", "Empty Hands", "Пустые руки"),
            icon = "✋",
            count = 0,
            countStr = "",
            description = ""
        });

        return list;
    }

    public void HandleHotbarScrollInput()
    {
        if (IslandBaseBuildingSystem.IsBuildMode || IslandDreamArenaSystem.IsDreamActive || IslandHotAirBalloon.IsPlayerFlying) return;
        var items = GetActiveHotbarItems();
        if (items.Count == 0) return;

        // 1. Sichqoncha dumalog'i (Mouse ScrollWheel):
        float scroll = Input.GetAxis("Mouse ScrollWheel");
        if (scroll > 0.005f)
        {
            CycleHotbarSlot(-1);
        }
        else if (scroll < -0.005f)
        {
            CycleHotbarSlot(1);
        }

        // 2. Raqamli tugmalar [1] .. [items.Count]:
        if (Input.GetKeyDown(KeyCode.Alpha1) && items.Count >= 1) SelectHotbarSlot(0);
        else if (Input.GetKeyDown(KeyCode.Alpha2) && items.Count >= 2) SelectHotbarSlot(1);
        else if (Input.GetKeyDown(KeyCode.Alpha3) && items.Count >= 3) SelectHotbarSlot(2);
        else if (Input.GetKeyDown(KeyCode.Alpha4) && items.Count >= 4) SelectHotbarSlot(3);
        else if (Input.GetKeyDown(KeyCode.Alpha5) && items.Count >= 5) SelectHotbarSlot(4);
        else if (Input.GetKeyDown(KeyCode.Alpha6) && items.Count >= 6) SelectHotbarSlot(5);
        else if (Input.GetKeyDown(KeyCode.Alpha7) && items.Count >= 7) SelectHotbarSlot(6);
        else if (Input.GetKeyDown(KeyCode.Alpha8) && items.Count >= 8) SelectHotbarSlot(7);
        else if (Input.GetKeyDown(KeyCode.Alpha9) && items.Count >= 9) SelectHotbarSlot(8);

        // 3. Qo'lda ushlab turilgan narsalardan foydalanish (LMB - Chap tugma yoki Mobil Zarba):
        bool isMapOpen = (IslandWorldMap.Instance != null && IslandWorldMap.IsMapOpen);
        bool hotbarPrimaryClick = IslandMobileControls.IsMobileUIActive
            ? IslandMobileControls.ConsumePrimarySpear()
            : (Input.GetMouseButtonDown(0) && !Cursor.visible);
        if (hotbarPrimaryClick && !isMapOpen && !IslandMultiplayerUI.IsOpen)
        {
            int safeIdx = Mathf.Clamp(activeHotbarIndex, 0, items.Count - 1);
            var curItem = items[safeIdx];
            if (curItem.type == HotbarItemType.Spear && !isThrustingSpear && !isSwingingAxe &&
                IslandWeaponAndCraftSystem.Instance != null && IslandWeaponAndCraftSystem.Instance.spearCount > 0)
            {
                StartCoroutine(SpearThrustRoutine());
            }
            else if (curItem.type == HotbarItemType.Torch && hasTorch && !isTorchLit && !isStrikingFlint)
            {
                TryIgniteHeldTorchWithFlint();
            }
            else if (curItem.type == HotbarItemType.StandingTorch && IslandStandingTorchSystem.Instance != null && IslandStandingTorchSystem.Instance.torchInventoryCount > 0)
            {
                IslandStandingTorchSystem.Instance.TryPlaceStandingTorchInFront();
            }
            else if (curItem.type == HotbarItemType.WallTorch && IslandStandingTorchSystem.Instance != null && IslandStandingTorchSystem.Instance.wallTorchInventoryCount > 0)
            {
                IslandStandingTorchSystem.Instance.TryPlaceWallTorchOnTarget();
            }
            else if (curItem.type == HotbarItemType.Fish && fishCount > 0)
            {
                EatHeldFish();
            }
        }
    }

    public void CycleHotbarSlot(int delta)
    {
        var items = GetActiveHotbarItems();
        if (items.Count == 0) return;
        int newIdx = (activeHotbarIndex + delta) % items.Count;
        if (newIdx < 0) newIdx += items.Count;
        SelectHotbarSlot(newIdx);
    }

    public void SelectHotbarSlot(int idx)
    {
        var items = GetActiveHotbarItems();
        if (items.Count == 0) return;
        activeHotbarIndex = Mathf.Clamp(idx, 0, items.Count - 1);
        ApplyActiveHotbarSlot();
    }

    public HotbarItemType GetCurrentHotbarItemType()
    {
        var items = GetActiveHotbarItems();
        if (items.Count == 0) return HotbarItemType.EmptyHand;
        int idx = Mathf.Clamp(activeHotbarIndex, 0, items.Count - 1);
        return items[idx].type;
    }

    public void SelectHotbarItemType(HotbarItemType targetType)
    {
        var items = GetActiveHotbarItems();
        if (items.Count == 0) return;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].type == targetType)
            {
                SelectHotbarSlot(i);
                return;
            }
        }
        SelectHotbarSlot(items.Count - 1);
    }

    public void ApplyActiveHotbarSlot()
    {
        var items = GetActiveHotbarItems();
        if (items.Count == 0) return;
        activeHotbarIndex = Mathf.Clamp(activeHotbarIndex, 0, items.Count - 1);
        var activeItem = items[activeHotbarIndex];

        // Kema shturvali, Tush rejimi yoki Havo sharida uchishda qo'ldagi buyumlarni yashirish:
        bool hideAllHeld = (ShipFloatingPhysics.Instance != null && ShipFloatingPhysics.Instance.isPlayerSteering) ||
                           IslandDreamArenaSystem.IsDreamActive ||
                           IslandHotAirBalloon.IsPlayerFlying;
        if (hideAllHeld)
        {
            if (survivalAxeObj != null) survivalAxeObj.SetActive(false);
            if (heldSpearVisual != null) heldSpearVisual.SetActive(false);
            isHoldingTorch = false;
            if (torchObj != null) torchObj.SetActive(false);
            if (heldFishVisual != null) heldFishVisual.SetActive(false);
            IslandWaterBucketSystem.Instance?.SetHoldingBucket(false);
            if (heldObject != null) heldObject = null;
            return;
        }

        // 1. Bolta holati:
        if (activeItem.type == HotbarItemType.Axe && hasAxe)
        {
            if (survivalAxeObj == null)
            {
                survivalAxeObj = SurvivalAxe.CreateSurvivalAxeObject();
                EquipAxeToHand(survivalAxeObj);
            }
            else
            {
                survivalAxeObj.SetActive(true);
                heldObject = survivalAxeObj;
            }
        }
        else
        {
            if (survivalAxeObj != null) survivalAxeObj.SetActive(false);
            if (heldObject == survivalAxeObj) heldObject = null;
        }

        // 1.5. Qo'ldagi haqiqiy nayza vizuali:
        EnsureHeldSpearVisual();
        if (heldSpearVisual != null)
        {
            bool hasSpear = (IslandWeaponAndCraftSystem.Instance != null && IslandWeaponAndCraftSystem.Instance.spearCount > 0);
            heldSpearVisual.SetActive(activeItem.type == HotbarItemType.Spear && hasSpear);
        }

        // 2. Mash'ala / Qo'riqlash Mash'alasi / Kichik Devor Mash'alasi holati:
        // O'chiq yog'och mash'ala ham qo'lda ko'rinib turadi, lekin faqat olovi YONIQ bo'lgandagina yoritadi va maxluqlarni qo'rqitadi!
        bool showHandTorchStick = (activeItem.type == HotbarItemType.Torch && hasTorch);
        bool showStandingTorchInHand = (activeItem.type == HotbarItemType.StandingTorch && IslandStandingTorchSystem.Instance != null && IslandStandingTorchSystem.Instance.torchInventoryCount > 0);
        bool showWallTorchInHand = (activeItem.type == HotbarItemType.WallTorch && IslandStandingTorchSystem.Instance != null && IslandStandingTorchSystem.Instance.wallTorchInventoryCount > 0);
        if (showHandTorchStick || showStandingTorchInHand || showWallTorchInHand)
        {
            if (torchObj == null) BuildVisualTorch();
            if (torchObj != null) torchObj.SetActive(true);
            SyncTorchVisualFlameState();
            isHoldingTorch = showStandingTorchInHand || showWallTorchInHand || (showHandTorchStick && isTorchLit);
        }
        else
        {
            isHoldingTorch = false;
            if (torchObj != null && !isStrikingFlint) torchObj.SetActive(false);
        }

        // 3. Qo'ldagi baliq vizuali:
        EnsureHeldFishVisual();
        if (heldFishVisual != null)
        {
            heldFishVisual.SetActive(activeItem.type == HotbarItemType.Fish && fishCount > 0);
        }

        // 3.5. Suv chelagi faqat hotbarda tanlanganda qo'lda ko'rinadi (bo'lmasa sumkada saqlanadi):
        if (IslandWaterBucketSystem.Instance != null && !IslandWaterBucketSystem.Instance.IsPouringAnim)
        {
            bool holdBucket = (activeItem.type == HotbarItemType.Bucket && IslandWaterBucketSystem.Instance.hasBucket);
            IslandWaterBucketSystem.Instance.SetHoldingBucket(holdBucket);
        }

        // 4. Birinchi shaxs buyum ushlash nuqtasini tekshirish (qo'lsiz, faqat buyumlar):
        EnsureFirstPersonHandVisual();
    }

    private void EatHeldFish()
    {
        if (fishCount <= 0) return;
        fishCount--;
        int healAmount = 35;
        playerHealth = Mathf.Min(maxPlayerHealth, playerHealth + healAmount);
        if (IslandSurvivalVitals.Instance != null)
        {
            IslandSurvivalVitals.Instance.hunger = Mathf.Min(100f, IslandSurvivalVitals.Instance.hunger + 35f);
        }
        if (soundSystem != null)
        {
            soundSystem.PlayEatFish();
        }
        else if (audioSource != null)
        {
            AudioClip eatSfx = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_EatFish.ogg")
                            ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/LandSound.wav");
            if (eatSfx != null) audioSource.PlayOneShot(eatSfx, 1.0f * IslandDemoMenuManager.SfxVolume);
        }
        ShowNotification(Loc.T(
            $"🐟 <color=#7CFC00>Baliq tanovul qilindi (+{healAmount} HP)!</color> Jon: {playerHealth}/{maxPlayerHealth}",
            $"🐟 <color=#7CFC00>Ate fish (+{healAmount} HP)!</color> Health: {playerHealth}/{maxPlayerHealth}",
            $"🐟 <color=#7CFC00>Съедена рыба (+{healAmount} HP)!</color> Здоровье: {playerHealth}/{maxPlayerHealth}"
        ), 3.0f);
        ApplyActiveHotbarSlot();
    }

    public void TriggerArmThrowAnimation()
    {
        if (!isSwingingAxe && !isThrustingSpear && !isThrowingArm && holdPoint != null)
        {
            StartCoroutine(ArmThrowRoutine());
        }
    }

    private IEnumerator ArmThrowRoutine()
    {
        isThrowingArm = true;
        Vector3 defaultPos = baseHoldPointLocalPos;
        Quaternion defaultRot = Quaternion.identity;
        float dur = 0.24f;
        float elapsed = 0f;

        while (elapsed < dur)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / dur;
            float arc = (t < 0.35f)
                ? -Mathf.Sin((t / 0.35f) * Mathf.PI * 0.5f) * 0.14f
                : Mathf.Sin(((t - 0.35f) / 0.65f) * Mathf.PI) * 0.28f;

            holdPoint.localPosition = defaultPos + new Vector3(0f, 0.04f * arc, arc);
            holdPoint.localRotation = defaultRot * Quaternion.Euler(-22f * arc * 3f, 0f, 0f);
            yield return null;
        }

        holdPoint.localPosition = defaultPos;
        holdPoint.localRotation = defaultRot;
        isThrowingArm = false;
    }

    private IEnumerator SpearThrustRoutine()
    {
        if (cameraTransform == null || holdPoint == null) yield break;
        isThrustingSpear = true;

        float dur = 0.26f;
        float elapsed = 0f;
        Vector3 defaultPos = baseHoldPointLocalPos;
        Quaternion defaultRot = Quaternion.identity;
        bool hasHit = false;

        while (elapsed < dur)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / dur);

            float thrustZ;
            if (t < 0.25f)
            {
                // 1. Orqaga tortilish:
                float p = t / 0.25f;
                thrustZ = Mathf.Lerp(0f, -0.10f, p);
            }
            else if (t < 0.52f)
            {
                // 2. Oldinga tezkor nayza sanchish:
                float p = (t - 0.25f) / 0.27f;
                thrustZ = Mathf.Lerp(-0.10f, 0.38f, Mathf.Pow(p, 1.4f));
            }
            else
            {
                // 3. Qaytish:
                float p = (t - 0.52f) / 0.48f;
                thrustZ = Mathf.Lerp(0.38f, 0f, Mathf.SmoothStep(0f, 1f, p));
            }

            holdPoint.localPosition = defaultPos + new Vector3(-0.04f * Mathf.Max(0f, thrustZ), 0.02f * Mathf.Max(0f, thrustZ), thrustZ);
            holdPoint.localRotation = defaultRot * Quaternion.Euler(10f * Mathf.Max(0f, thrustZ), 0f, 0f);

            if (!hasHit && t >= 0.42f)
            {
                hasHit = true;
                Ray ray = new Ray(cameraTransform.position, cameraTransform.forward);
                if (Physics.Raycast(ray, out RaycastHit hit, 3.8f, ~0, QueryTriggerInteraction.Collide))
                {
                    IslandMonsterAI monster = hit.collider.GetComponentInParent<IslandMonsterAI>();
                    if (monster != null && monster.currentState != IslandMonsterAI.MonsterState.Dead)
                    {
                        monster.TakeDamage(45 + axeBonusDamage, hit.point, hit.normal);
                        IslandSurvivalVitals.NotifyCombatEvent(0.90f);
                        TriggerScreenBloodFlash();
                    }
                    else
                    {
                        IslandWildAnimalAI wildAnimal = hit.collider.GetComponentInParent<IslandWildAnimalAI>();
                        if (wildAnimal != null && wildAnimal.IsAlive)
                        {
                            wildAnimal.TakeDamage(50 + axeBonusDamage, hit.point, hit.normal, this);
                        }
                        else
                        {
                            OceanReefShark shark = hit.collider.GetComponentInParent<OceanReefShark>();
                            if (shark != null)
                            {
                                shark.TakeAxeHit(55 + axeBonusDamage, this);
                            }
                            else
                            {
                                SwimmingFish fish = hit.collider.GetComponentInParent<SwimmingFish>();
                                if (fish != null)
                                {
                                    fish.Catch(this);
                                }
                            }
                        }
                    }
                }
                else
                {
                    // Qirg'oqdan yoki suv ostidan yaqin suzayotgan baliqni nayza bilan tutish:
                    SwimmingFish nearFish = SwimmingFish.FindClosestFish(cameraTransform.position + cameraTransform.forward * 2.2f, 2.8f);
                    if (nearFish != null)
                    {
                        nearFish.Catch(this);
                    }
                }
            }

            yield return null;
        }

        holdPoint.localPosition = defaultPos;
        holdPoint.localRotation = defaultRot;
        isThrustingSpear = false;
    }

    // =========================================================================
    // BIRINCHI SHAXS BUYUM USHLASH NUQTASI (Qo'llar yashirin — faqat buyumlar ko'rinadi)
    // =========================================================================

    public void EnsureFirstPersonHandVisual()
    {
        if (cameraTransform == null) return;

        Camera cam = cameraTransform.GetComponent<Camera>();
        if (cam != null && cam.nearClipPlane > 0.05f)
        {
            cam.nearClipPlane = 0.05f;
        }

        // holdPoint doimo to'g'ridan-to'g'ri cameraTransform ga bog'langan va aniq 1-shaxs ko'rish zonasida bo'lishi:
        if (holdPoint == null)
        {
            Transform existingHp = cameraTransform.Find("HoldPoint");
            if (existingHp != null)
            {
                holdPoint = existingHp;
            }
            else
            {
                GameObject hp = new GameObject("HoldPoint");
                holdPoint = hp.transform;
            }
        }

        if (holdPoint.parent != cameraTransform)
        {
            holdPoint.SetParent(cameraTransform, false);
            holdPoint.localPosition = baseHoldPointLocalPos;
            holdPoint.localRotation = Quaternion.identity;
            holdPoint.localScale = Vector3.one;
        }

        // O'yinchining 1-shaxs qo'l/bilak obyektlarini butunlay olib tashlash (faqat ushlangan buyumlar ko'rinadi):
        if (firstPersonHandArmObj != null)
        {
            if (Application.isPlaying) Destroy(firstPersonHandArmObj);
            else DestroyImmediate(firstPersonHandArmObj);
            firstPersonHandArmObj = null;
        }

        string[] legacyArmNames = new string[] { "FirstPerson_RealRiggedArms", "FirstPerson_TacticalHandArm" };
        foreach (string armName in legacyArmNames)
        {
            Transform leftover = cameraTransform.Find(armName);
            if (leftover != null)
            {
                if (Application.isPlaying) Destroy(leftover.gameObject);
                else DestroyImmediate(leftover.gameObject);
            }
        }
    }

    public static Transform FindDeepChild(Transform parent, string name)
    {
        if (parent == null || string.IsNullOrEmpty(name)) return null;
        Transform result = parent.Find(name);
        if (result != null) return result;
        for (int i = 0; i < parent.childCount; i++)
        {
            result = FindDeepChild(parent.GetChild(i), name);
            if (result != null) return result;
        }
        return null;
    }

    public void UpdateFirstPersonHandPose()
    {
        if (holdPoint == null || cameraTransform == null) return;

        // Kema shturvalini boshqarayotganda ushlangan buyumlar shturvalni to'smaydi:
        bool isSteering = ShipFloatingPhysics.Instance != null && ShipFloatingPhysics.Instance.isPlayerSteering;
        if (isSteering) return;

        // Nafas olish va yurish chayqalishi:
        float breathe = Mathf.Sin(Time.time * 2.2f) * 0.005f;
        float isMoving = (controller != null && controller.velocity.sqrMagnitude > 0.2f && isGrounded) ? 1f : 0f;
        float walkBobX = Mathf.Sin(Time.time * 8.5f) * 0.012f * isMoving;
        float walkBobY = Mathf.Abs(Mathf.Cos(Time.time * 8.5f)) * 0.010f * isMoving;
        Vector3 bobOffset = new Vector3(walkBobX, breathe - walkBobY, 0f);

        if (!isSwingingAxe && !isThrustingSpear && !isThrowingArm)
        {
            holdPoint.localPosition = Vector3.Lerp(holdPoint.localPosition, baseHoldPointLocalPos + bobOffset, Time.deltaTime * 12f);
            holdPoint.localRotation = Quaternion.Slerp(holdPoint.localRotation, Quaternion.identity, Time.deltaTime * 12f);
        }

        if (torchObj != null && torchObj.activeSelf && !isStrikingFlint)
        {
            torchObj.transform.localPosition = Vector3.Lerp(torchObj.transform.localPosition, baseTorchLocalPos + bobOffset, Time.deltaTime * 12f);
            Quaternion targetTorchRot = Quaternion.Euler(14f + bobOffset.y * 120f, -10f + bobOffset.x * 90f, 8f);
            torchObj.transform.localRotation = Quaternion.Slerp(torchObj.transform.localRotation, targetTorchRot, Time.deltaTime * 10f);
        }
    }

    private Texture2D hbAxeIcon, hbSpearIcon, hbTorchIcon, hbFishIcon, hbBucketIcon, hbHandIcon, hbWoodIcon, hbStoneIcon, hbCoinIcon;
    private bool hotbarIconsLoaded = false;

    private void EnsureHotbarIcons()
    {
        if (hotbarIconsLoaded) return;
        hotbarIconsLoaded = true;
        hbAxeIcon = Resources.Load<Texture2D>("ShopIcons/icon_axe");
        hbSpearIcon = Resources.Load<Texture2D>("ShopIcons/icon_spear");
        hbTorchIcon = Resources.Load<Texture2D>("ShopIcons/icon_torch");
        hbFishIcon = Resources.Load<Texture2D>("ShopIcons/icon_fish");
        hbBucketIcon = Resources.Load<Texture2D>("ShopIcons/icon_bucket");
        hbHandIcon = Resources.Load<Texture2D>("ShopIcons/icon_hand");
        hbWoodIcon = Resources.Load<Texture2D>("ShopIcons/icon_wood");
        hbStoneIcon = Resources.Load<Texture2D>("ShopIcons/icon_stone");
        hbCoinIcon = Resources.Load<Texture2D>("ShopIcons/icon_coin");
    }

    private Texture2D GetHotbarIconTex(HotbarItemType type)
    {
        switch (type)
        {
            case HotbarItemType.Axe: return hbAxeIcon;
            case HotbarItemType.Spear: return hbSpearIcon;
            case HotbarItemType.Torch: return hbTorchIcon;
            case HotbarItemType.StandingTorch: return hbTorchIcon;
            case HotbarItemType.WallTorch: return hbTorchIcon;
            case HotbarItemType.Fish: return hbFishIcon;
            case HotbarItemType.Bucket: return hbBucketIcon;
            default: return hbHandIcon;
        }
    }

    private void EnsureHeldSpearVisual()
    {
        if (heldSpearVisual != null || holdPoint == null) return;
        heldSpearVisual = IslandWeaponAndCraftSystem.CreateRealSpearObject("Held_Spear_Visual", 1.65f);
        heldSpearVisual.transform.SetParent(holdPoint, false);
        heldSpearVisual.transform.localPosition = new Vector3(0.03f, -0.02f, 0.22f);
        heldSpearVisual.transform.localRotation = Quaternion.Euler(-8f, -6f, 0f);
        heldSpearVisual.transform.localScale = Vector3.one;
        heldSpearVisual.SetActive(false);
    }

    private void EnsureHeldFishVisual()
    {
        if (heldFishVisual != null || holdPoint == null) return;

        GameObject realFish = SwimmingFish.CreateRealFishVisual(null, 0.36f, Color.white);
        if (realFish != null)
        {
            heldFishVisual = new GameObject("Held_Fish_Visual");
            heldFishVisual.transform.SetParent(holdPoint, false);
            heldFishVisual.transform.localPosition = new Vector3(0f, 0.02f, 0.08f);
            heldFishVisual.transform.localRotation = Quaternion.Euler(10f, -65f, 15f);
            heldFishVisual.transform.localScale = Vector3.one;
            realFish.transform.SetParent(heldFishVisual.transform, false);
            heldFishVisual.SetActive(false);
            return;
        }

        // Fallback agar Fish.fbx topilmasa:
        heldFishVisual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        heldFishVisual.name = "Held_Fish_Visual";
        heldFishVisual.transform.SetParent(holdPoint, false);
        heldFishVisual.transform.localPosition = new Vector3(0f, 0.04f, 0.06f);
        heldFishVisual.transform.localScale = new Vector3(0.10f, 0.24f, 0.06f);
        heldFishVisual.transform.localRotation = Quaternion.Euler(85f, -30f, 0f);

        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(s);
        mat.color = new Color(0.35f, 0.65f, 0.85f);
        heldFishVisual.GetComponent<Renderer>().sharedMaterial = mat;
        Collider c = heldFishVisual.GetComponent<Collider>();
        if (c != null) Destroy(c);
        heldFishVisual.SetActive(false);
    }

    private void DrawHotbarHUD()
    {
        EnsureHotbarIcons();
        var items = GetActiveHotbarItems();
        int slotCount = items.Count;
        if (slotCount == 0) return;

        activeHotbarIndex = Mathf.Clamp(activeHotbarIndex, 0, slotCount - 1);

        bool isMobileUi = IslandMobileControls.IsMobileUIActive;
        float slotSize = isMobileUi ? Mathf.Clamp(Screen.height * 0.082f, 58f, 82f) : 62f;
        float gap = isMobileUi ? 10f : 8f;
        float totalW = slotCount * slotSize + (slotCount - 1) * gap;
        float startX = (Screen.width - totalW) * 0.5f;
        float startY = Screen.height - slotSize - (isMobileUi ? 16f : 24f);

        Color prevCol = GUI.color;

        // Orqa umumiy mat qora taglik:
        Rect trayRect = new Rect(startX - 8f, startY - 6f, totalW + 16f, slotSize + 12f);
        if (isMobileUi) IslandMobileControls.RegisterExternalTouchRect(trayRect);
        GUI.color = new Color(0.04f, 0.05f, 0.07f, 0.62f);
        GUI.DrawTexture(trayRect, Texture2D.whiteTexture);
        GUI.color = new Color(0.55f, 0.43f, 0.24f, 0.40f);
        GUI.DrawTexture(new Rect(trayRect.x, trayRect.y, trayRect.width, 1f), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(trayRect.x, trayRect.yMax - 1f, trayRect.width, 1f), Texture2D.whiteTexture);

        for (int i = 0; i < slotCount; i++)
        {
            Rect sRect = new Rect(startX + i * (slotSize + gap), startY, slotSize, slotSize);
            if (isMobileUi && IslandMobileControls.WasRectTapped(sRect))
            {
                SelectHotbarSlot(i);
            }
            bool isActive = (i == activeHotbarIndex);
            var item = items[i];

            // 1. Slot foni (realistik qorong'u tosh/charm palitrasi):
            GUI.color = isActive ? new Color(0.18f, 0.14f, 0.08f, 0.94f) : new Color(0.08f, 0.10f, 0.13f, 0.88f);
            GUI.DrawTexture(sRect, Texture2D.whiteTexture);

            // 2. Nozik ramka va faol oltin-bronza tagchiziq:
            GUI.color = isActive ? new Color(0.88f, 0.66f, 0.28f, 0.96f) : new Color(0.30f, 0.34f, 0.39f, 0.58f);
            float borderThick = isActive ? 1.8f : 1.0f;
            GUI.DrawTexture(new Rect(sRect.x, sRect.y, sRect.width, borderThick), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(sRect.x, sRect.yMax - borderThick, sRect.width, borderThick), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(sRect.x, sRect.y, borderThick, sRect.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(sRect.xMax - borderThick, sRect.y, borderThick, sRect.height), Texture2D.whiteTexture);

            if (isActive)
            {
                GUI.color = new Color(0.95f, 0.72f, 0.25f, 1.0f);
                GUI.DrawTexture(new Rect(sRect.x + 2f, sRect.yMax - 4f, sRect.width - 4f, 3f), Texture2D.whiteTexture);
            }

            // 3. Realistik 256px buyum rasmi:
            Texture2D iconTex = GetHotbarIconTex(item.type);
            if (iconTex != null)
            {
                GUI.color = isActive ? Color.white : new Color(0.86f, 0.88f, 0.90f, 0.92f);
                Rect iconRect = new Rect(sRect.x + 7f, sRect.y + 7f, sRect.width - 14f, sRect.height - 14f);
                GUI.DrawTexture(iconRect, iconTex, ScaleMode.ScaleToFit, true);
            }
            else
            {
                GUI.color = Color.white;
                GUI.Label(new Rect(sRect.x, sRect.y + 3f, sRect.width, sRect.height - 8f), item.icon, cachedHotbarIconStyle);
            }

            // 4. Raqam [1]..[N] (Yuqori chap burchak, faqat kompyuterda):
            if (!isMobileUi)
            {
                GUI.color = isActive ? new Color(0.95f, 0.80f, 0.42f, 1f) : new Color(0.70f, 0.72f, 0.75f, 0.85f);
                GUI.Label(new Rect(sRect.x + 4f, sRect.y + 2f, 22f, 16f), (i + 1).ToString(), cachedHotbarNumStyle);
            }

            // 5. Miqdor / Holat badge (faqat kerakli joyda):
            string badgeTxt = null;
            if (item.type == HotbarItemType.Torch)
            {
                RefreshCachedTorchStrings();
                badgeTxt = cachedTorchBadgeText;
            }
            else if (item.type == HotbarItemType.Spear || item.type == HotbarItemType.StandingTorch || item.type == HotbarItemType.WallTorch || item.type == HotbarItemType.Fish || item.type == HotbarItemType.Bucket)
            {
                badgeTxt = item.countStr;
            }

            if (!string.IsNullOrEmpty(badgeTxt))
            {
                cachedHotbarBadgeStyle.normal.textColor = (item.type == HotbarItemType.Torch)
                    ? (isTorchLit ? new Color(1.0f, 0.78f, 0.25f) : new Color(0.82f, 0.74f, 0.62f))
                    : new Color(0.94f, 0.92f, 0.86f);

                float badgeW = Mathf.Max(18f, badgeTxt.Length * 7.2f + 6f);
                float badgeH = 15f;
                Rect badgeRect = new Rect(sRect.xMax - badgeW - 3f, sRect.yMax - badgeH - 4f, badgeW, badgeH);

                GUI.color = new Color(0.05f, 0.06f, 0.08f, 0.90f);
                GUI.DrawTexture(badgeRect, Texture2D.whiteTexture);

                GUI.color = isActive ? new Color(0.88f, 0.66f, 0.28f, 0.85f) : new Color(0.45f, 0.48f, 0.52f, 0.60f);
                GUI.DrawTexture(new Rect(badgeRect.x, badgeRect.y, badgeRect.width, 1f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(badgeRect.x, badgeRect.yMax - 1f, badgeRect.width, 1f), Texture2D.whiteTexture);

                GUI.color = Color.white;
                GUI.Label(badgeRect, badgeTxt, cachedHotbarBadgeStyle);
            }
        }

        // Faol uskunaning aniq nomi (Hotbar ustida toza satr, "YONIQ dona" xatosiz):
        var cur = items[activeHotbarIndex];
        string titleText;
        if (cur.type == HotbarItemType.Torch)
        {
            RefreshCachedTorchStrings();
            titleText = $"[{activeHotbarIndex + 1}] {cur.name}  •  {cachedTorchTitleSuffix}";
        }
        else if (cur.type == HotbarItemType.Bucket)
        {
            titleText = $"[{activeHotbarIndex + 1}] {cur.name}  ({cur.countStr})";
        }
        else if (cur.type == HotbarItemType.Axe || cur.type == HotbarItemType.EmptyHand || string.IsNullOrEmpty(cur.countStr))
        {
            titleText = $"[{activeHotbarIndex + 1}] {cur.name}";
        }
        else
        {
            string unit = Loc.T("dona", "pcs", "шт.");
            titleText = $"[{activeHotbarIndex + 1}] {cur.name}  ({cur.countStr} {unit})";
        }

        if (isMobileUi) titleText = IslandMobileControls.CleanMobileText(titleText);

        float infoW = Mathf.Max(totalW, 290f);
        float infoX = (Screen.width - infoW) * 0.5f;
        Rect infoBg = new Rect(infoX, startY - 32f, infoW, 22f);
        GUI.color = new Color(0.05f, 0.06f, 0.08f, 0.72f);
        GUI.DrawTexture(infoBg, Texture2D.whiteTexture);

        GUI.color = Color.white;
        GUI.Label(infoBg, titleText, cachedHotbarTitleStyle);

        GUI.color = prevCol;
    }

    void OnGUI()
    {
        EnsureGuiStyles();
        EnsureHotbarIcons();
        // 0. Suv osti ko'rinishi (Tiniq va Shaffof Zumrad-Moviy Okean Ko'rinishi & Oxygen Bar):
        if (isHeadUnderwater)
        {
            Color prevCol = GUI.color;
            GUI.color = new Color(0.06f, 0.65f, 0.82f, 0.12f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);

            GUI.color = new Color(0.02f, 0.25f, 0.40f, 0.18f);
            float bSize = 36f;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, bSize), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0, Screen.height - bSize, Screen.width, bSize), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0, 0, bSize, Screen.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(Screen.width - bSize, 0, bSize, Screen.height), Texture2D.whiteTexture);
            GUI.color = prevCol;

            float oxRatio = Mathf.Clamp01(currentOxygen / maxOxygen);
            float barW = 260f;
            float barH = 26f;
            Rect oxRect = new Rect((Screen.width - barW) * 0.5f, 30f, barW, barH);
            GUI.Box(oxRect, GUIContent.none);

            Color oxCol = oxRatio > 0.45f ? new Color(0.2f, 0.85f, 1f) : (oxRatio > 0.2f ? Color.yellow : Color.red);
            Color pCol = GUI.color;
            GUI.color = oxCol;
            GUI.DrawTexture(new Rect(oxRect.x + 3, oxRect.y + 3, (barW - 6) * oxRatio, barH - 6), Texture2D.whiteTexture);
            GUI.color = pCol;

            string oxText = currentOxygen <= 0f
                ? Loc.T("CHO'KIB KETYAPSIZ! [Space] YUQORIGA SUZING!", "DROWNING! [Space] SWIM UP!", "ВЫ ТОНЕТЕ! [Space] ВСПЛЫВАЙТЕ!")
                : $"{Loc.T("Kislorod:", "Oxygen:", "Кислород:")} {Mathf.CeilToInt(oxRatio * 100)}%";
            if (IslandMobileControls.IsMobileUIActive) oxText = IslandMobileControls.CleanMobileText(oxText);
            GUI.Label(oxRect, oxText, cachedOxStyle);
        }

        // 0.1. Qon sachrashi effekti (Screen Blood Splatter on Hit):
        if (screenBloodTimer > 0f)
        {
            screenBloodTimer -= Time.deltaTime;
            float alpha = Mathf.Clamp01(screenBloodTimer / 0.85f) * 0.45f;
            Color prevCol = GUI.color;

            GUI.color = new Color(0.72f, 0.02f, 0.02f, alpha);
            float border = 36f;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, border), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0, Screen.height - border, Screen.width, border), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0, 0, border, Screen.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(Screen.width - border, 0, border, Screen.height), Texture2D.whiteTexture);

            GUI.color = new Color(0.55f, 0.01f, 0.01f, alpha * 0.25f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = prevCol;
        }

        if (IslandZombieHorrorZone.IsCinemaHudHidden) return;

        // 1. Markaziy nishon nuqtasi (Crosshair):
        float dotSize = 5f;
        Rect dotRect = new Rect((Screen.width - dotSize) * 0.5f, (Screen.height - dotSize) * 0.5f, dotSize, dotSize);
        GUI.DrawTexture(dotRect, Texture2D.whiteTexture);

        // 2. Interaksiya ko'rsatmasi (o'qilishi oson nozik qora soyali matn):
        if (showInteractText && !string.IsNullOrEmpty(currentInteractText))
        {
            string shownInteract = IslandMobileControls.IsMobileUIActive
                ? IslandMobileControls.CleanMobileText(currentInteractText)
                : currentInteractText;
            Rect ir = new Rect((Screen.width - 560f) * 0.5f, Screen.height * 0.545f, 560f, 36f);
            Color prevC = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.Label(new Rect(ir.x + 1.5f, ir.y + 1.5f, ir.width, ir.height), shownInteract, cachedInteractStyle);
            GUI.color = prevC;
            GUI.Label(ir, shownInteract, cachedInteractStyle);
        }

        // 3. Suhbat va Bildirishnoma (Cinematic Subtitles - pastki qora tasmali shinam titr):
        if (notificationTimer > 0f && !string.IsNullOrEmpty(lastNotificationText))
        {
            string shownNotif = IslandMobileControls.IsMobileUIActive
                ? IslandMobileControls.CleanMobileText(lastNotificationText)
                : lastNotificationText;
            float alpha = Mathf.Clamp01(notificationTimer / 0.5f);

            float boxW = Mathf.Min(Screen.width - 80f, 1020f);
            float padX = 26f;
            float padY = 16f;
            float textW = boxW - padX * 2f;
            float textH = cachedNotifStyle.CalcHeight(new GUIContent(shownNotif), textW);
            float boxH = Mathf.Max(78f, textH + padY * 2f);
            float boxX = (Screen.width - boxW) * 0.5f;
            float boxY = Screen.height - boxH - (IslandMobileControls.IsMobileUIActive ? 116f : 102f);

            Color prevC = GUI.color;
            GUI.color = new Color(0.04f, 0.05f, 0.07f, 0.88f * alpha);
            GUI.DrawTexture(new Rect(boxX, boxY, boxW, boxH), Texture2D.whiteTexture);

            GUI.color = new Color(0.75f, 0.58f, 0.28f, 0.75f * alpha);
            GUI.DrawTexture(new Rect(boxX, boxY, boxW, 1.5f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(boxX, boxY + boxH - 1.5f, boxW, 1.5f), Texture2D.whiteTexture);
            GUI.color = prevC;

            GUI.Label(new Rect(boxX + padX, boxY + padY, textW, textH + 8f), shownNotif, cachedNotifStyle);
        }

        // 4. [Tab / I / B] katakchali markaziy Sumka interfeysi alohida IslandBackpackUI orqali chiziladi.

        // 5. Omon qolish tezkor hotbar paneli (Tush rejimida buyumlar ko'rinmaydi):
        if (!isIntroCutsceneActive && !IslandDreamArenaSystem.IsDreamActive &&
            (ShipwreckIntroManager.Instance == null || !ShipwreckIntroManager.Instance.isCinematicPlaying))
        {
            DrawHotbarHUD();
        }
    }

    private void RefreshCachedTorchStrings()
    {
        int secs = isTorchLit ? Mathf.Max(1, Mathf.CeilToInt(torchBurnRemaining)) : 0;
        int lang = (int)Loc.CurrentLanguage;
        if (secs == cachedTorchSecsShown && isTorchLit == cachedTorchLitBadgeState && lang == cachedTorchLangState)
        {
            return;
        }
        cachedTorchSecsShown = secs;
        cachedTorchLitBadgeState = isTorchLit;
        cachedTorchLangState = lang;

        if (isTorchLit)
        {
            cachedTorchBadgeText = $"{secs}s";
            cachedTorchTitleSuffix = Loc.T(
                $"🔥 YONIQ ({secs}s)  •  [H] Yopish",
                $"🔥 LIT ({secs}s)  •  [H] Stow",
                $"🔥 ГОРИТ ({secs}с)  •  [H] Убрать");
        }
        else
        {
            cachedTorchBadgeText = Loc.T("O'CHIQ", "OUT", "ПОТУХ");
            cachedTorchTitleSuffix = Loc.T(
                "🪨 [LMB / H] Chaqmoqtosh bilan olov yoqish",
                "🪨 [LMB / H] Strike Flint to light fire",
                "🪨 [ЛКМ / H] Высечь огонь Кремнем");
        }
    }

    public void EnsureSurvivalResources()
    {
        GameObject oldPlank = GameObject.Find("Kema_Taxtasi");
        if (oldPlank != null)
        {
            Destroy(oldPlank);
        }

        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");

        Vector3 beachPos = (ShipwreckIntroManager.Instance != null) ? ShipwreckIntroManager.Instance.beachWakePos : new Vector3(785f, 3.6f, 1075f);
        Vector3 inlandDir = (ShipwreckIntroManager.Instance != null && ShipwreckIntroManager.Instance.beachShipPos != Vector3.zero)
            ? -(ShipwreckIntroManager.Instance.beachShipPos - beachPos).normalized
            : new Vector3(-0.40f, 0f, -0.91f).normalized;
        inlandDir.y = 0f;
        Vector3 sideDir = Vector3.Cross(Vector3.up, inlandDir).normalized;

        // 1. Chaqmoqtosh (Flint) — Sohil bo'yidagi quruq qumda (o'tkir qirrali qora chaqmoqtosh):
        if (GameObject.Find("Chaqmoqtosh") == null)
        {
            GameObject flintObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flintObj.name = "Chaqmoqtosh";
            Vector3 rawFlint = beachPos + inlandDir * 2.1f + sideDir * 1.9f;
            Vector3 flintPos = ShipwreckIntroManager.EnsureDryBeachPosition(rawFlint, inlandDir, 3.0f);
            flintPos.y += 0.08f;
            flintObj.transform.position = flintPos;
            flintObj.transform.rotation = Quaternion.Euler(14f, 35f, -8f);
            flintObj.transform.localScale = new Vector3(0.28f, 0.14f, 0.34f);
            if (s_sharedFlintMat == null)
            {
                Texture2D rockTex = IslandAssetRegistry.Load<Texture2D>("Assets/Medieval_house_lite/Textures/rock2/rock2_BaseColor.png");
                s_sharedFlintMat = new Material(s);
                s_sharedFlintMat.color = new Color(0.20f, 0.22f, 0.26f);
                if (rockTex != null)
                {
                    s_sharedFlintMat.mainTexture = rockTex;
                    if (s_sharedFlintMat.HasProperty("_BaseMap")) s_sharedFlintMat.SetTexture("_BaseMap", rockTex);
                }
                s_sharedFlintMat.SetFloat("_Metallic", 0.82f);
                s_sharedFlintMat.SetFloat("_Smoothness", 0.62f);
                s_sharedFlintMat.enableInstancing = true;
            }
            flintObj.GetComponent<Renderer>().sharedMaterial = s_sharedFlintMat;

            CollectibleResource flintRes = flintObj.AddComponent<CollectibleResource>();
            flintRes.resourceType = CollectibleResource.ResourceType.Flint;
            flintRes.resourceName = "Chaqmoqtosh (Olov yoquvchi)";
            flintRes.amount = 1;
        }

        // 2. Kema halokatidan qirg'oqqa chiqib qolgan Quruq Yog'och Shoxlari (boltasiz ham olov yoqish uchun!):
        if (s_driftwoodBeachMat == null)
        {
            Texture2D barkTex = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1.png");
            s_driftwoodBeachMat = new Material(s);
            s_driftwoodBeachMat.color = new Color(0.62f, 0.48f, 0.34f);
            if (barkTex != null)
            {
                s_driftwoodBeachMat.mainTexture = barkTex;
                if (s_driftwoodBeachMat.HasProperty("_BaseMap")) s_driftwoodBeachMat.SetTexture("_BaseMap", barkTex);
            }
            s_driftwoodBeachMat.SetFloat("_Smoothness", 0.15f);
            s_driftwoodBeachMat.enableInstancing = true;
        }

        Vector2[] driftOffsets = new Vector2[]
        {
            new Vector2(2.6f, -1.8f),
            new Vector2(4.2f,  2.9f),
            new Vector2(5.8f, -3.4f),
            new Vector2(7.0f,  0.8f)
        };
        for (int i = 0; i < driftOffsets.Length; i++)
        {
            string branchName = $"Sohil_Quruq_Yogochi_{i + 1}";
            if (GameObject.Find(branchName) != null) continue;

            GameObject branch = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            branch.name = branchName;
            Vector3 rawPos = beachPos + inlandDir * driftOffsets[i].x + sideDir * driftOffsets[i].y;
            Vector3 dryPos = ShipwreckIntroManager.EnsureDryBeachPosition(rawPos, inlandDir, 3.0f);
            dryPos.y += 0.08f;
            branch.transform.position = dryPos;
            branch.transform.rotation = Quaternion.Euler(88f, i * 47f + 22f, 90f);
            branch.transform.localScale = new Vector3(0.11f, 0.52f, 0.11f);
            branch.GetComponent<Renderer>().sharedMaterial = s_driftwoodBeachMat;

            CollectibleResource woodRes = branch.AddComponent<CollectibleResource>();
            woodRes.resourceType = CollectibleResource.ResourceType.Wood;
            woodRes.resourceName = "Quruq Yog'och Shox";
            woodRes.amount = 2;
        }

        // 3. Sohil bo'yidagi chaqish toshlari (Stones):
        if (s_beachStoneMat == null)
        {
            Texture2D rTex = IslandAssetRegistry.Load<Texture2D>("Assets/Medieval_house_lite/Textures/rock2/rock2_BaseColor.png");
            s_beachStoneMat = new Material(s);
            s_beachStoneMat.color = new Color(0.48f, 0.47f, 0.45f);
            if (rTex != null)
            {
                s_beachStoneMat.mainTexture = rTex;
                if (s_beachStoneMat.HasProperty("_BaseMap")) s_beachStoneMat.SetTexture("_BaseMap", rTex);
            }
            s_beachStoneMat.SetFloat("_Smoothness", 0.22f);
            s_beachStoneMat.enableInstancing = true;
        }

        Vector2[] stoneOffsets = new Vector2[]
        {
            new Vector2(3.1f,  0.4f),
            new Vector2(4.9f, -0.9f),
            new Vector2(6.4f,  3.2f)
        };
        for (int i = 0; i < stoneOffsets.Length; i++)
        {
            string stName = $"Sohil_Chaqish_Toshi_{i + 1}";
            if (GameObject.Find(stName) != null) continue;

            GameObject st = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            st.name = stName;
            Vector3 rawPos = beachPos + inlandDir * stoneOffsets[i].x + sideDir * stoneOffsets[i].y;
            Vector3 dryPos = ShipwreckIntroManager.EnsureDryBeachPosition(rawPos, inlandDir, 3.0f);
            dryPos.y += 0.07f;
            st.transform.position = dryPos;
            st.transform.rotation = Quaternion.Euler(10f, i * 65f, 12f);
            st.transform.localScale = new Vector3(0.24f, 0.14f, 0.28f);
            st.GetComponent<Renderer>().sharedMaterial = s_beachStoneMat;

            CollectibleResource stRes = st.AddComponent<CollectibleResource>();
            stRes.resourceType = CollectibleResource.ResourceType.Stone;
            stRes.resourceName = "Tosh";
            stRes.amount = 1;
        }
    }

    void SpawnIslandMonsters()
    {
        GameObject monsterPrefab = IslandAssetRegistry.Load<GameObject>("Assets/prefab/Ready_Zombie_BookHead.prefab")
                                ?? IslandAssetRegistry.Load<GameObject>("Assets/BookHeadMonster/URP/Prefabs/BookHeadMonster.prefab");
        if (monsterPrefab != null)
        {
            Vector2[] monsterCoords = new Vector2[]
            {
                new Vector2(14.0f, 85.0f),
                new Vector2(-25.0f, 75.0f),
                new Vector2(-18.0f, 35.0f),
                new Vector2(28.0f, 45.0f),
                new Vector2(0.0f, 15.0f)
            };

            for (int i = 0; i < monsterCoords.Length; i++)
            {
                float mx = monsterCoords[i].x;
                float mz = monsterCoords[i].y;
                float my = ShipwreckIntroManager.SampleIslandElevation(mx, mz);
                Vector3 spawnPos = new Vector3(mx, my, mz);
                GameObject monsterObj = Instantiate(monsterPrefab, spawnPos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                monsterObj.name = $"Orol_BookHead_Maxluqi_{i + 1}";
                IslandMonsterAI ai = monsterObj.GetComponent<IslandMonsterAI>();
                if (ai == null) ai = monsterObj.AddComponent<IslandMonsterAI>();
                ai.patrolSpeed = 1.75f;
                ai.chaseSpeed = 4.85f;
            }
        }
    }

    private static Material s_sharedFlintMat;
    public void FixMaterialsToURP(GameObject root) => IslandUiShared.FixMaterialsToURP(root);
}
