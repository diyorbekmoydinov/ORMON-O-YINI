using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Telefon uchun haqiqiy Multi-Touch boshqaruv tizimi:
/// - Chap bosh barmoq: suzuvchi Virtual Joystik (oxirigacha tortsangiz yuguradi)
/// - O'ng bosh barmoq: ekranni silab qarash + bir vaqtda Zarba, Olish, Sakrash, O'tirish tugmalarini bosish
/// - Barcha ekran o'lchamlariga (SafeArea bilan) moslashadi; kompyuterda [F8] bilan sinash mumkin.
/// </summary>
public class IslandMobileControls : MonoBehaviour
{
    private class TouchBtn
    {
        public string label;
        public Rect rect;
        public Color color;
        public bool isCircle;
        public int activePointerId = -1;
        public bool isHeld;
        public Action onTap;
    }

    public static IslandMobileControls Instance { get; private set; }
    public static bool IsMobileUIActive => Instance != null && Instance.mobileModeEnabled;

    public static Vector2 MoveInput { get; private set; }
    public static bool IsSprinting { get; private set; }
    public static bool IsJumpHeld { get; private set; }
    public static bool IsCrouchHeld { get; private set; }

    public bool mobileModeEnabled;

    private Vector2 lookDeltaAccum;
    private bool jumpQueued;
    private bool crouchQueued;
    private bool primaryQueued;
    private bool spearQueued;
    private bool interactQueued;
    private bool dropQueued;
    private bool buildPlaceQueued;
    private bool buildRotateQueued;
    private bool buildDemolishQueued;
    private int buildCycleDelta;

    private int joystickPointerId = -1;
    private int lookPointerId = -1;
    private Vector2 joystickOriginGui;
    private Vector2 joystickCurrentGui;
    private Vector2 lastLookGuiPos;

    private readonly List<TouchBtn> buttons = new List<TouchBtn>(18);
    private readonly List<Rect> externalRects = new List<Rect>(8);
    private readonly List<Vector2> frameTapPositions = new List<Vector2>(8);
    private TouchBtn clockToggleBtn;
    private TouchBtn healQuickBtn;
    private float clockRefreshTimer;
    private int lastShownHerbs = -1;
    private bool prevBuildModeLayout;
    private int prevScreenW;
    private int prevScreenH;

    private Texture2D solidTex;
    private Texture2D circleTex;
    private GUIStyle labelStyle;
    private GUIStyle smallLabelStyle;
    private GUIStyle hintStyle;

    private static readonly string[] PcHintTokens =
    {
        "[LMB / H] ", "[LMB / H]", "[LMB] ", "[LMB]", "[RMB] ", "[RMB]",
        "[Chap Klik] ", "[Chap Klik]", "[O'ng Klik] ", "[O'ng Klik]",
        "[G/O'ng] ", "[G/O'ng]", "[Tab / I / B] ", "[Tab] ", "[F1] ", "[F8] ", "[F9] ",
        "[Esc] ", "[ESC] ", "[Space] ",
        "[E] ", "[E]", "[M] ", "[M]", "[Z] ", "[Z]", "[H] ", "[H]", "[F] ", "[F]",
        "[G] ", "[G]", "[K] ", "[K]", "[B] ", "[B]", "[R] ", "[R]", "[T] ", "[T]",
        "[Q] ", "[Q]", "[V] ", "[V]", "[X] ", "[X]",
        "[1] ", "[2] ", "[3] ", "[4] ", "[5] ", "[6] ", "[7] ", "[8] ", "[9] "
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        MoveInput = Vector2.zero;
        IsSprinting = false;
        IsJumpHeld = false;
        IsCrouchHeld = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandMobileControls");
        obj.AddComponent<IslandMobileControls>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        // Kompyuterda har doim toza PC boshqaruvi bilan boshlanadi ([F8] faqat vaqtinchalik sinov uchun):
        if (!Application.isMobilePlatform && PlayerPrefs.HasKey("Island_MobilePreviewUI"))
        {
            PlayerPrefs.DeleteKey("Island_MobilePreviewUI");
        }
        mobileModeEnabled = Application.isMobilePlatform;
    }

