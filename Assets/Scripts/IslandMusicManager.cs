using UnityEngine;

/// <summary>
/// Orolga moslashuvchan musiqa tizimi:
/// - Asosiy menyu va g'alaba oynasida sokin orol mavzusi chalinadi (Time.unscaledDeltaTime bilan).
/// - O'yinda kunduzi dengiz/tabiat ohanglari, kechasi va Qonli tunda keskinroq tungi musiqa yangraydi.
/// - Sahna roliklari (HermitIntroCinematic) paytida ovoz eshitilishi uchun avtomatik pasayadi.
/// </summary>
public class IslandMusicManager : MonoBehaviour
{
    public static IslandMusicManager Instance { get; private set; }

    private AudioSource menuSource;
    private AudioSource daySource;
    private AudioSource nightSource;

    private bool menuPaused = false;
    private bool dayPaused = false;
    private bool nightPaused = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandMusicManager");
        obj.AddComponent<IslandMusicManager>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        AudioClip menuClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Island_MenuMusic.mp3");
        AudioClip dayClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Island_DayMusic.mp3");
        AudioClip nightClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Island_NightMusic.mp3");

        menuSource = CreateMusicSource("Music_Menu", menuClip);
        daySource = CreateMusicSource("Music_Day", dayClip);
        nightSource = CreateMusicSource("Music_Night", nightClip);
    }

    private AudioSource CreateMusicSource(string srcName, AudioClip clip)
    {
        GameObject child = new GameObject(srcName);
        child.transform.SetParent(transform, false);
        AudioSource src = child.AddComponent<AudioSource>();
        src.clip = clip;
        src.loop = true;
        src.spatialBlend = 0f;
        src.playOnAwake = false;
        src.volume = 0f;
        src.ignoreListenerPause = true;
        return src;
    }

    void Update()
    {
        float dt = Mathf.Min(0.1f, Time.unscaledDeltaTime);
        float musicMaster = IslandDemoMenuManager.MusicVolume;

        IslandDemoMenuManager.MenuState state = IslandDemoMenuManager.Instance != null
            ? IslandDemoMenuManager.Instance.currentState
            : IslandDemoMenuManager.MenuState.MainMenu;

        FirstPersonPlayerController p = FirstPersonPlayerController.Instance;

        float targetMenu = 0f;
        float targetDay = 0f;
        float targetNight = 0f;

        if (state == IslandDemoMenuManager.MenuState.MainMenu ||
            state == IslandDemoMenuManager.MenuState.Settings ||
            state == IslandDemoMenuManager.MenuState.DemoComplete)
        {
            targetMenu = 0.42f * musicMaster;
        }
        else if (state == IslandDemoMenuManager.MenuState.GameOver)
        {
            targetNight = 0.15f * musicMaster;
        }
        else
        {
            bool isNight = DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight;
            bool isBloodMoon = IslandSurvivalVitals.IsBloodMoonActive;

            float duck = 1.0f;
            if (state == IslandDemoMenuManager.MenuState.Paused) duck *= 0.50f;
            if (HermitIntroCinematic.isCinematicPlaying || (p != null && p.isIntroCutsceneActive)) duck *= 0.30f;
            if (p != null && p.isHeadUnderwater) duck *= 0.55f;
            if (IslandWeatherSystem.Instance != null) duck *= Mathf.Lerp(1f, 0.72f, IslandWeatherSystem.Instance.RainIntensity);

            if (isNight)
            {
                if (nightSource != null && nightSource.clip != null)
                {
                    targetNight = (isBloodMoon ? 0.44f : 0.34f) * musicMaster * duck;
                }
                else
                {
                    targetMenu = 0.28f * musicMaster * duck;
                }
            }
            else
            {
                if (daySource != null && daySource.clip != null)
                {
                    targetDay = 0.28f * musicMaster * duck;
                }
                else
                {
                    targetMenu = 0.28f * musicMaster * duck;
                }
            }
        }

        UpdateChannel(menuSource, ref menuPaused, targetMenu, dt);
        UpdateChannel(daySource, ref dayPaused, targetDay, dt);
        UpdateChannel(nightSource, ref nightPaused, targetNight, dt);
    }

    private void UpdateChannel(AudioSource src, ref bool isPaused, float targetVol, float dt)
    {
        if (src == null || src.clip == null) return;

        if (targetVol > 0.005f && !src.isPlaying)
        {
            if (isPaused)
            {
                src.UnPause();
                isPaused = false;
            }
            else
            {
                src.Play();
            }
        }

        src.volume = Mathf.MoveTowards(src.volume, targetVol, 0.35f * dt);

        if (targetVol <= 0.001f && src.volume <= 0.002f && src.isPlaying)
        {
            src.volume = 0f;
            src.Pause();
            isPaused = true;
        }
    }
}
