using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Orol Samoviy Ta'minot Sandig'i Tizimi (Supply Crate Drop System):
/// - Hech qanday g'alati samolyot, dron yoki tushunarsiz dumaloq sharlar yo'q!
/// - Orol osmonidan to'g'ridan-to'g'ri haqiqiy 3D yog'och ta'minot sandig'i tushadi.
/// - Ustida ko'rinib turuvchi qizil signal mash'alasi (Signal Flare) va mayin tutun bo'ladi.
/// - Xaritada ([M]) "📦 TA'MINOT" belgisi ko'rsatiladi.
/// - [E] bilan ochganda: 50 Tilla Tanga (Pul), 15 Yog'och, 12 Tosh, 3 Nayza, 2 Malham va 2 Baliq beradi.
/// - Har 5 daqiqada avtomatik yoki [P] tugmasi / Oqsoqol do'koni orqali chaqiriladi.
/// </summary>
public class IslandAirDropSystem : MonoBehaviour
{
    public static IslandAirDropSystem Instance { get; private set; }

    // Xarita va HUD uchun faol ta'minot sandiqlari lokatsiyasi:
    public static readonly List<Vector3> ActiveCratePositions = new List<Vector3>();

    [Header("Sozlamalar")]
    public float autoDropInterval = 300f; // Har 5 daqiqada yangi sandiq

    private AudioClip lootSound;
    private AudioClip impactSound;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandAirDropSystem");
        obj.AddComponent<IslandAirDropSystem>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        lootSound = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ChestOpen.ogg")
                 ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/LandSound.wav");
        impactSound = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_WoodBuild.ogg")
                   ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/WoodChop.wav");
    }

    void Start()
    {
        // Sahna ichida qolgan har qanday eski tushunarsiz parashyut yoki samolyot qoldiqlarini tozalash:
        CleanupLegacyObjects();
    }

    private void CleanupLegacyObjects()
    {
        string[] legacyNames = new string[]
        {
            "Military_Cargo_Plane",
            "Parachute_Assembly",
            "Canopy_Dome",
            "Canopy_Stripe"
        };

        foreach (string n in legacyNames)
        {
            GameObject go = GameObject.Find(n);
            if (go != null)
            {
                Destroy(go);
            }
        }
    }

    void Update()
    {
        // Foydalanuvchi talabiga ko'ra avtomatik sovg'a va airdrop tushishlari to'xtatildi!
        // Uning o'rniga Oqsoqol missiyalari tizimi ishlaydi.
    }

    /// <summary>
    /// Orolga yangi ta'minot sandig'ini tashlaydi (Hermit do'koni va tashqi chaqiruvlar uchun):
    /// </summary>
    public bool TriggerAirDropFlight(Vector3? customDropTarget = null)
    {
        return DropSupplyCrate(customDropTarget);
    }

    public bool DropSupplyCrate(Vector3? customDropTarget = null)
    {
        Vector3 dropCenter;
        if (customDropTarget.HasValue)
        {
            dropCenter = customDropTarget.Value;
        }
        else
        {
            FirstPersonPlayerController p = FirstPersonPlayerController.Instance;
            Vector3 basePos = (p != null) ? p.transform.position : new Vector3(720f, 0f, 850f);
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float dist = Random.Range(35f, 95f);
            dropCenter = new Vector3(basePos.x + Mathf.Cos(angle) * dist, 0f, basePos.z + Mathf.Sin(angle) * dist);

            // Orol chegarasi ichida ushlash:
            dropCenter.x = Mathf.Clamp(dropCenter.x, 540f, 920f);
            dropCenter.z = Mathf.Clamp(dropCenter.z, 640f, 980f);
        }

        Terrain t = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (t != null)
        {
            dropCenter.y = t.SampleHeight(dropCenter) + t.transform.position.y;
        }

        // Sandiqni osmondan (Y + 70m) tushirish:
        Vector3 spawnPos = dropCenter + Vector3.up * 70f;
        GameObject crateObj = new GameObject("Supply_Drop_Crate");
        crateObj.transform.position = spawnPos;

        AirSupplyCrate crate = crateObj.AddComponent<AirSupplyCrate>();
        crate.Initialize(dropCenter, lootSound, impactSound);

        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (player != null)
        {
            player.ShowNotification(Loc.T(
                "<color=#FFD700>📦 Osmondan yangi Ta'minot Sandig'i tushmoqda! Qizil signal tomon qarang!</color>",
                "<color=#FFD700>📦 A new Supply Crate is dropping from the sky! Look for the red flare!</color>",
                "<color=#FFD700>📦 С неба спускается ящик с припасами! Ищите красный сигнальный дым!</color>"
            ), 4.5f);
        }

        return true;
    }
}

