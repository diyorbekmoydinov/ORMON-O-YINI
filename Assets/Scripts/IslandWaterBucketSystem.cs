using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Haqiqiy Ichki Bo'shliqli 3D Yog'och Suv Chelagi (Hollow Tapered Oak Bucket) va Suv Quyish Tizimi:
/// - Oqsoqol uyi oldida haqiqiy dumaloq, temir halqali va dastakli yog'och chelak turadi -> [E] bilan olinadi!
/// - Chelakning ichi ochiq bo'lib, to'ldirilganda tiniq moviy suv sathi ko'rinib turadi!
/// - [U] bilan chelakni qo'lda ushlash/yashirish.
/// - Daryo yoki dengiz sohilida [E] bosib to'ldirasiz (3/3).
/// - Kesilgan daraxt to'nkasi yonida [E] bossangiz chelak egiladi va og'zidan HAQIQIY MOVIY SUV OQIMI va tomchilar to'nkaga quyiladi,
///   daraxt esa sekin-asta (0% -> 100%) haqiqiy katta daraxt bo'lib qayta o'sib chiqadi!
/// </summary>
public class IslandWaterBucketSystem : MonoBehaviour
{
    public static IslandWaterBucketSystem Instance { get; private set; }

    public bool hasBucket = false;
    public bool isHoldingBucket = false;
    public bool IsPouringAnim => isPouringAnim;
    public int waterCharges = 0;
    public int maxWaterCharges = 3;
    public int bucketCapacityLevel = 1;
    private int worldBucketSavedWater = 3;

    private FirstPersonPlayerController player;
    private GameObject worldPickupBucket;
    private GameObject beachPickupBucket;
    private GameObject heldBucketRoot;
    private Transform heldBucketVisual;
    private GameObject heldWaterSurface;
    private GameObject pourStreamArc;
    private AudioSource waterAudio;
    private AudioClip splashClip;
    private bool worldBucketSpawned = false;
    private bool beachBucketSpawned = false;
    private bool isPouringAnim = false;

    private static Material cachedOakMat;
    private static Material cachedIronMat;
    private static Material cachedWaterMat;
    private static Material cachedDropMat;
    private static Mesh cachedHollowBucketMesh;
    private static Mesh cachedHandleArcMesh;
    private static Mesh cachedWaterStreamMesh;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandWaterBucketSystem");
        obj.AddComponent<IslandWaterBucketSystem>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        ApplyCapacityLevelStats();

