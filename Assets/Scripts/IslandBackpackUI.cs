using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Markaziy Katakchali Omon Qolish Sumkasi va Inventar Interfeysi (Grid-Based Survival Backpack UI):
/// - [Tab], [I] yoki [B] tugmalari bilan ekran markazida katta va qulay oyna sifatida ochiladi.
/// - Barcha resurslar, qurollar, mash'alalar, ovqatlar va suv chelagi katakchalarda aniq ikonkalar bilan ko'rsatiladi.
/// - Sichqoncha bilan ustiga olib borib [×] bosish, o'ng tugma bosish yoki sudrab yerga tashlash (1 dona / hammasi) mumkin.
/// </summary>
public class IslandBackpackUI : MonoBehaviour
{
    public static IslandBackpackUI Instance { get; private set; }
    public static bool IsBackpackOpen => Instance != null && Instance.isOpen;

    private const int GRID_COLS = 6;
    private const int GRID_ROWS = 4;
    private const int TOTAL_CELLS = GRID_COLS * GRID_ROWS;

    private enum BackpackItemId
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

    private struct BackpackSlotEntry
    {
        public BackpackItemId id;
        public Texture2D icon;
        public Color iconTint;
        public string name;
        public string description;
        public int count;
        public int stackCap;
        public int slotCostEach;
        public int totalSlotsUsed;
        public bool canDrop;
        public bool canUseOrEquip;
        public bool isHeld;
        public string primaryActionLabel;
        public string badgeOverride;
        public FirstPersonPlayerController.HotbarItemType equipHotbarType;
    }

    private bool isOpen = false;
    private FirstPersonPlayerController player;
    private AudioSource uiAudio;
    private AudioClip openClip;
    private AudioClip dropClip;

    private readonly List<BackpackSlotEntry> activeEntries = new List<BackpackSlotEntry>(TOTAL_CELLS);
    private bool isDirty = true;
    private int lastBuiltStateHash = int.MinValue;

    public void MarkDirty()
    {
        isDirty = true;
    }
    private int selectedSlotIndex = 0;
    private int lastClickedSlotIndex = -1;
    private float lastClickTime = -10f;

    // Drag & Drop holati:
    private int dragCandidateSlot = -1;
    private BackpackItemId? draggingItemId = null;
    private int draggingSlotCount = 1;
    private Texture2D draggingIcon;
    private Color draggingTint = Color.white;
    private Vector2 dragStartMouse;
    private bool isDragging = false;

    // UI Ikonkalar va Teksturalar:
    private bool assetsInitialized = false;
    private Texture2D overlayTex, panelBgTex, headerBgTex, slotBgTex, slotHoverTex, slotSelectedTex, slotEmptyTex, slotLockedTex;
    private Texture2D inspectorBgTex, cardBorderTex, dropOneBgTex, dropAllBgTex, btnPrimaryTex, btnDangerTex, btnDisabledTex, closeBtnTex, badgeBgTex, removeBtnTex;
    private Texture2D iconAxe, iconBucket, iconWood, iconStone, iconSpear, iconTrap, iconTorch, iconFish, iconHerb, iconParachute, iconCoin, iconRawMeat, iconCookedMeat, iconFlint, iconLock;

    private GUIStyle titleStyle, subStyle, pillStyle, slotCountStyle, slotCostBadgeStyle, heldTagStyle, cellRemoveStyle;
    private GUIStyle inspectorNameStyle, inspectorMetaStyle, inspectorDescStyle, statusHeaderStyle, statusLineStyle;
    private GUIStyle btnPrimaryStyle, btnDangerStyle, btnDisabledStyle, closeBtnStyle, dropZoneStyle, footerHintStyle, emptySlotLabelStyle;

    private static Material droppedWoodMat;
    private static Material droppedStoneMat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandBackpackUI");
        obj.AddComponent<IslandBackpackUI>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        uiAudio = gameObject.AddComponent<AudioSource>();
        uiAudio.spatialBlend = 0f;
        uiAudio.playOnAwake = false;
        openClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ChestOpen.ogg")
                ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Pickup.ogg");
        dropClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Pickup.ogg")
                ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/WoodChop.wav");
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (player == null) player = FirstPersonPlayerController.Instance;
        if (player == null) return;

        if (isOpen)
        {
            if (player.playerHealth <= 0 || player.isOnShipDeck || player.isIntroCutsceneActive || IslandDreamArenaSystem.IsDreamActive ||
                IslandDemoMenuManager.IsMenuOpen || HermitBarterShop.IsShopOpen || IslandWorldMap.IsMapOpen ||
                IslandCargoStorage.IsAnyStorageOpen || IslandMysteryAndFinale.IsReadingNote || IslandWeaponAndCraftSystem.IsCraftMenuOpen)
            {
                SetBackpackOpen(false);
                return;
            }
        }

        bool nearHermitShop = (HermitBarterShop.Instance != null &&
                              (HermitBarterShop.IsShopOpen || HermitBarterShop.Instance.IsPlayerNearHermit()));
        bool blockedByOtherState = player.isOnShipDeck || player.isIntroCutsceneActive || HermitIntroCinematic.isCinematicPlaying ||
                                   IslandDreamArenaSystem.IsDreamActive ||
                                   IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen ||
                                   IslandWeaponAndCraftSystem.IsCraftMenuOpen || IslandMysteryAndFinale.IsReadingNote ||
                                   IslandCargoStorage.IsAnyStorageOpen || IslandBaseBuildingSystem.IsBuildMode ||
                                   HermitBarterShop.IsShopOpen;

