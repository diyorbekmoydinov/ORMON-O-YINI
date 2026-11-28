using UnityEngine;

/// <summary>
/// [F1] Boshqaruv va Omon Qolish Qo'llanmasi (Controls & Survival Quick Reference UI):
/// - O'yin davomida istalgan vaqtda [F1] bosilganda ekran markazida chiroyli 2-ustunli oynada ochiladi.
/// - Yangi o'yinchilar barcha klavish va imkoniyatlarni darhol ko'rib olishi uchun mo'ljallangan (0 GC).
/// </summary>
public class IslandControlsGuideUI : MonoBehaviour
{
    public static IslandControlsGuideUI Instance { get; private set; }
    public static bool IsGuideOpen => Instance != null && Instance.isOpen;

    private bool isOpen = false;
    private bool stylesReady = false;

    private Texture2D overlayTex, panelTex, headerTex, cardTex, keyBadgeTex, closeBtnTex, closeBtnHoverTex, goldLineTex;
    private GUIStyle titleStyle, subStyle, secTitleStyle, keyStyle, descStyle, closeBtnStyle, footerStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandControlsGuideUI");
        obj.AddComponent<IslandControlsGuideUI>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void SetGuideOpen(bool open)
    {
        if (isOpen == open) return;
        isOpen = open;

        if (open)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else if (!IslandDemoMenuManager.IsMenuOpen && !IslandWorldMap.IsMapOpen && !HermitBarterShop.IsShopOpen &&
                 !IslandBackpackUI.IsBackpackOpen && !IslandCargoStorage.IsAnyStorageOpen &&
                 !IslandWeaponAndCraftSystem.IsCraftMenuOpen && !IslandMysteryAndFinale.IsReadingNote)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    void Update()
    {
        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (player == null) return;

        bool blocked = player.playerHealth <= 0 || player.isIntroCutsceneActive || HermitIntroCinematic.isCinematicPlaying ||
                       IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen || HermitBarterShop.IsShopOpen ||
                       IslandBackpackUI.IsBackpackOpen || IslandCargoStorage.IsAnyStorageOpen ||
                       IslandWeaponAndCraftSystem.IsCraftMenuOpen || IslandMysteryAndFinale.IsReadingNote;

        if (isOpen && blocked)
        {
            SetGuideOpen(false);
            return;
        }

        if (!blocked && Input.GetKeyDown(KeyCode.F1))
        {
            SetGuideOpen(!isOpen);
        }
    }

    private static Texture2D MakeTex(Color c) => IslandUiShared.MakeTex(c);
    private static Texture2D MakeBevel(Color topCol, Color botCol, Color borderCol) => IslandUiShared.MakeBevelTex(topCol, botCol, borderCol, 24);

    private void EnsureStyles()
    {
        if (stylesReady) return;
        stylesReady = true;

        Color bronze = new Color(0.76f, 0.57f, 0.28f, 0.90f);
        overlayTex = MakeTex(new Color(0.015f, 0.022f, 0.032f, 0.80f));
        panelTex = MakeBevel(new Color(0.075f, 0.09f, 0.118f, 0.98f), new Color(0.045f, 0.055f, 0.074f, 0.99f), bronze);
        headerTex = MakeBevel(new Color(0.11f, 0.13f, 0.168f, 0.98f), new Color(0.078f, 0.092f, 0.118f, 0.99f), new Color(0.55f, 0.43f, 0.24f, 0.80f));
        cardTex = MakeBevel(new Color(0.09f, 0.108f, 0.138f, 0.97f), new Color(0.06f, 0.072f, 0.094f, 0.98f), new Color(0.26f, 0.31f, 0.38f, 0.80f));
        keyBadgeTex = MakeBevel(new Color(0.22f, 0.18f, 0.10f, 1f), new Color(0.14f, 0.11f, 0.06f, 1f), new Color(0.88f, 0.68f, 0.30f, 0.95f));
        closeBtnTex = MakeBevel(new Color(0.52f, 0.17f, 0.15f, 1f), new Color(0.36f, 0.10f, 0.09f, 1f), new Color(0.84f, 0.36f, 0.30f, 0.92f));
        closeBtnHoverTex = MakeBevel(new Color(0.68f, 0.22f, 0.19f, 1f), new Color(0.48f, 0.14f, 0.12f, 1f), new Color(0.98f, 0.48f, 0.42f, 0.98f));
        goldLineTex = MakeTex(new Color(0.72f, 0.54f, 0.26f, 0.55f));

        titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        titleStyle.normal.textColor = new Color(0.96f, 0.83f, 0.48f);

        subStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft };
        subStyle.normal.textColor = new Color(0.72f, 0.78f, 0.86f);

        secTitleStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        secTitleStyle.normal.textColor = new Color(0.94f, 0.82f, 0.52f);

        keyStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        keyStyle.normal.textColor = new Color(1.0f, 0.88f, 0.48f);

        descStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft };
        descStyle.normal.textColor = new Color(0.88f, 0.90f, 0.94f);

