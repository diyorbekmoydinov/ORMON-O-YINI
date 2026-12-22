using UnityEngine;

/// <summary>
/// Orol Kun va Tun Almashinishi hamda Atmosferik Qorong'ulik Tizimi (Day & Night Atmosphere Controller).
/// - 24 soatlik to'liq tabiiy tsikl: Tong shafaqi, Yorug' kunduz, Oltin shom (sunset) va Qorong'u zulmatli tun.
/// - Quyosh va Oy nurlarining tabiiy silliq harakati va ranglar almashinishi.
/// - Qorong'u tunda realistik zulmat, ko'k-binafsha oy nuri va sirli tuman.
/// - Tun kirganda gulxan ([T]) yorug'ligi qorong'ulikni yorib, qutqaruvchi nur bo'lib xizmat qiladi.
/// - Tabiiy 24 soatlik quyosh va oy tsikli bo'yicha vaqt oqadi.
/// - [+] va [-] tugmalari bilan vaqt oqimini tezlashtirish yoki sekinlashtirish.
/// </summary>
public class DayNightAtmosphereController : MonoBehaviour
{
    public static DayNightAtmosphereController Instance { get; private set; }

    [Header("Vaqt Sozlamalari")]
    [Range(0f, 24f)]
    public float timeOfDay = 13.5f; // O'yin boshlanishi: 13:30 (tushdan keyin — ~3.5 daqiqada qorong'u tun tushadi!)
    public float dayDurationInSeconds = 660f;
    public float daytimeRealSeconds = 420f;   // Kunduz: 7 daqiqa (05:30 -> 19:30)
    public float nighttimeRealSeconds = 240f; // Qorong'u tun (Zombilar): 4 daqiqa
    public bool isTimeFlowing = true;

    [Header("Yorug'lik Manbalari")]
    public Light sunLight;

    [Header("Quyosh va Oy Ranglari")]
    public Color daySunColor = new Color(1.0f, 0.95f, 0.85f);
    public float daySunIntensity = 1.45f;

    public Color sunriseColor = new Color(1.0f, 0.72f, 0.48f);
    public float sunriseIntensity = 1.05f;

    public Color sunsetColor = new Color(1.0f, 0.48f, 0.22f);
    public float sunsetIntensity = 0.90f;

    public Color nightMoonColor = new Color(0.25f, 0.42f, 0.72f);
    public float nightMoonIntensity = 0.12f; // Zulmatli, lekin tog' siluetlari ko'rinadigan ideal oy nuri

    [Header("Atmosferik Atrof-muhit Nurlanishi (Ambient & Fog)")]
    public Color dayAmbientColor = new Color(0.46f, 0.54f, 0.62f);
    public Color daySkyAmbient = new Color(0.56f, 0.68f, 0.84f);
    public Color dayEquatorAmbient = new Color(0.46f, 0.49f, 0.45f);
    public Color dayGroundAmbient = new Color(0.22f, 0.21f, 0.17f);
    public Color sunsetAmbientColor = new Color(0.42f, 0.28f, 0.22f);
    public Color nightAmbientColor = new Color(0.035f, 0.05f, 0.09f); // Haqiqiy atmosferik zulmat

    public Color dayFogColor = new Color(0.70f, 0.80f, 0.88f);
    public Color nightFogColor = new Color(0.02f, 0.035f, 0.07f);

    public bool IsNight => timeOfDay >= 19.5f || timeOfDay < 5.5f;

    private bool wasNight = false;
    private Material runtimeSkybox;
    private float origExposure = 1.0f;
    private Color origSkyTint = new Color(0.5f, 0.5f, 0.5f, 1f);
    private Color origGroundColor = new Color(0.369f, 0.349f, 0.341f, 1f);
    private float origSunSize = 0.04f;
    private float origAtmosphere = 1.0f;

    void Awake()
    {
        Instance = this;
        FindSunLight();
        InitRuntimeSkybox();
    }

