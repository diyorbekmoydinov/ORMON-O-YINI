using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Orol Chetlari va Lager Atrofi Uchun Qo'riqlash Mash'alalari Tizimi (Standing Perimeter Torch System):
/// - Oqsoqol do'konidan [B] sotib olinadi, hotbarda tanlanib [LMB] bilan orolning istalgan joyiga (jumladan orol chetlariga) o'rnatiladi.
/// - Har bir o'rnatilgan mash'ala 32m radiusni yorqin yoritadi va 36m atrofda harakatlanayotgan zombilarni aniqlaydi.
/// - Aniqlangan zombilar ekranda va [M] Xaritada ogohlantirish belgisi bilan ko'rinib turadi!
/// </summary>
public class IslandStandingTorchSystem : MonoBehaviour
{
    public static IslandStandingTorchSystem Instance { get; private set; }
    public static readonly List<StandingPerimeterTorch> AllPlacedTorches = new List<StandingPerimeterTorch>();
    public static readonly List<WallMountedTorch> AllPlacedWallTorches = new List<WallMountedTorch>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticLists()
    {
        AllPlacedTorches.Clear();
        AllPlacedWallTorches.Clear();
    }

    [Header("Inventar va Aniqlash Parametrlari")]
    public int torchInventoryCount = 0; // Boshida 0 — Oqsoqol do'konidan [B] sotib olinadi
    public int wallTorchInventoryCount = 0; // Uylar devori va chetiga yopishtiriladigan kichik mash'alalar
    public float lightRadius = 32.0f;
    public float detectRadius = 36.0f;

    private AudioSource sfxSource;
    private AudioClip placeClip;
    private Material sharedPoleMat;
    private Material sharedStoneMat;
    private Material sharedIronMat;
    private Material sharedEmberMat;

    private readonly List<IslandMonsterAI> spottedZombies = new List<IslandMonsterAI>();
    private readonly List<TorchLightCandidate> lightCandidates = new List<TorchLightCandidate>(64);
    private float scanTimer = 0f;
    private Camera cachedCam;

    private struct TorchLightCandidate
    {
        public StandingPerimeterTorch standing;
        public WallMountedTorch wall;
        public float distSq;
    }

