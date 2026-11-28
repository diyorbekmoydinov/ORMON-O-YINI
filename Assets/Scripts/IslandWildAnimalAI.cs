using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Orolning yovvoyi hayvonlari (Kiyik va Yovvoyi To'ng'iz) uchun realistik tabiat AI tizimi:
/// - O'rmon va yaylovlarda poda/guruh bo'lib osoyishta o'tlaydi, atrofga qaraydi va sayr qiladi.
/// - O'yinchi yaqinlashganda avval hushyor tortadi (Alert), so'ng poda bilan birga haqiqiy hayvondek qochadi (Flee)!
/// - Kiyik oyoqlari va bo'yni haqiqiy animatsiya (yoki suyaklar orqali tabiiy yugurish) bilan harakatlanadi.
/// - Ovlanganda o'zining haqiqiy ovozi bilan yiqiladi va o'ldirilgandan keyin yoniga borib [E] bilan go'shtini olish mumkin.
/// </summary>
public class IslandWildAnimalAI : MonoBehaviour
{
    public enum AnimalSpecies { Deer, WildBoar }
    public enum AnimalState { Idle, Graze, Wander, Alert, Flee, Dead }

    public static readonly List<IslandWildAnimalAI> AllActiveAnimals = new List<IslandWildAnimalAI>();

    [Header("Tur va Holat")]
    public AnimalSpecies species = AnimalSpecies.Deer;
    public AnimalState currentState = AnimalState.Wander;
    public int herdId = 0;
    public Vector3 herdHomeCenter;
    public float herdRoamRadius = 42f;

    [Header("Hayvon Xususiyatlari")]
    public int maxHealth = 70;
    public int currentHealth = 70;
    public float walkSpeed = 2.1f;
    public float fleeSpeed = 10.5f;
    public float alertDistance = 28f;
    public float fleeDistance = 21f;
    public float safeEscapeDistance = 68f;

    public Vector3 CurrentVelocity { get; private set; }
    public bool IsFleeing => currentState == AnimalState.Flee;
    public bool IsAlive => currentState != AnimalState.Dead;

    private Animator animator;
    private Transform visualRoot;
    private Terrain cachedTerrain;
    private FirstPersonPlayerController player;
    private AudioSource audioSource;

    private AudioClip callClip;
    private AudioClip hurtClip;
    private AudioClip deathClip;
    private AudioClip pickupClip;
    private AudioClip impactHitClip;

    // Kiyik skelet suyaklari (agar Avatar hali tayyor bo'lmagan bo'lsa ham oyoqlar 100% harakatlanishi uchun):
    private Transform legFLBone, legFRBone, legBLBone, legBRBone, neckBone, spineBone;
    private Quaternion legFLBase, legFRBase, legBLBase, legBRBase, neckBase, spineBase;
    private bool bonesCached = false;

    private Vector3 moveTarget;
    private float stateTimer = 2f;
    private float fleeTimer = 0f;
    private float alertTimer = 0f;
    private float turnSmoothSpeed = 6.5f;
    private float currentMoveSpeed = 0f;
    private float zigzagPhase = 0f;
    private float ambientCallTimer = 12f;
    private float deadTimer = 0f;
    private float lastDamagedTime = -99f;
    private float grazeSeed = 0f;
    private float stridePhase = 0f;
    private string currentAnimState = "";
    private bool hasBuiltInAnimatorStates = false;
    private bool avatarReady = false;
    private bool isHarvested = false;
    private Vector3 baseVisualLocalPos = Vector3.zero;
    private Quaternion baseVisualLocalRot = Quaternion.identity;
    private Quaternion deathStartRot = Quaternion.identity;
    private Vector3 deathStartPos = Vector3.zero;
    private float deathSideSign = 1f;
    private Camera cachedMainCam;
    private GUIStyle hpLabelStyle;
    private Material[] fallbackProceduralMats;
    private readonly List<ThrownSpearProjectile> impaledSpears = new List<ThrownSpearProjectile>(4);
    private bool giantMeatSpawned = false;

    public void RegisterImpaledSpear(ThrownSpearProjectile spear)
    {
        if (spear != null && !impaledSpears.Contains(spear))
        {
            impaledSpears.Add(spear);
        }
    }

    void OnEnable()
    {
        if (!AllActiveAnimals.Contains(this)) AllActiveAnimals.Add(this);
    }

    void OnDisable()
    {
        AllActiveAnimals.Remove(this);
    }

    void OnDestroy()
    {
        AllActiveAnimals.Remove(this);
        if (fallbackProceduralMats != null)
        {
            for (int i = 0; i < fallbackProceduralMats.Length; i++)
            {
                if (fallbackProceduralMats[i] != null) Destroy(fallbackProceduralMats[i]);
            }
        }
    }

    void Start()
    {
        cachedTerrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        player = FirstPersonPlayerController.Instance;
        grazeSeed = Random.Range(0f, 100f);
        zigzagPhase = Random.Range(0f, Mathf.PI * 2f);
        ambientCallTimer = Random.Range(10f, 26f);

        if (species == AnimalSpecies.Deer)
        {
            maxHealth = 95;
            currentHealth = 95;
            walkSpeed = Random.Range(2.1f, 2.6f);
            fleeSpeed = Random.Range(10.2f, 12.0f);
            alertDistance = 31f;
            fleeDistance = 23f;
            safeEscapeDistance = 72f;
        }
        else
        {
            maxHealth = 125;
            currentHealth = 125;
            walkSpeed = Random.Range(1.85f, 2.35f);
            fleeSpeed = Random.Range(8.6f, 10.0f);
            alertDistance = 25f;
            fleeDistance = 18.5f;
            safeEscapeDistance = 60f;
        }

        if (herdHomeCenter == Vector3.zero)
        {
            herdHomeCenter = transform.position;
        }

        visualRoot = transform.childCount > 0 ? transform.GetChild(0) : transform;
        baseVisualLocalPos = visualRoot.localPosition;
        baseVisualLocalRot = visualRoot.localRotation;

        SetupAudio();
        SetupAnimatorAndMaterials();
        CacheDeerSkeletonBones();
        SnapToTerrain(instantTilt: true);

        float r = Random.value;
        if (r < 0.42f) EnterWanderState();
        else if (r < 0.78f) EnterGrazeState();
        else EnterIdleState();
    }