    void Start()
    {
        // Qiziqarli va muvozanatli omon qolish ritmi (7 daq kunduz / 4 daq zombili qorong'u tun):
        timeOfDay = 13.5f;            // 13:30 — yorug' kun (2 daq da oltin shom, ~3.5 daq da qorong'u tun!)
        daytimeRealSeconds = 420f;    // Har bir to'liq kunduz = 7 daqiqa
        nighttimeRealSeconds = 240f;  // Har bir qorong'u tun = 4 daqiqa
        dayDurationInSeconds = daytimeRealSeconds + nighttimeRealSeconds;

        FindSunLight();
        InitRuntimeSkybox();
        ApplyLightingAndAtmosphere();
        wasNight = IsNight;
    }

    void OnDestroy()
    {
        if (runtimeSkybox != null) Destroy(runtimeSkybox);
    }

    private void InitRuntimeSkybox()
    {
        if (runtimeSkybox != null || RenderSettings.skybox == null) return;
        runtimeSkybox = new Material(RenderSettings.skybox);
        RenderSettings.skybox = runtimeSkybox;
        if (runtimeSkybox.HasProperty("_Exposure")) origExposure = runtimeSkybox.GetFloat("_Exposure");
        if (runtimeSkybox.HasProperty("_SkyTint")) origSkyTint = runtimeSkybox.GetColor("_SkyTint");
        if (runtimeSkybox.HasProperty("_GroundColor")) origGroundColor = runtimeSkybox.GetColor("_GroundColor");
        if (runtimeSkybox.HasProperty("_SunSize")) origSunSize = runtimeSkybox.GetFloat("_SunSize");
        if (runtimeSkybox.HasProperty("_AtmosphereThickness")) origAtmosphere = runtimeSkybox.GetFloat("_AtmosphereThickness");
    }

    void Update()
    {
        // 1. Vaqt oqimi: Kunduz 32 daqiqa (14 o'yin soati), Kechki tun 7 daqiqa (10 o'yin soati):
        if (isTimeFlowing)
        {
            float hoursPerSec = IsNight
                ? (10.0f / Mathf.Max(60f, nighttimeRealSeconds))
                : (14.0f / Mathf.Max(120f, daytimeRealSeconds));
            timeOfDay += hoursPerSec * Time.deltaTime;
            if (timeOfDay >= 24.0f) timeOfDay -= 24.0f;
        }

        // 2. Tezkor Boshqaruv Tugmalari:
        // [N] — Darhol Qorong'u Tun (Zombilar!) yoki Kunduzga o'tish:
        if (!IslandDemoMenuManager.IsMenuOpen && !IslandMultiplayerUI.IsOpen && Input.GetKeyDown(KeyCode.N))
        {
            ToggleDayNight();
        }

        // [+] va [-] — Vaqt tezligini sozlash (bevosita kunduz/tun davomiyligini o'zgartiradi):
        if (Input.GetKeyDown(KeyCode.KeypadPlus) || Input.GetKeyDown(KeyCode.Equals))
        {
            daytimeRealSeconds = Mathf.Max(120f, daytimeRealSeconds * 0.7f);
            nighttimeRealSeconds = Mathf.Max(60f, nighttimeRealSeconds * 0.7f);
            dayDurationInSeconds = daytimeRealSeconds + nighttimeRealSeconds;
            if (FirstPersonPlayerController.Instance != null)
            {
                int mins = Mathf.RoundToInt(daytimeRealSeconds / 60f);
                FirstPersonPlayerController.Instance.ShowNotification(
                    Loc.T($"<color=cyan>⏩ Vaqt tezlashdi (Kunduz: {mins} daq)</color>",
                          $"<color=cyan>⏩ Time sped up (Day: {mins} min)</color>",
                          $"<color=cyan>⏩ Время ускорено (День: {mins} мин)</color>"), 2f);
            }
        }
        if (Input.GetKeyDown(KeyCode.KeypadMinus) || Input.GetKeyDown(KeyCode.Minus))
        {
            daytimeRealSeconds = Mathf.Min(4800f, daytimeRealSeconds * 1.35f);
            nighttimeRealSeconds = Mathf.Min(1200f, nighttimeRealSeconds * 1.35f);
            dayDurationInSeconds = daytimeRealSeconds + nighttimeRealSeconds;
            if (FirstPersonPlayerController.Instance != null)
            {
                int mins = Mathf.RoundToInt(daytimeRealSeconds / 60f);
                FirstPersonPlayerController.Instance.ShowNotification(
                    Loc.T($"<color=cyan>⏪ Vaqt sekinlashdi (Kunduz: {mins} daq)</color>",
                          $"<color=cyan>⏪ Time slowed down (Day: {mins} min)</color>",
                          $"<color=cyan>⏪ Время замедлено (День: {mins} мин)</color>"), 2f);
            }
        }

        // 3. Quyosh va Oy nurlarini yangilash:
        ApplyLightingAndAtmosphere();

        // 4. Tun yoki Kunduz kirganida xabar berish:
        bool currentIsNight = IsNight;
        if (currentIsNight != wasNight)
        {
            wasNight = currentIsNight;
            if (FirstPersonPlayerController.Instance != null)
            {
                if (currentIsNight)
                {
                    FirstPersonPlayerController.Instance.ShowNotification(
                        Loc.T("<color=#4169E1>🌙 <b>QORONG'U TUN TUSHDI!</b> Orol zulmatga cho'mdi. Himoyalanish va isinish uchun gulxan yoqing [T].</color>",
                              "<color=#4169E1>🌙 <b>DARK NIGHT HAS FALLEN!</b> Darkness covers the island. Light a campfire [T] for warmth and safety.</color>",
                              "<color=#4169E1>🌙 <b>НАСТУПИЛА ТЁМНАЯ НОЧЬ!</b> Разведите костёр [T] для тепла и защиты.</color>"), 5.0f);
                }
                else
                {
                    FirstPersonPlayerController.Instance.ShowNotification(
                        Loc.T("<color=#FFD700>☀️ <b>TONG OTDI!</b> Orol yangi quyosh nurlariga cho'mdi.</color>",
                              "<color=#FFD700>☀️ <b>DAWN HAS BROKEN!</b> Fresh sunlight bathes the island.</color>",
                              "<color=#FFD700>☀️ <b>НАСТУПИЛ РАССВЕТ!</b> Солнце вновь освещает остров.</color>"), 4.0f);
                }
            }
        }
    }

