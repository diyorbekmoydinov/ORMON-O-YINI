using UnityEngine;

/// <summary>
/// Kemaning Okean to'lqinlarida real chayqalishi, oldinga suzishi va Shturval orqali Boshqarilishi.
/// - O'yinchi kemaning shturvali (Helm/Wheel) yoniga kelib [E] tugmasi bilan kemani bevosita boshqara oladi!
/// - [A / D] tugmalari bilan kemani chapga-o'ngga burish va 3D shturval g'ildiragini haqiqiy aylantirish.
/// - [W / S] tugmalari bilan yelkanlarni ko'tarib tezlashtirish (14 m/s gacha), to'xtatish yoki orqaga qaytarish.
/// - Kema to'lqinlarda real vertikal (Bobbing), yonbosh (Roll) va bo'ylama (Pitch) chayqaladi.
/// - O'yinchi palubada yurganda kema bilan birga silliq va qat'iy harakatlanadi.
/// - Yangi va Eski Input System'ni birdek 100% qo'llab-quvvatlaydi.
/// </summary>
public class ShipFloatingPhysics : MonoBehaviour
{
    public static ShipFloatingPhysics Instance { get; private set; }

    [Header("Oldinga Suzish va Tezlik (Sailing Speed)")]
    public bool isSailing = true;
    public float sailSpeed = 5.0f; // Hozirgi suzish tezligi
    public float minSailSpeed = -3.5f; // Orqaga harakat (sayozlikdan chiqish uchun)
    public float maxSailSpeed = 14.0f; // Maksimal yelkan tezligi
    public float acceleration = 3.2f;

    [Header("Kemani Burish (Steering & Heading)")]
    public float currentHeadingAngle = 180f; // Kemaning hozirgi yo'nalish burchagi
    public float turnSpeed = 26.0f; // Burilish tezligi (gradus/soniya)
    public bool isPlayerSteering = false; // O'yinchi hozir shturvalda turibdimi?
    public Transform wheelTransform; // Kemaning aylanuvchi 3D shturvali
    private float wheelVisualAngle = 0f; // Shturval g'ildiragining aylanish burchagi

    [Header("To'lqin va Suzish Fizikasi")]
    public float waterLevel = 0.0f; // Okean sathi balandligi
    public float baseDraft = -0.55f; // Kemaning suvga botish chuqurligi
    public float bobAmplitude = 0.45f;
    public float bobFrequency = 0.75f;

    [Header("Kema Chayqalish Burchaklari (Roll & Pitch)")]
    public float rollAmplitude = 5.0f;
    public float pitchAmplitude = 3.0f;
    public float swaySpeed = 0.65f;

    [Header("Bo'ron Holati (Storm Mode)")]
    public bool isStormMode = false;
    public bool isControlLost = false; // Bo'ron to'lqinlari shturvalni yulib ketganda boshqaruv yo'qoladi
    public float stormRollMultiplier = 2.5f;
    public float stormPitchMultiplier = 2.2f;

    [Header("Halokat Holati (Shipwrecked On Beach)")]
    public bool isWreckedOnBeach = false;
    public Vector3 wreckedPosition = new Vector3(830.0f, -0.45f, 1170.0f);
    public Quaternion wreckedRotation = Quaternion.Euler(6.5f, -148.0f, 15.0f);

    [Header("Palubadagi O'yinchi Barqarorligi")]
    private Vector3 currentCenterPos;
    private Quaternion lastShipRot;
    private Vector3 lastShipPos;
    private float timeOffset;
    private Terrain cachedTerrain;
    private GUIStyle cachedNavStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    void Awake()
    {
        if (gameObject.name.EndsWith(" (1)") || gameObject.name.EndsWith(" (2)"))
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
            return;
        }
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void Start()
    {
        currentCenterPos = transform.position;
        currentHeadingAngle = transform.eulerAngles.y;
        lastShipRot = transform.rotation;
        lastShipPos = transform.position;
        timeOffset = Random.Range(0f, 100f);
        cachedTerrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();

        FindWheelTransform();

        // Kemaning yelkanlarini shamol fizikasi bilan jonlantirish:
        ShipSailsWindMotion sailsMotion = GetComponent<ShipSailsWindMotion>();
        if (sailsMotion == null) sailsMotion = gameObject.AddComponent<ShipSailsWindMotion>();
        sailsMotion.InitializeSails();
    }