/// <summary>
/// Osmondan tushuvchi, qizil signal chirog'i bor toza 3D Yog'och Ta'minot Sandig'i.
/// Hech qanday g'alati shar yoki parashyut qoldiqlari yo'q!
/// </summary>
public class AirSupplyCrate : MonoBehaviour
{
    public bool isLanded = false;
    public bool isOpened = false;

    private Vector3 targetGroundPos;
    private AudioClip lootSound;
    private AudioClip impactSound;
    private GameObject smokeFlareObj;
    private Light flareLight;
    private float descentSpeed = 9.5f;

    private FirstPersonPlayerController player;

    public void Initialize(Vector3 groundPos, AudioClip lootSnd, AudioClip impactSnd)
    {
        targetGroundPos = groundPos;
        lootSound = lootSnd;
        impactSound = impactSnd;

        // 1. Haqiqiy 3D Sandiq modelini o'rnatish:
        BuildCrateMesh();

        // 2. Qizil signal tutuni va chiroq (Uzoqdan ko'rinishi uchun):
        smokeFlareObj = BuildSignalFlare();

        // Xaritada ko'rinishi uchun ro'yxatga qo'shish:
        IslandAirDropSystem.ActiveCratePositions.Add(transform.position);
    }

    void Update()
    {
        if (player == null) player = FirstPersonPlayerController.Instance;

        // 1. Havodan yerga qarab tushish:
        if (!isLanded)
        {
            float groundY = targetGroundPos.y;
            Terrain t = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
            if (t != null)
            {
                groundY = t.SampleHeight(transform.position) + t.transform.position.y;
            }

            Vector3 p = transform.position;
            p.y -= descentSpeed * Time.deltaTime;

            if (p.y <= groundY + 0.05f)
            {
                p.y = groundY + 0.02f;
                transform.position = p;
                OnCrateLanded();
            }
            else
            {
                transform.position = p;
            }

            // Xarita koordinatasini yangilash:
            int idx = IslandAirDropSystem.ActiveCratePositions.IndexOf(transform.position);
            if (idx >= 0) IslandAirDropSystem.ActiveCratePositions[idx] = transform.position;
            return;
        }

        // 2. Yerga qo'ngach o'yinchi [E] bilan ochishi:
        if (!isOpened && player != null)
        {
            float dist = Vector3.Distance(player.transform.position, transform.position);
            if (dist <= 3.4f)
            {
                IslandInteractionFocus.RegisterCandidate(
                    "airdrop_crate_" + GetEntityId(),
                    Loc.T(
                        "📦 [E] Ta'minot Sandig'ini Ochish (Pul, Nayza, Resurslar)",
                        "📦 [E] Open Supply Crate (Gold, Spears, Supplies)",
                        "📦 [E] Открыть ящик припасов (Золото, Копья, Ресурсы)"
                    ),
                    transform.position + Vector3.up * 0.55f,
                    3.4f,
                    0.5f,
                    false,
                    dist,
                    0.6f,
                    () => OpenSupplyCrate());
            }
        }
    }