    private void SetupAudio()
    {
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.spatialBlend = 1.0f;
        audioSource.minDistance = 18.0f;
        audioSource.maxDistance = 90.0f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        audioSource.dopplerLevel = 0f;
        audioSource.playOnAwake = false;

        if (species == AnimalSpecies.WildBoar)
        {
            callClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_BoarGrunt.ogg");
            hurtClip = callClip;
            deathClip = callClip;
        }
        else
        {
            callClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_DeerCall.ogg");
            hurtClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_DeerHurt.ogg") ?? callClip;
            deathClip = hurtClip ?? callClip;
        }
        pickupClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Pickup.ogg");
        impactHitClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HitSound.wav");
    }

    private void PlayAnimalSound(AudioClip clip, float volume, float minPitch = 0.90f, float maxPitch = 1.10f, float spatialBlend = 1.0f)
    {
        if (audioSource == null || clip == null) return;
        audioSource.spatialBlend = spatialBlend;
        audioSource.pitch = Random.Range(minPitch, maxPitch);
        audioSource.PlayOneShot(clip, Mathf.Clamp01(volume * IslandDemoMenuManager.SfxVolume));
    }

    private void SetupAnimatorAndMaterials()
    {
        animator = GetComponentInChildren<Animator>();
        if (animator == null)
        {
            animator = gameObject.AddComponent<Animator>();
        }
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

        if (species == AnimalSpecies.WildBoar)
        {
            if (animator.runtimeAnimatorController == null)
            {
                RuntimeAnimatorController boarCtrl = IslandAssetRegistry.Load<RuntimeAnimatorController>(
                    "Assets/Wild Boar/Animals/Wild_Boar/Animations/Wild_Boar.controller");
                if (boarCtrl != null) animator.runtimeAnimatorController = boarCtrl;
            }
            hasBuiltInAnimatorStates = animator.runtimeAnimatorController != null &&
                                       animator.HasState(0, Animator.StringToHash("Idle"));
            avatarReady = hasBuiltInAnimatorStates && animator.avatar != null && animator.avatar.isValid;
        }
        else
        {
            if (animator.avatar == null || !animator.avatar.isValid)
            {
                Avatar deerAv = IslandAssetRegistry.LoadAvatar("Assets/Models/Deer/deer.fbx");
                if (deerAv != null) animator.avatar = deerAv;
            }
            if (animator.runtimeAnimatorController == null)
            {
                RuntimeAnimatorController deerCtrl = IslandAssetRegistry.Load<RuntimeAnimatorController>(
                    "Assets/Models/Deer/Deer.controller");
                if (deerCtrl != null) animator.runtimeAnimatorController = deerCtrl;
            }
            hasBuiltInAnimatorStates = animator.runtimeAnimatorController != null &&
                                       animator.HasState(0, Animator.StringToHash("Idle"));
            avatarReady = hasBuiltInAnimatorStates && animator.avatar != null && animator.avatar.isValid;

            EnsureDeerURPMaterial();
        }
    }

    private void CacheDeerSkeletonBones()
    {
        if (species != AnimalSpecies.Deer) return;
        legFLBone = FindDeepChildExact(transform, "Bip001 L UpperArm") ?? FindDeepChildContains(transform, "L UpperArm");
        legFRBone = FindDeepChildExact(transform, "Bip001 R UpperArm") ?? FindDeepChildContains(transform, "R UpperArm");
        legBLBone = FindDeepChildExact(transform, "Bip001 L Thigh") ?? FindDeepChildContains(transform, "L Thigh");
        legBRBone = FindDeepChildExact(transform, "Bip001 R Thigh") ?? FindDeepChildContains(transform, "R Thigh");
        neckBone = FindDeepChildExact(transform, "Bip001 Neck") ?? FindDeepChildContains(transform, "Neck");
        spineBone = FindDeepChildExact(transform, "Bip001 Spine") ?? FindDeepChildContains(transform, "Spine");

        if (legFLBone != null) legFLBase = legFLBone.localRotation;
        if (legFRBone != null) legFRBase = legFRBone.localRotation;
        if (legBLBone != null) legBLBase = legBLBone.localRotation;
        if (legBRBone != null) legBRBase = legBRBone.localRotation;
        if (neckBone != null) neckBase = neckBone.localRotation;
        if (spineBone != null) spineBase = spineBone.localRotation;

        bonesCached = (legFLBone != null || legFRBone != null || legBLBone != null || legBRBone != null);
    }