    private Texture2D alertBgTex;
    private GUIStyle alertStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandStandingTorchSystem");
        obj.AddComponent<IslandStandingTorchSystem>();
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
        placeClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_WoodBuild.ogg")
                 ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/WoodChop.wav");
    }

    public void AddTorches(int amount)
    {
        if (amount <= 0) return;
        torchInventoryCount += amount;
        FirstPersonPlayerController.Instance?.ApplyActiveHotbarSlot();
    }

    public void AddWallTorches(int amount)
    {
        if (amount <= 0) return;
        wallTorchInventoryCount += amount;
        FirstPersonPlayerController.Instance?.ApplyActiveHotbarSlot();
    }

    public bool TryPlaceWallTorchOnTarget()
    {
        FirstPersonPlayerController player = FirstPersonPlayerController.Instance ?? FindAnyObjectByType<FirstPersonPlayerController>();
        if (player == null || player.isOnShipDeck || player.isIntroCutsceneActive) return false;

        if (wallTorchInventoryCount <= 0)
        {
            player.ShowNotification(Loc.T(
                "<color=#FF8844>🏮 Kichik devor mash'alasi qolmadi! Oqsoqoldan [B] oling.</color>",
                "<color=#FF8844>🏮 No small wall torches left! Buy from Elder Shop [B].</color>",
                "<color=#FF8844>🏮 Не осталось настенных факелов! Купите в лавке [B].</color>"
            ), 2.8f);
            return false;
        }

        if (!TryRaycastWallSurface(player, out RaycastHit bestHit))
        {
            player.ShowNotification(Loc.T(
                "<color=#FFAA44>🏮 Uy devori, yog'och to'sini yoki chetiga qarab [LMB] bosing!</color>",
                "<color=#FFAA44>🏮 Aim at a house wall, wooden beam, or edge and press [LMB]!</color>",
                "<color=#FFAA44>🏮 Наведите на стену дома, балку или край и нажмите [ЛКМ]!</color>"
            ), 2.8f);
            return false;
        }

        for (int i = AllPlacedWallTorches.Count - 1; i >= 0; i--)
        {
            WallMountedTorch wt = AllPlacedWallTorches[i];
            if (wt == null) continue;
            if (Vector3.Distance(bestHit.point, wt.transform.position) < 0.65f)
            {
                player.ShowNotification(Loc.T(
                    "<color=#FF6666>⚠️ Bu joyda allaqachon kichik mash'ala bor!</color>",
                    "<color=#FF6666>⚠️ There is already a small torch here!</color>",
                    "<color=#FF6666>⚠️ Здесь уже висит факел!</color>"
                ), 2.2f);
                return false;
            }
        }

        SpawnWallTorchAt(bestHit.point, bestHit.normal);
        wallTorchInventoryCount--;

        if (sfxSource != null && placeClip != null)
        {
            sfxSource.pitch = Random.Range(1.02f, 1.18f);
            sfxSource.PlayOneShot(placeClip, 0.80f * IslandDemoMenuManager.SfxVolume);
        }

        player.ApplyActiveHotbarSlot();
        player.ShowNotification(Loc.T(
            $"<color=#FFB833>🏮 <b>Kichik Devor Mash'alasi yopishtirildi!</b> Kechki payt yorqin yonib turadi. Qoldi: {wallTorchInventoryCount} ta</color>",
            $"<color=#FFB833>🏮 <b>Small Wall Torch attached!</b> Glows brightly at night. Left: {wallTorchInventoryCount}</color>",
            $"<color=#FFB833>🏮 <b>Настенный факел закреплён!</b> Ярко светит ночью. Осталось: {wallTorchInventoryCount}</color>"
        ), 3.2f);
        return true;
    }

    private bool TryRaycastWallSurface(FirstPersonPlayerController player, out RaycastHit validHit)
    {
        validHit = default;
        if (player == null) return false;

        Transform camTr = player.cameraTransform != null ? player.cameraTransform : (Camera.main != null ? Camera.main.transform : player.transform);
        Ray ray = new Ray(camTr.position, camTr.forward);
        RaycastHit[] hits = Physics.RaycastAll(ray, 5.5f, ~0, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return false;

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null) continue;
            if (c.GetComponentInParent<FirstPersonPlayerController>() != null) continue;
            validHit = hits[i];
            return true;
        }
        return false;
    }

    public WallMountedTorch SpawnWallTorchAt(Vector3 hitPos, Vector3 surfaceNormal)
    {
        EnsureSharedMaterials();
        Vector3 normal = surfaceNormal.sqrMagnitude > 0.001f ? surfaceNormal.normalized : Vector3.forward;

        GameObject root = new GameObject("Kichik_Devor_Mashalasi");
        bool isWallOrEdge = Mathf.Abs(normal.y) < 0.72f;

        Transform fxTr = null;
        Light wLight;

        if (isWallOrEdge)
        {
            Vector3 horizontalN = new Vector3(normal.x, 0f, normal.z);
            if (horizontalN.sqrMagnitude < 0.001f) horizontalN = Vector3.forward;
            root.transform.position = hitPos + horizontalN.normalized * 0.02f;
            root.transform.rotation = Quaternion.LookRotation(horizontalN.normalized, Vector3.up);

            // 1. Temir devor plastinkasi va ushlagich halqa:
            GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.name = "Wall_Bracket_Plate";
            plate.transform.SetParent(root.transform, false);
            plate.transform.localPosition = new Vector3(0f, 0f, 0.02f);
            plate.transform.localScale = new Vector3(0.11f, 0.22f, 0.04f);
            plate.GetComponent<Renderer>().sharedMaterial = sharedIronMat;
            Destroy(plate.GetComponent<Collider>());

            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Wall_Bracket_Ring";
            ring.transform.SetParent(root.transform, false);
            ring.transform.localPosition = new Vector3(0f, -0.02f, 0.11f);
            ring.transform.localRotation = Quaternion.Euler(34f, 0f, 0f);
            ring.transform.localScale = new Vector3(0.10f, 0.035f, 0.10f);
            ring.GetComponent<Renderer>().sharedMaterial = sharedIronMat;
            Destroy(ring.GetComponent<Collider>());

            // 2. Oldinga 34° chiqib turgan ixcham yog'och mash'ala dastasi:
            GameObject angledPivot = new GameObject("Torch_Arm_Pivot");
            angledPivot.transform.SetParent(root.transform, false);
            angledPivot.transform.localPosition = new Vector3(0f, -0.02f, 0.11f);
            angledPivot.transform.localRotation = Quaternion.Euler(34f, 0f, 0f);

            GameObject stick = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stick.name = "Mini_Torch_Stick";
            stick.transform.SetParent(angledPivot.transform, false);
            stick.transform.localPosition = new Vector3(0f, 0.12f, 0f);
            stick.transform.localScale = new Vector3(0.055f, 0.20f, 0.055f);
            stick.GetComponent<Renderer>().sharedMaterial = sharedPoleMat;
            Destroy(stick.GetComponent<Collider>());

            GameObject ember = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ember.name = "Mini_Torch_Ember";
            ember.transform.SetParent(angledPivot.transform, false);
            ember.transform.localPosition = new Vector3(0f, 0.34f, 0f);
            ember.transform.localScale = new Vector3(0.11f, 0.10f, 0.11f);
            ember.GetComponent<Renderer>().sharedMaterial = sharedEmberMat;
            Destroy(ember.GetComponent<Collider>());

            GameObject vefectsFire = IslandAssetRegistry.Load<GameObject>("Assets/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Small.prefab");
            if (vefectsFire != null)
            {
                GameObject fx = Instantiate(vefectsFire, angledPivot.transform);
                fx.name = "Mini_Torch_Fire_FX";
                fx.transform.localPosition = new Vector3(0f, 0.36f, 0f);
                fx.transform.localScale = Vector3.one * 0.52f;
                fxTr = fx.transform;
            }

            GameObject lightObj = new GameObject("WallTorch_PointLight");
            lightObj.transform.SetParent(angledPivot.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, 0.52f, 0.06f);
            wLight = lightObj.AddComponent<Light>();
        }
        else
        {
            root.transform.position = hitPos + Vector3.up * 0.02f;
            root.transform.rotation = Quaternion.identity;

            GameObject padObj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            padObj.name = "Ledge_Torch_Base";
            padObj.transform.SetParent(root.transform, false);
            padObj.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            padObj.transform.localScale = new Vector3(0.18f, 0.03f, 0.18f);
            padObj.GetComponent<Renderer>().sharedMaterial = sharedIronMat;
            Destroy(padObj.GetComponent<Collider>());

            GameObject stick = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stick.name = "Ledge_Torch_Stick";
            stick.transform.SetParent(root.transform, false);
            stick.transform.localPosition = new Vector3(0f, 0.24f, 0f);
            stick.transform.localScale = new Vector3(0.06f, 0.21f, 0.06f);
            stick.GetComponent<Renderer>().sharedMaterial = sharedPoleMat;
            Destroy(stick.GetComponent<Collider>());

            GameObject ember = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ember.name = "Ledge_Torch_Ember";
            ember.transform.SetParent(root.transform, false);
            ember.transform.localPosition = new Vector3(0f, 0.47f, 0f);
            ember.transform.localScale = new Vector3(0.11f, 0.10f, 0.11f);
            ember.GetComponent<Renderer>().sharedMaterial = sharedEmberMat;
            Destroy(ember.GetComponent<Collider>());

            GameObject vefectsFire = IslandAssetRegistry.Load<GameObject>("Assets/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Small.prefab");
            if (vefectsFire != null)
            {
                GameObject fx = Instantiate(vefectsFire, root.transform);
                fx.name = "Ledge_Torch_Fire_FX";
                fx.transform.localPosition = new Vector3(0f, 0.49f, 0f);
                fx.transform.localScale = Vector3.one * 0.52f;
                fxTr = fx.transform;
            }

            GameObject lightObj = new GameObject("WallTorch_PointLight");
            lightObj.transform.SetParent(root.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, 0.65f, 0f);
            wLight = lightObj.AddComponent<Light>();
        }

        wLight.type = LightType.Point;
        wLight.color = new Color(1.0f, 0.66f, 0.24f);
        wLight.range = 17.5f;
        wLight.intensity = 4.0f;
        wLight.shadows = LightShadows.None;
        IslandPerformanceOptimizer.Instance?.RegisterDynamicLight(wLight);

        WallMountedTorch comp = root.AddComponent<WallMountedTorch>();
        comp.wallNormal = normal;
        comp.fireLight = wLight;
        comp.fireFxTransform = fxTr;
        return comp;
    }

    public bool TryPlaceStandingTorchInFront()
    {
        FirstPersonPlayerController player = FirstPersonPlayerController.Instance ?? FindAnyObjectByType<FirstPersonPlayerController>();
        if (player == null || player.isOnShipDeck || player.isIntroCutsceneActive) return false;

        if (torchInventoryCount <= 0)
        {
            player.ShowNotification(Loc.T(
                "<color=#FF8844>🔥 Sizda qo'riqlash mash'alasi yo'q! Oqsoqol do'konidan [B] sotib oling.</color>",
                "<color=#FF8844>🔥 You have no guard torches! Buy from Elder Shop [B].</color>",
                "<color=#FF8844>🔥 У вас нет сторожевого факела! Купите в лавке [B].</color>"
            ), 2.8f);
            return false;
        }

        Vector3 flatFwd = player.transform.forward;
        flatFwd.y = 0f;
        if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
        flatFwd.Normalize();

        Vector3 placePos = player.transform.position + flatFwd * 2.4f;
        Terrain t = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (t != null)
        {
            placePos.y = t.SampleHeight(placePos) + t.transform.position.y;
        }
        else
        {
            placePos.y = player.transform.position.y;
        }

        // Chuqur suv ichiga o'rnatib bo'lmaydi, lekin sohil/orol chetlariga (y >= 0.35m) o'rnatish mumkin:
        if (placePos.y < 0.35f)
        {
            player.ShowNotification(Loc.T(
                "<color=#FF6666>⚠️ Suv ichiga mash'ala o'rnatib bo'lmaydi! Quruq sohil yoki orol chetini tanlang.</color>",
                "<color=#FF6666>⚠️ Cannot place a torch in water! Pick dry shore or ground.</color>",
                "<color=#FF6666>⚠️ Нельзя ставить факел в воду! Выберите сухой берег.</color>"
            ), 2.5f);
            return false;
        }

        for (int i = AllPlacedTorches.Count - 1; i >= 0; i--)
        {
            StandingPerimeterTorch existing = AllPlacedTorches[i];
            if (existing == null) continue;
            if (Vector3.Distance(placePos, existing.transform.position) < 2.4f)
            {
                player.ShowNotification(Loc.T(
                    "<color=#FF6666>⚠️ Bu yerda allaqachon mash'ala bor! Kengroq oraliqqa o'rnating.</color>",
                    "<color=#FF6666>⚠️ There is already a torch here! Space them out further.</color>",
                    "<color=#FF6666>⚠️ Здесь уже стоит факел! Отступите чуть дальше.</color>"
                ), 2.4f);
                return false;
            }
        }

        SpawnStandingTorchAt(placePos);
        torchInventoryCount--;

        if (sfxSource != null && placeClip != null)
        {
            sfxSource.pitch = Random.Range(0.95f, 1.10f);
            sfxSource.PlayOneShot(placeClip, 0.85f * IslandDemoMenuManager.SfxVolume);
        }

        player.ApplyActiveHotbarSlot();
        player.ShowNotification(Loc.T(
            $"<color=#FFB833>🔥 <b>Qo'riqlash Mash'alasi o'rnatildi!</b> ({Mathf.RoundToInt(detectRadius)}m radiusda zombilarni aniqlaydi). Qoldi: {torchInventoryCount} ta</color>",
            $"<color=#FFB833>🔥 <b>Guard Torch placed!</b> (Detects zombies within {Mathf.RoundToInt(detectRadius)}m). Left: {torchInventoryCount}</color>",
            $"<color=#FFB833>🔥 <b>Сторожевой факел установлен!</b> (Обнаружение зомби: {Mathf.RoundToInt(detectRadius)} м). Осталось: {torchInventoryCount}</color>"
        ), 3.5f);
        return true;
    }

    private Material sharedClothMat;

    private void EnsureSharedMaterials()
    {
        if (sharedPoleMat != null) return;
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");
        Texture2D barkTex = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1.png");
        Texture2D barkNorm = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1_Normal.png");

        sharedPoleMat = new Material(lit) { color = new Color(0.55f, 0.36f, 0.20f) };
        if (barkTex != null)
        {
            sharedPoleMat.mainTexture = barkTex;
            if (sharedPoleMat.HasProperty("_BaseMap")) sharedPoleMat.SetTexture("_BaseMap", barkTex);
        }
        if (barkNorm != null)
        {
            if (sharedPoleMat.HasProperty("_BumpMap")) sharedPoleMat.SetTexture("_BumpMap", barkNorm);
            if (sharedPoleMat.HasProperty("_BumpScale")) sharedPoleMat.SetFloat("_BumpScale", 0.7f);
            sharedPoleMat.EnableKeyword("_NORMALMAP");
        }
        sharedPoleMat.SetFloat("_Smoothness", 0.18f);
        sharedPoleMat.enableInstancing = true;

        Texture2D pitchTex = IslandAssetRegistry.Load<Texture2D>("Assets/Medieval_house_lite/Textures/firewood/firewood_BaseColor.png");
        Texture2D pitchNorm = IslandAssetRegistry.Load<Texture2D>("Assets/Medieval_house_lite/Textures/firewood/firewood_Normal.png");
        sharedClothMat = new Material(lit) { color = new Color(0.24f, 0.16f, 0.11f) };
        if (pitchTex != null)
        {
            sharedClothMat.mainTexture = pitchTex;
            if (sharedClothMat.HasProperty("_BaseMap")) sharedClothMat.SetTexture("_BaseMap", pitchTex);
        }
        if (pitchNorm != null)
        {
            if (sharedClothMat.HasProperty("_BumpMap")) sharedClothMat.SetTexture("_BumpMap", pitchNorm);
            if (sharedClothMat.HasProperty("_BumpScale")) sharedClothMat.SetFloat("_BumpScale", 0.75f);
            sharedClothMat.EnableKeyword("_NORMALMAP");
        }
        sharedClothMat.SetFloat("_Smoothness", 0.12f);
        sharedClothMat.enableInstancing = true;

        sharedStoneMat = new Material(lit) { color = new Color(0.36f, 0.36f, 0.38f) };
        sharedStoneMat.SetFloat("_Smoothness", 0.14f);
        sharedStoneMat.enableInstancing = true;

        sharedIronMat = new Material(lit) { color = new Color(0.16f, 0.17f, 0.20f) };
        sharedIronMat.SetFloat("_Metallic", 0.82f);
        sharedIronMat.SetFloat("_Smoothness", 0.44f);
        sharedIronMat.enableInstancing = true;

        sharedEmberMat = new Material(lit) { color = new Color(1.0f, 0.45f, 0.08f) };
        sharedEmberMat.EnableKeyword("_EMISSION");
        sharedEmberMat.SetColor("_EmissionColor", new Color(1.0f, 0.42f, 0.05f) * 2.2f);
        sharedEmberMat.enableInstancing = true;
    }

    public StandingPerimeterTorch SpawnStandingTorchAt(Vector3 worldPos)
    {
        EnsureSharedMaterials();

        Terrain t = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (t != null)
        {
            worldPos.y = t.SampleHeight(worldPos) + t.transform.position.y;
        }

        GameObject root = new GameObject("Qoriqlash_Mashalasi");
        root.transform.position = worldPos;
        root.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

        // 1. Tosh asos halqasi (Base):
        GameObject baseStone = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        baseStone.name = "Torch_Base";
        baseStone.transform.SetParent(root.transform, false);
        baseStone.transform.localPosition = new Vector3(0f, 0.10f, 0f);
        baseStone.transform.localScale = new Vector3(0.46f, 0.10f, 0.46f);
        baseStone.GetComponent<Renderer>().sharedMaterial = sharedStoneMat;
        Destroy(baseStone.GetComponent<Collider>());

        // 2. Baland yog'och ustun (2.1m):
        GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.name = "Torch_Pole";
        pole.transform.SetParent(root.transform, false);
        pole.transform.localPosition = new Vector3(0f, 1.05f, 0f);
        pole.transform.localScale = new Vector3(0.11f, 1.05f, 0.11f);
        pole.GetComponent<Renderer>().sharedMaterial = sharedPoleMat;
        Destroy(pole.GetComponent<Collider>());

        // 3. Temir savat / olovdon (Brazier Basket) + 4 ta zarb qilingan temir qafas panjasi:
        GameObject brazier = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        brazier.name = "Torch_Brazier";
        brazier.transform.SetParent(root.transform, false);
        brazier.transform.localPosition = new Vector3(0f, 2.04f, 0f);
        brazier.transform.localScale = new Vector3(0.30f, 0.08f, 0.30f);
        brazier.GetComponent<Renderer>().sharedMaterial = sharedIronMat;
        Destroy(brazier.GetComponent<Collider>());

        for (int p = 0; p < 4; p++)
        {
            float angRad = p * 90f * Mathf.Deg2Rad;
            GameObject prong = GameObject.CreatePrimitive(PrimitiveType.Cube);
            prong.name = $"Torch_Prong_{p}";
            prong.transform.SetParent(root.transform, false);
            prong.transform.localPosition = new Vector3(Mathf.Sin(angRad) * 0.14f, 2.16f, Mathf.Cos(angRad) * 0.14f);
            prong.transform.localRotation = Quaternion.Euler(Mathf.Cos(angRad) * 14f, 0f, -Mathf.Sin(angRad) * 14f);
            prong.transform.localScale = new Vector3(0.028f, 0.24f, 0.028f);
            prong.GetComponent<Renderer>().sharedMaterial = sharedIronMat;
            Destroy(prong.GetComponent<Collider>());
        }

        // 4. Qatron va ko'mirlangan yog'och o'zak + cho'g' yadrosi:
        GameObject pitchCore = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        pitchCore.name = "Torch_Pitch_Core";
        pitchCore.transform.SetParent(root.transform, false);
        pitchCore.transform.localPosition = new Vector3(0f, 2.17f, 0f);
        pitchCore.transform.localScale = new Vector3(0.22f, 0.13f, 0.22f);
        pitchCore.GetComponent<Renderer>().sharedMaterial = sharedClothMat;
        Destroy(pitchCore.GetComponent<Collider>());

        GameObject ember = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ember.name = "Torch_Ember";
        ember.transform.SetParent(root.transform, false);
        ember.transform.localPosition = new Vector3(0f, 2.24f, 0f);
        ember.transform.localScale = new Vector3(0.20f, 0.14f, 0.20f);
        ember.GetComponent<Renderer>().sharedMaterial = sharedEmberMat;
        Destroy(ember.GetComponent<Collider>());

        // 5. Vefects jonli olov zarrachalari:
        GameObject vefectsFire = IslandAssetRegistry.Load<GameObject>("Assets/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Small.prefab");
        if (vefectsFire != null)
        {
            GameObject fx = Instantiate(vefectsFire, root.transform);
            fx.name = "Torch_Fire_FX";
            fx.transform.localPosition = new Vector3(0f, 2.22f, 0f);
            fx.transform.localScale = Vector3.one * 1.15f;
        }

        // 6. Keng yorituvchi iliq PointLight (32m):
        GameObject lightObj = new GameObject("Torch_PointLight");
        lightObj.transform.SetParent(root.transform, false);
        lightObj.transform.localPosition = new Vector3(0f, 2.55f, 0f);
        Light pLight = lightObj.AddComponent<Light>();
        pLight.type = LightType.Point;
        pLight.color = new Color(1.0f, 0.65f, 0.24f);
        pLight.range = lightRadius;
        pLight.intensity = 4.2f;
        pLight.shadows = LightShadows.None;
        IslandPerformanceOptimizer.Instance?.RegisterDynamicLight(pLight);

        // 7. Olov chirsillash tovushi (faqat yaqin kelganda eshitiladi):
        AudioSource fireSfx = root.AddComponent<AudioSource>();
        fireSfx.spatialBlend = 1.0f;
        fireSfx.minDistance = 2.0f;
        fireSfx.maxDistance = 14.0f;
        fireSfx.rolloffMode = AudioRolloffMode.Linear;
        fireSfx.loop = true;
        fireSfx.volume = 0.32f;
        AudioClip fireClip = IslandAssetRegistry.Load<AudioClip>("Assets/Vefects/Free Fire VFX URP/Audio/SFX_FireSmall_L.wav");
        if (fireClip != null)
        {
            fireSfx.clip = fireClip;
            fireSfx.Play();
        }

        StandingPerimeterTorch comp = root.AddComponent<StandingPerimeterTorch>();
        comp.fireLight = pLight;
        return comp;
    }

    public void ClearAllPlacedTorches()
    {
        for (int i = AllPlacedTorches.Count - 1; i >= 0; i--)
        {
            if (AllPlacedTorches[i] != null)
            {
                Destroy(AllPlacedTorches[i].gameObject);
            }
        }
        AllPlacedTorches.Clear();
        for (int i = AllPlacedWallTorches.Count - 1; i >= 0; i--)
        {
            if (AllPlacedWallTorches[i] != null)
            {
                Destroy(AllPlacedWallTorches[i].gameObject);
            }
        }
        AllPlacedWallTorches.Clear();
        spottedZombies.Clear();
    }

    public static bool IsPositionSpottedByTorch(Vector3 worldPos)
    {
        float rad = (Instance != null) ? Instance.detectRadius : 36.0f;
        float radSq = rad * rad;
        for (int i = 0; i < AllPlacedTorches.Count; i++)
        {
            StandingPerimeterTorch st = AllPlacedTorches[i];
            if (st == null) continue;
            Vector3 tp = st.transform.position;
            float dx = worldPos.x - tp.x;
            float dz = worldPos.z - tp.z;
            if (dx * dx + dz * dz <= radSq) return true;
        }
        return false;
    }

    void Update()
    {
        FirstPersonPlayerController pl = FirstPersonPlayerController.Instance;
        if (pl != null && !pl.isOnShipDeck && !pl.isIntroCutsceneActive && wallTorchInventoryCount > 0 &&
            !IslandDemoMenuManager.IsMenuOpen && !IslandWorldMap.IsMapOpen && !HermitBarterShop.IsShopOpen &&
            !IslandMysteryAndFinale.IsReadingNote && !IslandCargoStorage.IsAnyStorageOpen && !IslandBackpackUI.IsBackpackOpen)
        {
            var items = pl.GetActiveHotbarItems();
            if (items.Count > 0)
            {
                int idx = Mathf.Clamp(pl.activeHotbarIndex, 0, items.Count - 1);
                if (items[idx].type == FirstPersonPlayerController.HotbarItemType.WallTorch && TryRaycastWallSurface(pl, out _))
                {
                    pl.SetInteractionPrompt(Loc.T(
                        "🏮 [LMB] Kichik Mash'alani Uy Devoriga Yopishtirish",
                        "🏮 [LMB] Attach Small Torch to Wall",
                        "🏮 [ЛКМ] Прикрепить факел к стене"
                    ), 0.15f);
                }
            }
        }

        scanTimer -= Time.deltaTime;
        if (scanTimer > 0f) return;
        scanTimer = 0.35f;

        UpdateTorchLightBudget(pl);

        spottedZombies.Clear();
        if (AllPlacedTorches.Count == 0) return;

        var monsters = IslandMonsterAI.AllActiveMonsters;
        for (int i = 0; i < monsters.Count; i++)
        {
            IslandMonsterAI m = monsters[i];
            if (m == null || !m.IsActiveAndVisible) continue;
            if (IsPositionSpottedByTorch(m.transform.position))
            {
                spottedZombies.Add(m);
            }
        }
    }

    private void UpdateTorchLightBudget(FirstPersonPlayerController pl)
    {
        if (pl == null) return;
        Vector3 pPos = pl.transform.position;
        bool isEveningOrNight = DayNightAtmosphereController.Instance == null ||
                                DayNightAtmosphereController.Instance.IsNight ||
                                DayNightAtmosphereController.Instance.timeOfDay >= 17.6f ||
                                DayNightAtmosphereController.Instance.timeOfDay <= 6.4f;
        float wallRangeSq = isEveningOrNight ? (65f * 65f) : (16f * 16f);
        float standRangeSq = 65f * 65f;

        lightCandidates.Clear();
        for (int i = 0; i < AllPlacedTorches.Count; i++)
        {
            StandingPerimeterTorch st = AllPlacedTorches[i];
            if (st == null) continue;
            st.allowPointLight = false;
            float dSq = (st.transform.position - pPos).sqrMagnitude;
            if (dSq <= standRangeSq)
            {
                lightCandidates.Add(new TorchLightCandidate { standing = st, distSq = dSq });
            }
        }
        for (int i = 0; i < AllPlacedWallTorches.Count; i++)
        {
            WallMountedTorch wt = AllPlacedWallTorches[i];
            if (wt == null) continue;
            wt.allowPointLight = false;
            float dSq = (wt.transform.position - pPos).sqrMagnitude;
            if (dSq <= wallRangeSq)
            {
                lightCandidates.Add(new TorchLightCandidate { wall = wt, distSq = dSq });
            }
        }

        if (lightCandidates.Count == 0) return;
        lightCandidates.Sort((a, b) => a.distSq.CompareTo(b.distSq));
        int budget = Mathf.Min(8, lightCandidates.Count);
        for (int i = 0; i < budget; i++)
        {
            if (lightCandidates[i].standing != null) lightCandidates[i].standing.allowPointLight = true;
            if (lightCandidates[i].wall != null) lightCandidates[i].wall.allowPointLight = true;
        }
    }

    private void EnsureGuiStyles()
    {
        if (alertStyle != null) return;
        alertBgTex = new Texture2D(1, 1);
        alertBgTex.SetPixel(0, 0, new Color(0.55f, 0.08f, 0.04f, 0.85f));
        alertBgTex.Apply();

        alertStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        alertStyle.normal.background = alertBgTex;
        alertStyle.normal.textColor = new Color(1.0f, 0.88f, 0.45f);
    }

    void OnGUI()
    {
        if (spottedZombies.Count == 0) return;
        if (IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen || HermitBarterShop.IsShopOpen || IslandMysteryAndFinale.IsReadingNote || IslandCargoStorage.IsAnyStorageOpen || IslandBackpackUI.IsBackpackOpen) return;

        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (player == null || player.isOnShipDeck || player.isIntroCutsceneActive) return;

        if (cachedCam == null)
        {
            cachedCam = (player.cameraTransform != null) ? player.cameraTransform.GetComponent<Camera>() : Camera.main;
        }
        if (cachedCam == null) return;

        EnsureGuiStyles();
        Vector3 pPos = player.transform.position;

        for (int i = 0; i < spottedZombies.Count; i++)
        {
            IslandMonsterAI m = spottedZombies[i];
            if (m == null || m.currentState == IslandMonsterAI.MonsterState.Dead) continue;

            float dist = Vector3.Distance(pPos, m.transform.position);
            if (dist > 140f) continue;

            Vector3 screenPos = cachedCam.WorldToScreenPoint(m.transform.position + Vector3.up * 2.2f);
            if (screenPos.z <= 0.1f) continue;

            float guiX = screenPos.x;
            float guiY = Screen.height - screenPos.y;
            if (guiX < 20f || guiX > Screen.width - 20f || guiY < 16f || guiY > Screen.height - 16f) continue;

            string zTag = Loc.T("ZOMBI", "ZOMBIE", "ЗОМБИ");
            GUI.Label(new Rect(guiX - 58f, guiY - 12f, 116f, 22f), $"⚠️ {zTag} ({Mathf.RoundToInt(dist)}m)", alertStyle);
        }
    }
}