    private void OnCrateLanded()
    {
        isLanded = true;

        if (impactSound != null)
        {
            AudioSource.PlayClipAtPoint(impactSound, transform.position, 1.0f * IslandDemoMenuManager.SfxVolume);
        }

        if (flareLight != null)
        {
            flareLight.range = 24f;
            flareLight.intensity = 3.5f;
        }

        FirstPersonPlayerController p = FirstPersonPlayerController.Instance;
        if (p != null)
        {
            p.ShowNotification(Loc.T(
                "<color=#7CFC00>📦 Ta'minot Sandig'i yerga tushdi! Xaritadan [M] yoki qizil tutundan toping!</color>",
                "<color=#7CFC00>📦 Supply Crate has landed! Find it on the map [M] or via red flare smoke!</color>",
                "<color=#7CFC00>📦 Ящик с припасами приземлился! Найдите по карте [M] или красному дыму!</color>"
            ), 4f);
        }
    }

    private void OpenSupplyCrate()
    {
        isOpened = true;

        if (player != null)
        {
            player.goldCoins += 50;   // 50 Tilla Pul!
            player.woodCount += 15;   // 15 Yog'och
            player.stoneCount += 12;  // 12 Tosh
            player.healingHerbs += 2; // 2 Malham

            if (IslandWeaponAndCraftSystem.Instance != null)
            {
                IslandWeaponAndCraftSystem.Instance.spearCount += 3; // 3 Nayza
            }

            if (IslandSurvivalVitals.Instance != null)
            {
                IslandSurvivalVitals.Instance.cookedFishCount += 2; // 2 Baliq
            }

            player.ApplyActiveHotbarSlot();

            player.ShowNotification(Loc.T(
                "<color=#FFD700><b>🎉 TA'MINOT SANDIG'I OCHILDI!</b>\n+50 Tilla Tangalar (Pul)  •  +15 Yog'och  •  +12 Tosh\n+3 Jangovar Nayza  •  +2 Malham  •  +2 Baliq!</color>",
                "<color=#FFD700><b>🎉 SUPPLY CRATE OPENED!</b>\n+50 Gold Coins  •  +15 Wood  •  +12 Stones\n+3 Combat Spears  •  +2 Healing Herbs  •  +2 Fish!</color>",
                "<color=#FFD700><b>🎉 ЯЩИК ПРИПАСОВ ОТКРЫТ!</b>\n+50 Золота  •  +15 Дерева  •  +12 Камней\n+3 Копья  •  +2 Травы  •  +2 Рыбы!</color>"
            ), 6.0f);
        }

        if (lootSound != null)
        {
            AudioSource.PlayClipAtPoint(lootSound, transform.position, 1.0f * IslandDemoMenuManager.SfxVolume);
        }

        // Qizil signal tutunini o'chirish:
        if (smokeFlareObj != null)
        {
            Destroy(smokeFlareObj);
        }

        // Xaritadan o'chirish:
        IslandAirDropSystem.ActiveCratePositions.Remove(transform.position);

        // 35 soniyadan so'ng bo'sh sandiqni tozalash:
        Destroy(gameObject, 35f);
    }

    private void BuildCrateMesh()
    {
        // 1. Haqiqiy 3D Yog'och Sandiq (Treasure_Chest prefab):
        GameObject chestPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Nokobot/ColonialShip/02_Prefabs/Extra Items/Treasure_Chest.prefab");
        if (chestPrefab != null)
        {
            GameObject chestVisual = Instantiate(chestPrefab, transform);
            chestVisual.name = "Chest_Visual";
            chestVisual.transform.localPosition = Vector3.zero;
            chestVisual.transform.localRotation = Quaternion.identity;
            chestVisual.transform.localScale = new Vector3(1.35f, 1.35f, 1.35f);
        }
        else
        {
            // Zaxira: Sifatli yog'och sandiq kubi
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Crate_Body";
            body.transform.SetParent(transform);
            body.transform.localPosition = Vector3.zero;
            body.transform.localScale = new Vector3(1.4f, 1.0f, 1.2f);

            Material crateMat = IslandAssetRegistry.Load<Material>("Assets/Materials/WoodCrateMat.mat");
            if (crateMat != null) body.GetComponent<Renderer>().sharedMaterial = crateMat;
        }

        // BoxCollider:
        BoxCollider boxCol = GetComponent<BoxCollider>();
        if (boxCol == null) boxCol = gameObject.AddComponent<BoxCollider>();
        boxCol.size = new Vector3(1.6f, 1.2f, 1.4f);
        boxCol.center = new Vector3(0f, 0.6f, 0f);
    }