    public void ToggleDayNight()
    {
        if (IsNight)
        {
            timeOfDay = 11.5f; // Kunduzgi vaqt
            if (FirstPersonPlayerController.Instance != null)
            {
                FirstPersonPlayerController.Instance.ShowNotification(
                    Loc.T("<color=#FFD700>☀️ <b>YORUG' KUNDUZ</b> (Quyosh nurlari tiklandi)</color>",
                          "<color=#FFD700>☀️ <b>BRIGHT DAYLIGHT</b> (Sunlight restored)</color>",
                          "<color=#FFD700>☀️ <b>ЯСНЫЙ ДЕНЬ</b> (Солнечный свет восстановлен)</color>"), 3.0f);
            }
        }
        else
        {
            timeOfDay = 22.5f; // Qorong'u tun
            if (FirstPersonPlayerController.Instance != null)
            {
                FirstPersonPlayerController.Instance.ShowNotification(
                    Loc.T("<color=#4169E1>🌙 <b>QORONG'U TUN</b> (Zulmat tushdi! Gulxan yoqish: [T])</color>",
                          "<color=#4169E1>🌙 <b>DARK NIGHT</b> (Darkness fell! Build campfire: [T])</color>",
                          "<color=#4169E1>🌙 <b>ТЁМНАЯ НОЧЬ</b> (Стемнело! Костёр: [T])</color>"), 3.5f);
            }
        }
        ApplyLightingAndAtmosphere();
    }

    public void SetTime(float hour)
    {
        timeOfDay = Mathf.Clamp(hour, 0f, 24f);
        ApplyLightingAndAtmosphere();
    }

    void FindSunLight()
    {
        if (sunLight == null)
        {
            GameObject sunObj = GameObject.Find("Directional Light");
            if (sunObj != null)
            {
                sunLight = sunObj.GetComponent<Light>();
            }
            if (sunLight == null)
            {
                sunLight = Object.FindAnyObjectByType<Light>();
            }
        }
    }

