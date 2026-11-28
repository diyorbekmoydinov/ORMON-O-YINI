using UnityEngine;

/// <summary>
/// Orol Oqsoqoli Savdo Do'koni (Hermit Barter Shop — Iqtisodiyot va Savdo Tizimi):
/// - Oqsoqol yoniga borib [B] tugmasini bosganda ochiladi.
/// - 3 ta qulay bo'lim:
///   1. [🪵🪨 Resurslar Bilan]: Yog'och va Tosh bilan buyumlar, qurollar, sandiq va ta'minot sotib olish.
///   2. [🪙 Pul / Tilla Bilan]: Tilla tangalar (pul) orqali to'g'ridan-to'g'ri xarid qilish.
///   3. [💰 Sotish (Pul Ishlash)]: Ortiqcha yog'och, tosh va baliqlarni sotib tilla tanga ishlash!
/// </summary>
public class HermitBarterShop : MonoBehaviour
{
    public static HermitBarterShop Instance { get; private set; }
    public static bool IsShopOpen => Instance != null && Instance.isShopOpen;

    public bool isShopOpen = false;
    public int currentShopTab = 0; // 0 = Resurslar bilan, 1 = Pul/Tilla bilan, 2 = Resurslarni sotish

    private FirstPersonPlayerController player;
    private AudioSource sfxSource;
    private AudioClip tradeClip;

    private Texture2D overlayTex;
    private Texture2D panelBgTex;
    private Texture2D cardBgTex;
    private Texture2D buyBtnTex;
    private Texture2D buyBtnHoverTex;
    private Texture2D tabActiveTex;
    private Texture2D tabInactiveTex;
    private Texture2D disabledBtnTex;
    private Texture2D closeBtnTex;

    private Texture2D iconSpear, iconFish, iconParachute, iconCoin, iconTorch, iconBucket;

