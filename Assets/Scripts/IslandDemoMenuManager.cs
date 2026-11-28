using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Haqiqiy Rasmli, Shaffof Shisha (Glassmorphism) va Chiroyli Chiroqli AAA Menyu hamda Nastroyka Tizimi:
/// - Asosiy menyu va Sozlamalar butun ekran bo'ylab go'zal fon rasmi (MainMenuWallpaper) bilan uyg'unlashgan.
/// - Sozlamalar bo'limida jonli rasm prevyusi (Live Preview Card) bevosita o'zgarishlarni ko'rsatadi.
/// - 4 ta qulay va professional bo'lim:
///     1. 🖥️ GRAFIKA VA TASVIR (Sifat preseti, Yorqinlik, Ekran rejimi, Jonli prevyu)
///     2. 🔊 OVOZ VA MUSIQA (Master ovoz, Atrof-muhit, Ovozni sinash)
///     3. 🎮 BOSHQARUV TUGMALARI (Sichqoncha tezligi, Chiroyli 3D klaviatura tugmalari)
///     4. 📜 VAZIFALAR (Joriy maqsadlar va resurslar holati)
/// </summary>
public class IslandDemoMenuManager : MonoBehaviour
{
    public enum MenuState
    {
        MainMenu,
        Playing,
        Paused,
        Settings,
        GameOver,
        DemoComplete
    }

    public enum SettingsTab
    {
        Graphics = 0,
        Audio = 1,
        Controls = 2
    }

    public static IslandDemoMenuManager Instance { get; private set; }
    public static bool IsMenuOpen => Instance != null && Instance.currentState != MenuState.Playing;
    public static float MusicVolume => Instance != null ? Instance.musicVolume : 0.75f;
    public static float AmbientVolume => Instance != null ? Instance.ambientVolume : 0.85f;
    public static float SfxVolume => Instance != null ? Instance.sfxVolume : 1.0f;

    public MenuState currentState = MenuState.MainMenu;
    private MenuState stateBeforeSettings = MenuState.MainMenu;
    private SettingsTab activeTab = SettingsTab.Graphics;

    private float masterVolume = 1.0f;
    private float musicVolume = 0.75f;
    private float ambientVolume = 0.85f;
    private float sfxVolume = 1.0f;
    private float mouseSensitivity = 2.0f;
    private float screenBrightness = 1.0f; // 0.70x .. 1.30x
    private int graphicsPreset = 0; // 0 = Tez, 1 = Standart, 2 = Ultra
    private int vSyncMode = 0; // 0 = O'chiq, 1 = Yoqiq
    private int fpsLimitIdx = 1; // 0 = 30 FPS, 1 = 60 FPS, 2 = 120 FPS, 3 = Cheklovsiz (-1)
    private bool isFullscreenPref = true;
    private readonly System.Collections.Generic.List<Vector2Int> availableResolutions = new System.Collections.Generic.List<Vector2Int>();
    private int selectedResolutionIdx = 0;
    private bool showConfirmNewGame = false;
    private int pendingExitAction = 0; // 0 = yo'q, 1 = Asosiy Menyu, 2 = O'yindan Chiqish

    public void ResetSessionFlags()
    {
        showConfirmNewGame = false;
        pendingExitAction = 0;
    }

    private AudioSource sfxSource;
    private AudioClip uiSoftClip;
    private AudioClip testBeepClip;
    private float lastUiSoundTime = -10f;

    // Asosiy Menyu fon rasmi ostida 3D dunyo kamerasini ortiqcha render qilishni to'xtatib turish:
    private Camera mutedMenuCamera;
    private int savedCamCullingMask = -1;
    private CameraClearFlags savedCamClearFlags = CameraClearFlags.Skybox;
    private Color savedCamBgColor = Color.black;

    // Resurslar va Teksturalar:
    private Texture2D wallpaperTex;
    private Texture2D vignetteTex;
    private Texture2D topBottomVignetteTex;
    private Texture2D panelGlassTex;
    private Texture2D panelObsidianTex;
    private Texture2D btnPrimaryTex;
    private Texture2D btnPrimaryHoverTex;
    private Texture2D btnSecondaryTex;
    private Texture2D btnSecondaryHoverTex;
    private Texture2D btnDangerTex;
    private Texture2D btnDangerHoverTex;
    private Texture2D sliderTrackTex;
    private Texture2D sliderFillTex;
    private Texture2D sliderThumbTex;

    private Texture2D solidDarkTex;
    private Texture2D cardBgTex;
    private Texture2D glowGoldTex;
    private Texture2D glowCyanTex;
    private Texture2D glowBorderTex;
    private Texture2D redOverlayTex;
    private Texture2D keycapBgTex;
    private Texture2D whiteTintTex;
    private Texture2D blackTintTex;
    private Texture2D leftScrimTex;
    private Texture2D centerRadialScrimTex;
    private Texture2D goldFadeLineTex;
    private Texture2D goldCenterFadeLineTex;
    private Texture2D emberDotTex;
    private float mainMenuOpenUnscaledTime = -10f;
    private Texture2D aaaBtnNormalTex;
    private Texture2D aaaBtnHoverTex;
    private Texture2D aaaPrimaryNormalTex;
    private Texture2D aaaPrimaryHoverTex;
    private Texture2D aaaDangerHoverTex;
    private Texture2D aaaSaveCardTex;

    // Stillar:
    private GUIStyle cardGlassStyle;
    private GUIStyle titleWhiteStyle;
    private GUIStyle titleGoldStyle;
    private GUIStyle heroTitleStyle;
    private GUIStyle heroBadgeStyle;
    private GUIStyle heroSubStyle;
    private GUIStyle footnoteStyle;
    private GUIStyle aaaEyebrowStyle;
    private GUIStyle aaaTitleWhiteStyle;
    private GUIStyle aaaTitleGoldStyle;
    private GUIStyle aaaSubtitleStyle;
    private GUIStyle aaaMenuPrimaryStyle;
    private GUIStyle aaaMenuItemStyle;
    private GUIStyle aaaMenuDangerStyle;
    private GUIStyle aaaSaveCardStyle;
    private GUIStyle aaaVersionStyle;
    private GUIStyle headerTitleStyle;
    private GUIStyle sectionStyle;
    private GUIStyle labelStyle;
    private GUIStyle valueStyle;
    private GUIStyle descStyle;
    private GUIStyle primaryBtnStyle;
    private GUIStyle secondaryBtnStyle;
    private GUIStyle dangerBtnStyle;
    private GUIStyle mainMenuPrimaryBtnStyle;
    private GUIStyle mainMenuSecondaryBtnStyle;
    private GUIStyle mainMenuDangerBtnStyle;
    private GUIStyle tabNormalStyle;
    private GUIStyle tabActiveStyle;
    private GUIStyle choiceNormalStyle;
    private GUIStyle choiceActiveStyle;
    private GUIStyle keycapStyle;
    private GUIStyle keycapDescStyle;
    private GUIStyle invisibleSliderStyle;
    private GUIStyle centerTitleStyle;
    private GUIStyle deadTitleStyle;
    private GUIStyle winTitleStyle;


