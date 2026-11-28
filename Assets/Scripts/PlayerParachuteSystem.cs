using UnityEngine;

/// <summary>
/// Haqiqiy Parashyut Tizimi (Realistic Skydiving Parachute System):
/// - Tog' cho'qqisidan, qoyadan yoki Havo Sharidan sakraganda havoda [Space] bosib parashyutni ochish mumkin!
/// - Silliq 3D gumbazli 12-bo'limli parashyut gumbazi (qizil-oltin-oq chiziqli) va 8 ta osma arqon bilan ochiladi.
/// - [W/A/S/D] va sichqoncha bilan havoda erkin boshqarib, yumshoq qo'nish imkoniyati!
/// </summary>
public class PlayerParachuteSystem : MonoBehaviour
{
    public static PlayerParachuteSystem Instance { get; private set; }
    public static bool IsParachuting => Instance != null && Instance.isParachuteOpen;

    public bool isParachuteOpen = false;
    public bool hasParachutePacked = false; // Boshida parashyut bo'lmaydi — Oqsoqoldan yasab olinadi!
    public int parachuteCount = 0;          // Parashyutlar soni
    public int parachuteTier = 1;           // 1 = Oddiy (1 martalik), 2 = Mustahkam (Kuchaytirilgan, 3 martalik)
    public int parachuteSpeedLevel = 1;     // 1 = 13.5m/s, 2 = 20m/s, 3 = 27.5m/s+Turbo, 4 = 36m/s+Turbo
    public int parachuteDurability = 0;     // Foydalanish zaxirasi
    public float glideForwardSpeed = 13.5f;
    public float descentSpeed = 3.4f;
    public float turnSpeed = 65.0f;

    private FirstPersonPlayerController player;
    private CharacterController playerCC;
    private Terrain cachedTerrain;

    private GameObject canopyRoot;
    private GameObject landedParachuteObj;
    private GameObject hermitParachutePickupObj;
    private float openProgress = 0f;
    private float openGraceTimer = 0f;
    private AudioSource windAudio;
    private AudioSource sfxAudio;
    private AudioClip pickSfx;
    private AudioClip openSfx;
    private AudioClip landSfx;
    private GUIStyle hudStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("PlayerParachuteSystem");
        obj.AddComponent<PlayerParachuteSystem>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        windAudio = gameObject.AddComponent<AudioSource>();
        windAudio.spatialBlend = 0f;
        windAudio.loop = true;
        windAudio.volume = 0f;
        AudioClip windClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_WindLoop.ogg")
                          ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/OceanAmbience.wav");
        if (windClip != null) windAudio.clip = windClip;