    public void ApplyLightingAndAtmosphere()
    {
        if (ShipwreckIntroManager.Instance != null && ShipwreckIntroManager.Instance.isVoyageOrCrashFogActive)
        {
            return;
        }
        if (sunLight == null) FindSunLight();

        // Tabiiy 3-rangli osmon/ufq/yer nurlanishi (Trilight) — realistik chuqurlik va soyalar uchun:
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;

        // Sutka burchagi: 06:00 da 0 gradus (sharq ufqida), 12:00 da 90 gradus (tik tepada), 18:00 da 180 gradus (g'arbda)
        float sunAngle = ((timeOfDay - 6.0f) / 24.0f) * 360.0f;

        if (sunLight != null)
        {
            sunLight.transform.rotation = Quaternion.Euler(sunAngle, -30.0f, 0.0f);
            sunLight.shadows = LightShadows.Soft;

            // 06:00 - 08:00: Tong shafaqi (Sunrise)
            if (timeOfDay >= 5.5f && timeOfDay < 8.0f)
            {
                float t = (timeOfDay - 5.5f) / 2.5f;
                sunLight.color = Color.Lerp(sunriseColor, daySunColor, t);
                sunLight.intensity = Mathf.Lerp(0.26f, daySunIntensity, t);
                RenderSettings.ambientSkyColor = Color.Lerp(new Color(0.05f, 0.07f, 0.14f), daySkyAmbient, t);
                RenderSettings.ambientEquatorColor = Color.Lerp(new Color(0.18f, 0.12f, 0.10f), dayEquatorAmbient, t);
                RenderSettings.ambientGroundColor = Color.Lerp(new Color(0.03f, 0.03f, 0.04f), dayGroundAmbient, t);
                RenderSettings.ambientLight = RenderSettings.ambientEquatorColor;
                RenderSettings.ambientIntensity = Mathf.Lerp(0.18f, 1.0f, t);
                RenderSettings.reflectionIntensity = Mathf.Lerp(0.12f, 1.0f, t);
            }
            // 08:00 - 17:00: Yorug' Kunduz (Full Daylight)
            else if (timeOfDay >= 8.0f && timeOfDay < 17.0f)
            {
                sunLight.color = daySunColor;
                sunLight.intensity = daySunIntensity;
                RenderSettings.ambientSkyColor = daySkyAmbient;
                RenderSettings.ambientEquatorColor = dayEquatorAmbient;
                RenderSettings.ambientGroundColor = dayGroundAmbient;
                RenderSettings.ambientLight = dayAmbientColor;
                RenderSettings.ambientIntensity = 1.0f;
                RenderSettings.reflectionIntensity = 1.0f;
            }
            // 17:00 - 19.5: Oltin Shom / Quyosh botishi (Sunset)
            else if (timeOfDay >= 17.0f && timeOfDay < 19.5f)
            {
                float t = (timeOfDay - 17.0f) / 2.5f;
                sunLight.color = Color.Lerp(daySunColor, sunsetColor, t);
                sunLight.intensity = Mathf.Lerp(daySunIntensity, 0.25f, t);
                RenderSettings.ambientSkyColor = Color.Lerp(daySkyAmbient, new Color(0.32f, 0.20f, 0.24f), t);
                RenderSettings.ambientEquatorColor = Color.Lerp(dayEquatorAmbient, sunsetAmbientColor, t);
                RenderSettings.ambientGroundColor = Color.Lerp(dayGroundAmbient, new Color(0.08f, 0.05f, 0.04f), t);
                RenderSettings.ambientLight = RenderSettings.ambientEquatorColor;
                RenderSettings.ambientIntensity = Mathf.Lerp(1.0f, 0.22f, t);
                RenderSettings.reflectionIntensity = Mathf.Lerp(1.0f, 0.18f, t);
            }
            // 19:5 - 05.5: Qorong'u Zulmatli Tun (True Dark Moonlit Night)
            else
            {
                sunLight.color = new Color(0.22f, 0.36f, 0.68f);
                sunLight.intensity = 0.065f;
                RenderSettings.ambientSkyColor = new Color(0.045f, 0.07f, 0.14f);
                RenderSettings.ambientEquatorColor = new Color(0.032f, 0.048f, 0.095f);
                RenderSettings.ambientGroundColor = new Color(0.015f, 0.02f, 0.032f);
                RenderSettings.ambientLight = RenderSettings.ambientEquatorColor;
                RenderSettings.ambientIntensity = 0.14f;
                RenderSettings.reflectionIntensity = 0.08f;
            }
        }

        // Tuman sozlamasi: Orol va qirg'oqlar mutlaqo tiniq (ExponentialSquared), tuman faqat suvdan narigi ufqni yashirish uchun!
        bool inSkyDream = IslandDreamArenaSystem.IsDreamActive;
        RenderSettings.fog = true;
        RenderSettings.fogMode = inSkyDream ? FogMode.Exponential : FogMode.ExponentialSquared;
        if (inSkyDream)
        {
            RenderSettings.ambientSkyColor = new Color(0.30f, 0.36f, 0.48f);
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.34f, 0.28f);
            RenderSettings.ambientGroundColor = new Color(0.18f, 0.22f, 0.30f);
            RenderSettings.ambientLight = RenderSettings.ambientEquatorColor;
            RenderSettings.fogColor = new Color(0.20f, 0.24f, 0.33f);
            RenderSettings.fogDensity = 0.0044f;
        }
        else if (IsNight)
        {
            RenderSettings.fogColor = new Color(0.015f, 0.025f, 0.050f);
            RenderSettings.fogDensity = 0.00105f;
        }
        else
        {
            Color baseDayFog = dayFogColor;
            if (timeOfDay >= 5.5f && timeOfDay < 8.0f)
            {
                float warmT = 1.0f - Mathf.Clamp01((timeOfDay - 5.5f) / 2.5f);
                baseDayFog = Color.Lerp(dayFogColor, new Color(0.86f, 0.68f, 0.54f), warmT * 0.75f);
            }
            else if (timeOfDay >= 17.0f && timeOfDay < 19.5f)
            {
                float warmT = Mathf.Clamp01((timeOfDay - 17.0f) / 2.5f);
                baseDayFog = Color.Lerp(dayFogColor, new Color(0.84f, 0.56f, 0.40f), warmT * 0.80f);
            }
            RenderSettings.fogColor = baseDayFog;
            RenderSettings.fogDensity = 0.00018f; // Orol, sohil va qirg'oqdagi kema mutlaqo tiniq — faqat uzoq ufq orti yashiringan!
        }