    private static string GetTabName(int idx)
    {
        switch (idx)
        {
            case 0: return Loc.T("GRAFIKA & TIL", "GRAPHICS & LANGUAGE", "ГРАФИКА И ЯЗЫК");
            case 1: return Loc.T("OVOZ & MUSIQA", "AUDIO & MUSIC", "ЗВУК И МУЗЫКА");
            default: return Loc.T("BOSHQARUV", "CONTROLS", "УПРАВЛЕНИЕ");
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandDemoMenuManager");
        obj.AddComponent<IslandDemoMenuManager>();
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
        sfxSource.ignoreListenerPause = true;
        uiSoftClip = CreateWarmVelvetUiClip();
        testBeepClip = null; // Kerak bo'lganda (Sozlamalarda) yuklanadi — ishga tushishni sekinlashtirmaydi

        masterVolume = PlayerPrefs.GetFloat("IslandDemo_Volume", 1.0f);
        musicVolume = PlayerPrefs.GetFloat("IslandDemo_MusicVolume", 0.75f);
        ambientVolume = PlayerPrefs.GetFloat("IslandDemo_Ambience", 0.85f);
        sfxVolume = PlayerPrefs.GetFloat("IslandDemo_SfxVolume", 1.0f);
        mouseSensitivity = PlayerPrefs.GetFloat("IslandDemo_MouseSens", 2.0f);
        screenBrightness = PlayerPrefs.GetFloat("IslandDemo_Brightness", 1.0f);
        graphicsPreset = PlayerPrefs.GetInt("IslandDemo_GfxPreset", 0);
        vSyncMode = Mathf.Clamp(PlayerPrefs.GetInt("IslandDemo_VSync", 0), 0, 1);
        fpsLimitIdx = Mathf.Clamp(PlayerPrefs.GetInt("IslandDemo_FpsLimitIdx", 1), 0, 3);
        isFullscreenPref = PlayerPrefs.GetInt("IslandDemo_Fullscreen", Screen.fullScreen ? 1 : 1) != 0;

        BuildResolutionListAndRestore();
        ApplyAllSettings();
    }

    void Start()
    {
        ApplyAllSettings();
        SetMenuState(MenuState.MainMenu);
    }

    public static int GetTargetFpsForIndex(int idx)
    {
        switch (idx)
        {
            case 0: return 30;
            case 1: return 60;
            case 2: return 120;
            default: return -1;
        }
    }

    public static void ApplySavedFrameTiming()
    {
        int vs = (Instance != null) ? Instance.vSyncMode : Mathf.Clamp(PlayerPrefs.GetInt("IslandDemo_VSync", 0), 0, 1);
        int fi = (Instance != null) ? Instance.fpsLimitIdx : Mathf.Clamp(PlayerPrefs.GetInt("IslandDemo_FpsLimitIdx", 1), 0, 3);
        QualitySettings.vSyncCount = (vs > 0) ? 1 : 0;
        Application.targetFrameRate = GetTargetFpsForIndex(fi);
    }

    private void BuildResolutionListAndRestore()
    {
        availableResolutions.Clear();
        Resolution[] sysRes = Screen.resolutions;
        if (sysRes != null)
        {
            for (int i = 0; i < sysRes.Length; i++)
            {
                int rw = sysRes[i].width;
                int rh = sysRes[i].height;
                if (rw < 1024 || rh < 600) continue;
                Vector2Int candidate = new Vector2Int(rw, rh);
                if (!availableResolutions.Contains(candidate))
                {
                    availableResolutions.Add(candidate);
                }
            }
        }

#if UNITY_EDITOR
        Vector2Int[] editorDefaults = new Vector2Int[]
        {
            new Vector2Int(1280, 720),
            new Vector2Int(1366, 768),
            new Vector2Int(1600, 900),
            new Vector2Int(1920, 1080)
        };
        for (int i = 0; i < editorDefaults.Length; i++)
        {
            if (!availableResolutions.Contains(editorDefaults[i]))
                availableResolutions.Add(editorDefaults[i]);
        }
#endif

        if (availableResolutions.Count == 0)
        {
            int cw = Mathf.Max(1280, Screen.currentResolution.width > 0 ? Screen.currentResolution.width : Screen.width);
            int ch = Mathf.Max(720, Screen.currentResolution.height > 0 ? Screen.currentResolution.height : Screen.height);
            availableResolutions.Add(new Vector2Int(cw, ch));
        }

        availableResolutions.Sort((a, b) =>
        {
            int areaCmp = (a.x * a.y).CompareTo(b.x * b.y);
            return areaCmp != 0 ? areaCmp : a.x.CompareTo(b.x);
        });

        int savedW = PlayerPrefs.GetInt("IslandDemo_ResW", 0);
        int savedH = PlayerPrefs.GetInt("IslandDemo_ResH", 0);
        int targetW = (savedW >= 1024 && savedH >= 600)
            ? savedW
            : (Screen.currentResolution.width > 0 ? Screen.currentResolution.width : Screen.width);
        int targetH = (savedW >= 1024 && savedH >= 600)
            ? savedH
            : (Screen.currentResolution.height > 0 ? Screen.currentResolution.height : Screen.height);

        int bestIdx = availableResolutions.Count - 1;
        long bestDiff = long.MaxValue;
        for (int i = 0; i < availableResolutions.Count; i++)
        {
            long dw = availableResolutions[i].x - targetW;
            long dh = availableResolutions[i].y - targetH;
            long diff = dw * dw + dh * dh;
            if (diff < bestDiff)
            {
                bestDiff = diff;
                bestIdx = i;
            }
        }
        selectedResolutionIdx = bestIdx;

        if (savedW >= 1024 && savedH >= 600 || !Screen.fullScreen != !isFullscreenPref)
        {
            ApplySelectedResolution();
        }
    }

    private void ApplySelectedResolution()
    {
        if (availableResolutions.Count == 0) return;
        selectedResolutionIdx = Mathf.Clamp(selectedResolutionIdx, 0, availableResolutions.Count - 1);
        Vector2Int res = availableResolutions[selectedResolutionIdx];
        FullScreenMode mode = isFullscreenPref ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
        Screen.SetResolution(res.x, res.y, mode);
    }

    private void SaveAllSettings()
    {
        PlayerPrefs.SetFloat("IslandDemo_Volume", masterVolume);
        PlayerPrefs.SetFloat("IslandDemo_MusicVolume", musicVolume);
        PlayerPrefs.SetFloat("IslandDemo_Ambience", ambientVolume);
        PlayerPrefs.SetFloat("IslandDemo_SfxVolume", sfxVolume);
        PlayerPrefs.SetFloat("IslandDemo_MouseSens", mouseSensitivity);
        PlayerPrefs.SetFloat("IslandDemo_Brightness", screenBrightness);
        PlayerPrefs.SetInt("IslandDemo_GfxPreset", graphicsPreset);
        PlayerPrefs.SetInt("IslandDemo_VSync", vSyncMode);
        PlayerPrefs.SetInt("IslandDemo_FpsLimitIdx", fpsLimitIdx);
        PlayerPrefs.SetInt("IslandDemo_Fullscreen", isFullscreenPref ? 1 : 0);
        if (availableResolutions.Count > 0)
        {
            Vector2Int res = availableResolutions[Mathf.Clamp(selectedResolutionIdx, 0, availableResolutions.Count - 1)];
            PlayerPrefs.SetInt("IslandDemo_ResW", res.x);
            PlayerPrefs.SetInt("IslandDemo_ResH", res.y);
        }
        PlayerPrefs.Save();
    }

    public void ResetSettingsToDefaults()
    {
        graphicsPreset = 0;
        vSyncMode = 0;
        fpsLimitIdx = 1; // 60 FPS
        screenBrightness = 1.0f;
        isFullscreenPref = true;
        if (availableResolutions.Count > 0)
        {
            selectedResolutionIdx = availableResolutions.Count - 1;
        }
        ApplySelectedResolution();
        masterVolume = 1.0f;
        musicVolume = 0.75f;
        ambientVolume = 0.85f;
        sfxVolume = 1.0f;
        mouseSensitivity = 2.0f;
        ApplyAllSettings();
        SaveAllSettings();
        PlayUiClick();
    }

    private void ApplyAllSettings()
    {
        AudioListener.volume = masterVolume;
        ApplySensitivityToPlayer();

        // Dinamik Sifat Tizimiga tanlangan presetni uzatish (farClipPlane, URP soya, MSAA va RenderScale shu yerda boshqariladi):
        if (IslandPerformanceOptimizer.Instance != null)
        {
            IslandPerformanceOptimizer.Instance.ApplyPreset(graphicsPreset);
        }
        else
        {
            QualitySettings.shadows = (graphicsPreset == 0) ? ShadowQuality.HardOnly : ShadowQuality.All;
            QualitySettings.shadowDistance = graphicsPreset == 0 ? 32f : (graphicsPreset == 1 ? 55f : 115f);
            QualitySettings.lodBias = graphicsPreset == 0 ? 0.85f : (graphicsPreset == 1 ? 1.0f : 2.0f);
            QualitySettings.antiAliasing = graphicsPreset == 0 ? 0 : (graphicsPreset == 1 ? 2 : 4);

            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.farClipPlane = graphicsPreset == 0 ? 2100f : (graphicsPreset == 1 ? 2550f : 3200f);
            }
        }

        // VSync va FPS cheklovini preset qo'llangandan so'ng qat'iy o'rnatish:
        ApplySavedFrameTiming();
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (IslandBaseBuildingSystem.IsBuildMode)
            {
                IslandBaseBuildingSystem.Instance.SetBuildMode(false);
                return;
            }
            if (IslandControlsGuideUI.IsGuideOpen)
            {
                IslandControlsGuideUI.Instance.SetGuideOpen(false);
                return;
            }
            if (IslandBackpackUI.IsBackpackOpen)
            {
                IslandBackpackUI.Instance.SetBackpackOpen(false);
                return;
            }
            if (HermitBarterShop.IsShopOpen)
            {
                HermitBarterShop.Instance.SetShopOpen(false);
                return;
            }
            if (IslandCargoStorage.IsAnyStorageOpen)
            {
                foreach (var s in IslandCargoStorage.AllStorageBoxes)
                {
                    if (s != null && s.isChestOpen) s.SetChestOpen(false);
                }
                return;
            }
            if (IslandWeaponAndCraftSystem.IsCraftMenuOpen)
            {
                IslandWeaponAndCraftSystem.Instance.SetCraftOpen(false);
                return;
            }
            if (IslandWorldMap.IsMapOpen)
            {
                IslandWorldMap.Instance.SetMapOpen(false);
                return;
            }

            if (currentState == MenuState.Playing)
            {
                SetMenuState(MenuState.Paused);
            }
            else if (currentState == MenuState.Paused)
            {
                SetMenuState(MenuState.Playing);
            }
            else if (currentState == MenuState.Settings)
            {
                SaveAllSettings();
                SetMenuState(stateBeforeSettings);
            }
        }
    }

    public static void ShowGameOver()
    {
        if (Instance == null) return;
        if (Instance.currentState == MenuState.GameOver) return;
        Instance.SetMenuState(MenuState.GameOver);
    }

    private void PlayUiClick()
    {
        if (Time.unscaledTime - lastUiSoundTime < 0.06f) return;
        lastUiSoundTime = Time.unscaledTime;
        if (sfxSource != null && uiSoftClip != null)
        {
            sfxSource.pitch = 1.0f;
            sfxSource.PlayOneShot(uiSoftClip, Mathf.Clamp01(0.24f * sfxVolume));
        }
    }

    /// <summary>
    /// Quloqqa yoqimli, "taq-tuq" zarbasiz, mayin va iliq menyu ohangi (8ms silliq kirish + yumshoq so'nish):
    /// </summary>
    private static AudioClip CreateWarmVelvetUiClip()
    {
        int sampleRate = 44100;
        float duration = 0.075f;
        int samples = Mathf.CeilToInt(sampleRate * duration);
        float[] data = new float[samples];
        float attackTime = 0.008f;

        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)sampleRate;
            float attack = (t < attackTime) ? (0.5f - 0.5f * Mathf.Cos(Mathf.PI * (t / attackTime))) : 1.0f;
            float decay = Mathf.Exp(-t * 46.0f);
            float env = attack * decay;

            // Past va mayin garmonik ohang (392 Hz G4 + yumshoq 587 Hz D5), hech qanday keskin "taq" yo'q:
            float wave = Mathf.Sin(2f * Mathf.PI * 392f * t) * 0.72f
                       + Mathf.Sin(2f * Mathf.PI * 587.3f * t) * 0.28f;
            data[i] = wave * env * 0.38f;
        }

        AudioClip clip = AudioClip.Create("WarmVelvetUiTone", samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip CreateWarmAudioTestChime()
    {
        int sampleRate = 44100;
        float duration = 0.28f;
        int samples = Mathf.CeilToInt(sampleRate * duration);
        float[] data = new float[samples];
        float attackTime = 0.012f;

        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)sampleRate;
            float attack = (t < attackTime) ? (0.5f - 0.5f * Mathf.Cos(Mathf.PI * (t / attackTime))) : 1.0f;
            float decay = Mathf.Exp(-t * 11.5f);
            float wave = Mathf.Sin(2f * Mathf.PI * 440f * t) * 0.55f
                       + Mathf.Sin(2f * Mathf.PI * 554.37f * t) * 0.28f
                       + Mathf.Sin(2f * Mathf.PI * 659.25f * t) * 0.17f;
            data[i] = wave * attack * decay * 0.35f;
        }

        AudioClip clip = AudioClip.Create("WarmAudioTestChime", samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private void ApplyMenuCameraBackdropOptimization(bool mute3DWorld)
    {
        if (mute3DWorld)
        {
            Camera cam = Camera.main;
            if (cam != null && mutedMenuCamera == null)
            {
                mutedMenuCamera = cam;
                savedCamCullingMask = cam.cullingMask;
                savedCamClearFlags = cam.clearFlags;
                savedCamBgColor = cam.backgroundColor;
                cam.cullingMask = 0;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.03f, 0.04f, 0.06f, 1f);
            }
        }
        else if (mutedMenuCamera != null)
        {
            mutedMenuCamera.cullingMask = savedCamCullingMask;
            mutedMenuCamera.clearFlags = savedCamClearFlags;
            mutedMenuCamera.backgroundColor = savedCamBgColor;
            mutedMenuCamera = null;
        }
    }

    void OnDestroy()
    {
        ApplyMenuCameraBackdropOptimization(false);
        if (Instance == this) Instance = null;
    }

    public void SetMenuState(MenuState newState)
    {
        currentState = newState;
        pendingExitAction = 0;

        if (newState == MenuState.MainMenu)
        {
            showConfirmNewGame = false;
            mainMenuOpenUnscaledTime = Time.unscaledTime;
        }

        bool mute3DWorld = (newState == MenuState.MainMenu)
                        || (newState == MenuState.Settings && stateBeforeSettings == MenuState.MainMenu);
        ApplyMenuCameraBackdropOptimization(mute3DWorld);

        if (newState == MenuState.Playing)
        {
            if (IslandRealismEnhancer.Instance != null)
            {
                IslandRealismEnhancer.Instance.EnsureInitializedNow();
            }
            IslandStoneDistributionSystem.EnsureDistributedNow();

            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            ApplyAllSettings();
        }
        else
        {
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void OpenSettings(MenuState returnTo, SettingsTab tab)
    {
        stateBeforeSettings = returnTo;
        activeTab = tab;
        SetMenuState(MenuState.Settings);
    }

    private void ApplySensitivityToPlayer()
    {
        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (player == null) player = FindAnyObjectByType<FirstPersonPlayerController>();
        if (player != null)
        {
            player.mouseSensitivity = mouseSensitivity;
        }
    }

    private void RespawnInsideHermitHouse()
    {
        Time.timeScale = 1f;
        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (player == null) player = FindAnyObjectByType<FirstPersonPlayerController>();
        if (player == null)
        {
            RestartCurrentScene();
            return;
        }

        player.playerHealth = player.maxPlayerHealth;
        if (IslandSurvivalVitals.Instance != null)
        {
            IslandSurvivalVitals.Instance.hunger = 100f;
            IslandSurvivalVitals.Instance.thirst = 100f;
        }

        Terrain activeT = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        Transform hermitTr = (HermitAutonomousAI.Instance != null)
            ? HermitAutonomousAI.Instance.transform
            : ((IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.hermitObject != null)
                ? IslandHermitCamp.Instance.hermitObject.transform
                : (IslandHermitCamp.Instance != null ? IslandHermitCamp.Instance.transform : null));

        Vector3 hermitPos = hermitTr != null ? hermitTr.position : new Vector3(745.0f, 0f, 985.0f);
        Vector3 spawnPos = (hermitTr != null)
            ? hermitPos + hermitTr.forward * 2.8f - hermitTr.right * 1.2f
            : new Vector3(745.0f, 0f, 988.0f);
        if (activeT != null) spawnPos.y = activeT.SampleHeight(spawnPos) + activeT.transform.position.y + 0.35f;

        Vector3 lookDir = hermitPos - spawnPos;
        lookDir.y = 0f;
        Quaternion spawnRot = lookDir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(lookDir.normalized) : Quaternion.Euler(0f, 180f, 0f);

        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        player.isOnShipDeck = false;
        player.isIntroCutsceneActive = false;
        player.isSwimming = false;
        player.isInWater = false;
        player.isHeadUnderwater = false;
        player.currentOxygen = player.maxOxygen;
        player.velocity = Vector3.zero;
        player.transform.position = spawnPos;
        player.transform.rotation = spawnRot;
        Physics.SyncTransforms();
        if (cc != null) cc.enabled = true;

        // Cholning yonida parashyut sumkasini ham tayyorlab qo'yish:
        PlayerParachuteSystem.Instance?.SpawnParachutePickupNearHermit(forceRespawn: true);

        player.ApplyActiveHotbarSlot();
        SetMenuState(MenuState.Playing);
        player.ShowNotification(
            Loc.T("<color=#7CFC00>🏠 Oqsoqol yonida hushga keldingiz!</color>",
                  "<color=#7CFC00>🏠 You recovered beside the Hermit!</color>",
                  "<color=#7CFC00>🏠 Вы очнулись рядом со Старейшиной!</color>"), 4.5f);
    }

    private void RestartCurrentScene()
    {
        Time.timeScale = 1f;
        HermitIntroCinematic.isCinematicPlaying = false;
        if (IslandControlsGuideUI.Instance != null) IslandControlsGuideUI.Instance.SetGuideOpen(false);
        if (IslandBackpackUI.Instance != null) IslandBackpackUI.Instance.SetBackpackOpen(false);
        if (HermitBarterShop.Instance != null) HermitBarterShop.Instance.SetShopOpen(false);
        if (IslandWorldMap.Instance != null) IslandWorldMap.Instance.SetMapOpen(false);
        if (IslandBaseBuildingSystem.Instance != null && IslandBaseBuildingSystem.IsBuildMode) IslandBaseBuildingSystem.Instance.SetBuildMode(false);
        if (IslandWeaponAndCraftSystem.Instance != null && IslandWeaponAndCraftSystem.IsCraftMenuOpen) IslandWeaponAndCraftSystem.Instance.SetCraftOpen(false);
        for (int i = 0; i < IslandCargoStorage.AllStorageBoxes.Count; i++)
        {
            if (IslandCargoStorage.AllStorageBoxes[i] != null && IslandCargoStorage.AllStorageBoxes[i].isChestOpen)
                IslandCargoStorage.AllStorageBoxes[i].SetChestOpen(false);
        }
        Scene active = SceneManager.GetActiveScene();
        SceneManager.LoadScene(active.buildIndex >= 0 ? active.buildIndex : 0);
    }

    private void QuitGame(bool autoSave = false)
    {
        if (autoSave && (currentState == MenuState.Playing || currentState == MenuState.Paused))
        {
            IslandSaveSystem.SaveGame(false);
        }
        SaveAllSettings();
        Time.timeScale = 1f;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private static Texture2D MakeTex(Color col) => IslandUiShared.MakeTex(col);

    private Texture2D MakeTopBottomVignetteTex()
    {
        Texture2D tex = new Texture2D(2, 256, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < 256; y++)
        {
            float v = y / 255f;
            float edge = Mathf.Max(Mathf.Clamp01((0.18f - v) / 0.18f), Mathf.Clamp01((v - 0.82f) / 0.18f));
            Color c = new Color(0.02f, 0.03f, 0.045f, edge * 0.65f);
            tex.SetPixel(0, y, c);
            tex.SetPixel(1, y, c);
        }
        tex.Apply();
        return tex;
    }

    private static Texture2D MakeMattePanelTex(Color topCol, Color botCol, Color borderCol) => IslandUiShared.MakeBevelTex(topCol, botCol, borderCol, 32);

    private Texture2D MakeMatteButtonTex(Color topCol, Color botCol, Color borderCol, Color leftAccentCol)
    {
        int w = 64, h = 32;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < h; y++)
        {
            float t = y / (float)(h - 1);
            Color grad = Color.Lerp(botCol, topCol, t);
            for (int x = 0; x < w; x++)
            {
                Color c = grad;
                if (x < 4) c = leftAccentCol;
                else if (x == w - 1 || y == 0 || y == h - 1) c = borderCol;
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        return tex;
    }

    private Texture2D MakeCenteredButtonTex(Color topCol, Color botCol, Color borderCol, Color accentLineCol)
    {
        int w = 64, h = 32;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < h; y++)
        {
            float t = y / (float)(h - 1);
            Color grad = Color.Lerp(botCol, topCol, t);
            for (int x = 0; x < w; x++)
            {
                Color c = grad;
                float distCenter = Mathf.Abs((x / (float)(w - 1)) - 0.5f) * 2f;
                if (x == 0 || x == w - 1 || y == 0 || y == h - 1)
                {
                    c = borderCol;
                }
                else if (y == 1 || y == h - 2)
                {
                    c = Color.Lerp(grad, accentLineCol, Mathf.Clamp01(1f - distCenter * 0.7f));
                }
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        return tex;
    }

    private void EnsureStyles()
    {
        if (heroTitleStyle != null && topBottomVignetteTex != null && panelObsidianTex != null
            && mainMenuPrimaryBtnStyle != null && choiceActiveStyle != null
            && centerRadialScrimTex != null && goldCenterFadeLineTex != null) return;

        // Fon rasmi + Protsedurali Realistik Survival Matte Teksturalar:
        wallpaperTex = Resources.Load<Texture2D>("UI/MainMenuWallpaper");
        vignetteTex = Resources.Load<Texture2D>("UI/VignetteBackdrop");
        topBottomVignetteTex = MakeTopBottomVignetteTex();

        Color bronzeLine = new Color(0.66f, 0.50f, 0.27f, 0.58f);
        Color subtleSlateBorder = new Color(0.36f, 0.40f, 0.45f, 0.55f);

        panelObsidianTex = MakeMattePanelTex(
            new Color(0.08f, 0.095f, 0.12f, 0.94f),
            new Color(0.045f, 0.055f, 0.072f, 0.96f),
            bronzeLine);
        panelGlassTex = panelObsidianTex;

        btnPrimaryTex = MakeMatteButtonTex(
            new Color(0.60f, 0.35f, 0.10f, 0.96f),
            new Color(0.42f, 0.22f, 0.05f, 0.98f),
            new Color(0.84f, 0.60f, 0.24f, 0.85f),
            new Color(0.95f, 0.72f, 0.26f, 1.0f));
        btnPrimaryHoverTex = MakeMatteButtonTex(
            new Color(0.74f, 0.44f, 0.14f, 0.98f),
            new Color(0.52f, 0.28f, 0.07f, 0.98f),
            new Color(0.96f, 0.76f, 0.36f, 0.95f),
            new Color(1.0f, 0.84f, 0.40f, 1.0f));

        btnSecondaryTex = MakeMatteButtonTex(
            new Color(0.11f, 0.13f, 0.16f, 0.86f),
            new Color(0.075f, 0.09f, 0.115f, 0.90f),
            subtleSlateBorder,
            new Color(0.46f, 0.42f, 0.34f, 0.80f));
        btnSecondaryHoverTex = MakeMatteButtonTex(
            new Color(0.18f, 0.20f, 0.24f, 0.94f),
            new Color(0.12f, 0.14f, 0.17f, 0.95f),
            bronzeLine,
            new Color(0.90f, 0.66f, 0.26f, 1.0f));

        btnDangerTex = MakeMatteButtonTex(
            new Color(0.44f, 0.13f, 0.12f, 0.94f),
            new Color(0.30f, 0.08f, 0.07f, 0.96f),
            new Color(0.72f, 0.28f, 0.24f, 0.75f),
            new Color(0.86f, 0.28f, 0.24f, 1.0f));
        btnDangerHoverTex = MakeMatteButtonTex(
            new Color(0.58f, 0.17f, 0.15f, 0.98f),
            new Color(0.40f, 0.11f, 0.10f, 0.98f),
            new Color(0.90f, 0.36f, 0.32f, 0.95f),
            new Color(1.0f, 0.38f, 0.34f, 1.0f));

        sliderTrackTex = MakeTex(new Color(0.05f, 0.06f, 0.08f, 0.95f));
        sliderFillTex = MakeTex(new Color(0.82f, 0.58f, 0.22f, 0.98f));
        sliderThumbTex = MakeTex(new Color(0.94f, 0.88f, 0.76f, 1.0f));

        solidDarkTex = MakeTex(new Color(0.04f, 0.05f, 0.068f, 1.0f));
        cardBgTex = MakeTex(new Color(0.07f, 0.085f, 0.11f, 0.92f));
        glowGoldTex = MakeTex(new Color(0.82f, 0.62f, 0.28f, 0.95f));
        glowCyanTex = MakeTex(new Color(0.28f, 0.72f, 0.84f, 0.85f));
        glowBorderTex = MakeTex(new Color(0.68f, 0.52f, 0.28f, 0.50f));
        redOverlayTex = MakeTex(new Color(0.14f, 0.02f, 0.02f, 0.92f));
        keycapBgTex = MakeMattePanelTex(
            new Color(0.15f, 0.17f, 0.21f, 1.0f),
            new Color(0.09f, 0.11f, 0.14f, 1.0f),
            new Color(0.42f, 0.45f, 0.50f, 0.85f));
        whiteTintTex = MakeTex(new Color(1.0f, 1.0f, 1.0f, 1.0f));
        blackTintTex = MakeTex(new Color(0.0f, 0.0f, 0.0f, 1.0f));

        // AAA Kirish Menyu (Asimmetrik chap gradient, uchuvchi uchqunlar, oltin chiziq va mat tugmalar):
        leftScrimTex = new Texture2D(256, 1, TextureFormat.RGBA32, false);
        leftScrimTex.wrapMode = TextureWrapMode.Clamp;
        for (int i = 0; i < 256; i++)
        {
            float u = i / 255f;
            float a = u < 0.25f ? Mathf.Lerp(0.90f, 0.68f, u / 0.25f)
                    : (u < 0.56f ? Mathf.Lerp(0.68f, 0.16f, (u - 0.25f) / 0.31f)
                    : Mathf.Lerp(0.16f, 0.0f, (u - 0.56f) / 0.44f));
            leftScrimTex.SetPixel(i, 0, new Color(0.025f, 0.036f, 0.058f, a));
        }
        leftScrimTex.Apply();

        // Markazda menyu va sarlavhani ajratib turuvchi yumshoq radial qoraytirgich:
        centerRadialScrimTex = new Texture2D(128, 128, TextureFormat.RGBA32, false);
        centerRadialScrimTex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < 128; y++)
        {
            float dy = (y / 127f - 0.5f) * 2f;
            for (int x = 0; x < 128; x++)
            {
                float dx = (x / 127f - 0.5f) * 2f;
                float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                float alpha = Mathf.Pow(1f - Mathf.SmoothStep(0.08f, 0.96f, r), 1.35f) * 0.62f;
                centerRadialScrimTex.SetPixel(x, y, new Color(0.02f, 0.03f, 0.055f, alpha));
            }
        }
        centerRadialScrimTex.Apply();

        goldFadeLineTex = new Texture2D(256, 1, TextureFormat.RGBA32, false);
        goldFadeLineTex.wrapMode = TextureWrapMode.Clamp;
        for (int i = 0; i < 256; i++)
        {
            float u = i / 255f;
            float a = Mathf.Pow(1f - u, 1.35f) * 0.92f;
            goldFadeLineTex.SetPixel(i, 0, new Color(0.90f, 0.68f, 0.30f, a));
        }
        goldFadeLineTex.Apply();

        goldCenterFadeLineTex = new Texture2D(256, 1, TextureFormat.RGBA32, false);
        goldCenterFadeLineTex.wrapMode = TextureWrapMode.Clamp;
        for (int i = 0; i < 256; i++)
        {
            float u = i / 255f;
            float d = Mathf.Abs(u - 0.5f) * 2f;
            float a = Mathf.Pow(Mathf.Clamp01(1f - d), 1.55f) * 0.94f;
            goldCenterFadeLineTex.SetPixel(i, 0, new Color(0.92f, 0.70f, 0.32f, a));
        }
        goldCenterFadeLineTex.Apply();

        emberDotTex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(15.5f, 15.5f)) / 15.5f;
                float a = Mathf.Clamp01(1f - d);
                emberDotTex.SetPixel(x, y, new Color(1.0f, 0.78f, 0.34f, a * a));
            }
        }
        emberDotTex.Apply();

        aaaBtnNormalTex = MakeCenteredButtonTex(
            new Color(0.06f, 0.08f, 0.12f, 0.74f),
            new Color(0.04f, 0.055f, 0.085f, 0.72f),
            new Color(0.32f, 0.38f, 0.48f, 0.45f),
            new Color(0.62f, 0.52f, 0.32f, 0.45f));
        aaaBtnHoverTex = MakeCenteredButtonTex(
            new Color(0.14f, 0.17f, 0.23f, 0.92f),
            new Color(0.09f, 0.11f, 0.15f, 0.90f),
            new Color(0.86f, 0.66f, 0.30f, 0.88f),
            new Color(0.98f, 0.78f, 0.34f, 0.95f));
        aaaPrimaryNormalTex = MakeCenteredButtonTex(
            new Color(0.72f, 0.43f, 0.12f, 0.94f),
            new Color(0.50f, 0.27f, 0.06f, 0.96f),
            new Color(0.92f, 0.72f, 0.34f, 0.90f),
            new Color(1.0f, 0.86f, 0.42f, 0.95f));
        aaaPrimaryHoverTex = MakeCenteredButtonTex(
            new Color(0.86f, 0.53f, 0.16f, 0.98f),
            new Color(0.62f, 0.34f, 0.08f, 0.98f),
            new Color(1.0f, 0.84f, 0.44f, 1.0f),
            new Color(1.0f, 0.94f, 0.58f, 1.0f));
        aaaDangerHoverTex = MakeCenteredButtonTex(
            new Color(0.52f, 0.14f, 0.13f, 0.94f),
            new Color(0.36f, 0.09f, 0.08f, 0.94f),
            new Color(0.88f, 0.32f, 0.28f, 0.92f),
            new Color(1.0f, 0.42f, 0.36f, 0.95f));
        aaaSaveCardTex = MakeMattePanelTex(
            new Color(0.05f, 0.07f, 0.10f, 0.82f),
            new Color(0.03f, 0.045f, 0.07f, 0.84f),
            new Color(0.78f, 0.60f, 0.28f, 0.55f));

        aaaEyebrowStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            clipping = TextClipping.Overflow
        };
        aaaEyebrowStyle.normal.textColor = new Color(0.88f, 0.72f, 0.40f);

        aaaTitleWhiteStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 52,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = false,
            clipping = TextClipping.Overflow
        };
        aaaTitleWhiteStyle.normal.textColor = new Color(0.97f, 0.95f, 0.91f);

        aaaTitleGoldStyle = new GUIStyle(aaaTitleWhiteStyle);
        aaaTitleGoldStyle.normal.textColor = new Color(0.93f, 0.69f, 0.29f);

        aaaSubtitleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            wordWrap = true,
            alignment = TextAnchor.UpperCenter,
            clipping = TextClipping.Overflow
        };
        aaaSubtitleStyle.normal.textColor = new Color(0.80f, 0.85f, 0.91f);

        aaaMenuPrimaryStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 16,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            padding = new RectOffset(16, 16, 0, 0),
            border = new RectOffset(4, 4, 4, 4)
        };
        aaaMenuPrimaryStyle.normal.background = aaaPrimaryNormalTex;
        aaaMenuPrimaryStyle.hover.background = aaaPrimaryHoverTex;
        aaaMenuPrimaryStyle.active.background = aaaPrimaryHoverTex;
        aaaMenuPrimaryStyle.normal.textColor = new Color(0.99f, 0.97f, 0.92f);
        aaaMenuPrimaryStyle.hover.textColor = Color.white;

        aaaMenuItemStyle = new GUIStyle(aaaMenuPrimaryStyle)
        {
            fontSize = 15
        };
        aaaMenuItemStyle.normal.background = aaaBtnNormalTex;
        aaaMenuItemStyle.hover.background = aaaBtnHoverTex;
        aaaMenuItemStyle.active.background = aaaBtnHoverTex;
        aaaMenuItemStyle.normal.textColor = new Color(0.89f, 0.91f, 0.94f);
        aaaMenuItemStyle.hover.textColor = new Color(1.0f, 0.91f, 0.62f);

        aaaMenuDangerStyle = new GUIStyle(aaaMenuItemStyle);
        aaaMenuDangerStyle.hover.background = aaaDangerHoverTex;
        aaaMenuDangerStyle.active.background = aaaDangerHoverTex;
        aaaMenuDangerStyle.normal.textColor = new Color(0.92f, 0.72f, 0.70f);
        aaaMenuDangerStyle.hover.textColor = Color.white;

        aaaSaveCardStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft,
            richText = true
        };
        aaaSaveCardStyle.normal.textColor = new Color(0.84f, 0.87f, 0.91f);

        aaaVersionStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleRight
        };
        aaaVersionStyle.normal.textColor = new Color(0.62f, 0.68f, 0.75f, 0.85f);

        cardGlassStyle = new GUIStyle();
        cardGlassStyle.normal.background = panelObsidianTex;
        cardGlassStyle.border = new RectOffset(6, 6, 6, 6);

        titleWhiteStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 42,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = false,
            clipping = TextClipping.Overflow
        };
        titleWhiteStyle.normal.textColor = new Color(0.95f, 0.93f, 0.89f);

        titleGoldStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 42,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = false,
            clipping = TextClipping.Overflow
        };
        titleGoldStyle.normal.textColor = new Color(0.89f, 0.66f, 0.30f);

        heroTitleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 26,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        heroTitleStyle.normal.textColor = new Color(0.92f, 0.82f, 0.56f);

        heroBadgeStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        heroBadgeStyle.normal.textColor = new Color(0.78f, 0.66f, 0.44f);

        heroSubStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            wordWrap = true,
            alignment = TextAnchor.UpperCenter
        };
        heroSubStyle.normal.textColor = new Color(0.78f, 0.81f, 0.85f);

        footnoteStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            richText = true
        };
        footnoteStyle.normal.textColor = new Color(0.66f, 0.69f, 0.74f);

        headerTitleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 24,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        headerTitleStyle.normal.textColor = new Color(0.92f, 0.82f, 0.56f);

        sectionStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 15,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        sectionStyle.normal.textColor = new Color(0.88f, 0.74f, 0.44f);

        labelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            richText = true,
            alignment = TextAnchor.MiddleLeft
        };
        labelStyle.normal.textColor = new Color(0.93f, 0.92f, 0.89f);

        valueStyle = new GUIStyle(labelStyle)
        {
            alignment = TextAnchor.MiddleRight
        };
        valueStyle.normal.textColor = new Color(0.89f, 0.68f, 0.34f);

        descStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            wordWrap = true,
            richText = true,
            alignment = TextAnchor.UpperLeft
        };
        descStyle.normal.textColor = new Color(0.75f, 0.79f, 0.84f);

        primaryBtnStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 15,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            border = new RectOffset(6, 4, 4, 4)
        };
        primaryBtnStyle.normal.background = btnPrimaryTex;
        primaryBtnStyle.hover.background = btnPrimaryHoverTex;
        primaryBtnStyle.active.background = btnPrimaryHoverTex;
        primaryBtnStyle.normal.textColor = new Color(0.98f, 0.96f, 0.92f);
        primaryBtnStyle.hover.textColor = Color.white;

        secondaryBtnStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            border = new RectOffset(6, 4, 4, 4)
        };
        secondaryBtnStyle.normal.background = btnSecondaryTex;
        secondaryBtnStyle.hover.background = btnSecondaryHoverTex;
        secondaryBtnStyle.active.background = btnSecondaryHoverTex;
        secondaryBtnStyle.normal.textColor = new Color(0.88f, 0.90f, 0.93f);
        secondaryBtnStyle.hover.textColor = Color.white;

        dangerBtnStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            border = new RectOffset(6, 4, 4, 4)
        };
        dangerBtnStyle.normal.background = btnDangerTex;
        dangerBtnStyle.hover.background = btnDangerHoverTex;
        dangerBtnStyle.active.background = btnDangerHoverTex;
        dangerBtnStyle.normal.textColor = new Color(0.98f, 0.92f, 0.90f);

        mainMenuPrimaryBtnStyle = new GUIStyle(primaryBtnStyle)
        {
            fontSize = 15,
            alignment = TextAnchor.MiddleCenter,
            padding = new RectOffset(12, 12, 0, 0)
        };
        mainMenuSecondaryBtnStyle = new GUIStyle(secondaryBtnStyle)
        {
            fontSize = 14,
            alignment = TextAnchor.MiddleCenter,
            padding = new RectOffset(12, 12, 0, 0)
        };
        mainMenuDangerBtnStyle = new GUIStyle(dangerBtnStyle)
        {
            fontSize = 14,
            alignment = TextAnchor.MiddleCenter,
            padding = new RectOffset(12, 12, 0, 0)
        };

        tabNormalStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            border = new RectOffset(6, 4, 4, 4)
        };
        tabNormalStyle.normal.background = btnSecondaryTex;
        tabNormalStyle.hover.background = btnSecondaryHoverTex;
        tabNormalStyle.normal.textColor = new Color(0.76f, 0.80f, 0.86f);
        tabNormalStyle.hover.textColor = Color.white;

        tabActiveStyle = new GUIStyle(tabNormalStyle);
        tabActiveStyle.normal.background = btnPrimaryTex;
        tabActiveStyle.hover.background = btnPrimaryHoverTex;
        tabActiveStyle.normal.textColor = Color.white;

        choiceNormalStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            border = new RectOffset(6, 4, 4, 4)
        };
        choiceNormalStyle.normal.background = btnSecondaryTex;
        choiceNormalStyle.hover.background = btnSecondaryHoverTex;
        choiceNormalStyle.normal.textColor = new Color(0.78f, 0.82f, 0.87f);

        choiceActiveStyle = new GUIStyle(choiceNormalStyle);
        choiceActiveStyle.normal.background = btnPrimaryTex;
        choiceActiveStyle.hover.background = btnPrimaryHoverTex;
        choiceActiveStyle.normal.textColor = Color.white;

        keycapStyle = new GUIStyle(GUI.skin.box)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            border = new RectOffset(3, 3, 3, 3)
        };
        keycapStyle.normal.background = keycapBgTex;
        keycapStyle.normal.textColor = new Color(0.92f, 0.78f, 0.44f);

        keycapDescStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        keycapDescStyle.normal.textColor = new Color(0.89f, 0.90f, 0.92f);

    }

    private float DrawStyledSlider(Rect r, float value, float min, float max)
    {
        float ratio = Mathf.InverseLerp(min, max, value);
        float trackH = 6f;
        Rect trackRect = new Rect(r.x, r.y + (r.height - trackH) * 0.5f, r.width, trackH);

        GUI.DrawTexture(trackRect, sliderTrackTex ?? Texture2D.blackTexture);
        if (ratio > 0.005f)
        {
            GUI.DrawTexture(new Rect(trackRect.x, trackRect.y, trackRect.width * ratio, trackRect.height), sliderFillTex ?? glowGoldTex);
        }

        float thumbX = trackRect.x + trackRect.width * ratio - 5f;
        Rect thumbRect = new Rect(Mathf.Clamp(thumbX, r.x, r.xMax - 10f), r.y + 2f, 10f, r.height - 4f);
        GUI.DrawTexture(thumbRect, sliderThumbTex ?? whiteTintTex);

        if (invisibleSliderStyle == null) invisibleSliderStyle = new GUIStyle();
        return GUI.HorizontalSlider(r, value, min, max, invisibleSliderStyle, invisibleSliderStyle);
    }

    private void DrawFullBackdrop(bool vivid)
    {
        Rect full = new Rect(0f, 0f, Screen.width, Screen.height);
        GUI.DrawTexture(full, solidDarkTex);

        if (wallpaperTex != null)
        {
            Color prev = GUI.color;
            GUI.color = vivid ? new Color(0.96f, 0.96f, 0.98f, 1f) : new Color(0.55f, 0.58f, 0.64f, 1.0f);
            if (vivid)
            {
                // Mashhur o'yinlardagidek mayin jonli kamera nafas olish harakati (Ken Burns slow pan/zoom):
                float t = Time.unscaledTime;
                float z = 1.045f + 0.025f * Mathf.Sin(t * 0.22f);
                float zw = full.width * z;
                float zh = full.height * z;
                float panX = Mathf.Sin(t * 0.14f) * (zw - full.width) * 0.35f;
                float panY = Mathf.Cos(t * 0.11f) * (zh - full.height) * 0.35f;
                Rect animRect = new Rect((full.width - zw) * 0.5f + panX, (full.height - zh) * 0.5f + panY, zw, zh);
                GUI.DrawTexture(animRect, wallpaperTex, ScaleMode.ScaleAndCrop, false);
            }
            else
            {
                GUI.DrawTexture(full, wallpaperTex, ScaleMode.ScaleAndCrop, false);
            }
            GUI.color = prev;
        }

        if (topBottomVignetteTex != null)
        {
            GUI.DrawTexture(full, topBottomVignetteTex, ScaleMode.StretchToFill, true);
        }
        if (vignetteTex != null)
        {
            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.55f);
            GUI.DrawTexture(full, vignetteTex, ScaleMode.StretchToFill, true);
            GUI.color = prev;
        }

        if (Mathf.Abs(screenBrightness - 1.0f) > 0.02f)
        {
            Color prev = GUI.color;
            if (screenBrightness > 1.0f)
            {
                GUI.color = new Color(1f, 1f, 1f, (screenBrightness - 1.0f) * 0.35f);
                GUI.DrawTexture(full, whiteTintTex);
            }
            else
            {
                GUI.color = new Color(0f, 0f, 0f, (1.0f - screenBrightness) * 0.50f);
                GUI.DrawTexture(full, blackTintTex);
            }
            GUI.color = prev;
        }
    }

    void OnGUI()
    {
        if (currentState == MenuState.Playing)
        {
            if (Mathf.Abs(screenBrightness - 1.0f) > 0.02f)
            {
                EnsureStyles();
                Rect full = new Rect(0f, 0f, Screen.width, Screen.height);
                Color prev = GUI.color;
                if (screenBrightness > 1.0f)
                {
                    GUI.color = new Color(1f, 1f, 1f, (screenBrightness - 1.0f) * 0.35f);
                    GUI.DrawTexture(full, whiteTintTex);
                }
                else
                {
                    GUI.color = new Color(0f, 0f, 0f, (1.0f - screenBrightness) * 0.50f);
                    GUI.DrawTexture(full, blackTintTex);
                }
                GUI.color = prev;
            }
            return;
        }

        EnsureStyles();
        GUI.depth = -100;

        switch (currentState)
        {
            case MenuState.MainMenu:
                DrawMainMenu();
                break;
            case MenuState.Paused:
                DrawPauseMenu();
                break;
            case MenuState.Settings:
                DrawSettingsMenu();
                break;
            case MenuState.GameOver:
                DrawGameOverMenu();
                break;
            case MenuState.DemoComplete:
                DrawDemoCompleteMenu();
                break;
        }
    }

    // =========================================================================
    // 1. ASOSIY MENYU — HAR DOIM EKRAN MARKAZIDA TURUVCHI SIMMETRIK AAA KOMPOZITSIYA
    // =========================================================================
    private void DrawMainMenu()
    {
        DrawFullBackdrop(true);

        float W = Screen.width;
        float H = Screen.height;

        // Markazda yumshoq radial fon qoraytirgich (orqa manzara, kema va tog'lar atrofda chiroyli ko'rinib turadi):
        if (centerRadialScrimTex != null)
        {
            GUI.DrawTexture(new Rect(0f, 0f, W, H), centerRadialScrimTex, ScaleMode.StretchToFill, true);
        }

        // Havoda sekin suzib yuruvchi iliq olov uchqunlari (Atmospheric Embers):
        if (emberDotTex != null)
        {
            float t = Time.unscaledTime;
            Color prev = GUI.color;
            for (int i = 0; i < 22; i++)
            {
                float seed = i * 1.731f;
                float prog = Mathf.Repeat(t * (0.045f + (i % 5) * 0.012f) + seed, 1.0f);
                float ex = ((i * 0.047f) % 0.95f) * W + Mathf.Sin(t * 0.8f + seed * 3f) * 24f;
                float ey = (1.0f - prog) * H;
                float sz = 4f + (i % 4) * 2.5f;
                float alpha = Mathf.Sin(prog * Mathf.PI) * (0.28f + (i % 3) * 0.14f);
                GUI.color = new Color(1.0f, 0.74f + (i % 3) * 0.08f, 0.30f, alpha);
                GUI.DrawTexture(new Rect(ex, ey, sz, sz), emberDotTex, ScaleMode.ScaleToFit, true);
            }
            GUI.color = prev;
        }

        // O'ng yuqori burchakda tezkor til almashtirish tugmalari (UZ / EN / RU):
        float lPillW = 58f;
        float lGap = 6f;
        float lStartX = Mathf.Max(16f, W - (lPillW * 3f + lGap * 2f) - 24f);
        GameLanguage curLang = Loc.CurrentLanguage;
        GUIStyle lAct = choiceActiveStyle ?? aaaMenuPrimaryStyle;
        GUIStyle lNorm = choiceNormalStyle ?? aaaMenuItemStyle;
        if (GUI.Button(new Rect(lStartX, 20f, lPillW, 28f), "UZ", curLang == GameLanguage.Uzbek ? lAct : lNorm))
        {
            if (curLang != GameLanguage.Uzbek) PlayUiClick();
            Loc.SetLanguage(GameLanguage.Uzbek);
        }
        if (GUI.Button(new Rect(lStartX + lPillW + lGap, 20f, lPillW, 28f), "EN", curLang == GameLanguage.English ? lAct : lNorm))
        {
            if (curLang != GameLanguage.English) PlayUiClick();
            Loc.SetLanguage(GameLanguage.English);
        }
        if (GUI.Button(new Rect(lStartX + (lPillW + lGap) * 2f, 20f, lPillW, 28f), "RU", curLang == GameLanguage.Russian ? lAct : lNorm))
        {
            if (curLang != GameLanguage.Russian) PlayUiClick();
            Loc.SetLanguage(GameLanguage.Russian);
        }

        float colW = Mathf.Min(W - 48f, Mathf.Clamp(W * 0.28f, 300f, 380f));
        float colX = (W - colW) * 0.5f;

        bool hasSave = IslandSaveSystem.HasSavedGame();
        float btnH = Mathf.Clamp(H * 0.068f, 44f, 52f);
        float btnGap = 12f;

        int btnCount = hasSave ? 4 : 3;
        float bodyH = showConfirmNewGame ? 224f : (btnCount * btnH + (btnCount - 1) * btnGap);
        float startY = Mathf.Clamp((H - bodyH) * 0.5f, 64f, Mathf.Max(64f, H - bodyH - 24f));
        float curY = startY;

        // Markazda faqat toza menyu tugmalari (yuqorida ortiqcha yozuvlarsiz!):
        if (showConfirmNewGame)
        {
            GUI.DrawTexture(new Rect(colX - 10f, curY - 10f, colW + 20f, 224f), aaaSaveCardTex ?? panelObsidianTex);

            GUI.Label(new Rect(colX + 4f, curY, colW - 8f, 24f),
                Loc.T("YANGI O'YINNI BOSHLASH", "START NEW GAME", "НАЧАТЬ НОВУЮ ИГРУ"),
                sectionStyle);
            curY += 28f;

            string saveDate = IslandSaveSystem.GetSaveDateString();
            string saveSummary = IslandSaveSystem.GetShortSummary();
            string msg = Loc.T(
                $"Avvalgi saqlash ({saveDate}): <color=#E2A84B>{saveSummary}</color>\n\nBarcha avvalgi natijalar o'chiriladi. Rostdan ham boshidan boshlaysizmi?",
                $"Previous save ({saveDate}): <color=#E2A84B>{saveSummary}</color>\n\nAll previous progress will be erased. Start over?",
                $"Предыдущее сохранение ({saveDate}): <color=#E2A84B>{saveSummary}</color>\n\nВесь прошлый прогресс будет удалён. Начать заново?");
            GUI.Label(new Rect(colX + 4f, curY, colW - 8f, 76f), msg, descStyle);
            curY += 80f;

            if (GUI.Button(new Rect(colX + 4f, curY, colW - 8f, 38f),
                Loc.T("HA, BOSHIDAN BOSHLASH", "YES, START NEW GAME", "ДА, НАЧАТЬ ЗАНОВО"), dangerBtnStyle))
            {
                PlayUiClick();
                showConfirmNewGame = false;
                IslandSaveSystem.StartNewGame();
            }
            curY += 44f;

            if (GUI.Button(new Rect(colX + 4f, curY, colW - 8f, 36f),
                Loc.T("BEKOR QILISH", "CANCEL", "ОТМЕНА"), aaaMenuItemStyle))
            {
                PlayUiClick();
                showConfirmNewGame = false;
            }
        }
        else
        {
            if (hasSave)
            {
                if (GUI.Button(new Rect(colX, curY, colW, btnH),
                    Loc.T("▶  DAVOM ETTIRISH", "▶  CONTINUE", "▶  ПРОДОЛЖИТЬ"), aaaMenuPrimaryStyle))
                {
                    PlayUiClick();
                    if (IslandRealismEnhancer.Instance != null) IslandRealismEnhancer.Instance.EnsureInitializedNow();
                    IslandStoneDistributionSystem.EnsureDistributedNow();
                    IslandSaveSystem.LoadGame();
                }
                curY += btnH + btnGap;

                if (GUI.Button(new Rect(colX, curY, colW, btnH),
                    Loc.T("•  BOSHIDAN O'YNASH", "•  NEW GAME", "•  НОВАЯ ИГРА"), aaaMenuItemStyle))
                {
                    PlayUiClick();
                    showConfirmNewGame = true;
                }
                curY += btnH + btnGap;
            }
            else
            {
                if (GUI.Button(new Rect(colX, curY, colW, btnH),
                    Loc.T("▶  O'YNASH", "▶  PLAY", "▶  ИГРАТЬ"), aaaMenuPrimaryStyle))
                {
                    PlayUiClick();
                    IslandSaveSystem.StartNewGame();
                }
                curY += btnH + btnGap;
            }

            if (GUI.Button(new Rect(colX, curY, colW, btnH),
                Loc.T("•  SOZLAMALAR", "•  SETTINGS", "•  НАСТРОЙКИ"), aaaMenuItemStyle))
            {
                PlayUiClick();
                OpenSettings(MenuState.MainMenu, SettingsTab.Graphics);
            }
            curY += btnH + btnGap;

            if (GUI.Button(new Rect(colX, curY, colW, btnH),
                Loc.T("✕  CHIQISH", "✕  QUIT", "✕  ВЫХОД"), aaaMenuDangerStyle))
            {
                PlayUiClick();
                QuitGame(false);
            }
        }

        // Kirishda qora ekrandan yumshoq ochilish (AAA cinematic fade-in):
        float fadeAlpha = 1f - Mathf.Clamp01((Time.unscaledTime - mainMenuOpenUnscaledTime) / 0.85f);
        if (fadeAlpha > 0.005f && blackTintTex != null)
        {
            Color prevCol = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, fadeAlpha);
            GUI.DrawTexture(new Rect(0f, 0f, W, H), blackTintTex);
            GUI.color = prevCol;
        }
    }

    // =========================================================================
    // 2. PAUZA MENYUSI ([ESC])
    // =========================================================================
    private void DrawPauseMenu()
    {
        DrawFullBackdrop(false);

        float W = Screen.width;
        float H = Screen.height;
        float w = Mathf.Min(W - 24f, Mathf.Clamp(W * 0.34f, 350f, 430f));
        float h = Mathf.Min(H - 24f, Mathf.Clamp(H * 0.72f, 380f, 450f));
        Rect box = new Rect((W - w) * 0.5f, (H - h) * 0.5f, w, h);

        GUI.DrawTexture(box, panelObsidianTex);

        if (centerTitleStyle == null) centerTitleStyle = new GUIStyle(headerTitleStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 22 };

        if (pendingExitAction != 0)
        {
            GUI.Label(new Rect(box.x + 20f, box.y + 20f, w - 40f, 30f),
                Loc.T("O'YINNI SAQLASH", "SAVE GAME", "СОХРАНИТЬ ИГРУ"),
                centerTitleStyle);
            GUI.DrawTexture(new Rect(box.x + 36f, box.y + 56f, w - 72f, 1.5f), glowGoldTex);

            float bxExit = box.x + 28f;
            float bwExit = w - 56f;
            GUI.Label(new Rect(bxExit, box.y + 72f, bwExit, 78f),
                Loc.T(
                    "Chiqishdan oldin o'yin holatini saqlaysizmi?\nSaqlasangiz, keyingi kirishda 'Davom ettirish' chiqadi.",
                    "Save your progress before exiting?\nIf saved, 'Continue' will appear next time you play.",
                    "Сохранить прогресс перед выходом?\nПосле сохранения при следующем входе появится «Продолжить»."
                ), descStyle);

            float ey = box.y + 162f;
            if (GUI.Button(new Rect(bxExit, ey, bwExit, 44f),
                Loc.T("O'YINNI SAQLASH VA CHIQISH", "SAVE & EXIT", "СОХРАНИТЬ И ВЫЙТИ"), primaryBtnStyle))
            {
                PlayUiClick();
                int action = pendingExitAction;
                pendingExitAction = 0;
                IslandSaveSystem.SaveGame(true);
                if (action == 1) SetMenuState(MenuState.MainMenu);
                else QuitGame(false);
            }
            ey += 54f;

            if (GUI.Button(new Rect(bxExit, ey, bwExit, 42f),
                Loc.T("SAQLAMASDAN CHIQISH", "EXIT WITHOUT SAVING", "ВЫЙТИ БЕЗ СОХРАНЕНИЯ"), secondaryBtnStyle))
            {
                PlayUiClick();
                int action = pendingExitAction;
                pendingExitAction = 0;
                if (action == 1) SetMenuState(MenuState.MainMenu);
                else QuitGame(false);
            }
            ey += 52f;

            if (GUI.Button(new Rect(bxExit, ey, bwExit, 40f),
                Loc.T("BEKOR QILISH", "CANCEL", "ОТМЕНА"), dangerBtnStyle))
            {
                PlayUiClick();
                pendingExitAction = 0;
            }
            return;
        }

        GUI.Label(new Rect(box.x + 20f, box.y + 18f, w - 40f, 28f),
            Loc.T("O'YIN TO'XTATILDI", "GAME PAUSED", "ИГРА НА ПАУЗЕ"),
            centerTitleStyle);
        GUI.DrawTexture(new Rect(box.x + 36f, box.y + 52f, w - 72f, 1.5f), glowGoldTex);

        float bx = box.x + 28f;
        float bw = w - 56f;
        float y = box.y + 68f;
        float remainingH = (box.yMax - 24f) - y;
        float btnH = Mathf.Clamp(remainingH / 5.4f, 36f, 44f);
        float btnGap = Mathf.Clamp((remainingH - (btnH * 5f)) / 4f, 6f, 10f);

        if (GUI.Button(new Rect(bx, y, bw, btnH), Loc.T("DAVOM ETISH", "RESUME", "ПРОДОЛЖИТЬ"), primaryBtnStyle))
        {
            PlayUiClick();
            SetMenuState(MenuState.Playing);
        }
        y += btnH + btnGap;

        if (GUI.Button(new Rect(bx, y, bw, btnH), Loc.T("O'YINNI SAQLASH", "SAVE GAME", "СОХРАНИТЬ ИГРУ"), secondaryBtnStyle))
        {
            PlayUiClick();
            IslandSaveSystem.SaveGame(true);
        }
        y += btnH + btnGap;

        if (GUI.Button(new Rect(bx, y, bw, btnH), Loc.T("SOZLAMALAR VA TIL", "SETTINGS & LANGUAGE", "НАСТРОЙКИ И ЯЗЫК"), secondaryBtnStyle))
        {
            PlayUiClick();
            OpenSettings(MenuState.Paused, SettingsTab.Graphics);
        }
        y += btnH + btnGap;

        if (GUI.Button(new Rect(bx, y, bw, btnH), Loc.T("BOSHIDAN BOSHLASH", "RESTART", "НАЧАТЬ ЗАНОВО"), secondaryBtnStyle))
        {
            PlayUiClick();
            IslandSaveSystem.StartNewGame();
        }
        y += btnH + btnGap;

        float halfW = (bw - 10f) * 0.5f;
        if (GUI.Button(new Rect(bx, y, halfW, btnH), Loc.T("ASOSIY MENYU", "MAIN MENU", "ГЛАВНОЕ МЕНЮ"), secondaryBtnStyle))
        {
            PlayUiClick();
            pendingExitAction = 1;
        }
        if (GUI.Button(new Rect(bx + halfW + 10f, y, halfW, btnH), Loc.T("CHIQISH", "QUIT", "ВЫХОД"), dangerBtnStyle))
        {
            PlayUiClick();
            pendingExitAction = 2;
        }
    }

    // =========================================================================
    // 3. SOZLAMALAR MENYUSI (GRAFIKA, TIL, OVOZ/MUSIQA, BOSHQARUV)
    // =========================================================================
    private void DrawSettingsMenu()
    {
        DrawFullBackdrop(false);

        float W = Screen.width;
        float H = Screen.height;
        float panelW = Mathf.Min(W - 24f, Mathf.Clamp(W * 0.84f, 640f, 920f));
        float panelH = Mathf.Min(H - 24f, Mathf.Clamp(H * 0.88f, 480f, 620f));
        Rect frame = new Rect((W - panelW) * 0.5f, (H - panelH) * 0.5f, panelW, panelH);

        GUI.DrawTexture(frame, panelObsidianTex);

        GUI.Label(new Rect(frame.x + 24f, frame.y + 14f, 360f, 30f),
            Loc.T("O'YIN SOZLAMALARI", "GAME SETTINGS", "НАСТРОЙКИ ИГРЫ"),
            headerTitleStyle);
        if (GUI.Button(new Rect(frame.xMax - 170f, frame.y + 12f, 146f, 32f),
            Loc.T("ORQAGA  [ESC]", "BACK  [ESC]", "НАЗАД  [ESC]"), secondaryBtnStyle))
        {
            ApplyAllSettings();
            SaveAllSettings();
            SetMenuState(stateBeforeSettings);
        }

        float tabY = frame.y + 50f;
        float tabGap = 10f;
        int tabCount = 3;
        float tabW = (frame.width - 48f - tabGap * (tabCount - 1)) / (float)tabCount;
        for (int i = 0; i < tabCount; i++)
        {
            Rect tr = new Rect(frame.x + 24f + i * (tabW + tabGap), tabY, tabW, 34f);
            bool sel = ((int)activeTab == i);
            if (GUI.Button(tr, GetTabName(i), sel ? tabActiveStyle : tabNormalStyle))
            {
                activeTab = (SettingsTab)i;
            }
            if (sel && glowGoldTex != null)
            {
                GUI.DrawTexture(new Rect(tr.x + 4f, tr.yMax - 2f, tr.width - 8f, 2f), glowGoldTex);
            }
        }

        float contentY = tabY + 42f;
        float footerY = frame.yMax - 50f;
        Rect area = new Rect(frame.x + 24f, contentY, frame.width - 48f, Mathf.Max(180f, (footerY - 10f) - contentY));

        try
        {
            switch (activeTab)
            {
                case SettingsTab.Graphics:
                    DrawGraphicsTab(area);
                    break;
                case SettingsTab.Audio:
                    DrawAudioTab(area);
                    break;
                case SettingsTab.Controls:
                    DrawControlsTab(area);
                    break;
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning("[SettingsMenu] Tab rendering xatolik: " + ex.Message);
        }

        float btnW = 216f;
        if (GUI.Button(new Rect(frame.x + 24f, footerY, btnW, 36f),
            Loc.T("SAQLASH VA QAYTISH", "SAVE & BACK", "СОХРАНИТЬ И НАЗАД"), primaryBtnStyle))
        {
            ApplyAllSettings();
            SaveAllSettings();
            SetMenuState(stateBeforeSettings);
        }

        if (GUI.Button(new Rect(frame.x + 24f + btnW + 12f, footerY, 206f, 36f),
            Loc.T("STANDART HOLAT", "RESET DEFAULTS", "СБРОС ПО УМОЛЧ."), secondaryBtnStyle))
        {
            ResetSettingsToDefaults();
        }

        if (stateBeforeSettings == MenuState.Paused)
        {
            if (GUI.Button(new Rect(frame.xMax - 220f, footerY, 196f, 36f),
                Loc.T("O'YINGA QAYTISH", "RETURN TO GAME", "ВЕРНУТЬСЯ В ИГРУ"), secondaryBtnStyle))
            {
                ApplyAllSettings();
                SaveAllSettings();
                SetMenuState(MenuState.Playing);
            }
        }
    }

    // --- 1. GRAFIKA & TIL ---
    private void DrawGraphicsTab(Rect area)
    {
        GUIStyle lbl = labelStyle ?? GUI.skin.label;
        GUIStyle val = valueStyle ?? GUI.skin.label;
        GUIStyle btnSec = secondaryBtnStyle ?? GUI.skin.button;
        GUIStyle btnChoNorm = choiceNormalStyle ?? GUI.skin.button;
        GUIStyle btnChoAct = choiceActiveStyle ?? GUI.skin.button;
        GUIStyle dsc = descStyle ?? GUI.skin.label;
        GUIStyle sec = sectionStyle ?? GUI.skin.label;

        float gap = 16f;
        float colRightW = Mathf.Clamp(area.width * 0.38f, 250f, 320f);
        float colLeftW = area.width - colRightW - gap;

        Rect leftBox = new Rect(area.x, area.y, colLeftW, area.height);
        GUI.DrawTexture(leftBox, panelObsidianTex);

        float x = leftBox.x + 18f;
        float w = leftBox.width - 36f;
        float y = leftBox.y + 8f;
        bool compact = area.height < 395f;
        float btnH = compact ? 25f : 28f;
        float rowGap = compact ? 29f : 34f;
        float lblStep = compact ? 18f : 20f;

        if (availableResolutions.Count == 0) BuildResolutionListAndRestore();

        // 1. Til tanlash (Language Selector):
        GUI.Label(new Rect(x, y, w, 18f), Loc.T("O'yin Tili (Language / Язык)", "Language (Til / Язык)", "Язык игры (Language)"), lbl);
        y += lblStep;
        float bwLang = (w - 12f) / 3f;
        if (GUI.Button(new Rect(x, y, bwLang, btnH), "O'ZBEKCHA", Loc.CurrentLanguage == GameLanguage.Uzbek ? btnChoAct : btnChoNorm))
            Loc.SetLanguage(GameLanguage.Uzbek);
        if (GUI.Button(new Rect(x + bwLang + 6f, y, bwLang, btnH), "ENGLISH", Loc.CurrentLanguage == GameLanguage.English ? btnChoAct : btnChoNorm))
            Loc.SetLanguage(GameLanguage.English);
        if (GUI.Button(new Rect(x + (bwLang + 6f) * 2f, y, bwLang, btnH), "РУССКИЙ", Loc.CurrentLanguage == GameLanguage.Russian ? btnChoAct : btnChoNorm))
            Loc.SetLanguage(GameLanguage.Russian);
        y += rowGap;

        // 2. Grafika Sifati Preseti:
        GUI.Label(new Rect(x, y, w, 18f), Loc.T("Grafika Sifati Preseti", "Graphics Quality Preset", "Качество графики"), lbl);
        y += lblStep;
        float bw3 = (w - 12f) / 3f;
        string[] gfxLabels = new string[]
        {
            Loc.T("TEZ", "FAST", "БЫСТРО"),
            Loc.T("STANDART", "STANDARD", "СТАНДАРТ"),
            "ULTRA"
        };
        for (int i = 0; i < 3; i++)
        {
            if (GUI.Button(new Rect(x + i * (bw3 + 6f), y, bw3, btnH), gfxLabels[i], graphicsPreset == i ? btnChoAct : btnChoNorm))
            {
                graphicsPreset = i;
                ApplyAllSettings();
                SaveAllSettings();
            }
        }
        y += rowGap;

        // 3. Ekran O'lchami (Screen.resolutions):
        selectedResolutionIdx = Mathf.Clamp(selectedResolutionIdx, 0, Mathf.Max(0, availableResolutions.Count - 1));
        Vector2Int curRes = availableResolutions.Count > 0 ? availableResolutions[selectedResolutionIdx] : new Vector2Int(Screen.width, Screen.height);
        GUI.Label(new Rect(x, y, w * 0.46f, btnH), Loc.T("Ekran O'lchami", "Resolution", "Разрешение экрана"), lbl);
        float resCtrlX = x + w * 0.46f;
        float resCtrlW = w * 0.54f;
        float arrowW = 36f;
        if (GUI.Button(new Rect(resCtrlX, y, arrowW, btnH), "◀", btnSec))
        {
            selectedResolutionIdx = (selectedResolutionIdx - 1 + availableResolutions.Count) % availableResolutions.Count;
            ApplySelectedResolution();
            SaveAllSettings();
        }
        GUI.Box(new Rect(resCtrlX + arrowW + 4f, y, resCtrlW - (arrowW * 2f + 8f), btnH), $"{curRes.x} × {curRes.y}", btnChoAct);
        if (GUI.Button(new Rect(resCtrlX + resCtrlW - arrowW, y, arrowW, btnH), "▶", btnSec))
        {
            selectedResolutionIdx = (selectedResolutionIdx + 1) % availableResolutions.Count;
            ApplySelectedResolution();
            SaveAllSettings();
        }
        y += rowGap;

        // 4. Ekran Rejimi + VSync (yonma-yon):
        float leftHalfW = (w - 14f) * 0.56f;
        float rightHalfW = (w - 14f) * 0.44f;
        float rightHalfX = x + leftHalfW + 14f;

        GUI.Label(new Rect(x, y, leftHalfW, 18f), Loc.T("Ekran Rejimi", "Display Mode", "Режим экрана"), lbl);
        GUI.Label(new Rect(rightHalfX, y, rightHalfW, 18f), Loc.T("Vertikal Sinx. (VSync)", "VSync", "Вертик. синхр. (VSync)"), lbl);
        y += lblStep;

        float dmW = (leftHalfW - 6f) * 0.5f;
        if (GUI.Button(new Rect(x, y, dmW, btnH), Loc.T("TO'LIQ EKRAN", "FULLSCREEN", "ПОЛНЫЙ"), isFullscreenPref ? btnChoAct : btnChoNorm))
        {
            isFullscreenPref = true;
            ApplySelectedResolution();
            SaveAllSettings();
        }
        if (GUI.Button(new Rect(x + dmW + 6f, y, dmW, btnH), Loc.T("OYNA", "WINDOWED", "В ОКНЕ"), !isFullscreenPref ? btnChoAct : btnChoNorm))
        {
            isFullscreenPref = false;
            ApplySelectedResolution();
            SaveAllSettings();
        }

        float vsW = (rightHalfW - 6f) * 0.5f;
        if (GUI.Button(new Rect(rightHalfX, y, vsW, btnH), Loc.T("O'CHIQ", "OFF", "ВЫКЛ"), vSyncMode == 0 ? btnChoAct : btnChoNorm))
        {
            vSyncMode = 0;
            ApplyAllSettings();
            SaveAllSettings();
        }
        if (GUI.Button(new Rect(rightHalfX + vsW + 6f, y, vsW, btnH), Loc.T("YOQIQ", "ON", "ВКЛ"), vSyncMode == 1 ? btnChoAct : btnChoNorm))
        {
            vSyncMode = 1;
            ApplyAllSettings();
            SaveAllSettings();
        }
        y += rowGap;

        // 5. Kadr Cheklovi (FPS Limit: 30 / 60 / 120 / Cheklovsiz):
        GUI.Label(new Rect(x, y, w, 18f), Loc.T("Kadrlar Tezligi Cheklovi (FPS Limit)", "Frame Rate Limit (FPS)", "Ограничение частоты кадров (FPS)"), lbl);
        y += lblStep;
        float bw4 = (w - 18f) / 4f;
        string[] fpsLabels = new string[]
        {
            "30 FPS",
            "60 FPS",
            "120 FPS",
            Loc.T("CHEKLOVSIZ", "UNLIMITED", "БЕЗ ЛИМИТА")
        };
        for (int i = 0; i < 4; i++)
        {
            if (GUI.Button(new Rect(x + i * (bw4 + 6f), y, bw4, btnH), fpsLabels[i], fpsLimitIdx == i ? btnChoAct : btnChoNorm))
            {
                fpsLimitIdx = i;
                ApplyAllSettings();
                SaveAllSettings();
            }
        }
        y += rowGap;

        // 6. Ekran Yorqinligi:
        GUI.Label(new Rect(x, y, w * 0.55f, 18f), Loc.T("Ekran Yorqinligi", "Screen Brightness", "Яркость экрана"), lbl);
        GUI.Label(new Rect(x + w * 0.55f, y, w * 0.20f, 18f), $"{Mathf.RoundToInt(screenBrightness * 100f)}%", val);
        if (GUI.Button(new Rect(x + w * 0.77f, y - 2f, 30f, 20f), "-", btnSec))
        {
            screenBrightness = Mathf.Clamp(screenBrightness - 0.05f, 0.70f, 1.30f);
            SaveAllSettings();
        }
        if (GUI.Button(new Rect(x + w * 0.77f + 34f, y - 2f, 30f, 20f), "+", btnSec))
        {
            screenBrightness = Mathf.Clamp(screenBrightness + 0.05f, 0.70f, 1.30f);
            SaveAllSettings();
        }
        y += 20f;

        float newBrt = DrawStyledSlider(new Rect(x, y, w, 14f), screenBrightness, 0.70f, 1.30f);
        if (!Mathf.Approximately(newBrt, screenBrightness)) screenBrightness = newBrt;
        y += 18f;

        string distText = graphicsPreset == 0 ? "1400m" : (graphicsPreset == 1 ? "2000m" : Loc.T("2800m", "2800m", "2800м"));
        string soyaText = graphicsPreset == 0
            ? Loc.T("Tezkor", "Fast", "Быстрые")
            : (graphicsPreset == 1 ? Loc.T("Mayin Soya", "Soft Shadows", "Мягкие") : "Ultra 4K + SMAA");
        string fpsCapText = vSyncMode == 1 ? "VSync" : fpsLabels[Mathf.Clamp(fpsLimitIdx, 0, 3)];
        if (y + 20f <= leftBox.yMax - 4f)
        {
            GUI.Label(new Rect(x, y, w, 20f),
                Loc.T($"Ko'rish: <color=#8ED882>{distText}</color>  •  Kadr: <color=#E2A84B>{fpsCapText}</color>  •  Soya: <color=#7EC8E3>{soyaText}</color>",
                      $"Draw: <color=#8ED882>{distText}</color>  •  Cap: <color=#E2A84B>{fpsCapText}</color>  •  Shadows: <color=#7EC8E3>{soyaText}</color>",
                      $"Дальность: <color=#8ED882>{distText}</color>  •  <color=#E2A84B>{fpsCapText}</color>  •  Тени: <color=#7EC8E3>{soyaText}</color>"),
                dsc);
        }

        // O'ng Ustun: Jonli Tasvir Prevyusi
        Rect rightBox = new Rect(area.x + colLeftW + gap, area.y, colRightW, area.height);
        GUI.DrawTexture(rightBox, panelObsidianTex);

        GUI.Label(new Rect(rightBox.x + 14f, rightBox.y + 12f, rightBox.width - 28f, 22f),
            Loc.T("TASVIR PREVYUSI", "IMAGE PREVIEW", "ПРЕДПРОСМОТР"), sec);

        float prevH = Mathf.Clamp(rightBox.height * 0.38f, 78f, 124f);
        Rect prevRect = new Rect(rightBox.x + 14f, rightBox.y + 38f, rightBox.width - 28f, prevH);
        if (wallpaperTex != null)
        {
            Color prev = GUI.color;
            if (Mathf.Abs(screenBrightness - 1.0f) > 0.02f)
            {
                float dim = screenBrightness;
                GUI.color = new Color(dim, dim, dim, 1f);
            }
            GUI.DrawTexture(prevRect, wallpaperTex, ScaleMode.ScaleAndCrop, true);
            GUI.color = prev;

            if (glowGoldTex != null)
            {
                GUI.DrawTexture(new Rect(prevRect.x, prevRect.y, prevRect.width, 1.5f), glowGoldTex);
                GUI.DrawTexture(new Rect(prevRect.x, prevRect.yMax - 1.5f, prevRect.width, 1.5f), glowGoldTex);
            }
        }

        float infoY = prevRect.yMax + 10f;
        string presetName = graphicsPreset == 0 ? Loc.T("TEZ", "FAST", "БЫСТРО") : (graphicsPreset == 1 ? Loc.T("STANDART", "STANDARD", "СТАНДАРТ") : "ULTRA");
        string vsTxt = vSyncMode == 1 ? Loc.T("Yoqiq", "On", "Вкл") : Loc.T("O'chiq", "Off", "Выкл");
        GUI.Label(new Rect(rightBox.x + 14f, infoY, rightBox.width - 28f, 20f),
            $"{Loc.T("Sifat:", "Quality:", "Качество:")} <color=#E2A84B>{presetName}</color>  •  <color=#7EC8E3>{curRes.x}×{curRes.y}</color>", lbl);
        GUI.Label(new Rect(rightBox.x + 14f, infoY + 21f, rightBox.width - 28f, 20f),
            $"FPS: <color=#8ED882>{fpsLabels[Mathf.Clamp(fpsLimitIdx, 0, 3)]}</color>  •  VSync: <color=#E2A84B>{vsTxt}</color>", lbl);
        GUI.Label(new Rect(rightBox.x + 14f, infoY + 42f, rightBox.width - 28f, 20f),
            $"{Loc.T("Yorqinlik:", "Brightness:", "Яркость:")} <color=#8ED882>{Mathf.RoundToInt(screenBrightness * 100f)}%</color>", lbl);
        string presetDetail = graphicsPreset == 0
            ? Loc.T("TEZ: Kuchsiz noutbuklar uchun yengil soyalar va yuqori FPS.", "FAST: Lightweight shadows and high FPS for laptops.", "БЫСТРО: Лёгкие тени и высокий FPS для слабых ПК.")
            : (graphicsPreset == 1
                ? Loc.T("STANDART: Tiniq tasvir, mayin soyalar va silliq muvozanat.", "STANDARD: Sharp image, soft shadows, and balanced visuals.", "СТАНДАРТ: Чёткая картинка, мягкие тени и хороший баланс.")
                : Loc.T("ULTRA: Yuqori aniqlikdagi relyef, SMAA silliqlash va 4-kaskadli soyalar.", "ULTRA: High-precision terrain, SMAA anti-aliasing, and 4-cascade shadows.", "ULTRA: Чёткий рельеф, сглаживание SMAA и 4-каскадные тени."));
        GUI.Label(new Rect(rightBox.x + 14f, infoY + 64f, rightBox.width - 28f, 68f), presetDetail, dsc);
    }

    // --- 2. OVOZ & MUSIQA ---
    private void DrawAudioTab(Rect area)
    {
        GUIStyle lbl = labelStyle ?? GUI.skin.label;
        GUIStyle val = valueStyle ?? GUI.skin.label;
        GUIStyle btnSec = secondaryBtnStyle ?? GUI.skin.button;

        GUI.DrawTexture(area, panelObsidianTex);

        float x = area.x + 28f;
        float w = area.width - 56f;
        float y = area.y + 14f;

        // 1. Umumiy Ovoz:
        GUI.Label(new Rect(x, y, w * 0.62f, 22f), Loc.T("Umumiy Ovoz Balandligi (Master)", "Master Volume", "Общая громкость (Master)"), lbl);
        GUI.Label(new Rect(x + w * 0.62f, y, w * 0.14f, 22f), $"{Mathf.RoundToInt(masterVolume * 100f)}%", val);
        if (GUI.Button(new Rect(x + w * 0.77f, y - 2f, 32f, 24f), "-", btnSec))
        {
            masterVolume = Mathf.Clamp01(masterVolume - 0.05f);
            AudioListener.volume = masterVolume;
        }
        if (GUI.Button(new Rect(x + w * 0.77f + 36f, y - 2f, 32f, 24f), "+", btnSec))
        {
            masterVolume = Mathf.Clamp01(masterVolume + 0.05f);
            AudioListener.volume = masterVolume;
        }
        y += 24f;
        float newVol = DrawStyledSlider(new Rect(x, y, w, 16f), masterVolume, 0f, 1f);
        if (!Mathf.Approximately(newVol, masterVolume))
        {
            masterVolume = newVol;
            AudioListener.volume = masterVolume;
        }
        y += 26f;

        // 2. Orol Musiqasi (Musiqa):
        GUI.Label(new Rect(x, y, w * 0.62f, 22f), Loc.T("Orol Musiqasi (Menyu, kunduz va tun ohangi)", "Island Music (Menu, day & night themes)", "Музыка острова (Меню, день и ночь)"), lbl);
        GUI.Label(new Rect(x + w * 0.62f, y, w * 0.14f, 22f), $"{Mathf.RoundToInt(musicVolume * 100f)}%", val);
        if (GUI.Button(new Rect(x + w * 0.77f, y - 2f, 32f, 24f), "-", btnSec))
        {
            musicVolume = Mathf.Clamp01(musicVolume - 0.05f);
        }
        if (GUI.Button(new Rect(x + w * 0.77f + 36f, y - 2f, 32f, 24f), "+", btnSec))
        {
            musicVolume = Mathf.Clamp01(musicVolume + 0.05f);
        }
        y += 24f;
        float newMus = DrawStyledSlider(new Rect(x, y, w, 16f), musicVolume, 0f, 1f);
        if (!Mathf.Approximately(newMus, musicVolume)) musicVolume = newMus;
        y += 26f;

        // 3. Orol Tabiat Ovozlari (Ambience):
        GUI.Label(new Rect(x, y, w * 0.62f, 22f), Loc.T("Atrof-Muhit Tabiati (Dengiz, daryo, o'rmon, shamol)", "Nature Ambience (Ocean, wind, forest)", "Звуки природы (Океан, лес, ветер)"), lbl);
        GUI.Label(new Rect(x + w * 0.62f, y, w * 0.14f, 22f), $"{Mathf.RoundToInt(ambientVolume * 100f)}%", val);
        if (GUI.Button(new Rect(x + w * 0.77f, y - 2f, 32f, 24f), "-", btnSec))
        {
            ambientVolume = Mathf.Clamp01(ambientVolume - 0.05f);
        }
        if (GUI.Button(new Rect(x + w * 0.77f + 36f, y - 2f, 32f, 24f), "+", btnSec))
        {
            ambientVolume = Mathf.Clamp01(ambientVolume + 0.05f);
        }
        y += 24f;
        float newAmb = DrawStyledSlider(new Rect(x, y, w, 16f), ambientVolume, 0f, 1f);
        if (!Mathf.Approximately(newAmb, ambientVolume)) ambientVolume = newAmb;
        y += 26f;

        // 4. Ovoz Effektlari (SFX):
        GUI.Label(new Rect(x, y, w * 0.62f, 22f), Loc.T("Ovoz Effektlari (Bolta, qadamlar, jang, ovqat)", "Sound Effects (Axe, footsteps, combat)", "Звуковые эффекты (Топор, шаги, бой)"), lbl);
        GUI.Label(new Rect(x + w * 0.62f, y, w * 0.14f, 22f), $"{Mathf.RoundToInt(sfxVolume * 100f)}%", val);
        if (GUI.Button(new Rect(x + w * 0.77f, y - 2f, 32f, 24f), "-", btnSec))
        {
            sfxVolume = Mathf.Clamp01(sfxVolume - 0.05f);
        }
        if (GUI.Button(new Rect(x + w * 0.77f + 36f, y - 2f, 32f, 24f), "+", btnSec))
        {
            sfxVolume = Mathf.Clamp01(sfxVolume + 0.05f);
        }
        y += 24f;
        float newSfx = DrawStyledSlider(new Rect(x, y, w, 16f), sfxVolume, 0f, 1f);
        if (!Mathf.Approximately(newSfx, sfxVolume)) sfxVolume = newSfx;
        y += 28f;

        if (GUI.Button(new Rect(x, y, 220f, 34f), Loc.T("OVOZNI SINAB KO'RISH", "TEST SOUND", "ПРОВЕРИТЬ ЗВУК"), btnSec))
        {
            if (testBeepClip == null)
            {
                testBeepClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Pickup.ogg")
                            ?? CreateWarmAudioTestChime();
            }
            if (sfxSource != null && testBeepClip != null)
            {
                sfxSource.pitch = 1.0f;
                sfxSource.PlayOneShot(testBeepClip, Mathf.Clamp01(0.55f * sfxVolume));
            }
        }
    }

    // --- 3. BOSHQARUV TUGMALARI ---
    private void DrawControlsTab(Rect area)
    {
        GUIStyle lbl = labelStyle ?? GUI.skin.label;
        GUIStyle val = valueStyle ?? GUI.skin.label;

        GUI.DrawTexture(area, panelObsidianTex);

        float x = area.x + 24f;
        float w = area.width - 48f;
        float y = area.y + 14f;

        GUI.Label(new Rect(x, y, w * 0.7f, 22f), Loc.T("Sichqoncha Sezgirligi (Sensitivity)", "Mouse Sensitivity", "Чувствительность мыши"), lbl);
        GUI.Label(new Rect(x + w * 0.7f, y, w * 0.3f, 22f), $"{mouseSensitivity:F1}x", val);
        y += 24f;
        float newSens = DrawStyledSlider(new Rect(x, y, w, 16f), mouseSensitivity, 0.5f, 6.0f);
        if (!Mathf.Approximately(newSens, mouseSensitivity))
        {
            mouseSensitivity = newSens;
            ApplySensitivityToPlayer();
        }
        y += 32f;

        float colW = (w - 20f) * 0.5f;

        (string, string)[] leftKeys = new (string, string)[]
        {
            ("W A S D", Loc.T("Yurish va harakatlanish", "Move & Walk", "Движение и ходьба")),
            ("SHIFT", Loc.T("Tezkor yugurish (Sprint)", "Sprint", "Бег (Спринт)")),
            ("SPACE", Loc.T("Sakrash / Havo Sharda ko'tarilish", "Jump / Balloon Ascend", "Прыжок / Подъём на шаре")),
            ("L-CLICK", Loc.T("Bolta zarbasi / Daraxt chopish", "Axe Swing / Chop Trees", "Удар топором / Рубка дерева")),
            ("R-CLICK", Loc.T("Himoya bloki / Nayza otish", "Block / Throw Spear", "Блок / Бросок копья")),
            ("E", Loc.T("Olish / Sandiq / Muloqot", "Interact / Chest / Talk", "Взять / Сундук / Разговор")),
            ("F / V", Loc.T("Daryodan ichish / Baliq yeyish", "Drink Water / Eat Food", "Пить воду / Есть еду"))
        };

        (string, string)[] rightKeys = new (string, string)[]
        {
            ("B / TAB", Loc.T("Sumka (Oqsoqol oldida: Do'kon)", "Backpack (Near Hermit: Shop)", "Рюкзак (У Старейшины: Лавка)")),
            ("Z", Loc.T("Uy va qal'a qurish menyusi", "Base Building Mode", "Режим строительства")),
            ("M", Loc.T("Jonli 3D Orol Xaritasi", "Live 3D Island Map", "Живая 3D карта острова")),
            ("K", Loc.T("Tezkor Yasash Menyusi", "Quick Crafting Menu", "Меню крафта")),
            ("H", Loc.T("Mash'ala yoqish va o'chirish", "Toggle Hand Torch", "Вкл/выкл факел")),
            ("U / G", Loc.T("Suv chelagi (Ushlash / Otish)", "Water Bucket (Hold / Throw)", "Ведро воды (Взять / Бросить)")),
            ("R", Loc.T("Baliq va go'sht qovurish", "Cook Fish & Meat", "Жарить рыбу и мясо")),
            ("O", Loc.T("Ob-havoni almashtirish", "Cycle Weather", "Сменить погоду"))
        };

        float keyListH = area.yMax - y - 6f;
        DrawKeyList(new Rect(x, y, colW, keyListH), leftKeys);
        DrawKeyList(new Rect(x + colW + 20f, y, colW, keyListH), rightKeys);
    }

    private void DrawKeyList(Rect r, (string key, string desc)[] list)
    {
        GUIStyle kStyle = keycapStyle ?? GUI.skin.box;
        GUIStyle dStyle = keycapDescStyle ?? GUI.skin.label;

        float rowH = 23.5f;
        for (int i = 0; i < list.Length; i++)
        {
            float cy = r.y + i * rowH;
            if (cy + rowH > r.yMax + 2f) break;
            GUI.Box(new Rect(r.x, cy, 86f, 22f), list[i].key, kStyle);
            GUI.Label(new Rect(r.x + 96f, cy, r.width - 96f, 22f), list[i].desc, dStyle);
        }
    }

    // =========================================================================
    // 4. GAME OVER VA G'ALABA
    // =========================================================================
    private void DrawGameOverMenu()
    {
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), redOverlayTex);

        float w = Mathf.Min(Screen.width - 32f, 480f);
        float h = Mathf.Min(Screen.height - 32f, 300f);
        Rect box = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        GUI.DrawTexture(box, panelObsidianTex);

        if (deadTitleStyle == null)
        {
            deadTitleStyle = new GUIStyle(headerTitleStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 26 };
            deadTitleStyle.normal.textColor = new Color(0.88f, 0.30f, 0.26f);
        }
        GUI.Label(new Rect(box.x + 20f, box.y + 24f, w - 40f, 36f),
            Loc.T("SIZ HALOK BO'LDINGIZ", "YOU DIED", "ВЫ ПОГИБЛИ"), deadTitleStyle);
        GUI.DrawTexture(new Rect(box.x + 48f, box.y + 66f, w - 96f, 1.5f), glowBorderTex);

        float bw = Mathf.Min(w - 48f, 320f);
        float bx = box.x + (w - bw) * 0.5f;
        if (GUI.Button(new Rect(bx, box.y + 92f, bw, 46f),
            Loc.T("QAYTADAN URINISH (UYDAN)", "RESPAWN AT HERMIT CABIN", "ВОЗРОДИТЬСЯ У ХИЖИНЫ"), primaryBtnStyle))
            RespawnInsideHermitHouse();
        if (GUI.Button(new Rect(bx, box.y + 150f, bw, 42f),
            Loc.T("ASOSIY MENYU", "MAIN MENU", "ГЛАВНОЕ МЕНЮ"), secondaryBtnStyle))
            RestartCurrentScene();
        if (GUI.Button(new Rect(bx, box.y + 204f, bw, 42f),
            Loc.T("CHIQISH", "QUIT", "ВЫХОД"), dangerBtnStyle))
            QuitGame();
    }

    private void DrawDemoCompleteMenu()
    {
        DrawFullBackdrop(true);

        float w = Mathf.Min(Screen.width - 32f, 520f);
        float h = Mathf.Min(Screen.height - 32f, 320f);
        Rect box = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        GUI.DrawTexture(box, panelObsidianTex);

        if (winTitleStyle == null) winTitleStyle = new GUIStyle(headerTitleStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 26 };
        GUI.Label(new Rect(box.x + 20f, box.y + 26f, w - 40f, 38f),
            Loc.T("G'ALABA! OROL ZABT ETILDI", "VICTORY! ISLAND CONQUERED", "ПОБЕДА! ОСТРОВ ПОКОРЁН"), winTitleStyle);
        GUI.DrawTexture(new Rect(box.x + 48f, box.y + 70f, w - 96f, 1.5f), glowGoldTex);

        float bw = Mathf.Min(w - 48f, 320f);
        float bx = box.x + (w - bw) * 0.5f;
        if (GUI.Button(new Rect(bx, box.y + 102f, bw, 46f),
            Loc.T("OROLDA ERKIN DAVOM ETISH", "CONTINUE EXPLORING", "ПРОДОЛЖИТЬ НА ОСТРОВЕ"), primaryBtnStyle))
            SetMenuState(MenuState.Playing);
        if (GUI.Button(new Rect(bx, box.y + 160f, bw, 42f),
            Loc.T("QAYTADAN BOSHLASH", "RESTART", "НАЧАТЬ ЗАНОВО"), secondaryBtnStyle))
            RestartCurrentScene();
        if (GUI.Button(new Rect(bx, box.y + 214f, bw, 42f),
            Loc.T("CHIQISH", "QUIT", "ВЫХОД"), dangerBtnStyle))
            QuitGame();
    }
}