        closeBtnStyle = new GUIStyle(GUI.skin.button) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        closeBtnStyle.normal.background = closeBtnTex;
        closeBtnStyle.hover.background = closeBtnHoverTex;
        closeBtnStyle.normal.textColor = Color.white;
        closeBtnStyle.hover.textColor = Color.white;

        footerStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft };
        footerStyle.normal.textColor = new Color(0.74f, 0.80f, 0.88f);
    }

    void OnGUI()
    {
        if (!isOpen || IslandDemoMenuManager.IsMenuOpen) return;
        EnsureStyles();
        GUI.depth = -68;

        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), overlayTex);

        float w = Mathf.Min(Screen.width - 32f, 860f);
        float h = Mathf.Min(Screen.height - 32f, 540f);
        Rect box = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        GUI.DrawTexture(box, panelTex);

        Rect hdr = new Rect(box.x + 12f, box.y + 12f, w - 24f, 58f);
        GUI.DrawTexture(hdr, headerTex);
        GUI.Label(new Rect(hdr.x + 16f, hdr.y + 6f, 520f, 26f),
            Loc.T("⌨️ BOSHQARUV VA OMON QOLISH QO'LLANMASI", "⌨️ CONTROLS & SURVIVAL GUIDE", "⌨️ УПРАВЛЕНИЕ И ПАМЯТКА ВЫЖИВШЕГО"), titleStyle);
        GUI.Label(new Rect(hdr.x + 16f, hdr.y + 32f, 620f, 20f),
            Loc.T("O'yin davomida [F1] orqali istalgan payt ochish yoki yopish mumkin",
                  "Press [F1] anytime during gameplay to open or close this guide",
                  "Нажмите [F1] в любой момент игры, чтобы открыть или закрыть памятку"), subStyle);

        if (GUI.Button(new Rect(hdr.xMax - 42f, hdr.y + 12f, 32f, 32f), "×", closeBtnStyle))
        {
            SetGuideOpen(false);
            return;
        }

        float bodyY = hdr.yMax + 12f;
        float bodyH = box.yMax - 58f - bodyY;
        float colW = (w - 36f) * 0.5f;

        Rect leftCol = new Rect(box.x + 12f, bodyY, colW, bodyH);
        Rect rightCol = new Rect(leftCol.xMax + 12f, bodyY, colW, bodyH);
        GUI.DrawTexture(leftCol, cardTex);
        GUI.DrawTexture(rightCol, cardTex);

        // Chap ustun: Harakat, Inventar va Qurilish
        float ly = leftCol.y + 10f;
        DrawSectionHeader(leftCol.x + 14f, ref ly, leftCol.width - 28f,
            Loc.T("🏃 HARAKAT VA ASOSIY", "🏃 MOVEMENT & INTERACTION", "🏃 ДВИЖЕНИЕ И ДЕЙСТВИЯ"));
        DrawKeyRow(leftCol.x + 14f, ref ly, leftCol.width - 28f, "W A S D", Loc.T("Yurish / Suzish / Uchish", "Walk / Swim / Fly", "Ходьба / Плавание / Полёт"));
        DrawKeyRow(leftCol.x + 14f, ref ly, leftCol.width - 28f, "Shift / Space", Loc.T("Yugurish / Sakrash", "Sprint / Jump", "Бег / Прыжок"));
        DrawKeyRow(leftCol.x + 14f, ref ly, leftCol.width - 28f, "E", Loc.T("Olish, Suhbat, Sandiq, Suv quyish", "Pick up, Talk, Chest, Pour water", "Взять, Диалог, Сундук, Полить"));
        DrawKeyRow(leftCol.x + 14f, ref ly, leftCol.width - 28f, "1 .. 8", Loc.T("Qo'ldagi buyumni tez almashtirish", "Quick-select Hotbar slots", "Выбор слотов хотбара"));

        ly += 8f;
        DrawSectionHeader(leftCol.x + 14f, ref ly, leftCol.width - 28f,
            Loc.T("🎒 SUMKA, SAVDO VA QURILISH", "🎒 BAG, SHOP & BUILDING", "🎒 РЮКЗАК, ЛАВКА И СТРОЙКА"));
        DrawKeyRow(leftCol.x + 14f, ref ly, leftCol.width - 28f, "Tab / I", Loc.T("Katakchali Sumka oynasi", "Open Grid Backpack", "Открыть рюкзак"));
        DrawKeyRow(leftCol.x + 14f, ref ly, leftCol.width - 28f, "B", Loc.T("Oqsoqol Do'koni (yaqinda) / Sumka", "Elder Barter Shop / Backpack", "Лавка Старейшины / Рюкзак"));
        DrawKeyRow(leftCol.x + 14f, ref ly, leftCol.width - 28f, "Z", Loc.T("Uy, Devor va Eshik qurish rejimi", "Base & Cabin Building Mode", "Режим строительства базы"));
        DrawKeyRow(leftCol.x + 14f, ref ly, leftCol.width - 28f, "M", Loc.T("Orol Xaritasi va GPS belgi", "Island World Map & GPS", "Карта острова и метка GPS"));

        // O'ng ustun: Jang, Hayot va Maxsus imkoniyatlar
        float ry = rightCol.y + 10f;
        DrawSectionHeader(rightCol.x + 14f, ref ry, rightCol.width - 28f,
            Loc.T("⚔️ JANG VA OMON QOLISH", "⚔️ COMBAT & SURVIVAL", "⚔️ БОЙ И ВЫЖИВАНИЕ"));
        DrawKeyRow(rightCol.x + 14f, ref ry, rightCol.width - 28f, "LMB / RMB", Loc.T("Zarba berish / Nayzani otish", "Melee Strike / Throw Spear", "Удар / Бросок копья"));
        DrawKeyRow(rightCol.x + 14f, ref ry, rightCol.width - 28f, "Q / V", Loc.T("Malham ichish (+Jon) / Ovqat yeyish", "Use Herb (+HP) / Eat Cooked Food", "Лечебная трава / Съесть еду"));
        DrawKeyRow(rightCol.x + 14f, ref ry, rightCol.width - 28f, "T / E / R", Loc.T("Gulxan yoqish / Go'sht pishirish va yeyish", "Build Campfire / Cook & Eat Meat", "Костёр / Жарить и есть мясо"));
        DrawKeyRow(rightCol.x + 14f, ref ry, rightCol.width - 28f, "X", Loc.T("Yerga tikanli tuzoq o'rnatish", "Place Spike Trap on ground", "Установить ловушку"));

        ry += 8f;
        DrawSectionHeader(rightCol.x + 14f, ref ry, rightCol.width - 28f,
            Loc.T("🐶 HAMROH VA MAXSUS", "🐶 COMPANION & SPECIAL", "🐶 СПУТНИК И ОСОБОЕ"));
        DrawKeyRow(rightCol.x + 14f, ref ry, rightCol.width - 28f, "K", Loc.T("It (Bo'ron)ni ergashtirish / qaytarish", "Call / Release Storm the Dog", "Позвать / отпустить собаку Бурю"));
        DrawKeyRow(rightCol.x + 14f, ref ry, rightCol.width - 28f, "H / U", Loc.T("Qo'l mash'alasi / Suv chelagi", "Toggle Hand Torch / Water Bucket", "Ручной факел / Ведро воды"));
        DrawKeyRow(rightCol.x + 14f, ref ry, rightCol.width - 28f, "F", Loc.T("Havo sharidan parashyutda sakrash", "Parachute jump from Balloon", "Прыжок с парашютом с шара"));
        DrawKeyRow(rightCol.x + 14f, ref ry, rightCol.width - 28f, "ESC", Loc.T("Pauza, Sozlamalar va O'yinni Saqlash", "Pause, Settings & Save Game", "Пауза, Настройки и Сохранение"));

        // Pastki satr:
        Rect foot = new Rect(box.x + 14f, box.yMax - 42f, w - 28f, 32f);
        GUI.Label(new Rect(foot.x, foot.y, foot.width - 170f, 32f),
            Loc.T("💡 Oqsoqol uyidagi Katta Sandiqda ortiqcha yuklarni sichqoncha bilan sudrab saqlang!",
                  "💡 Drag & drop extra items into the Grand Chest inside the Elder's House!",
                  "💡 Храните лишние припасы в Большом сундуке внутри дома Старейшины!"), footerStyle);

        if (GUI.Button(new Rect(foot.xMax - 156f, foot.y, 156f, 32f),
            Loc.T("YOPISH [F1 / ESC]", "CLOSE [F1 / ESC]", "ЗАКРЫТЬ [F1 / ESC]"), closeBtnStyle))
        {
            SetGuideOpen(false);
        }
    }

    private void DrawSectionHeader(float x, ref float y, float w, string title)
    {
        GUI.Label(new Rect(x, y, w, 22f), title, secTitleStyle);
        y += 23f;
        GUI.DrawTexture(new Rect(x, y, w, 1f), goldLineTex);
        y += 6f;
    }

    private void DrawKeyRow(float x, ref float y, float w, string keyTxt, string descTxt)
    {
        Rect badge = new Rect(x, y + 2f, 92f, 22f);
        GUI.DrawTexture(badge, keyBadgeTex);
        GUI.Label(badge, keyTxt, keyStyle);
        GUI.Label(new Rect(x + 102f, y, w - 102f, 26f), descTxt, descStyle);
        y += 28f;
    }
}
