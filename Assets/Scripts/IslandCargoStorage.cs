using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Oqsoqol Uyi Ichidagi Katta Saqlash Sandig'i (Grand Survival Storage Chest):
/// - Oqsoqolning uyi (Hermit_Medieval_House) ichida joylashadi.
/// - Sumka (chapda) va Sandiq (o'ngda) o'rtasida sichqoncha bilan sudrab (Drag & Drop),
///   o'ng tugma (1 dona), ikki marta bosish yoki markaziy tugmalar orqali barcha narsalarni joylash va olish mumkin.
/// </summary>
public class IslandCargoStorage : MonoBehaviour
{
    public static readonly List<IslandCargoStorage> AllStorageBoxes = new List<IslandCargoStorage>();
    public static bool IsAnyStorageOpen { get; private set; }

    public const int GRID_COLS = 6;
    public const int GRID_ROWS = 4;
    public const int TOTAL_CELLS = GRID_COLS * GRID_ROWS; // 24 katakcha

    // Sandiqdagi katakcha sig'imlari (uy sandig'i sumkadan kengroq sig'imga ega):
    public const int CHEST_STACK_WOOD = 50;
    public const int CHEST_STACK_STONE = 50;
    public const int CHEST_STACK_SPEAR = 20;
    public const int CHEST_STACK_TRAP = 15;
    public const int CHEST_STACK_TORCH = 20;
    public const int CHEST_STACK_FOOD_HERB = 20;
    public const int CHEST_STACK_GOLD = 99999;

    [Header("Sandiq Turi")]
    public bool isHermitHouseGrandChest = false;

    [Header("Saqlangan Resurslar va Buyumlar")]
    public int storedWood = 0;
    public int storedStone = 0;
    public int storedGold = 0;
    public int storedFish = 0; // Qovurilgan baliq (eski save mosligi uchun nomi saqlandi)
    public int storedRawFish = 0;
    public int storedRawMeat = 0;
    public int storedCookedMeat = 0;
    public int storedHerbs = 0;
    public int storedSpears = 0;
    public int storedTraps = 0;
    public int storedStandingTorches = 0;
    public int storedWallTorches = 0;
    public bool hasStoredBucket = false;
    public int storedBucketWater = 0;
    public int storedBucketLevel = 1;

    public bool isChestOpen = false;

    private enum StorageItemId
    {
        Axe,
        Bucket,
        Wood,
        Stone,
        Spear,
        Trap,
        StandingTorch,
        WallTorch,
        Torch,
        RawFish,
        CookedFish,
        RawMeat,
        CookedMeat,
        HealingHerb,
        Parachute,
        Flint,
        Gold
    }

    private enum PanelSide
    {
        Backpack,
        Chest
    }

    private struct StorageCellEntry
    {
        public StorageItemId id;
        public Texture2D icon;
        public Color iconTint;
        public string name;
        public string description;
        public int count;
        public int stackCap;
        public bool storable;
        public bool isHeld;
        public string badgeOverride;
    }

    private struct PendingTransfer
    {
        public bool hasWork;
        public PanelSide toSide;
        public StorageItemId itemId;
        public int amount;
    }

    private FirstPersonPlayerController player;
    private AudioSource audioSrc;
    private AudioClip chestClip;
    private AudioClip moveClip;

    private readonly List<StorageCellEntry> bagCells = new List<StorageCellEntry>(TOTAL_CELLS);
    private readonly List<StorageCellEntry> chestCells = new List<StorageCellEntry>(TOTAL_CELLS);
    private bool isDirty = true;
    private int lastBuiltStateHash = int.MinValue;

    public void MarkDirty()
    {
        isDirty = true;
    }

    private PanelSide selectedSide = PanelSide.Backpack;
    private int selectedIndex = 0;
    private PanelSide lastClickSide = PanelSide.Backpack;
    private int lastClickIndex = -1;
    private float lastClickTime = -10f;

    // Drag & Drop holati:
    private PanelSide dragCandidateSide = PanelSide.Backpack;
    private int dragCandidateIndex = -1;
    private bool isDragging = false;
    private StorageItemId? dragItemId = null;
    private int dragStackCount = 1;
    private Texture2D dragIcon;
    private Color dragTint = Color.white;
    private Vector2 dragStartMouse;

    // UI Assetlar va Stillar:
    private bool assetsInitialized = false;
    private Texture2D overlayTex, panelBgTex, headerBgTex, cardBgTex, cardDropActiveTex, inspectorBgTex;
    private Texture2D slotBgTex, slotHoverTex, slotSelectedTex, slotEmptyTex, slotLockedTex, slotPermTex;
    private Texture2D badgeBgTex, permBadgeBgTex, heldBadgeBgTex, borderGoldTex, progressBgTex, progressFillGreenTex, progressFillGoldTex;
    private Texture2D dropOneBgTex, dropOneHoverTex, dropStackBgTex, dropStackHoverTex;
    private Texture2D btnGreenTex, btnGreenHoverTex, btnGoldTex, btnGoldHoverTex, btnRedTex, btnRedHoverTex, btnDisabledTex;

    private Texture2D iconAxe, iconBucket, iconWood, iconStone, iconSpear, iconTrap, iconTorch, iconFish, iconHerb, iconParachute, iconCoin, iconStorage;
    private Texture2D iconRawMeat, iconCookedMeat, iconFlint, iconLock;

    private GUIStyle titleStyle, subtitleStyle, panelHeaderStyle, panelMetaStyle, pillStyle;
    private GUIStyle slotCountStyle, permTagStyle, heldTagStyle, lockLvStyle, dropBannerStyle, dropZoneStyle;
    private GUIStyle inspNameStyle, inspMetaStyle, inspDescStyle, btnStyle, btnRedStyle, btnGoldStyle, btnDisabledStyle, footerStyle;

    void OnEnable()
    {
        if (!AllStorageBoxes.Contains(this)) AllStorageBoxes.Add(this);
        RecomputeOpenFlag();
    }

    void OnDisable()
    {
        AllStorageBoxes.Remove(this);
        if (isChestOpen) SetChestOpen(false);
        else RecomputeOpenFlag();
    }

    void Awake()
    {
        audioSrc = gameObject.AddComponent<AudioSource>();
        audioSrc.spatialBlend = 0.65f;
        audioSrc.playOnAwake = false;
        chestClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ChestOpen.ogg")
                 ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/WoodChop.wav");
        moveClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Pickup.ogg")
                ?? chestClip;
    }

    private static void RecomputeOpenFlag()
    {
        bool any = false;
        for (int i = 0; i < AllStorageBoxes.Count; i++)
        {
            if (AllStorageBoxes[i] != null && AllStorageBoxes[i].isChestOpen)
            {
                any = true;
                break;
            }
        }
        IsAnyStorageOpen = any;
    }

    public void ResetToStarterState()
    {
        if (isChestOpen) SetChestOpen(false);
        storedWood = 0;
        storedStone = 0;
        storedGold = 0;
        storedFish = 0;
        storedRawFish = 0;
        storedRawMeat = 0;
        storedCookedMeat = 0;
        storedHerbs = 0;
        storedSpears = 0;
        storedTraps = 0;
        storedStandingTorches = 0;
        storedWallTorches = 0;
        hasStoredBucket = false;
        storedBucketWater = 0;
        storedBucketLevel = 1;

        if (isHermitHouseGrandChest)
        {
            storedWood = 20;
            storedStone = 12;
            storedGold = 45;
            storedFish = 4;
        }
        isDirty = true;
    }

    void Update()
    {
        if (player == null) player = FirstPersonPlayerController.Instance;
        if (player == null) return;

        if (isChestOpen)
        {
            if (player.playerHealth <= 0 || player.isOnShipDeck || player.isIntroCutsceneActive || IslandDemoMenuManager.IsMenuOpen)
            {
                SetChestOpen(false);
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.B) || Input.GetKeyDown(KeyCode.Tab))
            {
                if (Input.GetKeyDown(KeyCode.E)) IslandInteractionFocus.ConsumeThisFrame();
                SetChestOpen(false);
                return;
            }

            float d = Vector3.Distance(player.transform.position, transform.position);
            if (d > 4.8f)
            {
                SetChestOpen(false);
            }
            return;
        }

        if (player.playerHealth <= 0 || player.isOnShipDeck || player.isIntroCutsceneActive || HermitIntroCinematic.isCinematicPlaying ||
            IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen || HermitBarterShop.IsShopOpen ||
            IslandBackpackUI.IsBackpackOpen || IslandWeaponAndCraftSystem.IsCraftMenuOpen || IslandMysteryAndFinale.IsReadingNote)
        {
            return;
        }