    private Transform FindDeepChildExact(Transform parent, string name)
    {
        if (parent == null) return null;
        if (string.Equals(parent.name, name, System.StringComparison.OrdinalIgnoreCase)) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform res = FindDeepChildExact(parent.GetChild(i), name);
            if (res != null) return res;
        }
        return null;
    }

    private Transform FindDeepChildContains(Transform parent, string part)
    {
        if (parent == null) return null;
        if (parent.name.IndexOf(part, System.StringComparison.OrdinalIgnoreCase) >= 0) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform res = FindDeepChildContains(parent.GetChild(i), part);
            if (res != null) return res;
        }
        return null;
    }

    private void EnsureDeerURPMaterial()
    {
        Material deerMat = IslandAssetRegistry.Load<Material>("Assets/Models/Deer/Deer_URP.mat");
        Texture2D deerTex = IslandAssetRegistry.Load<Texture2D>("Assets/Models/Deer/deer.png");
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        Renderer[] rends = GetComponentsInChildren<Renderer>(true);
        List<Material> created = null;
        for (int i = 0; i < rends.Length; i++)
        {
            Renderer r = rends[i];
            if (r == null) continue;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            r.receiveShadows = true;

            if (deerMat != null)
            {
                Material[] shared = r.sharedMaterials;
                bool replace = (shared == null || shared.Length == 0);
                if (!replace)
                {
                    for (int m = 0; m < shared.Length; m++)
                    {
                        if (shared[m] == null || shared[m].shader == null ||
                            shared[m].shader.name.Contains("InternalError") ||
                            shared[m].shader.name == "Standard" ||
                            shared[m].mainTexture == null)
                        {
                            replace = true;
                            break;
                        }
                    }
                }
                if (replace)
                {
                    Material[] assigned = new Material[Mathf.Max(1, shared != null ? shared.Length : 1)];
                    for (int k = 0; k < assigned.Length; k++) assigned[k] = deerMat;
                    r.sharedMaterials = assigned;
                }
            }
            else if (urpLit != null)
            {
                Material runtimeMat = new Material(urpLit);
                runtimeMat.color = new Color(0.85f, 0.72f, 0.56f);
                runtimeMat.SetFloat("_Smoothness", 0.14f);
                runtimeMat.enableInstancing = true;
                if (deerTex != null)
                {
                    runtimeMat.SetTexture("_BaseMap", deerTex);
                    runtimeMat.mainTexture = deerTex;
                }
                r.sharedMaterial = runtimeMat;
                if (created == null) created = new List<Material>();
                created.Add(runtimeMat);
            }
        }
        if (created != null) fallbackProceduralMats = created.ToArray();
    }

    void Update()
    {
        if (IslandDemoMenuManager.IsMenuOpen) return;

        if (player == null) player = FirstPersonPlayerController.Instance;
        if (cachedTerrain == null) cachedTerrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();

        if (currentState == AnimalState.Dead)
        {
            HandleDeadCarcass();
            return;
        }

        float dt = Time.deltaTime;
        bool playerActiveOnIsland = (player != null && !player.isOnShipDeck && !player.isIntroCutsceneActive);
        float distToPlayer = playerActiveOnIsland ? Vector3.Distance(transform.position, player.transform.position) : 999f;

        // O'yinchi yaqinida tabiiy kamdan-kam hayvon ovozi:
        if (playerActiveOnIsland && distToPlayer <= 36f)
        {
            ambientCallTimer -= dt;
            if (ambientCallTimer <= 0f)
            {
                ambientCallTimer = Random.Range(14f, 28f);
                PlayAnimalSound(callClip, species == AnimalSpecies.WildBoar ? 0.55f : 0.45f, 0.92f, 1.08f);
            }
        }

        bool playerSprinting = playerActiveOnIsland && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
        float effectiveAlert = playerSprinting ? alertDistance + 9f : alertDistance;
        float effectiveFlee = playerSprinting ? fleeDistance + 7f : fleeDistance;

        if (playerActiveOnIsland)
        {
            if (distToPlayer <= effectiveFlee)
            {
                if (currentState != AnimalState.Flee)
                {
                    StartFleeFrom(player.transform.position, broadcastToHerd: true);
                }
                else
                {
                    fleeTimer = Mathf.Max(fleeTimer, 4.5f);
                }
            }
            else if (distToPlayer <= effectiveAlert && currentState != AnimalState.Flee && currentState != AnimalState.Alert)
            {
                EnterAlertState();
            }
        }

        switch (currentState)
        {
            case AnimalState.Idle:
                HandleIdle(dt);
                break;
            case AnimalState.Graze:
                HandleGraze(dt);
                break;
            case AnimalState.Wander:
                HandleWander(dt);
                break;
            case AnimalState.Alert:
                HandleAlert(dt, distToPlayer, effectiveAlert);
                break;
            case AnimalState.Flee:
                HandleFlee(dt, distToPlayer);
                break;
        }

        UpdateProceduralMotionFallback(dt);
        SnapToTerrain(instantTilt: false);
    }

    void LateUpdate()
    {
        // Agar FBX Generic Avatar hali tayyor bo'lmasa ham kiyik oyoqlari LateUpdate'da silliq harakatlansin:
        if (species != AnimalSpecies.Deer || avatarReady || !bonesCached) return;
        if (currentState == AnimalState.Dead) return;

        float speedRatio = (currentState == AnimalState.Flee) ? 1.0f : (currentState == AnimalState.Wander ? 0.48f : 0f);
        if (speedRatio > 0.01f)
        {
            float freq = (currentState == AnimalState.Flee) ? 14f : 7.5f;
            stridePhase += Time.deltaTime * freq;
            float amp = (currentState == AnimalState.Flee) ? 40f : 22f;

            float fSwing = Mathf.Sin(stridePhase) * amp;
            float bSwing = Mathf.Sin(stridePhase + Mathf.PI * 0.85f) * amp;
            float fOpp = Mathf.Sin(stridePhase + (currentState == AnimalState.Flee ? 0.35f : Mathf.PI)) * amp;
            float bOpp = Mathf.Sin(stridePhase + (currentState == AnimalState.Flee ? Mathf.PI + 0.35f : 0f)) * amp;

            if (legFLBone != null) legFLBone.localRotation = legFLBase * Quaternion.Euler(0f, 0f, fSwing);
            if (legFRBone != null) legFRBone.localRotation = legFRBase * Quaternion.Euler(0f, 0f, fOpp);
            if (legBLBone != null) legBLBone.localRotation = legBLBase * Quaternion.Euler(0f, 0f, bOpp);
            if (legBRBone != null) legBRBone.localRotation = legBRBase * Quaternion.Euler(0f, 0f, bSwing);
            if (neckBone != null)
            {
                float headBob = Mathf.Sin(stridePhase * 2f) * (currentState == AnimalState.Flee ? 8f : 4f);
                neckBone.localRotation = neckBase * Quaternion.Euler(0f, 0f, headBob);
            }
        }
        else if (currentState == AnimalState.Graze && neckBone != null)
        {
            float nod = 32f + Mathf.Sin(Time.time * 2.5f + grazeSeed) * 8f;
            neckBone.localRotation = neckBase * Quaternion.Euler(0f, 0f, nod);
        }
        else if (neckBone != null)
        {
            float look = Mathf.Sin(Time.time * 1.1f + grazeSeed) * 10f;
            neckBone.localRotation = neckBase * Quaternion.Euler(0f, look, 0f);
        }
    }

    private void HandleDeadCarcass()
    {
        CurrentVelocity = Vector3.zero;
        deadTimer += Time.deltaTime;

        // 0.42 soniyada yerga ag'anab tushadi va darhol bitta ULKAN turiga mos go'sht bo'lagiga aylanadi:
        float fallT = Mathf.Clamp01(deadTimer / 0.42f);
        float ease = fallT * fallT * (3f - 2f * fallT);
        transform.rotation = Quaternion.Slerp(
            deathStartRot,
            deathStartRot * Quaternion.Euler(0f, 0f, 88f * deathSideSign),
            ease);

        float groundY = cachedTerrain != null
            ? cachedTerrain.SampleHeight(deathStartPos) + cachedTerrain.transform.position.y
            : deathStartPos.y;
        float restOffset = (species == AnimalSpecies.Deer) ? 0.24f : 0.20f;
        transform.position = new Vector3(
            deathStartPos.x,
            Mathf.Lerp(deathStartPos.y, groundY + restOffset, ease),
            deathStartPos.z);

        if (!giantMeatSpawned && deadTimer >= 0.42f)
        {
            giantMeatSpawned = true;
            isHarvested = true;
            Vector3 meatPos = new Vector3(deathStartPos.x, groundY + 0.03f, deathStartPos.z);
            Quaternion meatRot = Quaternion.Euler(0f, deathStartRot.eulerAngles.y, 0f);
            DroppedGiantAnimalMeat meat = DroppedGiantAnimalMeat.SpawnGiantMeat(species, meatPos, meatRot, pickupClip);

            // Hayvonga sanchilgan nayzalar bo'lsa, ulkan go'sht ustida sanchilgan holda qoladi:
            for (int i = 0; i < impaledSpears.Count; i++)
            {
                if (impaledSpears[i] != null && meat != null)
                {
                    impaledSpears[i].TransferImpaledAnchorToMeat(meat.transform);
                    meat.RegisterAttachedSpear(impaledSpears[i]);
                }
            }
            impaledSpears.Clear();

            // O'lim ovozi kesilib qolmasligi uchun 3D modellarni yashirib, 1.5s dan keyin tozalash:
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r != null) r.enabled = false;
            }
            Destroy(gameObject, 1.6f);
        }
    }

    private void EnterIdleState()
    {
        currentState = AnimalState.Idle;
        stateTimer = Random.Range(2.4f, 5.5f);
        currentMoveSpeed = 0f;
        CurrentVelocity = Vector3.zero;
        if (animator != null) animator.speed = 1.0f;
        PlayBestAnim("Idle");
    }

    private void EnterGrazeState()
    {
        currentState = AnimalState.Graze;
        stateTimer = Random.Range(4.0f, 8.5f);
        currentMoveSpeed = 0f;
        CurrentVelocity = Vector3.zero;
        if (animator != null) animator.speed = 1.0f;
        PlayBestAnim(species == AnimalSpecies.WildBoar ? "Idle" : "Graze", "Idle");
    }

    private void EnterWanderState()
    {
        currentState = AnimalState.Wander;
        stateTimer = Random.Range(4.5f, 9.5f);
        moveTarget = PickSafeWanderPoint();
        if (animator != null) animator.speed = 1.15f;
        PlayBestAnim(species == AnimalSpecies.WildBoar ? "Walking" : "Walk", "Run");
    }

    private void EnterAlertState()
    {
        currentState = AnimalState.Alert;
        alertTimer = Random.Range(0.75f, 1.35f);
        currentMoveSpeed = 0f;
        CurrentVelocity = Vector3.zero;
        if (animator != null) animator.speed = 1.0f;
        PlayBestAnim("Idle");
        if (Random.value < 0.65f) PlayAnimalSound(callClip, 0.60f, 0.95f, 1.12f);
    }

    public void StartFleeFrom(Vector3 threatPos, bool broadcastToHerd)
    {
        if (!IsAlive) return;
        bool wasFleeing = currentState == AnimalState.Flee;
        currentState = AnimalState.Flee;
        fleeTimer = Random.Range(5.0f, 7.5f);
        if (animator != null) animator.speed = 1.45f;
        PlayBestAnim("Run", species == AnimalSpecies.WildBoar ? "Walking" : "Walk");

        if (!wasFleeing && Random.value < 0.70f)
        {
            PlayAnimalSound(callClip, 0.65f, 1.02f, 1.16f);
        }

        if (broadcastToHerd)
        {
            for (int i = 0; i < AllActiveAnimals.Count; i++)
            {
                IslandWildAnimalAI other = AllActiveAnimals[i];
                if (other == null || other == this || !other.IsAlive || other.IsFleeing) continue;
                if ((other.transform.position - transform.position).sqrMagnitude <= 26f * 26f)
                {
                    other.StartFleeFrom(threatPos, broadcastToHerd: false);
                }
            }
        }
    }

    private void HandleIdle(float dt)
    {
        stateTimer -= dt;
        float lookTurn = Mathf.Sin(Time.time * 0.8f + grazeSeed) * 14f * dt;
        transform.Rotate(0f, lookTurn, 0f);

        if (stateTimer <= 0f)
        {
            if (Random.value < 0.65f) EnterWanderState();
            else EnterGrazeState();
        }
    }

    private void HandleGraze(float dt)
    {
        stateTimer -= dt;
        if (stateTimer <= 0f)
        {
            if (Random.value < 0.65f) EnterWanderState();
            else EnterIdleState();
        }
    }

    private void HandleWander(float dt)
    {
        stateTimer -= dt;
        Vector3 toTarget = moveTarget - transform.position;
        toTarget.y = 0f;
        float dist = toTarget.magnitude;

        if (dist < 1.8f || stateTimer <= 0f)
        {
            if (Random.value < 0.55f) EnterGrazeState();
            else EnterIdleState();
            return;
        }

        Vector3 desiredDir = ApplySafetyAndSeparation(toTarget.normalized);
        SteerAndMove(desiredDir, walkSpeed, dt, turnRate: 3.8f);
    }

    private void HandleAlert(float dt, float distToPlayer, float effectiveAlert)
    {
        alertTimer -= dt;
        if (player != null)
        {
            Vector3 toP = player.transform.position - transform.position;
            toP.y = 0f;
            if (toP.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(toP.normalized);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * 6.5f);
            }
        }

        if (alertTimer <= 0f)
        {
            if (player != null && distToPlayer <= effectiveAlert + 4f)
            {
                StartFleeFrom(player.transform.position, broadcastToHerd: true);
            }
            else
            {
                EnterWanderState();
            }
        }
    }

    private void HandleFlee(float dt, float distToPlayer)
    {
        fleeTimer -= dt;

        Vector3 awayDir;
        if (player != null)
        {
            awayDir = transform.position - player.transform.position;
            awayDir.y = 0f;
            if (awayDir.sqrMagnitude < 0.1f) awayDir = transform.forward;
            awayDir.Normalize();
        }
        else
        {
            awayDir = (herdHomeCenter - transform.position);
            awayDir.y = 0f;
            awayDir = awayDir.sqrMagnitude > 1f ? awayDir.normalized : transform.forward;
        }

        float zig = Mathf.Sin(Time.time * 2.2f + zigzagPhase) * 24f;
        awayDir = Quaternion.Euler(0f, zig, 0f) * awayDir;
        awayDir = ApplySafetyAndSeparation(awayDir);

        SteerAndMove(awayDir, fleeSpeed, dt, turnRate: turnSmoothSpeed);

        if (fleeTimer <= 0f && distToPlayer >= safeEscapeDistance)
        {
            if (Random.value < 0.55f) EnterWanderState();
            else EnterIdleState();
        }
    }

    private Vector3 ApplySafetyAndSeparation(Vector3 dir)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) dir = transform.forward;
        dir.Normalize();

        if (cachedTerrain != null && cachedTerrain.terrainData != null)
        {
            Vector3 tPos = cachedTerrain.transform.position;
            Vector3 tSize = cachedTerrain.terrainData.size;
            Vector3 probe = transform.position + dir * 10f;
            float edgeMargin = 195f;
            bool nearBorder = probe.x < tPos.x + edgeMargin || probe.x > tPos.x + tSize.x - edgeMargin ||
                              probe.z < tPos.z + edgeMargin || probe.z > tPos.z + tSize.z - edgeMargin;
            float probeY = cachedTerrain.SampleHeight(probe) + tPos.y;
            if (nearBorder || probeY < 3.2f || probeY > 92f)
            {
                Vector3 toCenter = (herdHomeCenter - transform.position);
                toCenter.y = 0f;
                dir = toCenter.sqrMagnitude > 1f
                    ? Vector3.Lerp(dir, toCenter.normalized, 0.82f).normalized
                    : (Quaternion.Euler(0f, 115f, 0f) * dir);
            }
        }

        if (IslandHermitCamp.Instance != null)
        {
            Vector3 campPos = IslandHermitCamp.Instance.transform.position;
            Vector3 fromCamp = transform.position - campPos;
            fromCamp.y = 0f;
            if (fromCamp.magnitude < 55f)
            {
                dir = (dir + fromCamp.normalized * 1.4f).normalized;
            }
        }
        if (IslandBaseBuildingSystem.Instance != null &&
            IslandBaseBuildingSystem.Instance.IsPointNearPlayerBuilding(transform.position + dir * 4f, 6f))
        {
            dir = Quaternion.Euler(0f, 95f, 0f) * dir;
        }

        Vector3 sep = Vector3.zero;
        for (int i = 0; i < AllActiveAnimals.Count; i++)
        {
            IslandWildAnimalAI other = AllActiveAnimals[i];
            if (other == null || other == this || !other.IsAlive) continue;
            Vector3 diff = transform.position - other.transform.position;
            diff.y = 0f;
            float sq = diff.sqrMagnitude;
            if (sq > 0.001f && sq < 9.0f)
            {
                sep += diff.normalized * (3.0f - Mathf.Sqrt(sq));
            }
        }
        if (sep.sqrMagnitude > 0.01f)
        {
            dir = (dir + sep * 0.45f).normalized;
        }

        return dir;
    }

    private void SteerAndMove(Vector3 dir, float targetSpeed, float dt, float turnRate)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) return;
        dir.Normalize();

        Quaternion flatTarget = Quaternion.LookRotation(dir);
        Vector3 curEuler = transform.eulerAngles;
        Quaternion currentYaw = Quaternion.Euler(0f, curEuler.y, 0f);
        Quaternion nextYaw = Quaternion.Slerp(currentYaw, flatTarget, Mathf.Clamp01(dt * turnRate));

        currentMoveSpeed = Mathf.MoveTowards(currentMoveSpeed, targetSpeed, dt * 16f);
        Vector3 step = (nextYaw * Vector3.forward) * (currentMoveSpeed * dt);
        Vector3 nextPos = transform.position + step;

        if (cachedTerrain != null && cachedTerrain.terrainData != null)
        {
            Vector3 tPos = cachedTerrain.transform.position;
            Vector3 tSize = cachedTerrain.terrainData.size;
            float edgeMargin = 190f;
            bool insideBorder = nextPos.x >= tPos.x + edgeMargin && nextPos.x <= tPos.x + tSize.x - edgeMargin &&
                                nextPos.z >= tPos.z + edgeMargin && nextPos.z <= tPos.z + tSize.z - edgeMargin;
            float nextY = cachedTerrain.SampleHeight(nextPos) + tPos.y;
            if (insideBorder && nextY >= 2.8f)
            {
                nextPos.y = nextY;
            }
            else
            {
                nextPos = transform.position;
                nextYaw = Quaternion.Euler(0f, curEuler.y + 115f * dt, 0f);
                currentMoveSpeed *= 0.4f;
            }
        }

        CurrentVelocity = (nextPos - transform.position) / Mathf.Max(0.001f, dt);
        transform.position = nextPos;
        transform.rotation = nextYaw;
    }

    private Vector3 PickSafeWanderPoint()
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            Vector2 rnd = Random.insideUnitCircle * herdRoamRadius;
            Vector3 cand = herdHomeCenter + new Vector3(rnd.x, 0f, rnd.y);
            if (cachedTerrain != null && cachedTerrain.terrainData != null)
            {
                Vector3 tPos = cachedTerrain.transform.position;
                Vector3 tSize = cachedTerrain.terrainData.size;
                if (cand.x < tPos.x + 195f || cand.x > tPos.x + tSize.x - 195f ||
                    cand.z < tPos.z + 195f || cand.z > tPos.z + tSize.z - 195f)
                    continue;
                float y = cachedTerrain.SampleHeight(cand) + tPos.y;
                if (y < 3.2f || y > 88f) continue;
                cand.y = y;
            }
            return cand;
        }
        return herdHomeCenter;
    }

    private void SnapToTerrain(bool instantTilt)
    {
        if (cachedTerrain == null || cachedTerrain.terrainData == null) return;

        Vector3 pos = transform.position;
        Vector3 tPos = cachedTerrain.transform.position;
        Vector3 tSize = cachedTerrain.terrainData.size;
        float h = cachedTerrain.SampleHeight(pos) + tPos.y;
        pos.y = h;
        transform.position = pos;

        float nx = Mathf.Clamp01((pos.x - tPos.x) / Mathf.Max(1f, tSize.x));
        float nz = Mathf.Clamp01((pos.z - tPos.z) / Mathf.Max(1f, tSize.z));
        Vector3 tNorm = cachedTerrain.terrainData.GetInterpolatedNormal(nx, nz);

        Vector3 fwd = transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
        Vector3 alignedFwd = Vector3.ProjectOnPlane(fwd.normalized, tNorm).normalized;
        if (alignedFwd.sqrMagnitude > 0.01f)
        {
            Quaternion slopeRot = Quaternion.LookRotation(alignedFwd, tNorm);
            transform.rotation = instantTilt
                ? slopeRot
                : Quaternion.Slerp(transform.rotation, slopeRot, Mathf.Clamp01(Time.deltaTime * 8f));
        }
    }

    private void UpdateProceduralMotionFallback(float dt)
    {
        if (visualRoot == null) return;

        if (avatarReady && animator != null && animator.enabled)
        {
            visualRoot.localPosition = baseVisualLocalPos;
            visualRoot.localRotation = baseVisualLocalRot;
            return;
        }

        if (currentState == AnimalState.Flee || currentState == AnimalState.Wander)
        {
            float freq = (currentState == AnimalState.Flee) ? 14f : 7.5f;
            float amp = (currentState == AnimalState.Flee) ? 0.10f : 0.035f;
            float hop = Mathf.Abs(Mathf.Sin(Time.time * freq + grazeSeed)) * amp;
            float pitch = Mathf.Sin(Time.time * freq + grazeSeed) * (currentState == AnimalState.Flee ? 4.5f : 2.0f);
            visualRoot.localPosition = baseVisualLocalPos + new Vector3(0f, hop, 0f);
            visualRoot.localRotation = baseVisualLocalRot * Quaternion.Euler(pitch, 0f, 0f);
        }
        else
        {
            visualRoot.localPosition = baseVisualLocalPos;
            visualRoot.localRotation = baseVisualLocalRot;
        }
    }

    private void PlayBestAnim(params string[] stateCandidates)
    {
        if (animator == null || !animator.enabled || animator.runtimeAnimatorController == null) return;

        for (int i = 0; i < stateCandidates.Length; i++)
        {
            string s = stateCandidates[i];
            if (string.IsNullOrEmpty(s)) continue;
            if (animator.HasState(0, Animator.StringToHash(s)))
            {
                if (currentAnimState == s) return;
                currentAnimState = s;
                animator.CrossFade(s, 0.14f);
                hasBuiltInAnimatorStates = true;
                return;
            }
        }
    }

    public void TakeDamage(int damage, Vector3 hitPoint, FirstPersonPlayerController attacker)
    {
        TakeDamage(damage, hitPoint, Vector3.up, attacker);
    }

    public void TakeDamage(int damage, Vector3 hitPoint, Vector3 hitNormal, FirstPersonPlayerController attacker)
    {
        if (!IsAlive) return;

        lastDamagedTime = Time.time;
        currentHealth -= Mathf.Max(1, damage);

        Vector3 sprayPos = hitPoint.sqrMagnitude > 0.01f ? hitPoint : transform.position + Vector3.up * 0.9f;
        Vector3 sprayNorm = hitNormal.sqrMagnitude > 0.01f ? hitNormal : Vector3.up;
        IslandGoreSystem.SpawnBloodSpray(sprayPos, sprayNorm, currentHealth <= 0 ? 52 : 34);
        PlayAnimalSound(impactHitClip, 0.95f, 0.92f, 1.08f, 0.45f);

        if (attacker != null && Vector3.Distance(attacker.transform.position, transform.position) < 4.5f)
        {
            attacker.TriggerScreenBloodFlash();
        }

        if (currentHealth <= 0)
        {
            currentHealth = 0;
            currentState = AnimalState.Dead;
            CurrentVelocity = Vector3.zero;
            deadTimer = 0f;
            deathStartRot = transform.rotation;
            deathStartPos = transform.position;
            deathSideSign = (Random.value < 0.5f) ? 1f : -1f;

            if (animator != null)
            {
                animator.speed = 1.0f;
                animator.enabled = false;
            }

            // Hayvon o'zining haqiqiy o'lim ovozini chiqarish:
            if (species == AnimalSpecies.WildBoar)
                PlayAnimalSound(deathClip, 1.0f, 0.72f, 0.84f, 0.40f);
            else
                PlayAnimalSound(deathClip, 1.0f, 0.74f, 0.85f, 0.40f);

            Collider[] cols = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null) cols[i].enabled = false;
            }

            if (attacker != null)
            {
                string animTitle = (species == AnimalSpecies.WildBoar)
                    ? Loc.T("Yovvoyi to'ng'iz", "Wild boar", "Дикий кабан")
                    : Loc.T("Kiyik", "Deer", "Олень");
                attacker.ShowNotification(Loc.T(
                    $"<color=#FFD700>🏹 {animTitle} o'ldirildi! Yoniga borib [E] tugmasi bilan go'shtini oling.</color>",
                    $"<color=#FFD700>🏹 {animTitle} hunted! Walk up and press [E] to harvest meat.</color>",
                    $"<color=#FFD700>🏹 {animTitle} добыт! Подойдите и нажмите [E], чтобы взять мясо.</color>"
                ), 4.0f);
            }
            return;
        }

        // O'lmagan zarbada haqiqiy og'riq ovozi + qochish:
        if (species == AnimalSpecies.WildBoar)
            PlayAnimalSound(hurtClip, 0.95f, 1.24f, 1.38f, 0.45f);
        else
            PlayAnimalSound(hurtClip, 0.95f, 1.15f, 1.28f, 0.45f);
        if (species == AnimalSpecies.WildBoar)
        {
            PlayBestAnim("Get_Hit", "Run");
        }
        Vector3 threat = attacker != null ? attacker.transform.position : hitPoint;
        StartFleeFrom(threat, broadcastToHerd: true);
    }

    void OnGUI()
    {
        if (IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen) return;
        if (cachedMainCam == null) cachedMainCam = Camera.main;
        if (cachedMainCam == null) return;

        bool recentlyHit = (Time.time - lastDamagedTime < 6.5f);
        if (currentState == AnimalState.Dead)
        {
            if (Time.time - lastDamagedTime >= 1.1f) return;
        }
        else if (currentHealth >= maxHealth)
        {
            return;
        }

        Vector3 headPos = transform.position + Vector3.up * (species == AnimalSpecies.Deer ? 1.85f : 1.25f);
        Vector3 toHead = headPos - cachedMainCam.transform.position;
        float dist = toHead.magnitude;
        if (dist > 40f) return;

        bool isLookedAt = (Vector3.Angle(cachedMainCam.transform.forward, toHead) < 12f && dist < 24f);
        if (!recentlyHit && !isLookedAt) return;

        Vector3 screenPos = cachedMainCam.WorldToScreenPoint(headPos);
        if (screenPos.z <= 0f || screenPos.z > 40f) return;

        if (hpLabelStyle == null)
        {
            hpLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            hpLabelStyle.normal.textColor = Color.white;
        }

        float w = 96f;
        float h = 8f;
        float x = screenPos.x - w * 0.5f;
        float y = Screen.height - screenPos.y;

        Color prev = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.80f);
        GUI.DrawTexture(new Rect(x - 2f, y - 2f, w + 4f, h + 4f), Texture2D.whiteTexture);

        float hpPct = Mathf.Clamp01((float)currentHealth / Mathf.Max(1, maxHealth));
        GUI.color = Color.Lerp(new Color(0.95f, 0.14f, 0.12f, 0.94f), new Color(1.0f, 0.55f, 0.15f, 0.94f), hpPct);
        if (hpPct > 0f)
        {
            GUI.DrawTexture(new Rect(x, y, w * hpPct, h), Texture2D.whiteTexture);
        }
        GUI.color = prev;

        GUI.Label(new Rect(x - 12f, y - 16f, w + 24f, 15f), $"{currentHealth}/{maxHealth}", hpLabelStyle);
    }
}