public class StandingPerimeterTorch : MonoBehaviour
{
    public Light fireLight;
    public bool allowPointLight = true;
    private AudioSource cachedFireAudio;
    private float baseIntensity = 4.2f;
    private float flickerSeed;

    void OnEnable()
    {
        if (!IslandStandingTorchSystem.AllPlacedTorches.Contains(this))
        {
            IslandStandingTorchSystem.AllPlacedTorches.Add(this);
        }
    }

    void OnDisable()
    {
        IslandStandingTorchSystem.AllPlacedTorches.Remove(this);
    }

    void OnDestroy()
    {
        IslandStandingTorchSystem.AllPlacedTorches.Remove(this);
    }

    void Start()
    {
        flickerSeed = Random.Range(0f, 100f);
        if (fireLight != null) baseIntensity = fireLight.intensity;
        cachedFireAudio = GetComponent<AudioSource>();
    }

    void Update()
    {
        FirstPersonPlayerController p = FirstPersonPlayerController.Instance;
        if (p == null) return;

        float d = Vector3.Distance(p.transform.position, transform.position);
        if (fireLight != null)
        {
            bool enableLight = allowPointLight && d <= 65f;
            if (fireLight.enabled != enableLight) fireLight.enabled = enableLight;
            if (enableLight)
            {
                fireLight.intensity = baseIntensity + (Mathf.PerlinNoise(Time.time * 6.5f, flickerSeed) - 0.5f) * 1.0f;
            }
        }
        if (cachedFireAudio != null)
        {
            bool shouldPlay = d <= 18f;
            if (shouldPlay && !cachedFireAudio.isPlaying) cachedFireAudio.UnPause();
            else if (!shouldPlay && cachedFireAudio.isPlaying) cachedFireAudio.Pause();
        }

        if (d <= 3.0f && !p.isOnShipDeck && !p.isIntroCutsceneActive && !HermitIntroCinematic.isCinematicPlaying &&
            !IslandDemoMenuManager.IsMenuOpen && !IslandWorldMap.IsMapOpen && !HermitBarterShop.IsShopOpen &&
            !IslandMysteryAndFinale.IsReadingNote && !IslandCargoStorage.IsAnyStorageOpen && !IslandBackpackUI.IsBackpackOpen)
        {
            IslandInteractionFocus.RegisterCandidate(
                "standing_torch_" + GetEntityId(),
                Loc.T(
                    "🔥 [E] Qo'riqlash Mash'alasini yig'ib olish",
                    "🔥 [E] Pick Up Guard Torch",
                    "🔥 [E] Забрать сторожевой факел"
                ),
                transform.position + Vector3.up * 0.7f,
                3.0f,
                0.5f,
                false,
                d,
                0.4f,
                () =>
                {
                    if (IslandStandingTorchSystem.Instance != null)
                    {
                        IslandStandingTorchSystem.Instance.torchInventoryCount++;
                        p.ApplyActiveHotbarSlot();
                    }
                    p.ShowNotification(Loc.T(
                        "<color=#FFD700>🔥 Mash'ala yig'ib olindi!</color>",
                        "<color=#FFD700>🔥 Guard torch picked up!</color>",
                        "<color=#FFD700>🔥 Сторожевой факел подобран!</color>"
                    ), 2.2f);
                    Destroy(gameObject);
                });
        }
    }
}