    void Start()
    {
        solidTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        solidTex.SetPixel(0, 0, Color.white);
        solidTex.Apply();
        circleTex = CreateCircleTexture(72);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (solidTex != null) Destroy(solidTex);
        if (circleTex != null) Destroy(circleTex);
    }

    public void ToggleMobileMode() => SetMobileMode(!mobileModeEnabled);

    public void SetMobileMode(bool enabled)
    {
        mobileModeEnabled = enabled;
        ResetTouchStates();
    }

    public static void RegisterExternalTouchRect(Rect guiRect)
    {
        if (Instance == null || !Instance.mobileModeEnabled) return;
        if (Instance.externalRects.Count < 16) Instance.externalRects.Add(guiRect);
    }

    public static bool WasRectTapped(Rect guiRect)
    {
        if (Instance == null || !Instance.mobileModeEnabled) return false;
        for (int i = Instance.frameTapPositions.Count - 1; i >= 0; i--)
        {
            if (guiRect.Contains(Instance.frameTapPositions[i]))
            {
                Instance.frameTapPositions.RemoveAt(i);
                return true;
            }
        }
        return false;
    }

    public static string CleanMobileText(string text)
    {
        if (!IsMobileUIActive || string.IsNullOrEmpty(text) || text.IndexOf('[') < 0) return text;
        string cleaned = text
            .Replace("[E] bilan", "OLISH bilan")
            .Replace("[C] bilan", "O'TIR bilan")
            .Replace("[F] bilan", "SAKRA bilan")
            .Replace("[Q] bilan", "Shifo bilan")
            .Replace("[T]", "OLOV");
        for (int i = 0; i < PcHintTokens.Length; i++)
        {
            if (cleaned.IndexOf(PcHintTokens[i], StringComparison.Ordinal) >= 0)
            {
                cleaned = cleaned.Replace(PcHintTokens[i], string.Empty);
            }
        }
        return cleaned;
    }

    public static Vector2 ConsumeLookDelta()
    {
        if (Instance == null) return Vector2.zero;
        Vector2 d = Instance.lookDeltaAccum;
        Instance.lookDeltaAccum = Vector2.zero;
        return d;
    }

    public static bool ConsumeJump() => Instance != null && ConsumeFlag(ref Instance.jumpQueued);
    public static bool ConsumeCrouchToggle() => Instance != null && ConsumeFlag(ref Instance.crouchQueued);
    public static bool ConsumePrimaryAction() => Instance != null && ConsumeFlag(ref Instance.primaryQueued);
    public static bool ConsumePrimarySpear() => Instance != null && ConsumeFlag(ref Instance.spearQueued);
    public static bool ConsumeInteract() => Instance != null && ConsumeFlag(ref Instance.interactQueued);
    public static bool ConsumeDrop() => Instance != null && ConsumeFlag(ref Instance.dropQueued);
    public static bool ConsumeBuildPlace() => Instance != null && ConsumeFlag(ref Instance.buildPlaceQueued);
    public static bool ConsumeBuildRotate() => Instance != null && ConsumeFlag(ref Instance.buildRotateQueued);
    public static bool ConsumeBuildDemolish() => Instance != null && ConsumeFlag(ref Instance.buildDemolishQueued);

    public static int ConsumeBuildCycleDelta()
    {
        if (Instance == null) return 0;
        int d = Instance.buildCycleDelta;
        Instance.buildCycleDelta = 0;
        return d;
    }

    private static bool ConsumeFlag(ref bool flag)
    {
        if (!flag) return false;
        flag = false;
        return true;
    }

    private void ResetTouchStates()
    {
        MoveInput = Vector2.zero;
        IsSprinting = false;
        IsJumpHeld = false;
        IsCrouchHeld = false;
        lookDeltaAccum = Vector2.zero;
        joystickPointerId = -1;
        lookPointerId = -1;
        frameTapPositions.Clear();
        for (int i = 0; i < buttons.Count; i++)
        {
            buttons[i].activePointerId = -1;
            buttons[i].isHeld = false;
        }
    }