        // Dinamik Ob-havo ta'siri (Bulut, yomg'ir, bo'ron tumani va chaqmoq chaqnashi):
        bool skipWeather = (ShipwreckIntroManager.Instance != null && ShipwreckIntroManager.Instance.isCinematicPlaying)
                        || inSkyDream;
        IslandWeatherSystem weather = IslandWeatherSystem.Instance;
        float cloudCov = (weather != null) ? weather.CloudCoverage : 0f;
        float rainInt = (weather != null) ? weather.RainIntensity : 0f;
        float flash = (weather != null) ? weather.LightningFlash : 0f;

        if (!skipWeather && weather != null)
        {
            if (cloudCov > 0.01f)
            {
                if (sunLight != null)
                {
                    sunLight.intensity *= Mathf.Lerp(1f, 0.36f, cloudCov);
                    sunLight.color = Color.Lerp(sunLight.color, new Color(0.72f, 0.78f, 0.86f), cloudCov * 0.55f);
                }

                Color overcastAmbient = IsNight
                    ? new Color(0.025f, 0.035f, 0.06f)
                    : Color.Lerp(new Color(0.38f, 0.43f, 0.49f), new Color(0.22f, 0.26f, 0.32f), rainInt);
                float overcastMix = cloudCov * 0.78f;
                RenderSettings.ambientSkyColor = Color.Lerp(RenderSettings.ambientSkyColor, overcastAmbient * 1.15f, overcastMix);
                RenderSettings.ambientEquatorColor = Color.Lerp(RenderSettings.ambientEquatorColor, overcastAmbient, overcastMix);
                RenderSettings.ambientGroundColor = Color.Lerp(RenderSettings.ambientGroundColor, overcastAmbient * 0.55f, overcastMix);
                RenderSettings.ambientLight = RenderSettings.ambientEquatorColor;
                RenderSettings.reflectionIntensity *= Mathf.Lerp(1f, 0.45f, cloudCov);

                bool isBloodMoonNight = IslandSurvivalVitals.IsBloodMoonActive && IsNight;
                if (!isBloodMoonNight)
                {
                    Color stormFogColor = IsNight
                        ? new Color(0.012f, 0.018f, 0.035f)
                        : Color.Lerp(new Color(0.56f, 0.61f, 0.68f), new Color(0.30f, 0.35f, 0.42f), rainInt);
                    RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, stormFogColor, cloudCov * 0.86f);
                }

                RenderSettings.fogDensity += weather.WeatherFogDensityAdd;
            }

