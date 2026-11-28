using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Orol Gulxani (Campfire).
/// - 3 ta yog'ochdan yasaladi.
/// - Tosh halqasi, xochsimon o'tinlar, yonuvchi cho'g' va miltillovchi iliq nur.
/// - Olov alangalari va uchqunlar zarralari (Particle System).
/// - O'yinchi yaqinida tursa issiqlik beradi va joni (HP) asta-sekin tiklanadi.
/// </summary>
public class Campfire : MonoBehaviour
{
    public static readonly List<Campfire> AllCampfires = new List<Campfire>();

    void OnEnable() { if (!AllCampfires.Contains(this)) AllCampfires.Add(this); }
    void OnDisable() { AllCampfires.Remove(this); }
    void OnDestroy()
    {
        AllCampfires.Remove(this);
        for (int i = 0; i < cookingSlots.Count; i++)
        {
            if (cookingSlots[i].primaryMat != null) Destroy(cookingSlots[i].primaryMat);
            if (cookingSlots[i].accentMat != null) Destroy(cookingSlots[i].accentMat);
        }
        cookingSlots.Clear();
    }

    [Header("Gulxan Sozlamalari")]
    public bool isLit = true;
    public float remainingFuel = 75f; // O'tin tashlab turilmasa o'chib qoladi!
    public float maxFuel = 240f;
    public int fireLevel = 2; // 1 = Kichik, 2 = O'rta, 3 = Katta alanga, 4 = Ulkan Mayoq Alangasi
    public float warmthRadius = 6.0f;
    public float healRatePerSecond = 3.5f;

    private GameObject fireVisualObj;
    private Light fireLight;
    private float baseIntensity = 2.4f;
    private float currentVisualScale = 0.85f;
    private int addedLogsCount = 0;
    private ParticleSystem flameParticles;
    private ParticleSystem sparkParticles;
    private ParticleSystem smokeParticles;
    private AudioSource audioSource;
    private FirstPersonPlayerController player;
    private float shelterCheckTimer = 0f;
    private bool isShelteredFromRain = false;

    // Pishirish tizimi (Gulxan ustidagi yog'och six, xom/pishgan go'sht/baliq, tutun va qovurilish ovozi):
    private const int MAX_COOK_SLOTS = 3;
    private const float COOK_DURATION_SECONDS = 5.5f;
    private class CookingSlot
    {
        public bool isMeat;
        public float elapsed;
        public bool isReady;
        public bool announcedReady;
        public GameObject visualRoot;
        public Material primaryMat;
        public Material accentMat;
    }

    private readonly List<CookingSlot> cookingSlots = new List<CookingSlot>(MAX_COOK_SLOTS);
    private GameObject cookingSpitRoot;
    private ParticleSystem cookingSmokePS;
    private ParticleSystem.EmissionModule cookingSmokeEmission;
    private ParticleSystem.MainModule cookingSmokeMain;
    private AudioSource cookAudioSource;
    private AudioClip cookSizzleClip;
    private Shader cachedLitShader;

    public bool HasReadyFood
    {
        get
        {
            for (int i = 0; i < cookingSlots.Count; i++)
            {
                if (cookingSlots[i].isReady) return true;
            }
            return false;
        }
    }

    public bool CanPlaceRawFood => isLit && cookingSlots.Count < MAX_COOK_SLOTS;
    public bool HasAnyFoodOnSpit => cookingSlots.Count > 0;

    void Start()
    {
        player = FindAnyObjectByType<FirstPersonPlayerController>();
        BuildVisualCampfire();

        bool hasVefects = SetupVefectsFire();
        if (!hasVefects)
        {
            SetupFireLight();
            SetupParticles();
            SetupFireSound();
        }

        SetupCookingStation();
    }

    bool SetupVefectsFire()
    {
        GameObject vefectsPrefab = null;
        vefectsPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Medium_Smoke.prefab")
                     ?? IslandAssetRegistry.Load<GameObject>("Assets/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Medium.prefab")
                     ?? IslandAssetRegistry.Load<GameObject>("Assets/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Small_Smoke.prefab");
        if (vefectsPrefab != null)
        {
            GameObject fireObj = Instantiate(vefectsPrefab, transform);
            fireObj.name = "Vefects_Real_Fire_VFX";
            fireVisualObj = fireObj;
            fireObj.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            fireObj.transform.localRotation = Quaternion.identity;
            fireObj.transform.localScale = Vector3.one * 0.75f;

            // Vefects audio (haqiqiy o'tin yonishi ovozi):
            AudioClip vefectsAudio = null;
            vefectsAudio = IslandAssetRegistry.Load<AudioClip>("Assets/Vefects/Free Fire VFX URP/Audio/SFX_FireMedium_L.wav")
                        ?? IslandAssetRegistry.Load<AudioClip>("Assets/Vefects/Free Fire VFX URP/Audio/SFX_FireSmall_L.wav");
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.spatialBlend = 1.0f;
            audioSource.minDistance = 2.0f;
            audioSource.maxDistance = 20.0f;
            audioSource.rolloffMode = AudioRolloffMode.Linear;
            audioSource.loop = true;
            audioSource.volume = 0.75f;
            if (vefectsAudio != null)
            {
                audioSource.clip = vefectsAudio;
                audioSource.Play();
            }

            // Olov nuri:
            fireLight = fireObj.GetComponentInChildren<Light>();
            if (fireLight == null)
            {
                SetupFireLight();
            }
            else
            {
                baseIntensity = Mathf.Max(2.2f, fireLight.intensity);
                fireLight.color = new Color(1.0f, 0.60f, 0.20f);
                fireLight.shadows = LightShadows.None;
            }

            return true;
        }

        return false;
    }