/// <summary>
/// Kiyik yoki Yovvoyi To'ng'iz o'ldirilganda paydo bo'ladigan ULKAN, turiga mos 3D Go'sht bo'lagi:
/// - Kiyik uchun: Uzun va cho'zinchoq to'q-qizil kiyik son go'shti (uzun oq suyak va pay bilan).
/// - To'ng'iz uchun: Qalin, semiz va yog' qatlamli to'ng'iz qovurg'a go'shti (4 ta egilgan oq qovurg'a suyagi bilan).
/// </summary>
public class DroppedGiantAnimalMeat : MonoBehaviour
{
    public IslandWildAnimalAI.AnimalSpecies species;
    private AudioClip pickupSfx;
    private bool collected = false;
    private float lifeTimer = 0f;
    private readonly List<ThrownSpearProjectile> attachedSpears = new List<ThrownSpearProjectile>(4);

    private static Material s_venisonRedMat;
    private static Material s_boarPorkMat;
    private static Material s_fatRindMat;
    private static Material s_boneIvoryMat;
    private static Material s_cutCoreMat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetMeatMaterials()
    {
        s_venisonRedMat = null;
        s_boarPorkMat = null;
        s_fatRindMat = null;
        s_boneIvoryMat = null;
        s_cutCoreMat = null;
    }