    void FindWheelTransform()
    {
        if (wheelTransform != null) return;

        // "Wheel" nomli 3D shturval transformini qidirish:
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name.Equals("Wheel", System.StringComparison.OrdinalIgnoreCase))
            {
                wheelTransform = t;
                break;
            }
        }
    }

    void Update()
    {
        float t = Time.time + timeOffset;
        FirstPersonPlayerController player = FirstPersonPlayerController.Instance ?? FindAnyObjectByType<FirstPersonPlayerController>();

        // 0. HALOKATGA UCHRAGAN KEMA SOHILDA QOYAGA BOTIB TURISHI (Grounded Wreck):
        if (isWreckedOnBeach)
        {
            isSailing = false;
            sailSpeed = 0f;
            isPlayerSteering = false;

            // To'lqin urilganda yog'ochning mayin g'ichirlashi va arzimas chayqalishi:
            float creakPitch = Mathf.Sin(t * 0.8f) * 0.35f;
            float creakRoll = Mathf.Cos(t * 0.9f) * 0.45f;
            float creakBobY = Mathf.Sin(t * 1.2f) * 0.04f;

            Vector3 wPos = wreckedPosition;
            wPos.y += creakBobY;
            transform.position = wPos;
            transform.rotation = wreckedRotation * Quaternion.Euler(creakPitch, 0f, creakRoll);

            if (player != null && player.isOnShipDeck)
            {
                player.SyncShipDeckPosition(transform);
            }
            lastShipPos = transform.position;
            lastShipRot = transform.rotation;
            return;
        }

        // 1. SHTURVAL BOSHQARUVI VA O'ZARO MUNOSABAT (Interactive Helm Steering):
        HandleHelmInteraction(player);

        // 2. KEMANING YO'NALISHI VA HARAKATI:
        Quaternion baseHeadingRot = Quaternion.Euler(0f, currentHeadingAngle, 0f);

        if (isSailing && Mathf.Abs(sailSpeed) > 0.01f)
        {
            Vector3 forwardMove = baseHeadingRot * Vector3.forward * sailSpeed * Time.deltaTime;
            currentCenterPos += forwardMove;
        }

        // 3. TO'LQIN CHAYQALISHI (Wave Bobbing, Roll & Pitch):
        float rollMult = isStormMode ? stormRollMultiplier : 1.0f;
        float pitchMult = isStormMode ? stormPitchMultiplier : 1.0f;
        float speedMult = isStormMode ? 1.4f : 1.0f;

        float realWave = RealisticOceanWater.GetWaveHeight(transform.position.x, transform.position.z, Time.time);
        float waveY = realWave * (isStormMode ? 1.8f : 1.0f);

        Vector3 nextPos = currentCenterPos;
        nextPos.y = waterLevel + baseDraft + waveY;

        // Sayozlikda yoki sohil qumida kema yer ostiga kirib ketmasligini ta'minlash:
        if (cachedTerrain == null) cachedTerrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (cachedTerrain != null)
        {
            float groundH = cachedTerrain.SampleHeight(transform.position) + cachedTerrain.transform.position.y;
            if (nextPos.y < groundH + baseDraft)
            {
                nextPos.y = groundH + baseDraft;
            }

            // Agar quruq sohilga kirib borsa, tezlikni tabiiy ravishda kamaytirish:
            if (groundH > 1.2f && sailSpeed > 0f)
            {
                sailSpeed = Mathf.Max(sailSpeed - acceleration * 2.5f * Time.deltaTime, 0f);
            }
        }

        transform.position = nextPos;

        float currentRoll = Mathf.Sin(t * swaySpeed * speedMult) * (rollAmplitude * rollMult)
                          + Mathf.Sin(t * 1.3f) * 1.0f;
        float currentPitch = Mathf.Cos(t * swaySpeed * 0.85f * speedMult) * (pitchAmplitude * pitchMult)
                           + Mathf.Cos(t * 1.6f) * 0.7f;

        Quaternion waveRot = Quaternion.Euler(currentPitch, 0f, currentRoll);
        transform.rotation = baseHeadingRot * waveRot;

        // 4. PALUBADAGI O'YINCHINI KEMA BILAN BIRGA SILJITISH VA QAT'IY BARQAROR SAQLASH:
        bool isBeachWake = ShipwreckIntroManager.Instance != null && ShipwreckIntroManager.Instance.isWakingUpOnBeach;
        if (player != null && player.isOnShipDeck && !isBeachWake)
        {
            player.SyncShipDeckPosition(transform);
        }

        lastShipPos = transform.position;
        lastShipRot = transform.rotation;
    }

    public Vector3 CurrentCenterPos
    {
        get => currentCenterPos;
        set => currentCenterPos = value;
    }

    /// <summary>
    /// Kema joylashuvi kinematik yoki saqlashdan qayta o'rnatilganda deltalarni tozalash:
    /// </summary>
    public void ResetPositionTracking()
    {
        lastShipPos = transform.position;
        lastShipRot = transform.rotation;
        currentCenterPos = transform.position;
    }

    /// <summary>
    /// O'yinchining shturval bilan munosabati va boshqaruvi:
    /// </summary>
    void HandleHelmInteraction(FirstPersonPlayerController player)
    {
        if (player == null) return;

        // Shturval turish nuqtasi (kapitan platformasi sathi, Z = -22.50m, Y = 8.35m):
        Vector3 helmStandPos = transform.TransformPoint(new Vector3(0f, 8.35f, -22.50f));
        Vector3 targetHelm = wheelTransform != null ? wheelTransform.position : helmStandPos;
        float distToHelm = Vector3.Distance(player.transform.position, targetHelm);

        bool ePressed = IsEKeyPressed();

        // 0. AGAR BO'RON TO'LQINLARI TUFAYLI BOSHQARUV YO'QOLGAN BO'LSA:
        if (isControlLost)
        {
            isPlayerSteering = false;
            wheelVisualAngle += 680f * Time.deltaTime;
            if (wheelTransform != null)
            {
                wheelTransform.localRotation = Quaternion.Euler(0f, 0f, -wheelVisualAngle);
            }
            if (distToHelm < 4.2f && player.isOnShipDeck)
            {
                player.SetInteractionPrompt(Loc.T(
                    "<color=#FF4444>⚠️ <b>BOSHQARUV YO'QOLDI!</b> To'lqinlar shturvalni aylantirib yubordi!</color>",
                    "<color=#FF4444>⚠️ <b>LOST CONTROL!</b> Waves spun the ship's helm out of control!</color>",
                    "<color=#FF4444>⚠️ <b>УПРАВЛЕНИЕ ПОТЕРЯНО!</b> Волны закрутили штурвал!</color>"
                ));
            }
            return;
        }

        // Shturvalga yaqinlashganda ko'rsatma (faqat o'yinchi yuqori palubada bo'lganda):
        bool isAtQuarterdeck = player.shipLocalDeckPos.y >= 6.0f && player.shipLocalDeckPos.z <= -19.5f;
        if (distToHelm < 3.8f && player.isOnShipDeck && (isAtQuarterdeck || isPlayerSteering))
        {
            if (!isPlayerSteering)
            {
                IslandInteractionFocus.RegisterCandidate(
                    "ship_helm",
                    Loc.T(
                        "⚓ [E] Kema Shturvalini Boshqarish (Erkin Suzish)",
                        "⚓ [E] Steer Ship Helm (Free Sailing)",
                        "⚓ [E] Встать за штурвал (Свободное плавание)"
                    ),
                    targetHelm,
                    3.8f,
                    0.35f,
                    false,
                    distToHelm,
                    0.5f,
                    () =>
                    {
                        isPlayerSteering = true;
                        player.StandUp();
                        player.ResetCameraPitch(-2f);
                        // Kapitan turish nuqtasiga silliq o'tish (kapitan maydonchasi 8.35m da baland, g'ururli kapitan nigohi):
                        player.shipLocalDeckPos = new Vector3(0f, 8.35f, -22.50f);
                        player.transform.rotation = transform.rotation;
                        player.SyncShipDeckPosition(transform);
                        player.ApplyActiveHotbarSlot();

                        player.ShowNotification(Loc.T(
                            "<color=#7CFC00>⚓ Kema boshqaruvi qo'lda! [A,D] Burish | [W] Oldinga | [S] Tormoz / Orqaga | [E] Bo'shatish</color>",
                            "<color=#7CFC00>⚓ Ship helm taken! [A,D] Turn | [W] Forward | [S] Brake / Reverse | [E] Release</color>",
                            "<color=#7CFC00>⚓ Штурвал в руках! [A,D] Поворот | [W] Вперёд | [S] Тормоз / Назад | [E] Отпустить</color>"
                        ), 4f);
                    });
            }
            else
            {
                IslandInteractionFocus.ConsumeThisFrame();
                player.SetInteractionPrompt(Loc.T(
                    "⚓ [E] Shturvalni Bo'shatish | [A,D] Burish | [W,S] Tezlik",
                    "⚓ [E] Release Helm | [A,D] Turn | [W,S] Speed",
                    "⚓ [E] Отпустить штурвал | [A,D] Поворот | [W,S] Скорость"
                ));
                if (ePressed)
                {
                    isPlayerSteering = false;
                    player.ShowNotification(Loc.T(
                        "<color=yellow>⚓ Shturval qo'yib yuborildi. Kema suzishda davom etadi, palubada erkin yura olasiz.</color>",
                        "<color=yellow>⚓ Helm released. The ship keeps sailing; you can walk around the deck.</color>",
                        "<color=yellow>⚓ Штурвал отпущен. Корабль продолжает плыть, можете гулять по палубе.</color>"
                    ), 3.5f);
                    player.ApplyActiveHotbarSlot();
                }
            }
        }

        // AGAR O'YINCHI HOZIR SHTURVALNI BOSHQARAYOTGAN BO'LSA:
        if (isPlayerSteering && player.isOnShipDeck)
        {
            // O'yinchini shturval oldida saqlash (aniq kapitan platformasi sathi 8.35m da):
            player.StandUp();
            player.shipLocalDeckPos = new Vector3(0f, 8.35f, -22.50f);
            player.SyncShipDeckPosition(transform);

            // 1. [A] va [D] orqali kemani chapga yoki o'ngga burish:
            float steerInput = GetSteerInput();
            currentHeadingAngle += steerInput * turnSpeed * Time.deltaTime;

            // 3D Shturval g'ildiragini silliq aylantirish:
            if (Mathf.Abs(steerInput) > 0.01f)
            {
                wheelVisualAngle = Mathf.Clamp(wheelVisualAngle + steerInput * 190f * Time.deltaTime, -540f, 540f);
            }
            else
            {
                wheelVisualAngle = Mathf.Lerp(wheelVisualAngle, 0f, Time.deltaTime * 3.0f);
            }

            if (wheelTransform != null)
            {
                wheelTransform.localRotation = Quaternion.Euler(0f, 0f, -wheelVisualAngle);
            }

            // 2. [W] va [S] orqali yelkan tezligini oshirish, sekinlashtirish yoki orqaga yurish:
            float throttleInput = GetThrottleInput();
            if (throttleInput > 0.01f)
            {
                sailSpeed = Mathf.Min(sailSpeed + acceleration * Time.deltaTime, maxSailSpeed);
            }
            else if (throttleInput < -0.01f)
            {
                sailSpeed = Mathf.Max(sailSpeed - acceleration * 1.5f * Time.deltaTime, minSailSpeed);
            }
        }
    }

    private bool IsEKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && kb.eKey.wasPressedThisFrame) return true;