    private GUIStyle titleStyle;
    private GUIStyle resStyle;
    private GUIStyle tabActiveStyle;
    private GUIStyle tabInactiveStyle;
    private GUIStyle cardNameStyle;
    private GUIStyle cardPriceStyle;
    private GUIStyle buyBtnStyle;
    private GUIStyle disabledBtnStyle;
    private GUIStyle closeBtnStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("HermitBarterShop");
        obj.AddComponent<HermitBarterShop>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        sfxSource = gameObject.AddComponent<AudioSource>();
        sfxSource.spatialBlend = 0f;
        sfxSource.playOnAwake = false;
        tradeClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_CoinTrade.wav")
                 ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HitSound.wav");
    }

    void Update()
    {
        if (player == null)
        {
            player = FirstPersonPlayerController.Instance;
            if (player == null) player = FindAnyObjectByType<FirstPersonPlayerController>();
            return;
        }

        if (player.isOnShipDeck || player.isIntroCutsceneActive || HermitIntroCinematic.isCinematicPlaying)
        {
            if (isShopOpen) SetShopOpen(false);
            return;
        }

        if (IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen || IslandWeaponAndCraftSystem.IsCraftMenuOpen || IslandMysteryAndFinale.IsReadingNote || IslandBackpackUI.IsBackpackOpen)
        {
            return;
        }

        bool nearHermit = IsPlayerNearHermit();

        if (isShopOpen)
        {
            if (Input.GetKeyDown(KeyCode.B) || Input.GetKeyDown(KeyCode.Escape) || !nearHermit)
            {
                SetShopOpen(false);
            }
            return;
        }

        if (nearHermit)
        {
            Transform hermitTr = GetHermitTransform();
            if (hermitTr != null)
            {
                float d = Vector3.Distance(player.transform.position, hermitTr.position);
                if (d <= 4.5f)
                {
                    HermitAutonomousAI ai = hermitTr.GetComponent<HermitAutonomousAI>();
                    if (ai == null) ai = HermitAutonomousAI.Instance;
                    IslandInteractionFocus.RegisterCandidate(
                        "hermit_talk",
                        Loc.T(
                            "👴 [E] Suhbat  |  🤝 [B] Do'kon  |  👥 [K] Birga yurish",
                            "👴 [E] Talk  |  🤝 [B] Elder Shop  |  👥 [K] Follow Me",
                            "👴 [E] Поговорить  |  🤝 [B] Лавка  |  👥 [K] Идти вместе"
                        ),
                        hermitTr.position + Vector3.up * 1.35f,
                        4.5f,
                        0.5f,
                        false,
                        d,
                        -0.4f,
                        () => { if (ai != null) ai.TriggerDialogue(player); });
                }
            }

            if (Input.GetKeyDown(KeyCode.B))
            {
                SetShopOpen(true);
            }
        }
    }

    private Transform GetHermitTransform()
    {
        if (HermitAutonomousAI.Instance != null) return HermitAutonomousAI.Instance.transform;
        if (IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.hermitObject != null) return IslandHermitCamp.Instance.hermitObject.transform;
        return null;
    }

    public bool IsPlayerNearHermit()
    {
        if (player == null) return false;
        if (IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.hermitObject != null)
        {
            float d = Vector3.Distance(player.transform.position, IslandHermitCamp.Instance.hermitObject.transform.position);
            if (d <= 5.4f) return true;
        }
        if (HermitAutonomousAI.Instance != null)
        {
            float d = Vector3.Distance(player.transform.position, HermitAutonomousAI.Instance.transform.position);
            if (d <= 5.4f) return true;
        }
        return false;
    }

    public void SetShopOpen(bool open)
    {
        isShopOpen = open;
        if (open)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else if (!IslandDemoMenuManager.IsMenuOpen && !IslandWorldMap.IsMapOpen && !IslandWeaponAndCraftSystem.IsCraftMenuOpen && !IslandMysteryAndFinale.IsReadingNote && !IslandBackpackUI.IsBackpackOpen)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private Texture2D iconWood, iconStone, iconBackpack, cardBorderTex, iconSlotBgTex;
    private GUIStyle headerValStyle;

    private static Texture2D MakeTex(Color c) => IslandUiShared.MakeTex(c);
    private static Texture2D MakeBevelTex(Color topCol, Color botCol, Color borderCol) => IslandUiShared.MakeBevelTex(topCol, botCol, borderCol, 32);

    private Texture2D MakeTorchIconTex()
    {
        Texture2D t = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        t.filterMode = FilterMode.Point;
        Color clear = new Color(0f, 0f, 0f, 0f);
        Color wood = new Color(0.55f, 0.34f, 0.16f, 1f);
        Color iron = new Color(0.28f, 0.30f, 0.34f, 1f);
        Color outerFlame = new Color(1.0f, 0.42f, 0.06f, 1f);
        Color innerFlame = new Color(1.0f, 0.88f, 0.28f, 1f);

        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                Color c = clear;
                if (y >= 3 && y <= 16 && x >= 14 && x <= 17) c = wood;
                else if (y >= 17 && y <= 19 && x >= 12 && x <= 19) c = iron;
                else
                {
                    float dx = (x - 15.5f) / 6.5f;
                    float dy = (y - 23.0f) / 6.5f;
                    float d = dx * dx + dy * dy;
                    if (d < 0.36f) c = innerFlame;
                    else if (d < 0.92f) c = outerFlame;
                }
                t.SetPixel(x, y, c);
            }
        }
        t.Apply();
        return t;
    }

    private Texture2D MakeBackpackIconTex()
    {
        Texture2D t = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        t.filterMode = FilterMode.Point;
        Color clear = new Color(0f, 0f, 0f, 0f);
        Color leatherDark = new Color(0.38f, 0.22f, 0.10f, 1f);
        Color leatherBody = new Color(0.56f, 0.34f, 0.16f, 1f);
        Color flapCol = new Color(0.66f, 0.42f, 0.20f, 1f);
        Color buckleGold = new Color(0.92f, 0.74f, 0.24f, 1f);
        Color strap = new Color(0.28f, 0.16f, 0.08f, 1f);

        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                Color c = clear;
                if (y >= 24 && y <= 27 && ((x >= 11 && x <= 13) || (x >= 18 && x <= 20) || (y == 27 && x >= 11 && x <= 20)))
                    c = strap;
                else if (y >= 4 && y <= 24 && x >= 7 && x <= 24)
                {
                    bool edge = (x == 7 || x == 24 || y == 4 || y == 24);
                    if (edge) c = leatherDark;
                    else if (y >= 15) c = flapCol;
                    else if (y >= 6 && y <= 11 && x >= 10 && x <= 21) c = leatherDark;
                    else c = leatherBody;
                }
                if ((y == 14 || y == 15) && x >= 14 && x <= 17) c = buckleGold;
                t.SetPixel(x, y, c);
            }
        }
        t.Apply();
        return t;
    }

    private void EnsureStylesAndIcons()
    {
        if (titleStyle != null && iconWood != null && cardBorderTex != null) return;

        Color bronzeBorder = new Color(0.66f, 0.50f, 0.27f, 0.65f);
        Color cardEdge = new Color(0.32f, 0.35f, 0.40f, 0.72f);

        overlayTex = MakeTex(new Color(0.02f, 0.025f, 0.035f, 0.82f));
        panelBgTex = MakeBevelTex(new Color(0.08f, 0.095f, 0.12f, 0.97f), new Color(0.05f, 0.06f, 0.075f, 0.98f), bronzeBorder);
        cardBgTex = MakeBevelTex(new Color(0.115f, 0.135f, 0.165f, 0.97f), new Color(0.085f, 0.10f, 0.125f, 0.98f), cardEdge);
        cardBorderTex = MakeTex(bronzeBorder);
        iconSlotBgTex = MakeBevelTex(new Color(0.06f, 0.07f, 0.09f, 1.0f), new Color(0.08f, 0.09f, 0.11f, 1.0f), new Color(0.55f, 0.43f, 0.24f, 0.60f));

        buyBtnTex = MakeBevelTex(new Color(0.24f, 0.45f, 0.22f, 1.0f), new Color(0.16f, 0.32f, 0.15f, 1.0f), new Color(0.56f, 0.72f, 0.36f, 0.85f));
        buyBtnHoverTex = MakeBevelTex(new Color(0.30f, 0.56f, 0.27f, 1.0f), new Color(0.21f, 0.40f, 0.19f, 1.0f), new Color(0.76f, 0.86f, 0.44f, 0.95f));
        tabActiveTex = MakeBevelTex(new Color(0.58f, 0.35f, 0.10f, 1.0f), new Color(0.40f, 0.22f, 0.06f, 1.0f), new Color(0.86f, 0.64f, 0.28f, 0.90f));
        tabInactiveTex = MakeBevelTex(new Color(0.11f, 0.13f, 0.16f, 0.95f), new Color(0.08f, 0.095f, 0.12f, 0.98f), cardEdge);
        disabledBtnTex = MakeBevelTex(new Color(0.17f, 0.18f, 0.21f, 0.90f), new Color(0.13f, 0.14f, 0.16f, 0.92f), new Color(0.28f, 0.30f, 0.33f, 0.65f));
        closeBtnTex = MakeBevelTex(new Color(0.48f, 0.16f, 0.14f, 1.0f), new Color(0.34f, 0.10f, 0.09f, 1.0f), new Color(0.75f, 0.32f, 0.26f, 0.85f));

        iconSpear = Resources.Load<Texture2D>("ShopIcons/icon_spear");
        iconFish = Resources.Load<Texture2D>("ShopIcons/icon_fish");
        iconParachute = Resources.Load<Texture2D>("ShopIcons/icon_parachute");
        iconCoin = Resources.Load<Texture2D>("ShopIcons/icon_coin");
        iconTorch = Resources.Load<Texture2D>("ShopIcons/icon_torch") ?? MakeTorchIconTex();
        iconBucket = Resources.Load<Texture2D>("ShopIcons/icon_bucket") ?? iconCoin;
        iconWood = Resources.Load<Texture2D>("ShopIcons/icon_wood");
        iconStone = Resources.Load<Texture2D>("ShopIcons/icon_stone");
        iconBackpack = Resources.Load<Texture2D>("ShopIcons/icon_backpack") ?? MakeBackpackIconTex();

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 21,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        titleStyle.normal.textColor = new Color(0.92f, 0.80f, 0.50f);

        resStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft,
            richText = true
        };
        resStyle.normal.textColor = new Color(0.92f, 0.91f, 0.88f);

        headerValStyle = new GUIStyle(resStyle)
        {
            alignment = TextAnchor.MiddleCenter
        };

        tabActiveStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            border = new RectOffset(4, 4, 4, 4)
        };
        tabActiveStyle.normal.background = tabActiveTex;
        tabActiveStyle.hover.background = tabActiveTex;
        tabActiveStyle.normal.textColor = new Color(0.98f, 0.96f, 0.90f);

        tabInactiveStyle = new GUIStyle(tabActiveStyle);
        tabInactiveStyle.normal.background = tabInactiveTex;
        tabInactiveStyle.hover.background = MakeBevelTex(new Color(0.16f, 0.19f, 0.23f, 1.0f), new Color(0.11f, 0.13f, 0.16f, 1.0f), bronzeBorder);
        tabInactiveStyle.normal.textColor = new Color(0.72f, 0.77f, 0.83f);

        cardNameStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 15,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        cardNameStyle.normal.textColor = new Color(0.96f, 0.94f, 0.90f);

        cardPriceStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft,
            richText = true
        };
        cardPriceStyle.normal.textColor = new Color(0.78f, 0.83f, 0.89f);

        buyBtnStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            border = new RectOffset(4, 4, 4, 4)
        };
        buyBtnStyle.normal.background = buyBtnTex;
        buyBtnStyle.hover.background = buyBtnHoverTex;
        buyBtnStyle.active.background = buyBtnHoverTex;
        buyBtnStyle.normal.textColor = Color.white;
        buyBtnStyle.hover.textColor = Color.white;

        disabledBtnStyle = new GUIStyle(buyBtnStyle);
        disabledBtnStyle.normal.background = disabledBtnTex;
        disabledBtnStyle.hover.background = disabledBtnTex;
        disabledBtnStyle.normal.textColor = new Color(0.58f, 0.61f, 0.65f);

        closeBtnStyle = new GUIStyle(buyBtnStyle);
        closeBtnStyle.normal.background = closeBtnTex;
        closeBtnStyle.hover.background = MakeBevelTex(new Color(0.62f, 0.21f, 0.18f, 1.0f), new Color(0.45f, 0.14f, 0.12f, 1.0f), new Color(0.90f, 0.40f, 0.34f, 0.95f));
    }

    private void PlaySuccessSound()
    {
        if (sfxSource != null && tradeClip != null)
        {
            sfxSource.pitch = Random.Range(0.96f, 1.06f);
            sfxSource.PlayOneShot(tradeClip, 0.85f * IslandDemoMenuManager.SfxVolume);
        }
    }

    private bool TrySpendResources(int woodCost, int stoneCost)
    {
        if (player == null) return false;
        if (player.woodCount < woodCost || player.stoneCount < stoneCost)
        {
            player.ShowNotification(Loc.T(
                $"<color=#FF6666>Yetarli emas! Kerak: {woodCost} Yog'och va {stoneCost} Tosh.</color>",
                $"<color=#FF6666>Not enough! Need: {woodCost} Wood and {stoneCost} Stones.</color>",
                $"<color=#FF6666>Недостаточно! Нужно: {woodCost} Дерева и {stoneCost} Камней.</color>"
            ), 2.5f);
            return false;
        }
        player.woodCount -= woodCost;
        player.stoneCount -= stoneCost;
        PlaySuccessSound();
        player.ApplyActiveHotbarSlot();
        return true;
    }

    private bool TrySpendGold(int goldCost)
    {
        if (player == null) return false;
        if (player.goldCoins < goldCost)
        {
            player.ShowNotification(Loc.T(
                $"<color=#FF6666>Yetarli tilla yo'q! Kerak: {goldCost} Tilla tanga.</color>",
                $"<color=#FF6666>Not enough gold! Need: {goldCost} Gold Coins.</color>",
                $"<color=#FF6666>Недостаточно золота! Нужно: {goldCost} Золотых.</color>"
            ), 2.5f);
            return false;
        }
        player.goldCoins -= goldCost;
        PlaySuccessSound();
        return true;
    }

    private bool CanBarterFit(int woodCost, int stoneCost, int curItemCount, int gainAmt, int maxStack)
    {
        if (player == null) return false;
        int freed = (FirstPersonPlayerController.CountStacks(player.woodCount, FirstPersonPlayerController.STACK_WOOD) -
                     FirstPersonPlayerController.CountStacks(Mathf.Max(0, player.woodCount - woodCost), FirstPersonPlayerController.STACK_WOOD))
                  + (FirstPersonPlayerController.CountStacks(player.stoneCount, FirstPersonPlayerController.STACK_STONE) -
                     FirstPersonPlayerController.CountStacks(Mathf.Max(0, player.stoneCount - stoneCost), FirstPersonPlayerController.STACK_STONE));
        int extraNeeded = FirstPersonPlayerController.CountStacks(curItemCount + gainAmt, maxStack) -
                          FirstPersonPlayerController.CountStacks(curItemCount, maxStack);
        return (player.GetRemainingBackpackSpace() + freed) >= extraNeeded;
    }

    private bool DrawCard(Rect r, Texture2D icon, string itemTitle, string keyHint, string priceText, bool canAfford, string btnText = null)
    {
        if (string.IsNullOrEmpty(btnText)) btnText = Loc.T("OLISH", "BUY", "КУПИТЬ");
        GUI.DrawTexture(r, cardBgTex);

        float iconSize = r.height - 18f;
        Rect iconFrame = new Rect(r.x + 10f, r.y + 9f, iconSize, iconSize);
        GUI.DrawTexture(iconFrame, iconSlotBgTex);
        if (icon != null)
        {
            Rect iconRect = new Rect(iconFrame.x + 3f, iconFrame.y + 3f, iconSize - 6f, iconSize - 6f);
            GUI.DrawTexture(iconRect, icon, ScaleMode.ScaleToFit, true);
        }

        float tx = iconFrame.xMax + 12f;
        float tw = r.width - iconSize - 134f;
        GUI.Label(new Rect(tx, r.y + 10f, tw, 24f), itemTitle, cardNameStyle);
        GUI.Label(new Rect(tx, r.y + 36f, tw, 20f), $"<color=#96B8D4>{keyHint}</color>", cardPriceStyle);

        string priceColor = canAfford ? "#E2A84B" : "#C96A62";
        GUI.Label(new Rect(tx, r.y + 58f, tw, 22f), $"<color={priceColor}>{priceText}</color>", cardPriceStyle);

        Rect btnRect = new Rect(r.xMax - 110f, r.y + (r.height - 40f) * 0.5f, 98f, 40f);
        bool clicked = GUI.Button(btnRect, btnText, canAfford ? buyBtnStyle : disabledBtnStyle);
        return canAfford && clicked;
    }

    private float DrawMiniBalanceItem(float x, float y, Texture2D icon, string label)
    {
        if (icon != null)
        {
            GUI.DrawTexture(new Rect(x, y + 3f, 18f, 18f), icon, ScaleMode.ScaleToFit, true);
            x += 23f;
        }
        GUI.Label(new Rect(x, y, 130f, 24f), label, resStyle);
        return x + 136f;
    }

    void OnGUI()
    {
        if (!isShopOpen || player == null || IslandDemoMenuManager.IsMenuOpen) return;
        EnsureStylesAndIcons();
        GUI.depth = -65;

        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), overlayTex);

        float w = Mathf.Min(Screen.width - 40f, 920f);
        float h = Mathf.Min(Screen.height - 28f, currentShopTab == 1 ? 564f : (currentShopTab == 0 ? 512f : 412f));
        Rect box = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        GUI.DrawTexture(box, panelBgTex);

        // Sarlavha va Haqiqiy ikonkali Resurslar balansi:
        GUI.Label(new Rect(box.x, box.y + 12f, w, 30f),
            Loc.T("OQSOQOL SAVDO VA USTAXONA DO'KONI", "HERMIT'S TRADE & WORKSHOP", "ЛАВКА И МАСТЕРСКАЯ СТАРЕЙШИНЫ"), titleStyle);
        GUI.DrawTexture(new Rect(box.x + 28f, box.y + 44f, w - 56f, 1f), cardBorderTex);

        int bagUsedHdr = player.GetUsedBackpackSlots();
        int bagCapHdr = player.GetBackpackCapacity();
        float rowW = 795f;
        float bxPos = box.x + (w - rowW) * 0.5f;
        float byPos = box.y + 50f;
        bxPos = DrawMiniBalanceItem(bxPos, byPos, iconWood, $"<color=#D8AE68>{Loc.T("Yog'och:", "Wood:", "Дерево:")} {player.woodCount}</color>");
        bxPos = DrawMiniBalanceItem(bxPos, byPos, iconStone, $"<color=#C4CCD4>{Loc.T("Tosh:", "Stone:", "Камень:")} {player.stoneCount}</color>");
        bxPos = DrawMiniBalanceItem(bxPos, byPos, iconCoin, $"<color=#E5B64B>{Loc.T("Tilla:", "Gold:", "Золото:")} {player.goldCoins}</color>");
        bxPos = DrawMiniBalanceItem(bxPos, byPos, iconBackpack, $"<color=#7CE095>{Loc.T("Sumka:", "Bag:", "Рюкз.:")} {bagUsedHdr}/{bagCapHdr} (Lv.{player.backpackLevel})</color>");
        GUI.Label(new Rect(bxPos, byPos, 130f, 24f), $"<color=#D96A62>{Loc.T("Jon:", "HP:", "Здор.:")} {player.playerHealth}/{player.maxPlayerHealth}</color>", resStyle);

        // 3 ta Bo'lim (Tabs):
        float tabW = (w - 44f) / 3f;
        float tabY = box.y + 82f;

        if (GUI.Button(new Rect(box.x + 22f, tabY, tabW - 4f, 36f),
            Loc.T("BARTER VA USTAXONA", "BARTER & CRAFT", "ОБМЕН И МАСТЕРСКАЯ"), currentShopTab == 0 ? tabActiveStyle : tabInactiveStyle))
        {
            currentShopTab = 0;
        }
        if (GUI.Button(new Rect(box.x + 22f + tabW, tabY, tabW - 4f, 36f),
            Loc.T("TILLA SAVDO", "GOLD SHOP", "ЗОЛОТАЯ ЛАВКА"), currentShopTab == 1 ? tabActiveStyle : tabInactiveStyle))
        {
            currentShopTab = 1;
        }
        if (GUI.Button(new Rect(box.x + 22f + tabW * 2f, tabY, tabW - 4f, 36f),
            Loc.T("SOTISH (PUL ISHLASH)", "SELL (EARN GOLD)", "ПРОДАТЬ (ЗАРАБОТАТЬ)"), currentShopTab == 2 ? tabActiveStyle : tabInactiveStyle))
        {
            currentShopTab = 2;
        }

        float pad = 22f;
        float gap = currentShopTab == 1 ? 8f : 14f;
        float cardW = (w - pad * 2f - 14f) * 0.5f;
        float cardH = currentShopTab == 1 ? 84f : 90f;
        float startY = box.y + 130f;

        string lblBuy = Loc.T("OLISH", "BUY", "КУПИТЬ");
        string lblUpgrade = Loc.T("KUCHAYTIRISH", "UPGRADE", "УЛУЧШИТЬ");
        string lblSell = Loc.T("SOTISH", "SELL", "ПРОДАТЬ");
        string lblOwned = Loc.T("BOR", "OWNED", "ЕСТЬ");
        string lblMax = "MAX";

        // ==========================================
        // 1. BO'LIM: RESURSLAR BILAN (Yog'och & Tosh)
        // ==========================================
        if (currentShopTab == 0)
        {
            if (DrawCard(new Rect(box.x + pad, startY, cardW, cardH), iconSpear,
                Loc.T("5x Jangovar Nayza", "5x Combat Spears", "5x Боевых копий"),
                Loc.T("[RMB] Otish  |  [LMB] Sanchish", "[RMB] Throw  |  [LMB] Thrust", "[ПКМ] Бросок  |  [ЛКМ] Удар"),
                Loc.T("3 Yog'och  •  2 Tosh", "3 Wood  •  2 Stone", "3 Дерева  •  2 Камня"),
                player.woodCount >= 3 && player.stoneCount >= 2, lblBuy))
            {
                int curSp = IslandWeaponAndCraftSystem.Instance != null ? IslandWeaponAndCraftSystem.Instance.spearCount : 0;
                if (!CanBarterFit(3, 2, curSp, 5, FirstPersonPlayerController.STACK_SPEAR))
                {
                    player.ShowBackpackFullWarning(1);
                }
                else if (TrySpendResources(3, 2))
                {
                    if (IslandWeaponAndCraftSystem.Instance != null) IslandWeaponAndCraftSystem.Instance.spearCount += 5;
                    player.SelectHotbarItemType(FirstPersonPlayerController.HotbarItemType.Spear);
                    player.ShowNotification(Loc.T("<color=#7CFC00>+5 ta Jangovar Nayza olindi!</color>", "<color=#7CFC00>+5 Combat Spears obtained!</color>", "<color=#7CFC00>+5 Боевых копий получено!</color>"), 2.5f);
                }
            }

            if (DrawCard(new Rect(box.x + pad + cardW + gap, startY, cardW, cardH), iconTorch,
                Loc.T("3x Qo'riqlash Mash'alasi", "3x Standing Torches", "3x Сторожевых факела"),
                Loc.T("[LMB] Orol chetiga o'rnatish (36m)", "[LMB] Place on perimeter (36m radar)", "[ЛКМ] Ставить на землю (радар 36м)"),
                Loc.T("3 Yog'och  •  1 Tosh", "3 Wood  •  1 Stone", "3 Дерева  •  1 Камень"),
                player.woodCount >= 3 && player.stoneCount >= 1, lblBuy))
            {
                int curSt = IslandStandingTorchSystem.Instance != null ? IslandStandingTorchSystem.Instance.torchInventoryCount : 0;
                if (!CanBarterFit(3, 1, curSt, 3, FirstPersonPlayerController.STACK_TORCH_ITEM))
                {
                    player.ShowBackpackFullWarning(1);
                }
                else if (TrySpendResources(3, 1))
                {
                    IslandStandingTorchSystem.Instance?.AddTorches(3);
                    player.SelectHotbarItemType(FirstPersonPlayerController.HotbarItemType.StandingTorch);
                    player.ShowNotification(Loc.T("<color=#FFA500>+3 ta Qo'riqlash Mash'alasi olindi! [LMB] bilan o'rnating.</color>", "<color=#FFA500>+3 Standing Torches obtained! Place with [LMB].</color>", "<color=#FFA500>+3 Сторожевых факела получено! Ставьте [ЛКМ].</color>"), 3.5f);
                }
            }

            if (DrawCard(new Rect(box.x + pad, startY + (cardH + gap), cardW, cardH), iconFish,
                Loc.T("3x Qovurilgan Baliq", "3x Grilled Fish", "3x Жареная рыба"),
                Loc.T("[V] — to'liq to'yish va shifo", "[V] — restore hunger & health", "[V] — утолить голод и полечиться"),
                Loc.T("3 Yog'och  •  1 Tosh", "3 Wood  •  1 Stone", "3 Дерева  •  1 Камень"),
                player.woodCount >= 3 && player.stoneCount >= 1, lblBuy))
            {
                int curCf = IslandSurvivalVitals.Instance != null ? IslandSurvivalVitals.Instance.cookedFishCount : 0;
                if (!CanBarterFit(3, 1, curCf, 3, FirstPersonPlayerController.STACK_FOOD_HERB))
                {
                    player.ShowBackpackFullWarning(1);
                }
                else if (TrySpendResources(3, 1))
                {
                    if (IslandSurvivalVitals.Instance != null) IslandSurvivalVitals.Instance.cookedFishCount += 3;
                    player.ShowNotification(Loc.T("<color=#7CFC00>+3 ta Qovurilgan Baliq olindi!</color>", "<color=#7CFC00>+3 Grilled Fish obtained!</color>", "<color=#7CFC00>+3 Жареной рыбы получено!</color>"), 2.5f);
                }
            }

            bool hasP0 = (PlayerParachuteSystem.Instance != null && (PlayerParachuteSystem.Instance.hasParachutePacked || PlayerParachuteSystem.Instance.parachuteCount > 0));
            string pDesc0 = hasP0
                ? Loc.T("<color=#7CFC00>Sizda bor — Havo Sharidan [F] bilan sakrang!</color>", "<color=#7CFC00>Ready — jump from Balloon with [F]!</color>", "<color=#7CFC00>Готов — прыгайте с шара на [F]!</color>")
                : Loc.T("Faqat Havo Sharidan [F] bilan sakrash uchun", "For jumping from Hot-Air Balloon [F]", "Для прыжков с воздушного шара [F]");
            string pCost0 = hasP0 ? Loc.T("TAYYOR", "READY", "ГОТОВ") : Loc.T("5 Yog'och  •  3 Tosh", "5 Wood  •  3 Stone", "5 Дерева  •  3 Камня");
            bool pAfford0 = !hasP0 && player.woodCount >= 5 && player.stoneCount >= 3;
            if (DrawCard(new Rect(box.x + pad + cardW + gap, startY + (cardH + gap), cardW, cardH), iconParachute,
                Loc.T("1x Parashyut", "1x Parachute", "1x Парашют"), pDesc0, pCost0, pAfford0, hasP0 ? lblOwned : lblBuy))
            {
                if (!CanBarterFit(5, 3, 0, 1, 1))
                {
                    player.ShowBackpackFullWarning(1);
                }
                else if (TrySpendResources(5, 3))
                {
                    PlayerParachuteSystem.Instance?.AddParachute(1);
                }
            }

            if (DrawCard(new Rect(box.x + pad, startY + (cardH + gap) * 2f, cardW, cardH), iconTorch,
                Loc.T("4x Kichik Devor Mash'alasi", "4x Small Wall Torches", "4x Настенных факела"),
                Loc.T("[LMB] Uy devori/chetiga yopishtirish", "[LMB] Mount on walls & edges", "[ЛКМ] Крепить к стене и краю"),
                Loc.T("2 Yog'och  •  1 Tosh", "2 Wood  •  1 Stone", "2 Дерева  •  1 Камень"),
                player.woodCount >= 2 && player.stoneCount >= 1, lblBuy))
            {
                int curWt = IslandStandingTorchSystem.Instance != null ? IslandStandingTorchSystem.Instance.wallTorchInventoryCount : 0;
                if (!CanBarterFit(2, 1, curWt, 4, FirstPersonPlayerController.STACK_TORCH_ITEM))
                {
                    player.ShowBackpackFullWarning(1);
                }
                else if (TrySpendResources(2, 1))
                {
                    IslandStandingTorchSystem.Instance?.AddWallTorches(4);
                    player.SelectHotbarItemType(FirstPersonPlayerController.HotbarItemType.WallTorch);
                    player.ShowNotification(Loc.T("<color=#FFB833>+4 ta Kichik Devor Mash'alasi olindi! Uy devoriga qarab [LMB] bosing.</color>", "<color=#FFB833>+4 Wall Torches obtained! Aim at a wall and click [LMB].</color>", "<color=#FFB833>+4 Настенных факела получено! Наведите на стену и нажмите [ЛКМ].</color>"), 3.5f);
                }
            }
        }
        // ==========================================
        // 2. BO'LIM: TILLA TANGALAR BILAN SOTIB OLISH
        // ==========================================
        else if (currentShopTab == 1)
        {
            float colGap = 14f;
            if (DrawCard(new Rect(box.x + pad, startY, cardW, cardH), iconSpear,
                Loc.T("5x Jangovar Nayza", "5x Combat Spears", "5x Боевых копий"),
                Loc.T("[RMB] Otish  |  [LMB] Sanchish", "[RMB] Throw  |  [LMB] Thrust", "[ПКМ] Бросок  |  [ЛКМ] Удар"),
                Loc.T("8 Tilla tanga", "8 Gold coins", "8 Золотых"), player.goldCoins >= 8, lblBuy))
            {
                int curSp = IslandWeaponAndCraftSystem.Instance != null ? IslandWeaponAndCraftSystem.Instance.spearCount : 0;
                if (!player.CanFitStackableItem(curSp, 5, FirstPersonPlayerController.STACK_SPEAR))
                {
                    player.ShowBackpackFullWarning(1);
                }
                else if (TrySpendGold(8))
                {
                    if (IslandWeaponAndCraftSystem.Instance != null) IslandWeaponAndCraftSystem.Instance.spearCount += 5;
                    player.SelectHotbarItemType(FirstPersonPlayerController.HotbarItemType.Spear);
                    player.ShowNotification(Loc.T("<color=#7CFC00>+5 ta Jangovar Nayza sotib olindi!</color>", "<color=#7CFC00>+5 Combat Spears purchased!</color>", "<color=#7CFC00>+5 Боевых копий куплено!</color>"), 2.5f);
                }
            }

            if (DrawCard(new Rect(box.x + pad + cardW + colGap, startY, cardW, cardH), iconTorch,
                Loc.T("3x Qo'riqlash Mash'alasi", "3x Standing Torches", "3x Сторожевых факела"),
                Loc.T("[LMB] Orol chetiga o'rnatish (36m)", "[LMB] Place on perimeter (36m radar)", "[ЛКМ] Ставить на землю (радар 36м)"),
                Loc.T("6 Tilla tanga", "6 Gold coins", "6 Золотых"), player.goldCoins >= 6, lblBuy))
            {
                int curSt = IslandStandingTorchSystem.Instance != null ? IslandStandingTorchSystem.Instance.torchInventoryCount : 0;
                if (!player.CanFitStackableItem(curSt, 3, FirstPersonPlayerController.STACK_TORCH_ITEM))
                {
                    player.ShowBackpackFullWarning(1);
                }
                else if (TrySpendGold(6))
                {
                    IslandStandingTorchSystem.Instance?.AddTorches(3);
                    player.SelectHotbarItemType(FirstPersonPlayerController.HotbarItemType.StandingTorch);
                    player.ShowNotification(Loc.T("<color=#FFA500>+3 ta Qo'riqlash Mash'alasi sotib olindi! [LMB] bilan o'rnating.</color>", "<color=#FFA500>+3 Standing Torches purchased! Place with [LMB].</color>", "<color=#FFA500>+3 Сторожевых факела куплено! Ставьте [ЛКМ].</color>"), 3.5f);
                }
            }

            if (DrawCard(new Rect(box.x + pad, startY + (cardH + gap), cardW, cardH), iconFish,
                Loc.T("3x Qovurilgan Baliq", "3x Grilled Fish", "3x Жареная рыба"),
                Loc.T("[V] — ochlikni qondirish", "[V] — restore hunger", "[V] — утолить голод"),
                Loc.T("5 Tilla tanga", "5 Gold coins", "5 Золотых"), player.goldCoins >= 5, lblBuy))
            {
                int curCf = IslandSurvivalVitals.Instance != null ? IslandSurvivalVitals.Instance.cookedFishCount : 0;
                if (!player.CanFitStackableItem(curCf, 3, FirstPersonPlayerController.STACK_FOOD_HERB))
                {
                    player.ShowBackpackFullWarning(1);
                }
                else if (TrySpendGold(5))
                {
                    if (IslandSurvivalVitals.Instance != null) IslandSurvivalVitals.Instance.cookedFishCount += 3;
                    player.ShowNotification(Loc.T("<color=#7CFC00>+3 ta Qovurilgan Baliq olindi!</color>", "<color=#7CFC00>+3 Grilled Fish purchased!</color>", "<color=#7CFC00>+3 Жареной рыбы куплено!</color>"), 2.5f);
                }
            }

            IslandHotAirBalloon hab = IslandHotAirBalloon.Instance;
            int blv = hab != null ? Mathf.Clamp(hab.balloonSpeedLevel, 1, 4) : 1;
            int bGoldCost = hab != null ? hab.GetNextSpeedUpgradeCost() : 15;
            bool isHabMax = (blv >= 4 || bGoldCost <= 0);
            float bCurSpd = hab != null ? hab.GetSpeedForLevel(blv) : 19f;
            float bNextSpd = hab != null ? hab.GetSpeedForLevel(Mathf.Min(4, blv + 1)) : 30f;

            string habTitle = isHabMax
                ? Loc.T("🎈 Havo Shari (MAKSIMAL Lv.4)", "🎈 Hot-Air Balloon (MAX Lv.4)", "🎈 Воздушный шар (МАКС Lv.4)")
                : Loc.T($"🎈 Havo Shari Tezligi (Lv.{blv} → {blv + 1})", $"🎈 Balloon Speed (Lv.{blv} → {blv + 1})", $"🎈 Скорость шара (Lv.{blv} → {blv + 1})");
            string habDesc = isHabMax
                ? $"<color=#7CFC00>{Loc.T("Tezlik:", "Speed:", "Скорость:")} {bCurSpd:F0} m/s + [Shift] Turbo</color>"
                : $"{Loc.T("Tezlik:", "Speed:", "Скорость:")} {bCurSpd:F0} → <color=#FFD700>{bNextSpd:F0} m/s</color>" + (blv + 1 >= 3 ? " (+Turbo)" : "");
            string habCostStr = isHabMax ? Loc.T("MAKSIMAL", "MAXED", "МАКС") : Loc.T($"{bGoldCost} Tilla tanga", $"{bGoldCost} Gold coins", $"{bGoldCost} Золотых");
            bool habAfford = !isHabMax && player.goldCoins >= bGoldCost;
            if (DrawCard(new Rect(box.x + pad + cardW + colGap, startY + (cardH + gap), cardW, cardH), iconParachute ?? iconCoin, habTitle, habDesc, habCostStr, habAfford, isHabMax ? lblMax : lblUpgrade))
            {
                if (TrySpendGold(bGoldCost))
                {
                    hab?.UpgradeBalloonSpeed();
                }
            }

            IslandWaterBucketSystem wb = IslandWaterBucketSystem.Instance;
            int bLv = wb != null ? Mathf.Clamp(wb.bucketCapacityLevel, 1, 3) : 1;
            int bCost = wb != null ? wb.GetNextCapacityUpgradeCost() : 12;
            bool isBMax = (bLv >= 3 || bCost <= 0);
            int curCap = wb != null ? wb.GetCapacityForLevel(bLv) : 3;
            int nextCap = wb != null ? wb.GetCapacityForLevel(Mathf.Min(3, bLv + 1)) : 6;

            string bTitle = isBMax
                ? Loc.T("🪣 Suv Chelagi (MAKSIMAL Lv.3)", "🪣 Water Bucket (MAX Lv.3)", "🪣 Ведро воды (МАКС Lv.3)")
                : Loc.T($"🪣 Chelak Sig'imi (Lv.{bLv} → {bLv + 1})", $"🪣 Bucket Capacity (Lv.{bLv} → {bLv + 1})", $"🪣 Объём ведра (Lv.{bLv} → {bLv + 1})");
            string bDesc = isBMax
                ? Loc.T($"<color=#55DDFF>Sig'im: {curCap} ta daraxtga suv quyadi</color>", $"<color=#55DDFF>Holds water for {curCap} trees</color>", $"<color=#55DDFF>Хватает на полив {curCap} деревьев</color>")
                : Loc.T($"Sig'im: {curCap} → <color=#55DDFF>{nextCap} ta daraxtga</color> suv quyish", $"Capacity: {curCap} → <color=#55DDFF>{nextCap} trees</color> per fill", $"Полив: {curCap} → <color=#55DDFF>{nextCap} деревьев</color> за раз");
            string bCostStr = isBMax ? Loc.T("MAKSIMAL", "MAXED", "МАКС") : Loc.T($"{bCost} Tilla tanga", $"{bCost} Gold coins", $"{bCost} Золотых");
            bool bAfford = !isBMax && player.goldCoins >= bCost;
            if (DrawCard(new Rect(box.x + pad, startY + (cardH + gap) * 2f, cardW, cardH), iconBucket ?? iconCoin, bTitle, bDesc, bCostStr, bAfford, isBMax ? lblMax : lblUpgrade))
            {
                if (TrySpendGold(bCost))
                {
                    wb?.UpgradeBucketCapacity();
                }
            }

            if (DrawCard(new Rect(box.x + pad + cardW + colGap, startY + (cardH + gap) * 2f, cardW, cardH), iconTorch,
                Loc.T("4x Kichik Devor Mash'alasi", "4x Small Wall Torches", "4x Настенных факела"),
                Loc.T("[LMB] Uy devori/chetiga yopishtirish", "[LMB] Mount on walls & edges", "[ЛКМ] Крепить к стене и краю"),
                Loc.T("4 Tilla tanga", "4 Gold coins", "4 Золотых"), player.goldCoins >= 4, lblBuy))
            {
                int curWt = IslandStandingTorchSystem.Instance != null ? IslandStandingTorchSystem.Instance.wallTorchInventoryCount : 0;
                if (!player.CanFitStackableItem(curWt, 4, FirstPersonPlayerController.STACK_TORCH_ITEM))
                {
                    player.ShowBackpackFullWarning(1);
                }
                else if (TrySpendGold(4))
                {
                    IslandStandingTorchSystem.Instance?.AddWallTorches(4);
                    player.SelectHotbarItemType(FirstPersonPlayerController.HotbarItemType.WallTorch);
                    player.ShowNotification(Loc.T("<color=#FFB833>+4 ta Kichik Devor Mash'alasi sotib olindi! Uy devoriga [LMB] bilan yopishtiring.</color>", "<color=#FFB833>+4 Wall Torches purchased! Aim at a wall and click [LMB].</color>", "<color=#FFB833>+4 Настенных факела куплено! Наведите на стену и нажмите [ЛКМ].</color>"), 3.5f);
                }
            }

            int bagLv = Mathf.Clamp(player.backpackLevel, 1, 4);
            int bagCost = player.GetNextBackpackUpgradeCost();
            bool isBagMax = (bagLv >= 4 || bagCost <= 0);
            int curBagCap = player.GetBackpackCapacityForLevel(bagLv);
            int nextBagCap = player.GetBackpackCapacityForLevel(Mathf.Min(4, bagLv + 1));

            string bagTitle = isBagMax
                ? Loc.T("🎒 Sumka Katakchalari (MAKSIMAL Lv.4)", "🎒 Backpack Cells (MAX Lv.4)", "🎒 Ячейки рюкзака (МАКС Lv.4)")
                : Loc.T($"🎒 Sumka Katakchalarini Ochish (Lv.{bagLv} → {bagLv + 1})", $"🎒 Unlock Backpack Cells (Lv.{bagLv} → {bagLv + 1})", $"🎒 Открыть ячейки рюкзака (Lv.{bagLv} → {bagLv + 1})");
            string bagDesc = isBagMax
                ? Loc.T($"<color=#7CFC00>Katakchalar: {curBagCap}/{curBagCap} ochiq (Band: {bagUsedHdr})</color>", $"<color=#7CFC00>Cells: {curBagCap}/{curBagCap} unlocked (Used: {bagUsedHdr})</color>", $"<color=#7CFC00>Ячеек: {curBagCap}/{curBagCap} открыто (Занято: {bagUsedHdr})</color>")
                : Loc.T($"Katakchalar: {curBagCap} → <color=#7CFC00>{nextBagCap} ta katakcha</color> (+4 ta ochiladi)", $"Cells: {curBagCap} → <color=#7CFC00>{nextBagCap} cells</color> (+4 unlocked)", $"Ячейки: {curBagCap} → <color=#7CFC00>{nextBagCap} ячеек</color> (+4 новых)");
            string bagCostStr = isBagMax ? Loc.T("MAKSIMAL", "MAXED", "МАКС") : Loc.T($"{bagCost} Tilla tanga", $"{bagCost} Gold coins", $"{bagCost} Золотых");
            bool bagAfford = !isBagMax && player.goldCoins >= bagCost;
            if (DrawCard(new Rect(box.x + pad, startY + (cardH + gap) * 3f, w - pad * 2f, cardH), iconBackpack ?? iconCoin, bagTitle, bagDesc, bagCostStr, bagAfford, isBagMax ? lblMax : lblUpgrade))
            {
                if (TrySpendGold(bagCost))
                {
                    player.UpgradeBackpackCapacity();
                }
            }
        }
        // ==========================================
        // 3. BO'LIM: RESURSLARNI SOTISH (PUL ISHLASH)
        // ==========================================
        else if (currentShopTab == 2)
        {
            string sellSub = Loc.T("Oqsoqolga sotish", "Sell to Hermit", "Продать Старейшине");
            string gives5 = Loc.T("Beradi: <color=#8ED882>+5 Tilla Tanga</color>", "Pays: <color=#8ED882>+5 Gold</color>", "Даёт: <color=#8ED882>+5 Золота</color>");
            string gives6 = Loc.T("Beradi: <color=#8ED882>+6 Tilla Tanga</color>", "Pays: <color=#8ED882>+6 Gold</color>", "Даёт: <color=#8ED882>+6 Золота</color>");
            string notEnoughLbl = Loc.T("Yetarli emas", "Not enough", "Недостаточно");

            if (player.woodCount >= 5 && DrawCard(new Rect(box.x + pad, startY, cardW, cardH), iconWood ?? iconCoin,
                Loc.T("5x Yog'och Sotish", "Sell 5x Wood", "Продать 5x Дерева"), sellSub, gives5, true, lblSell))
            {
                player.woodCount -= 5;
                player.goldCoins += 5;
                PlaySuccessSound();
                player.ApplyActiveHotbarSlot();
                player.ShowNotification(Loc.T("<color=#7CFC00>5 ta Yog'och sotildi! (+5 Tilla tanga olindi)</color>", "<color=#7CFC00>Sold 5 Wood! (+5 Gold)</color>", "<color=#7CFC00>Продано 5 Дерева! (+5 Золота)</color>"), 2.5f);
            }
            else if (player.woodCount < 5)
            {
                DrawCard(new Rect(box.x + pad, startY, cardW, cardH), iconWood ?? iconCoin,
                    Loc.T("5x Yog'och Sotish", "Sell 5x Wood", "Продать 5x Дерева"), sellSub, $"{notEnoughLbl} ({player.woodCount}/5)", false, lblSell);
            }

            if (player.stoneCount >= 5 && DrawCard(new Rect(box.x + pad + cardW + gap, startY, cardW, cardH), iconStone ?? iconCoin,
                Loc.T("5x Tosh Sotish", "Sell 5x Stone", "Продать 5x Камня"), sellSub, gives5, true, lblSell))
            {
                player.stoneCount -= 5;
                player.goldCoins += 5;
                PlaySuccessSound();
                player.ApplyActiveHotbarSlot();
                player.ShowNotification(Loc.T("<color=#7CFC00>5 ta Tosh sotildi! (+5 Tilla tanga olindi)</color>", "<color=#7CFC00>Sold 5 Stone! (+5 Gold)</color>", "<color=#7CFC00>Продано 5 Камня! (+5 Золота)</color>"), 2.5f);
            }
            else if (player.stoneCount < 5)
            {
                DrawCard(new Rect(box.x + pad + cardW + gap, startY, cardW, cardH), iconStone ?? iconCoin,
                    Loc.T("5x Tosh Sotish", "Sell 5x Stone", "Продать 5x Камня"), sellSub, $"{notEnoughLbl} ({player.stoneCount}/5)", false, lblSell);
            }

            int fish = (IslandSurvivalVitals.Instance != null) ? IslandSurvivalVitals.Instance.cookedFishCount : player.fishCount;
            string fishSub = Loc.T("Tutilgan baliqni sotish", "Sell caught fish", "Продать рыбу");
            if (fish >= 2 && DrawCard(new Rect(box.x + pad, startY + (cardH + gap), cardW, cardH), iconFish,
                Loc.T("2x Baliq Sotish", "Sell 2x Fish", "Продать 2x Рыбы"), fishSub, gives6, true, lblSell))
            {
                if (IslandSurvivalVitals.Instance != null) IslandSurvivalVitals.Instance.cookedFishCount -= 2;
                else player.fishCount -= 2;
                player.goldCoins += 6;
                PlaySuccessSound();
                player.ApplyActiveHotbarSlot();
                player.ShowNotification(Loc.T("<color=#7CFC00>2 ta Baliq sotildi! (+6 Tilla tanga olindi)</color>", "<color=#7CFC00>Sold 2 Fish! (+6 Gold)</color>", "<color=#7CFC00>Продано 2 Рыбы! (+6 Золота)</color>"), 2.5f);
            }
            else if (fish < 2)
            {
                DrawCard(new Rect(box.x + pad, startY + (cardH + gap), cardW, cardH), iconFish,
                    Loc.T("2x Baliq Sotish", "Sell 2x Fish", "Продать 2x Рыбы"), fishSub, $"{notEnoughLbl} ({fish}/2)", false, lblSell);
            }

            int spears = (IslandWeaponAndCraftSystem.Instance != null) ? IslandWeaponAndCraftSystem.Instance.spearCount : 0;
            string spSub = Loc.T("Ortiqcha nayzalarni sotish", "Sell spare spears", "Продать лишние копья");
            if (spears >= 2 && DrawCard(new Rect(box.x + pad + cardW + gap, startY + (cardH + gap), cardW, cardH), iconSpear,
                Loc.T("2x Nayza Sotish", "Sell 2x Spears", "Продать 2x Копья"), spSub, gives6, true, lblSell))
            {
                if (IslandWeaponAndCraftSystem.Instance != null) IslandWeaponAndCraftSystem.Instance.spearCount -= 2;
                player.goldCoins += 6;
                PlaySuccessSound();
                player.ApplyActiveHotbarSlot();
                player.ShowNotification(Loc.T("<color=#7CFC00>2 ta Nayza sotildi! (+6 Tilla tanga olindi)</color>", "<color=#7CFC00>Sold 2 Spears! (+6 Gold)</color>", "<color=#7CFC00>Продано 2 Копья! (+6 Золота)</color>"), 2.5f);
            }
            else if (spears < 2)
            {
                DrawCard(new Rect(box.x + pad + cardW + gap, startY + (cardH + gap), cardW, cardH), iconSpear,
                    Loc.T("2x Nayza Sotish", "Sell 2x Spears", "Продать 2x Копья"), spSub, $"{notEnoughLbl} ({spears}/2)", false, lblSell);
            }
        }

        // Pastki YOPISH tugmasi:
        float bottomY = box.y + h - 54f;
        if (GUI.Button(new Rect(box.x + (w - 230f) * 0.5f, bottomY, 230f, 40f),
            Loc.T("YOPISH  [B / ESC]", "CLOSE  [B / ESC]", "ЗАКРЫТЬ  [B / ESC]"), closeBtnStyle))
        {
            SetShopOpen(false);
        }
    }
}