        float dist = Vector3.Distance(player.transform.position, transform.position);
        if (dist <= 3.6f)
        {
            IslandInteractionFocus.RegisterCandidate(
                "cargo_storage_" + GetEntityId(),
                Loc.T(
                    "📦 [E] Katta Saqlash Sandig'ini Ochish (Sichqoncha bilan joylash)",
                    "📦 [E] Open Grand Storage Chest (Drag & Drop Items)",
                    "📦 [E] Открыть большой сундук (Перетаскивание предметов)"
                ),
                transform.position + Vector3.up * 0.55f,
                3.6f,
                0.55f,
                false,
                dist,
                0.2f,
                () => SetChestOpen(true));
        }
    }

    public void SetChestOpen(bool open)
    {
        if (open)
        {
            for (int i = 0; i < AllStorageBoxes.Count; i++)
            {
                if (AllStorageBoxes[i] != null && AllStorageBoxes[i] != this && AllStorageBoxes[i].isChestOpen)
                {
                    AllStorageBoxes[i].SetChestOpen(false);
                }
            }
        }

        isChestOpen = open;
        isDirty = true;
        RecomputeOpenFlag();
        ResetDragState();

        Transform lid = transform.Find("Lid") ?? transform.Find("Top") ?? transform.Find("Chest_Lid") ?? transform.Find("chest_lid");
        if (lid != null)
        {
            lid.localRotation = open ? Quaternion.Euler(-70f, 0f, 0f) : Quaternion.identity;
        }

        if (audioSrc != null && chestClip != null)
        {
            audioSrc.pitch = open ? 1.0f : 0.86f;
            audioSrc.PlayOneShot(chestClip, 0.85f * IslandDemoMenuManager.SfxVolume);
        }

        if (open)
        {
            selectedSide = PanelSide.Backpack;
            selectedIndex = 0;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else if (!IslandDemoMenuManager.IsMenuOpen && !IslandWorldMap.IsMapOpen && !HermitBarterShop.IsShopOpen &&
                 !IslandBackpackUI.IsBackpackOpen && !IslandWeaponAndCraftSystem.IsCraftMenuOpen && !IslandMysteryAndFinale.IsReadingNote)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void ResetDragState()
    {
        dragCandidateIndex = -1;
        isDragging = false;
        dragItemId = null;
        dragStackCount = 1;
        dragIcon = null;
        dragTint = Color.white;
    }

    private void PlayMoveSfx(float pitch = 1.0f)
    {
        if (audioSrc != null && moveClip != null)
        {
            audioSrc.pitch = pitch;
            audioSrc.PlayOneShot(moveClip, 0.65f * IslandDemoMenuManager.SfxVolume);
        }
    }

    #region Visual Texture Helpers

    private static Texture2D MakeTex(Color c) => IslandUiShared.MakeTex(c);
    private static Texture2D MakeBevelTex(Color topCol, Color botCol, Color borderCol) => IslandUiShared.MakeBevelTex(topCol, botCol, borderCol, 32);

    private static Texture2D MakeMeatIconTex(bool cooked)
    {
        Texture2D t = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        t.filterMode = FilterMode.Point;
        Color clear = new Color(0f, 0f, 0f, 0f);
        Color rim = cooked ? new Color(0.32f, 0.16f, 0.08f, 1f) : new Color(0.55f, 0.14f, 0.14f, 1f);
        Color body = cooked ? new Color(0.68f, 0.36f, 0.16f, 1f) : new Color(0.84f, 0.25f, 0.26f, 1f);
        Color streak = cooked ? new Color(0.24f, 0.12f, 0.06f, 1f) : new Color(0.95f, 0.85f, 0.82f, 1f);
        Color bone = new Color(0.94f, 0.91f, 0.84f, 1f);

        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                float dx = (x - 16f) / 10.5f;
                float dy = (y - 15.5f) / 8.0f;
                float d = dx * dx + dy * dy;
                Color c = clear;
                if (d <= 1.0f)
                {
                    if (d >= 0.78f) c = rim;
                    else if ((x >= 19 && x <= 22) && (y >= 13 && y <= 17)) c = bone;
                    else if (cooked && ((x + y) % 5 == 0)) c = streak;
                    else if (!cooked && (Mathf.Abs(x - y) == 3 || Mathf.Abs(x - y) == 4) && x < 18) c = streak;
                    else c = body;
                }
                t.SetPixel(x, y, c);
            }
        }
        t.Apply();
        return t;
    }

    private static Texture2D MakeFlintIconTex()
    {
        Texture2D t = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        t.filterMode = FilterMode.Point;
        Color clear = new Color(0f, 0f, 0f, 0f);
        Color edge = new Color(0.16f, 0.18f, 0.22f, 1f);
        Color stone = new Color(0.30f, 0.33f, 0.39f, 1f);
        Color highlight = new Color(0.55f, 0.60f, 0.68f, 1f);
        Color spark = new Color(1.0f, 0.72f, 0.22f, 1f);

        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                Color c = clear;
                if (y >= 6 && y <= 24 && x >= 7 && x <= 23)
                {
                    int w = (y < 14) ? (22 - (14 - y)) : (24 - (y - 14));
                    if (x >= 8 && x <= w)
                    {
                        if (x == 8 || x == w || y == 6 || y == 24) c = edge;
                        else if (x < 13 && y > 16) c = highlight;
                        else c = stone;
                    }
                }
                if ((x == 23 && y == 21) || (x == 25 && y == 23) || (x == 22 && y == 24)) c = spark;
                t.SetPixel(x, y, c);
            }
        }
        t.Apply();
        return t;
    }

    private static Texture2D MakeLockIconTex()
    {
        Texture2D t = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        t.filterMode = FilterMode.Point;
        Color clear = new Color(0f, 0f, 0f, 0f);
        Color iron = new Color(0.62f, 0.66f, 0.72f, 0.92f);
        Color bodyEdge = new Color(0.45f, 0.34f, 0.16f, 0.96f);
        Color bodyFill = new Color(0.76f, 0.58f, 0.26f, 0.96f);
        Color keyhole = new Color(0.10f, 0.11f, 0.14f, 1.0f);

        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                Color c = clear;
                if (y >= 17 && y <= 26)
                {
                    if ((y >= 24 && x >= 11 && x <= 20) ||
                        (y >= 17 && y <= 25 && (x == 10 || x == 11 || x == 20 || x == 21)))
                    {
                        c = iron;
                    }
                }
                if (y >= 5 && y <= 17 && x >= 8 && x <= 23)
                {
                    bool edge = (x == 8 || x == 23 || y == 5 || y == 17);
                    c = edge ? bodyEdge : bodyFill;
                }
                if ((y == 12 || y == 13) && (x == 15 || x == 16)) c = keyhole;
                if (y >= 8 && y <= 11 && (x == 15 || x == 16)) c = keyhole;
                t.SetPixel(x, y, c);
            }
        }
        t.Apply();
        return t;
    }

    private void EnsureAssets()
    {
        if (assetsInitialized) return;
        assetsInitialized = true;

        Color bronzeBorder = new Color(0.76f, 0.57f, 0.28f, 0.90f);
        Color subtleBorder = new Color(0.26f, 0.31f, 0.38f, 0.80f);

        overlayTex = MakeTex(new Color(0.018f, 0.024f, 0.034f, 0.82f));
        panelBgTex = MakeBevelTex(new Color(0.075f, 0.09f, 0.118f, 0.98f), new Color(0.045f, 0.055f, 0.074f, 0.99f), bronzeBorder);
        headerBgTex = MakeBevelTex(new Color(0.11f, 0.13f, 0.168f, 0.98f), new Color(0.078f, 0.092f, 0.118f, 0.99f), new Color(0.55f, 0.43f, 0.24f, 0.80f));
        cardBgTex = MakeBevelTex(new Color(0.088f, 0.105f, 0.135f, 0.98f), new Color(0.058f, 0.070f, 0.092f, 0.99f), subtleBorder);
        cardDropActiveTex = MakeBevelTex(new Color(0.09f, 0.155f, 0.135f, 0.99f), new Color(0.06f, 0.105f, 0.092f, 0.99f), new Color(0.32f, 0.90f, 0.54f, 0.98f));
        inspectorBgTex = MakeBevelTex(new Color(0.095f, 0.112f, 0.145f, 0.98f), new Color(0.065f, 0.078f, 0.102f, 0.99f), new Color(0.50f, 0.40f, 0.24f, 0.65f));

        slotBgTex = MakeBevelTex(new Color(0.13f, 0.155f, 0.195f, 0.98f), new Color(0.095f, 0.115f, 0.145f, 0.98f), new Color(0.38f, 0.42f, 0.48f, 0.88f));
        slotHoverTex = MakeBevelTex(new Color(0.19f, 0.225f, 0.275f, 1.0f), new Color(0.135f, 0.16f, 0.205f, 1.0f), new Color(0.90f, 0.70f, 0.34f, 0.98f));
        slotSelectedTex = MakeBevelTex(new Color(0.24f, 0.19f, 0.10f, 1.0f), new Color(0.16f, 0.125f, 0.07f, 1.0f), new Color(0.98f, 0.80f, 0.34f, 1.0f));
        slotEmptyTex = MakeBevelTex(new Color(0.058f, 0.070f, 0.090f, 0.90f), new Color(0.045f, 0.055f, 0.072f, 0.92f), new Color(0.20f, 0.23f, 0.27f, 0.55f));
        slotLockedTex = MakeBevelTex(new Color(0.030f, 0.035f, 0.046f, 0.94f), new Color(0.022f, 0.026f, 0.034f, 0.96f), new Color(0.32f, 0.24f, 0.14f, 0.50f));
        slotPermTex = MakeBevelTex(new Color(0.105f, 0.120f, 0.145f, 0.94f), new Color(0.080f, 0.092f, 0.112f, 0.96f), new Color(0.30f, 0.34f, 0.40f, 0.65f));

        badgeBgTex = MakeTex(new Color(0.03f, 0.04f, 0.06f, 0.92f));
        permBadgeBgTex = MakeTex(new Color(0.18f, 0.20f, 0.25f, 0.92f));
        heldBadgeBgTex = MakeTex(new Color(0.92f, 0.70f, 0.18f, 0.96f));
        borderGoldTex = MakeTex(bronzeBorder);
        progressBgTex = MakeTex(new Color(0.04f, 0.05f, 0.07f, 0.95f));
        progressFillGreenTex = MakeTex(new Color(0.28f, 0.78f, 0.46f, 1.0f));
        progressFillGoldTex = MakeTex(new Color(0.88f, 0.68f, 0.26f, 1.0f));

        dropOneBgTex = MakeBevelTex(new Color(0.15f, 0.34f, 0.25f, 0.96f), new Color(0.10f, 0.24f, 0.18f, 0.98f), new Color(0.42f, 0.85f, 0.62f, 0.92f));
        dropOneHoverTex = MakeBevelTex(new Color(0.22f, 0.52f, 0.36f, 1.0f), new Color(0.16f, 0.38f, 0.26f, 1.0f), new Color(0.65f, 1.0f, 0.78f, 1.0f));
        dropStackBgTex = MakeBevelTex(new Color(0.16f, 0.40f, 0.24f, 0.96f), new Color(0.11f, 0.28f, 0.17f, 0.98f), new Color(0.50f, 0.92f, 0.52f, 0.95f));
        dropStackHoverTex = MakeBevelTex(new Color(0.25f, 0.60f, 0.34f, 1.0f), new Color(0.18f, 0.44f, 0.25f, 1.0f), new Color(0.75f, 1.0f, 0.68f, 1.0f));

        btnGreenTex = MakeBevelTex(new Color(0.20f, 0.46f, 0.23f, 1f), new Color(0.14f, 0.33f, 0.16f, 1f), new Color(0.48f, 0.78f, 0.42f, 0.90f));
        btnGreenHoverTex = MakeBevelTex(new Color(0.26f, 0.56f, 0.29f, 1f), new Color(0.19f, 0.42f, 0.21f, 1f), new Color(0.65f, 0.94f, 0.54f, 0.98f));
        btnGoldTex = MakeBevelTex(new Color(0.48f, 0.34f, 0.14f, 1f), new Color(0.34f, 0.23f, 0.09f, 1f), new Color(0.88f, 0.68f, 0.30f, 0.92f));
        btnGoldHoverTex = MakeBevelTex(new Color(0.60f, 0.44f, 0.18f, 1f), new Color(0.44f, 0.31f, 0.12f, 1f), new Color(0.98f, 0.80f, 0.42f, 0.98f));
        btnRedTex = MakeBevelTex(new Color(0.52f, 0.17f, 0.15f, 1f), new Color(0.36f, 0.10f, 0.09f, 1f), new Color(0.84f, 0.36f, 0.30f, 0.92f));
        btnRedHoverTex = MakeBevelTex(new Color(0.68f, 0.22f, 0.19f, 1f), new Color(0.48f, 0.14f, 0.12f, 1f), new Color(0.98f, 0.48f, 0.42f, 0.98f));
        btnDisabledTex = MakeBevelTex(new Color(0.14f, 0.16f, 0.19f, 0.92f), new Color(0.10f, 0.12f, 0.14f, 0.94f), new Color(0.25f, 0.27f, 0.31f, 0.65f));

        iconAxe = Resources.Load<Texture2D>("ShopIcons/icon_axe");
        iconBucket = Resources.Load<Texture2D>("ShopIcons/icon_bucket");
        iconWood = Resources.Load<Texture2D>("ShopIcons/icon_wood");
        iconStone = Resources.Load<Texture2D>("ShopIcons/icon_stone");
        iconSpear = Resources.Load<Texture2D>("ShopIcons/icon_spear");
        iconTrap = Resources.Load<Texture2D>("ShopIcons/icon_trap");
        iconTorch = Resources.Load<Texture2D>("ShopIcons/icon_torch");
        iconFish = Resources.Load<Texture2D>("ShopIcons/icon_fish");
        iconHerb = Resources.Load<Texture2D>("ShopIcons/icon_herb") ?? Resources.Load<Texture2D>("ShopIcons/icon_heal");
        iconParachute = Resources.Load<Texture2D>("ShopIcons/icon_parachute");
        iconCoin = Resources.Load<Texture2D>("ShopIcons/icon_coin");
        iconStorage = Resources.Load<Texture2D>("ShopIcons/icon_storage");
        iconRawMeat = MakeMeatIconTex(false);
        iconCookedMeat = MakeMeatIconTex(true);
        iconFlint = MakeFlintIconTex();
        iconLock = MakeLockIconTex();

        titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        titleStyle.normal.textColor = new Color(0.96f, 0.83f, 0.48f);

        subtitleStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft };
        subtitleStyle.normal.textColor = new Color(0.72f, 0.78f, 0.86f);

        panelHeaderStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        panelHeaderStyle.normal.textColor = new Color(0.94f, 0.84f, 0.56f);

        panelMetaStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight, richText = true };
        panelMetaStyle.normal.textColor = new Color(0.78f, 0.88f, 0.96f);

        pillStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, richText = true };
        pillStyle.normal.textColor = new Color(0.95f, 0.93f, 0.88f);

        slotCountStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        slotCountStyle.normal.textColor = Color.white;

        permTagStyle = new GUIStyle(GUI.skin.label) { fontSize = 8, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        permTagStyle.normal.textColor = new Color(0.76f, 0.80f, 0.86f);

        heldTagStyle = new GUIStyle(GUI.skin.label) { fontSize = 8, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        heldTagStyle.normal.textColor = new Color(0.08f, 0.06f, 0.02f);

        lockLvStyle = new GUIStyle(GUI.skin.label) { fontSize = 10, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        lockLvStyle.normal.textColor = new Color(0.76f, 0.62f, 0.34f);

        dropBannerStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        dropBannerStyle.normal.textColor = new Color(0.62f, 1.0f, 0.75f);

        dropZoneStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        dropZoneStyle.normal.textColor = new Color(0.95f, 1.0f, 0.96f);

        inspNameStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        inspNameStyle.normal.textColor = new Color(0.97f, 0.89f, 0.60f);

        inspMetaStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true };
        inspMetaStyle.normal.textColor = new Color(0.68f, 0.85f, 0.96f);

        inspDescStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.UpperCenter, wordWrap = true };
        inspDescStyle.normal.textColor = new Color(0.78f, 0.83f, 0.89f);

        btnStyle = new GUIStyle(GUI.skin.button) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        btnStyle.normal.background = btnGreenTex;
        btnStyle.hover.background = btnGreenHoverTex;
        btnStyle.normal.textColor = Color.white;
        btnStyle.hover.textColor = Color.white;

        btnGoldStyle = new GUIStyle(btnStyle);
        btnGoldStyle.normal.background = btnGoldTex;
        btnGoldStyle.hover.background = btnGoldHoverTex;

        btnRedStyle = new GUIStyle(btnStyle);
        btnRedStyle.normal.background = btnRedTex;
        btnRedStyle.hover.background = btnRedHoverTex;

        btnDisabledStyle = new GUIStyle(btnStyle);
        btnDisabledStyle.normal.background = btnDisabledTex;
        btnDisabledStyle.hover.background = btnDisabledTex;
        btnDisabledStyle.normal.textColor = new Color(0.55f, 0.58f, 0.62f);

        footerStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft, richText = true };
        footerStyle.normal.textColor = new Color(0.76f, 0.81f, 0.88f);
    }

    #endregion

    #region Slot & Capacity Accounting

    private static void AddStackedCells(List<StorageCellEntry> list, StorageCellEntry template, int totalCount, int stackLimit)
    {
        if (totalCount <= 0) return;
        int limit = Mathf.Max(1, stackLimit);
        int rem = totalCount;
        bool origHeld = template.isHeld;
        bool first = true;
        while (rem > 0 && list.Count < TOTAL_CELLS)
        {
            int chunk = Mathf.Min(rem, limit);
            StorageCellEntry cell = template;
            cell.count = chunk;
            cell.stackCap = limit;
            cell.isHeld = first && origHeld;
            list.Add(cell);
            rem -= chunk;
            first = false;
        }
    }

    private void RebuildBackpackCells()
    {
        bagCells.Clear();
        if (player == null) return;

        var held = player.GetCurrentHotbarItemType();

        if (player.hasAxe)
        {
            bagCells.Add(new StorageCellEntry
            {
                id = StorageItemId.Axe,
                icon = iconAxe,
                iconTint = Color.white,
                name = Loc.T("Omon Qolish Boltasi", "Survival Axe", "Топор выживания"),
                description = Loc.T("Doimiy qurol — doim o'zingiz bilan.", "Permanent tool — always stays in bag.", "Постоянный инструмент."),
                count = 1,
                stackCap = 1,
                storable = false,
                isHeld = (held == FirstPersonPlayerController.HotbarItemType.Axe)
            });
        }

        IslandWaterBucketSystem wb = IslandWaterBucketSystem.Instance;
        if (wb != null && wb.hasBucket)
        {
            bagCells.Add(new StorageCellEntry
            {
                id = StorageItemId.Bucket,
                icon = iconBucket,
                iconTint = Color.white,
                name = Loc.T($"Suv Chelagi (Lv.{wb.bucketCapacityLevel})", $"Water Bucket (Lv.{wb.bucketCapacityLevel})", $"Ведро воды (Lv.{wb.bucketCapacityLevel})"),
                description = Loc.T("Suv zaxirasi bilan sandiqda saqlanishi mumkin.", "Can be stored in the chest with its water.", "Можно убрать в сундук вместе с водой."),
                count = 1,
                stackCap = 1,
                storable = true,
                isHeld = (held == FirstPersonPlayerController.HotbarItemType.Bucket),
                badgeOverride = $"{wb.waterCharges}/{wb.maxWaterCharges}"
            });
        }

        AddStackedCells(bagCells, new StorageCellEntry
        {
            id = StorageItemId.Wood,
            icon = iconWood,
            iconTint = Color.white,
            name = Loc.T("Yog'och G'o'lasi", "Wood Logs", "Брёвна"),
            description = Loc.T("Qurilish va savdo uchun yog'och zaxirasi.", "Wood logs for building and bartering.", "Брёвна для стройки и торговли."),
            storable = true
        }, player.woodCount, FirstPersonPlayerController.STACK_WOOD);

        AddStackedCells(bagCells, new StorageCellEntry
        {
            id = StorageItemId.Stone,
            icon = iconStone,
            iconTint = Color.white,
            name = Loc.T("Tosh", "Stone", "Камень"),
            description = Loc.T("Qurol va savdo uchun tosh zaxirasi.", "Stone resource for weapons and trade.", "Камень для оружия и торговли."),
            storable = true
        }, player.stoneCount, FirstPersonPlayerController.STACK_STONE);

        int spears = (IslandWeaponAndCraftSystem.Instance != null) ? IslandWeaponAndCraftSystem.Instance.spearCount : 0;
        AddStackedCells(bagCells, new StorageCellEntry
        {
            id = StorageItemId.Spear,
            icon = iconSpear,
            iconTint = Color.white,
            name = Loc.T("Jangovar Nayza", "Combat Spear", "Боевое копьё"),
            description = Loc.T("Otish va jang uchun nayzalar.", "Combat spears for hunting and defense.", "Копья для охоты и боя."),
            storable = true,
            isHeld = (held == FirstPersonPlayerController.HotbarItemType.Spear)
        }, spears, FirstPersonPlayerController.STACK_SPEAR);

        int traps = (IslandWeaponAndCraftSystem.Instance != null) ? IslandWeaponAndCraftSystem.Instance.trapCount : 0;
        AddStackedCells(bagCells, new StorageCellEntry
        {
            id = StorageItemId.Trap,
            icon = iconTrap,
            iconTint = Color.white,
            name = Loc.T("Tikanli Tuzoq", "Spike Trap", "Ловушка"),
            description = Loc.T("Maxluqlarga qarshi yer tuzoqlari.", "Ground spike traps against monsters.", "Ловушки от монстров."),
            storable = true
        }, traps, FirstPersonPlayerController.STACK_TRAP);

        int stCount = (IslandStandingTorchSystem.Instance != null) ? IslandStandingTorchSystem.Instance.torchInventoryCount : 0;
        AddStackedCells(bagCells, new StorageCellEntry
        {
            id = StorageItemId.StandingTorch,
            icon = iconTorch,
            iconTint = Color.white,
            name = Loc.T("Qo'riqlash Mash'alasi", "Standing Torch", "Сторожевой факел"),
            description = Loc.T("Perimetrni yorituvchi qo'riqlash mash'alasi.", "Perimeter guard torch.", "Сторожевой факел."),
            storable = true,
            isHeld = (held == FirstPersonPlayerController.HotbarItemType.StandingTorch)
        }, stCount, FirstPersonPlayerController.STACK_TORCH_ITEM);

        int wtCount = (IslandStandingTorchSystem.Instance != null) ? IslandStandingTorchSystem.Instance.wallTorchInventoryCount : 0;
        AddStackedCells(bagCells, new StorageCellEntry
        {
            id = StorageItemId.WallTorch,
            icon = iconTorch,
            iconTint = new Color(1.0f, 0.78f, 0.45f, 1f),
            name = Loc.T("Devor Mash'alasi", "Wall Torch", "Настенный факел"),
            description = Loc.T("Uy devoriga osiladigan kichik mash'ala.", "Wall-mounted cabin torch.", "Настенный факел."),
            storable = true,
            isHeld = (held == FirstPersonPlayerController.HotbarItemType.WallTorch)
        }, wtCount, FirstPersonPlayerController.STACK_TORCH_ITEM);

        if (player.hasTorch && bagCells.Count < TOTAL_CELLS)
        {
            bagCells.Add(new StorageCellEntry
            {
                id = StorageItemId.Torch,
                icon = iconTorch,
                iconTint = new Color(0.95f, 0.90f, 0.75f, 1f),
                name = Loc.T("Qo'l Mash'alasi", "Hand Torch", "Ручной факел"),
                description = Loc.T("Doimiy qo'l mash'alasi — doim o'zingiz bilan.", "Permanent hand torch — always kept in bag.", "Постоянный ручной факел."),
                count = 1,
                stackCap = 1,
                storable = false,
                isHeld = (held == FirstPersonPlayerController.HotbarItemType.Torch)
            });
        }

        AddStackedCells(bagCells, new StorageCellEntry
        {
            id = StorageItemId.RawFish,
            icon = iconFish,
            iconTint = new Color(0.75f, 0.90f, 1.0f, 1f),
            name = Loc.T("Xom Baliq", "Raw Fish", "Сырая рыба"),
            description = Loc.T("Gulxanda qovuring yoki itga bering.", "Cook at campfire or feed to dog.", "Пожарьте или отдайте собаке."),
            storable = true,
            isHeld = (held == FirstPersonPlayerController.HotbarItemType.Fish)
        }, player.fishCount, FirstPersonPlayerController.STACK_FOOD_HERB);

        int cFish = (IslandSurvivalVitals.Instance != null) ? IslandSurvivalVitals.Instance.cookedFishCount : 0;
        AddStackedCells(bagCells, new StorageCellEntry
        {
            id = StorageItemId.CookedFish,
            icon = iconFish,
            iconTint = new Color(1.0f, 0.72f, 0.34f, 1f),
            name = Loc.T("Qovurilgan Baliq", "Grilled Fish", "Жареная рыба"),
            description = Loc.T("+48 Ochlik va +25 Jon beradi.", "Restores +48 Hunger & +25 HP.", "+48 Сытости и +25 HP."),
            storable = true
        }, cFish, FirstPersonPlayerController.STACK_FOOD_HERB);

        AddStackedCells(bagCells, new StorageCellEntry
        {
            id = StorageItemId.RawMeat,
            icon = iconRawMeat,
            iconTint = Color.white,
            name = Loc.T("Xom Go'sht", "Raw Meat", "Сырое мясо"),
            description = Loc.T("Gulxanda qovurish uchun xom go'sht.", "Raw meat for grilling.", "Сырое мясо для жарки."),
            storable = true
        }, player.rawMeatCount, FirstPersonPlayerController.STACK_FOOD_HERB);

        int cMeat = (IslandSurvivalVitals.Instance != null) ? IslandSurvivalVitals.Instance.cookedMeatCount : 0;
        AddStackedCells(bagCells, new StorageCellEntry
        {
            id = StorageItemId.CookedMeat,
            icon = iconCookedMeat,
            iconTint = Color.white,
            name = Loc.T("Qovurilgan Go'sht", "Grilled Meat", "Жареное мясо"),
            description = Loc.T("+60 Ochlik va +32 Jon beradi.", "Restores +60 Hunger & +32 HP.", "+60 Сытости и +32 HP."),
            storable = true
        }, cMeat, FirstPersonPlayerController.STACK_FOOD_HERB);

        AddStackedCells(bagCells, new StorageCellEntry
        {
            id = StorageItemId.HealingHerb,
            icon = iconHerb,
            iconTint = Color.white,
            name = Loc.T("Dorivor Malham", "Healing Herb", "Лечебная трава"),
            description = Loc.T("+45 Jon tiklaydi ([Q]).", "Restores +45 Health ([Q]).", "+45 Здоровья ([Q])."),
            storable = true
        }, player.healingHerbs, FirstPersonPlayerController.STACK_FOOD_HERB);

        PlayerParachuteSystem ps = PlayerParachuteSystem.Instance;
        if (ps != null && (ps.hasParachutePacked || ps.parachuteCount > 0) && bagCells.Count < TOTAL_CELLS)
        {
            bagCells.Add(new StorageCellEntry
            {
                id = StorageItemId.Parachute,
                icon = iconParachute,
                iconTint = Color.white,
                name = Loc.T($"Parashyut (Lv.{ps.parachuteSpeedLevel})", $"Parachute (Lv.{ps.parachuteSpeedLevel})", $"Парашют (Lv.{ps.parachuteSpeedLevel})"),
                description = Loc.T("Doimiy jihoz — sumkada saqlanadi.", "Permanent flight gear.", "Постоянное снаряжение."),
                count = Mathf.Max(1, ps.parachuteCount),
                stackCap = 1,
                storable = false
            });
        }

        if (player.hasFlint && bagCells.Count < TOTAL_CELLS)
        {
            bagCells.Add(new StorageCellEntry
            {
                id = StorageItemId.Flint,
                icon = iconFlint,
                iconTint = Color.white,
                name = Loc.T("Chaqmoqtosh", "Flint", "Кремень"),
                description = Loc.T("Doimiy olov vositasi.", "Permanent fire starter.", "Постоянное огниво."),
                count = 1,
                stackCap = 1,
                storable = false
            });
        }

        if (player.goldCoins > 0 && bagCells.Count < TOTAL_CELLS)
        {
            bagCells.Add(new StorageCellEntry
            {
                id = StorageItemId.Gold,
                icon = iconCoin,
                iconTint = Color.white,
                name = Loc.T("Tilla Tangalar", "Gold Coins", "Золотые монеты"),
                description = Loc.T("Sandiqda xavfsiz saqlash mumkin.", "Store safely inside the house chest.", "Можно надёжно хранить в сундуке."),
                count = player.goldCoins,
                stackCap = CHEST_STACK_GOLD,
                storable = true
            });
        }
    }

    private void RebuildChestCells()
    {
        chestCells.Clear();

        if (hasStoredBucket)
        {
            int lv = Mathf.Clamp(storedBucketLevel <= 0 ? 1 : storedBucketLevel, 1, 3);
            int maxW = (IslandWaterBucketSystem.Instance != null)
                ? IslandWaterBucketSystem.Instance.GetCapacityForLevel(lv)
                : (lv == 1 ? 12 : (lv == 2 ? 22 : 35));
            chestCells.Add(new StorageCellEntry
            {
                id = StorageItemId.Bucket,
                icon = iconBucket,
                iconTint = Color.white,
                name = Loc.T($"Suv Chelagi (Lv.{lv})", $"Water Bucket (Lv.{lv})", $"Ведро воды (Lv.{lv})"),
                description = Loc.T($"Sandiqda saqlanmoqda ({storedBucketWater}/{maxW} suv).", $"Stored in chest ({storedBucketWater}/{maxW} water).", $"В сундуке ({storedBucketWater}/{maxW} воды)."),
                count = 1,
                stackCap = 1,
                storable = true,
                badgeOverride = $"{storedBucketWater}/{maxW}"
            });
        }

        AddStackedCells(chestCells, new StorageCellEntry
        {
            id = StorageItemId.Wood,
            icon = iconWood,
            iconTint = Color.white,
            name = Loc.T("Yog'och G'o'lasi", "Wood Logs", "Брёвна"),
            description = Loc.T("Sandiqdagi yog'och zaxirasi (1 katak = 50 ta).", "Wood stored in chest (50 per cell).", "Брёвна в сундуке (по 50)."),
            storable = true
        }, storedWood, CHEST_STACK_WOOD);

        AddStackedCells(chestCells, new StorageCellEntry
        {
            id = StorageItemId.Stone,
            icon = iconStone,
            iconTint = Color.white,
            name = Loc.T("Tosh", "Stone", "Камень"),
            description = Loc.T("Sandiqdagi tosh zaxirasi (1 katak = 50 ta).", "Stone stored in chest (50 per cell).", "Камень в сундуке (по 50)."),
            storable = true
        }, storedStone, CHEST_STACK_STONE);

        AddStackedCells(chestCells, new StorageCellEntry
        {
            id = StorageItemId.Spear,
            icon = iconSpear,
            iconTint = Color.white,
            name = Loc.T("Jangovar Nayza", "Combat Spear", "Боевое копьё"),
            description = Loc.T("Sandiqdagi nayzalar (1 katak = 20 ta).", "Spears stored in chest (20 per cell).", "Копья в сундуке (по 20)."),
            storable = true
        }, storedSpears, CHEST_STACK_SPEAR);

        AddStackedCells(chestCells, new StorageCellEntry
        {
            id = StorageItemId.Trap,
            icon = iconTrap,
            iconTint = Color.white,
            name = Loc.T("Tikanli Tuzoq", "Spike Trap", "Ловушка"),
            description = Loc.T("Sandiqdagi tuzoqlar (1 katak = 15 ta).", "Traps stored in chest (15 per cell).", "Ловушки в сундуке (по 15)."),
            storable = true
        }, storedTraps, CHEST_STACK_TRAP);

        AddStackedCells(chestCells, new StorageCellEntry
        {
            id = StorageItemId.StandingTorch,
            icon = iconTorch,
            iconTint = Color.white,
            name = Loc.T("Qo'riqlash Mash'alasi", "Standing Torch", "Сторожевой факел"),
            description = Loc.T("Sandiqdagi qo'riqlash mash'alalari.", "Standing torches stored in chest.", "Сторожевые факелы в сундуке."),
            storable = true
        }, storedStandingTorches, CHEST_STACK_TORCH);

        AddStackedCells(chestCells, new StorageCellEntry
        {
            id = StorageItemId.WallTorch,
            icon = iconTorch,
            iconTint = new Color(1.0f, 0.78f, 0.45f, 1f),
            name = Loc.T("Devor Mash'alasi", "Wall Torch", "Настенный факел"),
            description = Loc.T("Sandiqdagi devor mash'alalari.", "Wall torches stored in chest.", "Настенные факелы в сундуке."),
            storable = true
        }, storedWallTorches, CHEST_STACK_TORCH);

        AddStackedCells(chestCells, new StorageCellEntry
        {
            id = StorageItemId.RawFish,
            icon = iconFish,
            iconTint = new Color(0.75f, 0.90f, 1.0f, 1f),
            name = Loc.T("Xom Baliq", "Raw Fish", "Сырая рыба"),
            description = Loc.T("Sandiqdagi xom baliq zaxirasi.", "Raw fish stored in chest.", "Сырая рыба в сундуке."),
            storable = true
        }, storedRawFish, CHEST_STACK_FOOD_HERB);

        AddStackedCells(chestCells, new StorageCellEntry
        {
            id = StorageItemId.CookedFish,
            icon = iconFish,
            iconTint = new Color(1.0f, 0.72f, 0.34f, 1f),
            name = Loc.T("Qovurilgan Baliq", "Grilled Fish", "Жареная рыба"),
            description = Loc.T("Sandiqdagi pishgan baliq zaxirasi.", "Grilled fish stored in chest.", "Жареная рыба в сундуке."),
            storable = true
        }, storedFish, CHEST_STACK_FOOD_HERB);

        AddStackedCells(chestCells, new StorageCellEntry
        {
            id = StorageItemId.RawMeat,
            icon = iconRawMeat,
            iconTint = Color.white,
            name = Loc.T("Xom Go'sht", "Raw Meat", "Сырое мясо"),
            description = Loc.T("Sandiqdagi xom go'sht zaxirasi.", "Raw meat stored in chest.", "Сырое мясо в сундуке."),
            storable = true
        }, storedRawMeat, CHEST_STACK_FOOD_HERB);

        AddStackedCells(chestCells, new StorageCellEntry
        {
            id = StorageItemId.CookedMeat,
            icon = iconCookedMeat,
            iconTint = Color.white,
            name = Loc.T("Qovurilgan Go'sht", "Grilled Meat", "Жареное мясо"),
            description = Loc.T("Sandiqdagi pishgan go'sht zaxirasi.", "Grilled meat stored in chest.", "Жареное мясо в сундуке."),
            storable = true
        }, storedCookedMeat, CHEST_STACK_FOOD_HERB);

        AddStackedCells(chestCells, new StorageCellEntry
        {
            id = StorageItemId.HealingHerb,
            icon = iconHerb,
            iconTint = Color.white,
            name = Loc.T("Dorivor Malham", "Healing Herb", "Лечебная трава"),
            description = Loc.T("Sandiqdagi malham zaxirasi.", "Healing herbs stored in chest.", "Лечебные травы в сундуке."),
            storable = true
        }, storedHerbs, CHEST_STACK_FOOD_HERB);

        if (storedGold > 0 && chestCells.Count < TOTAL_CELLS)
        {
            chestCells.Add(new StorageCellEntry
            {
                id = StorageItemId.Gold,
                icon = iconCoin,
                iconTint = Color.white,
                name = Loc.T("Tilla Tangalar", "Gold Coins", "Золотые монеты"),
                description = Loc.T("Sandiqda saqlangan tillalar.", "Gold stored safely in chest.", "Золото в сундуке."),
                count = storedGold,
                stackCap = CHEST_STACK_GOLD,
                storable = true
            });
        }
    }

    public int GetChestUsedSlots()
    {
        int used = 0;
        if (hasStoredBucket) used++;
        used += FirstPersonPlayerController.CountStacks(storedWood, CHEST_STACK_WOOD);
        used += FirstPersonPlayerController.CountStacks(storedStone, CHEST_STACK_STONE);
        used += FirstPersonPlayerController.CountStacks(storedSpears, CHEST_STACK_SPEAR);
        used += FirstPersonPlayerController.CountStacks(storedTraps, CHEST_STACK_TRAP);
        used += FirstPersonPlayerController.CountStacks(storedStandingTorches, CHEST_STACK_TORCH);
        used += FirstPersonPlayerController.CountStacks(storedWallTorches, CHEST_STACK_TORCH);
        used += FirstPersonPlayerController.CountStacks(storedRawFish, CHEST_STACK_FOOD_HERB);
        used += FirstPersonPlayerController.CountStacks(storedFish, CHEST_STACK_FOOD_HERB);
        used += FirstPersonPlayerController.CountStacks(storedRawMeat, CHEST_STACK_FOOD_HERB);
        used += FirstPersonPlayerController.CountStacks(storedCookedMeat, CHEST_STACK_FOOD_HERB);
        used += FirstPersonPlayerController.CountStacks(storedHerbs, CHEST_STACK_FOOD_HERB);
        if (storedGold > 0) used++;
        return used;
    }

    private int GetChestStackLimit(StorageItemId id)
    {
        switch (id)
        {
            case StorageItemId.Wood: return CHEST_STACK_WOOD;
            case StorageItemId.Stone: return CHEST_STACK_STONE;
            case StorageItemId.Spear: return CHEST_STACK_SPEAR;
            case StorageItemId.Trap: return CHEST_STACK_TRAP;
            case StorageItemId.StandingTorch:
            case StorageItemId.WallTorch: return CHEST_STACK_TORCH;
            case StorageItemId.RawFish:
            case StorageItemId.CookedFish:
            case StorageItemId.RawMeat:
            case StorageItemId.CookedMeat:
            case StorageItemId.HealingHerb: return CHEST_STACK_FOOD_HERB;
            case StorageItemId.Gold: return CHEST_STACK_GOLD;
            case StorageItemId.Bucket: return 1;
            default: return 0;
        }
    }

    private int GetPlayerStackLimit(StorageItemId id)
    {
        switch (id)
        {
            case StorageItemId.Wood: return FirstPersonPlayerController.STACK_WOOD;
            case StorageItemId.Stone: return FirstPersonPlayerController.STACK_STONE;
            case StorageItemId.Spear: return FirstPersonPlayerController.STACK_SPEAR;
            case StorageItemId.Trap: return FirstPersonPlayerController.STACK_TRAP;
            case StorageItemId.StandingTorch:
            case StorageItemId.WallTorch: return FirstPersonPlayerController.STACK_TORCH_ITEM;
            case StorageItemId.RawFish:
            case StorageItemId.CookedFish:
            case StorageItemId.RawMeat:
            case StorageItemId.CookedMeat:
            case StorageItemId.HealingHerb: return FirstPersonPlayerController.STACK_FOOD_HERB;
            case StorageItemId.Gold: return CHEST_STACK_GOLD;
            case StorageItemId.Bucket: return 1;
            default: return 0;
        }
    }

    private int GetChestCount(StorageItemId id)
    {
        switch (id)
        {
            case StorageItemId.Bucket: return hasStoredBucket ? 1 : 0;
            case StorageItemId.Wood: return storedWood;
            case StorageItemId.Stone: return storedStone;
            case StorageItemId.Spear: return storedSpears;
            case StorageItemId.Trap: return storedTraps;
            case StorageItemId.StandingTorch: return storedStandingTorches;
            case StorageItemId.WallTorch: return storedWallTorches;
            case StorageItemId.RawFish: return storedRawFish;
            case StorageItemId.CookedFish: return storedFish;
            case StorageItemId.RawMeat: return storedRawMeat;
            case StorageItemId.CookedMeat: return storedCookedMeat;
            case StorageItemId.HealingHerb: return storedHerbs;
            case StorageItemId.Gold: return storedGold;
            default: return 0;
        }
    }

    private int GetPlayerCount(StorageItemId id)
    {
        if (player == null) return 0;
        switch (id)
        {
            case StorageItemId.Bucket:
                return (IslandWaterBucketSystem.Instance != null && IslandWaterBucketSystem.Instance.hasBucket) ? 1 : 0;
            case StorageItemId.Wood: return player.woodCount;
            case StorageItemId.Stone: return player.stoneCount;
            case StorageItemId.Spear:
                return (IslandWeaponAndCraftSystem.Instance != null) ? IslandWeaponAndCraftSystem.Instance.spearCount : 0;
            case StorageItemId.Trap:
                return (IslandWeaponAndCraftSystem.Instance != null) ? IslandWeaponAndCraftSystem.Instance.trapCount : 0;
            case StorageItemId.StandingTorch:
                return (IslandStandingTorchSystem.Instance != null) ? IslandStandingTorchSystem.Instance.torchInventoryCount : 0;
            case StorageItemId.WallTorch:
                return (IslandStandingTorchSystem.Instance != null) ? IslandStandingTorchSystem.Instance.wallTorchInventoryCount : 0;
            case StorageItemId.RawFish: return player.fishCount;
            case StorageItemId.CookedFish:
                return (IslandSurvivalVitals.Instance != null) ? IslandSurvivalVitals.Instance.cookedFishCount : 0;
            case StorageItemId.RawMeat: return player.rawMeatCount;
            case StorageItemId.CookedMeat:
                return (IslandSurvivalVitals.Instance != null) ? IslandSurvivalVitals.Instance.cookedMeatCount : 0;
            case StorageItemId.HealingHerb: return player.healingHerbs;
            case StorageItemId.Gold: return player.goldCoins;
            default: return 0;
        }
    }

    private int GetMaxAddableToChest(StorageItemId id)
    {
        int freeCells = Mathf.Max(0, TOTAL_CELLS - GetChestUsedSlots());
        if (id == StorageItemId.Bucket)
        {
            return (!hasStoredBucket && freeCells >= 1) ? 1 : 0;
        }
        if (id == StorageItemId.Gold)
        {
            if (storedGold > 0) return Mathf.Max(0, CHEST_STACK_GOLD - storedGold);
            return (freeCells >= 1) ? CHEST_STACK_GOLD : 0;
        }
        int stackCap = GetChestStackLimit(id);
        if (stackCap <= 0) return 0;
        int cur = GetChestCount(id);
        int rem = (cur > 0) ? (cur % stackCap) : 0;
        int partial = (rem > 0) ? (stackCap - rem) : 0;
        return partial + freeCells * stackCap;
    }

    private void ShowChestFullWarning()
    {
        if (player == null) return;
        player.ShowNotification(Loc.T(
            $"<color=#FF5555>📦 <b>SANDIQ KATAKLARI TO'LDI ({TOTAL_CELLS}/{TOTAL_CELLS})!</b> Avval ba'zi narsalarni oling.</color>",
            $"<color=#FF5555>📦 <b>STORAGE CHEST FULL ({TOTAL_CELLS}/{TOTAL_CELLS})!</b> Take some items out first.</color>",
            $"<color=#FF5555>📦 <b>СУНДУК ПЕРЕПОЛНЕН ({TOTAL_CELLS}/{TOTAL_CELLS})!</b> Сначала заберите часть вещей.</color>"
        ), 3.0f);
    }

    #endregion

    #region Transfer Logic

    private bool TransferToChest(StorageItemId id, int requestedAmount, bool quiet = false)
    {
        if (player == null || requestedAmount <= 0) return false;

        int playerHas = GetPlayerCount(id);
        if (playerHas <= 0) return false;

        if (id == StorageItemId.Bucket)
        {
            if (GetMaxAddableToChest(id) <= 0)
            {
                if (!quiet) ShowChestFullWarning();
                return false;
            }
            IslandWaterBucketSystem wb = IslandWaterBucketSystem.Instance;
            if (wb == null || !wb.hasBucket) return false;

            storedBucketLevel = Mathf.Clamp(wb.bucketCapacityLevel, 1, 3);
            storedBucketWater = Mathf.Max(0, wb.waterCharges);
            hasStoredBucket = true;

            wb.SetHoldingBucket(false);
            wb.hasBucket = false;
            wb.waterCharges = 0;
            player.ApplyActiveHotbarSlot();
            isDirty = true;
            if (!quiet) PlayMoveSfx(1.04f);
            return true;
        }

        int maxChestAdd = GetMaxAddableToChest(id);
        int amt = Mathf.Min(requestedAmount, playerHas, maxChestAdd);
        if (amt <= 0)
        {
            if (!quiet) ShowChestFullWarning();
            return false;
        }

        switch (id)
        {
            case StorageItemId.Wood: player.woodCount -= amt; storedWood += amt; break;
            case StorageItemId.Stone: player.stoneCount -= amt; storedStone += amt; break;
            case StorageItemId.Gold: player.goldCoins -= amt; storedGold += amt; break;
            case StorageItemId.RawFish: player.fishCount -= amt; storedRawFish += amt; player.ApplyActiveHotbarSlot(); break;
            case StorageItemId.CookedFish:
                if (IslandSurvivalVitals.Instance == null) return false;
                IslandSurvivalVitals.Instance.cookedFishCount -= amt;
                storedFish += amt;
                break;
            case StorageItemId.RawMeat: player.rawMeatCount -= amt; storedRawMeat += amt; break;
            case StorageItemId.CookedMeat:
                if (IslandSurvivalVitals.Instance == null) return false;
                IslandSurvivalVitals.Instance.cookedMeatCount -= amt;
                storedCookedMeat += amt;
                break;
            case StorageItemId.HealingHerb: player.healingHerbs -= amt; storedHerbs += amt; break;
            case StorageItemId.Spear:
                if (IslandWeaponAndCraftSystem.Instance == null) return false;
                IslandWeaponAndCraftSystem.Instance.spearCount -= amt;
                storedSpears += amt;
                player.ApplyActiveHotbarSlot();
                break;
            case StorageItemId.Trap:
                if (IslandWeaponAndCraftSystem.Instance == null) return false;
                IslandWeaponAndCraftSystem.Instance.trapCount -= amt;
                storedTraps += amt;
                break;
            case StorageItemId.StandingTorch:
                if (IslandStandingTorchSystem.Instance == null) return false;
                IslandStandingTorchSystem.Instance.torchInventoryCount -= amt;
                storedStandingTorches += amt;
                player.ApplyActiveHotbarSlot();
                break;
            case StorageItemId.WallTorch:
                if (IslandStandingTorchSystem.Instance == null) return false;
                IslandStandingTorchSystem.Instance.wallTorchInventoryCount -= amt;
                storedWallTorches += amt;
                player.ApplyActiveHotbarSlot();
                break;
            default:
                return false;
        }

        isDirty = true;
        if (!quiet) PlayMoveSfx(1.04f);
        return true;
    }

    private bool TransferToBackpack(StorageItemId id, int requestedAmount, bool quiet = false)
    {
        if (player == null || requestedAmount <= 0) return false;

        int chestHas = GetChestCount(id);
        if (chestHas <= 0) return false;

        if (id == StorageItemId.Bucket)
        {
            IslandWaterBucketSystem wb = IslandWaterBucketSystem.Instance;
            if (wb == null) return false;
            if (wb.hasBucket)
            {
                if (!quiet)
                {
                    player.ShowNotification(Loc.T(
                        "<color=#FFAA44>🪣 Sumkangizda allaqachon suv chelagi bor!</color>",
                        "<color=#FFAA44>🪣 You already carry a water bucket in your bag!</color>",
                        "<color=#FFAA44>🪣 У вас в рюкзаке уже есть ведро!</color>"
                    ), 2.5f);
                }
                return false;
            }
            if (!player.CanFitInBackpack(1))
            {
                if (!quiet) player.ShowBackpackFullWarning(1);
                return false;
            }

            wb.hasBucket = true;
            wb.bucketCapacityLevel = Mathf.Clamp(storedBucketLevel <= 0 ? 1 : storedBucketLevel, 1, 3);
            wb.ApplyCapacityLevelStats();
            wb.waterCharges = Mathf.Clamp(storedBucketWater, 0, wb.maxWaterCharges);
            wb.SetHoldingBucket(false);

            hasStoredBucket = false;
            storedBucketWater = 0;
            player.ApplyActiveHotbarSlot();
            isDirty = true;
            if (!quiet) PlayMoveSfx(0.95f);
            return true;
        }

        int amt;
        if (id == StorageItemId.Gold)
        {
            amt = Mathf.Min(requestedAmount, chestHas);
        }
        else
        {
            int playerLimit = GetPlayerStackLimit(id);
            if (playerLimit <= 0) return false;
            int maxAdd = player.GetMaxAddableForStack(GetPlayerCount(id), playerLimit);
            amt = Mathf.Min(requestedAmount, chestHas, maxAdd);
            if (amt <= 0)
            {
                if (!quiet) player.ShowBackpackFullWarning(1);
                return false;
            }
        }

        switch (id)
        {
            case StorageItemId.Wood: storedWood -= amt; player.woodCount += amt; break;
            case StorageItemId.Stone: storedStone -= amt; player.stoneCount += amt; break;
            case StorageItemId.Gold: storedGold -= amt; player.goldCoins += amt; break;
            case StorageItemId.RawFish: storedRawFish -= amt; player.fishCount += amt; break;
            case StorageItemId.CookedFish:
                if (IslandSurvivalVitals.Instance == null) return false;
                storedFish -= amt;
                IslandSurvivalVitals.Instance.cookedFishCount += amt;
                break;
            case StorageItemId.RawMeat: storedRawMeat -= amt; player.rawMeatCount += amt; break;
            case StorageItemId.CookedMeat:
                if (IslandSurvivalVitals.Instance == null) return false;
                storedCookedMeat -= amt;
                IslandSurvivalVitals.Instance.cookedMeatCount += amt;
                break;
            case StorageItemId.HealingHerb: storedHerbs -= amt; player.healingHerbs += amt; break;
            case StorageItemId.Spear:
                if (IslandWeaponAndCraftSystem.Instance == null) return false;
                storedSpears -= amt;
                IslandWeaponAndCraftSystem.Instance.spearCount += amt;
                break;
            case StorageItemId.Trap:
                if (IslandWeaponAndCraftSystem.Instance == null) return false;
                storedTraps -= amt;
                IslandWeaponAndCraftSystem.Instance.trapCount += amt;
                break;
            case StorageItemId.StandingTorch:
                if (IslandStandingTorchSystem.Instance == null) return false;
                storedStandingTorches -= amt;
                IslandStandingTorchSystem.Instance.torchInventoryCount += amt;
                break;
            case StorageItemId.WallTorch:
                if (IslandStandingTorchSystem.Instance == null) return false;
                storedWallTorches -= amt;
                IslandStandingTorchSystem.Instance.wallTorchInventoryCount += amt;
                break;
            default:
                return false;
        }

        isDirty = true;
        if (!quiet) PlayMoveSfx(0.95f);
        return true;
    }

    private void DepositAllFromBackpack()
    {
        if (player == null) return;
        StorageItemId[] order = new[]
        {
            StorageItemId.Wood, StorageItemId.Stone, StorageItemId.Gold,
            StorageItemId.CookedFish, StorageItemId.RawFish,
            StorageItemId.CookedMeat, StorageItemId.RawMeat,
            StorageItemId.HealingHerb, StorageItemId.Spear, StorageItemId.Trap,
            StorageItemId.StandingTorch, StorageItemId.WallTorch
        };

        bool anyMoved = false;
        bool chestFull = false;
        for (int i = 0; i < order.Length; i++)
        {
            int has = GetPlayerCount(order[i]);
            if (has <= 0) continue;
            if (TransferToChest(order[i], has, true))
            {
                anyMoved = true;
                if (GetPlayerCount(order[i]) > 0) chestFull = true;
            }
            else if (GetMaxAddableToChest(order[i]) <= 0)
            {
                chestFull = true;
            }
        }

        if (anyMoved)
        {
            PlayMoveSfx(1.06f);
            player.ShowNotification(
                chestFull
                    ? Loc.T("<color=#FFD755>📦 Sandiq to'lguncha resurslar joylandi!</color>", "<color=#FFD755>📦 Deposited items until chest was full!</color>", "<color=#FFD755>📦 Вещи сложены до заполнения сундука!</color>")
                    : Loc.T("<color=#7CFC00>📦 Barcha resurslar sandiqqa joylandi!</color>", "<color=#7CFC00>📦 All resources stored in chest!</color>", "<color=#7CFC00>📦 Все ресурсы сложены в сундук!</color>"),
                2.5f);
        }
        else if (chestFull)
        {
            ShowChestFullWarning();
        }
    }

    private void WithdrawAllToBackpack()
    {
        if (player == null) return;
        StorageItemId[] order = new[]
        {
            StorageItemId.Gold,
            StorageItemId.CookedFish, StorageItemId.CookedMeat, StorageItemId.HealingHerb,
            StorageItemId.RawFish, StorageItemId.RawMeat,
            StorageItemId.Spear, StorageItemId.Trap,
            StorageItemId.StandingTorch, StorageItemId.WallTorch,
            StorageItemId.Wood, StorageItemId.Stone,
            StorageItemId.Bucket
        };

        bool anyMoved = false;
        bool bagFull = false;
        for (int i = 0; i < order.Length; i++)
        {
            int has = GetChestCount(order[i]);
            if (has <= 0) continue;
            if (TransferToBackpack(order[i], has, true))
            {
                anyMoved = true;
                if (GetChestCount(order[i]) > 0) bagFull = true;
            }
            else if (order[i] != StorageItemId.Bucket)
            {
                bagFull = true;
            }
        }

        if (anyMoved)
        {
            PlayMoveSfx(0.95f);
            player.ShowNotification(
                bagFull
                    ? Loc.T("<color=#FFD755>🎒 Sumka to'lguncha buyumlar olindi!</color>", "<color=#FFD755>🎒 Took items until your backpack was full!</color>", "<color=#FFD755>🎒 Забрали вещи до заполнения рюкзака!</color>")
                    : Loc.T("<color=#7CFC00>🎒 Sandiqdagi narsalar sumkaga olindi!</color>", "<color=#7CFC00>🎒 Took all stored items into backpack!</color>", "<color=#7CFC00>🎒 Все предметы перенесены в рюкзак!</color>"),
                2.5f);
        }
        else if (bagFull)
        {
            player.ShowBackpackFullWarning(1);
        }
    }

    #endregion

    #region Dual-Grid Drag & Drop UI

    private int ComputeStorageStateHash()
    {
        unchecked
        {
            int h = 17;
            h = h * 31 + (int)Loc.CurrentLanguage;
            if (player != null)
            {
                h = h * 31 + (player.hasAxe ? 1 : 0);
                h = h * 31 + (player.hasTorch ? 1 : 0);
                h = h * 31 + (player.hasFlint ? 1 : 0);
                h = h * 31 + player.backpackLevel;
                h = h * 31 + (int)player.GetCurrentHotbarItemType();
                h = h * 31 + player.woodCount;
                h = h * 31 + player.stoneCount;
                h = h * 31 + player.goldCoins;
                h = h * 31 + player.fishCount;
                h = h * 31 + player.rawMeatCount;
                h = h * 31 + player.healingHerbs;
            }
            IslandWaterBucketSystem wb = IslandWaterBucketSystem.Instance;
            if (wb != null)
            {
                h = h * 31 + (wb.hasBucket ? 1 : 0);
                h = h * 31 + wb.bucketCapacityLevel;
                h = h * 31 + wb.waterCharges;
            }
            IslandWeaponAndCraftSystem wc = IslandWeaponAndCraftSystem.Instance;
            if (wc != null)
            {
                h = h * 31 + wc.spearCount;
                h = h * 31 + wc.trapCount;
            }
            IslandStandingTorchSystem st = IslandStandingTorchSystem.Instance;
            if (st != null)
            {
                h = h * 31 + st.torchInventoryCount;
                h = h * 31 + st.wallTorchInventoryCount;
            }
            IslandSurvivalVitals sv = IslandSurvivalVitals.Instance;
            if (sv != null)
            {
                h = h * 31 + sv.cookedFishCount;
                h = h * 31 + sv.cookedMeatCount;
            }
            PlayerParachuteSystem ps = PlayerParachuteSystem.Instance;
            if (ps != null)
            {
                h = h * 31 + (ps.hasParachutePacked ? 1 : 0);
                h = h * 31 + ps.parachuteCount;
                h = h * 31 + ps.parachuteSpeedLevel;
            }
            h = h * 31 + (hasStoredBucket ? 1 : 0);
            h = h * 31 + storedBucketWater;
            h = h * 31 + storedBucketLevel;
            h = h * 31 + storedWood;
            h = h * 31 + storedStone;
            h = h * 31 + storedGold;
            h = h * 31 + storedFish;
            h = h * 31 + storedRawFish;
            h = h * 31 + storedRawMeat;
            h = h * 31 + storedCookedMeat;
            h = h * 31 + storedHerbs;
            h = h * 31 + storedSpears;
            h = h * 31 + storedTraps;
            h = h * 31 + storedStandingTorches;
            h = h * 31 + storedWallTorches;
            return h;
        }
    }

    void OnGUI()
    {
        if (!isChestOpen || player == null || IslandDemoMenuManager.IsMenuOpen) return;
        EnsureAssets();

        GUI.depth = -62;
        Event e = Event.current;
        if (e.type == EventType.Layout || (isDirty && bagCells.Count == 0 && chestCells.Count == 0))
        {
            int curHash = ComputeStorageStateHash();
            if (isDirty || curHash != lastBuiltStateHash)
            {
                RebuildBackpackCells();
                RebuildChestCells();
                lastBuiltStateHash = curHash;
                isDirty = false;
            }
        }
        Vector2 mousePos = e.mousePosition;

        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), overlayTex);

        float w = Mathf.Min(Screen.width - 28f, 1020f);
        float h = Mathf.Min(Screen.height - 28f, 610f);
        Rect box = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        GUI.DrawTexture(box, panelBgTex);

        // 1. Yuqori sarlavha paneli (Header):
        Rect headerRect = new Rect(box.x + 12f, box.y + 12f, w - 24f, 62f);
        GUI.DrawTexture(headerRect, headerBgTex);

        if (iconStorage != null)
        {
            GUI.DrawTexture(new Rect(headerRect.x + 14f, headerRect.y + 11f, 40f, 40f), iconStorage, ScaleMode.ScaleToFit, true);
        }
        GUI.Label(new Rect(headerRect.x + 62f, headerRect.y + 6f, 430f, 28f),
            Loc.T("KATTA SAQLASH SANDIG'I", "GRAND STORAGE CHEST", "БОЛЬШОЙ СУНДУК ХРАНЕНИЯ"), titleStyle);
        GUI.Label(new Rect(headerRect.x + 62f, headerRect.y + 34f, 520f, 20f),
            Loc.T("Narsani sichqoncha bilan sudrab narigi tomonga tashlang, o'ng tugma (1 ta) yoki 2× bosing",
                  "Drag & drop any cell across panels, right-click for 1, or double-click a stack",
                  "Перетаскивайте ячейки мышью, ПКМ — 1 шт., двойной клик — вся ячейка"),
            subtitleStyle);

        // Tilla pill + Yopish [×]:
        Rect goldPill = new Rect(headerRect.xMax - 205f, headerRect.y + 15f, 150f, 32f);
        GUI.DrawTexture(goldPill, slotEmptyTex);
        if (iconCoin != null) GUI.DrawTexture(new Rect(goldPill.x + 8f, goldPill.y + 6f, 20f, 20f), iconCoin, ScaleMode.ScaleToFit, true);
        GUI.Label(new Rect(goldPill.x + 32f, goldPill.y, 112f, 32f),
            $"{Loc.T("Tilla:", "Gold:", "Золото:")} <color=#FFD740>{player.goldCoins}</color>", pillStyle);

        if (GUI.Button(new Rect(headerRect.xMax - 44f, headerRect.y + 13f, 34f, 34f), "×", btnRedStyle))
        {
            SetChestOpen(false);
            return;
        }

        // Layout hisob-kitobi:
        float bodyY = headerRect.yMax + 12f;
        float footerH = 54f;
        float bodyH = box.yMax - 12f - footerH - bodyY;
        float centerW = 158f;
        float gap = 12f;
        float cardW = (w - 24f - centerW - gap * 2f) * 0.5f;

        Rect leftCard = new Rect(box.x + 12f, bodyY, cardW, bodyH);
        Rect centerCard = new Rect(leftCard.xMax + gap, bodyY, centerW, bodyH);
        Rect rightCard = new Rect(centerCard.xMax + gap, bodyY, cardW, bodyH);

        bool dragFromBag = isDragging && dragCandidateSide == PanelSide.Backpack;
        bool dragFromChest = isDragging && dragCandidateSide == PanelSide.Chest;

        PendingTransfer pending = default;
        bool reqDepositAll = false;
        bool reqWithdrawAll = false;

        // 2. CHAP PANEL: MENING SUMKAM (Backpack Grid):
        int bagUsed = player.GetUsedBackpackSlots();
        int bagCap = player.GetBackpackCapacity();
        int bagFree = Mathf.Max(0, bagCap - bagUsed);
        DrawGridPanel(
            leftCard, PanelSide.Backpack,
            Loc.T("🎒 MENING SUMKAM", "🎒 MY BACKPACK", "🎒 МОЙ РЮКЗАК"),
            $"Lv.{player.backpackLevel} • {bagUsed}/{bagCap} {Loc.T("katak", "cells", "яч.")} ({Loc.T("Bo'sh:", "Free:", "Своб.:")} {bagFree})",
            bagCap, bagUsed / (float)Mathf.Max(1, bagCap), progressFillGreenTex,
            bagCells, dragFromChest,
            Loc.T("📥 SUMKAGA OLISH — SHU YERGA TASHLANG", "📥 DROP HERE TO MOVE TO BAG", "📥 БРОСЬТЕ СЮДА ЧТОБЫ ВЗЯТЬ"),
            Loc.T("📥 1 TA OLISH", "📥 TAKE 1", "📥 ВЗЯТЬ 1"),
            Loc.T("📥 BUTUN KATAK", "📥 TAKE STACK", "📥 ВСЮ ЯЧЕЙКУ"),
            mousePos, e, ref pending);

        // 3. O'NG PANEL: SAQLASH SANDIG'I (Chest Grid):
        int chestUsed = GetChestUsedSlots();
        int chestFree = Mathf.Max(0, TOTAL_CELLS - chestUsed);
        DrawGridPanel(
            rightCard, PanelSide.Chest,
            Loc.T("📦 SAQLASH SANDIG'I", "📦 STORAGE CHEST", "📦 СУНДУК"),
            $"{chestUsed}/{TOTAL_CELLS} {Loc.T("katak", "cells", "яч.")} ({Loc.T("Bo'sh:", "Free:", "Своб.:")} {chestFree})",
            TOTAL_CELLS, chestUsed / (float)TOTAL_CELLS, progressFillGoldTex,
            chestCells, dragFromBag,
            Loc.T("📥 SANDIQQA JOYLASH — SHU YERGA TASHLANG", "📥 DROP HERE TO STORE IN CHEST", "📥 БРОСЬТЕ СЮДА ЧТОБЫ СЛОЖИТЬ"),
            Loc.T("📥 1 TA JOYLASH", "📥 STORE 1", "📥 СЛОЖИТЬ 1"),
            Loc.T("📥 BUTUN KATAK", "📥 STORE STACK", "📥 ВСЮ ЯЧЕЙКУ"),
            mousePos, e, ref pending);

        // 4. O'RTA USTUN: Tanlangan Buyum va Tezkor O'tkazish Tugmalari:
        DrawCenterColumn(centerCard, ref pending);

        // 5. Drag boshlash va Drop tekshiruvi:
        if (e.type == EventType.MouseDrag && e.button == 0 && dragCandidateIndex >= 0 && !isDragging)
        {
            if (Vector2.Distance(mousePos, dragStartMouse) > 8f)
            {
                List<StorageCellEntry> srcList = (dragCandidateSide == PanelSide.Backpack) ? bagCells : chestCells;
                if (dragCandidateIndex < srcList.Count && srcList[dragCandidateIndex].storable)
                {
                    isDragging = true;
                    dragItemId = srcList[dragCandidateIndex].id;
                    dragStackCount = srcList[dragCandidateIndex].count;
                    dragIcon = srcList[dragCandidateIndex].icon;
                    dragTint = srcList[dragCandidateIndex].iconTint;
                    e.Use();
                }
            }
        }

        if (e.type == EventType.MouseUp && e.button == 0)
        {
            if (isDragging && dragItemId.HasValue)
            {
                if (dragFromBag && rightCard.Contains(mousePos))
                {
                    Rect oneRect = GetDropStripHalfRect(rightCard, true);
                    int amt = oneRect.Contains(mousePos) ? 1 : Mathf.Max(1, dragStackCount);
                    pending = new PendingTransfer { hasWork = true, toSide = PanelSide.Chest, itemId = dragItemId.Value, amount = amt };
                }
                else if (dragFromChest && leftCard.Contains(mousePos))
                {
                    Rect oneRect = GetDropStripHalfRect(leftCard, true);
                    int amt = oneRect.Contains(mousePos) ? 1 : Mathf.Max(1, dragStackCount);
                    pending = new PendingTransfer { hasWork = true, toSide = PanelSide.Backpack, itemId = dragItemId.Value, amount = amt };
                }
                ResetDragState();
                e.Use();
            }
            else
            {
                dragCandidateIndex = -1;
            }
        }

        // 6. Pastki umumiy harakatlar paneli (Footer):
        Rect footerRect = new Rect(box.x + 12f, box.yMax - 52f, w - 24f, 40f);
        if (GUI.Button(new Rect(footerRect.x, footerRect.y, 240f, 38f),
            Loc.T("📥 HAMMASINI SANDIQQA", "📥 DEPOSIT ALL TO CHEST", "📥 СЛОЖИТЬ ВСЁ"), btnGoldStyle))
        {
            reqDepositAll = true;
        }
        if (GUI.Button(new Rect(footerRect.x + 252f, footerRect.y, 240f, 38f),
            Loc.T("📤 HAMMASINI SUMKAGA", "📤 TAKE ALL TO BAG", "📤 ЗАБРАТЬ ВСЁ"), btnStyle))
        {
            reqWithdrawAll = true;
        }

        GUI.Label(new Rect(footerRect.x + 506f, footerRect.y, footerRect.width - 680f, 38f),
            Loc.T("💡 Kema sandig'i endi Oqsoqol uyida xavfsiz saqlanadi",
                  "💡 House chest keeps your gear safe from monsters",
                  "💡 Сундук в доме Старейшины надёжно хранит припасы"),
            footerStyle);

        if (GUI.Button(new Rect(footerRect.xMax - 160f, footerRect.y, 160f, 38f),
            Loc.T("YOPISH [E / ESC]", "CLOSE [E / ESC]", "ЗАКРЫТЬ [E / ESC]"), btnRedStyle))
        {
            SetChestOpen(false);
            return;
        }

        // 7. Kursorga ilashgan sudralayotgan buyum ikonkasi (eng ustki qavat):
        if (isDragging && dragIcon != null)
        {
            Rect floatBox = new Rect(mousePos.x - 29f, mousePos.y - 29f, 58f, 58f);
            GUI.DrawTexture(floatBox, slotSelectedTex);
            Color prev = GUI.color;
            GUI.color = dragTint;
            GUI.DrawTexture(new Rect(floatBox.x + 8f, floatBox.y + 8f, 42f, 42f), dragIcon, ScaleMode.ScaleToFit, true);
            GUI.color = prev;
            if (dragStackCount > 1)
            {
                string txt = dragStackCount.ToString();
                float bw = Mathf.Max(20f, txt.Length * 7f + 8f);
                Rect bRect = new Rect(floatBox.xMax - bw - 3f, floatBox.yMax - 18f, bw, 15f);
                GUI.DrawTexture(bRect, badgeBgTex);
                GUI.Label(bRect, txt, slotCountStyle);
            }
        }

        // 8. Barcha o'zgartirishlarni GUI tugagandan keyin xavfsiz bajarish:
        if (pending.hasWork)
        {
            if (pending.toSide == PanelSide.Chest)
                TransferToChest(pending.itemId, pending.amount);
            else
                TransferToBackpack(pending.itemId, pending.amount);
            isDirty = true;
        }
        if (reqDepositAll)
        {
            DepositAllFromBackpack();
            isDirty = true;
        }
        if (reqWithdrawAll)
        {
            WithdrawAllToBackpack();
            isDirty = true;
        }
    }

    private Rect GetDropStripHalfRect(Rect cardRect, bool leftHalf)
    {
        float stripY = cardRect.yMax - 48f;
        float stripW = cardRect.width - 24f;
        float halfW = (stripW - 8f) * 0.5f;
        return leftHalf
            ? new Rect(cardRect.x + 12f, stripY, halfW, 38f)
            : new Rect(cardRect.x + 12f + halfW + 8f, stripY, halfW, 38f);
    }

    private void DrawGridPanel(
        Rect cardRect,
        PanelSide side,
        string headerTitle,
        string metaText,
        int unlockedCap,
        float fillFrac,
        Texture2D fillTex,
        List<StorageCellEntry> entries,
        bool isValidDropTarget,
        string dropBannerText,
        string dropOneText,
        string dropStackText,
        Vector2 mousePos,
        Event e,
        ref PendingTransfer pending)
    {
        bool hoveredCard = cardRect.Contains(mousePos);
        GUI.DrawTexture(cardRect, (isValidDropTarget && hoveredCard) ? cardDropActiveTex : cardBgTex);

        // Panel sarlavhasi + sig'im chizig'i:
        GUI.Label(new Rect(cardRect.x + 12f, cardRect.y + 8f, 185f, 24f), headerTitle, panelHeaderStyle);
        GUI.Label(new Rect(cardRect.x + 190f, cardRect.y + 8f, cardRect.width - 202f, 24f), metaText, panelMetaStyle);

        Rect barRect = new Rect(cardRect.x + 12f, cardRect.y + 34f, cardRect.width - 24f, 6f);
        GUI.DrawTexture(barRect, progressBgTex);
        if (fillFrac > 0.001f)
        {
            GUI.DrawTexture(new Rect(barRect.x, barRect.y, barRect.width * Mathf.Clamp01(fillFrac), barRect.height), fillTex);
        }

        // 6x4 Katakchalar to'ri:
        float cellGap = 6f;
        float availW = cardRect.width - 24f;
        float cellSize = Mathf.Floor((availW - cellGap * (GRID_COLS - 1)) / GRID_COLS);
        float gridW = cellSize * GRID_COLS + cellGap * (GRID_COLS - 1);
        float gridX = cardRect.x + (cardRect.width - gridW) * 0.5f;
        float gridY = cardRect.y + 48f;

        for (int idx = 0; idx < TOTAL_CELLS; idx++)
        {
            int col = idx % GRID_COLS;
            int row = idx / GRID_COLS;
            Rect cellRect = new Rect(
                gridX + col * (cellSize + cellGap),
                gridY + row * (cellSize + cellGap),
                cellSize,
                cellSize);

            if (idx >= unlockedCap)
            {
                int reqLv = (idx < 16) ? 2 : (idx < 20 ? 3 : 4);
                GUI.DrawTexture(cellRect, slotLockedTex);
                if (iconLock != null)
                {
                    Color prev = GUI.color;
                    GUI.color = new Color(1f, 1f, 1f, 0.55f);
                    GUI.DrawTexture(new Rect(cellRect.x + cellSize * 0.25f, cellRect.y + 7f, cellSize * 0.5f, cellSize * 0.5f), iconLock, ScaleMode.ScaleToFit, true);
                    GUI.color = prev;
                }
                GUI.Label(new Rect(cellRect.x, cellRect.yMax - 19f, cellSize, 16f), $"Lv.{reqLv}", lockLvStyle);
                continue;
            }

            if (idx >= entries.Count)
            {
                GUI.DrawTexture(cellRect, slotEmptyTex);
                continue;
            }

            StorageCellEntry entry = entries[idx];
            bool isSelected = (selectedSide == side && selectedIndex == idx);
            bool isHovered = cellRect.Contains(mousePos);
            bool isDraggedSelf = (isDragging && dragCandidateSide == side && dragCandidateIndex == idx);

            Texture2D bg = isSelected
                ? slotSelectedTex
                : (!entry.storable ? slotPermTex : (isHovered ? slotHoverTex : slotBgTex));
            GUI.DrawTexture(cellRect, bg);

            if (entry.icon != null)
            {
                Color prev = GUI.color;
                Color tint = entry.iconTint;
                if (!entry.storable) tint.a *= 0.85f;
                if (isDraggedSelf) tint.a *= 0.30f;
                GUI.color = tint;
                GUI.DrawTexture(new Rect(cellRect.x + 8f, cellRect.y + 8f, cellSize - 16f, cellSize - 20f), entry.icon, ScaleMode.ScaleToFit, true);
                GUI.color = prev;
            }

            if (entry.isHeld)
            {
                Rect hb = new Rect(cellRect.x + 3f, cellRect.y + 3f, 38f, 13f);
                GUI.DrawTexture(hb, heldBadgeBgTex);
                GUI.Label(hb, Loc.T("QO'LDA", "HELD", "РУКА"), heldTagStyle);
            }
            else if (!entry.storable)
            {
                Rect pb = new Rect(cellRect.x + 3f, cellRect.y + 3f, 40f, 13f);
                GUI.DrawTexture(pb, permBadgeBgTex);
                GUI.Label(pb, Loc.T("DOIMIY", "KEEP", "ПОСТ."), permTagStyle);
            }

            string badgeTxt = !string.IsNullOrEmpty(entry.badgeOverride)
                ? entry.badgeOverride
                : (entry.count > 1 ? entry.count.ToString() : null);
            if (!string.IsNullOrEmpty(badgeTxt))
            {
                float bw = Mathf.Max(18f, badgeTxt.Length * 7f + 7f);
                Rect bRect = new Rect(cellRect.xMax - bw - 3f, cellRect.yMax - 17f, bw, 14f);
                GUI.DrawTexture(bRect, badgeBgTex);
                GUI.Label(bRect, badgeTxt, slotCountStyle);
            }

            if (isHovered && e.type == EventType.MouseDown)
            {
                if (e.button == 0)
                {
                    selectedSide = side;
                    selectedIndex = idx;

                    float now = Time.realtimeSinceStartup;
                    if (lastClickSide == side && lastClickIndex == idx && (now - lastClickTime) < 0.34f && entry.storable)
                    {
                        pending = new PendingTransfer
                        {
                            hasWork = true,
                            toSide = (side == PanelSide.Backpack) ? PanelSide.Chest : PanelSide.Backpack,
                            itemId = entry.id,
                            amount = Mathf.Max(1, entry.count)
                        };
                        lastClickTime = -10f;
                    }
                    else
                    {
                        lastClickSide = side;
                        lastClickIndex = idx;
                        lastClickTime = now;
                    }

                    if (entry.storable)
                    {
                        dragCandidateSide = side;
                        dragCandidateIndex = idx;
                        dragStartMouse = mousePos;
                    }
                    else
                    {
                        dragCandidateIndex = -1;
                    }
                    e.Use();
                }
                else if (e.button == 1 && entry.storable)
                {
                    selectedSide = side;
                    selectedIndex = idx;
                    pending = new PendingTransfer
                    {
                        hasWork = true,
                        toSide = (side == PanelSide.Backpack) ? PanelSide.Chest : PanelSide.Backpack,
                        itemId = entry.id,
                        amount = 1
                    };
                    e.Use();
                }
            }
        }

        // Pastki drop chizig'i (Drag paytida faol qabul qilish zonasi):
        Rect dropOneRect = GetDropStripHalfRect(cardRect, true);
        Rect dropStackRect = GetDropStripHalfRect(cardRect, false);

        if (isValidDropTarget)
        {
            GUI.DrawTexture(dropOneRect, dropOneRect.Contains(mousePos) ? dropOneHoverTex : dropOneBgTex);
            GUI.Label(dropOneRect, dropOneText, dropZoneStyle);

            bool overCardElse = hoveredCard && !dropOneRect.Contains(mousePos);
            GUI.DrawTexture(dropStackRect, (dropStackRect.Contains(mousePos) || overCardElse) ? dropStackHoverTex : dropStackBgTex);
            GUI.Label(dropStackRect, dropStackText, dropZoneStyle);

            GUI.Label(new Rect(cardRect.x + 12f, dropOneRect.y - 22f, cardRect.width - 24f, 20f), dropBannerText, dropBannerStyle);
        }
        else
        {
            Rect hintStrip = new Rect(cardRect.x + 12f, cardRect.yMax - 48f, cardRect.width - 24f, 38f);
            GUI.DrawTexture(hintStrip, slotEmptyTex);
            string hText = (side == PanelSide.Backpack)
                ? Loc.T("Sudrab o'ngdagi Sandiqqa tashlang • O'ng tugma = 1 ta",
                        "Drag to Chest on the right • Right-click = move 1",
                        "Перетащите в сундук справа • ПКМ = 1 шт.")
                : Loc.T("Sudrab chapdagi Sumkaga tashlang • O'ng tugma = 1 ta",
                        "Drag to Backpack on the left • Right-click = take 1",
                        "Перетащите в рюкзак слева • ПКМ = 1 шт.");
            GUI.Label(hintStrip, hText, inspDescStyle);
        }
    }

    private void DrawCenterColumn(Rect centerCard, ref PendingTransfer pending)
    {
        GUI.DrawTexture(centerCard, inspectorBgTex);

        List<StorageCellEntry> srcList = (selectedSide == PanelSide.Backpack) ? bagCells : chestCells;
        if (selectedIndex < 0 || selectedIndex >= srcList.Count)
        {
            GUI.Label(new Rect(centerCard.x + 10f, centerCard.y + 40f, centerCard.width - 20f, 80f),
                Loc.T("Katakchani tanlang yoki sudrab o'tkazing", "Select any cell or drag & drop across panels", "Выберите ячейку или перетащите мышью"),
                inspDescStyle);
            return;
        }

        StorageCellEntry sel = srcList[selectedIndex];
        Rect iconBox = new Rect(centerCard.x + (centerCard.width - 66f) * 0.5f, centerCard.y + 14f, 66f, 66f);
        GUI.DrawTexture(iconBox, slotBgTex);
        if (sel.icon != null)
        {
            Color prev = GUI.color;
            GUI.color = sel.iconTint;
            GUI.DrawTexture(new Rect(iconBox.x + 8f, iconBox.y + 8f, 50f, 50f), sel.icon, ScaleMode.ScaleToFit, true);
            GUI.color = prev;
        }

        GUI.Label(new Rect(centerCard.x + 8f, iconBox.yMax + 8f, centerCard.width - 16f, 36f), sel.name, inspNameStyle);

        string sideTxt = (selectedSide == PanelSide.Backpack)
            ? Loc.T("Sumkada", "In Bag", "В рюкзаке")
            : Loc.T("Sandiqda", "In Chest", "В сундуке");
        string qtyTxt = sel.id == StorageItemId.Bucket && !string.IsNullOrEmpty(sel.badgeOverride)
            ? sel.badgeOverride
            : $"{sel.count} {Loc.T("ta", "pcs", "шт.")}";
        GUI.Label(new Rect(centerCard.x + 8f, iconBox.yMax + 46f, centerCard.width - 16f, 20f),
            $"{sideTxt}: <color=#FFD740>{qtyTxt}</color>", inspMetaStyle);

        GUI.DrawTexture(new Rect(centerCard.x + 14f, iconBox.yMax + 72f, centerCard.width - 28f, 1f), borderGoldTex);
        GUI.Label(new Rect(centerCard.x + 10f, iconBox.yMax + 80f, centerCard.width - 20f, 68f), sel.description, inspDescStyle);

        float btnW = centerCard.width - 20f;
        float btnX = centerCard.x + 10f;
        float btnY = centerCard.yMax - 146f;

        if (!sel.storable)
        {
            GUI.Button(new Rect(btnX, btnY + 42f, btnW, 42f), Loc.T("DOIMIY BUYUM", "PERMANENT ITEM", "ПОСТОЯННОЕ"), btnDisabledStyle);
            return;
        }

        if (selectedSide == PanelSide.Backpack)
        {
            if (GUI.Button(new Rect(btnX, btnY, btnW, 38f), Loc.T("→ 1 TA JOYLASH", "→ STORE 1", "→ СЛОЖИТЬ 1"), btnGoldStyle))
            {
                pending = new PendingTransfer { hasWork = true, toSide = PanelSide.Chest, itemId = sel.id, amount = 1 };
            }
            if (GUI.Button(new Rect(btnX, btnY + 46f, btnW, 38f), Loc.T("→ KATAKNI", "→ STORE STACK", "→ ЯЧЕЙКУ"), btnGoldStyle))
            {
                pending = new PendingTransfer { hasWork = true, toSide = PanelSide.Chest, itemId = sel.id, amount = Mathf.Max(1, sel.count) };
            }
            int allHas = GetPlayerCount(sel.id);
            if (allHas > sel.count && GUI.Button(new Rect(btnX, btnY + 92f, btnW, 38f), Loc.T($"→ BARCHASI ({allHas})", $"→ ALL ({allHas})", $"→ ВСЁ ({allHas})"), btnGoldStyle))
            {
                pending = new PendingTransfer { hasWork = true, toSide = PanelSide.Chest, itemId = sel.id, amount = allHas };
            }
        }
        else
        {
            if (GUI.Button(new Rect(btnX, btnY, btnW, 38f), Loc.T("← 1 TA OLISH", "← TAKE 1", "← ВЗЯТЬ 1"), btnStyle))
            {
                pending = new PendingTransfer { hasWork = true, toSide = PanelSide.Backpack, itemId = sel.id, amount = 1 };
            }
            if (GUI.Button(new Rect(btnX, btnY + 46f, btnW, 38f), Loc.T("← KATAKNI", "← TAKE STACK", "← ЯЧЕЙКУ"), btnStyle))
            {
                pending = new PendingTransfer { hasWork = true, toSide = PanelSide.Backpack, itemId = sel.id, amount = Mathf.Max(1, sel.count) };
            }
            int allHas = GetChestCount(sel.id);
            if (allHas > sel.count && GUI.Button(new Rect(btnX, btnY + 92f, btnW, 38f), Loc.T($"← BARCHASI ({allHas})", $"← ALL ({allHas})", $"← ВСЁ ({allHas})"), btnStyle))
            {
                pending = new PendingTransfer { hasWork = true, toSide = PanelSide.Backpack, itemId = sel.id, amount = allHas };
            }
        }
    }

    #endregion

    #region Spawning & Hermit House Placement

    /// <summary>
    /// 3D Katta Omon Qolish Sandig'ini (Large Treasure Chest) berilgan nuqtada yaratadi.
    /// </summary>
    public static GameObject SpawnStorageBox(Vector3 pos, Quaternion rot)
    {
        GameObject chestObj = IslandAssetRegistry.Load<GameObject>("Assets/Nokobot/ColonialShip/02_Prefabs/Extra Items/Treasure_Chest.prefab");
        GameObject instance;
        if (chestObj != null)
        {
            instance = Instantiate(chestObj, pos, rot);
            instance.transform.localScale = new Vector3(1.50f, 1.15f, 1.28f);
        }
        else
        {
            instance = GameObject.CreatePrimitive(PrimitiveType.Cube);
            instance.transform.position = pos;
            instance.transform.rotation = rot;
            instance.transform.localScale = new Vector3(1.50f, 1.05f, 1.25f);
        }

        instance.name = "Katta_Omon_Qolish_Sandig'i";
        BoxCollider bc = instance.GetComponent<BoxCollider>();
        if (bc == null) bc = instance.AddComponent<BoxCollider>();

        MeshFilter mf = instance.GetComponentInChildren<MeshFilter>();
        if (mf != null && mf.sharedMesh != null)
        {
            Bounds mb = mf.sharedMesh.bounds;
            bc.center = mb.center;
            bc.size = mb.size;
        }
        else
        {
            bc.size = new Vector3(1.15f, 0.85f, 0.85f);
            bc.center = new Vector3(0f, 0.42f, 0f);
        }

        if (instance.GetComponent<IslandCargoStorage>() == null)
        {
            instance.AddComponent<IslandCargoStorage>();
        }
        return instance;
    }

    /// <summary>
    /// Katta Saqlash Sandig'ini Oqsoqol uyining ichiga (orqa devor bo'ylab, pol sathida) chiroyli va toza o'rnatadi.
    /// </summary>
    public static GameObject EnsureHermitHouseGrandStorageChest(Transform houseTransform, float localFloorY, Action<GameObject> fixMaterialsCallback = null)
    {
        if (houseTransform == null) return null;

        GameObject chestObj = GameObject.Find("Katta_Omon_Qolish_Sandig'i");
        bool newlyCreated = false;
        if (chestObj == null)
        {
            Vector3 spawnPos = houseTransform.TransformPoint(new Vector3(-1.55f, localFloorY, -1.22f));
            chestObj = SpawnStorageBox(spawnPos, houseTransform.rotation);
            newlyCreated = true;
        }

        if (chestObj == null) return null;

        // Uyning masshtabi (1.55x) ta'sir qilib ketmasligi uchun avval world miqyosda o'rnatib, so'ng parent qilamiz:
        chestObj.transform.SetParent(null, true);
        Vector3 worldAnchor = houseTransform.TransformPoint(new Vector3(-1.55f, localFloorY, -1.22f));
        chestObj.transform.position = worldAnchor;
        chestObj.transform.rotation = houseTransform.rotation;
        chestObj.transform.localScale = new Vector3(1.50f, 1.15f, 1.28f);

        // Polga aniq o'tirishi uchun Mesh bounds pastki qismini tekislash:
        Bounds b = new Bounds(worldAnchor, Vector3.zero);
        bool hasBounds = false;
        foreach (MeshFilter mf in chestObj.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 m = mf.transform.localToWorldMatrix;
            Vector3 c = mb.center;
            Vector3 e = mb.extents;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 pt = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                        if (!hasBounds) { b = new Bounds(pt, Vector3.zero); hasBounds = true; }
                        else b.Encapsulate(pt);
                    }
        }
        if (hasBounds)
        {
            chestObj.transform.position += new Vector3(
                worldAnchor.x - b.center.x,
                worldAnchor.y - b.min.y + 0.006f,
                worldAnchor.z - b.center.z);
        }

        chestObj.transform.SetParent(houseTransform, true);

        if (fixMaterialsCallback != null)
        {
            fixMaterialsCallback(chestObj);
        }

        if (chestObj.transform.Find("GrandChest_Warm_Accent") == null)
        {
            GameObject accent = new GameObject("GrandChest_Warm_Accent");
            accent.transform.SetParent(chestObj.transform, false);
            accent.transform.localPosition = new Vector3(0f, 0.92f, 0.25f);
            Light l = accent.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1.0f, 0.82f, 0.46f);
            l.range = 3.2f;
            l.intensity = 0.85f;
            l.shadows = LightShadows.None;
        }

        IslandCargoStorage storage = chestObj.GetComponent<IslandCargoStorage>();
        if (storage == null) storage = chestObj.AddComponent<IslandCargoStorage>();
        storage.isHermitHouseGrandChest = true;
        if (newlyCreated)
        {
            storage.ResetToStarterState();
        }
        return chestObj;
    }

    #endregion
}