        sfxAudio = gameObject.AddComponent<AudioSource>();
        sfxAudio.spatialBlend = 0f;
        sfxAudio.loop = false;
        sfxAudio.playOnAwake = false;
        sfxAudio.volume = 1.0f;
        pickSfx = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Pickup.ogg")
               ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HitSound.wav");
        openSfx = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ParachuteOpen.wav")
               ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/JumpSound.wav");
        landSfx = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/LandSound.wav");
    }

    void Update()
    {
        if (IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen) return;

        if (player == null)
        {
            player = FirstPersonPlayerController.Instance;
            if (player == null) player = FindAnyObjectByType<FirstPersonPlayerController>();
            if (player != null) playerCC = player.GetComponent<CharacterController>();
            return;
        }

        if (cachedTerrain == null)
        {
            cachedTerrain = Terrain.activeTerrain;
            if (cachedTerrain == null) cachedTerrain = FindAnyObjectByType<Terrain>();
        }

        if (player.isOnShipDeck || IslandHotAirBalloon.IsPlayerFlying || player.isSwimming || player.isIntroCutsceneActive)
        {
            if (isParachuteOpen) CloseParachute();
            return;
        }

        // Parashyut faqat Havo Sharidan [F] bosib sakraganda ochiladi; oddiy yurish/sakrashda ochilmaydi!
        if (isParachuteOpen)
        {
            float alt = GetAltitudeAboveGround();
            bool grounded = (playerCC != null && playerCC.isGrounded) || alt < 0.35f;
            HandleParachuteFlight(alt, grounded);
        }
    }

    public void PackParachute()
    {
        AddParachute(1);
    }

    public void AddParachute(int count = 1)
    {
        parachuteCount += count;
        hasParachutePacked = true;
        if (parachuteTier < 2)
        {
            parachuteTier = 1;
            parachuteDurability = parachuteCount;
        }
        else
        {
            parachuteDurability = Mathf.Max(parachuteDurability, 3);
        }
        ApplySpeedLevelStats();

        if (landedParachuteObj != null)
        {
            Destroy(landedParachuteObj);
            landedParachuteObj = null;
        }
        if (hermitParachutePickupObj != null)
        {
            Destroy(hermitParachutePickupObj);
            hermitParachutePickupObj = null;
        }
        if (pickSfx != null && sfxAudio != null)
        {
            sfxAudio.pitch = 1.0f;
            sfxAudio.PlayOneShot(pickSfx, 0.85f * IslandDemoMenuManager.SfxVolume);
        }
        if (player != null)
        {
            player.ShowNotification(Loc.T(
                "<color=#7CFC00>🪂 Parashyut olindi! Endi faqat Havo Sharidan [F] bilan parashyutda sakrashingiz mumkin.</color>",
                "<color=#7CFC00>🪂 Parachute obtained! You can now skydive from the Hot Air Balloon with [F].</color>",
                "<color=#7CFC00>🪂 Парашют получен! Теперь можно прыгать с воздушного шара [F].</color>"
            ), 4.0f);
        }
    }

    public void ApplySpeedLevelStats()
    {
        parachuteSpeedLevel = Mathf.Clamp(parachuteSpeedLevel, 1, 4);
        switch (parachuteSpeedLevel)
        {
            case 1:
                glideForwardSpeed = 15.0f;
                descentSpeed = 3.2f;
                turnSpeed = 68.0f;
                break;
            case 2:
                glideForwardSpeed = 24.0f;
                descentSpeed = 2.4f;
                turnSpeed = 82.0f;
                break;
            case 3:
                glideForwardSpeed = 34.0f;
                descentSpeed = 1.8f;
                turnSpeed = 96.0f;
                break;
            case 4:
                glideForwardSpeed = 46.0f;
                descentSpeed = 1.2f;
                turnSpeed = 110.0f;
                break;
        }
    }

    public int GetNextSpeedUpgradeCost()
    {
        switch (parachuteSpeedLevel)
        {
            case 1: return 15;
            case 2: return 35;
            case 3: return 60;
            default: return 0;
        }
    }

    public float GetSpeedForLevel(int lvl)
    {
        switch (Mathf.Clamp(lvl, 1, 4))
        {
            case 1: return 15.0f;
            case 2: return 24.0f;
            case 3: return 34.0f;
            default: return 46.0f;
        }
    }

    public Vector3? GetHermitPickupPosition()
    {
        if (hermitParachutePickupObj != null) return hermitParachutePickupObj.transform.position;
        return null;
    }

    public void UpgradeParachuteSpeed()
    {
        if (parachuteSpeedLevel >= 4) return;
        parachuteSpeedLevel = Mathf.Clamp(parachuteSpeedLevel + 1, 1, 4);
        parachuteTier = 2;
        parachuteCount = Mathf.Max(parachuteCount, 1);
        parachuteDurability = Mathf.Max(parachuteDurability, 3);
        hasParachutePacked = true;
        ApplySpeedLevelStats();

        if (hermitParachutePickupObj != null)
        {
            Destroy(hermitParachutePickupObj);
            hermitParachutePickupObj = null;
        }
        if (pickSfx != null && sfxAudio != null)
        {
            sfxAudio.pitch = 1.12f;
            sfxAudio.PlayOneShot(pickSfx, 0.9f * IslandDemoMenuManager.SfxVolume);
        }
        if (player != null)
        {
            string turboNote = (parachuteSpeedLevel >= 3) ? " + [Shift] TURBO!" : "";
            player.ShowNotification(Loc.T(
                $"<color=#FFD700>⚡ <b>PARASHYUT DARAJASI OSHIRILDI (Lv.{parachuteSpeedLevel}/4)!</b>\nYangi parvoz tezligi: <b>{glideForwardSpeed:F0} m/s</b>{turboNote}</color>",
                $"<color=#FFD700>⚡ <b>PARACHUTE UPGRADED (Lv.{parachuteSpeedLevel}/4)!</b>\nNew glide speed: <b>{glideForwardSpeed:F0} m/s</b>{turboNote}</color>",
                $"<color=#FFD700>⚡ <b>ПАРАШЮТ УЛУЧШЕН (Ур.{parachuteSpeedLevel}/4)!</b>\nНовая скорость: <b>{glideForwardSpeed:F0} м/с</b>{turboNote}</color>"
            ), 5.0f);
        }
    }

    public void SpawnParachutePickupNearHermit(bool forceRespawn = false)
    {
        if (hermitParachutePickupObj != null)
        {
            Destroy(hermitParachutePickupObj);
            hermitParachutePickupObj = null;
        }
    }

    /// <summary>
    /// Oqsoqoldan parashyutni kuchaytirish (Mustahkam, uzoq uchuvchi va sekin qo'nuvchi):
    /// </summary>
    public void UpgradeParachute()
    {
        UpgradeParachuteSpeed();
    }

    public void OpenParachute(bool forceOpen = false)
    {
        if (player == null)
        {
            player = FirstPersonPlayerController.Instance;
            if (player == null) player = FindAnyObjectByType<FirstPersonPlayerController>();
            if (player != null) playerCC = player.GetComponent<CharacterController>();
        }
        if (isParachuteOpen || player == null) return;
        if (!hasParachutePacked && !forceOpen) return;

        // Abadiy qayta taxlanadigan parashyut (qo'ngandan keyin yo'qolib ketmaydi!):
        parachuteCount = Mathf.Max(1, parachuteCount);
        hasParachutePacked = true;

        isParachuteOpen = true;
        openProgress = 0.05f;
        openGraceTimer = 0.65f; // Ochilgan zahoti eski isGrounded holati tufayli yopilib ketmasligi uchun!

        if (canopyRoot == null)
        {
            BuildRealisticParachuteCanopy();
        }
        canopyRoot.SetActive(true);
        canopyRoot.transform.SetParent(player.transform, false);
        canopyRoot.transform.localPosition = new Vector3(0f, 1.15f, 0.30f);
        canopyRoot.transform.localRotation = Quaternion.identity;
        canopyRoot.transform.localScale = Vector3.one * 0.12f;

        if (windAudio != null && windAudio.clip != null && !windAudio.isPlaying)
        {
            windAudio.pitch = 1.45f;
            windAudio.Play();
        }

        if (openSfx != null && sfxAudio != null)
        {
            sfxAudio.pitch = 1.0f;
            sfxAudio.PlayOneShot(openSfx, 0.9f * IslandDemoMenuManager.SfxVolume);
        }

        player.ShowNotification(Loc.T(
            "<color=#7CFC00>🪂 <b>PARASHYUT OCHILDI!</b> [W/A/S/D] bilan yo'nalishni boshqaring, [C] bilan tushish!</color>",
            "<color=#7CFC00>🪂 <b>PARACHUTE OPENED!</b> Steer with [W/A/S/D], press [C] to detach!</color>",
            "<color=#7CFC00>🪂 <b>ПАРАШЮТ РАСКРЫТ!</b> Управление [W/A/S/D], отцепиться [C]!</color>"
        ), 4.0f);
    }

    public void CloseParachute(bool dropOnGround = false)
    {
        isParachuteOpen = false;
        openProgress = 0f;

        if (dropOnGround && canopyRoot != null && player != null)
        {
            if (landedParachuteObj != null) Destroy(landedParachuteObj);
        }
        hasParachutePacked = (parachuteCount > 0);

        if (canopyRoot != null) canopyRoot.SetActive(false);
        if (windAudio != null)
        {
            windAudio.volume = 0f;
            windAudio.Stop();
        }
    }

    private void HandleParachuteFlight(float altitude, bool grounded)
    {
        float dt = Time.deltaTime;
        if (openGraceTimer > 0f) openGraceTimer -= dt;

        bool canLand = (openGraceTimer <= 0f) && (grounded || altitude <= 0.55f);
        if (canLand || player.isInWater || Input.GetKeyDown(KeyCode.C))
        {
            bool landedOnDry = canLand && !player.isInWater;
            CloseParachute(landedOnDry);
            if (landSfx != null && sfxAudio != null)
            {
                sfxAudio.pitch = 1.0f;
                sfxAudio.PlayOneShot(landSfx, 0.75f * IslandDemoMenuManager.SfxVolume);
            }
            if (landedOnDry)
            {
                parachuteCount = Mathf.Max(1, parachuteCount);
                hasParachutePacked = true;
                player.ShowNotification(Loc.T(
                    "<color=#7CFC00>🪂 Xavfsiz qo'ndingiz! Havo Sharidan [F] bosib yana sakrashingiz mumkin.</color>",
                    "<color=#7CFC00>🪂 Safe landing! Press [F] from the Hot Air Balloon to jump again.</color>",
                    "<color=#7CFC00>🪂 Мягкая посадка! Нажмите [F] на воздушном шаре, чтобы прыгнуть снова.</color>"
                ), 4.0f);
            }
            return;
        }

        // Parashyut gumbazining chiroyli shishib ochilishi (bloom animation):
        openProgress = Mathf.MoveTowards(openProgress, 1.0f, dt * 3.4f);
        if (canopyRoot != null)
        {
            float bloom = Mathf.SmoothStep(0.12f, 1.0f, openProgress);
            canopyRoot.transform.localScale = new Vector3(bloom, bloom, bloom);
        }

        // Boshqaruv:
        float h = Input.GetAxisRaw("Horizontal");
        float v = Input.GetAxisRaw("Vertical");

        // Kamera qaragan tomonga yumshoq parvoz:
        Transform camTr = player.cameraTransform != null ? player.cameraTransform : player.transform;
        Vector3 fwd = camTr.forward; fwd.y = 0f; if (fwd.sqrMagnitude < 0.001f) fwd = player.transform.forward;
        fwd.Normalize();
        Vector3 right = camTr.right; right.y = 0f; right.Normalize();

        ApplySpeedLevelStats();
        float forwardBoost = Mathf.Lerp(0.65f, 1.45f, (v + 1f) * 0.5f);
        float turboAdd = (parachuteSpeedLevel >= 3 && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)))
            ? (parachuteSpeedLevel >= 4 ? 12.0f : 8.0f)
            : 0f;
        float sinkRate = (v > 0.2f) ? (descentSpeed * 1.25f) : ((v < -0.2f) ? (descentSpeed * 0.72f) : descentSpeed);

        Vector3 moveVec = (fwd * (glideForwardSpeed * forwardBoost + turboAdd) + right * (h * 7.5f) + Vector3.down * sinkRate);

        // Parashyutda ham suv narigi tomonidagi quyuq tuman chegarasidan o'tib ketmaslik:
        Vector3 candPos = player.transform.position + moveVec * dt;
        float metricDist = IslandRealismEnhancer.EvaluateIslandFogMetric(candPos.x, candPos.z);
        float maxFogR = IslandRealismEnhancer.MAX_FLIGHT_BEFORE_FOG_RADIUS;
        if (metricDist > maxFogR)
        {
            Vector2 radialOut = IslandRealismEnhancer.EvaluateIslandFogOutwardNormal(candPos.x, candPos.z);
            float outDot = Vector2.Dot(new Vector2(moveVec.x, moveVec.z), radialOut);
            if (outDot > 0f)
            {
                moveVec.x -= radialOut.x * outDot;
                moveVec.z -= radialOut.y * outDot;
            }
        }

        if (playerCC != null && playerCC.enabled)
        {
            playerCC.Move(moveVec * dt);
        }
        else
        {
            player.transform.position += moveVec * dt;
        }

        // Parashyutning havoda tabiiy chayqalishi:
        if (canopyRoot != null)
        {
            float swayZ = -h * 12f + Mathf.Sin(Time.time * 1.8f) * 2.5f;
            float swayX = v * 7f + Mathf.Cos(Time.time * 1.5f) * 1.5f;
            canopyRoot.transform.localRotation = Quaternion.Slerp(canopyRoot.transform.localRotation, Quaternion.Euler(swayX, 0f, swayZ), dt * 4f);
        }

        if (windAudio != null)
        {
            windAudio.volume = Mathf.Lerp(windAudio.volume, 0.32f * IslandDemoMenuManager.AmbientVolume, dt * 3f);
        }
    }

    public float GetAltitudeAboveGround()
    {
        if (player == null) return 0f;
        float groundY = 0f;
        if (cachedTerrain != null)
        {
            groundY = cachedTerrain.SampleHeight(player.transform.position) + cachedTerrain.transform.position.y;
        }
        groundY = Mathf.Max(groundY, 0f);
        return Mathf.Max(0f, player.transform.position.y - groundY);
    }

    /// <summary>
    /// Haqiqiy egri 3D Parashyut Gumbazi (12-bo'limli yarim shar gumbaz + 8 ta ingichka arqon):
    /// </summary>
    private void BuildRealisticParachuteCanopy()
    {
        canopyRoot = new GameObject("Player_Real_Parachute_Canopy");
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) urpLit = Shader.Find("Standard");

        // 1. Silliq 3D gumbaz meshi (Arched 12-Gore Dome Canopy):
        GameObject domeObj = new GameObject("Parachute_Dome_Mesh");
        domeObj.transform.SetParent(canopyRoot.transform, false);
        domeObj.transform.localPosition = new Vector3(0f, 3.25f, 0f);

        MeshFilter mf = domeObj.AddComponent<MeshFilter>();
        MeshRenderer mr = domeObj.AddComponent<MeshRenderer>();
        mf.sharedMesh = BuildCanopyDomeMesh(24, 8, 2.75f, 1.35f);

        // Qizil-oltin-oq chiziqli parashyut matosi teksturasi:
        Texture2D canopyTex = BuildParachuteStripeTexture(256, 64);
        Material canopyMat = new Material(urpLit);
        canopyMat.SetTexture("_BaseMap", canopyTex);
        canopyMat.mainTexture = canopyTex;
        canopyMat.color = Color.white;
        canopyMat.SetFloat("_Smoothness", 0.25f);
        mr.sharedMaterial = canopyMat;

        // Foydalanuvchi talabiga binoan parashyut iplari (arqonlari) olib tashlandi — faqat toza egri gumbaz ko'rinadi!
    }

    private Mesh BuildCanopyDomeMesh(int segU, int segV, float radius, float domeHeight)
    {
        Vector3[] verts = new Vector3[(segU + 1) * (segV + 1)];
        Vector2[] uvs = new Vector2[verts.Length];

        for (int j = 0; j <= segV; j++)
        {
            float v = j / (float)segV; // 0 = chet, 1 = tepa markaz
            float phi = v * Mathf.PI * 0.48f;
            float r = Mathf.Cos(phi) * radius;
            float y = Mathf.Sin(phi) * domeHeight;

            for (int i = 0; i <= segU; i++)
            {
                float u = i / (float)segU;
                float theta = u * Mathf.PI * 2f;
                // Har bir parashyut bo'limi (gore) orasida engil shishgan qovurg'a effekti:
                float puff = 1.0f + Mathf.Abs(Mathf.Sin(u * 12f * Mathf.PI)) * 0.045f * (1f - v);
                int idx = j * (segU + 1) + i;
                verts[idx] = new Vector3(Mathf.Cos(theta) * r * puff, y, Mathf.Sin(theta) * r * puff);
                uvs[idx] = new Vector2(u, v);
            }
        }

        int[] tris = new int[segU * segV * 12];
        int ti = 0;
        for (int j = 0; j < segV; j++)
        {
            for (int i = 0; i < segU; i++)
            {
                int r1 = j * (segU + 1) + i;
                int r2 = (j + 1) * (segU + 1) + i;
                // Tashqi va ichki (ostidan ko'rinadigan!) yuzlar:
                tris[ti++] = r1;     tris[ti++] = r2;     tris[ti++] = r1 + 1;
                tris[ti++] = r1 + 1; tris[ti++] = r2;     tris[ti++] = r2 + 1;
                tris[ti++] = r1 + 1; tris[ti++] = r2;     tris[ti++] = r1;
                tris[ti++] = r2 + 1; tris[ti++] = r2;     tris[ti++] = r1 + 1;
            }
        }

        Mesh m = new Mesh();
        m.name = "Realistic_Parachute_Dome";
        m.vertices = verts;
        m.uv = uvs;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private Texture2D BuildParachuteStripeTexture(int w, int h)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color cRed = new Color(0.88f, 0.18f, 0.12f);
        Color cOrange = new Color(0.96f, 0.58f, 0.10f);
        Color cCream = new Color(0.95f, 0.94f, 0.89f);
        Color seam = new Color(0.18f, 0.16f, 0.15f);

        Color[] cols = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                float goreF = u * 12f;
                int goreIdx = Mathf.FloorToInt(goreF) % 12;
                float localU = goreF - Mathf.Floor(goreF);

                Color c = (goreIdx % 3 == 0) ? cRed : ((goreIdx % 3 == 1) ? cCream : cOrange);
                if (localU < 0.04f || localU > 0.96f) c = Color.Lerp(c, seam, 0.65f);
                cols[y * w + x] = c;
            }
        }
        tex.SetPixels(cols);
        tex.Apply();
        return tex;
    }

    void OnGUI()
    {
        if (IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen || player == null) return;
        if (player.isOnShipDeck || IslandHotAirBalloon.IsPlayerFlying || player.isIntroCutsceneActive) return;
        if (!isParachuteOpen) return;

        if (hudStyle == null)
        {
            hudStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                richText = true
            };
            hudStyle.normal.textColor = new Color(0.75f, 1.0f, 0.82f);
        }

        float alt = GetAltitudeAboveGround();
        float w = 660f;
        string turboHint = parachuteSpeedLevel >= 3 ? "  •  [Shift] Turbo" : "";
        GUI.Box(new Rect((Screen.width - w) * 0.5f, 16f, w, 38f),
            Loc.T($"🪂 <b>PARASHYUT ({glideForwardSpeed:F0} m/s)</b>  |  Balandlik: <b>{alt:F0}m</b>  |  [W/A/S/D]{turboHint}  •  [C] Yig'ish",
                  $"🪂 <b>PARACHUTE ({glideForwardSpeed:F0} m/s)</b>  |  Altitude: <b>{alt:F0}m</b>  |  [W/A/S/D]{turboHint}  •  [C] Release",
                  $"🪂 <b>ПАРАШЮТ ({glideForwardSpeed:F0} м/с)</b>  |  Высота: <b>{alt:F0}м</b>  |  [W/A/S/D]{turboHint}  •  [C] Сбросить"),
            hudStyle);
    }
}