    void Update()
    {
        if (isLit)
        {
            float rainInt = (IslandWeatherSystem.Instance != null) ? IslandWeatherSystem.Instance.RainIntensity : 0f;
            if (rainInt > 0.12f)
            {
                shelterCheckTimer -= Time.deltaTime;
                if (shelterCheckTimer <= 0f)
                {
                    shelterCheckTimer = 1.0f;
                    isShelteredFromRain = IslandWeatherSystem.IsPositionSheltered(transform.position + Vector3.up * 0.45f);
                }
            }
            else
            {
                isShelteredFromRain = false;
                shelterCheckTimer = 0f;
            }

            float exposedRain = isShelteredFromRain ? 0f : rainInt;
            float fuelBurnMult = (exposedRain > 0.12f) ? (1.0f + 0.55f * exposedRain) : 1.0f;
            remainingFuel -= Time.deltaTime * fuelBurnMult;
            if (remainingFuel <= 0f)
            {
                ExtinguishFire();
                return;
            }

            // Olov darajasini hisoblash (o'tin tashlasa kattalashadi, tashlamasa kichrayib o'chadi):
            if (remainingFuel >= 175f) fireLevel = 4;
            else if (remainingFuel >= 115f) fireLevel = 3;
            else if (remainingFuel >= 55f) fireLevel = 2;
            else fireLevel = 1;

            float rainVisualScale = (exposedRain > 0.12f) ? Mathf.Lerp(1.0f, 0.74f, exposedRain) : 1.0f;
            float targetScale = fireLevel == 4 ? 2.05f : (fireLevel == 3 ? 1.45f : (fireLevel == 2 ? 0.95f : Mathf.Lerp(0.32f, 0.65f, Mathf.Clamp01(remainingFuel / 55f))));
            targetScale *= rainVisualScale;
            currentVisualScale = Mathf.Lerp(currentVisualScale, targetScale, Time.deltaTime * 2.5f);
            warmthRadius = fireLevel == 4 ? 13.0f : (fireLevel == 3 ? 9.0f : (fireLevel == 2 ? 6.0f : 4.0f));

            if (fireVisualObj != null)
            {
                fireVisualObj.transform.localScale = Vector3.one * currentVisualScale;
            }
            if (flameParticles != null)
            {
                flameParticles.transform.localScale = Vector3.one * currentVisualScale;
            }

            // 1. Olov nuri miltillashi va darajaga qarab kuchayishi (Dynamic Flame Flicker):
            if (fireLight != null)
            {
                float levelMult = fireLevel == 4 ? 2.3f : (fireLevel == 3 ? 1.65f : (fireLevel == 2 ? 1.15f : Mathf.Lerp(0.35f, 0.78f, Mathf.Clamp01(remainingFuel / 55f))));
                float noise = Mathf.PerlinNoise(Time.time * 8.5f, 0.0f);
                fireLight.intensity = baseIntensity * levelMult * rainVisualScale * (0.85f + noise * 0.35f);
                fireLight.range = (7.5f + noise * 2.5f) * Mathf.Lerp(0.65f, 2.5f, (currentVisualScale - 0.3f) / 1.8f);
            }

            // 2. O'yinchini isitish va jonini tiklash (katta gulxan tezroq tiklaydi):
            if (player != null)
            {
                float dist = Vector3.Distance(transform.position, player.transform.position);
                if (dist <= warmthRadius)
                {
                    if (player.playerHealth < player.maxPlayerHealth)
                    {
                        float boostHeal = healRatePerSecond * (0.7f + fireLevel * 0.35f);
                        player.playerHealth = Mathf.Min(player.maxPlayerHealth, Mathf.RoundToInt(player.playerHealth + boostHeal * Time.deltaTime));
                    }
                }
            }
        }

        UpdateCookingStation(Time.deltaTime);
        RegisterProximityFocus();
    }

    void RegisterProximityFocus()
    {
        if (player == null) player = FirstPersonPlayerController.Instance;
        if (player == null || player.isOnShipDeck || player.isIntroCutsceneActive || IslandDreamArenaSystem.IsDreamActive) return;
        if (IslandBaseBuildingSystem.IsBuildMode || IslandBackpackUI.IsBackpackOpen || IslandCargoStorage.IsAnyStorageOpen) return;

        float dist = Vector3.Distance(player.transform.position, transform.position);
        if (dist > 3.25f) return;

        string prompt = GetContextualPrompt(player);
        if (string.IsNullOrEmpty(prompt)) return;

        Campfire self = this;
        IslandInteractionFocus.RegisterCandidate(
            "campfire_prox_" + GetEntityId(),
            prompt,
            transform.position + Vector3.up * 0.38f,
            3.35f,
            0.35f,
            false,
            dist,
            HasAnyFoodOnSpit ? 2.15f : 1.55f,
            () => player.InteractWithCampfire(self));
    }

    public string GetContextualPrompt(FirstPersonPlayerController p)
    {
        if (HasReadyFood)
        {
            CookingSlot firstReady = GetFirstReadySlot();
            bool isMeat = firstReady != null && firstReady.isMeat;
            if (isMeat)
            {
                return Loc.T(
                    "🥩 PISHDI! [E] Olib Yeyish  |  [R] Sumkaga Olish (Itga ham berish)",
                    "🥩 COOKED! [E] Eat Meat  |  [R] Take to Bag (Share with Dog)",
                    "🥩 ГОТОВО! [E] Съесть мясо  |  [R] В рюкзак (Угостить собаку)");
            }
            return Loc.T(
                "🍗 PISHDI! [E] Olib Yeyish  |  [R] Sumkaga Olish (Itga ham berish)",
                "🍗 COOKED! [E] Eat Fish  |  [R] Take to Bag (Share with Dog)",
                "🍗 ГОТОВО! [E] Съесть рыбу  |  [R] В рюкзак (Угостить собаку)");
        }

        if (!isLit)
        {
            return Loc.T(
                "🔥 [E] O'chgan Gulxanni O'tin Bilan Qayta Yoqish",
                "🔥 [E] Relight Extinguished Campfire with Wood",
                "🔥 [E] Разжечь потухший костёр дровами");
        }

        if (p != null && CanPlaceRawFood && (p.rawMeatCount > 0 || p.fishCount > 0))
        {
            if (p.rawMeatCount > 0)
            {
                return Loc.T(
                    $"🥩 [E] Ovlangan Go'shtni Olovga Qo'yish (Xom: {p.rawMeatCount} | Sixda: {cookingSlots.Count}/{MAX_COOK_SLOTS})",
                    $"🥩 [E] Place Hunted Meat on Fire (Raw: {p.rawMeatCount} | Grill: {cookingSlots.Count}/{MAX_COOK_SLOTS})",
                    $"🥩 [E] Положить мясо на костёр (Сырого: {p.rawMeatCount} | На гриле: {cookingSlots.Count}/{MAX_COOK_SLOTS})");
            }
            return Loc.T(
                $"🐟 [E] Baliqni Olovga Qo'yish (Xom: {p.fishCount} | Sixda: {cookingSlots.Count}/{MAX_COOK_SLOTS})",
                $"🐟 [E] Place Raw Fish on Fire (Raw: {p.fishCount} | Grill: {cookingSlots.Count}/{MAX_COOK_SLOTS})",
                $"🐟 [E] Положить рыбу на костёр (Сырой: {p.fishCount} | На гриле: {cookingSlots.Count}/{MAX_COOK_SLOTS})");
        }

        if (HasAnyFoodOnSpit)
        {
            float maxPct = 0f;
            for (int i = 0; i < cookingSlots.Count; i++)
            {
                maxPct = Mathf.Max(maxPct, Mathf.Clamp01(cookingSlots[i].elapsed / COOK_DURATION_SECONDS));
            }
            int pct = Mathf.RoundToInt(maxPct * 100f);
            return Loc.T(
                $"🔥 Pishirilmoqda... {pct}% (tutab pishyapti)  |  [E] O'tin Tashlash ({fireLevel}/4)",
                $"🔥 Roasting... {pct}% (smoking nicely)  |  [E] Add Wood ({fireLevel}/4)",
                $"🔥 Жарится... {pct}% (поднимается дымок)  |  [E] Подбросить дрова ({fireLevel}/4)");
        }

        return Loc.T(
            $"🔥 [E] Gulxanga O'tin Tashlash (Alanga Kattalashadi!) | Daraja {fireLevel}/4 ({Mathf.CeilToInt(remainingFuel)}s)",
            $"🔥 [E] Add Wood to Campfire (Bigger Flame!) | Level {fireLevel}/4 ({Mathf.CeilToInt(remainingFuel)}s)",
            $"🔥 [E] Подбросить дрова в костёр (Сильнее пламя!) | Ур. {fireLevel}/4 ({Mathf.CeilToInt(remainingFuel)}s)");
    }