            if (flash > 0.01f)
            {
                if (sunLight != null)
                {
                    sunLight.intensity += flash * (IsNight ? 2.4f : 1.7f);
                    sunLight.color = Color.Lerp(sunLight.color, new Color(0.84f, 0.91f, 1.0f), Mathf.Clamp01(flash * 0.85f));
                }
                Color flashTint = new Color(0.32f, 0.38f, 0.50f) * flash;
                RenderSettings.ambientSkyColor += flashTint;
                RenderSettings.ambientEquatorColor += flashTint * 0.7f;
                RenderSettings.ambientLight += flashTint;
            }
        }

        // La'natlangan Zombilar Zonasi atmosferasi (kunduzi ham dahshatli qorong'u-qizil tuman!):
        float horrorBlend = IslandZombieHorrorZone.CurrentHorrorBlend;
        if (!inSkyDream && horrorBlend > 0.01f)
        {
            if (sunLight != null)
            {
                sunLight.intensity = Mathf.Lerp(sunLight.intensity, IsNight ? 0.05f : 0.22f, horrorBlend * 0.88f);
                sunLight.color = Color.Lerp(sunLight.color, new Color(0.62f, 0.22f, 0.20f), horrorBlend * 0.78f);
            }

            Color hSky = new Color(0.11f, 0.035f, 0.045f);
            Color hEq = new Color(0.08f, 0.028f, 0.035f);
            Color hGr = new Color(0.025f, 0.012f, 0.015f);
            RenderSettings.ambientSkyColor = Color.Lerp(RenderSettings.ambientSkyColor, hSky, horrorBlend * 0.88f);
            RenderSettings.ambientEquatorColor = Color.Lerp(RenderSettings.ambientEquatorColor, hEq, horrorBlend * 0.88f);
            RenderSettings.ambientGroundColor = Color.Lerp(RenderSettings.ambientGroundColor, hGr, horrorBlend * 0.88f);
            RenderSettings.ambientLight = RenderSettings.ambientEquatorColor;

            Color hFog = IsNight ? new Color(0.045f, 0.012f, 0.018f) : new Color(0.12f, 0.045f, 0.055f);
            RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, hFog, horrorBlend * 0.92f);
            RenderSettings.fogDensity = Mathf.Lerp(RenderSettings.fogDensity, IsNight ? 0.0175f : 0.0145f, horrorBlend);
        }

        UpdateSkyboxForAtmosphere(cloudCov, rainInt, flash, skipWeather);
    }

    private void UpdateSkyboxForAtmosphere(float cloud, float rainInt, float flash, bool skipWeather)
    {
        if (runtimeSkybox == null) InitRuntimeSkybox();
        if (runtimeSkybox == null) return;

        float exp = IsNight ? 0.16f : origExposure;
        Color tint = (IslandSurvivalVitals.IsBloodMoonActive && IsNight)
            ? new Color(0.45f, 0.12f, 0.12f, 1f)
            : origSkyTint;
        Color ground = IslandDreamArenaSystem.IsDreamActive
            ? new Color(0.16f, 0.20f, 0.29f, 1f)
            : origGroundColor;
        float sunSz = origSunSize;
        float atmo = origAtmosphere;

        if (!IsNight && !IslandDreamArenaSystem.IsDreamActive)
        {
            float goldenWeight = 0f;
            if (timeOfDay >= 5.5f && timeOfDay < 8.0f)
            {
                goldenWeight = 1.0f - Mathf.Clamp01((timeOfDay - 5.5f) / 2.5f);
            }
            else if (timeOfDay >= 17.0f && timeOfDay < 19.5f)
            {
                goldenWeight = Mathf.Clamp01((timeOfDay - 17.0f) / 2.5f);
            }
            atmo = Mathf.Lerp(origAtmosphere, origAtmosphere * 1.42f, goldenWeight);
        }

        if (!skipWeather && cloud > 0.01f)
        {
            float stormTargetExp = IsNight ? 0.14f : Mathf.Lerp(0.78f, 0.48f, rainInt);
            exp = Mathf.Lerp(exp, stormTargetExp, cloud);
            sunSz = Mathf.Lerp(origSunSize, 0.002f, Mathf.Clamp01(cloud * 1.15f));

            Color stormSkyTint = IsNight
                ? new Color(0.05f, 0.07f, 0.11f, 1f)
                : Color.Lerp(new Color(0.46f, 0.52f, 0.60f, 1f), new Color(0.24f, 0.28f, 0.35f, 1f), rainInt);
            tint = Color.Lerp(tint, stormSkyTint, Mathf.Clamp01(cloud * 0.90f));

            Color stormGround = IsNight
                ? new Color(0.02f, 0.025f, 0.04f, 1f)
                : Color.Lerp(new Color(0.26f, 0.29f, 0.33f, 1f), new Color(0.16f, 0.19f, 0.23f, 1f), rainInt);
            ground = Color.Lerp(ground, stormGround, cloud);
            atmo = Mathf.Lerp(origAtmosphere, 0.68f, cloud);
        }

        if (!skipWeather && flash > 0.01f)
        {
            exp += flash * 0.95f;
            tint = Color.Lerp(tint, new Color(0.65f, 0.74f, 0.90f, 1f), Mathf.Clamp01(flash * 0.75f));
        }

        float horrorSkyBlend = IslandZombieHorrorZone.CurrentHorrorBlend;
        if (!IslandDreamArenaSystem.IsDreamActive && horrorSkyBlend > 0.01f)
        {
            exp = Mathf.Lerp(exp, 0.18f, horrorSkyBlend * 0.85f);
            tint = Color.Lerp(tint, new Color(0.32f, 0.08f, 0.09f, 1f), horrorSkyBlend * 0.85f);
            ground = Color.Lerp(ground, new Color(0.05f, 0.02f, 0.025f, 1f), horrorSkyBlend * 0.85f);
            sunSz = Mathf.Lerp(sunSz, 0.004f, horrorSkyBlend);
        }

        if (runtimeSkybox.HasProperty("_Exposure")) runtimeSkybox.SetFloat("_Exposure", exp);
        if (runtimeSkybox.HasProperty("_SkyTint")) runtimeSkybox.SetColor("_SkyTint", tint);
        if (runtimeSkybox.HasProperty("_GroundColor")) runtimeSkybox.SetColor("_GroundColor", ground);
        if (runtimeSkybox.HasProperty("_SunSize")) runtimeSkybox.SetFloat("_SunSize", sunSz);
        if (runtimeSkybox.HasProperty("_AtmosphereThickness")) runtimeSkybox.SetFloat("_AtmosphereThickness", atmo);
    }

    public string GetFormattedTimeString()
    {
        int hour = Mathf.FloorToInt(timeOfDay);
        int minute = Mathf.FloorToInt((timeOfDay - hour) * 60f);
        string icon = IsNight ? "🌙" : (timeOfDay < 8f || timeOfDay > 17f ? "🌅" : "☀️");
        string label = IsNight
            ? Loc.T("Tun", "Night", "Ночь")
            : (timeOfDay < 8f
                ? Loc.T("Tong", "Dawn", "Рассвет")
                : (timeOfDay > 17f ? Loc.T("Shom", "Dusk", "Закат") : Loc.T("Kunduz", "Day", "День")));
        return $"{icon} {hour:00}:{minute:00} ({label})";
    }
}