    private static void EnsureMaterials()
    {
        if (s_venisonRedMat != null) return;
        Shader urp = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");

        s_venisonRedMat = MakeMeatMat(urp, "Meat_DeerVenison_Mat", new Color(0.50f, 0.08f, 0.08f), 0.36f);
        s_boarPorkMat = MakeMeatMat(urp, "Meat_BoarPork_Mat", new Color(0.76f, 0.23f, 0.21f), 0.34f);
        s_fatRindMat = MakeMeatMat(urp, "Meat_FatCap_Mat", new Color(0.95f, 0.87f, 0.72f), 0.28f);
        s_boneIvoryMat = MakeMeatMat(urp, "Meat_BoneIvory_Mat", new Color(0.94f, 0.92f, 0.85f), 0.24f);
        s_cutCoreMat = MakeMeatMat(urp, "Meat_CutRing_Mat", new Color(0.88f, 0.68f, 0.62f), 0.30f);
    }

    private static Material MakeMeatMat(Shader s, string name, Color c, float smooth)
    {
        Material m = new Material(s) { name = name, color = c, enableInstancing = true };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        return m;
    }

    public static DroppedGiantAnimalMeat SpawnGiantMeat(IslandWildAnimalAI.AnimalSpecies sp, Vector3 pos, Quaternion rot, AudioClip pickClip)
    {
        EnsureMaterials();

        Terrain t = Terrain.activeTerrain;
        if (t != null && t.terrainData != null)
        {
            Vector3 tPos = t.transform.position;
            Vector3 tSize = t.terrainData.size;
            pos.y = t.SampleHeight(pos) + tPos.y + 0.03f;
            float nx = Mathf.Clamp01((pos.x - tPos.x) / Mathf.Max(1f, tSize.x));
            float nz = Mathf.Clamp01((pos.z - tPos.z) / Mathf.Max(1f, tSize.z));
            Vector3 norm = t.terrainData.GetInterpolatedNormal(nx, nz);
            Vector3 fwd = Vector3.ProjectOnPlane(rot * Vector3.forward, norm).normalized;
            if (fwd.sqrMagnitude > 0.01f) rot = Quaternion.LookRotation(fwd, norm);
        }

        GameObject root = new GameObject(sp == IslandWildAnimalAI.AnimalSpecies.WildBoar ? "Ulkan_Tongiz_Goshti" : "Ulkan_Kiyik_Goshti");
        root.transform.SetPositionAndRotation(pos, rot);

        BoxCollider col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.26f, 0f);
        col.size = new Vector3(0.95f, 0.52f, 1.15f);