    private CookingSlot GetFirstReadySlot()
    {
        for (int i = 0; i < cookingSlots.Count; i++)
        {
            if (cookingSlots[i].isReady) return cookingSlots[i];
        }
        return null;
    }

    void SetupCookingStation()
    {
        cachedLitShader = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard", "Diffuse");

        cookingSpitRoot = new GameObject("Gulxan_Six_Pishirgich");
        cookingSpitRoot.transform.SetParent(transform, false);
        cookingSpitRoot.transform.localPosition = Vector3.zero;

        Material woodMat = new Material(cachedLitShader) { name = "Campfire_SpitWood_Mat" };
        woodMat.color = new Color(0.42f, 0.27f, 0.14f);
        Texture2D barkTex = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1.png");
        if (barkTex != null)
        {
            woodMat.mainTexture = barkTex;
            if (woodMat.HasProperty("_BaseMap")) woodMat.SetTexture("_BaseMap", barkTex);
        }

        CreateCampfirePart(cookingSpitRoot.transform, PrimitiveType.Cylinder, "Spit_PostL", new Vector3(-0.62f, 0.31f, 0f), new Vector3(0f, 0f, -8f), new Vector3(0.055f, 0.34f, 0.055f), woodMat);
        CreateCampfirePart(cookingSpitRoot.transform, PrimitiveType.Cylinder, "Spit_PostR", new Vector3(0.62f, 0.31f, 0f), new Vector3(0f, 0f, 8f), new Vector3(0.055f, 0.34f, 0.055f), woodMat);
        CreateCampfirePart(cookingSpitRoot.transform, PrimitiveType.Cylinder, "Spit_CrossBar", new Vector3(0f, 0.56f, 0f), new Vector3(0f, 0f, 90f), new Vector3(0.036f, 0.66f, 0.036f), woodMat);
        cookingSpitRoot.SetActive(false);

        GameObject cookSmokeObj = new GameObject("Ovqat_Pishish_Tutuni");
        cookSmokeObj.transform.SetParent(transform, false);
        cookSmokeObj.transform.localPosition = new Vector3(0f, 0.54f, 0f);
        cookSmokeObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        cookingSmokePS = cookSmokeObj.AddComponent<ParticleSystem>();
        cookingSmokePS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        cookingSmokeMain = cookingSmokePS.main;
        cookingSmokeMain.loop = true;
        cookingSmokeMain.playOnAwake = false;
        cookingSmokeMain.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.1f);
        cookingSmokeMain.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
        cookingSmokeMain.startSize = new ParticleSystem.MinMaxCurve(0.20f, 0.42f);
        cookingSmokeMain.startRotation = new ParticleSystem.MinMaxCurve(-Mathf.PI, Mathf.PI);
        cookingSmokeMain.startColor = new Color(0.92f, 0.88f, 0.82f, 0.55f);
        cookingSmokeMain.simulationSpace = ParticleSystemSimulationSpace.World;
        cookingSmokeMain.maxParticles = 48;

        cookingSmokeEmission = cookingSmokePS.emission;
        cookingSmokeEmission.rateOverTime = 0f;

        var shape = cookingSmokePS.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(0.46f, 0.14f, 0.06f);