        if (!blockedByOtherState)
        {
            bool toggleTabOrI = Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.I);
            bool toggleB = Input.GetKeyDown(KeyCode.B) && (isOpen || !nearHermitShop);
            if (toggleTabOrI || toggleB)
            {
                ToggleBackpack();
            }
        }
    }

    public void ToggleBackpack()
    {
        SetBackpackOpen(!isOpen);
    }

    public void SetBackpackOpen(bool open)
    {
        if (isOpen == open) return;
        isOpen = open;
        ResetDragState();

        if (open)
        {
            if (player == null) player = FirstPersonPlayerController.Instance;
            isDirty = true;
            selectedSlotIndex = 0;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            PlayBagSfx(openClip, 1.04f, 0.55f);
        }
        else
        {
            PlayBagSfx(openClip, 0.88f, 0.45f);
            if (!IslandDemoMenuManager.IsMenuOpen && !HermitBarterShop.IsShopOpen && !IslandWorldMap.IsMapOpen &&
                !IslandCargoStorage.IsAnyStorageOpen && !IslandWeaponAndCraftSystem.IsCraftMenuOpen &&
                !IslandMysteryAndFinale.IsReadingNote)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }
    }

    private void ResetDragState()
    {
        dragCandidateSlot = -1;
        draggingItemId = null;
        draggingSlotCount = 1;
        draggingIcon = null;
        isDragging = false;
    }

    private void PlayBagSfx(AudioClip clip, float pitch, float vol)
    {
        if (uiAudio != null && clip != null)
        {
            uiAudio.pitch = pitch;
            uiAudio.PlayOneShot(clip, vol * IslandDemoMenuManager.SfxVolume);
        }
    }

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

        Color bronzeBorder = new Color(0.72f, 0.54f, 0.27f, 0.85f);
        Color subtleBorder = new Color(0.28f, 0.32f, 0.38f, 0.75f);

        overlayTex = MakeTex(new Color(0.02f, 0.025f, 0.035f, 0.80f));
        panelBgTex = MakeBevelTex(new Color(0.075f, 0.09f, 0.115f, 0.97f), new Color(0.045f, 0.055f, 0.072f, 0.98f), bronzeBorder);
        headerBgTex = MakeBevelTex(new Color(0.105f, 0.125f, 0.16f, 0.98f), new Color(0.075f, 0.09f, 0.115f, 0.98f), new Color(0.45f, 0.36f, 0.22f, 0.75f));
        inspectorBgTex = MakeBevelTex(new Color(0.095f, 0.11f, 0.14f, 0.97f), new Color(0.065f, 0.078f, 0.10f, 0.98f), subtleBorder);

        slotBgTex = MakeBevelTex(new Color(0.13f, 0.155f, 0.195f, 0.98f), new Color(0.095f, 0.115f, 0.145f, 0.98f), new Color(0.38f, 0.42f, 0.48f, 0.85f));
        slotHoverTex = MakeBevelTex(new Color(0.19f, 0.22f, 0.27f, 1.0f), new Color(0.13f, 0.16f, 0.20f, 1.0f), new Color(0.88f, 0.68f, 0.32f, 0.95f));
        slotSelectedTex = MakeBevelTex(new Color(0.23f, 0.18f, 0.10f, 1.0f), new Color(0.15f, 0.12f, 0.07f, 1.0f), new Color(0.98f, 0.78f, 0.32f, 1.0f));
        slotEmptyTex = MakeBevelTex(new Color(0.06f, 0.072f, 0.092f, 0.88f), new Color(0.048f, 0.058f, 0.075f, 0.90f), new Color(0.20f, 0.23f, 0.27f, 0.55f));
        slotLockedTex = MakeBevelTex(new Color(0.032f, 0.036f, 0.048f, 0.92f), new Color(0.022f, 0.026f, 0.034f, 0.95f), new Color(0.32f, 0.24f, 0.14f, 0.50f));

        cardBorderTex = MakeTex(bronzeBorder);
        badgeBgTex = MakeTex(new Color(0.04f, 0.05f, 0.07f, 0.92f));
        removeBtnTex = MakeBevelTex(new Color(0.72f, 0.18f, 0.16f, 1f), new Color(0.50f, 0.12f, 0.11f, 1f), new Color(0.95f, 0.42f, 0.38f, 0.95f));

        dropOneBgTex = MakeBevelTex(new Color(0.38f, 0.15f, 0.13f, 0.95f), new Color(0.26f, 0.09f, 0.08f, 0.98f), new Color(0.85f, 0.34f, 0.28f, 0.90f));
        dropAllBgTex = MakeBevelTex(new Color(0.48f, 0.11f, 0.11f, 0.95f), new Color(0.32f, 0.07f, 0.07f, 0.98f), new Color(0.95f, 0.28f, 0.26f, 0.95f));

        btnPrimaryTex = MakeBevelTex(new Color(0.22f, 0.48f, 0.24f, 1f), new Color(0.15f, 0.34f, 0.17f, 1f), new Color(0.52f, 0.80f, 0.42f, 0.90f));
        btnDangerTex = MakeBevelTex(new Color(0.56f, 0.18f, 0.16f, 1f), new Color(0.38f, 0.11f, 0.10f, 1f), new Color(0.86f, 0.38f, 0.32f, 0.90f));
        btnDisabledTex = MakeBevelTex(new Color(0.15f, 0.17f, 0.20f, 0.92f), new Color(0.11f, 0.13f, 0.15f, 0.94f), new Color(0.26f, 0.28f, 0.32f, 0.65f));
        closeBtnTex = MakeBevelTex(new Color(0.50f, 0.17f, 0.15f, 1f), new Color(0.34f, 0.10f, 0.09f, 1f), new Color(0.78f, 0.34f, 0.28f, 0.90f));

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
        iconRawMeat = MakeMeatIconTex(false);
        iconCookedMeat = MakeMeatIconTex(true);
        iconFlint = MakeFlintIconTex();
        iconLock = MakeLockIconTex();

        titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 21, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        titleStyle.normal.textColor = new Color(0.95f, 0.82f, 0.48f);

        subStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft };
        subStyle.normal.textColor = new Color(0.70f, 0.76f, 0.84f);

        pillStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, richText = true };
        pillStyle.normal.textColor = new Color(0.93f, 0.93f, 0.90f);

        slotCountStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        slotCountStyle.normal.textColor = Color.white;

        slotCostBadgeStyle = new GUIStyle(GUI.skin.label) { fontSize = 10, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        slotCostBadgeStyle.normal.textColor = new Color(0.55f, 0.88f, 1.0f);

        heldTagStyle = new GUIStyle(GUI.skin.label) { fontSize = 9, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        heldTagStyle.normal.textColor = new Color(0.08f, 0.06f, 0.02f);

        cellRemoveStyle = new GUIStyle(GUI.skin.button) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(0, 0, 0, 1) };
        cellRemoveStyle.normal.background = removeBtnTex;
        cellRemoveStyle.hover.background = btnDangerTex;
        cellRemoveStyle.normal.textColor = Color.white;

        inspectorNameStyle = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, wordWrap = true };
        inspectorNameStyle.normal.textColor = new Color(0.97f, 0.90f, 0.62f);

        inspectorMetaStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, richText = true };
        inspectorMetaStyle.normal.textColor = new Color(0.68f, 0.85f, 0.96f);

        inspectorDescStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.UpperLeft, wordWrap = true, richText = true };
        inspectorDescStyle.normal.textColor = new Color(0.84f, 0.87f, 0.90f);

        statusHeaderStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        statusHeaderStyle.normal.textColor = new Color(0.90f, 0.77f, 0.45f);

        statusLineStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft, richText = true };
        statusLineStyle.normal.textColor = new Color(0.86f, 0.88f, 0.91f);

        btnPrimaryStyle = new GUIStyle(GUI.skin.button) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, border = new RectOffset(4, 4, 4, 4) };
        btnPrimaryStyle.normal.background = btnPrimaryTex;
        btnPrimaryStyle.hover.background = MakeBevelTex(new Color(0.28f, 0.58f, 0.30f, 1f), new Color(0.20f, 0.42f, 0.22f, 1f), new Color(0.70f, 0.92f, 0.54f, 0.95f));
        btnPrimaryStyle.normal.textColor = Color.white;

        btnDangerStyle = new GUIStyle(btnPrimaryStyle);
        btnDangerStyle.normal.background = btnDangerTex;
        btnDangerStyle.hover.background = removeBtnTex;
        btnDangerStyle.normal.textColor = new Color(1.0f, 0.94f, 0.92f);

        btnDisabledStyle = new GUIStyle(btnPrimaryStyle);
        btnDisabledStyle.normal.background = btnDisabledTex;
        btnDisabledStyle.hover.background = btnDisabledTex;
        btnDisabledStyle.normal.textColor = new Color(0.55f, 0.58f, 0.62f);

        closeBtnStyle = new GUIStyle(btnPrimaryStyle);
        closeBtnStyle.normal.background = closeBtnTex;
        closeBtnStyle.hover.background = removeBtnTex;
        closeBtnStyle.normal.textColor = Color.white;

        dropZoneStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        dropZoneStyle.normal.textColor = new Color(1.0f, 0.92f, 0.88f);

        footerHintStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft, richText = true };
        footerHintStyle.normal.textColor = new Color(0.74f, 0.79f, 0.86f);

        emptySlotLabelStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleCenter };
        emptySlotLabelStyle.normal.textColor = new Color(0.55f, 0.60f, 0.68f);
    }

    private void AddStackedEntries(BackpackSlotEntry template, int totalCount, int stackLimit)
    {
        if (totalCount <= 0) return;
        int limit = Mathf.Max(1, stackLimit);
        int rem = totalCount;
        bool origHeld = template.isHeld;
        bool first = true;
        while (rem > 0 && activeEntries.Count < TOTAL_CELLS)
        {
            int chunk = Mathf.Min(rem, limit);
            BackpackSlotEntry cell = template;
            cell.count = chunk;
            cell.stackCap = limit;
            cell.slotCostEach = 1;
            cell.totalSlotsUsed = 1;
            cell.isHeld = first && origHeld;
            activeEntries.Add(cell);
            rem -= chunk;
            first = false;
        }
    }

    private void RebuildSlots()
    {
        activeEntries.Clear();
        if (player == null) return;

        FirstPersonPlayerController.HotbarItemType heldType = player.GetCurrentHotbarItemType();

        // 1. Omon Qolish Boltasi:
        if (player.hasAxe)
        {
            activeEntries.Add(new BackpackSlotEntry
            {
                id = BackpackItemId.Axe,
                icon = iconAxe,
                iconTint = Color.white,
                name = Loc.T("Omon Qolish Boltasi", "Survival Axe", "Топор выживания"),
                description = Loc.T(
                    "Daraxt chopish va himoyalanish uchun asosiy qurol. Hotbardan istalgan payt qo'lga olasiz.",
                    "Main tool for chopping trees and defense. Equip any time from Hotbar or here.",
                    "Основной инструмент для рубки деревьев и защиты."
                ),
                count = 1,
                stackCap = 1,
                slotCostEach = 1,
                totalSlotsUsed = 1,
                canDrop = false,
                canUseOrEquip = true,
                isHeld = (heldType == FirstPersonPlayerController.HotbarItemType.Axe),
                primaryActionLabel = (heldType == FirstPersonPlayerController.HotbarItemType.Axe)
                    ? Loc.T("SUMKAGA SOLISH", "STORE IN BAG", "УБРАТЬ В РЮКЗАК")
                    : Loc.T("QO'LGA OLISH", "EQUIP TO HAND", "ВЗЯТЬ В РУКИ"),
                equipHotbarType = FirstPersonPlayerController.HotbarItemType.Axe
            });
        }

        // 2. Yog'och Suv Chelagi:
        IslandWaterBucketSystem wb = IslandWaterBucketSystem.Instance;
        if (wb != null && wb.hasBucket)
        {
            bool holdingBucketNow = (heldType == FirstPersonPlayerController.HotbarItemType.Bucket);
            activeEntries.Add(new BackpackSlotEntry
            {
                id = BackpackItemId.Bucket,
                icon = iconBucket,
                iconTint = Color.white,
                name = Loc.T($"Suv Chelagi (Lv.{wb.bucketCapacityLevel})", $"Water Bucket (Lv.{wb.bucketCapacityLevel})", $"Ведро воды (Lv.{wb.bucketCapacityLevel})"),
                description = Loc.T(
                    $"Ichida {wb.waterCharges}/{wb.maxWaterCharges} suv bor. Sumkada 1 katakcha oladi. Daryoda [E] to'ldiriladi, kesilgan to'nkaga [E] quyiladi.",
                    $"Contains {wb.waterCharges}/{wb.maxWaterCharges} water. Uses 1 cell. Refill at river with [E], pour on tree stumps with [E].",
                    $"Воды: {wb.waterCharges}/{wb.maxWaterCharges}. Занимает 1 ячейку. Наберите [E] у реки, полейте пень [E]."
                ),
                count = 1,
                stackCap = 1,
                slotCostEach = 1,
                totalSlotsUsed = 1,
                canDrop = true,
                canUseOrEquip = true,
                isHeld = holdingBucketNow,
                primaryActionLabel = holdingBucketNow
                    ? Loc.T("SUMKAGA SOLISH", "STORE IN BAG", "УБРАТЬ В РЮКЗАК")
                    : Loc.T("QO'LGA OLISH", "EQUIP TO HAND", "ВЗЯТЬ В РУКИ"),
                badgeOverride = $"{wb.waterCharges}/{wb.maxWaterCharges}",
                equipHotbarType = FirstPersonPlayerController.HotbarItemType.Bucket
            });
        }

        // 3. Yog'och (har katakda 20 tagacha):
        AddStackedEntries(new BackpackSlotEntry
        {
            id = BackpackItemId.Wood,
            icon = iconWood,
            iconTint = Color.white,
            name = Loc.T("Yog'och G'o'lasi", "Wood Logs", "Брёвна"),
            description = Loc.T(
                "Bino qurish ([C]), Oqsoqol do'konida ([B]) savdo qilish va qurol yasash uchun asosiy material (1 katak = 20 ta).",
                "Core material for building ([C]), Elder barter shop ([B]), and crafting (20 per cell).",
                "Основной ресурс для строительства ([C]) и обмена в лавке ([B]) (по 20 в ячейке)."
            ),
            canDrop = true,
            canUseOrEquip = false
        }, player.woodCount, FirstPersonPlayerController.STACK_WOOD);

        // 4. Tosh (har katakda 20 tagacha):
        AddStackedEntries(new BackpackSlotEntry
        {
            id = BackpackItemId.Stone,
            icon = iconStone,
            iconTint = Color.white,
            name = Loc.T("Tosh", "Stone", "Камень"),
            description = Loc.T(
                "Nayza, mash'ala olish yoki tilla tangaga sotish uchun zarur tosh zaxirasi (1 katak = 20 ta).",
                "Used for bartering spears, torches, or selling for gold (20 per cell).",
                "Нужен для обмена на копья, факелы и продажи за золото (по 20 в ячейке)."
            ),
            canDrop = true,
            canUseOrEquip = false
        }, player.stoneCount, FirstPersonPlayerController.STACK_STONE);

        // 5. Jangovar Nayza (har katakda 10 tagacha):
        int spearCount = (IslandWeaponAndCraftSystem.Instance != null) ? IslandWeaponAndCraftSystem.Instance.spearCount : 0;
        bool heldSpear = (heldType == FirstPersonPlayerController.HotbarItemType.Spear);
        AddStackedEntries(new BackpackSlotEntry
        {
            id = BackpackItemId.Spear,
            icon = iconSpear,
            iconTint = Color.white,
            name = Loc.T("Jangovar Nayza", "Combat Spear", "Боевое копьё"),
            description = Loc.T(
                "Qo'lga olib [LMB] bilan sanching yoki [RMB] bilan nishonga oting (1 katak = 10 ta).",
                "Equip and thrust with [LMB] or throw at targets with [RMB] (10 per cell).",
                "Возьмите в руки: удар [ЛКМ], бросок [ПКМ] (по 10 в ячейке)."
            ),
            canDrop = true,
            canUseOrEquip = true,
            isHeld = heldSpear,
            primaryActionLabel = heldSpear ? Loc.T("SUMKAGA SOLISH", "STORE IN BAG", "УБРАТЬ В РЮКЗАК") : Loc.T("QO'LGA OLISH", "EQUIP TO HAND", "ВЗЯТЬ В РУКИ"),
            equipHotbarType = FirstPersonPlayerController.HotbarItemType.Spear
        }, spearCount, FirstPersonPlayerController.STACK_SPEAR);

        // 6. Tikanli Tuzoq (har katakda 5 tagacha):
        int trapCount = (IslandWeaponAndCraftSystem.Instance != null) ? IslandWeaponAndCraftSystem.Instance.trapCount : 0;
        AddStackedEntries(new BackpackSlotEntry
        {
            id = BackpackItemId.Trap,
            icon = iconTrap,
            iconTint = Color.white,
            name = Loc.T("Tikanli Tuzoq", "Spike Trap", "Шипастая ловушка"),
            description = Loc.T(
                "[X] bosib yoki shu yerdan yerga o'rnating — zombi va maxluqlarni to'xtatadi (1 katak = 5 ta).",
                "Place on the ground with [X] or here to trap zombies and monsters (5 per cell).",
                "Установите на землю [X] или отсюда для защиты от монстров (по 5 в ячейке)."
            ),
            canDrop = true,
            canUseOrEquip = true,
            primaryActionLabel = Loc.T("YERGA O'RNATISH", "PLACE TRAP", "УСТАНОВИТЬ")
        }, trapCount, FirstPersonPlayerController.STACK_TRAP);

        // 7. Qo'riqlash Mash'alasi (10 tagacha):
        int standingTorchCount = (IslandStandingTorchSystem.Instance != null) ? IslandStandingTorchSystem.Instance.torchInventoryCount : 0;
        bool heldST = (heldType == FirstPersonPlayerController.HotbarItemType.StandingTorch);
        AddStackedEntries(new BackpackSlotEntry
        {
            id = BackpackItemId.StandingTorch,
            icon = iconTorch,
            iconTint = Color.white,
            name = Loc.T("Qo'riqlash Mash'alasi", "Standing Torch", "Сторожевой факел"),
            description = Loc.T(
                "Orol chetiga o'rnating ([LMB]) — atrofni yoritadi va 36m ichida zombilarni aniqlaydi (1 katak = 10 ta).",
                "Place on island perimeter ([LMB]) to light up the area and spot zombies within 36m (10 per cell).",
                "Ставьте на землю ([ЛКМ]) для освещения и обнаружения зомби (36м)."
            ),
            canDrop = true,
            canUseOrEquip = true,
            isHeld = heldST,
            primaryActionLabel = heldST ? Loc.T("SUMKAGA SOLISH", "STORE IN BAG", "УБРАТЬ В РЮКЗАК") : Loc.T("QO'LGA OLISH", "EQUIP TO HAND", "ВЗЯТЬ В РУКИ"),
            equipHotbarType = FirstPersonPlayerController.HotbarItemType.StandingTorch
        }, standingTorchCount, FirstPersonPlayerController.STACK_TORCH_ITEM);

        // 8. Kichik Devor Mash'alasi (10 tagacha):
        int wallTorchCount = (IslandStandingTorchSystem.Instance != null) ? IslandStandingTorchSystem.Instance.wallTorchInventoryCount : 0;
        bool heldWT = (heldType == FirstPersonPlayerController.HotbarItemType.WallTorch);
        AddStackedEntries(new BackpackSlotEntry
        {
            id = BackpackItemId.WallTorch,
            icon = iconTorch,
            iconTint = new Color(1.0f, 0.78f, 0.45f, 1f),
            name = Loc.T("Devor Mash'alasi", "Wall Torch", "Настенный факел"),
            description = Loc.T(
                "Uy devori yoki chetlariga qarab [LMB] bilan yopishtiring (1 katak = 10 ta).",
                "Aim at a cabin wall or edge and press [LMB] to mount (10 per cell).",
                "Наведите на стену дома и нажмите [ЛКМ], чтобы закрепить."
            ),
            canDrop = true,
            canUseOrEquip = true,
            isHeld = heldWT,
            primaryActionLabel = heldWT ? Loc.T("SUMKAGA SOLISH", "STORE IN BAG", "УБРАТЬ В РЮКЗАК") : Loc.T("QO'LGA OLISH", "EQUIP TO HAND", "ВЗЯТЬ В РУКИ"),
            equipHotbarType = FirstPersonPlayerController.HotbarItemType.WallTorch
        }, wallTorchCount, FirstPersonPlayerController.STACK_TORCH_ITEM);

        // 9. Qo'l Mash'alasi:
        if (player.hasTorch)
        {
            bool heldTorch = (heldType == FirstPersonPlayerController.HotbarItemType.Torch);
            activeEntries.Add(new BackpackSlotEntry
            {
                id = BackpackItemId.Torch,
                icon = iconTorch,
                iconTint = new Color(0.95f, 0.90f, 0.75f, 1f),
                name = Loc.T("Qo'l Mash'alasi", "Hand Torch", "Ручной факел"),
                description = Loc.T(
                    "Qorong'u tunlarda yo'lni yoritish va isinish uchun ([H] yoki Hotbar).",
                    "Illuminates the dark at night and keeps you warm ([H] or Hotbar).",
                    "Освещает путь ночью и согревает ([H] или хотбар)."
                ),
                count = 1,
                stackCap = 1,
                slotCostEach = 1,
                totalSlotsUsed = 1,
                canDrop = false,
                canUseOrEquip = true,
                isHeld = heldTorch,
                primaryActionLabel = heldTorch ? Loc.T("SUMKAGA SOLISH", "STORE IN BAG", "УБРАТЬ В РЮКЗАК") : Loc.T("QO'LGA OLISH", "EQUIP TO HAND", "ВЗЯТЬ В РУКИ"),
                equipHotbarType = FirstPersonPlayerController.HotbarItemType.Torch
            });
        }

        // 10. Xom Baliq (10 tagacha):
        bool heldFish = (heldType == FirstPersonPlayerController.HotbarItemType.Fish);
        AddStackedEntries(new BackpackSlotEntry
        {
            id = BackpackItemId.RawFish,
            icon = iconFish,
            iconTint = new Color(0.75f, 0.90f, 1.0f, 1f),
            name = Loc.T("Xom Baliq", "Raw Fish", "Сырая рыба"),
            description = Loc.T(
                "Gulxanda [R] bilan qovuring yoki itga ([E]) bering! (1 katak = 10 ta).",
                "Cook at a campfire [R] or feed to the dog [E] so he follows you! (10 per cell).",
                "Пожарьте на костре [R] или дайте собаке [E]!"
            ),
            canDrop = true,
            canUseOrEquip = true,
            isHeld = heldFish,
            primaryActionLabel = heldFish ? Loc.T("SUMKAGA SOLISH", "STORE IN BAG", "УБРАТЬ В РЮКЗАК") : Loc.T("QO'LGA OLISH", "EQUIP TO HAND", "ВЗЯТЬ В РУКИ"),
            equipHotbarType = FirstPersonPlayerController.HotbarItemType.Fish
        }, player.fishCount, FirstPersonPlayerController.STACK_FOOD_HERB);

        // 11. Qovurilgan Baliq (10 tagacha):
        int cookedFish = (IslandSurvivalVitals.Instance != null) ? IslandSurvivalVitals.Instance.cookedFishCount : 0;
        AddStackedEntries(new BackpackSlotEntry
        {
            id = BackpackItemId.CookedFish,
            icon = iconFish,
            iconTint = new Color(1.0f, 0.72f, 0.34f, 1f),
            name = Loc.T("Qovurilgan Baliq", "Grilled Fish", "Жареная рыба"),
            description = Loc.T(
                "Yeyilganda +48 Ochlik va +25 Jon tiklaydi ([V] yoki itga [E] bering).",
                "Restores +48 Hunger & +25 HP ([V]), or give to the dog [E].",
                "Восстанавливает +48 Сытости и +25 Здоровья ([V])."
            ),
            canDrop = true,
            canUseOrEquip = true,
            primaryActionLabel = Loc.T("YEYISH (+48 OCHLIK)", "EAT (+48 HUNGER)", "СЪЕСТЬ (+48 СЫТ.)")
        }, cookedFish, FirstPersonPlayerController.STACK_FOOD_HERB);

        // 12. Xom Go'sht (10 tagacha):
        AddStackedEntries(new BackpackSlotEntry
        {
            id = BackpackItemId.RawMeat,
            icon = iconRawMeat,
            iconTint = Color.white,
            name = Loc.T("Xom Go'sht", "Raw Meat", "Сырое мясо"),
            description = Loc.T(
                "Gulxan yonida [R] bosib qovuring — juda to'yimli ovqatga aylanadi.",
                "Grill near a campfire with [R] to make a hearty meal.",
                "Пожарьте у костра [R] для сытной еды."
            ),
            canDrop = true,
            canUseOrEquip = false
        }, player.rawMeatCount, FirstPersonPlayerController.STACK_FOOD_HERB);

        // 13. Qovurilgan Go'sht (10 tagacha):
        int cookedMeat = (IslandSurvivalVitals.Instance != null) ? IslandSurvivalVitals.Instance.cookedMeatCount : 0;
        AddStackedEntries(new BackpackSlotEntry
        {
            id = BackpackItemId.CookedMeat,
            icon = iconCookedMeat,
            iconTint = Color.white,
            name = Loc.T("Qovurilgan Go'sht", "Grilled Meat", "Жареное мясо"),
            description = Loc.T(
                "Yeyilganda +60 Ochlik va +32 Jon beradi ([V] yoki shu yerdan).",
                "Restores +60 Hunger and +32 Health when eaten.",
                "Даёт +60 Сытости и +32 Здоровья."
            ),
            canDrop = true,
            canUseOrEquip = true,
            primaryActionLabel = Loc.T("YEYISH (+60 OCHLIK)", "EAT (+60 HUNGER)", "СЪЕСТЬ (+60 СЫТ.)")
        }, cookedMeat, FirstPersonPlayerController.STACK_FOOD_HERB);

        // 14. Dorivor Malham (10 tagacha):
        AddStackedEntries(new BackpackSlotEntry
        {
            id = BackpackItemId.HealingHerb,
            icon = iconHerb,
            iconTint = Color.white,
            name = Loc.T("Dorivor Malham", "Healing Herb", "Лечебная трава"),
            description = Loc.T(
                "Ichilganda darhol +45 Jon tiklaydi ([Q] yoki shu yerdan).",
                "Immediately restores +45 Health when used ([Q] or here).",
                "Мгновенно восстанавливает +45 Здоровья ([Q] или здесь)."
            ),
            canDrop = true,
            canUseOrEquip = true,
            primaryActionLabel = Loc.T("ICHISH (+45 JON)", "HEAL (+45 HP)", "ПРИМЕНИТЬ (+45 HP)")
        }, player.healingHerbs, FirstPersonPlayerController.STACK_FOOD_HERB);

        // 15. Parashyut:
        PlayerParachuteSystem ps = PlayerParachuteSystem.Instance;
        if (ps != null && (ps.hasParachutePacked || ps.parachuteCount > 0) && activeEntries.Count < TOTAL_CELLS)
        {
            activeEntries.Add(new BackpackSlotEntry
            {
                id = BackpackItemId.Parachute,
                icon = iconParachute,
                iconTint = Color.white,
                name = Loc.T($"Parashyut (Lv.{ps.parachuteSpeedLevel})", $"Parachute (Lv.{ps.parachuteSpeedLevel})", $"Парашют (Lv.{ps.parachuteSpeedLevel})"),
                description = Loc.T(
                    "Havo shari yoki tog'dan sakraganda havoda [Space] bilan ochiladi.",
                    "Opens mid-air with [Space] when jumping from the Balloon or cliffs.",
                    "Открывается в воздухе на [Space]."
                ),
                count = Mathf.Max(1, ps.parachuteCount),
                stackCap = 1,
                slotCostEach = 1,
                totalSlotsUsed = 1,
                canDrop = true,
                canUseOrEquip = false
            });
        }

        // 16. Chaqmoqtosh:
        if (player.hasFlint && activeEntries.Count < TOTAL_CELLS)
        {
            activeEntries.Add(new BackpackSlotEntry
            {
                id = BackpackItemId.Flint,
                icon = iconFlint,
                iconTint = Color.white,
                name = Loc.T("Chaqmoqtosh", "Flint", "Кремень"),
                description = Loc.T(
                    "Gulxan yoqish uchun abadiy olov vositasi.",
                    "Permanent fire starter for campfires.",
                    "Огниво для разжигания костров."
                ),
                count = 1,
                stackCap = 1,
                slotCostEach = 1,
                totalSlotsUsed = 1,
                canDrop = false,
                canUseOrEquip = false
            });
        }

        // 17. Tilla Tangalar:
        if (player.goldCoins > 0 && activeEntries.Count < TOTAL_CELLS)
        {
            activeEntries.Add(new BackpackSlotEntry
            {
                id = BackpackItemId.Gold,
                icon = iconCoin,
                iconTint = Color.white,
                name = Loc.T("Tilla Tangalar", "Gold Coins", "Золотые монеты"),
                description = Loc.T(
                    "Oqsoqol do'konida ([B]) yangi sumka katakchalarini ochish va buyumlar olish uchun ishlatiladi.",
                    "Spend at Elder's Shop ([B]) to unlock more backpack cells and buy gear.",
                    "Тратьте в Лавке ([B]) на открытие новых ячеек рюкзака и снаряжение."
                ),
                count = player.goldCoins,
                stackCap = 999999,
                slotCostEach = 1,
                totalSlotsUsed = 1,
                canDrop = false,
                canUseOrEquip = false
            });
        }
    }

    private bool TryFindEntry(BackpackItemId id, out BackpackSlotEntry found)
    {
        for (int i = 0; i < activeEntries.Count; i++)
        {
            if (activeEntries[i].id == id)
            {
                found = activeEntries[i];
                return true;
            }
        }
        found = default;
        return false;
    }

    private void ExecutePrimaryAction(BackpackItemId id)
    {
        if (player == null) return;

        switch (id)
        {
            case BackpackItemId.Axe:
            case BackpackItemId.Bucket:
            case BackpackItemId.Spear:
            case BackpackItemId.StandingTorch:
            case BackpackItemId.WallTorch:
            case BackpackItemId.Torch:
            case BackpackItemId.RawFish:
                if (TryFindEntry(id, out var entry) && entry.canUseOrEquip)
                {
                    if (entry.isHeld)
                    {
                        player.SelectHotbarItemType(FirstPersonPlayerController.HotbarItemType.EmptyHand);
                    }
                    else
                    {
                        player.SelectHotbarItemType(entry.equipHotbarType);
                        SetBackpackOpen(false);
                    }
                }
                break;

            case BackpackItemId.CookedFish:
                IslandSurvivalVitals.Instance?.EatCookedFishFromUI();
                break;

            case BackpackItemId.CookedMeat:
                IslandSurvivalVitals.Instance?.EatCookedMeatFromUI();
                break;

            case BackpackItemId.HealingHerb:
                IslandSurvivalDirector.Instance?.UseHealingHerb();
                break;

            case BackpackItemId.Trap:
                IslandWeaponAndCraftSystem.Instance?.TryPlaceTrapFromUI();
                break;
        }
    }

    private void DropFromBackpack(BackpackItemId id, int requestedAmount)
    {
        if (player == null || requestedAmount <= 0) return;

        switch (id)
        {
            case BackpackItemId.Bucket:
                if (IslandWaterBucketSystem.Instance != null && IslandWaterBucketSystem.Instance.hasBucket)
                {
                    IslandWaterBucketSystem.Instance.ThrowBucketForward();
                    PlayBagSfx(dropClip, 0.95f, 0.7f);
                }
                break;

            case BackpackItemId.Wood:
                if (player.woodCount > 0)
                {
                    int amt = Mathf.Min(requestedAmount, player.woodCount);
                    player.woodCount -= amt;
                    SpawnDroppedResource(CollectibleResource.ResourceType.Wood, amt);
                    PlayBagSfx(dropClip, 0.95f, 0.7f);
                    player.ShowNotification(Loc.T(
                        $"<color=#FFA844>🪵 {amt} ta yog'och yerga tashlandi (Sumkada qoldi: {player.woodCount})</color>",
                        $"<color=#FFA844>🪵 Dropped {amt} wood on the ground (Left: {player.woodCount})</color>",
                        $"<color=#FFA844>🪵 Выброшено {amt} дерева (Осталось: {player.woodCount})</color>"
                    ), 2.5f);
                }
                break;

            case BackpackItemId.Stone:
                if (player.stoneCount > 0)
                {
                    int amt = Mathf.Min(requestedAmount, player.stoneCount);
                    player.stoneCount -= amt;
                    SpawnDroppedResource(CollectibleResource.ResourceType.Stone, amt);
                    PlayBagSfx(dropClip, 0.85f, 0.7f);
                    player.ShowNotification(Loc.T(
                        $"<color=#FFA844>🪨 {amt} ta tosh yerga tashlandi (Sumkada qoldi: {player.stoneCount})</color>",
                        $"<color=#FFA844>🪨 Dropped {amt} stone on the ground (Left: {player.stoneCount})</color>",
                        $"<color=#FFA844>🪨 Выброшено {amt} камня (Осталось: {player.stoneCount})</color>"
                    ), 2.5f);
                }
                break;

            case BackpackItemId.Spear:
                if (IslandWeaponAndCraftSystem.Instance != null && IslandWeaponAndCraftSystem.Instance.spearCount > 0)
                {
                    int amt = Mathf.Min(requestedAmount, IslandWeaponAndCraftSystem.Instance.spearCount);
                    IslandWeaponAndCraftSystem.Instance.spearCount -= amt;
                    player.ApplyActiveHotbarSlot();
                    PlayBagSfx(dropClip, 0.92f, 0.65f);
                    player.ShowNotification(Loc.T(
                        $"<color=#FFA844>🔱 {amt} ta nayza sumkadan olib tashlandi</color>",
                        $"<color=#FFA844>🔱 Removed {amt} spear(s) from backpack</color>",
                        $"<color=#FFA844>🔱 Убрано копий: {amt}</color>"
                    ), 2.2f);
                }
                break;

            case BackpackItemId.Trap:
                if (IslandWeaponAndCraftSystem.Instance != null && IslandWeaponAndCraftSystem.Instance.trapCount > 0)
                {
                    int amt = Mathf.Min(requestedAmount, IslandWeaponAndCraftSystem.Instance.trapCount);
                    IslandWeaponAndCraftSystem.Instance.trapCount -= amt;
                    PlayBagSfx(dropClip, 0.9f, 0.65f);
                    player.ShowNotification(Loc.T(
                        $"<color=#FFA844>🪤 {amt} ta tuzoq sumkadan olib tashlandi</color>",
                        $"<color=#FFA844>🪤 Removed {amt} trap(s) from backpack</color>",
                        $"<color=#FFA844>🪤 Убрано ловушек: {amt}</color>"
                    ), 2.2f);
                }
                break;

            case BackpackItemId.StandingTorch:
                if (IslandStandingTorchSystem.Instance != null && IslandStandingTorchSystem.Instance.torchInventoryCount > 0)
                {
                    int amt = Mathf.Min(requestedAmount, IslandStandingTorchSystem.Instance.torchInventoryCount);
                    IslandStandingTorchSystem.Instance.torchInventoryCount -= amt;
                    player.ApplyActiveHotbarSlot();
                    PlayBagSfx(dropClip, 0.95f, 0.65f);
                    player.ShowNotification(Loc.T(
                        $"<color=#FFA844>🔥 {amt} ta qo'riqlash mash'alasi olib tashlandi</color>",
                        $"<color=#FFA844>🔥 Removed {amt} standing torch(es)</color>",
                        $"<color=#FFA844>🔥 Убрано сторожевых факелов: {amt}</color>"
                    ), 2.2f);
                }
                break;

            case BackpackItemId.WallTorch:
                if (IslandStandingTorchSystem.Instance != null && IslandStandingTorchSystem.Instance.wallTorchInventoryCount > 0)
                {
                    int amt = Mathf.Min(requestedAmount, IslandStandingTorchSystem.Instance.wallTorchInventoryCount);
                    IslandStandingTorchSystem.Instance.wallTorchInventoryCount -= amt;
                    player.ApplyActiveHotbarSlot();
                    PlayBagSfx(dropClip, 0.95f, 0.65f);
                    player.ShowNotification(Loc.T(
                        $"<color=#FFA844>🏮 {amt} ta devor mash'alasi olib tashlandi</color>",
                        $"<color=#FFA844>🏮 Removed {amt} wall torch(es)</color>",
                        $"<color=#FFA844>🏮 Убрано настенных факелов: {amt}</color>"
                    ), 2.2f);
                }
                break;

            case BackpackItemId.RawFish:
                if (player.fishCount > 0)
                {
                    int amt = Mathf.Min(requestedAmount, player.fishCount);
                    player.fishCount -= amt;
                    player.ApplyActiveHotbarSlot();
                    PlayBagSfx(dropClip, 0.9f, 0.65f);
                    player.ShowNotification(Loc.T(
                        $"<color=#FFA844>🐟 {amt} ta xom baliq olib tashlandi</color>",
                        $"<color=#FFA844>🐟 Discarded {amt} raw fish</color>",
                        $"<color=#FFA844>🐟 Выброшено сырой рыбы: {amt}</color>"
                    ), 2.2f);
                }
                break;

            case BackpackItemId.CookedFish:
                if (IslandSurvivalVitals.Instance != null && IslandSurvivalVitals.Instance.cookedFishCount > 0)
                {
                    int amt = Mathf.Min(requestedAmount, IslandSurvivalVitals.Instance.cookedFishCount);
                    IslandSurvivalVitals.Instance.cookedFishCount -= amt;
                    PlayBagSfx(dropClip, 0.9f, 0.65f);
                    player.ShowNotification(Loc.T(
                        $"<color=#FFA844>🍗 {amt} ta qovurilgan baliq olib tashlandi</color>",
                        $"<color=#FFA844>🍗 Discarded {amt} grilled fish</color>",
                        $"<color=#FFA844>🍗 Выброшено жареной рыбы: {amt}</color>"
                    ), 2.2f);
                }
                break;

            case BackpackItemId.RawMeat:
                if (player.rawMeatCount > 0)
                {
                    int amt = Mathf.Min(requestedAmount, player.rawMeatCount);
                    player.rawMeatCount -= amt;
                    PlayBagSfx(dropClip, 0.9f, 0.65f);
                    player.ShowNotification(Loc.T(
                        $"<color=#FFA844>🥩 {amt} ta xom go'sht olib tashlandi</color>",
                        $"<color=#FFA844>🥩 Discarded {amt} raw meat</color>",
                        $"<color=#FFA844>🥩 Выброшено сырого мяса: {amt}</color>"
                    ), 2.2f);
                }
                break;

            case BackpackItemId.CookedMeat:
                if (IslandSurvivalVitals.Instance != null && IslandSurvivalVitals.Instance.cookedMeatCount > 0)
                {
                    int amt = Mathf.Min(requestedAmount, IslandSurvivalVitals.Instance.cookedMeatCount);
                    IslandSurvivalVitals.Instance.cookedMeatCount -= amt;
                    PlayBagSfx(dropClip, 0.9f, 0.65f);
                    player.ShowNotification(Loc.T(
                        $"<color=#FFA844>🥩 {amt} ta qovurilgan go'sht olib tashlandi</color>",
                        $"<color=#FFA844>🥩 Discarded {amt} grilled meat</color>",
                        $"<color=#FFA844>🥩 Выброшено жареного мяса: {amt}</color>"
                    ), 2.2f);
                }
                break;

            case BackpackItemId.HealingHerb:
                if (player.healingHerbs > 0)
                {
                    int amt = Mathf.Min(requestedAmount, player.healingHerbs);
                    player.healingHerbs -= amt;
                    PlayBagSfx(dropClip, 0.95f, 0.65f);
                    player.ShowNotification(Loc.T(
                        $"<color=#FFA844>🌿 {amt} ta malham olib tashlandi</color>",
                        $"<color=#FFA844>🌿 Discarded {amt} healing herb(s)</color>",
                        $"<color=#FFA844>🌿 Убрано лечебных трав: {amt}</color>"
                    ), 2.2f);
                }
                break;

            case BackpackItemId.Parachute:
                if (PlayerParachuteSystem.Instance != null)
                {
                    PlayerParachuteSystem.Instance.hasParachutePacked = false;
                    PlayerParachuteSystem.Instance.parachuteCount = 0;
                    PlayerParachuteSystem.Instance.parachuteDurability = 0;
                    PlayBagSfx(dropClip, 0.88f, 0.65f);
                    player.ShowNotification(Loc.T(
                        "<color=#FFA844>🪂 Parashyut sumkadan olib tashlandi (+1 bo'sh katak)</color>",
                        "<color=#FFA844>🪂 Parachute removed from backpack (+1 free cell)</color>",
                        "<color=#FFA844>🪂 Парашют убран из рюкзака (+1 ячейка)</color>"
                    ), 2.4f);
                }
                break;
        }
    }

    private void SpawnDroppedResource(CollectibleResource.ResourceType type, int amount)
    {
        if (player == null || amount <= 0) return;

        Transform cam = player.cameraTransform != null ? player.cameraTransform : player.transform;
        Vector3 fwd = cam.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = player.transform.forward;
        fwd.Normalize();

        Vector3 spawnPos = player.transform.position + fwd * 1.45f + Vector3.up * 0.95f;
        Shader litShader = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");

        if (type == CollectibleResource.ResourceType.Wood)
        {
            if (droppedWoodMat == null && litShader != null)
            {
                droppedWoodMat = new Material(litShader);
                droppedWoodMat.color = new Color(0.55f, 0.36f, 0.18f);
                Texture2D woodTex = IslandAssetRegistry.Load<Texture2D>("Assets/Medieval_house_lite/Textures/wood1/wood1_BaseColor.png");
                if (woodTex != null)
                {
                    droppedWoodMat.SetTexture("_BaseMap", woodTex);
                    droppedWoodMat.mainTexture = woodTex;
                }
            }

            GameObject log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            log.name = "Tashlangan_Yogoch";
            log.transform.position = spawnPos;
            log.transform.localScale = new Vector3(0.28f, 0.52f, 0.28f);
            log.transform.rotation = Quaternion.Euler(90f, Random.Range(0f, 360f), 0f);
            if (droppedWoodMat != null) log.GetComponent<Renderer>().sharedMaterial = droppedWoodMat;

            Rigidbody rb = log.AddComponent<Rigidbody>();
            rb.mass = 3.0f;
            rb.linearVelocity = fwd * 2.8f + Vector3.up * 1.4f;

            CollectibleResource cr = log.AddComponent<CollectibleResource>();
            cr.resourceType = CollectibleResource.ResourceType.Wood;
            cr.resourceName = amount > 1 ? "Yog'och To'plami" : "Yog'och G'o'lasi";
            cr.amount = amount;

            log.AddComponent<DroppedLogSettler>();
        }
        else if (type == CollectibleResource.ResourceType.Stone)
        {
            if (droppedStoneMat == null && litShader != null)
            {
                droppedStoneMat = new Material(litShader);
                droppedStoneMat.color = new Color(0.48f, 0.50f, 0.54f);
                droppedStoneMat.SetFloat("_Smoothness", 0.22f);
            }

            GameObject stone = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            stone.name = "Tashlangan_Tosh";
            stone.transform.position = spawnPos;
            stone.transform.localScale = new Vector3(0.36f, 0.26f, 0.32f);
            stone.transform.rotation = Quaternion.Euler(Random.Range(0f, 30f), Random.Range(0f, 360f), Random.Range(0f, 30f));
            if (droppedStoneMat != null) stone.GetComponent<Renderer>().sharedMaterial = droppedStoneMat;

            Rigidbody rb = stone.AddComponent<Rigidbody>();
            rb.mass = 3.5f;
            rb.linearVelocity = fwd * 2.8f + Vector3.up * 1.3f;

            CollectibleResource cr = stone.AddComponent<CollectibleResource>();
            cr.resourceType = CollectibleResource.ResourceType.Stone;
            cr.resourceName = "Tosh bo'lagi";
            cr.amount = amount;

            stone.AddComponent<DroppedLogSettler>();
        }
    }

    private int ComputeBackpackStateHash()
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
                h = h * 31 + wb.maxWaterCharges;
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
            return h;
        }
    }

    void OnGUI()
    {
        if (!isOpen || player == null || IslandDemoMenuManager.IsMenuOpen || HermitBarterShop.IsShopOpen || IslandWorldMap.IsMapOpen)
        {
            return;
        }

        EnsureAssets();
        if (Event.current.type == EventType.Layout || (isDirty && activeEntries.Count == 0))
        {
            int curHash = ComputeBackpackStateHash();
            if (isDirty || curHash != lastBuiltStateHash)
            {
                RebuildSlots();
                lastBuiltStateHash = curHash;
                isDirty = false;
            }
        }

        GUI.depth = -64;
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), overlayTex);

        float w = Mathf.Min(Screen.width - 40f, 940f);
        float h = Mathf.Min(Screen.height - 40f, 604f);
        Rect box = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        GUI.DrawTexture(box, panelBgTex);

        // Sarlavha paneli (Header):
        Rect headerRect = new Rect(box.x + 14f, box.y + 12f, w - 28f, 74f);
        GUI.DrawTexture(headerRect, headerBgTex);

        GUI.Label(new Rect(headerRect.x + 16f, headerRect.y + 8f, 310f, 28f),
            Loc.T("🎒 SUMKA VA INVENTAR", "🎒 SURVIVAL BACKPACK", "🎒 РЮКЗАК И ИНВЕНТАРЬ"), titleStyle);
        GUI.Label(new Rect(headerRect.x + 16f, headerRect.y + 38f, 360f, 22f),
            Loc.T("Narsani tanlang, qo'lga oling yoki sudrab yerga tashlang", "Click to inspect, equip, or drag out to drop", "Выберите, возьмите в руки или перетащите для сброса"), subStyle);

        // Tilla tangalar balansi (Header o'rtasi):
        float coinBoxX = headerRect.x + 365f;
        if (iconCoin != null)
        {
            GUI.DrawTexture(new Rect(coinBoxX, headerRect.y + 24f, 24f, 24f), iconCoin, ScaleMode.ScaleToFit, true);
        }
        GUI.Label(new Rect(coinBoxX + 30f, headerRect.y + 22f, 130f, 28f),
            $"<color=#FFD74D>{Loc.T("Tilla:", "Gold:", "Золото:")} {player.goldCoins}</color>", pillStyle);

        // Sumka hajmi va sig'im bar (Header o'ng qismi):
        int usedSlots = player.GetUsedBackpackSlots();
        int capSlots = player.GetBackpackCapacity();
        int freeSlots = Mathf.Max(0, capSlots - usedSlots);
        float fillRatio = capSlots > 0 ? Mathf.Clamp01((float)usedSlots / capSlots) : 1f;
        Color barCol = fillRatio >= 0.95f ? new Color(0.86f, 0.25f, 0.22f, 1f) : (fillRatio >= 0.75f ? new Color(0.92f, 0.60f, 0.16f, 1f) : new Color(0.32f, 0.78f, 0.45f, 1f));

        float capX = headerRect.x + 485f;
        float capW = headerRect.width - 545f;
        GUI.Label(new Rect(capX, headerRect.y + 12f, capW, 22f),
            Loc.T($"Lv.{player.backpackLevel}  •  <b>{usedSlots}/{capSlots}</b> katak  |  Bo'sh: <color=#7CFC00>{freeSlots} ta</color>",
                  $"Lv.{player.backpackLevel}  •  <b>{usedSlots}/{capSlots}</b> cells  |  Free: <color=#7CFC00>{freeSlots}</color>",
                  $"Lv.{player.backpackLevel}  •  <b>{usedSlots}/{capSlots}</b> яч.  |  Своб.: <color=#7CFC00>{freeSlots}</color>"), pillStyle);

        Rect capBarBg = new Rect(capX, headerRect.y + 42f, capW, 12f);
        Color prevC = GUI.color;
        GUI.color = new Color(0.05f, 0.06f, 0.08f, 0.96f);
        GUI.DrawTexture(capBarBg, Texture2D.whiteTexture);
        GUI.color = barCol;
        GUI.DrawTexture(new Rect(capBarBg.x + 1f, capBarBg.y + 1f, Mathf.Max(0f, (capBarBg.width - 2f) * fillRatio), capBarBg.height - 2f), Texture2D.whiteTexture);
        GUI.color = prevC;

        // Yuqori o'ng X yopish tugmasi (telefonda kattaroq):
        bool pendingClose = false;
        bool isMobBag = IslandMobileControls.IsMobileUIActive;
        Rect closeRect = isMobBag
            ? new Rect(headerRect.xMax - 64f, headerRect.y + 12f, 54f, 46f)
            : new Rect(headerRect.xMax - 42f, headerRect.y + 18f, 32f, 32f);
        if (GUI.Button(closeRect, "✕", closeBtnStyle))
        {
            pendingClose = true;
        }

        // Keyingi harakatlarni OnGUI chizish tugagandan keyin bajarish uchun kechiktirilgan o'zgaruvchilar:
        BackpackItemId? pendingUseId = null;
        BackpackItemId? pendingDropId = null;
        int pendingDropAmount = 0;

        // Chap tomon: Katakchali Inventar Setkasi (6 × 4 = 24 katakcha):
        float gridX = box.x + 22f;
        float gridY = box.y + 98f;
        float slotSize = 78f;
        float slotGap = 10f;
        float gridW = GRID_COLS * slotSize + (GRID_COLS - 1) * slotGap;
        float gridH = GRID_ROWS * slotSize + (GRID_ROWS - 1) * slotGap;

        Event e = Event.current;
        Vector2 mousePos = e.mousePosition;

        for (int idx = 0; idx < TOTAL_CELLS; idx++)
        {
            int col = idx % GRID_COLS;
            int row = idx / GRID_COLS;
            Rect cellRect = new Rect(gridX + col * (slotSize + slotGap), gridY + row * (slotSize + slotGap), slotSize, slotSize);
            bool isSelected = (selectedSlotIndex == idx);
            bool isHovered = cellRect.Contains(mousePos);

            if (idx >= capSlots)
            {
                // Qulflangan katakcha (do'kondan Lv.2/3/4 orqali ochiladi):
                GUI.DrawTexture(cellRect, isSelected ? slotSelectedTex : slotLockedTex);
                if (iconLock != null)
                {
                    Color oldC = GUI.color;
                    GUI.color = new Color(1f, 1f, 1f, 0.55f);
                    GUI.DrawTexture(new Rect(cellRect.x + 22f, cellRect.y + 16f, slotSize - 44f, slotSize - 44f), iconLock, ScaleMode.ScaleToFit, true);
                    GUI.color = oldC;
                }
                int reqLv = (idx < 16) ? 2 : (idx < 20 ? 3 : 4);
                Rect lockTag = new Rect(cellRect.xMax - 34f, cellRect.yMax - 20f, 30f, 16f);
                GUI.DrawTexture(lockTag, badgeBgTex);
                GUI.Label(lockTag, $"Lv.{reqLv}", slotCostBadgeStyle);

                if (isHovered && e.type == EventType.MouseDown && e.button == 0)
                {
                    selectedSlotIndex = idx;
                    e.Use();
                }
                continue;
            }

            if (idx >= activeEntries.Count)
            {
                GUI.DrawTexture(cellRect, isSelected ? slotHoverTex : slotEmptyTex);
                if (isHovered && e.type == EventType.MouseDown && e.button == 0)
                {
                    selectedSlotIndex = idx;
                    e.Use();
                }
                continue;
            }

            BackpackSlotEntry entry = activeEntries[idx];
            bool isDraggedSelf = (isDragging && dragCandidateSlot == idx);

            Texture2D bg = isSelected ? slotSelectedTex : (isHovered ? slotHoverTex : slotBgTex);
            GUI.DrawTexture(cellRect, bg);

            // Ikonka:
            if (entry.icon != null)
            {
                Color oldC = GUI.color;
                Color tint = entry.iconTint;
                if (isDraggedSelf) tint.a *= 0.35f;
                GUI.color = tint;
                Rect iconRect = new Rect(cellRect.x + 12f, cellRect.y + 11f, slotSize - 24f, slotSize - 26f);
                GUI.DrawTexture(iconRect, entry.icon, ScaleMode.ScaleToFit, true);
                GUI.color = oldC;
            }

            // Yuqori chap burchakda "QO'LDA" belgisi:
            if (entry.isHeld)
            {
                Rect heldBg = new Rect(cellRect.x + 4f, cellRect.y + 4f, 44f, 15f);
                Color oldC = GUI.color;
                GUI.color = new Color(0.95f, 0.74f, 0.22f, 0.96f);
                GUI.DrawTexture(heldBg, Texture2D.whiteTexture);
                GUI.color = oldC;
                GUI.Label(heldBg, Loc.T("QO'LDA", "HELD", "В РУКЕ"), heldTagStyle);
            }

            // Pastki o'ng burchakda soni / zaxira yorlig'i:
            string badgeTxt = !string.IsNullOrEmpty(entry.badgeOverride)
                ? entry.badgeOverride
                : (entry.count > 1 ? entry.count.ToString() : null);
            if (!string.IsNullOrEmpty(badgeTxt))
            {
                float bw = Mathf.Max(22f, badgeTxt.Length * 8f + 8f);
                Rect bRect = new Rect(cellRect.xMax - bw - 4f, cellRect.yMax - 20f, bw, 16f);
                GUI.DrawTexture(bRect, badgeBgTex);
                GUI.Label(bRect, badgeTxt, slotCountStyle);
            }

            // Sichqoncha ustiga kelganda yuqori o'ng burchakda tezkor olib tashlash [×] tugmasi:
            Rect removeRect = new Rect(cellRect.xMax - 21f, cellRect.y + 3f, 18f, 18f);
            bool clickedRemoveBtn = false;
            if (entry.canDrop && isHovered && !isDragging)
            {
                if (GUI.Button(removeRect, "×", cellRemoveStyle))
                {
                    pendingDropId = entry.id;
                    pendingDropAmount = 1;
                    selectedSlotIndex = idx;
                    clickedRemoveBtn = true;
                }
            }

            // Sichqoncha hodisalari (Tanlash, Ikki marta bosish, O'ng tugma bilan tashlash, Sudrash):
            if (!clickedRemoveBtn && isHovered)
            {
                bool hitRemove = (entry.canDrop && removeRect.Contains(mousePos));
                if (e.type == EventType.MouseDown && e.button == 0 && !hitRemove)
                {
                    selectedSlotIndex = idx;
                    float now = Time.realtimeSinceStartup;
                    if (lastClickedSlotIndex == idx && (now - lastClickTime) < 0.34f)
                    {
                        if (entry.canUseOrEquip) pendingUseId = entry.id;
                        lastClickTime = -10f;
                    }
                    else
                    {
                        lastClickedSlotIndex = idx;
                        lastClickTime = now;
                    }

                    if (entry.canDrop)
                    {
                        dragCandidateSlot = idx;
                        draggingIcon = entry.icon;
                        draggingTint = entry.iconTint;
                        draggingSlotCount = entry.count;
                        dragStartMouse = mousePos;
                    }
                    e.Use();
                }
                else if (e.type == EventType.MouseDown && e.button == 1 && entry.canDrop)
                {
                    selectedSlotIndex = idx;
                    pendingDropId = entry.id;
                    pendingDropAmount = 1;
                    e.Use();
                }
            }
        }

        // Sudrab boshlashni tekshirish:
        if (e.type == EventType.MouseDrag && e.button == 0 && dragCandidateSlot >= 0 && dragCandidateSlot < activeEntries.Count && !isDragging)
        {
            if (Vector2.Distance(mousePos, dragStartMouse) > 10f)
            {
                isDragging = true;
                draggingItemId = activeEntries[dragCandidateSlot].id;
                draggingSlotCount = activeEntries[dragCandidateSlot].count;
                draggingIcon = activeEntries[dragCandidateSlot].icon;
                draggingTint = activeEntries[dragCandidateSlot].iconTint;
                e.Use();
            }
        }

        // Katakchalar ostidagi Tashlash chizig'i (Drop Zone Strip):
        Rect dropStripRect = new Rect(gridX, gridY + gridH + 12f, gridW, 56f);
        float halfDropW = (gridW - 10f) * 0.5f;
        Rect dropOneRect = new Rect(dropStripRect.x, dropStripRect.y, halfDropW, dropStripRect.height);
        Rect dropAllRect = new Rect(dropStripRect.x + halfDropW + 10f, dropStripRect.y, halfDropW, dropStripRect.height);

        if (isDragging)
        {
            bool overOne = dropOneRect.Contains(mousePos);
            bool overAll = dropAllRect.Contains(mousePos);

            GUI.DrawTexture(dropOneRect, overOne ? removeBtnTex : dropOneBgTex);
            GUI.Label(dropOneRect, Loc.T("🗑️ BU YERGA TASHLASH (1 TA)", "🗑️ DROP HERE (1 PC)", "🗑️ БРОСИТЬ СЮДА (1 ШТ.)"), dropZoneStyle);

            GUI.DrawTexture(dropAllRect, overAll ? btnDangerTex : dropAllBgTex);
            GUI.Label(dropAllRect, Loc.T("🗑️ BUTUN KATAKCHANI TASHLASH", "🗑️ DROP THIS STACK", "🗑️ СБРОСИТЬ ЯЧЕЙКУ"), dropZoneStyle);
        }
        else
        {
            GUI.DrawTexture(dropStripRect, slotEmptyTex);
            GUI.Label(dropStripRect, Loc.T(
                "💡 Maslahat: Narsani olib tashlash uchun ustidagi [×] tugmasini bosing, o'ng tugma bosing yoki sudrab tashlang",
                "💡 Tip: Click [×] on an item, right-click it, or drag & drop outside to remove items",
                "💡 Совет: Нажмите [×], кликните ПКМ или перетащите предмет, чтобы убрать его"
            ), footerHintStyle);
        }

        // Drag qo'yib yuborish (MouseUp):
        if (e.type == EventType.MouseUp && e.button == 0)
        {
            if (isDragging && draggingItemId.HasValue)
            {
                if (dropAllRect.Contains(mousePos))
                {
                    pendingDropId = draggingItemId.Value;
                    pendingDropAmount = Mathf.Max(1, draggingSlotCount);
                }
                else if (dropOneRect.Contains(mousePos) || !box.Contains(mousePos))
                {
                    pendingDropId = draggingItemId.Value;
                    pendingDropAmount = 1;
                }
                ResetDragState();
                e.Use();
            }
            else
            {
                dragCandidateSlot = -1;
            }
        }

        // O'ng tomon: Tanlangan Buyum / Katakcha Tafsiloti (Inspector Panel):
        float inspX = gridX + gridW + 18f;
        float inspW = box.xMax - 22f - inspX;
        Rect inspCard = new Rect(inspX, gridY, inspW, 294f);
        GUI.DrawTexture(inspCard, inspectorBgTex);

        if (selectedSlotIndex >= capSlots && selectedSlotIndex < TOTAL_CELLS)
        {
            int reqLv = (selectedSlotIndex < 16) ? 2 : (selectedSlotIndex < 20 ? 3 : 4);
            int nextGold = player.GetNextBackpackUpgradeCost();

            Rect bigIconFrame = new Rect(inspCard.x + 14f, inspCard.y + 14f, 82f, 82f);
            GUI.DrawTexture(bigIconFrame, slotLockedTex);
            if (iconLock != null)
            {
                GUI.DrawTexture(new Rect(bigIconFrame.x + 14f, bigIconFrame.y + 14f, 54f, 54f), iconLock, ScaleMode.ScaleToFit, true);
            }
            float txtX = bigIconFrame.xMax + 12f;
            float txtW = inspCard.xMax - 14f - txtX;
            GUI.Label(new Rect(txtX, inspCard.y + 14f, txtW, 44f),
                Loc.T($"Qulflangan Katakcha (Lv.{reqLv})", $"Locked Cell (Lv.{reqLv})", $"Закрытая ячейка (Lv.{reqLv})"), inspectorNameStyle);
            GUI.Label(new Rect(txtX, inspCard.y + 62f, txtW, 24f),
                Loc.T($"Sumka Lv.{player.backpackLevel}/4", $"Backpack Lv.{player.backpackLevel}/4", $"Рюкзак Lv.{player.backpackLevel}/4"), inspectorMetaStyle);

            GUI.DrawTexture(new Rect(inspCard.x + 14f, inspCard.y + 106f, inspCard.width - 28f, 1f), cardBorderTex);
            GUI.Label(new Rect(inspCard.x + 14f, inspCard.y + 114f, inspCard.width - 28f, 110f),
                Loc.T($"Bu katakcha hali yopiq. Oqsoqol do'konida ([B] → Tilla Savdo) {nextGold} tilla tangaga sumkani kuchaytirib +4 ta qo'shimcha katakcha oching!",
                      $"This cell is still locked. Upgrade your backpack at Elder's Shop ([B] → Gold Shop) for {nextGold} Gold to unlock +4 cells!",
                      $"Эта ячейка закрыта. Откройте +4 ячейки в Лавке Старейшины ([B] → Золотая лавка) за {nextGold} золота!"),
                inspectorDescStyle);

            GUI.Button(new Rect(inspCard.x + 14f, inspCard.y + 240f, inspCard.width - 28f, 38f),
                Loc.T("OQSOQOL DO'KONIDA [B] OCHILADI", "UNLOCK AT ELDER SHOP [B]", "ОТКРЫВАЕТСЯ В ЛАВКЕ [B]"), btnDisabledStyle);
        }
        else if (selectedSlotIndex >= 0 && selectedSlotIndex < activeEntries.Count)
        {
            BackpackSlotEntry selEntry = activeEntries[selectedSlotIndex];
            Rect bigIconFrame = new Rect(inspCard.x + 14f, inspCard.y + 14f, 82f, 82f);
            GUI.DrawTexture(bigIconFrame, slotBgTex);
            if (selEntry.icon != null)
            {
                Color oldC = GUI.color;
                GUI.color = selEntry.iconTint;
                GUI.DrawTexture(new Rect(bigIconFrame.x + 8f, bigIconFrame.y + 8f, 66f, 66f), selEntry.icon, ScaleMode.ScaleToFit, true);
                GUI.color = oldC;
            }

            float txtX = bigIconFrame.xMax + 12f;
            float txtW = inspCard.xMax - 14f - txtX;
            GUI.Label(new Rect(txtX, inspCard.y + 14f, txtW, 44f), selEntry.name, inspectorNameStyle);

            string slotTxt = selEntry.stackCap > 1
                ? Loc.T($"Katakda: {selEntry.count}/{selEntry.stackCap}", $"In cell: {selEntry.count}/{selEntry.stackCap}", $"В ячейке: {selEntry.count}/{selEntry.stackCap}")
                : Loc.T($"Soni: {selEntry.count}  •  1 katakcha", $"Count: {selEntry.count}  •  1 cell", $"Кол-во: {selEntry.count}  •  1 ячейка");
            GUI.Label(new Rect(txtX, inspCard.y + 62f, txtW, 24f), slotTxt, inspectorMetaStyle);

            GUI.DrawTexture(new Rect(inspCard.x + 14f, inspCard.y + 106f, inspCard.width - 28f, 1f), cardBorderTex);
            GUI.Label(new Rect(inspCard.x + 14f, inspCard.y + 114f, inspCard.width - 28f, 76f), selEntry.description, inspectorDescStyle);

            float btnX = inspCard.x + 14f;
            float btnW = inspCard.width - 28f;
            float btnY = inspCard.y + 194f;

            if (selEntry.canUseOrEquip)
            {
                if (GUI.Button(new Rect(btnX, btnY, btnW, 38f), selEntry.primaryActionLabel, btnPrimaryStyle))
                {
                    pendingUseId = selEntry.id;
                }
            }
            else
            {
                GUI.Button(new Rect(btnX, btnY, btnW, 38f), Loc.T("RESURS / BUYUM", "SURVIVAL MATERIAL", "РЕСУРС / ПРЕДМЕТ"), btnDisabledStyle);
            }

            float dropRowY = inspCard.y + 240f;
            if (selEntry.canDrop)
            {
                if (selEntry.count > 1)
                {
                    float halfB = (btnW - 8f) * 0.5f;
                    if (GUI.Button(new Rect(btnX, dropRowY, halfB, 38f), Loc.T("1 TA TASHLASH", "DROP 1", "БРОСИТЬ 1"), btnDangerStyle))
                    {
                        pendingDropId = selEntry.id;
                        pendingDropAmount = 1;
                    }
                    if (GUI.Button(new Rect(btnX + halfB + 8f, dropRowY, halfB, 38f), Loc.T("KATAKNI BO'SHATISH", "DROP STACK", "СБРОСИТЬ ВСЁ"), closeBtnStyle))
                    {
                        pendingDropId = selEntry.id;
                        pendingDropAmount = selEntry.count;
                    }
                }
                else
                {
                    string singleDropLbl = (selEntry.id == BackpackItemId.Bucket || selEntry.id == BackpackItemId.Wood || selEntry.id == BackpackItemId.Stone)
                        ? Loc.T("YERGA TASHLASH", "DROP ON GROUND", "БРОСИТЬ НА ЗЕМЛЮ")
                        : Loc.T("SUMKADAN OLIB TASHLASH", "REMOVE FROM BAG", "УБРАТЬ ИЗ РЮКЗАКА");
                    if (GUI.Button(new Rect(btnX, dropRowY, btnW, 38f), singleDropLbl, btnDangerStyle))
                    {
                        pendingDropId = selEntry.id;
                        pendingDropAmount = 1;
                    }
                }
            }
            else
            {
                GUI.Button(new Rect(btnX, dropRowY, btnW, 38f), Loc.T("DOIMIY BUYUM", "PERMANENT ITEM", "ПОСТОЯННЫЙ ПРЕДМЕТ"), btnDisabledStyle);
            }
        }
        else
        {
            GUI.Label(inspCard, Loc.T("Bo'sh katakcha — bu yerga yangi narsalar sig'adi", "Empty unlocked cell — ready for new items", "Пустая открытая ячейка"), emptySlotLabelStyle);
        }

        // O'ng pastki Holat Kartasi (O'yinchi holati va sumka kengaytirish ma'lumoti):
        Rect statCard = new Rect(inspX, gridY + 306f, inspW, 104f);
        GUI.DrawTexture(statCard, inspectorBgTex);

        GUI.Label(new Rect(statCard.x + 14f, statCard.y + 8f, statCard.width - 28f, 20f),
            Loc.T("HOLAT VA SUMKA MA'LUMOTI", "SURVIVOR STATUS", "СТАТУС И РЮКЗАК"), statusHeaderStyle);

        string timeStr = (DayNightAtmosphereController.Instance != null)
            ? DayNightAtmosphereController.Instance.GetFormattedTimeString()
            : Loc.T("12:00 (Kunduz)", "12:00 (Day)", "12:00 (День)");
        string weatherStr = (IslandWeatherSystem.Instance != null)
            ? IslandWeatherSystem.Instance.GetWeatherLabelUz()
            : Loc.T("Ochiq", "Clear", "Ясно");
        int balLv = (IslandHotAirBalloon.Instance != null) ? IslandHotAirBalloon.Instance.balloonSpeedLevel : 1;

        GUI.Label(new Rect(statCard.x + 14f, statCard.y + 30f, statCard.width - 28f, 20f),
            $"❤️ {Loc.T("Jon:", "HP:", "Здор.:")} <b>{player.playerHealth}/{player.maxPlayerHealth}</b>   •   🎈 {Loc.T("Shar:", "Balloon:", "Шар:")} Lv.{balLv}", statusLineStyle);
        GUI.Label(new Rect(statCard.x + 14f, statCard.y + 52f, statCard.width - 28f, 20f),
            $"🕒 {timeStr}   •   ☁️ {weatherStr}", statusLineStyle);

        int nextCost = player.GetNextBackpackUpgradeCost();
        string upgLine = player.backpackLevel >= 4
            ? $"<color=#7CFC00>{Loc.T("🎒 Barcha 24 katakcha ochilgan (MAX Lv.4)", "🎒 All 24 cells unlocked (MAX Lv.4)", "🎒 Все 24 ячейки открыты (MAX Lv.4)")}</color>"
            : $"<color=#FFD74D>{Loc.T($"💡 [B] Do'kon: {nextCost} tillaga +4 katakcha oching", $"💡 [B] Shop: Unlock +4 cells for {nextCost} Gold", $"💡 [B] Лавка: Откройте +4 яч. за {nextCost} золота")}</color>";
        GUI.Label(new Rect(statCard.x + 14f, statCard.y + 74f, statCard.width - 28f, 22f), upgLine, statusLineStyle);

        // Pastki Yopish Tugmasi:
        float footerY = box.yMax - 50f;
        GUI.Label(new Rect(gridX, footerY + 8f, 460f, 24f),
            Loc.T("<b>[Tab / I / B]</b> Sumka  •  <b>[K]</b> Oqsoqol & It bilan yurish  •  <b>[1..8]</b> Hotbar", "<b>[Tab / I / B]</b> Bag  •  <b>[K]</b> Squad Follow  •  <b>[1..8]</b> Hotbar", "<b>[Tab / I / B]</b> Рюкзак  •  <b>[K]</b> Идти вместе  •  <b>[1..8]</b> Хотбар"), footerHintStyle);

        if (GUI.Button(new Rect(box.xMax - 222f, footerY, 200f, 38f),
            Loc.T("YOPISH  [Tab / ESC]", "CLOSE  [Tab / ESC]", "ЗАКРЫТЬ  [Tab / ESC]"), closeBtnStyle))
        {
            pendingClose = true;
        }

        // Sudralayotgan buyumni kursor ostida chizish:
        if (isDragging && draggingIcon != null)
        {
            Color oldC = GUI.color;
            GUI.color = draggingTint;
            GUI.DrawTexture(new Rect(mousePos.x - 28f, mousePos.y - 28f, 56f, 56f), draggingIcon, ScaleMode.ScaleToFit, true);
            GUI.color = oldC;
        }

        // Barcha kechiktirilgan amallarni chizish tugaganidan keyin xavfsiz bajarish:
        if (pendingUseId.HasValue)
        {
            ExecutePrimaryAction(pendingUseId.Value);
            isDirty = true;
        }
        if (pendingDropId.HasValue && pendingDropAmount > 0)
        {
            DropFromBackpack(pendingDropId.Value, pendingDropAmount);
            isDirty = true;
        }
        if (pendingClose)
        {
            SetBackpackOpen(false);
        }
    }
}