        waterAudio = gameObject.AddComponent<AudioSource>();
        waterAudio.spatialBlend = 0f;
        waterAudio.playOnAwake = false;
        splashClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Water_1.ogg")
                  ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Water_1.wav");
    }

    void Update()
    {
        if (player == null)
        {
            player = FirstPersonPlayerController.Instance;
            if (player == null) player = FindAnyObjectByType<FirstPersonPlayerController>();
            return;
        }

        if (!worldBucketSpawned && IslandHermitCamp.Instance != null)
        {
            worldBucketSpawned = true;
            SpawnWorldBucketAtHermitHouse();
        }

        if (!beachBucketSpawned)
        {
            beachBucketSpawned = true;
            SpawnBeachBucket();
        }

        if (player.isOnShipDeck || player.isIntroCutsceneActive || HermitIntroCinematic.isCinematicPlaying ||
            IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen || HermitBarterShop.IsShopOpen ||
            IslandBaseBuildingSystem.IsBuildMode || IslandBackpackUI.IsBackpackOpen)
        {
            return;
        }

        // 1. Oqsoqol uyi yoki Sohil qumidagi chelakni [E] bilan olish:
        if (!hasBucket)
        {
            if (worldPickupBucket != null)
            {
                float d = Vector3.Distance(player.transform.position, worldPickupBucket.transform.position);
                if (d <= 3.8f)
                {
                    IslandInteractionFocus.RegisterCandidate(
                        "bucket_pickup_world",
                        Loc.T(
                            "🪣 [E] Yog'och Suv Chelagini Olish",
                            "🪣 [E] Pick Up Wooden Water Bucket",
                            "🪣 [E] Взять деревянное ведро воды"
                        ),
                        worldPickupBucket.transform.position + Vector3.up * 0.25f,
                        3.8f,
                        0.45f,
                        false,
                        d,
                        0.8f,
                        () =>
                        {
                            if (worldPickupBucket == null) return;
                            if (!player.CanFitInBackpack(1))
                            {
                                player.ShowBackpackFullWarning(1);
                                return;
                            }
                            hasBucket = true;
                            waterCharges = worldBucketSavedWater;
                            Destroy(worldPickupBucket);
                            worldPickupBucket = null;
                            SetHoldingBucket(false);
                            player.ApplyActiveHotbarSlot();
                            PlaySplash(1.1f);
                            int usedSlots = player.GetUsedBackpackSlots();
                            int capSlots = player.GetBackpackCapacity();
                            int freeSlots = Mathf.Max(0, capSlots - usedSlots);
                            player.ShowNotification(Loc.T(
                                $"<color=#55DDFF>🪣 <b>YOG'OCH SUV CHELAGI SUMKAGA SOLINDI ({waterCharges}/{maxWaterCharges} Suv)!</b>\n🎒 Sumka: {usedSlots}/{capSlots} katak (Bo'sh: {freeSlots}) | Qo'lga olish: Hotbar yoki [Tab / B]</color>",
                                $"<color=#55DDFF>🪣 <b>WATER BUCKET STORED IN BACKPACK ({waterCharges}/{maxWaterCharges} Water)!</b>\n🎒 Backpack: {usedSlots}/{capSlots} cells ({freeSlots} free) | Equip via Hotbar or [Tab / B]</color>",
                                $"<color=#55DDFF>🪣 <b>ВЕДРО УБРАНО В РЮКЗАК ({waterCharges}/{maxWaterCharges} Воды)!</b>\n🎒 Рюкзак: {usedSlots}/{capSlots} яч. (Своб. {freeSlots}) | Взять в руки: хотбар или [Tab / B]</color>"
                            ), 4.5f);
                        });
                }
            }

            if (beachPickupBucket != null)
            {
                float d = Vector3.Distance(player.transform.position, beachPickupBucket.transform.position);
                if (d <= 3.8f)
                {
                    IslandInteractionFocus.RegisterCandidate(
                        "bucket_pickup_beach",
                        Loc.T(
                            "🪣 [E] Sohil Yog'och Suv Chelagini Olish",
                            "🪣 [E] Pick Up Beach Water Bucket",
                            "🪣 [E] Взять ведро воды на берегу"
                        ),
                        beachPickupBucket.transform.position + Vector3.up * 0.25f,
                        3.8f,
                        0.45f,
                        false,
                        d,
                        0.8f,
                        () =>
                        {
                            if (beachPickupBucket == null) return;
                            if (!player.CanFitInBackpack(1))
                            {
                                player.ShowBackpackFullWarning(1);
                                return;
                            }
                            hasBucket = true;
                            waterCharges = maxWaterCharges;
                            Destroy(beachPickupBucket);
                            beachPickupBucket = null;
                            SetHoldingBucket(false);
                            player.ApplyActiveHotbarSlot();
                            PlaySplash(1.1f);
                            int usedSlots = player.GetUsedBackpackSlots();
                            int capSlots = player.GetBackpackCapacity();
                            int freeSlots = Mathf.Max(0, capSlots - usedSlots);
                            player.ShowNotification(Loc.T(
                                $"<color=#55DDFF>🪣 <b>SOHIL SUV CHELAGI SUMKAGA SOLINDI ({waterCharges}/{maxWaterCharges} Suv)!</b>\n🎒 Sumka: {usedSlots}/{capSlots} katak (Bo'sh: {freeSlots}) | Qo'lga olish: Hotbar yoki [Tab / B]</color>",
                                $"<color=#55DDFF>🪣 <b>BEACH WATER BUCKET STORED IN BACKPACK ({waterCharges}/{maxWaterCharges} Water)!</b>\n🎒 Backpack: {usedSlots}/{capSlots} cells ({freeSlots} free) | Equip via Hotbar or [Tab / B]</color>",
                                $"<color=#55DDFF>🪣 <b>ВЕДРО С БЕРЕГА УБРАНО В РЮКЗАК ({waterCharges}/{maxWaterCharges} Воды)!</b>\n🎒 Рюкзак: {usedSlots}/{capSlots} яч. (Своб. {freeSlots}) | Взять в руки: хотбар или [Tab / B]</color>"
                            ), 4.5f);
                        });
                }
            }

            if (IsNearWaterSource(player.transform.position))
            {
                player.SetInteractionPrompt(Loc.T(
                    "💡 Suv yig'ish uchun Yog'och Chelak kerak (Oqsoqol uyi yoki kema sohilidan oling)",
                    "💡 Need a Wooden Bucket to collect water (Grab one by Elder's cabin or shipwreck shore)",
                    "💡 Чтобы набрать воду, нужно Деревянное ведро (Возьмите у хижины или на берегу)"
                ), 0.2f);
            }
            return;
        }

        // 2. [U] — Chelakni qo'lga olish / sumkaga qaytarish (Hotbar bilan sinxron):
        if (Input.GetKeyDown(KeyCode.U) && !isPouringAnim && !IslandDreamArenaSystem.IsDreamActive)
        {
            if (isHoldingBucket)
            {
                player.SelectHotbarItemType(FirstPersonPlayerController.HotbarItemType.EmptyHand);
            }
            else
            {
                player.SelectHotbarItemType(FirstPersonPlayerController.HotbarItemType.Bucket);
            }
        }

        // 2.5. [G] — Qo'ldagi chelakni oldinga otib / tashlab yuborish (agar to'siq/bino qarshisida bo'lmasa):
        if (isHoldingBucket && !isPouringAnim && Input.GetKeyDown(KeyCode.G) && !IslandDreamArenaSystem.IsDreamActive)
        {
            if (IslandBaseBuildingSystem.Instance != null && IslandBaseBuildingSystem.Instance.AimedDemolishPiece != null)
            {
                // Bino/to'siqni qaytarib olish uchun chelak tashlanmaydi!
            }
            else
            {
                ThrowBucketForward();
                return;
            }
        }

        // 3. Daryo yoki dengiz sohilida chelakni to'ldirish [E]:
        if (waterCharges < maxWaterCharges && IsNearWaterSource(player.transform.position))
        {
            Vector3 waterFocusPos = player.transform.position + Vector3.up * 0.4f + player.transform.forward * 1.4f;
            int usedBag = player.GetUsedBackpackSlots();
            int capBag = player.GetBackpackCapacity();
            int freeBag = Mathf.Max(0, capBag - usedBag);
            IslandInteractionFocus.RegisterCandidate(
                "bucket_fill_water",
                Loc.T(
                    $"💧 [E] Chelakni suvga to'ldirish ({waterCharges}/{maxWaterCharges} -> {maxWaterCharges}/{maxWaterCharges})  |  🎒 Sumka: {usedBag}/{capBag} ({freeBag} bo'sh katak)",
                    $"💧 [E] Fill Water Bucket ({waterCharges}/{maxWaterCharges} -> {maxWaterCharges}/{maxWaterCharges})  |  🎒 Bag: {usedBag}/{capBag} ({freeBag} free cells)",
                    $"💧 [E] Набрать воду в ведро ({waterCharges}/{maxWaterCharges} -> {maxWaterCharges}/{maxWaterCharges})  |  🎒 Рюкзак: {usedBag}/{capBag} ({freeBag} своб. яч.)"
                ),
                waterFocusPos,
                3.2f,
                -1f,
                false,
                1.8f,
                -1.2f,
                () =>
                {
                    waterCharges = maxWaterCharges;
                    UpdateHeldWaterVisual();
                    player.ApplyActiveHotbarSlot();
                    PlaySplash(0.95f);
                    player.ShowNotification(Loc.T(
                        $"<color=#55DDFF>💧 Chelak toza suvga to'ldi! ({waterCharges}/{maxWaterCharges})</color>",
                        $"<color=#55DDFF>💧 Bucket filled with fresh water! ({waterCharges}/{maxWaterCharges})</color>",
                        $"<color=#55DDFF>💧 Ведро наполнено чистой водой! ({waterCharges}/{maxWaterCharges})</color>"
                    ), 3.2f);
                });
        }

        // 4. Kesilgan daraxt to'nkasi yonida suv quyish [E]:
        WaterableTreeStump nearestStump = FindNearestWaterableStump(player.transform.position, 4.2f);
        if (nearestStump != null)
        {
            float stumpDist = Vector3.Distance(player.transform.position, nearestStump.transform.position);
            Vector3 stumpPos = nearestStump.transform.position + Vector3.up * 0.35f;
            if (waterCharges > 0)
            {
                WaterableTreeStump capturedStump = nearestStump;
                string prompt = capturedStump.isGrowing
                    ? Loc.T(
                        $"🌱 [E] O'sayotgan daraxtga yana suv quyish (Suv: {waterCharges}/{maxWaterCharges})",
                        $"🌱 [E] Water growing tree again (Water: {waterCharges}/{maxWaterCharges})",
                        $"🌱 [E] Полить растущее дерево ещё раз (Вода: {waterCharges}/{maxWaterCharges})"
                    )
                    : Loc.T(
                        $"🪣 [E] To'nkaga suv quyish (Daraxt o'stirish — Suv: {waterCharges}/{maxWaterCharges})",
                        $"🪣 [E] Water Stump to grow tree (Water: {waterCharges}/{maxWaterCharges})",
                        $"🪣 [E] Полить пень, чтобы выросло дерево (Вода: {waterCharges}/{maxWaterCharges})"
                    );
                IslandInteractionFocus.RegisterCandidate(
                    "water_stump_" + capturedStump.GetEntityId(),
                    prompt,
                    stumpPos,
                    4.2f,
                    0.25f,
                    false,
                    stumpDist,
                    1.2f,
                    () =>
                    {
                        if (!isPouringAnim && waterCharges > 0 && capturedStump != null)
                        {
                            waterCharges--;
                            SetHoldingBucket(true);
                            StartCoroutine(PourWaterRoutine(capturedStump));
                        }
                    });
            }
            else
            {
                IslandInteractionFocus.RegisterCandidate(
                    "water_stump_empty_" + nearestStump.GetEntityId(),
                    Loc.T(
                        "🪣 Chelak bo'sh! Suv qirg'og'iga borib [E] bilan suv oling.",
                        "🪣 Bucket is empty! Go to the water's edge and press [E] to fill it.",
                        "🪣 Ведро пустое! Подойдите к берегу воды и нажмите [E]."
                    ),
                    stumpPos,
                    4.2f,
                    0.25f,
                    false,
                    stumpDist,
                    -1.5f,
                    null);
            }
        }
    }

    private void SpawnWorldBucketAtHermitHouse()
    {
        EnsureBucketAssets();
        Transform campTr = IslandHermitCamp.Instance.transform;
        Vector3 pos = campTr.TransformPoint(new Vector3(1.6f, 0f, -2.1f));
        Terrain t = Terrain.activeTerrain;
        if (t != null) pos.y = t.SampleHeight(pos) + t.transform.position.y + 0.02f;

        worldPickupBucket = BuildRealisticOakBucket("Haqiqiy_Yogoch_Suv_Chelagi", out GameObject worldWater);
        worldPickupBucket.transform.position = pos;
        worldPickupBucket.transform.rotation = Quaternion.Euler(0f, 35f, 0f);
        worldPickupBucket.transform.localScale = Vector3.one * 1.15f;
        worldBucketSavedWater = maxWaterCharges;
        if (worldWater != null) worldWater.SetActive(true);
    }

    private void SpawnBeachBucket()
    {
        EnsureBucketAssets();
        Vector3 beachPos = new Vector3(791.0f, 3.6f, 1076.0f);
        Terrain t = Terrain.activeTerrain;
        if (t != null) beachPos.y = t.SampleHeight(beachPos) + t.transform.position.y + 0.05f;

        beachPickupBucket = BuildRealisticOakBucket("Sohil_Yogoch_Chelagi", out GameObject worldWater);
        beachPickupBucket.transform.position = beachPos;
        beachPickupBucket.transform.rotation = Quaternion.Euler(0f, 65f, 0f);
        beachPickupBucket.transform.localScale = Vector3.one * 1.15f;
        if (worldWater != null) worldWater.SetActive(true);
    }

    public void ThrowBucketForward()
    {
        if (player == null) return;
        EnsureBucketAssets();

        worldBucketSavedWater = waterCharges;
        hasBucket = false;
        SetHoldingBucket(false);
        player.ApplyActiveHotbarSlot();

        Transform cam = player.cameraTransform != null ? player.cameraTransform : player.transform;
        Vector3 startPos = cam.position + cam.forward * 0.9f + Vector3.down * 0.25f;
        Vector3 throwDir = cam.forward;
        throwDir.y = Mathf.Clamp(throwDir.y + 0.22f, -0.2f, 0.65f);
        throwDir.Normalize();

        if (worldPickupBucket != null) Destroy(worldPickupBucket);
        worldPickupBucket = BuildRealisticOakBucket("Tashlangan_Yogoch_Chelak", out GameObject dropWater);
        worldPickupBucket.transform.position = startPos;
        worldPickupBucket.transform.rotation = Quaternion.Euler(0f, player.transform.eulerAngles.y, 0f);
        worldPickupBucket.transform.localScale = Vector3.one * 1.15f;
        if (dropWater != null) dropWater.SetActive(worldBucketSavedWater > 0);

        StartCoroutine(AnimateBucketToss(worldPickupBucket, throwDir * 7.2f));
        PlaySplash(1.25f);
        player.ShowNotification(Loc.T(
            "<color=#FFD700>🪣 Chelakni otib yubordingiz! Yana kerak bo'lsa yoniga borib [E] bilan oling.</color>",
            "<color=#FFD700>🪣 You dropped the bucket! Walk up and press [E] to pick it up again.</color>",
            "<color=#FFD700>🪣 Вы бросили ведро! Подойдите и нажмите [E], чтобы подобрать снова.</color>"
        ), 3.0f);
    }

    private IEnumerator AnimateBucketToss(GameObject bucketObj, Vector3 vel)
    {
        if (bucketObj == null) yield break;
        Terrain t = Terrain.activeTerrain;
        float elapsed = 0f;
        while (bucketObj != null && elapsed < 2.2f)
        {
            float dt = Time.deltaTime;
            elapsed += dt;
            vel.y -= 14.5f * dt;
            Vector3 nextP = bucketObj.transform.position + vel * dt;
            float gy = (t != null) ? (t.SampleHeight(nextP) + t.transform.position.y + 0.02f) : 0.05f;
            if (nextP.y <= gy)
            {
                nextP.y = gy;
                bucketObj.transform.position = nextP;
                bucketObj.transform.rotation = Quaternion.Euler(0f, bucketObj.transform.eulerAngles.y, 0f);
                yield break;
            }
            bucketObj.transform.position = nextP;
            bucketObj.transform.Rotate(220f * dt, 60f * dt, 0f);
            yield return null;
        }
    }

    public void SetHoldingBucket(bool hold)
    {
        isHoldingBucket = hold;
        if (hold)
        {
            EnsureHeldBucket();
            if (heldBucketRoot != null) heldBucketRoot.SetActive(true);
            UpdateHeldWaterVisual();
        }
        else
        {
            if (heldBucketRoot != null) heldBucketRoot.SetActive(false);
        }
    }

    private void EnsureHeldBucket()
    {
        if (heldBucketRoot != null || player == null) return;
        Transform cam = player.cameraTransform != null ? player.cameraTransform : Camera.main.transform;
        if (cam == null) return;

        EnsureBucketAssets();

        heldBucketRoot = new GameObject("Held_Real_Water_Bucket");
        heldBucketRoot.transform.SetParent(cam, false);
        // O'ng qo'l burchagida tabiiy ushlash (ekranni to'smaydi):
        heldBucketRoot.transform.localPosition = new Vector3(0.32f, -0.30f, 0.62f);
        heldBucketRoot.transform.localRotation = Quaternion.Euler(10f, -18f, 4f);

        GameObject bucketObj = BuildRealisticOakBucket("Oak_Bucket_Visual", out heldWaterSurface);
        bucketObj.transform.SetParent(heldBucketRoot.transform, false);
        bucketObj.transform.localPosition = Vector3.zero;
        bucketObj.transform.localScale = Vector3.one * 0.72f;
        heldBucketVisual = bucketObj.transform;

        // Egilganda chelak og'zidan oqib tushadigan HAQIQIY 3D MOVIY SUV OQIMI (Water Stream Arc):
        pourStreamArc = new GameObject("Pouring_Water_Stream");
        pourStreamArc.transform.SetParent(bucketObj.transform, false);
        pourStreamArc.transform.localPosition = new Vector3(0f, 0.30f, 0.16f);
        MeshFilter smf = pourStreamArc.AddComponent<MeshFilter>();
        MeshRenderer smr = pourStreamArc.AddComponent<MeshRenderer>();
        smf.sharedMesh = cachedWaterStreamMesh;
        smr.sharedMaterial = cachedWaterMat;
        smr.shadowCastingMode = ShadowCastingMode.Off;
        smr.receiveShadows = false;
        pourStreamArc.SetActive(false);

        foreach (var col in heldBucketRoot.GetComponentsInChildren<Collider>(true)) Destroy(col);
        foreach (var r in heldBucketRoot.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
    }

    private static void EnsureBucketAssets()
    {
        Shader urpLit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");
        Shader urpTrans = IslandAssetRegistry.FindTransparentShader();
        Shader urpUnlit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Unlit", "Unlit/Color", "Universal Render Pipeline/Lit", "Sprites/Default");

        if (cachedOakMat == null && urpLit != null)
        {
            cachedOakMat = new Material(urpLit);
            cachedOakMat.color = new Color(0.76f, 0.54f, 0.34f);
            cachedOakMat.SetFloat("_Smoothness", 0.22f);
            Texture2D woodTex = IslandAssetRegistry.Load<Texture2D>("Assets/Medieval_house_lite/Textures/wood1/wood1_BaseColor.png");
            if (woodTex == null) woodTex = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1.png");
            if (woodTex != null) { cachedOakMat.SetTexture("_BaseMap", woodTex); cachedOakMat.mainTexture = woodTex; }
        }

        if (cachedIronMat == null && urpLit != null)
        {
            cachedIronMat = new Material(urpLit);
            cachedIronMat.color = new Color(0.16f, 0.18f, 0.21f);
            cachedIronMat.SetFloat("_Metallic", 0.85f);
            cachedIronMat.SetFloat("_Smoothness", 0.55f);
        }

        if (cachedWaterMat == null && urpTrans != null)
        {
            cachedWaterMat = new Material(urpTrans);
            cachedWaterMat.color = new Color(0.18f, 0.76f, 1.0f, 0.88f);
            if (cachedWaterMat.HasProperty("_BaseColor")) cachedWaterMat.SetColor("_BaseColor", cachedWaterMat.color);
            if (cachedWaterMat.HasProperty("_UseVertexColor")) cachedWaterMat.SetFloat("_UseVertexColor", 0f);
            if (cachedWaterMat.HasProperty("_SrcBlend")) cachedWaterMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (cachedWaterMat.HasProperty("_DstBlend")) cachedWaterMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (cachedWaterMat.HasProperty("_ZWrite")) cachedWaterMat.SetInt("_ZWrite", 0);
            cachedWaterMat.renderQueue = 3050;
        }

        if (cachedDropMat == null && urpUnlit != null)
        {
            cachedDropMat = new Material(urpUnlit);
            cachedDropMat.color = new Color(0.42f, 0.88f, 1.0f, 0.95f);
        }

        if (cachedHollowBucketMesh == null)
        {
            cachedHollowBucketMesh = BuildHollowTaperedBucketMesh(24, 0.125f, 0.165f, 0.31f, 0.016f);
        }
        if (cachedHandleArcMesh == null)
        {
            cachedHandleArcMesh = BuildBucketHandleArcMesh(16, 0.172f, 0.008f);
        }
        if (cachedWaterStreamMesh == null)
        {
            cachedWaterStreamMesh = BuildPourStreamMesh(14, 10);
        }
    }

    private GameObject BuildRealisticOakBucket(string name, out GameObject waterDisc)
    {
        GameObject root = new GameObject(name);

        // 1. Ichi bo'sh, tepaga kengayuvchi haqiqiy yog'och chelak tanasi (Hollow Tapered Oak Bucket):
        GameObject body = new GameObject("Oak_Bucket_Body");
        body.transform.SetParent(root.transform, false);
        MeshFilter mf = body.AddComponent<MeshFilter>();
        MeshRenderer mr = body.AddComponent<MeshRenderer>();
        mf.sharedMesh = cachedHollowBucketMesh;
        mr.sharedMaterial = cachedOakMat;

        // 2. 2 ta qora temir halqa (Iron Hoops):
        AddHoopRing(root.transform, "Iron_Hoop_Low", 0.075f, 0.138f, 0.022f);
        AddHoopRing(root.transform, "Iron_Hoop_High", 0.245f, 0.162f, 0.024f);

        // 3. Egri temir dastak (Curved Iron Bail Handle):
        GameObject handle = new GameObject("Iron_Bail_Handle");
        handle.transform.SetParent(root.transform, false);
        handle.transform.localPosition = new Vector3(0f, 0.295f, 0f);
        MeshFilter hmf = handle.AddComponent<MeshFilter>();
        MeshRenderer hmr = handle.AddComponent<MeshRenderer>();
        hmf.sharedMesh = cachedHandleArcMesh;
        hmr.sharedMaterial = cachedIronMat;

        // 4. Ichidagi tiniq moviy suv sathi (Water Surface Disc inside hollow bucket!):
        waterDisc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        waterDisc.name = "Bucket_Water_Surface";
        waterDisc.transform.SetParent(root.transform, false);
        waterDisc.transform.localPosition = new Vector3(0f, 0.255f, 0f);
        waterDisc.transform.localScale = new Vector3(0.285f, 0.008f, 0.285f);
        Destroy(waterDisc.GetComponent<Collider>());
        Renderer wr = waterDisc.GetComponent<Renderer>();
        wr.sharedMaterial = cachedWaterMat;
        wr.shadowCastingMode = ShadowCastingMode.Off;

        return root;
    }

    private void AddHoopRing(Transform parent, string ringName, float y, float radius, float bandHeight)
    {
        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = ringName;
        ring.transform.SetParent(parent, false);
        ring.transform.localPosition = new Vector3(0f, y, 0f);
        ring.transform.localScale = new Vector3(radius * 2f, bandHeight * 0.5f, radius * 2f);
        Destroy(ring.GetComponent<Collider>());
        ring.GetComponent<Renderer>().sharedMaterial = cachedIronMat;
    }

    /// <summary>
    /// Haqiqiy ichi kovak yog'och chelak meshi (tashqi devor + chetki qirra + ichki devor + taglik):
    /// </summary>
    private static Mesh BuildHollowTaperedBucketMesh(int seg, float rBot, float rTop, float h, float wall)
    {
        // Profil nuqtalari: tashqi past -> tashqi tepa -> ichki tepa -> ichki past -> ichki markaz -> tashqi markaz
        Vector2[] prof = new Vector2[]
        {
            new Vector2(0.001f, 0f),
            new Vector2(rBot, 0f),
            new Vector2(rTop, h),
            new Vector2(rTop - wall, h),
            new Vector2(rBot - wall, 0.025f),
            new Vector2(0.001f, 0.025f)
        };

        int pCount = prof.Length;
        Vector3[] verts = new Vector3[(seg + 1) * pCount];
        Vector2[] uvs = new Vector2[verts.Length];

        for (int p = 0; p < pCount; p++)
        {
            for (int i = 0; i <= seg; i++)
            {
                float u = i / (float)seg;
                float ang = u * Mathf.PI * 2f;
                int idx = p * (seg + 1) + i;
                verts[idx] = new Vector3(Mathf.Cos(ang) * prof[p].x, prof[p].y, Mathf.Sin(ang) * prof[p].x);
                uvs[idx] = new Vector2(u * 2.5f, prof[p].y * 3.0f);
            }
        }

        List<int> tris = new List<int>();
        for (int p = 0; p < pCount - 1; p++)
        {
            for (int i = 0; i < seg; i++)
            {
                int a = p * (seg + 1) + i;
                int b = a + 1;
                int c = (p + 1) * (seg + 1) + i;
                int d = c + 1;
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
        }

        Mesh m = new Mesh();
        m.name = "Hollow_Oak_Bucket";
        m.vertices = verts;
        m.uv = uvs;
        m.triangles = tris.ToArray();
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private static Mesh BuildBucketHandleArcMesh(int segArc, float arcRadius, float tubeR)
    {
        int segTube = 6;
        Vector3[] verts = new Vector3[(segArc + 1) * (segTube + 1)];
        int[] tris = new int[segArc * segTube * 6];
        int ti = 0;

        for (int i = 0; i <= segArc; i++)
        {
            float t = i / (float)segArc;
            float phi = t * Mathf.PI; // 0 -> PI (chap chetdan tepaga va o'ng chetga)
            Vector3 center = new Vector3(Mathf.Cos(phi) * arcRadius, Mathf.Sin(phi) * arcRadius * 0.92f, 0f);
            Vector3 radial = new Vector3(Mathf.Cos(phi), Mathf.Sin(phi), 0f).normalized;

            for (int j = 0; j <= segTube; j++)
            {
                float theta = (j / (float)segTube) * Mathf.PI * 2f;
                Vector3 off = radial * (Mathf.Cos(theta) * tubeR) + Vector3.forward * (Mathf.Sin(theta) * tubeR);
                verts[i * (segTube + 1) + j] = center + off;
            }
        }

        for (int i = 0; i < segArc; i++)
        {
            for (int j = 0; j < segTube; j++)
            {
                int a = i * (segTube + 1) + j;
                int b = a + 1;
                int c = (i + 1) * (segTube + 1) + j;
                int d = c + 1;
                tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
            }
        }

        Mesh m = new Mesh();
        m.name = "Bucket_Iron_Handle";
        m.vertices = verts;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    /// <summary>
    /// Chelak og'zidan pastga egilib oqib tushadigan 3D suv oqimi yoyi (Pouring Water Arc Mesh):
    /// </summary>
    private static Mesh BuildPourStreamMesh(int segLen, int segRad)
    {
        Vector3[] verts = new Vector3[(segLen + 1) * (segRad + 1)];
        int[] tris = new int[segLen * segRad * 6];
        int ti = 0;

        for (int i = 0; i <= segLen; i++)
        {
            float t = i / (float)segLen;
            // Egri parabola bo'ylab chelak og'zidan oldinga-pastga oqish:
            Vector3 c = new Vector3(0f, -t * t * 0.95f - t * 0.15f, t * 0.65f);
            Vector3 tan = new Vector3(0f, -2f * t * 0.95f - 0.15f, 0.65f).normalized;
            Vector3 right = Vector3.right;
            Vector3 up = Vector3.Cross(tan, right).normalized;
            float r = Mathf.Lerp(0.042f, 0.018f, t);

            for (int j = 0; j <= segRad; j++)
            {
                float ang = (j / (float)segRad) * Mathf.PI * 2f;
                verts[i * (segRad + 1) + j] = c + (right * Mathf.Cos(ang) + up * Mathf.Sin(ang)) * r;
            }
        }

        for (int i = 0; i < segLen; i++)
        {
            for (int j = 0; j < segRad; j++)
            {
                int a = i * (segRad + 1) + j;
                int b = a + 1;
                int c = (i + 1) * (segRad + 1) + j;
                int d = c + 1;
                tris[ti++] = a; tris[ti++] = b; tris[ti++] = c;
                tris[ti++] = b; tris[ti++] = d; tris[ti++] = c;
            }
        }

        Mesh m = new Mesh();
        m.name = "Water_Pour_Arc";
        m.vertices = verts;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    public void UpdateHeldWaterVisual()
    {
        if (heldWaterSurface == null) return;
        bool hasW = waterCharges > 0;
        heldWaterSurface.SetActive(hasW);
        if (hasW)
        {
            float fillRatio = waterCharges / (float)maxWaterCharges;
            float y = Mathf.Lerp(0.11f, 0.26f, fillRatio);
            float d = Mathf.Lerp(0.245f, 0.285f, fillRatio);
            heldWaterSurface.transform.localPosition = new Vector3(0f, y, 0f);
            heldWaterSurface.transform.localScale = new Vector3(d, 0.008f, d);
        }
    }

    private IEnumerator PourWaterRoutine(WaterableTreeStump stump)
    {
        isPouringAnim = true;
        PlaySplash(1.05f);

        Vector3 basePos = new Vector3(0.32f, -0.30f, 0.62f);
        Vector3 pourPos = new Vector3(0.12f, -0.16f, 0.72f);
        Quaternion baseRot = Quaternion.Euler(10f, -18f, 4f);
        Quaternion pourRot = Quaternion.Euler(76f, -10f, 12f);

        // 1. Chelakni oldinga olib egish (0.25s):
        float el = 0f;
        while (el < 0.25f)
        {
            el += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, el / 0.25f);
            if (heldBucketRoot != null)
            {
                heldBucketRoot.transform.localPosition = Vector3.Lerp(basePos, pourPos, k);
                heldBucketRoot.transform.localRotation = Quaternion.Slerp(baseRot, pourRot, k);
            }
            yield return null;
        }

        // 2. HAQIQIY SUV OQIMI VA TOMCHILARNI CHIQARISH (0.85s davomida uzluksiz quyiladi!):
        if (pourStreamArc != null) pourStreamArc.SetActive(true);
        float pourDur = 0.85f;
        float pel = 0f;
        float dropTimer = 0f;
        while (pel < pourDur)
        {
            pel += Time.deltaTime;
            dropTimer -= Time.deltaTime;

            // Oqimning jonli tebranishi:
            if (pourStreamArc != null)
            {
                float w = 0.88f + Mathf.Sin(Time.time * 28f) * 0.16f;
                pourStreamArc.transform.localScale = new Vector3(w, 1f, w);
            }

            // Har 0.05s da chelak og'zidan to'nkaga ko'k suv tomchilari sachrab tushadi:
            if (dropTimer <= 0f)
            {
                dropTimer = 0.05f;
                Vector3 spoutPos = pourStreamArc != null
                    ? pourStreamArc.transform.position
                    : (stump != null ? stump.transform.position + Vector3.up * 1.1f : player.transform.position + player.transform.forward * 1.2f);
                Vector3 targetPt = stump != null ? (stump.transform.position + Vector3.up * 0.55f) : (spoutPos + Vector3.down * 1.0f);
                SpawnAnimatedWaterDroplet(spoutPos, targetPt);
            }
            yield return null;
        }

        if (pourStreamArc != null) pourStreamArc.SetActive(false);
        UpdateHeldWaterVisual();

        if (stump != null)
        {
            stump.WaterStump(player);
        }

        // 3. Chelakni joyiga qaytarish (0.25s):
        el = 0f;
        while (el < 0.25f)
        {
            el += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, el / 0.25f);
            if (heldBucketRoot != null)
            {
                heldBucketRoot.transform.localPosition = Vector3.Lerp(pourPos, basePos, k);
                heldBucketRoot.transform.localRotation = Quaternion.Slerp(pourRot, baseRot, k);
            }
            yield return null;
        }
        if (heldBucketRoot != null)
        {
            heldBucketRoot.transform.localPosition = basePos;
            heldBucketRoot.transform.localRotation = baseRot;
        }

        isPouringAnim = false;
        if (player != null) player.ApplyActiveHotbarSlot();
    }

    private void SpawnAnimatedWaterDroplet(Vector3 startPos, Vector3 targetPos)
    {
        GameObject drop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        drop.name = "Water_Drop";
        drop.transform.position = startPos + Random.insideUnitSphere * 0.05f;
        float s = Random.Range(0.032f, 0.062f);
        drop.transform.localScale = new Vector3(s, s * 1.45f, s);
        Destroy(drop.GetComponent<Collider>());
        Renderer r = drop.GetComponent<Renderer>();
        r.sharedMaterial = cachedDropMat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;

        WaterFallingDroplet comp = drop.AddComponent<WaterFallingDroplet>();
        Vector3 toT = (targetPos - startPos);
        comp.velocity = new Vector3(toT.x * 1.6f + Random.Range(-0.4f, 0.4f), Random.Range(-1.2f, -0.3f), toT.z * 1.6f + Random.Range(-0.4f, 0.4f));
    }

    private void PlaySplash(float pitch)
    {
        if (waterAudio != null && splashClip != null)
        {
            waterAudio.pitch = pitch;
            waterAudio.PlayOneShot(splashClip, 0.85f * IslandDemoMenuManager.SfxVolume);
        }
    }

    public int GetCapacityForLevel(int level)
    {
        if (level <= 1) return 3;
        if (level == 2) return 6;
        return 8;
    }

    public int GetNextCapacityUpgradeCost()
    {
        if (bucketCapacityLevel <= 1) return 12;
        if (bucketCapacityLevel == 2) return 22;
        return 0;
    }

    public void ApplyCapacityLevelStats()
    {
        bucketCapacityLevel = Mathf.Clamp(bucketCapacityLevel, 1, 3);
        maxWaterCharges = GetCapacityForLevel(bucketCapacityLevel);
        waterCharges = Mathf.Clamp(waterCharges, 0, maxWaterCharges);
        worldBucketSavedWater = Mathf.Clamp(worldBucketSavedWater, 0, maxWaterCharges);
        UpdateHeldWaterVisual();
    }

    public void RestoreBucketState(bool savedHasBucket, int savedLevel, int savedWater)
    {
        hasBucket = savedHasBucket;
        bucketCapacityLevel = Mathf.Clamp(savedLevel <= 0 ? 1 : savedLevel, 1, 3);
        maxWaterCharges = GetCapacityForLevel(bucketCapacityLevel);
        waterCharges = Mathf.Clamp(savedWater, 0, maxWaterCharges);
        worldBucketSavedWater = maxWaterCharges;

        if (hasBucket)
        {
            if (worldPickupBucket != null)
            {
                Destroy(worldPickupBucket);
                worldPickupBucket = null;
            }
            if (beachPickupBucket != null)
            {
                Destroy(beachPickupBucket);
                beachPickupBucket = null;
            }
            worldBucketSpawned = true;
            beachBucketSpawned = true;
        }
        SetHoldingBucket(false);
        UpdateHeldWaterVisual();
    }

    public void ResetBucketForNewGame()
    {
        hasBucket = false;
        isHoldingBucket = false;
        bucketCapacityLevel = 1;
        maxWaterCharges = GetCapacityForLevel(1);
        waterCharges = 0;
        worldBucketSavedWater = maxWaterCharges;
        SetHoldingBucket(false);
        UpdateHeldWaterVisual();

        if (worldPickupBucket == null && IslandHermitCamp.Instance != null)
        {
            worldBucketSpawned = true;
            SpawnWorldBucketAtHermitHouse();
        }
        if (beachPickupBucket == null)
        {
            beachBucketSpawned = true;
            SpawnBeachBucket();
        }
    }

    public void UpgradeBucketCapacity()
    {
        if (bucketCapacityLevel >= 3) return;
        bucketCapacityLevel = Mathf.Clamp(bucketCapacityLevel + 1, 1, 3);
        ApplyCapacityLevelStats();
        waterCharges = maxWaterCharges;
        worldBucketSavedWater = maxWaterCharges;
        UpdateHeldWaterVisual();
        PlaySplash(1.1f);
        if (player != null)
        {
            player.ShowNotification(Loc.T(
                $"<color=#55DDFF>🪣 <b>CHELAK KUCHAYTIRILDI (Lv.{bucketCapacityLevel})!</b> Endi bir to'ldirishda <b>{maxWaterCharges} ta daraxtga</b> suv quyishingiz mumkin!</color>",
                $"<color=#55DDFF>🪣 <b>BUCKET UPGRADED (Lv.{bucketCapacityLevel})!</b> You can now water <b>{maxWaterCharges} trees</b> per fill!</color>",
                $"<color=#55DDFF>🪣 <b>ВЕДРО УЛУЧШЕНО (Ур.{bucketCapacityLevel})!</b> Теперь можно полить <b>{maxWaterCharges} деревьев</b> за один раз!</color>"
            ), 4.5f);
        }
    }

    public static bool IsAtWaterShoreline(Vector3 pos)
    {
        FirstPersonPlayerController p = FirstPersonPlayerController.Instance;
        if (p != null && (p.isOnShipDeck || p.isIntroCutsceneActive)) return false;
        if (IslandHotAirBalloon.IsPlayerFlying) return false;

        if (IslandRiverSystem.Instance != null && IslandRiverSystem.Instance.IsNearRiver(pos, 3.5f))
        {
            return true;
        }

        float groundY = ShipwreckIntroManager.SampleIslandElevation(pos.x, pos.z);
        // Faqat suv qirg'og'ida (baland quruq qumda emas, chuqur dengizda ham emas):
        if (groundY < -0.85f || groundY > 0.90f) return false;
        if (groundY <= 0.22f) return true;

        // Qirg'oq chizig'idan 3.5 metr radiusda haqiqiy suv bormi?
        for (int rIdx = 0; rIdx < 2; rIdx++)
        {
            float rad = (rIdx == 0) ? 1.8f : 3.5f;
            for (int i = 0; i < 8; i++)
            {
                float ang = i * (Mathf.PI * 0.25f);
                float elev = ShipwreckIntroManager.SampleIslandElevation(pos.x + Mathf.Cos(ang) * rad, pos.z + Mathf.Sin(ang) * rad);
                if (elev <= 0.08f) return true;
            }
        }
        return false;
    }

    private bool IsNearWaterSource(Vector3 pos)
    {
        return IsAtWaterShoreline(pos);
    }

    private WaterableTreeStump FindNearestWaterableStump(Vector3 pos, float maxDist)
    {
        WaterableTreeStump best = null;
        float bestSq = maxDist * maxDist;
        var list = WaterableTreeStump.AllStumps;
        for (int i = 0; i < list.Count; i++)
        {
            WaterableTreeStump st = list[i];
            if (st == null || st.isFullyGrown) continue;
            float dSq = (st.transform.position - pos).sqrMagnitude;
            if (dSq < bestSq)
            {
                bestSq = dSq;
                best = st;
            }
        }
        return best;
    }
}

public class WaterFallingDroplet : MonoBehaviour
{
    public Vector3 velocity;
    private float life = 0.65f;

    void Update()
    {
        float dt = Time.deltaTime;
        life -= dt;
        if (life <= 0f)
        {
            Destroy(gameObject);
            return;
        }
        velocity.y -= 9.8f * dt;
        transform.position += velocity * dt;
    }
}

/// <summary>
/// Kesilgan daraxt to'nkasi: suv quyilganda sekin-asta haqiqiy katta daraxt bo'lib qayta o'sib chiqadi!
/// </summary>
public class WaterableTreeStump : MonoBehaviour
{
    public static readonly List<WaterableTreeStump> AllStumps = new List<WaterableTreeStump>();
    private const int MAX_UNWATERED_STUMPS = 120;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStumpList()
    {
        AllStumps.Clear();
    }

    public string originalTreeName = "Orol Daraxti";
    public string sourcePrefabPath = "";
    public Vector3 originalTreeScale = Vector3.one;

    public bool isGrowing = false;
    public bool isFullyGrown = false;
    public float growthProgress = 0f;
    public float growthDuration = 24f; // 24 soniyada ko'z o'ngingizda sekin-asta haqiqiy katta daraxt bo'lib o'sadi!
    private float speedMultiplier = 1.0f;

    private GameObject growingTreeVisual;
    private Vector3 targetFinalScale;

    // Loyihamizdagi HAQIQIY daraxt prefab manzillari (IslandAssetRegistry da mavjud!):
    private static readonly string[] FallbackTreePrefabs = new string[]
    {
        "Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Oak_Tree.prefab",
        "Assets/ZNS3D/PLANE_TREE/PREFABS/Plane_Tree.prefab",
        "Assets/ForestVision/Optimized/Opt_ForestTree_1.prefab",
        "Assets/ForestVision/Optimized/Opt_Pine Tree.prefab"
    };

    void Awake()
    {
        if (!AllStumps.Contains(this)) AllStumps.Add(this);
        if (AllStumps.Count > MAX_UNWATERED_STUMPS)
        {
            Vector3 pPos = (FirstPersonPlayerController.Instance != null) ? FirstPersonPlayerController.Instance.transform.position : transform.position;
            WaterableTreeStump evict = null;
            for (int i = 0; i < AllStumps.Count; i++)
            {
                WaterableTreeStump st = AllStumps[i];
                if (st == null || st == this || st.isGrowing || st.isFullyGrown) continue;
                if ((st.transform.position - pPos).sqrMagnitude > 60f * 60f)
                {
                    evict = st;
                    break;
                }
                if (evict == null) evict = st;
            }
            if (evict != null) Destroy(evict.gameObject);
        }
    }

    void Start()
    {
        if (!isGrowing) enabled = false;
    }

    void OnDestroy()
    {
        AllStumps.Remove(this);
    }

    public void WaterStump(FirstPersonPlayerController player)
    {
        if (isFullyGrown) return;
        enabled = true;

        if (!isGrowing)
        {
            isGrowing = true;
            growthProgress = 0.04f;
            speedMultiplier = 1.0f;
            SpawnGrowingTreePreview();
            if (player != null)
            {
                player.ShowNotification(Loc.T(
                    "<color=#7CFC00>🌱 <b>SUV QUYILDI!</b> To'nkadan yosh nihol unib chiqdi — u sekin-asta haqiqiy daraxt bo'lib o'sadi!</color>",
                    "<color=#7CFC00>🌱 <b>WATERED!</b> A young sapling sprouted from the stump — it will slowly grow into a full tree!</color>",
                    "<color=#7CFC00>🌱 <b>ПОЛИТО!</b> Из пня показался росток — скоро вырастет настоящее дерево!</color>"
                ), 4.5f);
            }
        }
        else
        {
            speedMultiplier = Mathf.Min(3.0f, speedMultiplier + 1.0f);
            growthProgress = Mathf.Min(0.98f, growthProgress + 0.14f);
            if (player != null)
            {
                int pct = Mathf.RoundToInt(growthProgress * 100f);
                player.ShowNotification(Loc.T(
                    $"<color=#7CFC00>💧 <b>YANA SUV QUYILDI!</b> Daraxt yanada tezroq o'smoqda! ({pct}%)</color>",
                    $"<color=#7CFC00>💧 <b>WATERED AGAIN!</b> The tree is growing faster! ({pct}%)</color>",
                    $"<color=#7CFC00>💧 <b>ПОЛИТО СНОВА!</b> Дерево растёт ещё быстрее! ({pct}%)</color>"
                ), 3.2f);
            }
        }
    }

    private void SpawnGrowingTreePreview()
    {
        string path = !string.IsNullOrEmpty(sourcePrefabPath)
            ? sourcePrefabPath
            : FallbackTreePrefabs[Random.Range(0, FallbackTreePrefabs.Length)];

        GameObject prefab = IslandAssetRegistry.Load<GameObject>(path);
        if (prefab == null)
        {
            for (int i = 0; i < FallbackTreePrefabs.Length; i++)
            {
                prefab = IslandAssetRegistry.Load<GameObject>(FallbackTreePrefabs[i]);
                if (prefab != null) { path = FallbackTreePrefabs[i]; break; }
            }
        }
        if (prefab == null) return;
        sourcePrefabPath = path;

        targetFinalScale = (originalTreeScale.sqrMagnitude > 0.1f) ? originalTreeScale : Vector3.one;

        Vector3 basePos = transform.position;
        Terrain t = Terrain.activeTerrain;
        if (t != null) basePos.y = t.SampleHeight(basePos) + t.transform.position.y;

        growingTreeVisual = Instantiate(prefab, basePos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        growingTreeVisual.name = $"{originalTreeName}_Osayotgan";
        growingTreeVisual.SetActive(true);
        growingTreeVisual.transform.localScale = targetFinalScale * 0.16f;

        foreach (var c in growingTreeVisual.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (var r in growingTreeVisual.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            var mats = r.sharedMaterials;
            for (int m = 0; m < mats.Length; m++)
            {
                if (mats[m] != null) mats[m].enableInstancing = true;
            }
        }
    }

    void Update()
    {
        if (!isGrowing || isFullyGrown) return;

        growthProgress += (Time.deltaTime / growthDuration) * speedMultiplier;
        float smooth = Mathf.SmoothStep(0.16f, 1.0f, Mathf.Clamp01(growthProgress));

        if (growingTreeVisual != null)
        {
            growingTreeVisual.transform.localScale = targetFinalScale * smooth;
        }

        if (growthProgress >= 1.0f)
        {
            FinishGrowingIntoRealTree();
        }
    }

    private void FinishGrowingIntoRealTree()
    {
        if (growingTreeVisual == null)
        {
            SpawnGrowingTreePreview();
            if (growingTreeVisual == null) return; // Agar daraxt yaratilmagan bo'lsa to'nkani aslo o'chirmaymiz!
        }

        isFullyGrown = true;
        growingTreeVisual.name = originalTreeName;
        growingTreeVisual.SetActive(true);
        growingTreeVisual.transform.localScale = targetFinalScale;

        GameObject container = GameObject.Find("Orol_Ormoni_Daraxtlar");
        if (container != null) growingTreeVisual.transform.SetParent(container.transform, true);

        foreach (var c in growingTreeVisual.GetComponentsInChildren<Collider>(true)) c.enabled = true;

        ChoppableTree ct = growingTreeVisual.GetComponent<ChoppableTree>();
        if (ct == null) ct = growingTreeVisual.AddComponent<ChoppableTree>();
        ct.treeName = originalTreeName;
        ct.sourcePrefabPath = sourcePrefabPath;
        ct.maxHealth = 6;
        ct.currentHealth = 6;
        ct.dropLogCount = 3;

        Collider col = growingTreeVisual.GetComponent<Collider>();
        if (col == null)
        {
            CapsuleCollider cc = growingTreeVisual.AddComponent<CapsuleCollider>();
            cc.radius = 0.55f;
            cc.height = 8.0f;
            cc.center = new Vector3(0f, 4.0f, 0f);
        }

        if (FirstPersonPlayerController.Instance != null &&
            Vector3.Distance(FirstPersonPlayerController.Instance.transform.position, transform.position) <= 45f)
        {
            FirstPersonPlayerController.Instance.ShowNotification(Loc.T(
                "<color=#7CFC00>🌳 <b>DARAXT TO'LIQ O'SIB YETILDI!</b> Endi u haqiqiy katta daraxt bo'ldi!</color>",
                "<color=#7CFC00>🌳 <b>TREE FULLY GROWN!</b> It is now a full-grown island tree!</color>",
                "<color=#7CFC00>🌳 <b>ДЕРЕВО ВЫРОСЛО!</b> Теперь это настоящее большое дерево!</color>"
            ), 4.0f);
        }

        IslandPerformanceOptimizer.Instance?.MarkTreesDirty();
        Destroy(gameObject);
    }
}