public class WallMountedTorch : MonoBehaviour
{
    public Vector3 wallNormal = Vector3.forward;
    public Light fireLight;
    public Transform fireFxTransform;
    public bool allowPointLight = true;
    private float flickerSeed;

    void OnEnable()
    {
        if (!IslandStandingTorchSystem.AllPlacedWallTorches.Contains(this))
        {
            IslandStandingTorchSystem.AllPlacedWallTorches.Add(this);
        }
    }

    void OnDisable()
    {
        IslandStandingTorchSystem.AllPlacedWallTorches.Remove(this);
    }

    void OnDestroy()
    {
        IslandStandingTorchSystem.AllPlacedWallTorches.Remove(this);
    }

    void Start()
    {
        flickerSeed = Random.Range(0f, 100f);
    }

    void Update()
    {
        FirstPersonPlayerController p = FirstPersonPlayerController.Instance;
        if (p == null) return;

        float d = Vector3.Distance(p.transform.position, transform.position);
        bool isEveningOrNight = DayNightAtmosphereController.Instance == null ||
                                DayNightAtmosphereController.Instance.IsNight ||
                                DayNightAtmosphereController.Instance.timeOfDay >= 17.6f ||
                                DayNightAtmosphereController.Instance.timeOfDay <= 6.4f;

        if (fireLight != null)
        {
            float maxRange = isEveningOrNight ? 65f : 16f;
            bool enableLight = allowPointLight && d <= maxRange;
            if (fireLight.enabled != enableLight) fireLight.enabled = enableLight;
            if (enableLight)
            {
                float targetBase = isEveningOrNight ? 4.4f : 0.7f;
                float amp = isEveningOrNight ? 0.9f : 0.25f;
                fireLight.intensity = targetBase + (Mathf.PerlinNoise(Time.time * 7.2f, flickerSeed) - 0.5f) * amp;
                fireLight.range = isEveningOrNight ? 18.0f : 8.0f;
            }
        }

        if (fireFxTransform != null)
        {
            float targetScale = isEveningOrNight ? 0.58f : 0.28f;
            fireFxTransform.localScale = Vector3.Lerp(fireFxTransform.localScale, Vector3.one * targetScale, Time.deltaTime * 3.0f);
        }

        if (d <= 2.8f && !p.isOnShipDeck && !p.isIntroCutsceneActive && !HermitIntroCinematic.isCinematicPlaying &&
            !IslandDemoMenuManager.IsMenuOpen && !IslandWorldMap.IsMapOpen && !HermitBarterShop.IsShopOpen &&
            !IslandMysteryAndFinale.IsReadingNote && !IslandCargoStorage.IsAnyStorageOpen && !IslandBackpackUI.IsBackpackOpen)
        {
            IslandInteractionFocus.RegisterCandidate(
                "wall_torch_" + GetEntityId(),
                Loc.T(
                    "🏮 [E] Kichik Devor Mash'alasini olish",
                    "🏮 [E] Take Small Wall Torch",
                    "🏮 [E] Забрать настенный факел"
                ),
                transform.position,
                2.8f,
                0.55f,
                false,
                d,
                0.35f,
                () =>
                {
                    if (IslandStandingTorchSystem.Instance != null)
                    {
                        IslandStandingTorchSystem.Instance.wallTorchInventoryCount++;
                        p.ApplyActiveHotbarSlot();
                    }
                    p.ShowNotification(Loc.T(
                        "<color=#FFD700>🏮 Kichik devor mash'alasi olindi!</color>",
                        "<color=#FFD700>🏮 Small wall torch picked up!</color>",
                        "<color=#FFD700>🏮 Настенный факел подобран!</color>"
                    ), 2.2f);
                    Destroy(gameObject);
                });
        }
    }
}