    private GameObject BuildSignalFlare()
    {
        GameObject flareRoot = new GameObject("Signal_Flare");
        flareRoot.transform.SetParent(transform);
        flareRoot.transform.localPosition = new Vector3(0f, 0.85f, 0f);

        // Signal mash'alasi silindri:
        GameObject canister = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        canister.name = "Flare_Canister";
        canister.transform.SetParent(flareRoot.transform);
        canister.transform.localPosition = Vector3.zero;
        canister.transform.localScale = new Vector3(0.12f, 0.16f, 0.12f);
        Shader litShader = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");
        if (litShader != null)
        {
            Material redMat = new Material(litShader);
            redMat.color = new Color(0.95f, 0.15f, 0.15f);
            canister.GetComponent<Renderer>().sharedMaterial = redMat;
        }
        Collider c = canister.GetComponent<Collider>(); if (c != null) Destroy(c);

        // Qizil nur (Light):
        flareLight = flareRoot.AddComponent<Light>();
        flareLight.type = LightType.Point;
        flareLight.color = new Color(1.0f, 0.22f, 0.18f);
        flareLight.range = 20f;
        flareLight.intensity = 3.0f;
        flareLight.shadows = LightShadows.None;

        // Yuqoriga o'rlovchi signal tutuni (ParticleSystem):
        ParticleSystem ps = flareRoot.AddComponent<ParticleSystem>();
        ParticleSystemRenderer psr = flareRoot.GetComponent<ParticleSystemRenderer>();
        Shader pShader = IslandAssetRegistry.FindTransparentShader();
        if (psr != null && pShader != null)
        {
            Texture2D softCircle = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            softCircle.wrapMode = TextureWrapMode.Clamp;
            float half = 15.5f;
            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 32; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float a = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy)), 2f);
                    softCircle.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            softCircle.Apply();

            Material flareSmokeMat = new Material(pShader);
            if (flareSmokeMat.HasProperty("_BaseMap")) flareSmokeMat.SetTexture("_BaseMap", softCircle);
            flareSmokeMat.mainTexture = softCircle;
            flareSmokeMat.color = new Color(0.95f, 0.25f, 0.20f, 0.70f);
            if (flareSmokeMat.HasProperty("_BaseColor")) flareSmokeMat.SetColor("_BaseColor", flareSmokeMat.color);
            if (flareSmokeMat.HasProperty("_UseVertexColor")) flareSmokeMat.SetFloat("_UseVertexColor", 1f);
            if (flareSmokeMat.HasProperty("_SrcBlend")) flareSmokeMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (flareSmokeMat.HasProperty("_DstBlend")) flareSmokeMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (flareSmokeMat.HasProperty("_ZWrite")) flareSmokeMat.SetInt("_ZWrite", 0);
            flareSmokeMat.renderQueue = 3010;
            psr.material = flareSmokeMat;
        }

        var main = ps.main;
        main.startLifetime = 5.0f;
        main.startSpeed = 2.2f;
        main.startSize = 1.4f;
        main.startColor = new Color(0.92f, 0.20f, 0.18f, 0.60f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = -0.18f; // Havoga qarab yuqoriga intiladi

        var emission = ps.emission;
        emission.rateOverTime = 18f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 10f;
        shape.radius = 0.2f;

        var sizeOverLifetime = ps.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        AnimationCurve curve = new AnimationCurve();
        curve.AddKey(0f, 0.4f);
        curve.AddKey(1f, 2.5f);
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, curve);

        return flareRoot;
    }
}