        var colLife = cookingSmokePS.colorOverLifetime;
        colLife.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new GradientColorKey[] {
                new GradientColorKey(new Color(0.96f, 0.92f, 0.84f), 0f),
                new GradientColorKey(new Color(0.78f, 0.78f, 0.80f), 1f)
            },
            new GradientAlphaKey[] {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.48f, 0.22f),
                new GradientAlphaKey(0.24f, 0.68f),
                new GradientAlphaKey(0f, 1f)
            });
        colLife.color = g;

        var sizeLife = cookingSmokePS.sizeOverLifetime;
        sizeLife.enabled = true;
        AnimationCurve sc = new AnimationCurve();
        sc.AddKey(0f, 0.55f);
        sc.AddKey(1f, 2.25f);
        sizeLife.size = new ParticleSystem.MinMaxCurve(1f, sc);

        Texture2D smokeTex = LoadOrGenerateTexture("Smoke_Particle.png", GenerateSmokeTexture);
        ParticleSystemRenderer psr = cookSmokeObj.GetComponent<ParticleSystemRenderer>();
        psr.sharedMaterial = CreateParticleMaterial(smokeTex, false);
        psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        psr.receiveShadows = false;

        cookSizzleClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_CookSizzle.wav")
                      ?? IslandAssetRegistry.Load<AudioClip>("Assets/Vefects/Free Fire VFX URP/Audio/SFX_FireSmall_L.wav");

        GameObject cookAudioGo = new GameObject("Ovqat_Qovurilish_Ovozi");
        cookAudioGo.transform.SetParent(transform, false);
        cookAudioGo.transform.localPosition = new Vector3(0f, 0.48f, 0f);
        cookAudioSource = cookAudioGo.AddComponent<AudioSource>();
        cookAudioSource.spatialBlend = 1.0f;
        cookAudioSource.minDistance = 1.5f;
        cookAudioSource.maxDistance = 15.0f;
        cookAudioSource.rolloffMode = AudioRolloffMode.Linear;
        cookAudioSource.loop = true;
        cookAudioSource.playOnAwake = false;
        cookAudioSource.volume = 0f;
        if (cookSizzleClip != null) cookAudioSource.clip = cookSizzleClip;
    }

    private static GameObject CreateCampfirePart(Transform parent, PrimitiveType type, string partName, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = partName;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = pos;
        part.transform.localRotation = Quaternion.Euler(euler);
        part.transform.localScale = scale;
        Collider c = part.GetComponent<Collider>();
        if (c != null) Destroy(c);
        Renderer r = part.GetComponent<Renderer>();
        if (r != null)
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        return part;
    }

    public bool TryPlaceRawFoodFromPlayer(FirstPersonPlayerController p)
    {
        if (p == null) return false;
        if (!isLit)
        {
            p.ShowNotification(Loc.T(
                "<color=#FF8844>🔥 Avval gulxanni yoqing, so'ngra go'sht pishiring!</color>",
                "<color=#FF8844>🔥 Light the campfire first before cooking!</color>",
                "<color=#FF8844>🔥 Сначала разожгите костёр!</color>"), 2.8f);
            return false;
        }
        if (cookingSlots.Count >= MAX_COOK_SLOTS)
        {
            p.ShowNotification(Loc.T(
                "<color=#FFD580>🍖 Gulxan sixi to'la! Pishgach [E] bilan olib yeng.</color>",
                "<color=#FFD580>🍖 The grill is full! Wait a moment and press [E] to eat.</color>",
                "<color=#FFD580>🍖 На вертеле уже нет места! Подождите и нажмите [E].</color>"), 2.6f);
            return false;
        }

        bool placeMeat = p.rawMeatCount > 0;
        bool placeFish = !placeMeat && p.fishCount > 0;
        if (!placeMeat && !placeFish) return false;

        if (placeMeat) p.rawMeatCount--;
        else p.fishCount--;
        p.ApplyActiveHotbarSlot();

        AddCookingSlot(placeMeat);
        p.PlayPickupSound();
        if (cookAudioSource != null && cookSizzleClip != null)
        {
            cookAudioSource.PlayOneShot(cookSizzleClip, 0.72f * IslandDemoMenuManager.SfxVolume);
        }

        p.ShowNotification(placeMeat
            ? Loc.T(
                "<color=#FFD580>🥩 <b>Xom go'sht olov ustiga qo'yildi!</b> Biroz qovurilib tutagach [E] bosib yeyishingiz mumkin!</color>",
                "<color=#FFD580>🥩 <b>Placed hunted meat on the fire!</b> Once it smokes and roasts, press [E] to eat!</color>",
                "<color=#FFD580>🥩 <b>Мясо выложено на огонь!</b> Подрумянится и задымится — нажмите [E], чтобы съесть!</color>")
            : Loc.T(
                "<color=#FFD580>🐟 <b>Baliq olov ustiga qo'yildi!</b> Pishib tutagach [E] bosib yeng!</color>",
                "<color=#FFD580>🐟 <b>Placed fish on the fire!</b> Press [E] once it finishes roasting!</color>",
                "<color=#FFD580>🐟 <b>Рыба выложена на костёр!</b> Нажмите [E], когда поджарится!</color>"), 3.6f);

        return true;
    }

    private void AddCookingSlot(bool isMeat)
    {
        if (cookingSpitRoot == null) SetupCookingStation();
        cookingSpitRoot.SetActive(true);

        CookingSlot slot = new CookingSlot
        {
            isMeat = isMeat,
            elapsed = 0f,
            isReady = false,
            announcedReady = false
        };

        Shader sh = cachedLitShader ?? IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");
        Material mMain = new Material(sh) { name = isMeat ? "CookSlot_Meat_Mat" : "CookSlot_Fish_Mat" };
        Material mAcc = new Material(sh) { name = "CookSlot_Accent_Mat" };
        Color rawCol = isMeat ? new Color(0.78f, 0.22f, 0.20f) : new Color(0.56f, 0.68f, 0.78f);
        Color rawAcc = isMeat ? new Color(0.95f, 0.88f, 0.78f) : new Color(0.75f, 0.82f, 0.88f);
        SetMaterialColorSafe(mMain, rawCol, 0.35f);
        SetMaterialColorSafe(mAcc, rawAcc, 0.22f);
        slot.primaryMat = mMain;
        slot.accentMat = mAcc;

        GameObject itemGo = new GameObject(isMeat ? "Qovurilayotgan_Gosht" : "Qovurilayotgan_Baliq");
        itemGo.transform.SetParent(cookingSpitRoot.transform, false);
        slot.visualRoot = itemGo;

        if (isMeat)
        {
            CreateCampfirePart(itemGo.transform, PrimitiveType.Cube, "Meat_SteakBody", Vector3.zero, new Vector3(12f, 18f, 0f), new Vector3(0.24f, 0.12f, 0.18f), mMain);
            CreateCampfirePart(itemGo.transform, PrimitiveType.Sphere, "Meat_FatCap", new Vector3(0.05f, 0.045f, 0.02f), Vector3.zero, new Vector3(0.14f, 0.06f, 0.14f), mAcc);
            CreateCampfirePart(itemGo.transform, PrimitiveType.Cylinder, "Meat_BoneTip", new Vector3(-0.13f, 0f, 0f), new Vector3(0f, 0f, 90f), new Vector3(0.038f, 0.07f, 0.038f), mAcc);
        }
        else
        {
            CreateCampfirePart(itemGo.transform, PrimitiveType.Sphere, "Fish_Body", Vector3.zero, new Vector3(0f, 0f, 15f), new Vector3(0.28f, 0.11f, 0.08f), mMain);
            CreateCampfirePart(itemGo.transform, PrimitiveType.Cube, "Fish_Tail", new Vector3(-0.16f, 0.01f, 0f), new Vector3(0f, 0f, 35f), new Vector3(0.09f, 0.10f, 0.03f), mAcc);
        }

        cookingSlots.Add(slot);
        LayoutCookingSlotPositions();
    }

    private void LayoutCookingSlotPositions()
    {
        int count = cookingSlots.Count;
        if (cookingSpitRoot != null)
        {
            cookingSpitRoot.SetActive(count > 0);
        }
        for (int i = 0; i < count; i++)
        {
            CookingSlot slot = cookingSlots[i];
            if (slot.visualRoot == null) continue;
            float xOffset = (count == 1) ? 0f : (count == 2 ? (i == 0 ? -0.17f : 0.17f) : (i - 1) * 0.24f);
            slot.visualRoot.transform.localPosition = new Vector3(xOffset, 0.56f, 0f);
        }
    }

    private void RemoveCookingSlotAt(int index)
    {
        if (index < 0 || index >= cookingSlots.Count) return;
        CookingSlot slot = cookingSlots[index];
        if (slot.visualRoot != null) Destroy(slot.visualRoot);
        if (slot.primaryMat != null) Destroy(slot.primaryMat);
        if (slot.accentMat != null) Destroy(slot.accentMat);
        cookingSlots.RemoveAt(index);
        LayoutCookingSlotPositions();
    }

    public bool TryEatReadyFood(FirstPersonPlayerController p)
    {
        if (p == null) return false;
        int readyIdx = -1;
        for (int i = 0; i < cookingSlots.Count; i++)
        {
            if (cookingSlots[i].isReady) { readyIdx = i; break; }
        }
        if (readyIdx < 0) return false;

        bool wasMeat = cookingSlots[readyIdx].isMeat;
        RemoveCookingSlotAt(readyIdx);

        p.PlayEatFoodAudio();
        if (IslandSurvivalVitals.Instance != null)
        {
            IslandSurvivalVitals.Instance.hunger = Mathf.Min(100f, IslandSurvivalVitals.Instance.hunger + (wasMeat ? 60f : 48f));
        }
        int heal = wasMeat ? 32 : 25;
        p.playerHealth = Mathf.Min(p.maxPlayerHealth, p.playerHealth + heal);

        p.ShowNotification(wasMeat
            ? Loc.T(
                "<color=#7CFC00>🥩 <b>Issiq qovurilgan go'shtni maza qilib yedingiz!</b> (+60 Ochlik, +32 Jon)</color>",
                "<color=#7CFC00>🥩 <b>Ate hot sizzling grilled meat right off the fire!</b> (+60 Hunger, +32 HP)</color>",
                "<color=#7CFC00>🥩 <b>Съели горячее жареное мясо с костра!</b> (+60 Сытости, +32 Здоровья)</color>")
            : Loc.T(
                "<color=#7CFC00>🍗 <b>Qovurilgan baliqni maza qilib yedingiz!</b> (+48 Ochlik, +25 Jon)</color>",
                "<color=#7CFC00>🍗 <b>Ate hot grilled fish right off the fire!</b> (+48 Hunger, +25 HP)</color>",
                "<color=#7CFC00>🍗 <b>Съели горячую жареную рыбу с костра!</b> (+48 Сытости, +25 Здоровья)</color>"), 3.5f);

        if (HermitCompanionDog.Instance != null)
        {
            HermitCompanionDog.Instance.NotifyPlayerAteMeatNearDog(p.transform.position);
        }
        return true;
    }

    public bool TryCollectReadyFoodToBag(FirstPersonPlayerController p)
    {
        if (p == null || IslandSurvivalVitals.Instance == null) return false;
        int readyIdx = -1;
        for (int i = 0; i < cookingSlots.Count; i++)
        {
            if (cookingSlots[i].isReady) { readyIdx = i; break; }
        }
        if (readyIdx < 0) return false;

        bool wasMeat = cookingSlots[readyIdx].isMeat;
        RemoveCookingSlotAt(readyIdx);

        if (wasMeat) IslandSurvivalVitals.Instance.cookedMeatCount++;
        else IslandSurvivalVitals.Instance.cookedFishCount++;
        p.ApplyActiveHotbarSlot();
        p.PlayPickupSound();

        p.ShowNotification(wasMeat
            ? Loc.T(
                $"<color=#FFD700>🎒 Qovurilgan go'sht sumkaga olindi! ({IslandSurvivalVitals.Instance.cookedMeatCount} ta) — [V] yeng yoki [E] bilan itga bering!</color>",
                $"<color=#FFD700>🎒 Packed grilled meat! ({IslandSurvivalVitals.Instance.cookedMeatCount}) — Press [V] to eat or [E] near the dog!</color>",
                $"<color=#FFD700>🎒 Жареное мясо в рюкзаке ({IslandSurvivalVitals.Instance.cookedMeatCount}) — [V] съесть или [E] покормить собаку!</color>")
            : Loc.T(
                $"<color=#FFD700>🎒 Qovurilgan baliq sumkaga olindi! ({IslandSurvivalVitals.Instance.cookedFishCount} ta) — [V] yeng yoki [E] bilan itga bering!</color>",
                $"<color=#FFD700>🎒 Packed grilled fish! ({IslandSurvivalVitals.Instance.cookedFishCount}) — Press [V] to eat or [E] near the dog!</color>",
                $"<color=#FFD700>🎒 Жареная рыба в рюкзаке ({IslandSurvivalVitals.Instance.cookedFishCount}) — [V] съесть или [E] покормить собаку!</color>"), 3.6f);
        return true;
    }

    void UpdateCookingStation(float dt)
    {
        if (cookingSmokePS == null) return;

        bool hasFood = cookingSlots.Count > 0;
        float maxCookProgress = 0f;
        bool anySizzling = false;
        bool anyReady = false;

        for (int i = 0; i < cookingSlots.Count; i++)
        {
            CookingSlot slot = cookingSlots[i];
            if (isLit && !slot.isReady)
            {
                slot.elapsed += dt;
                anySizzling = true;
                if (slot.elapsed >= COOK_DURATION_SECONDS)
                {
                    slot.elapsed = COOK_DURATION_SECONDS;
                    slot.isReady = true;
                    if (!slot.announcedReady)
                    {
                        slot.announcedReady = true;
                        cookingSmokePS.Emit(12);
                        if (cookAudioSource != null && cookSizzleClip != null)
                        {
                            cookAudioSource.pitch = 1.08f;
                            cookAudioSource.PlayOneShot(cookSizzleClip, 0.88f * IslandDemoMenuManager.SfxVolume);
                        }
                        if (player != null && Vector3.Distance(transform.position, player.transform.position) <= 22f)
                        {
                            player.ShowNotification(slot.isMeat
                                ? Loc.T(
                                    "<color=#7CFC00>🥩 <b>Go'sht tutab pishdi!</b> Gulxan yonida [E] bosib maza qilib yeng (yoki [R] olib itga bering)!</color>",
                                    "<color=#7CFC00>🥩 <b>Meat is roasted and smoking!</b> Press [E] at the fire to eat (or [R] to take for your dog)!</color>",
                                    "<color=#7CFC00>🥩 <b>Мясо прожарилось и дымится!</b> Нажмите [E] у костра, чтобы съесть (или [R] взять собаке)!</color>")
                                : Loc.T(
                                    "<color=#7CFC00>🍗 <b>Baliq tutab pishdi!</b> Gulxan yonida [E] bosib yeng (yoki [R] sumkaga oling)!</color>",
                                    "<color=#7CFC00>🍗 <b>Fish is grilled and smoking!</b> Press [E] at the fire to eat (or [R] take to bag)!</color>",
                                    "<color=#7CFC00>🍗 <b>Рыба поджарилась!</b> Нажмите [E], чтобы съесть (или [R] в рюкзак)!</color>"), 4.2f);
                        }
                        if (HermitCompanionDog.Instance != null)
                        {
                            HermitCompanionDog.Instance.NotifySmelledCookingFood(transform.position);
                        }
                    }
                }
            }

            float p = Mathf.Clamp01(slot.elapsed / COOK_DURATION_SECONDS);
            maxCookProgress = Mathf.Max(maxCookProgress, p);
            if (slot.isReady) anyReady = true;

            if (slot.visualRoot != null)
            {
                if (isLit)
                {
                    slot.visualRoot.transform.Rotate(Vector3.right, dt * (slot.isReady ? 18f : 42f), Space.Self);
                }

                if (slot.primaryMat != null)
                {
                    if (slot.isMeat)
                    {
                        Color raw = new Color(0.78f, 0.22f, 0.20f);
                        Color sear = new Color(0.56f, 0.25f, 0.13f);
                        Color done = new Color(0.38f, 0.16f, 0.06f);
                        Color c = (p < 0.5f) ? Color.Lerp(raw, sear, p * 2f) : Color.Lerp(sear, done, (p - 0.5f) * 2f);
                        SetMaterialColorSafe(slot.primaryMat, c, Mathf.Lerp(0.35f, 0.62f, p));
                        if (slot.accentMat != null)
                        {
                            SetMaterialColorSafe(slot.accentMat, Color.Lerp(new Color(0.95f, 0.88f, 0.78f), new Color(0.76f, 0.58f, 0.36f), p), 0.22f);
                        }
                    }
                    else
                    {
                        Color rawF = new Color(0.56f, 0.68f, 0.78f);
                        Color doneF = new Color(0.74f, 0.44f, 0.16f);
                        SetMaterialColorSafe(slot.primaryMat, Color.Lerp(rawF, doneF, p), Mathf.Lerp(0.45f, 0.65f, p));
                    }
                }
            }
        }

        // Tutun chiqishi: biroz yongandan so'ng (p >= 0.35) va pishgach aniq ko'tariluvchi ishtaha ochuvchi tutun:
        float targetSmokeRate = 0f;
        if (hasFood && isLit)
        {
            if (anyReady) targetSmokeRate = 17f;
            else if (maxCookProgress >= 0.35f) targetSmokeRate = Mathf.Lerp(4.5f, 15f, (maxCookProgress - 0.35f) / 0.65f);
            else targetSmokeRate = 2.0f;
        }
        else if (hasFood && !isLit)
        {
            targetSmokeRate = anyReady ? 4.5f : 0f;
        }

        cookingSmokeEmission.rateOverTime = targetSmokeRate;
        if (targetSmokeRate > 0.1f && !cookingSmokePS.isPlaying)
        {
            cookingSmokePS.Play();
        }
        else if (targetSmokeRate <= 0.1f && cookingSmokePS.isPlaying)
        {
            cookingSmokePS.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        // Qovurilish chirsillashi ("tsssss") ovozi:
        if (cookAudioSource != null && cookSizzleClip != null)
        {
            bool shouldSizzle = isLit && hasFood;
            float targetVol = !shouldSizzle ? 0f : (anySizzling ? 0.62f : (anyReady ? 0.28f : 0f));
            targetVol *= IslandDemoMenuManager.SfxVolume;
            if (targetVol > 0.01f && !cookAudioSource.isPlaying)
            {
                cookAudioSource.pitch = anySizzling ? 1.0f : 0.92f;
                cookAudioSource.Play();
            }
            cookAudioSource.volume = Mathf.MoveTowards(cookAudioSource.volume, targetVol, dt * 1.8f);
            if (targetVol <= 0.005f && cookAudioSource.volume <= 0.01f && cookAudioSource.isPlaying)
            {
                cookAudioSource.Stop();
            }
        }
    }

    private static void SetMaterialColorSafe(Material mat, Color col, float smoothness)
    {
        if (mat == null) return;
        mat.color = col;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
    }

    public bool AddFuel(int woodAmount = 1)
    {
        if (woodAmount <= 0) return false;
        remainingFuel = Mathf.Min(maxFuel, remainingFuel + 55f * woodAmount);
        if (!isLit)
        {
            ReigniteFire();
        }

        // Darhol yangi darajani yangilash va gulxan ichiga yangi yonuvchi o'tin qo'shish:
        if (remainingFuel >= 175f) fireLevel = 4;
        else if (remainingFuel >= 115f) fireLevel = 3;
        else if (remainingFuel >= 55f) fireLevel = 2;
        else fireLevel = 1;

        SpawnAddedFirewoodLog();
        return true;
    }

    private void SpawnAddedFirewoodLog()
    {
        if (addedLogsCount >= 8) return;
        addedLogsCount++;

        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material logMat = new Material(s);
        logMat.color = new Color(0.28f, 0.14f, 0.06f);
        logMat.EnableKeyword("_EMISSION");
        logMat.SetColor("_EmissionColor", new Color(0.75f, 0.18f, 0.02f) * 0.6f);

        GameObject log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        log.name = $"Added_Firewood_Log_{addedLogsCount}";
        log.transform.SetParent(transform, false);
        float ang = addedLogsCount * 47f;
        log.transform.localPosition = new Vector3(Mathf.Cos(ang) * 0.16f, 0.14f + (addedLogsCount % 3) * 0.05f, Mathf.Sin(ang) * 0.16f);
        log.transform.localRotation = Quaternion.Euler(Random.Range(55f, 82f), ang, Random.Range(-25f, 25f));
        log.transform.localScale = new Vector3(0.085f, 0.34f, 0.085f);
        log.GetComponent<Renderer>().material = logMat;
        Destroy(log.GetComponent<Collider>());
    }

    public void ReigniteFire()
    {
        isLit = true;
        if (remainingFuel < 55f) remainingFuel = 55f;
        fireLevel = remainingFuel >= 115f ? 3 : 2;
        if (fireVisualObj != null) fireVisualObj.SetActive(true);
        if (flameParticles != null) flameParticles.Play();
        if (sparkParticles != null) sparkParticles.Play();
        if (smokeParticles != null) smokeParticles.Play();
        if (fireLight != null) fireLight.enabled = true;
        if (audioSource != null && !audioSource.isPlaying) audioSource.Play();
    }

    public void ExtinguishFire(bool silent = false)
    {
        isLit = false;
        remainingFuel = 0f;
        fireLevel = 0;
        if (fireVisualObj != null) fireVisualObj.SetActive(false);
        if (flameParticles != null) flameParticles.Stop();
        if (sparkParticles != null) sparkParticles.Stop();
        if (fireLight != null) fireLight.enabled = false;
        if (audioSource != null) audioSource.Stop();

        if (!silent && player != null && Vector3.Distance(transform.position, player.transform.position) < 28f)
        {
            player.ShowNotification(Loc.T(
                "<color=#FF7744>💨 Gulxan o'tin tugab o'chib qoldi! [E] bilan o'tin tashlab qayta yoqing!</color>",
                "<color=#FF7744>💨 Campfire ran out of wood and went out! Press [E] with wood to relight!</color>",
                "<color=#FF7744>💨 Костёр догорел и потух! Нажмите [E] с дровами, чтобы разжечь снова!</color>"
            ), 4.5f);
        }
    }

    void BuildVisualCampfire()
    {
        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");

        // 1. Tabiiy notekis toshlar halqasi (Weathered Ring of River/Cliff Stones):
        Texture2D barkNorm = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1_Normal.png");
        Material stoneMat = new Material(s);
        stoneMat.color = new Color(0.28f, 0.27f, 0.25f);
        if (barkNorm != null)
        {
            if (stoneMat.HasProperty("_BumpMap")) stoneMat.SetTexture("_BumpMap", barkNorm);
            if (stoneMat.HasProperty("_BumpScale")) stoneMat.SetFloat("_BumpScale", 0.5f);
            stoneMat.EnableKeyword("_NORMALMAP");
        }
        stoneMat.SetFloat("_Smoothness", 0.12f);

        int stoneCount = 9;
        float ringRadius = 0.64f;
        for (int i = 0; i < stoneCount; i++)
        {
            float angle = (i / (float)stoneCount) * Mathf.PI * 2f + (i % 2 == 0 ? 0.08f : -0.06f);
            float rJitter = ringRadius + ((i % 3) - 1) * 0.05f;
            Vector3 stonePos = transform.position + new Vector3(Mathf.Cos(angle) * rJitter, 0.06f, Mathf.Sin(angle) * rJitter);

            GameObject stone = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            stone.name = $"Gulxan_Toshi_{i + 1}";
            stone.transform.SetParent(transform);
            stone.transform.position = stonePos;
            stone.transform.localRotation = Quaternion.Euler(Random.Range(-14f, 14f), angle * Mathf.Rad2Deg + Random.Range(-25f, 25f), Random.Range(-16f, 16f));
            stone.transform.localScale = new Vector3(
                0.26f + (i % 3) * 0.05f,
                0.13f + ((i + 1) % 3) * 0.03f,
                0.24f + ((i + 2) % 3) * 0.06f);
            stone.GetComponent<Renderer>().material = stoneMat;
            Destroy(stone.GetComponent<Collider>());
        }

        // 2. Cho'g' / Qizigan ko'mir (Embers bed):
        GameObject embers = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        embers.name = "Gulxan_Chogi";
        embers.transform.SetParent(transform);
        embers.transform.position = transform.position + new Vector3(0f, 0.04f, 0f);
        embers.transform.localScale = new Vector3(0.85f, 0.05f, 0.85f);
        Destroy(embers.GetComponent<Collider>());

        Material emberMat = new Material(s);
        emberMat.color = new Color(0.85f, 0.25f, 0.05f);
        emberMat.EnableKeyword("_EMISSION");
        emberMat.SetColor("_EmissionColor", new Color(0.95f, 0.35f, 0.05f) * 1.8f);
        embers.GetComponent<Renderer>().material = emberMat;

        // 3. Taxlangan o'tinlar (Criss-crossed Logs):
        Material woodMat = new Material(s);
        woodMat.color = new Color(0.48f, 0.32f, 0.18f);

        Texture2D barkTex = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1.png");
        if (barkTex != null) woodMat.mainTexture = barkTex;

        int logCount = 4;
        for (int i = 0; i < logCount; i++)
        {
            float angle = (i / (float)logCount) * 180f;
            GameObject log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            log.name = $"Gulxan_Otini_{i + 1}";
            log.transform.SetParent(transform);
            log.transform.position = transform.position + new Vector3(0f, 0.14f + i * 0.04f, 0f);
            log.transform.rotation = Quaternion.Euler(0f, angle + 25f, 65f);
            log.transform.localScale = new Vector3(0.14f, 0.45f, 0.14f);
            log.GetComponent<Renderer>().material = woodMat;
            Destroy(log.GetComponent<Collider>());
        }

        // Gulxan to'qnashuv chegarasi:
        SphereCollider sc = gameObject.AddComponent<SphereCollider>();
        sc.radius = 0.70f;
        sc.center = new Vector3(0f, 0.25f, 0f);
    }

    void SetupFireLight()
    {
        GameObject lightObj = new GameObject("Gulxan_Yorugligi");
        lightObj.transform.SetParent(transform);
        lightObj.transform.position = transform.position + new Vector3(0f, 0.50f, 0f);

        fireLight = lightObj.AddComponent<Light>();
        fireLight.type = LightType.Point;
        fireLight.color = new Color(1.0f, 0.58f, 0.18f); // Issiq sariq-olov rang
        fireLight.intensity = baseIntensity;
        fireLight.range = 11.0f;
        fireLight.shadows = LightShadows.None;
    }

    void SetupParticles()
    {
        // 1. Teksturalarni yuklash yoki protsedurali yaratish:
        Texture2D flameTex = LoadOrGenerateTexture("Flame_Particle.png", GenerateFlameTexture);
        Texture2D sparkTex = LoadOrGenerateTexture("Spark_Particle.png", GenerateSparkTexture);
        Texture2D smokeTex = LoadOrGenerateTexture("Smoke_Particle.png", GenerateSmokeTexture);

        // 2. Alanga (Flames) - yumshoq, miltillovchi va tebranuvchi yorqin olov:
        GameObject flameObj = new GameObject("Olov_Alangasi");
        flameObj.transform.SetParent(transform);
        flameObj.transform.position = transform.position + new Vector3(0f, 0.22f, 0f);
        flameObj.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

        flameParticles = flameObj.AddComponent<ParticleSystem>();
        ParticleSystemRenderer pr = flameObj.GetComponent<ParticleSystemRenderer>();
        pr.material = CreateParticleMaterial(flameTex, true);

        var main = flameParticles.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 0.95f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.1f, 1.7f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.40f, 0.65f);
        main.startRotation = new ParticleSystem.MinMaxCurve(-Mathf.PI, Mathf.PI);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 55;

        var emission = flameParticles.emission;
        emission.rateOverTime = 30f;

        var shape = flameParticles.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.22f;

        // Olov rangi: tubida yorqin sariq -> o'rtada qizg'ish-olovrang -> tepasida quyuq olov va tutunlashuv
        var col = flameParticles.colorOverLifetime;
        col.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[] {
                new GradientColorKey(new Color(1f, 0.96f, 0.75f), 0.0f),
                new GradientColorKey(new Color(1f, 0.65f, 0.15f), 0.35f),
                new GradientColorKey(new Color(1f, 0.25f, 0.02f), 0.75f),
                new GradientColorKey(new Color(0.6f, 0.12f, 0.01f), 1.0f)
            },
            new GradientAlphaKey[] {
                new GradientAlphaKey(0.0f, 0.0f),
                new GradientAlphaKey(0.92f, 0.15f),
                new GradientAlphaKey(0.80f, 0.55f),
                new GradientAlphaKey(0.0f, 1.0f)
            }
        );
        col.color = grad;

        var sizeLife = flameParticles.sizeOverLifetime;
        sizeLife.enabled = true;
        AnimationCurve sc = new AnimationCurve();
        sc.AddKey(0f, 0.55f);
        sc.AddKey(0.35f, 1.15f);
        sc.AddKey(1f, 0.15f);
        sizeLife.size = new ParticleSystem.MinMaxCurve(1f, sc);

        // Olov tebranishi (Noise):
        var noise = flameParticles.noise;
        noise.enabled = true;
        noise.strength = 0.35f;
        noise.frequency = 1.6f;
        noise.scrollSpeed = 1.2f;
        noise.damping = true;

        // 3. Uchqunlar (Sparks / Embers) - yuqoriga o'ynoqlab ko'tariluvchi qizil-sariq uchqunlar:
        GameObject sparkObj = new GameObject("Olov_Uchqunlari");
        sparkObj.transform.SetParent(transform);
        sparkObj.transform.position = transform.position + new Vector3(0f, 0.35f, 0f);
        sparkObj.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

        sparkParticles = sparkObj.AddComponent<ParticleSystem>();
        ParticleSystemRenderer spr = sparkObj.GetComponent<ParticleSystemRenderer>();
        spr.material = CreateParticleMaterial(sparkTex, true);

        var smain = sparkParticles.main;
        smain.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
        smain.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 2.6f);
        smain.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.08f);
        smain.simulationSpace = ParticleSystemSimulationSpace.World;
        smain.maxParticles = 65;

        var semiss = sparkParticles.emission;
        semiss.rateOverTime = 16f;

        var sshape = sparkParticles.shape;
        sshape.shapeType = ParticleSystemShapeType.Cone;
        sshape.radius = 0.20f;
        sshape.angle = 18f;

        var scol = sparkParticles.colorOverLifetime;
        scol.enabled = true;
        Gradient sgrad = new Gradient();
        sgrad.SetKeys(
            new GradientColorKey[] {
                new GradientColorKey(new Color(1f, 0.95f, 0.6f), 0f),
                new GradientColorKey(new Color(1f, 0.55f, 0.1f), 0.7f),
                new GradientColorKey(new Color(0.9f, 0.2f, 0.0f), 1f)
            },
            new GradientAlphaKey[] {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0.9f, 0.65f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        scol.color = sgrad;

        var snoise = sparkParticles.noise;
        snoise.enabled = true;
        snoise.strength = 0.45f;
        snoise.frequency = 0.8f;

        // 4. Tutun (Smoke) - gulxandan yuqoriga sekin ko'tariluvchi yarim shaffof tutun:
        GameObject smokeObj = new GameObject("Olov_Tutuni");
        smokeObj.transform.SetParent(transform);
        smokeObj.transform.position = transform.position + new Vector3(0f, 0.45f, 0f);
        smokeObj.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

        smokeParticles = smokeObj.AddComponent<ParticleSystem>();
        ParticleSystemRenderer smr = smokeObj.GetComponent<ParticleSystemRenderer>();
        smr.material = CreateParticleMaterial(smokeTex, false); // Alpha blend

        var mmain = smokeParticles.main;
        mmain.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.8f);
        mmain.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
        mmain.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.48f);
        mmain.startRotation = new ParticleSystem.MinMaxCurve(-Mathf.PI, Mathf.PI);
        mmain.simulationSpace = ParticleSystemSimulationSpace.World;
        mmain.maxParticles = 35;

        var memiss = smokeParticles.emission;
        memiss.rateOverTime = 9f;

        var mshape = smokeParticles.shape;
        mshape.shapeType = ParticleSystemShapeType.Cone;
        mshape.radius = 0.16f;
        mshape.angle = 12f;

        var mcol = smokeParticles.colorOverLifetime;
        mcol.enabled = true;
        Gradient mgrad = new Gradient();
        mgrad.SetKeys(
            new GradientColorKey[] {
                new GradientColorKey(new Color(0.22f, 0.20f, 0.18f), 0f),
                new GradientColorKey(new Color(0.38f, 0.36f, 0.35f), 1f)
            },
            new GradientAlphaKey[] {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.25f, 0.25f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        mcol.color = mgrad;

        var msize = smokeParticles.sizeOverLifetime;
        msize.enabled = true;
        AnimationCurve mc = new AnimationCurve();
        mc.AddKey(0f, 0.6f);
        mc.AddKey(1f, 2.4f); // Tepaga ko'tarilgach kengayadi
        msize.size = new ParticleSystem.MinMaxCurve(1f, mc);

        var mnoise = smokeParticles.noise;
        mnoise.enabled = true;
        mnoise.strength = 0.25f;
        mnoise.frequency = 0.5f;
    }

    Material CreateParticleMaterial(Texture2D tex, bool isAdditive)
    {
        Shader s = IslandAssetRegistry.FindTransparentShader();

        Material mat = new Material(s);
        mat.mainTexture = tex;
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", isAdditive ? (int)UnityEngine.Rendering.BlendMode.One : (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
        if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
        if (mat.HasProperty("_UseVertexColor")) mat.SetFloat("_UseVertexColor", 1f);
        if (mat.HasProperty("_FogInfluence")) mat.SetFloat("_FogInfluence", 0f);
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

        if (s != null && s.name.Contains("Universal Render Pipeline"))
        {
            mat.SetFloat("_Surface", 1.0f); // Transparent
            mat.SetFloat("_Blend", isAdditive ? 2.0f : 0.0f); // 2 = Additive, 0 = Alpha
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (isAdditive)
            {
                mat.EnableKeyword("_BLENDMODE_ADD");
            }
            else
            {
                mat.EnableKeyword("_BLENDMODE_ALPHA");
            }
        }

        return mat;
    }

    Texture2D LoadOrGenerateTexture(string fileName, System.Func<Texture2D> fallbackGenerator)
    {
        Texture2D loaded = IslandAssetRegistry.Load<Texture2D>($"Assets/Textures/Fire/{fileName}");
        if (loaded != null) return loaded;
        string diskPath = System.IO.Path.Combine(Application.dataPath, "Textures", "Fire", fileName);
        if (System.IO.File.Exists(diskPath))
        {
            try
            {
                byte[] bytes = System.IO.File.ReadAllBytes(diskPath);
                Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (tex.LoadImage(bytes))
                {
                    tex.wrapMode = TextureWrapMode.Clamp;
                    return tex;
                }
            }
            catch {}
        }
        return fallbackGenerator();
    }

    Texture2D GenerateFlameTexture()
    {
        Texture2D tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < 64; y++)
        {
            float ny = y / 63f;
            for (int x = 0; x < 64; x++)
            {
                float nx = (x - 31.5f) / 31.5f;
                float widthAtY = Mathf.Lerp(0.85f, 0.15f, ny);
                float dist = Mathf.Abs(nx) / Mathf.Max(0.01f, widthAtY);
                float alphaY = Mathf.Sin(ny * Mathf.PI);
                float alpha = Mathf.Clamp01(1f - dist) * alphaY;
                alpha = Mathf.Pow(alpha, 1.8f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        return tex;
    }

    Texture2D GenerateSparkTexture()
    {
        Texture2D tex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), new Vector2(15.5f, 15.5f)) / 15.5f;
                float alpha = Mathf.Clamp01(1f - dist);
                alpha = Mathf.Pow(alpha, 2.5f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        return tex;
    }

    Texture2D GenerateSmokeTexture()
    {
        Texture2D tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < 64; y++)
        {
            for (int x = 0; x < 64; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 31.5f;
                float alpha = Mathf.Clamp01(1f - dist);
                alpha = Mathf.SmoothStep(0f, 1f, alpha) * 0.85f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        return tex;
    }

    void SetupFireSound()
    {
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 1.0f; // 3D ovoz (yaqinlashganda eshitiladi)
        audioSource.minDistance = 1.5f;
        audioSource.maxDistance = 18f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        audioSource.loop = true;
        audioSource.volume = 0.65f;

        // Olov ovozi:
        AudioClip clip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HitSound.wav");
        if (clip != null)
        {
            // O'ziga xos qisirlash ritmi uchun
            StartCoroutine(CrackleSoundRoutine(clip));
        }
    }

    IEnumerator CrackleSoundRoutine(AudioClip clip)
    {
        while (true)
        {
            yield return new WaitForSeconds(Random.Range(0.25f, 0.65f));
            if (audioSource != null && clip != null)
            {
                audioSource.pitch = Random.Range(0.7f, 1.4f);
                audioSource.PlayOneShot(clip, Random.Range(0.15f, 0.35f) * IslandDemoMenuManager.SfxVolume);
            }
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, warmthRadius);
    }
}
