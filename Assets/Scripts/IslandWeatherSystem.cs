using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Orol Dinamik Ob-havo Tizimi (Island Dynamic Weather System):
/// - 4 xil holat: Ochiq, Bulutli, Yomg'ir, Momaqaldiroqli bo'ron.
/// - Tabiiy vaqtli almashinuv hamda [O] tugmasi bilan qo'lda sinash imkoniyati.
/// - URP ga mos yengil zarrachalar (Intel Iris Xe va Ultra uchun avtomatik masshtab),
///   3D tom/boshpana to'qnashuvi (uy va qoya ostiga yomg'ir kirmaydi), sachrash va shamol tumani.
/// - Bulut gumbazi (Cloud Dome), osmon chaqmog'i (LineRenderer) va kechikib keluvchi momaqaldiroq.
/// - Ko'p qatlamli real CC0 yomg'ir va shamol ovozlari (tashqari vs tom osti bo'g'iq ovozi).
/// </summary>
public class IslandWeatherSystem : MonoBehaviour
{
    public enum WeatherType
    {
        Clear = 0,
        Cloudy = 1,
        Rain = 2,
        Storm = 3
    }

    public static IslandWeatherSystem Instance { get; private set; }

    public WeatherType CurrentWeather { get; private set; } = WeatherType.Clear;

    public float CloudCoverage { get; private set; }
    public float RainIntensity { get; private set; }
    public float WindIntensity { get; private set; } = 0.06f;
    public float WeatherFogDensityAdd { get; private set; }
    public float LightningFlash { get; private set; }

    public bool IsRaining => RainIntensity > 0.12f;
    public bool IsStorm => CurrentWeather == WeatherType.Storm && RainIntensity > 0.55f;
    public bool IsPlayerSheltered { get; private set; }

    private float targetCloud;
    private float targetRain;
    private float targetWind = 0.06f;
    private float targetFogAdd;

    private float stateElapsed;
    private float stateDuration = 195f;
    private float shelterCheckTimer;
    private float nextLightningTimer = 11f;
    private float windAngle = 0.62f;

    private float boltRemaining;
    private float boltDuration = 0.22f;
    private float flashAge = 10f;
    private bool pendingThunder;
    private float pendingThunderTimer;
    private float pendingThunderScale = 1f;

    private int appliedQualityPreset = -1;
    private int currentRainMax = 560;
    private int currentSplashMax = 180;
    private int currentMistMax = 28;

    private FirstPersonPlayerController player;
    private Camera cachedMainCam;

    // Visual objects
    private GameObject visualsRoot;
    private GameObject cloudDomeLowerObj;
    private GameObject cloudDomeUpperObj;
    private Material cloudLowerMat;
    private Material cloudUpperMat;
    private Texture2D cloudTex;

    private ParticleSystem rainParticles;
    private Material rainMat;
    private Texture2D rainTex;

    private ParticleSystem splashParticles;
    private Material splashMat;
    private Texture2D splashTex;

    private ParticleSystem mistParticles;
    private Material mistMat;
    private Texture2D mistTex;

    private LineRenderer lightningLine;
    private Material lightningMat;

    // Audio
    private AudioSource outdoorRainSource;
    private AudioSource heavyRainSource;
    private AudioSource indoorRainSource;
    private AudioSource windSource;
    private AudioSource thunderSource;
    private AudioClip thunderClip;

    private bool outdoorRainPaused;
    private bool heavyRainPaused;
    private bool indoorRainPaused;
    private bool windPaused;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandWeatherSystem");
        obj.AddComponent<IslandWeatherSystem>();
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

