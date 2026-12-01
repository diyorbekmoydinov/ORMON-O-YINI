using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Android Sensorli Boshqaruv (Virtual Joystick + Sensorli Qarash + Harakat/Qurish Tugmalari).
/// Telefonda avtomatik yoqiladi, kompyuterda esa [F8] bilan sinab ko'rish mumkin.
/// </summary>
public class IslandMobileControls : MonoBehaviour
{
    public static IslandMobileControls Instance { get; private set; }
    public static bool IsMobileUIActive => Instance != null && Instance.mobileModeEnabled;

    public static Vector2 MoveInput { get; private set; }
    public static bool IsSprinting { get; private set; }
    public static bool IsJumpHeld { get; private set; }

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

    private readonly List<Rect> interactiveRects = new List<Rect>(20);
    private Texture2D solidTex;
    private Texture2D circleTex;
    private GUIStyle btnLabelStyle;
    private GUIStyle topBtnStyle;
    private GUIStyle hintStyle;

    private bool isJumpButtonDown;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        MoveInput = Vector2.zero;
        IsSprinting = false;
        IsJumpHeld = false;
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
        mobileModeEnabled = Application.isMobilePlatform || PlayerPrefs.GetInt("Island_MobilePreviewUI", 0) == 1;
    }

    void Start()
    {
        solidTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        solidTex.SetPixel(0, 0, Color.white);
        solidTex.Apply();
        circleTex = CreateCircleTexture(64);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (solidTex != null) Destroy(solidTex);
        if (circleTex != null) Destroy(circleTex);
    }

    public void ToggleMobileMode()
    {
        SetMobileMode(!mobileModeEnabled);
    }

    public void SetMobileMode(bool enabled)
    {
        mobileModeEnabled = enabled;
        if (!Application.isMobilePlatform)
        {
            PlayerPrefs.SetInt("Island_MobilePreviewUI", enabled ? 1 : 0);
            PlayerPrefs.Save();
        }
        ResetTouchStates();
    }

    private void ResetTouchStates()
    {
        MoveInput = Vector2.zero;
        IsSprinting = false;
        IsJumpHeld = false;
        isJumpButtonDown = false;
        lookDeltaAccum = Vector2.zero;
        joystickPointerId = -1;
        lookPointerId = -1;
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

    void Update()
    {
        bool f8Pressed = false;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame) f8Pressed = true;
#endif
        if (Input.GetKeyDown(KeyCode.F8)) f8Pressed = true;
        if (f8Pressed) ToggleMobileMode();

        if (!mobileModeEnabled || IsOverlayBlockingHUD())
        {
            ResetTouchStates();
            return;
        }

        UpdatePointers();
        IsJumpHeld = isJumpButtonDown;
    }

    private static bool IsOverlayBlockingHUD()
    {
        return IslandDemoMenuManager.IsMenuOpen ||
               IslandMultiplayerUI.IsOpen ||
               IslandWorldMap.IsMapOpen ||
               IslandBackpackUI.IsBackpackOpen;
    }

    private void UpdatePointers()
    {
        float scale = GetUiScale();
        float joyZoneMaxX = Screen.width * 0.42f;
        float joyZoneMinY = Screen.height * 0.35f;
        float joyRadius = 74f * scale;

        if (Input.touchCount > 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch t = Input.GetTouch(i);
                Vector2 guiPos = new Vector2(t.position.x, Screen.height - t.position.y);
                ProcessPointer(t.fingerId, t.phase, guiPos, joyZoneMaxX, joyZoneMinY, joyRadius);
            }
        }
        else if (!Application.isMobilePlatform)
        {
            Vector2 guiPos = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            if (Input.GetMouseButtonDown(0))
                ProcessPointer(-99, TouchPhase.Began, guiPos, joyZoneMaxX, joyZoneMinY, joyRadius);
            else if (Input.GetMouseButton(0))
                ProcessPointer(-99, TouchPhase.Moved, guiPos, joyZoneMaxX, joyZoneMinY, joyRadius);
            else if (Input.GetMouseButtonUp(0))
                ProcessPointer(-99, TouchPhase.Ended, guiPos, joyZoneMaxX, joyZoneMinY, joyRadius);
        }
    }

    private void ProcessPointer(int id, TouchPhase phase, Vector2 guiPos, float joyZoneMaxX, float joyZoneMinY, float joyRadius)
    {
        if (phase == TouchPhase.Began)
        {
            if (IsInsideInteractiveButton(guiPos)) return;

            if (joystickPointerId == -1 && guiPos.x <= joyZoneMaxX && guiPos.y >= joyZoneMinY)
            {
                joystickPointerId = id;
                joystickOriginGui = guiPos;
                joystickCurrentGui = guiPos;
            }
            else if (lookPointerId == -1 && guiPos.x > Screen.width * 0.35f)
            {
                lookPointerId = id;
                lastLookGuiPos = guiPos;
            }
        }
        else if (phase == TouchPhase.Moved || phase == TouchPhase.Stationary)
        {
            if (id == joystickPointerId)
            {
                joystickCurrentGui = guiPos;
                Vector2 delta = joystickCurrentGui - joystickOriginGui;
                Vector2 clamped = Vector2.ClampMagnitude(delta, joyRadius);
                joystickCurrentGui = joystickOriginGui + clamped;

                Vector2 norm = clamped / Mathf.Max(1f, joyRadius);
                MoveInput = new Vector2(norm.x, -norm.y);
                IsSprinting = norm.magnitude >= 0.78f;
            }
            else if (id == lookPointerId)
            {
                Vector2 diff = guiPos - lastLookGuiPos;
                lastLookGuiPos = guiPos;
                lookDeltaAccum += new Vector2(diff.x, -diff.y);
            }
        }
        else if (phase == TouchPhase.Ended || phase == TouchPhase.Canceled)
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
        }
    }

    private bool IsInsideInteractiveButton(Vector2 guiPos)
    {
        for (int i = 0; i < interactiveRects.Count; i++)
        {
            if (interactiveRects[i].Contains(guiPos)) return true;
        }
        return false;
    }

    private float GetUiScale()
    {
        return Mathf.Clamp(Screen.height / 720f, 0.78f, 1.55f);
    }

    private void EnsureStyles()
    {
        if (btnLabelStyle != null) return;
        float sc = GetUiScale();

        btnLabelStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = Mathf.RoundToInt(14 * sc),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        btnLabelStyle.normal.textColor = Color.white;

        topBtnStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(12 * sc),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        topBtnStyle.normal.textColor = Color.white;

        hintStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(11 * sc),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        hintStyle.normal.textColor = new Color(0.82f, 0.94f, 1f, 0.85f);
    }

    void OnGUI()
    {
        if (!mobileModeEnabled || solidTex == null || IsOverlayBlockingHUD()) return;
        EnsureStyles();
        interactiveRects.Clear();

        float sc = GetUiScale();
        DrawTopQuickBar(sc);
        DrawJoystick(sc);

        isJumpButtonDown = false;
        if (IslandBaseBuildingSystem.IsBuildMode)
        {
            DrawBuildModeButtons(sc);
        }
        else
        {
            DrawNormalActionButtons(sc);
        }
    }

    private void DrawTopQuickBar(float sc)
    {
        float btnW = 86f * sc;
        float btnH = 36f * sc;
        float gap = 8f * sc;
        float totalW = btnW * 5f + gap * 4f;
        float startX = (Screen.width - totalW) * 0.5f;
        float y = 12f * sc;

        if (DrawGlassButton(new Rect(startX, y, btnW, btnH), "⏸ Menyu", new Color(0.08f, 0.11f, 0.16f, 0.78f)))
        {
            IslandDemoMenuManager.Instance?.SetMenuState(IslandDemoMenuManager.MenuState.Paused);
        }
        if (DrawGlassButton(new Rect(startX + (btnW + gap), y, btnW, btnH), "🎒 Sumka", new Color(0.08f, 0.11f, 0.16f, 0.78f)))
        {
            IslandBackpackUI.Instance?.ToggleBackpack();
        }
        if (DrawGlassButton(new Rect(startX + (btnW + gap) * 2f, y, btnW, btnH), "🗺 Xarita", new Color(0.08f, 0.11f, 0.16f, 0.78f)))
        {
            IslandWorldMap.Instance?.SetMapOpen(!IslandWorldMap.IsMapOpen);
        }

        bool netOn = IslandMultiplayerManager.Instance != null && IslandMultiplayerManager.Instance.IsConnectedOrHost;
        Color netTint = netOn ? new Color(0.10f, 0.38f, 0.22f, 0.86f) : new Color(0.08f, 0.15f, 0.24f, 0.82f);
        if (DrawGlassButton(new Rect(startX + (btnW + gap) * 3f, y, btnW, btnH), "🌐 Online", netTint))
        {
            IslandMultiplayerUI.Instance?.ToggleOpen();
        }

        bool micMuted = IslandVoiceChat.Instance == null || IslandVoiceChat.Instance.IsMuted;
        bool micTalking = IslandVoiceChat.Instance != null && IslandVoiceChat.Instance.IsTransmitting;
        Color micTint = micMuted ? new Color(0.38f, 0.12f, 0.12f, 0.82f)
                                 : (micTalking ? new Color(0.12f, 0.52f, 0.24f, 0.92f) : new Color(0.10f, 0.26f, 0.32f, 0.82f));
        if (DrawGlassButton(new Rect(startX + (btnW + gap) * 4f, y, btnW, btnH), micMuted ? "🔇 Mic" : "🎤 Mic", micTint))
        {
            IslandVoiceChat.Instance?.ToggleMute();
        }
    }

    private void DrawJoystick(float sc)
    {
        float radius = 74f * sc;
        Vector2 center = joystickPointerId != -1
            ? joystickOriginGui
            : new Vector2(128f * sc, Screen.height - 132f * sc);
        Vector2 knob = joystickPointerId != -1 ? joystickCurrentGui : center;

        Color ringTint = IsSprinting ? new Color(1.0f, 0.78f, 0.2f, 0.42f) : new Color(0.15f, 0.22f, 0.30f, 0.48f);
        GUI.color = ringTint;
        GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), circleTex);

        float knobR = 30f * sc;
        GUI.color = IsSprinting ? new Color(1.0f, 0.85f, 0.25f, 0.88f) : new Color(0.78f, 0.92f, 1.0f, 0.78f);
        GUI.DrawTexture(new Rect(knob.x - knobR, knob.y - knobR, knobR * 2f, knobR * 2f), circleTex);
        GUI.color = Color.white;

        GUI.Label(new Rect(center.x - radius, center.y + radius + 4f * sc, radius * 2f, 20f * sc),
            IsSprinting ? "YUGURISH" : "YURISH", hintStyle);
    }

    private void DrawNormalActionButtons(float sc)
    {
        float rX = Screen.width - 26f * sc;
        float bY = Screen.height - 26f * sc;
        float big = 84f * sc;
        float med = 64f * sc;

        // Asosiy Zarba / Kesish / Otish tugmasi:
        Rect attackRect = new Rect(rX - big, bY - big - 48f * sc, big, big);
        if (DrawGlassButton(attackRect, "🪓\nZARBA", new Color(0.45f, 0.18f, 0.12f, 0.82f)))
        {
            primaryQueued = true;
            spearQueued = true;
        }

        // Olish / Kirish [E]:
        Rect interactRect = new Rect(rX - big - med - 18f * sc, bY - med - 10f * sc, med, med);
        if (DrawGlassButton(interactRect, "✋ E\nOLISH", new Color(0.10f, 0.28f, 0.36f, 0.82f)))
        {
            interactQueued = true;
        }

        // Sakrash [Space]:
        Rect jumpRect = new Rect(rX - med - 4f * sc, bY - big - med - 68f * sc, med, med);
        if (DrawGlassButton(jumpRect, "⬆\nSAKRASH", new Color(0.14f, 0.22f, 0.30f, 0.80f)))
        {
            jumpQueued = true;
        }
        if (IsHeldOnRect(jumpRect)) isJumpButtonDown = true;

        // O'tirish [C]:
        Rect crouchRect = new Rect(rX - big - med - 18f * sc, bY - med * 2f - 28f * sc, med, med);
        if (DrawGlassButton(crouchRect, "⬇\nO'TIR", new Color(0.14f, 0.20f, 0.26f, 0.80f)))
        {
            crouchQueued = true;
        }

        // Yordamchi qator (Qurish, Mash'ala, Qurol almashtirish, Tashlash):
        float sW = 60f * sc;
        float sH = 44f * sc;
        float rowY = bY - sH - 2f * sc;
        if (DrawGlassButton(new Rect(rX - sW, rowY, sW, sH), "🔨 Qur", new Color(0.16f, 0.24f, 0.16f, 0.82f)))
        {
            IslandBaseBuildingSystem.Instance?.SetBuildMode(true);
        }
        if (DrawGlassButton(new Rect(rX - (sW + 8f * sc) * 2f - 10f * sc, rowY - med - 78f * sc, sW, sH), "🔥 Olov", new Color(0.36f, 0.20f, 0.08f, 0.82f)))
        {
            FirstPersonPlayerController.Instance?.ToggleTorch();
        }
        if (DrawGlassButton(new Rect(rX - sW, rowY - big - med * 2f - 54f * sc, sW, sH), "🔄 Qurol", new Color(0.12f, 0.18f, 0.26f, 0.80f)))
        {
            FirstPersonPlayerController.Instance?.CycleHotbarSlot(1);
        }
        if (DrawGlassButton(new Rect(rX - sW - 72f * sc, rowY - big - med * 2f - 54f * sc, sW, sH), "🗑 Ot", new Color(0.24f, 0.16f, 0.16f, 0.80f)))
        {
            dropQueued = true;
        }
    }

    private void DrawBuildModeButtons(float sc)
    {
        float rX = Screen.width - 26f * sc;
        float bY = Screen.height - 26f * sc;
        float big = 86f * sc;
        float med = 64f * sc;

        if (DrawGlassButton(new Rect(rX - big, bY - big - 24f * sc, big, big), "✅\nQURISH", new Color(0.14f, 0.45f, 0.18f, 0.88f)))
        {
            buildPlaceQueued = true;
        }
        if (DrawGlassButton(new Rect(rX - big - med - 16f * sc, bY - med - 18f * sc, med, med), "↻\nBURISH", new Color(0.14f, 0.24f, 0.34f, 0.84f)))
        {
            buildRotateQueued = true;
        }
        if (DrawGlassButton(new Rect(rX - med - 6f * sc, bY - big - med - 44f * sc, med, med), "🗑\nBUZISH", new Color(0.45f, 0.14f, 0.14f, 0.84f)))
        {
            buildDemolishQueued = true;
        }
        if (DrawGlassButton(new Rect(rX - big - med - 16f * sc, bY - med * 2f - 34f * sc, med, 46f * sc), "◀ Detal", new Color(0.14f, 0.18f, 0.24f, 0.84f)))
        {
            buildCycleDelta--;
        }
        if (DrawGlassButton(new Rect(rX - med - 6f * sc, bY - big - med - 102f * sc, med, 46f * sc), "Detal ▶", new Color(0.14f, 0.18f, 0.24f, 0.84f)))
        {
            buildCycleDelta++;
        }
        if (DrawGlassButton(new Rect(rX - 96f * sc, 58f * sc, 96f * sc, 40f * sc), "❌ Chiqish", new Color(0.42f, 0.12f, 0.12f, 0.86f)))
        {
            IslandBaseBuildingSystem.Instance?.SetBuildMode(false);
        }
    }

    private bool DrawGlassButton(Rect rect, string text, Color bg)
    {
        interactiveRects.Add(rect);
        GUI.color = bg;
        GUI.DrawTexture(rect, solidTex);
        GUI.color = new Color(1f, 1f, 1f, 0.28f);
        GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, 1.5f), solidTex);
        GUI.color = Color.white;
        return GUI.Button(rect, text, topBtnStyle);
    }

    private bool IsHeldOnRect(Rect rect)
    {
        if (Input.touchCount > 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch t = Input.GetTouch(i);
                Vector2 guiPos = new Vector2(t.position.x, Screen.height - t.position.y);
                if (rect.Contains(guiPos)) return true;
            }
        }
        else if (!Application.isMobilePlatform && Input.GetMouseButton(0))
        {
            Vector2 guiPos = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            if (rect.Contains(guiPos)) return true;
        }
        return false;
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
                float alpha = dSq <= rSq ? Mathf.Clamp01((half - Mathf.Sqrt(dSq)) * 0.6f) : 0f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        return tex;
    }
}