#endif
        return Input.GetKeyDown(KeyCode.E);
    }

    private float GetSteerInput()
    {
        float val = 0f;
#if ENABLE_INPUT_SYSTEM
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null)
        {
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) val -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) val += 1f;
        }
#endif
        if (val == 0f)
        {
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) val -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) val += 1f;
        }
        return val;
    }

    private float GetThrottleInput()
    {
        float val = 0f;
#if ENABLE_INPUT_SYSTEM
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) val += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) val -= 1f;
        }
#endif
        if (val == 0f)
        {
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) val += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) val -= 1f;
        }
        return val;
    }

    public static string GetCompassDirection(float angle)
    {
        angle = (angle % 360f + 360f) % 360f;
        if (angle >= 337.5f || angle < 22.5f) return "Shimol (N)";
        if (angle >= 337.5f || angle < 22.5f) return Loc.T("Shimol (N)", "North (N)", "Север (N)");
        if (angle >= 22.5f && angle < 67.5f) return Loc.T("Shimoli-Sharq (NE)", "Northeast (NE)", "Северо-Восток (NE)");
        if (angle >= 67.5f && angle < 112.5f) return Loc.T("Sharq (E)", "East (E)", "Восток (E)");
        if (angle >= 112.5f && angle < 157.5f) return Loc.T("Janubi-Sharq (SE)", "Southeast (SE)", "Юго-Восток (SE)");
        if (angle >= 157.5f && angle < 202.5f) return Loc.T("Janub (S)", "South (S)", "Юг (S)");
        if (angle >= 202.5f && angle < 247.5f) return Loc.T("Janubi-G'arb (SW)", "Southwest (SW)", "Юго-Запад (SW)");
        if (angle >= 247.5f && angle < 292.5f) return Loc.T("G'arb (W)", "West (W)", "Запад (W)");
        return Loc.T("Shimoli-G'arb (NW)", "Northwest (NW)", "Северо-Запад (NW)");
    }

    public void SetStormMode(bool storm)
    {
        isStormMode = storm;
    }

    void OnGUI()
    {
        // O'yinchi kemani boshqarayotganda yuqori markazda navigatsiya paneli:
        if (isPlayerSteering)
        {
            if (cachedNavStyle == null)
            {
                cachedNavStyle = new GUIStyle(GUI.skin.box)
                {
                    fontSize = 15,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                cachedNavStyle.normal.textColor = new Color(1f, 0.95f, 0.65f);
            }

            string compass = GetCompassDirection(currentHeadingAngle);
            string revWord = Loc.T("(Orqaga)", "(Reverse)", "(Назад)");
            string speedTxt = sailSpeed >= 0f ? $"{sailSpeed:F1} m/s" : $"{sailSpeed:F1} m/s {revWord}";

            float w = 680f;
            float h = 44f;
            Rect r = new Rect((Screen.width - w) * 0.5f, 18f, w, h);
            GUI.Box(r,
                Loc.T($"🧭 Yo'nalish: {currentHeadingAngle:F0}° ({compass}) | ⚡ Tezlik: {speedTxt} | [A,D] Burish | [W,S] Tezlik | [E] Chiqish",
                      $"🧭 Heading: {currentHeadingAngle:F0}° ({compass}) | ⚡ Speed: {speedTxt} | [A,D] Steer | [W,S] Throttle | [E] Leave Helm",
                      $"🧭 Курс: {currentHeadingAngle:F0}° ({compass}) | ⚡ Скорость: {speedTxt} | [A,D] Руль | [W,S] Ход | [E] Уйти"),
                cachedNavStyle);
        }
    }
}