        if (sp == IslandWildAnimalAI.AnimalSpecies.Deer)
        {
            BuildDeerVenisonHaunch(root.transform);
        }
        else
        {
            BuildWildBoarRibRoast(root.transform);
        }

        DroppedGiantAnimalMeat comp = root.AddComponent<DroppedGiantAnimalMeat>();
        comp.species = sp;
        comp.pickupSfx = pickClip;
        return comp;
    }

    private static void BuildDeerVenisonHaunch(Transform root)
    {
        // 1. Ulkan cho'zinchoq to'q-qizil kiyik son go'shti (Venison Leg Haunch):
        AddPart(root, PrimitiveType.Sphere, "Deer_Haunch_Main", new Vector3(0f, 0.25f, -0.10f), new Vector3(6f, 0f, 0f), new Vector3(0.62f, 0.42f, 0.88f), s_venisonRedMat);
        AddPart(root, PrimitiveType.Capsule, "Deer_Shank_Muscle", new Vector3(0f, 0.23f, 0.30f), new Vector3(84f, 0f, 0f), new Vector3(0.36f, 0.36f, 0.32f), s_venisonRedMat);

        // Kesilgan son yuzasi (oq yog' halqasi + o'rta ilik suyagi):
        AddPart(root, PrimitiveType.Cylinder, "Deer_Cut_Rim", new Vector3(0f, 0.26f, -0.50f), new Vector3(90f, 0f, 0f), new Vector3(0.42f, 0.03f, 0.34f), s_cutCoreMat);
        AddPart(root, PrimitiveType.Cylinder, "Deer_Hip_BoneCore", new Vector3(0f, 0.26f, -0.52f), new Vector3(90f, 0f, 0f), new Vector3(0.13f, 0.035f, 0.13f), s_boneIvoryMat);

        // Uzun ingichka kiyik oyoq suyagi va bo'g'im uchi:
        AddPart(root, PrimitiveType.Cylinder, "Deer_Tendon_Wrap", new Vector3(0f, 0.21f, 0.52f), new Vector3(82f, 0f, 0f), new Vector3(0.18f, 0.07f, 0.18f), s_fatRindMat);
        AddPart(root, PrimitiveType.Cylinder, "Deer_Shank_Bone", new Vector3(0f, 0.22f, 0.78f), new Vector3(80f, 0f, 0f), new Vector3(0.10f, 0.28f, 0.10f), s_boneIvoryMat);
        AddPart(root, PrimitiveType.Sphere, "Deer_Bone_Knuckle_L", new Vector3(-0.055f, 0.24f, 1.04f), Vector3.zero, new Vector3(0.13f, 0.12f, 0.13f), s_boneIvoryMat);
        AddPart(root, PrimitiveType.Sphere, "Deer_Bone_Knuckle_R", new Vector3(0.055f, 0.24f, 1.04f), Vector3.zero, new Vector3(0.13f, 0.12f, 0.13f), s_boneIvoryMat);
    }

    private static void BuildWildBoarRibRoast(Transform root)
    {
        // 1. Ulkan qalin va semiz yovvoyi to'ng'iz qovurg'a go'shti (Boar Rib-Belly Slab):
        AddPart(root, PrimitiveType.Sphere, "Boar_Roast_Core", new Vector3(0f, 0.26f, 0f), Vector3.zero, new Vector3(0.86f, 0.48f, 0.98f), s_boarPorkMat);
        AddPart(root, PrimitiveType.Cube, "Boar_Roast_BellyBlock", new Vector3(0f, 0.24f, 0f), Vector3.zero, new Vector3(0.70f, 0.36f, 0.80f), s_boarPorkMat);

        // Ustki qalin qaymoqrang yog' qatlami (Fatback / Rind) va chiziqlari:
        AddPart(root, PrimitiveType.Sphere, "Boar_Fat_Cap", new Vector3(0f, 0.42f, 0f), Vector3.zero, new Vector3(0.76f, 0.18f, 0.88f), s_fatRindMat);
        for (int s = -1; s <= 1; s++)
        {
            AddPart(root, PrimitiveType.Cube, "Boar_Score_Stripe_" + s, new Vector3(0f, 0.49f, s * 0.22f), Vector3.zero, new Vector3(0.58f, 0.03f, 0.05f), s_boarPorkMat);
        }

        // Old va orqa kesim yuzasidagi yog'-go'sht qatlami:
        AddPart(root, PrimitiveType.Cylinder, "Boar_EndCut_F", new Vector3(0f, 0.26f, 0.46f), new Vector3(90f, 0f, 0f), new Vector3(0.54f, 0.03f, 0.38f), s_cutCoreMat);
        AddPart(root, PrimitiveType.Cylinder, "Boar_EndCut_B", new Vector3(0f, 0.26f, -0.46f), new Vector3(90f, 0f, 0f), new Vector3(0.54f, 0.03f, 0.38f), s_cutCoreMat);

        // 4 ta egilgan oq qovurg'a suyaklari (Curved Boar Ribs):
        for (int r = 0; r < 4; r++)
        {
            float rz = -0.30f + r * 0.20f;
            AddPart(root, PrimitiveType.Capsule, "Boar_RibBone_" + r, new Vector3(0.44f, 0.34f, rz), new Vector3(0f, 0f, -52f), new Vector3(0.085f, 0.24f, 0.085f), s_boneIvoryMat);
        }
    }

    private static void AddPart(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = localPos;
        g.transform.localRotation = Quaternion.Euler(localEuler);
        g.transform.localScale = localScale;
        Renderer r = g.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        Destroy(g.GetComponent<Collider>());
    }

    public void RegisterAttachedSpear(ThrownSpearProjectile sp)
    {
        if (sp != null && !attachedSpears.Contains(sp))
        {
            attachedSpears.Add(sp);
        }
    }

    void Update()
    {
        if (collected) return;

        lifeTimer += Time.deltaTime;
        if (lifeTimer >= 180f)
        {
            DetachSpearsSafe();
            Destroy(gameObject);
            return;
        }

        FirstPersonPlayerController p = FirstPersonPlayerController.Instance;
        if (p == null || p.isOnShipDeck || p.isIntroCutsceneActive || IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen) return;

        float dist = Vector3.Distance(p.transform.position, transform.position);
        if (dist <= 3.8f)
        {
            int meatGain = (species == IslandWildAnimalAI.AnimalSpecies.WildBoar) ? 3 : 2;
            string prompt = (species == IslandWildAnimalAI.AnimalSpecies.WildBoar)
                ? Loc.T(
                    $"🥩 [E] Ulkan To'ng'iz Go'shtini Olish (+{meatGain} Xom Go'sht)",
                    $"🥩 [E] Pick Up Giant Boar Meat (+{meatGain} Raw Meat)",
                    $"🥩 [E] Взять огромный кусок кабанятины (+{meatGain} Сырого мяса)")
                : Loc.T(
                    $"🥩 [E] Ulkan Kiyik Go'shtini Olish (+{meatGain} Xom Go'sht)",
                    $"🥩 [E] Pick Up Giant Venison Haunch (+{meatGain} Raw Meat)",
                    $"🥩 [E] Взять огромную оленью ляжку (+{meatGain} Сырого мяса)");

            IslandInteractionFocus.RegisterCandidate(
                "giant_meat_" + GetEntityId(),
                prompt,
                transform.position + Vector3.up * 0.38f,
                3.8f,
                0.5f,
                false,
                dist,
                0.35f,
                () => CollectMeat(p));
        }
    }

    private void DetachSpearsSafe()
    {
        for (int i = 0; i < attachedSpears.Count; i++)
        {
            if (attachedSpears[i] != null)
            {
                attachedSpears[i].DetachFromHarvestedMeat();
            }
        }
        attachedSpears.Clear();
    }

    private void CollectMeat(FirstPersonPlayerController p)
    {
        if (collected || p == null) return;
        collected = true;

        int meatGain = (species == IslandWildAnimalAI.AnimalSpecies.WildBoar) ? 3 : 2;
        int goldGain = (species == IslandWildAnimalAI.AnimalSpecies.WildBoar) ? 4 : 3;
        p.rawMeatCount += meatGain;
        p.goldCoins += goldGain;
        p.ApplyActiveHotbarSlot();

        if (pickupSfx != null)
        {
            AudioSource.PlayClipAtPoint(pickupSfx, transform.position, Mathf.Clamp01(0.85f * IslandDemoMenuManager.SfxVolume));
        }

        string animalName = (species == IslandWildAnimalAI.AnimalSpecies.WildBoar)
            ? Loc.T("Ulkan To'ng'iz Go'shti", "Giant Boar Meat", "Мясо кабана")
            : Loc.T("Ulkan Kiyik Go'shti", "Giant Deer Venison", "Оленина");

        p.ShowNotification(Loc.T(
            $"<color=#7CFC00>🥩 <b>{animalName} olindi!</b> (+{meatGain} Xom Go'sht va +{goldGain} Oltin) — [T] Gulxan yoqib [E] bilan pishiring!</color>",
            $"<color=#7CFC00>🥩 <b>Picked up {animalName}!</b> (+{meatGain} Raw Meat & +{goldGain} Gold) — Press [E] at a campfire to roast!</color>",
            $"<color=#7CFC00>🥩 <b>Взято: {animalName}!</b> (+{meatGain} Сырого мяса и +{goldGain} Золота) — Жарьте на костре [E]!</color>"
        ), 4.2f);

        DetachSpearsSafe();
        Destroy(gameObject);
    }
}