    void Update()
    {
        bool f8Pressed = false;
#if ENABLE_INPUT_SYSTEM
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && kb.f8Key.wasPressedThisFrame) f8Pressed = true;
#endif
        if (Input.GetKeyDown(KeyCode.F8)) f8Pressed = true;
        if (f8Pressed) ToggleMobileMode();

        frameTapPositions.Clear();

        if (!mobileModeEnabled || IsOverlayBlockingHUD())
        {
            ResetTouchStates();
            return;
        }

        EnsureLayoutCurrent();
        UpdateDynamicButtonVisuals();
        UpdatePointers();

        IsJumpHeld = IsButtonHeld("⬆\nSAKRA");
        IsCrouchHeld = IsButtonHeld("⬇\nO'TIR");
    }

    void LateUpdate()
    {
        externalRects.Clear();
    }

    private static bool IsOverlayBlockingHUD()
    {
        return IslandDemoMenuManager.IsMenuOpen ||
               IslandMultiplayerUI.IsOpen ||
               IslandWorldMap.IsMapOpen ||
               IslandBackpackUI.IsBackpackOpen ||
               IslandWeaponAndCraftSystem.IsCraftMenuOpen;
    }

    private float GetUiScale()
    {
        return Mathf.Clamp(Screen.height / 540f, 0.90f, 2.20f);
    }

    private void EnsureLayoutCurrent()
    {
        bool isBuild = IslandBaseBuildingSystem.IsBuildMode;
        if (buttons.Count > 0 && isBuild == prevBuildModeLayout && Screen.width == prevScreenW && Screen.height == prevScreenH)
        {
            return;
        }

        prevBuildModeLayout = isBuild;
        prevScreenW = Screen.width;
        prevScreenH = Screen.height;
        buttons.Clear();
        clockToggleBtn = null;
        healQuickBtn = null;
        clockRefreshTimer = 0f;
        lastShownHerbs = -1;

        float u = GetUiScale();
        Rect safe = Screen.safeArea;
        float safeTop = (Screen.height - safe.yMax) + 10f * u;
        float safeRight = (Screen.width - safe.xMax) + 16f * u;
        float safeBottom = safe.y + 16f * u;

        float rightEdge = Screen.width - safeRight;
        float bottomEdge = Screen.height - safeBottom;

        // 0. Yuqori chapda jonli Soat + 1-bosishda Qorong'u Tun (Zombilar!) / Kunduz tugmasi:
        float vitalsBottomY = (Screen.height - safe.yMax) + 12f + 98f + 6f;
        clockToggleBtn = new TouchBtn
        {
            rect = new Rect(safe.x + 14f, vitalsBottomY, 250f, 34f),
            label = "☀️ 13:30  |  🌙 Tun",
            color = new Color(0.10f, 0.16f, 0.28f, 0.86f),
            isCircle = false,
            onTap = () => DayNightAtmosphereController.Instance?.ToggleDayNight()
        };
        buttons.Add(clockToggleBtn);

        // 1. Yuqori o'ng tezkor tugmalar (Sumka, Yasash, Xarita, Online, Mic, Pauza):
        float topW = 64f * u;
        float topH = 34f * u;
        float topGap = 6f * u;
        AddTopButton(rightEdge - (topW + topGap) * 5f - topW, safeTop, topW, topH, "🎒\nSumka", new Color(0.10f, 0.14f, 0.20f, 0.80f),
            () => IslandBackpackUI.Instance?.ToggleBackpack());
        AddTopButton(rightEdge - (topW + topGap) * 4f - topW, safeTop, topW, topH, "🛠\nYasash", new Color(0.12f, 0.16f, 0.22f, 0.80f),
            () => IslandWeaponAndCraftSystem.Instance?.SetCraftOpen(!IslandWeaponAndCraftSystem.IsCraftMenuOpen));
        AddTopButton(rightEdge - (topW + topGap) * 3f - topW, safeTop, topW, topH, "🗺\nXarita", new Color(0.10f, 0.16f, 0.24f, 0.80f),
            () => IslandWorldMap.Instance?.SetMapOpen(!IslandWorldMap.IsMapOpen));
        AddTopButton(rightEdge - (topW + topGap) * 2f - topW, safeTop, topW, topH, "🌐\nOnline", new Color(0.10f, 0.20f, 0.28f, 0.82f),
            () => IslandMultiplayerUI.Instance?.ToggleOpen());
        AddTopButton(rightEdge - (topW + topGap) * 1f - topW, safeTop, topW, topH, "🎤\nMic", new Color(0.12f, 0.26f, 0.30f, 0.82f),
            () => IslandVoiceChat.Instance?.ToggleMute());
        AddTopButton(rightEdge - topW * 0.72f, safeTop, topW * 0.72f, topH, "⏸", new Color(0.14f, 0.14f, 0.18f, 0.80f),
            () => IslandDemoMenuManager.Instance?.SetMenuState(IslandDemoMenuManager.MenuState.Paused));

        // 2. Pastki o'ng asosiy harakat yoy tugmalari:
        if (isBuild)
        {
            float big = 76f * u;
            float med = 58f * u;
            AddCircleButton(rightEdge - big, bottomEdge - big - 16f * u, big, "✅\nQURISH", new Color(0.14f, 0.48f, 0.20f, 0.88f),
                () => buildPlaceQueued = true);
            AddCircleButton(rightEdge - big - med - 14f * u, bottomEdge - med - 12f * u, med, "↻\nBURISH", new Color(0.14f, 0.28f, 0.40f, 0.84f),
                () => buildRotateQueued = true);
            AddCircleButton(rightEdge - med - 6f * u, bottomEdge - big - med - 30f * u, med, "🗑\nBUZISH", new Color(0.48f, 0.15f, 0.15f, 0.84f),
                () => buildDemolishQueued = true);
            AddRectButton(rightEdge - big - med - 14f * u, bottomEdge - med * 2f - 28f * u, med, 36f * u, "◀ Detal", new Color(0.15f, 0.20f, 0.26f, 0.84f),
                () => buildCycleDelta--);
            AddRectButton(rightEdge - med - 6f * u, bottomEdge - big - med - 80f * u, med, 36f * u, "Detal ▶", new Color(0.15f, 0.20f, 0.26f, 0.84f),
                () => buildCycleDelta++);
            AddRectButton(rightEdge - 88f * u, safeTop + topH + 12f * u, 88f * u, 34f * u, "❌ Chiqish", new Color(0.46f, 0.14f, 0.14f, 0.88f),
                () => IslandBaseBuildingSystem.Instance?.SetBuildMode(false));
        }
        else
        {
            float big = 76f * u;
            float med = 56f * u;
            float smallW = 54f * u;
            float smallH = 34f * u;

            AddCircleButton(rightEdge - big, bottomEdge - big - 22f * u, big, "🪓\nZARBA", new Color(0.50f, 0.18f, 0.12f, 0.85f),
                () => { primaryQueued = true; spearQueued = true; });
            AddCircleButton(rightEdge - big - med - 16f * u, bottomEdge - med - 10f * u, med, "✋\nOLISH", new Color(0.12f, 0.30f, 0.38f, 0.84f),
                () => interactQueued = true);
            AddCircleButton(rightEdge - med - 4f * u, bottomEdge - big - med - 36f * u, med, "⬆\nSAKRA", new Color(0.16f, 0.26f, 0.34f, 0.82f),
                () => jumpQueued = true);
            AddCircleButton(rightEdge - big - med - 16f * u, bottomEdge - med * 2f - 26f * u, med * 0.92f, "⬇\nO'TIR", new Color(0.16f, 0.22f, 0.28f, 0.82f),
                () => crouchQueued = true);

            float rowY = bottomEdge - big - med - smallH - 52f * u;
            AddRectButton(rightEdge - smallW, rowY, smallW, smallH, "🔨 Qur", new Color(0.16f, 0.28f, 0.18f, 0.84f),
                () => IslandBaseBuildingSystem.Instance?.SetBuildMode(true));
            AddRectButton(rightEdge - smallW * 2f - 8f * u, rowY, smallW, smallH, "🔥 Olov", new Color(0.38f, 0.20f, 0.08f, 0.84f),
                () => FirstPersonPlayerController.Instance?.ToggleTorch());
            AddRectButton(rightEdge - smallW * 3f - 16f * u, rowY, smallW, smallH, "🗑 Ot", new Color(0.28f, 0.16f, 0.16f, 0.84f),
                () => dropQueued = true);
            healQuickBtn = new TouchBtn
            {
                rect = new Rect(rightEdge - smallW * 4f - 24f * u, rowY, smallW, smallH),
                label = "🌿 Shifo",
                color = new Color(0.14f, 0.34f, 0.18f, 0.82f),
                isCircle = false,
                onTap = () => IslandSurvivalDirector.Instance?.UseHealingHerb()
            };
            buttons.Add(healQuickBtn);
        }
    }

    private void AddTopButton(float x, float y, float w, float h, string label, Color col, Action onTap)
    {
        buttons.Add(new TouchBtn { rect = new Rect(x, y, w, h), label = label, color = col, isCircle = false, onTap = onTap });
    }

    private void AddRectButton(float x, float y, float w, float h, string label, Color col, Action onTap)
    {
        buttons.Add(new TouchBtn { rect = new Rect(x, y, w, h), label = label, color = col, isCircle = false, onTap = onTap });
    }

    private void AddCircleButton(float x, float y, float size, string label, Color col, Action onTap)
    {
        buttons.Add(new TouchBtn { rect = new Rect(x, y, size, size), label = label, color = col, isCircle = true, onTap = onTap });
    }

    private void UpdateDynamicButtonVisuals()
    {
        bool netOn = IslandMultiplayerManager.Instance != null && IslandMultiplayerManager.Instance.IsConnectedOrHost;
        bool micMuted = IslandVoiceChat.Instance == null || IslandVoiceChat.Instance.IsMuted;
        bool micTalking = IslandVoiceChat.Instance != null && IslandVoiceChat.Instance.IsTransmitting;
        bool canInteract = FirstPersonPlayerController.Instance != null && FirstPersonPlayerController.Instance.HasActiveInteraction;

        if (clockToggleBtn != null)
        {
            clockRefreshTimer -= Time.unscaledDeltaTime;
            if (clockRefreshTimer <= 0f)
            {
                clockRefreshTimer = 0.5f;
                var dn = DayNightAtmosphereController.Instance;
                if (dn != null)
                {
                    int hr = Mathf.FloorToInt(dn.timeOfDay);
                    int mn = Mathf.FloorToInt((dn.timeOfDay - hr) * 60f);
                    bool night = dn.IsNight;
                    clockToggleBtn.label = night
                        ? $"🌙 {hr:00}:{mn:00}  |  ☀️ Kun"
                        : $"☀️ {hr:00}:{mn:00}  |  🌙 Tun";
                    clockToggleBtn.color = night
                        ? new Color(0.10f, 0.12f, 0.32f, 0.90f)
                        : new Color(0.18f, 0.22f, 0.14f, 0.84f);
                }
            }
        }

        if (healQuickBtn != null && FirstPersonPlayerController.Instance != null)
        {
            int herbs = FirstPersonPlayerController.Instance.healingHerbs;
            if (herbs != lastShownHerbs)
            {
                lastShownHerbs = herbs;
                healQuickBtn.label = herbs > 0 ? $"🌿 {herbs}" : "🌿 Shifo";
                healQuickBtn.color = herbs > 0
                    ? new Color(0.14f, 0.44f, 0.20f, 0.88f)
                    : new Color(0.16f, 0.18f, 0.20f, 0.65f);
            }
        }

        for (int i = 0; i < buttons.Count; i++)
        {
            TouchBtn b = buttons[i];
            if (b.label.Contains("Online"))
            {
                b.color = netOn ? new Color(0.10f, 0.42f, 0.22f, 0.88f) : new Color(0.10f, 0.20f, 0.28f, 0.82f);
            }
            else if (b.label.Contains("Mic"))
            {
                b.label = micMuted ? "🔇\nMic" : "🎤\nMic";
                b.color = micMuted ? new Color(0.42f, 0.14f, 0.14f, 0.84f)
                                   : (micTalking ? new Color(0.14f, 0.56f, 0.26f, 0.94f) : new Color(0.12f, 0.26f, 0.30f, 0.82f));
            }
            else if (b.label.Contains("OLISH"))
            {
                b.color = canInteract ? new Color(0.18f, 0.55f, 0.32f, 0.94f) : new Color(0.12f, 0.30f, 0.38f, 0.80f);
            }
        }
    }

    private bool IsButtonHeld(string labelKey)
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            if (buttons[i].label == labelKey) return buttons[i].isHeld;
        }
        return false;
    }

    private void UpdatePointers()
    {
        float u = GetUiScale();
        float joyZoneMaxX = Screen.width * 0.42f;
        float joyZoneMinY = Screen.height * 0.36f;
        float joyRadius = 68f * u;

        if (Input.touchCount > 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                UnityEngine.Touch t = Input.GetTouch(i);
                Vector2 guiPos = new Vector2(t.position.x, Screen.height - t.position.y);
                ProcessPointer(t.fingerId, t.phase, guiPos, joyZoneMaxX, joyZoneMinY, joyRadius);
            }
        }
        else if (!Application.isMobilePlatform)
        {
            Vector2 guiPos = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            if (Input.GetMouseButtonDown(0))
                ProcessPointer(-99, UnityEngine.TouchPhase.Began, guiPos, joyZoneMaxX, joyZoneMinY, joyRadius);
            else if (Input.GetMouseButton(0))
                ProcessPointer(-99, UnityEngine.TouchPhase.Moved, guiPos, joyZoneMaxX, joyZoneMinY, joyRadius);
            else if (Input.GetMouseButtonUp(0))
                ProcessPointer(-99, UnityEngine.TouchPhase.Ended, guiPos, joyZoneMaxX, joyZoneMinY, joyRadius);
        }
    }

    private void ProcessPointer(int id, UnityEngine.TouchPhase phase, Vector2 guiPos, float joyZoneMaxX, float joyZoneMinY, float joyRadius)
    {
        if (phase == UnityEngine.TouchPhase.Began)
        {
            if (frameTapPositions.Count < 8) frameTapPositions.Add(guiPos);

            for (int i = 0; i < buttons.Count; i++)
            {
                if (buttons[i].rect.Contains(guiPos))
                {
                    buttons[i].activePointerId = id;
                    buttons[i].isHeld = true;
                    buttons[i].onTap?.Invoke();
                    return;
                }
            }

            for (int i = 0; i < externalRects.Count; i++)
            {
                if (externalRects[i].Contains(guiPos)) return;
            }

            if (joystickPointerId == -1 && guiPos.x <= joyZoneMaxX && guiPos.y >= joyZoneMinY)
            {
                joystickPointerId = id;
                joystickOriginGui = guiPos;
                joystickCurrentGui = guiPos;
            }
            else if (lookPointerId == -1 && guiPos.x > Screen.width * 0.32f)
            {
                lookPointerId = id;
                lastLookGuiPos = guiPos;
            }
        }
        else if (phase == UnityEngine.TouchPhase.Moved || phase == UnityEngine.TouchPhase.Stationary)
        {
            if (id == joystickPointerId)
            {
                Vector2 delta = guiPos - joystickOriginGui;
                Vector2 clamped = Vector2.ClampMagnitude(delta, joyRadius);
                joystickCurrentGui = joystickOriginGui + clamped;

                Vector2 norm = clamped / Mathf.Max(1f, joyRadius);
                MoveInput = new Vector2(norm.x, -norm.y);
                IsSprinting = norm.magnitude >= 0.76f;
            }
            else if (id == lookPointerId)
            {
                Vector2 diff = guiPos - lastLookGuiPos;
                lastLookGuiPos = guiPos;
                lookDeltaAccum += new Vector2(diff.x, -diff.y);
            }
        }
        else if (phase == UnityEngine.TouchPhase.Ended || phase == UnityEngine.TouchPhase.Canceled)
        {
            if (id == joystickPointerId)
            {
                joystickPointerId = -1;
                MoveInput = Vector2.zero;
                IsSprinting = false;
            }
            if (id == lookPointerId)
            {
                lookPointerId = -1;
            }
            for (int i = 0; i < buttons.Count; i++)
            {
                if (buttons[i].activePointerId == id)
                {
                    buttons[i].activePointerId = -1;
                    buttons[i].isHeld = false;
                }
            }
        }
    }

    private void EnsureStyles()
    {
        if (labelStyle != null) return;
        float u = GetUiScale();

        labelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(12 * u),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        labelStyle.normal.textColor = Color.white;

        smallLabelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(10 * u),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        smallLabelStyle.normal.textColor = Color.white;

        hintStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(10 * u),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        hintStyle.normal.textColor = new Color(0.85f, 0.94f, 1f, 0.90f);
    }

    void OnGUI()
    {
        if (!mobileModeEnabled || solidTex == null || IsOverlayBlockingHUD()) return;
        EnsureStyles();
        EnsureLayoutCurrent();
        GUI.depth = -25;

        float u = GetUiScale();
        DrawJoystick(u);

        for (int i = 0; i < buttons.Count; i++)
        {
            TouchBtn b = buttons[i];
            Color col = b.color;
            if (b.isHeld) col = Color.Lerp(col, Color.white, 0.35f);

            GUI.color = col;
            GUI.DrawTexture(b.rect, b.isCircle ? circleTex : solidTex);
            if (!b.isCircle)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.25f);
                GUI.DrawTexture(new Rect(b.rect.x, b.rect.y, b.rect.width, 1.5f), solidTex);
            }
            GUI.color = Color.white;
            GUI.Label(b.rect, b.label, b.isCircle ? labelStyle : smallLabelStyle);
        }
    }

    private void DrawJoystick(float u)
    {
        float radius = 68f * u;
        Rect safe = Screen.safeArea;
        Vector2 center = joystickPointerId != -1
            ? joystickOriginGui
            : new Vector2(safe.x + 104f * u, Screen.height - safe.y - 104f * u);
        Vector2 knob = joystickPointerId != -1 ? joystickCurrentGui : center;

        GUI.color = IsSprinting ? new Color(1.0f, 0.78f, 0.20f, 0.45f) : new Color(0.14f, 0.22f, 0.30f, 0.46f);
        GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), circleTex);

        float knobR = 28f * u;
        GUI.color = IsSprinting ? new Color(1.0f, 0.86f, 0.25f, 0.90f) : new Color(0.80f, 0.92f, 1.0f, 0.82f);
        GUI.DrawTexture(new Rect(knob.x - knobR, knob.y - knobR, knobR * 2f, knobR * 2f), circleTex);
        GUI.color = Color.white;

        GUI.Label(new Rect(center.x - radius, center.y + radius + 3f * u, radius * 2f, 18f * u),
            IsSprinting ? "YUGURISH" : "YURISH", hintStyle);
    }

    private static Texture2D CreateCircleTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float half = size * 0.5f;
        float rSq = half * half;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - half + 0.5f;
                float dy = y - half + 0.5f;
                float dSq = dx * dx + dy * dy;
                float alpha = dSq <= rSq ? Mathf.Clamp01((half - Mathf.Sqrt(dSq)) * 0.65f) : 0f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        return tex;
    }
}