        SetupAudio();
        SetWeather(WeatherType.Clear, true, false);
        stateDuration = Random.Range(160f, 240f);
    }

    void Start()
    {
        BuildWeatherVisuals();
        ApplyQualityPreset(GetActiveQualityPreset());
    }

    void OnDestroy()
    {
        if (cloudTex != null) Destroy(cloudTex);
        if (rainTex != null) Destroy(rainTex);
        if (splashTex != null) Destroy(splashTex);
        if (mistTex != null) Destroy(mistTex);
        if (cloudLowerMat != null) Destroy(cloudLowerMat);
        if (cloudUpperMat != null) Destroy(cloudUpperMat);
        if (rainMat != null) Destroy(rainMat);
        if (splashMat != null) Destroy(splashMat);
        if (mistMat != null) Destroy(mistMat);
        if (lightningMat != null) Destroy(lightningMat);
    }

    public string GetWeatherLabelUz()
    {
        switch (CurrentWeather)
        {
            case WeatherType.Cloudy: return Loc.T("Bulutli", "Cloudy", "Облачно");
            case WeatherType.Rain: return Loc.T("Yomg'ir", "Rain", "Дождь");
            case WeatherType.Storm: return Loc.T("Momaqaldiroqli bo'ron", "Thunderstorm", "Гроза");
            default: return Loc.T("Ochiq", "Clear", "Ясно");
        }
    }

    public string GetWeatherShortLabelUz()
    {
        switch (CurrentWeather)
        {
            case WeatherType.Cloudy: return Loc.T("Bulutli", "Cloudy", "Облачно");
            case WeatherType.Rain: return Loc.T("Yomg'ir", "Rain", "Дождь");
            case WeatherType.Storm: return Loc.T("Bo'ron", "Storm", "Шторм");
            default: return Loc.T("Ochiq", "Clear", "Ясно");
        }
    }

    public void SetWeather(WeatherType type, bool instant = false, bool notify = false)
    {
        CurrentWeather = type;
        stateElapsed = 0f;

        switch (type)
        {
            case WeatherType.Cloudy:
                targetCloud = 0.56f;
                targetRain = 0f;
                targetWind = 0.30f;
                targetFogAdd = 0.00018f;
                stateDuration = Random.Range(160f, 260f);
                break;

            case WeatherType.Rain:
                targetCloud = 0.86f;
                targetRain = 0.66f;
                targetWind = 0.68f;
                targetFogAdd = 0.00034f;
                stateDuration = Random.Range(160f, 280f);
                break;

            case WeatherType.Storm:
                targetCloud = 1.0f;
                targetRain = 1.0f;
                targetWind = 1.0f;
                targetFogAdd = 0.00058f;
                stateDuration = Random.Range(95f, 155f);
                nextLightningTimer = Random.Range(6f, 12f);
                break;

            default:
                targetCloud = 0f;
                targetRain = 0f;
                targetWind = 0.06f;
                targetFogAdd = 0f;
                stateDuration = Random.Range(180f, 300f);
                break;
        }

        if (type != WeatherType.Storm)
        {
            pendingThunder = false;
            boltRemaining = 0f;
            LightningFlash = 0f;
            flashAge = 10f;
            if (lightningLine != null && lightningLine.enabled) lightningLine.enabled = false;
        }

        if (instant)
        {
            CloudCoverage = targetCloud;
            RainIntensity = targetRain;
            WindIntensity = targetWind;
            WeatherFogDensityAdd = targetFogAdd;
            LightningFlash = 0f;
            flashAge = 10f;
            boltRemaining = 0f;
            pendingThunder = false;
            if (lightningLine != null && lightningLine.enabled) lightningLine.enabled = false;

            if (DayNightAtmosphereController.Instance != null)
            {
                DayNightAtmosphereController.Instance.ApplyLightingAndAtmosphere();
            }
        }

        if (notify)
        {
            FirstPersonPlayerController p = GetPlayer();
            if (p != null)
            {
                p.ShowNotification(GetWeatherNotificationText(type), 3.6f);
            }
        }
    }

    public void CycleWeatherManual()
    {
        int next = ((int)CurrentWeather + 1) % 4;
        SetWeather((WeatherType)next, false, true);
    }

    /// <summary>
    /// Berilgan nuqta tepasida qattiq tom/boshpana bor-yo'qligini aniqlaydi
    /// (o'yinchi uyining tomi, Oqsoqol kulbasi, kema kayutasi yoki qoya usti — daraxt barglari va NPC lardan mustasno).
    /// </summary>
    public static bool IsPositionSheltered(Vector3 worldPos)
    {
        Vector3 origin = worldPos + Vector3.up * 0.55f;
        RaycastHit[] hits = Physics.SphereCastAll(origin, 0.28f, Vector3.up, 16f, ~0, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return false;

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            Collider c = hit.collider;
            if (c == null || c.isTrigger) continue;
            if (c is TerrainCollider) continue;
            if (hit.distance <= 0.05f) continue;

            if (c.GetComponentInParent<FirstPersonPlayerController>() != null) continue;
            if (c.GetComponentInParent<ChoppableTree>() != null) continue;
            if (c.GetComponentInParent<Campfire>() != null) continue;
            if (c.GetComponentInParent<IslandMonsterAI>() != null) continue;
            if (c.GetComponentInParent<HermitCompanionDog>() != null) continue;
            if (c.GetComponentInParent<HermitAutonomousAI>() != null) continue;

            return true;
        }

        return false;
    }

    void Update()
    {
        FirstPersonPlayerController p = GetPlayer();
        int preset = GetActiveQualityPreset();
        if (preset != appliedQualityPreset)
        {
            ApplyQualityPreset(preset);
        }

        bool menuOpen = IslandDemoMenuManager.IsMenuOpen;
        bool introPlaying = (ShipwreckIntroManager.Instance != null && ShipwreckIntroManager.Instance.isCinematicPlaying)
                         || HermitIntroCinematic.isCinematicPlaying
                         || IslandDreamArenaSystem.IsDreamActive;
        bool onShip = (p == null || p.isOnShipDeck);
        bool underwater = (p != null && p.isHeadUnderwater);

        if (!menuOpen && !introPlaying && !onShip)
        {
            HandleManualKey(p);
        }

        float dt = Time.deltaTime;
        if (menuOpen || dt <= 0f)
        {
            UpdateAudio(Time.unscaledDeltaTime, true, true, false);
            return;
        }

        if (introPlaying || onShip)
        {
            LightningFlash = 0f;
            pendingThunder = false;
            boltRemaining = 0f;
            flashAge = 10f;
            if (lightningLine != null && lightningLine.enabled) lightningLine.enabled = false;
            UpdateVisuals(dt, p, true);
            UpdateAudio(dt, true, true, underwater);
            return;
        }

        UpdateNaturalWeatherCycle(dt);
        UpdateInterpolatedValues(dt);
        UpdateShelterCheck(dt, p);
        UpdateLightningAndThunder(dt, p, menuOpen);
        UpdateVisuals(dt, p, false);
        UpdateAudio(dt, false, false, underwater);
    }

    private FirstPersonPlayerController GetPlayer()
    {
        if (player == null)
        {
            player = FirstPersonPlayerController.Instance ?? FindAnyObjectByType<FirstPersonPlayerController>();
        }
        return player;
    }

    private int GetActiveQualityPreset()
    {
        return (IslandPerformanceOptimizer.Instance != null) ? IslandPerformanceOptimizer.Instance.currentPreset : 1;
    }

    private bool IsModalUiOpen()
    {
        return IslandDemoMenuManager.IsMenuOpen
            || IslandWorldMap.IsMapOpen
            || HermitBarterShop.IsShopOpen
            || IslandCargoStorage.IsAnyStorageOpen
            || IslandMysteryAndFinale.IsReadingNote;
    }

    private void HandleManualKey(FirstPersonPlayerController p)
    {
        if (p == null || IsModalUiOpen()) return;
        if (Input.GetKeyDown(KeyCode.O))
        {
            CycleWeatherManual();
        }
    }

    private void UpdateNaturalWeatherCycle(float dt)
    {
        stateElapsed += dt;
        if (stateElapsed < stateDuration) return;

        bool isNight = DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight;
        WeatherType next = PickNextNaturalWeather(CurrentWeather, isNight);
        SetWeather(next, false, true);
    }

    private static WeatherType PickNextNaturalWeather(WeatherType current, bool isNight)
    {
        switch (current)
        {
            case WeatherType.Clear:
                return WeatherType.Cloudy;

            case WeatherType.Cloudy:
            {
                float wClear = 38f;
                float wRain = 44f;
                float wStorm = isNight ? 24f : 18f;
                float r = Random.Range(0f, wClear + wRain + wStorm);
                if (r < wClear) return WeatherType.Clear;
                r -= wClear;
                return (r < wRain) ? WeatherType.Rain : WeatherType.Storm;
            }

            case WeatherType.Rain:
            {
                float wCloudy = 45f;
                float wStorm = isNight ? 35f : 28f;
                float wClear = 20f;
                float r = Random.Range(0f, wCloudy + wStorm + wClear);
                if (r < wCloudy) return WeatherType.Cloudy;
                r -= wCloudy;
                return (r < wStorm) ? WeatherType.Storm : WeatherType.Clear;
            }

            default: // Storm -> never jump directly to sunny Clear
                return Random.value < 0.55f ? WeatherType.Rain : WeatherType.Cloudy;
        }
    }

    private void UpdateInterpolatedValues(float dt)
    {
        CloudCoverage = Mathf.MoveTowards(CloudCoverage, targetCloud, 0.18f * dt);

        if (targetRain > RainIntensity)
        {
            if (CloudCoverage >= 0.52f)
            {
                RainIntensity = Mathf.MoveTowards(RainIntensity, targetRain, 0.14f * dt);
            }
        }
        else if (targetRain < RainIntensity)
        {
            RainIntensity = Mathf.MoveTowards(RainIntensity, targetRain, 0.26f * dt);
        }

        WindIntensity = Mathf.MoveTowards(WindIntensity, targetWind, 0.14f * dt);
        WeatherFogDensityAdd = Mathf.MoveTowards(WeatherFogDensityAdd, targetFogAdd, 0.00055f * dt);
        windAngle += dt * 0.018f;
    }

    private void UpdateShelterCheck(float dt, FirstPersonPlayerController p)
    {
        if (p == null || !IsRaining)
        {
            IsPlayerSheltered = false;
            shelterCheckTimer = 0f;
            return;
        }

        shelterCheckTimer -= dt;
        if (shelterCheckTimer <= 0f)
        {
            shelterCheckTimer = 0.2f;
            IsPlayerSheltered = IsPositionSheltered(p.transform.position);
        }
    }

    private void UpdateLightningAndThunder(float dt, FirstPersonPlayerController p, bool menuOpen)
    {
        bool stormCloudReady = (CurrentWeather == WeatherType.Storm && CloudCoverage >= 0.80f && RainIntensity >= 0.75f);
        if (!stormCloudReady)
        {
            pendingThunder = false;
            boltRemaining = 0f;
            LightningFlash = 0f;
            flashAge = 10f;
            if (lightningLine != null && lightningLine.enabled)
            {
                lightningLine.enabled = false;
            }
            return;
        }

        // Decay lightning flash with realistic double-flicker envelope (~0.48s)
        if (flashAge < 0.48f)
        {
            flashAge += dt;
            float env = 1f - Mathf.Clamp01(flashAge / 0.48f);
            float pulse = (flashAge < 0.09f)
                ? 1f
                : ((flashAge > 0.14f && flashAge < 0.25f) ? 0.85f : 0.45f);
            LightningFlash = env * pulse;
        }
        else
        {
            LightningFlash = 0f;
        }

        // Bolt visual flicker (~0.22s)
        if (lightningLine != null)
        {
            if (boltRemaining > 0f)
            {
                boltRemaining -= dt;
                float flicker = Mathf.Abs(Mathf.Sin((boltDuration - boltRemaining) * 48f));
                Color c = new Color(0.86f, 0.93f, 1.0f, Mathf.Clamp01(0.55f + 0.45f * flicker));
                lightningLine.startColor = c;
                lightningLine.endColor = new Color(c.r, c.g, c.b, c.a * 0.65f);
                lightningLine.enabled = boltRemaining > 0f && !menuOpen;
            }
            else if (lightningLine.enabled)
            {
                lightningLine.enabled = false;
            }
        }

        // Delayed thunder sound (strictly inside storm clouds)
        if (pendingThunder)
        {
            pendingThunderTimer -= dt;
            if (pendingThunderTimer <= 0f)
            {
                pendingThunder = false;
                if (stormCloudReady && thunderSource != null && thunderClip != null && !menuOpen && (p == null || !p.isHeadUnderwater))
                {
                    float shelterScale = IsPlayerSheltered ? 0.78f : 1.0f;
                    thunderSource.pitch = Random.Range(0.84f, 1.12f);
                    thunderSource.PlayOneShot(thunderClip, Mathf.Clamp01(0.95f * pendingThunderScale * shelterScale * IslandDemoMenuManager.SfxVolume));
                }
            }
        }

        // Schedule next storm strike
        if (stormCloudReady && p != null && !menuOpen)
        {
            nextLightningTimer -= dt;
            if (nextLightningTimer <= 0f)
            {
                nextLightningTimer = Random.Range(9f, 21f);
                TriggerLightningStrike(p);
            }
        }
    }

    private void TriggerLightningStrike(FirstPersonPlayerController p)
    {
        if (p == null) return;

        float dist = Random.Range(105f, 185f);
        if (cachedMainCam == null) cachedMainCam = Camera.main;
        float baseAngle = (cachedMainCam != null)
            ? Mathf.Atan2(cachedMainCam.transform.forward.x, cachedMainCam.transform.forward.z) + Random.Range(-0.95f, 0.95f)
            : Random.Range(0f, Mathf.PI * 2f);

        Vector3 dir = new Vector3(Mathf.Sin(baseAngle), 0f, Mathf.Cos(baseAngle));
        Vector3 strikeXZ = p.transform.position + dir * dist;
        float groundY = p.transform.position.y;
        if (Terrain.activeTerrain != null)
        {
            groundY = Terrain.activeTerrain.SampleHeight(strikeXZ) + Terrain.activeTerrain.transform.position.y;
        }

        Vector3 top = new Vector3(strikeXZ.x, groundY + 145f, strikeXZ.z);
        Vector3 bottom = new Vector3(strikeXZ.x + Random.Range(-10f, 10f), groundY + 16f, strikeXZ.z + Random.Range(-10f, 10f));

        if (lightningLine != null)
        {
            const int pts = 10;
            lightningLine.positionCount = pts;
            for (int i = 0; i < pts; i++)
            {
                float t = i / (float)(pts - 1);
                Vector3 pos = Vector3.Lerp(top, bottom, t);
                if (i > 0 && i < pts - 1)
                {
                    float jag = Mathf.Sin(t * Mathf.PI) * 9.5f;
                    pos.x += Random.Range(-jag, jag);
                    pos.z += Random.Range(-jag, jag);
                }
                lightningLine.SetPosition(i, pos);
            }
            lightningLine.enabled = true;
            boltRemaining = boltDuration;
        }

        flashAge = 0f;
        LightningFlash = 1.0f;

        float normDist = Mathf.InverseLerp(105f, 185f, dist);
        pendingThunderTimer = Mathf.Lerp(0.45f, 1.75f, normDist);
        pendingThunderScale = Mathf.Lerp(1.0f, 0.72f, normDist);
        pendingThunder = true;
    }

    private void UpdateVisuals(float dt, FirstPersonPlayerController p, bool suppressWeather)
    {
        if (visualsRoot == null) BuildWeatherVisuals();

        Vector3 anchor = (p != null) ? p.transform.position : Vector3.zero;
        Vector3 windDir = new Vector3(Mathf.Cos(windAngle), 0f, Mathf.Sin(windAngle)).normalized;

        // 1. Overcast dual storm cloud domes
        bool showClouds = !suppressWeather && CloudCoverage > 0.02f;
        if (cloudDomeLowerObj != null && cloudDomeLowerObj.activeSelf != showClouds) cloudDomeLowerObj.SetActive(showClouds);
        if (cloudDomeUpperObj != null && cloudDomeUpperObj.activeSelf != showClouds) cloudDomeUpperObj.SetActive(showClouds);

        if (showClouds)
        {
            bool isNight = DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight;
            bool isBloodMoon = IslandSurvivalVitals.IsBloodMoonActive && isNight;

            Color dayCol = RainIntensity <= 0.66f
                ? Color.Lerp(new Color(0.90f, 0.93f, 0.97f, 1f), new Color(0.56f, 0.61f, 0.68f, 1f), Mathf.InverseLerp(0f, 0.66f, RainIntensity))
                : Color.Lerp(new Color(0.56f, 0.61f, 0.68f, 1f), new Color(0.30f, 0.34f, 0.42f, 1f), Mathf.InverseLerp(0.66f, 1.0f, RainIntensity));

            Color baseCol = isBloodMoon
                ? new Color(0.26f, 0.06f, 0.06f, 1f)
                : (isNight ? new Color(0.10f, 0.13f, 0.19f, 1f) : dayCol);

            if (LightningFlash > 0.01f)
            {
                baseCol = Color.Lerp(baseCol, new Color(0.80f, 0.86f, 0.98f, 1f), Mathf.Clamp01(LightningFlash * 0.82f));
            }

            float lowerAlpha = RainIntensity > 0.02f
                ? Mathf.Lerp(0.62f, 0.84f, RainIntensity)
                : Mathf.Lerp(0f, 0.62f, Mathf.InverseLerp(0f, 0.56f, CloudCoverage));
            float upperAlpha = lowerAlpha * 0.72f;

            if (cloudDomeLowerObj != null && cloudLowerMat != null)
            {
                cloudDomeLowerObj.transform.position = new Vector3(anchor.x, anchor.y + 185f, anchor.z);
                Color lowerCol = new Color(baseCol.r, baseCol.g, baseCol.b, lowerAlpha);
                SetMatColor(cloudLowerMat, lowerCol);

                Vector2 uvLow = cloudLowerMat.mainTextureOffset;
                uvLow += new Vector2(windDir.x, windDir.z) * (0.008f + WindIntensity * 0.018f) * dt;
                uvLow.x %= 1f;
                uvLow.y %= 1f;
                cloudLowerMat.mainTextureOffset = uvLow;
                if (cloudLowerMat.HasProperty("_BaseMap")) cloudLowerMat.SetTextureOffset("_BaseMap", uvLow);
            }

            if (cloudDomeUpperObj != null && cloudUpperMat != null)
            {
                cloudDomeUpperObj.transform.position = new Vector3(anchor.x, anchor.y + 235f, anchor.z);
                Color upperCol = new Color(baseCol.r * 0.88f, baseCol.g * 0.90f, baseCol.b * 0.94f, upperAlpha);
                SetMatColor(cloudUpperMat, upperCol);

                Vector2 uvUp = cloudUpperMat.mainTextureOffset;
                uvUp += new Vector2(windDir.x * 0.85f - windDir.z * 0.35f, windDir.z * 0.85f + windDir.x * 0.35f) * (0.005f + WindIntensity * 0.011f) * dt;
                uvUp.x %= 1f;
                uvUp.y %= 1f;
                cloudUpperMat.mainTextureOffset = uvUp;
                if (cloudUpperMat.HasProperty("_BaseMap")) cloudUpperMat.SetTextureOffset("_BaseMap", uvUp);
            }
        }

        // 2. Rain & splash particles
        if (rainParticles != null)
        {
            bool underwater = (p != null && p.isHeadUnderwater);
            bool emitRain = !suppressWeather && !underwater && RainIntensity > 0.02f;

            if (cachedMainCam == null) cachedMainCam = Camera.main;
            Vector3 fwdXZ = (cachedMainCam != null) ? cachedMainCam.transform.forward : Vector3.forward;
            fwdXZ.y = 0f;
            if (fwdXZ.sqrMagnitude > 0.001f) fwdXZ.Normalize();
            else fwdXZ = Vector3.forward;

            rainParticles.transform.position = anchor + Vector3.up * 13.5f + fwdXZ * 2.5f;

            var em = rainParticles.emission;
            float maxRate = (appliedQualityPreset == 0) ? 280f : ((appliedQualityPreset == 2) ? 820f : 520f);
            em.rateOverTime = emitRain ? (maxRate * RainIntensity) : 0f;

            var vel = rainParticles.velocityOverLifetime;
            float vx = windDir.x * WindIntensity * 4.5f;
            float vz = windDir.z * WindIntensity * 4.5f;
            vel.x = new ParticleSystem.MinMaxCurve(vx, vx);
            vel.y = new ParticleSystem.MinMaxCurve(-22f, -18f);
            vel.z = new ParticleSystem.MinMaxCurve(vz, vz);

            if (rainMat != null)
            {
                bool isNight = DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight;
                Color rCol = isNight
                    ? new Color(0.58f, 0.68f, 0.85f, Mathf.Lerp(0.18f, 0.42f, RainIntensity))
                    : new Color(0.80f, 0.86f, 0.94f, Mathf.Lerp(0.24f, 0.48f, RainIntensity));
                SetMatColor(rainMat, rCol);
            }

            if (emitRain)
            {
                if (!rainParticles.isPlaying) rainParticles.Play();
            }
            else if (rainParticles.isEmitting)
            {
                rainParticles.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        // 3. Wind mist wisps (ONLY during real rain, subtle translucent drift)
        if (mistParticles != null)
        {
            bool underwater = (p != null && p.isHeadUnderwater);
            float mistFactor = Mathf.Clamp01((RainIntensity - 0.28f) / 0.72f);
            bool emitMist = !suppressWeather && !underwater && RainIntensity > 0.28f && mistFactor > 0.03f;

            mistParticles.transform.position = anchor + Vector3.up * 2.2f;

            var em = mistParticles.emission;
            float maxMistRate = currentMistMax * 0.35f;
            em.rateOverTime = emitMist ? (maxMistRate * mistFactor) : 0f;

            var vel = mistParticles.velocityOverLifetime;
            float mx = windDir.x * Mathf.Lerp(1.0f, 3.8f, WindIntensity);
            float mz = windDir.z * Mathf.Lerp(1.0f, 3.8f, WindIntensity);
            vel.x = new ParticleSystem.MinMaxCurve(mx * 0.7f, mx * 1.2f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.12f, 0.20f);
            vel.z = new ParticleSystem.MinMaxCurve(mz * 0.7f, mz * 1.2f);

            if (mistMat != null)
            {
                bool isNight = DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight;
                Color mCol = isNight
                    ? new Color(0.32f, 0.39f, 0.50f, Mathf.Lerp(0.025f, 0.055f, mistFactor))
                    : new Color(0.75f, 0.80f, 0.86f, Mathf.Lerp(0.03f, 0.065f, mistFactor));
                SetMatColor(mistMat, mCol);
            }

            if (emitMist)
            {
                if (!mistParticles.isPlaying) mistParticles.Play();
            }
            else if (mistParticles.isEmitting)
            {
                mistParticles.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }

    private void UpdateAudio(float dt, bool menuOpen, bool suppressed, bool underwater)
    {
        float ambScale = IslandDemoMenuManager.AmbientVolume;
        bool muteWeather = menuOpen || suppressed || underwater;

        float rainRatio = muteWeather ? 0f : RainIntensity;
        float shelterLerp = IsPlayerSheltered ? 1f : 0f;

        float targetOutdoor = rainRatio * (1f - shelterLerp * 0.82f) * 0.52f * ambScale;
        float targetHeavy = Mathf.Clamp01((rainRatio - 0.55f) / 0.45f) * (1f - shelterLerp * 0.75f) * 0.42f * ambScale;
        float targetIndoor = rainRatio * shelterLerp * 0.58f * ambScale;

        float windWeight = Mathf.InverseLerp(0.15f, 1.0f, WindIntensity);
        float targetWindVol = muteWeather ? 0f : windWeight * (IsPlayerSheltered ? 0.14f : 0.34f) * ambScale;

        UpdateLoopChannel(outdoorRainSource, ref outdoorRainPaused, targetOutdoor, dt);
        UpdateLoopChannel(heavyRainSource, ref heavyRainPaused, targetHeavy, dt);
        UpdateLoopChannel(indoorRainSource, ref indoorRainPaused, targetIndoor, dt);
        UpdateLoopChannel(windSource, ref windPaused, targetWindVol, dt);
    }

    private void UpdateLoopChannel(AudioSource src, ref bool isPaused, float targetVol, float dt)
    {
        if (src == null || src.clip == null) return;

        if (targetVol > 0.004f && !src.isPlaying)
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

        src.volume = Mathf.MoveTowards(src.volume, targetVol, 0.45f * dt);

        if (targetVol <= 0.001f && src.volume <= 0.002f && src.isPlaying)
        {
            src.volume = 0f;
            src.Pause();
            isPaused = true;
        }
    }

    private void ApplyQualityPreset(int preset)
    {
        appliedQualityPreset = preset;

        ParticleSystemCollisionQuality colQual;
        if (preset == 0)
        {
            currentRainMax = 280;
            currentSplashMax = 80;
            currentMistMax = 16;
            colQual = ParticleSystemCollisionQuality.Medium;
        }
        else if (preset == 2)
        {
            currentRainMax = 920;
            currentSplashMax = 320;
            currentMistMax = 42;
            colQual = ParticleSystemCollisionQuality.High;
        }
        else
        {
            currentRainMax = 560;
            currentSplashMax = 180;
            currentMistMax = 28;
            colQual = ParticleSystemCollisionQuality.High;
        }

        if (rainParticles != null)
        {
            var main = rainParticles.main;
            main.maxParticles = currentRainMax;
            var col = rainParticles.collision;
            col.quality = colQual;
        }

        if (splashParticles != null)
        {
            var main = splashParticles.main;
            main.maxParticles = currentSplashMax;
        }

        if (mistParticles != null)
        {
            var main = mistParticles.main;
            main.maxParticles = currentMistMax;
        }
    }

    private void SetupAudio()
    {
        outdoorRainSource = CreateLoopSource("Weather_RainOutdoor", "Assets/Audio/Real_RainLoop.mp3");
        heavyRainSource = CreateLoopSource("Weather_RainHeavy", "Assets/Audio/Real_HeavyRainLoop.mp3");
        indoorRainSource = CreateLoopSource("Weather_RainIndoor", "Assets/Audio/Real_RainIndoorLoop.mp3");
        windSource = CreateLoopSource("Weather_WindLoop", "Assets/Audio/Real_WindLoop.ogg");

        thunderClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Thunder.ogg")
                   ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/ThunderRumble.wav");

        GameObject thObj = new GameObject("Weather_ThunderSFX");
        thObj.transform.SetParent(transform, false);
        thunderSource = thObj.AddComponent<AudioSource>();
        thunderSource.spatialBlend = 0f;
        thunderSource.playOnAwake = false;
        thunderSource.volume = 1.0f;
    }

    private AudioSource CreateLoopSource(string childName, string assetPath)
    {
        GameObject child = new GameObject(childName);
        child.transform.SetParent(transform, false);
        AudioSource src = child.AddComponent<AudioSource>();
        src.clip = IslandAssetRegistry.Load<AudioClip>(assetPath);
        src.loop = true;
        src.spatialBlend = 0f;
        src.playOnAwake = false;
        src.volume = 0f;
        return src;
    }

    private void BuildWeatherVisuals()
    {
        if (visualsRoot != null) return;

        visualsRoot = new GameObject("Orol_ObHavo_Visuals");
        DontDestroyOnLoad(visualsRoot);

        BuildCloudDome();
        BuildRainAndSplashSystems();
        BuildWindMistSystem();
        BuildLightningBoltRenderer();
    }

    private void BuildCloudDome()
    {
        cloudTex = CreateOvercastCloudTexture();
        Shader cloudShader = IslandAssetRegistry.FindTransparentShader();

        cloudDomeLowerObj = CreateCloudLayerObject("Orol_Bulut_Gumbazi_Lower", cloudShader, new Vector2(3.0f, 3.0f), 2990, 680f, 95f, out cloudLowerMat);
        cloudDomeUpperObj = CreateCloudLayerObject("Orol_Bulut_Gumbazi_Upper", cloudShader, new Vector2(2.2f, 2.2f), 2988, 840f, 115f, out cloudUpperMat);
    }

    private GameObject CreateCloudLayerObject(string objName, Shader cloudShader, Vector2 tiling, int renderQueue, float radius, float domeDrop, out Material layerMat)
    {
        GameObject obj = new GameObject(objName);
        obj.transform.SetParent(visualsRoot.transform, false);

        MeshFilter mf = obj.AddComponent<MeshFilter>();
        MeshRenderer mr = obj.AddComponent<MeshRenderer>();
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.lightProbeUsage = LightProbeUsage.Off;

        layerMat = CreateUrpTransparentMat(cloudShader, cloudTex, new Color(0.88f, 0.91f, 0.96f, 0f), renderQueue, 0.35f);
        layerMat.mainTextureScale = tiling;
        if (layerMat.HasProperty("_BaseMap")) layerMat.SetTextureScale("_BaseMap", tiling);
        mr.sharedMaterial = layerMat;

        mf.sharedMesh = CreateCloudDomeMesh(36, 14, radius, domeDrop);
        obj.SetActive(false);
        return obj;
    }

    private void BuildRainAndSplashSystems()
    {
        Shader particleShader = IslandAssetRegistry.FindTransparentShader();

        // Splash sub-emitter
        GameObject splashObj = new GameObject("Orol_Yomgir_Sachrash_VFX");
        splashObj.transform.SetParent(visualsRoot.transform, false);
        splashParticles = splashObj.AddComponent<ParticleSystem>();

        var spMain = splashParticles.main;
        spMain.loop = false;
        spMain.playOnAwake = false;
        spMain.simulationSpace = ParticleSystemSimulationSpace.World;
        spMain.startLifetime = new ParticleSystem.MinMaxCurve(0.13f, 0.19f);
        spMain.startSpeed = new ParticleSystem.MinMaxCurve(0.22f, 0.55f);
        spMain.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.24f);
        spMain.gravityModifier = 0f;
        spMain.maxParticles = currentSplashMax;

        var spEm = splashParticles.emission;
        spEm.rateOverTime = 0f;
        spEm.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 1) });

        var spShape = splashParticles.shape;
        spShape.enabled = true;
        spShape.shapeType = ParticleSystemShapeType.Hemisphere;
        spShape.radius = 0.04f;

        var spSize = splashParticles.sizeOverLifetime;
        spSize.enabled = true;
        AnimationCurve sizeCurve = new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(1f, 1.15f));
        spSize.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

        splashTex = CreateSoftCircleTexture(true);
        splashMat = CreateUrpTransparentMat(particleShader, splashTex, new Color(0.82f, 0.88f, 0.96f, 0.32f), 3001);

        ParticleSystemRenderer spRen = splashObj.GetComponent<ParticleSystemRenderer>();
        spRen.renderMode = ParticleSystemRenderMode.Billboard;
        spRen.sharedMaterial = splashMat;
        spRen.shadowCastingMode = ShadowCastingMode.Off;
        spRen.receiveShadows = false;

        // Rain system
        GameObject rainObj = new GameObject("Orol_Yomgir_VFX");
        rainObj.transform.SetParent(visualsRoot.transform, false);
        rainParticles = rainObj.AddComponent<ParticleSystem>();

        var rMain = rainParticles.main;
        rMain.loop = true;
        rMain.playOnAwake = false;
        rMain.simulationSpace = ParticleSystemSimulationSpace.World;
        rMain.startLifetime = new ParticleSystem.MinMaxCurve(0.80f, 0.98f);
        rMain.startSpeed = new ParticleSystem.MinMaxCurve(0f, 0f);
        rMain.startSize = new ParticleSystem.MinMaxCurve(0.024f, 0.038f);
        rMain.gravityModifier = 0f;
        rMain.maxParticles = currentRainMax;

        var rEm = rainParticles.emission;
        rEm.rateOverTime = 0f;

        var rShape = rainParticles.shape;
        rShape.enabled = true;
        rShape.shapeType = ParticleSystemShapeType.Box;
        rShape.scale = new Vector3(24f, 1f, 24f);

        var rVel = rainParticles.velocityOverLifetime;
        rVel.enabled = true;
        rVel.space = ParticleSystemSimulationSpace.World;
        rVel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        rVel.y = new ParticleSystem.MinMaxCurve(-22f, -18f);
        rVel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

        var rCol = rainParticles.collision;
        rCol.enabled = true;
        rCol.type = ParticleSystemCollisionType.World;
        rCol.mode = ParticleSystemCollisionMode.Collision3D;
        rCol.lifetimeLoss = 1.0f;
        rCol.bounce = 0f;
        rCol.dampen = 1.0f;
        rCol.radiusScale = 0.25f;
        rCol.collidesWith = ~(1 << 2);
        rCol.quality = ParticleSystemCollisionQuality.High;

        var rSub = rainParticles.subEmitters;
        rSub.enabled = true;
        rSub.AddSubEmitter(splashParticles, ParticleSystemSubEmitterType.Collision, ParticleSystemSubEmitterProperties.InheritNothing, 1.0f);

        rainTex = CreateRainStreakTexture();
        rainMat = CreateUrpTransparentMat(particleShader, rainTex, new Color(0.80f, 0.86f, 0.94f, 0.42f), 3000);

        ParticleSystemRenderer rRen = rainObj.GetComponent<ParticleSystemRenderer>();
        rRen.renderMode = ParticleSystemRenderMode.Stretch;
        rRen.lengthScale = 6.5f;
        rRen.velocityScale = 0.035f;
        rRen.sharedMaterial = rainMat;
        rRen.shadowCastingMode = ShadowCastingMode.Off;
        rRen.receiveShadows = false;
    }

    private void BuildWindMistSystem()
    {
        Shader particleShader = IslandAssetRegistry.FindTransparentShader();

        GameObject mistObj = new GameObject("Orol_Shamol_Tuman_VFX");
        mistObj.transform.SetParent(visualsRoot.transform, false);
        mistParticles = mistObj.AddComponent<ParticleSystem>();

        var mMain = mistParticles.main;
        mMain.loop = true;
        mMain.playOnAwake = false;
        mMain.simulationSpace = ParticleSystemSimulationSpace.World;
        mMain.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.8f);
        mMain.startSpeed = new ParticleSystem.MinMaxCurve(0f, 0f);
        mMain.startSize = new ParticleSystem.MinMaxCurve(1.8f, 3.2f);
        mMain.maxParticles = currentMistMax;

        var mEm = mistParticles.emission;
        mEm.rateOverTime = 0f;

        var mShape = mistParticles.shape;
        mShape.enabled = true;
        mShape.shapeType = ParticleSystemShapeType.Box;
        mShape.scale = new Vector3(26f, 2.5f, 26f);

        var mVel = mistParticles.velocityOverLifetime;
        mVel.enabled = true;
        mVel.space = ParticleSystemSimulationSpace.World;
        mVel.x = new ParticleSystem.MinMaxCurve(1f, 2f);
        mVel.y = new ParticleSystem.MinMaxCurve(-0.1f, 0.2f);
        mVel.z = new ParticleSystem.MinMaxCurve(1f, 2f);

        var mColLife = mistParticles.colorOverLifetime;
        mColLife.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new GradientColorKey[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new GradientAlphaKey[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.35f), new GradientAlphaKey(0f, 1f) }
        );
        mColLife.color = new ParticleSystem.MinMaxGradient(g);

        mistTex = CreateSoftCircleTexture(false);
        mistMat = CreateUrpTransparentMat(particleShader, mistTex, new Color(0.75f, 0.80f, 0.86f, 0.055f), 2995);

        ParticleSystemRenderer mRen = mistObj.GetComponent<ParticleSystemRenderer>();
        mRen.renderMode = ParticleSystemRenderMode.Billboard;
        mRen.sharedMaterial = mistMat;
        mRen.shadowCastingMode = ShadowCastingMode.Off;
        mRen.receiveShadows = false;
    }

    private void BuildLightningBoltRenderer()
    {
        GameObject lObj = new GameObject("Orol_Chaqmoq_VFX");
        lObj.transform.SetParent(visualsRoot.transform, false);

        lightningLine = lObj.AddComponent<LineRenderer>();
        lightningLine.useWorldSpace = true;
        lightningLine.enabled = false;
        lightningLine.startWidth = 1.65f;
        lightningLine.endWidth = 0.55f;
        lightningLine.numCapVertices = 2;
        lightningLine.shadowCastingMode = ShadowCastingMode.Off;
        lightningLine.receiveShadows = false;

        Shader s = IslandAssetRegistry.FindTransparentShader();
        lightningMat = CreateUrpTransparentMat(s, Texture2D.whiteTexture, new Color(0.88f, 0.94f, 1.0f, 1.0f), 3100);
        lightningLine.sharedMaterial = lightningMat;
    }

    private static Material CreateUrpTransparentMat(Shader shader, Texture2D tex, Color col, int renderQueue, float fogInfluence = 0f)
    {
        Material mat = new Material(shader);
        mat.mainTexture = tex;
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
        if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", (int)CullMode.Off);
        if (mat.HasProperty("_UseVertexColor")) mat.SetFloat("_UseVertexColor", 1f);
        if (mat.HasProperty("_FogInfluence")) mat.SetFloat("_FogInfluence", fogInfluence);
        if (shader != null && shader.name.Contains("Universal Render Pipeline"))
        {
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }
        mat.renderQueue = renderQueue;
        SetMatColor(mat, col);
        return mat;
    }

    private static void SetMatColor(Material mat, Color col)
    {
        if (mat == null) return;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
        if (mat.HasProperty("_TintColor")) mat.SetColor("_TintColor", col);
    }

    private static Mesh CreateCloudDomeMesh(int radialSegments, int rings, float radius, float domeDrop)
    {
        Mesh mesh = new Mesh { name = "CloudDomeMesh" };
        int ringVerts = radialSegments + 1;
        int vertCount = 1 + rings * ringVerts;
        Vector3[] verts = new Vector3[vertCount];
        Vector2[] uvs = new Vector2[vertCount];
        Color[] colors = new Color[vertCount];
        int[] tris = new int[radialSegments * 3 + (rings - 1) * radialSegments * 6];

        verts[0] = Vector3.zero;
        uvs[0] = new Vector2(0.5f, 0.5f);
        colors[0] = Color.white;

        int vIdx = 1;
        for (int r = 1; r <= rings; r++)
        {
            float t = r / (float)rings;
            float rad = t * radius;
            float y = -(t * t) * domeDrop;
            float fade = 1f - Mathf.SmoothStep(0.40f, 0.98f, t);
            float alpha = fade * fade;

            for (int s = 0; s <= radialSegments; s++)
            {
                float ang = (s / (float)radialSegments) * Mathf.PI * 2f;
                float cosA = Mathf.Cos(ang);
                float sinA = Mathf.Sin(ang);

                verts[vIdx] = new Vector3(cosA * rad, y, sinA * rad);
                uvs[vIdx] = new Vector2(0.5f + cosA * t * 0.5f, 0.5f + sinA * t * 0.5f);
                colors[vIdx] = new Color(1f, 1f, 1f, alpha);
                vIdx++;
            }
        }

        int ti = 0;
        // Center fan (inward/downward facing)
        for (int s = 0; s < radialSegments; s++)
        {
            tris[ti++] = 0;
            tris[ti++] = 1 + s;
            tris[ti++] = 1 + s + 1;
        }

        // Concentric rings
        for (int r = 1; r < rings; r++)
        {
            int innerStart = 1 + (r - 1) * ringVerts;
            int outerStart = 1 + r * ringVerts;
            for (int s = 0; s < radialSegments; s++)
            {
                int a = innerStart + s;
                int b = a + 1;
                int c = outerStart + s;
                int d = c + 1;

                tris[ti++] = a;
                tris[ti++] = c;
                tris[ti++] = b;

                tris[ti++] = b;
                tris[ti++] = c;
                tris[ti++] = d;
            }
        }

        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.colors = colors;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Texture2D CreateRainStreakTexture()
    {
        const int w = 32;
        const int h = 64;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp
        };

        for (int y = 0; y < h; y++)
        {
            float v = y / (float)(h - 1);
            float verticalFade = Mathf.Sin(v * Mathf.PI);
            for (int x = 0; x < w; x++)
            {
                float dx = Mathf.Abs((x / (float)(w - 1)) - 0.5f) * 2f;
                float core = Mathf.Clamp01(1f - dx * 2.1f);
                float alpha = Mathf.Pow(core, 1.7f) * Mathf.Pow(verticalFade, 0.85f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        return tex;
    }

    private static Texture2D CreateSoftCircleTexture(bool ring)
    {
        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp
        };

        for (int y = 0; y < size; y++)
        {
            float ny = (y / (float)(size - 1)) * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = (x / (float)(size - 1)) * 2f - 1f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                float alpha;
                if (ring)
                {
                    float rim = Mathf.Clamp01(1f - Mathf.Abs(r - 0.58f) / 0.34f);
                    float centerSoft = Mathf.Clamp01(1f - r) * 0.35f;
                    alpha = Mathf.Clamp01(rim * 0.85f + centerSoft) * Mathf.Clamp01(1f - r);
                }
                else
                {
                    alpha = Mathf.Pow(Mathf.Clamp01(1f - r), 2.1f);
                }
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        return tex;
    }

    private static float TileableFbm(float u, float v)
    {
        // Seamless tileable noise across [0..1] via 4-corner blending
        float s0 = SampleCloudFbm(u, v);
        float s1 = SampleCloudFbm(u - 1f, v);
        float s2 = SampleCloudFbm(u, v - 1f);
        float s3 = SampleCloudFbm(u - 1f, v - 1f);

        float rx = Mathf.Lerp(s0, s1, u);
        float ry = Mathf.Lerp(s2, s3, u);
        return Mathf.Lerp(rx, ry, v);
    }

    private static float SampleCloudFbm(float u, float v)
    {
        float n1 = Mathf.PerlinNoise(u * 3.8f + 12.3f, v * 3.8f + 22.7f);
        float n2 = Mathf.PerlinNoise(u * 7.6f + 31.1f, v * 7.6f + 15.4f) * 0.5f;
        float n3 = Mathf.PerlinNoise(u * 15.2f + 43.8f, v * 15.2f + 37.2f) * 0.25f;
        float n4 = Mathf.PerlinNoise(u * 30.4f + 61.5f, v * 30.4f + 53.9f) * 0.125f;
        return (n1 + n2 + n3 + n4) / 1.875f;
    }

    private static Texture2D CreateOvercastCloudTexture()
    {
        const int size = 512;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Repeat
        };

        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = y / (float)size;
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size;
                float mainNoise = TileableFbm(u, v);
                float puffDetail = TileableFbm(Mathf.Repeat(u * 1.5f + 0.23f, 1f), Mathf.Repeat(v * 1.5f + 0.41f, 1f));
                float billow = mainNoise * 0.72f + puffDetail * 0.28f;
                float density = Mathf.Pow(Mathf.SmoothStep(0.30f, 0.78f, billow), 1.15f);

                float sunSample = TileableFbm(Mathf.Repeat(u + 0.018f, 1f), Mathf.Repeat(v + 0.018f, 1f));
                float topLight = Mathf.Clamp01(0.55f + (billow - sunSample) * 2.2f + (billow - 0.5f) * 0.45f);
                float shade = Mathf.Lerp(0.55f, 1.0f, Mathf.SmoothStep(0.25f, 0.85f, topLight));
                pixels[y * size + x] = new Color(shade, shade, Mathf.Min(1f, shade * 1.02f), density);
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    private static string GetWeatherNotificationText(WeatherType type)
    {
        switch (type)
        {
            case WeatherType.Cloudy:
                return Loc.T("<color=#B8C8DC>☁️ <b>OB-HAVO:</b> Osmonni bulutlar qopladi, shamol kuchaymoqda.</color>",
                             "<color=#B8C8DC>☁️ <b>WEATHER:</b> Clouds are gathering, wind is picking up.</color>",
                             "<color=#B8C8DC>☁️ <b>ПОГОДА:</b> Небо затянуло тучами, ветер усиливается.</color>");
            case WeatherType.Rain:
                return Loc.T("<color=#7EC8E3>🌧️ <b>YOMG'IR BOSHLANDI!</b> Tom ostiga kiring — gulxan ochiqda tezroq yonib ketadi.</color>",
                             "<color=#7EC8E3>🌧️ <b>IT STARTED RAINING!</b> Take cover — campfires burn out faster in rain.</color>",
                             "<color=#7EC8E3>🌧️ <b>НАЧАЛСЯ ДОЖДЬ!</b> Укройтесь под крышей — костёр под дождём гаснет быстрее.</color>");
            case WeatherType.Storm:
                return Loc.T("<color=#9BB8FF>⛈️ <b>MOMAQALDIROQLI BO'RON!</b> Chaqmoq va kuchli yomg'ir — boshpanada jon saqlang!</color>",
                             "<color=#9BB8FF>⛈️ <b>THUNDERSTORM!</b> Heavy rain and lightning — stay safe inside shelter!</color>",
                             "<color=#9BB8FF>⛈️ <b>ГРОЗОВОЙ ШТОРМ!</b> Молнии и ливень — переждите бурю в укрытии!</color>");
            default:
                return Loc.T("<color=#FFD97D>☀️ <b>OB-HAVO OCHILDI!</b> Osmon musaffo, shamol tindi.</color>",
                             "<color=#FFD97D>☀️ <b>SKIES CLEARED!</b> Clear sky and calm breeze.</color>",
                             "<color=#FFD97D>☀️ <b>ПОГОДА ПРОЯСНИЛАСЬ!</b> Ясное небо и тихий ветер.</color>");
        }
    }
}
