using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Orol Zombisi Sun'iy Intellekti va Insoniy Harakat Tizimi (Island Humanoid Zombie AI).
/// - Insondek tabiiy yurish (Z_Walk_InPlace, Z_Walk1_InPlace), chopish (Z_Run_InPlace) va hujum (Z_Attack).
/// - Harakat va animatsiyalar qotib qolmasdan, silliq va tabiiy odamga o'xshash kechadi.
/// - Tana bo'laklarini chopish (Dismemberment) va qon tizimi (Blood VFX).
/// - Gulxan va mash'ala olovidan qo'rqish (Campfire Fear).
/// </summary>
public class IslandMonsterAI : MonoBehaviour
{
    public enum MonsterState { Idle, Patrol, Chase, Lunge, Attack, Stagger, FleeFromFire, HeadlessFrenzy, Dead }
    public enum BodyPart { Head, LeftArm, RightArm, LeftLeg, RightLeg, Torso }
    public enum ZombieArchetype { Stalker, FeralRunner, AlphaBrute }

    [Header("Holat va Xususiyatlar")]
    public MonsterState currentState = MonsterState.Patrol;
    public ZombieArchetype archetype = ZombieArchetype.Stalker;
    public bool archetypePresetAssigned = false;
    public int maxHealth = 200;
    public int currentHealth = 200;
    public float patrolSpeed = 1.75f; // Tabiiy odamdek qadam tashlash tezligi
    public float chaseSpeed = 4.85f;  // Tabiiy insoniy quvish yugurishi
    public float detectionRadius = 38.0f;
    public float attackDistance = 2.0f;
    public int attackDamage = 20;
    public float attackCooldown = 1.25f;

    [Header("La'natlangan Zombilar Zonasi")]
    public bool isCursedZoneResident = false;
    public Vector3 homeZoneCenter = Vector3.zero;
    public float homeZoneRadius = 56f;

    [Header("Tana Bardoshligi va Zarbalar")]
    public int headHitsRequired = 3;
    private int currentHeadHits = 0;
    private float torchHesitationTimer = 0f;

    [Header("Jarohatlar")]
    public bool isSeveredHead = false;
    public bool isLeftArmInjured = false;
    public bool isRightArmInjured = false;
    public bool isLeftLegInjured = false;
    public bool isRightLegInjured = false;

    [Header("Ovozlar")]
    public AudioClip roarClip;
    public AudioClip attackClip;
    public AudioClip hurtClip;
    public AudioClip deathClip;
    public AudioClip decapitateClip;
    public AudioClip sliceClip;

    private Animator animator;
    private CharacterController controller;
    private AudioSource audioSource;
    private FirstPersonPlayerController player;
    private Terrain cachedTerrain;

    // Suyaklar va renderlar:
    private Transform headBone;
    private Transform neckBone;
    private Transform leftArmBone;
    private Transform rightArmBone;
    private Transform leftLegBone;
    private Transform rightLegBone;
    private Transform spineBone;

    private SkinnedMeshRenderer bodyRenderer;
    private SkinnedMeshRenderer eyeRenderer;
    private SkinnedMeshRenderer teethRenderer;
    private bool hasAppliedBloodMaterials = false;

    // Rendererlarni kesh qilish (har freymda GetComponentsInChildren chaqirmaslik uchun):
    private Renderer[] cachedRenderers;
    private bool renderersVisible = true;
    public bool IsActiveAndVisible => currentState != MonsterState.Dead && renderersVisible && gameObject.activeInHierarchy;

    // Tungi yaqinlashish nuri (Qorong'uda zombilar uzoqdan ajralib turishi uchun):
    private Light approachGlowLight;
    private readonly List<Material> glowBodyMats = new List<Material>();
    private readonly List<Renderer> glowingEyeOrbs = new List<Renderer>();
    private static Material sharedGlowingEyeMat;
    private static Material sharedAlphaEyeMat;
    private static readonly int EmissionColorProp = Shader.PropertyToID("_EmissionColor");
    private Camera cachedMainCam;

    // Mustaqil to'da va qochish parametrlari:
    public static List<IslandMonsterAI> AllActiveMonsters = new List<IslandMonsterAI>();
    public float flankAngleOffset = 0f;
    private float fleeTimer = 0f;
    private Vector3 fleeDirection = Vector3.forward;

    // Harakat, sakrab tashlanish (Lunge), dovdirash (Stagger) va protsedural dahshat parametrlari:
    private Vector3 patrolTarget;
    private float stateTimer = 0f;
    private bool isPatrolPausing = false;
    private float lastAttackTime = -10f;
    private float lastDamagedTime = -99f;
    private float ambientGrowlTimer = 0f;
    private bool hasRoared = false;
    private float headlessFrenzyTimer = 0f;
    private float headlessPuddleTimer = 0f;

    private float currentMoveSpeed = 0f;
    private float baseVoicePitch = 1.0f;
    private float roarWindupTimer = 0f;
    private float lungeTimer = 0f;
    private float lungeCooldownTimer = 2.0f;
    private Vector3 lungeDirection = Vector3.forward;
    private bool lungeHitDealt = false;
    private float staggerTimer = 0f;
    private float lastStaggerTime = -10f;
    private Vector3 staggerKnockDir = Vector3.zero;
    private float attackMomentumTimer = 0f;

    // Protsedural dahshat (bosh titrashi, bukchaygan yirtqich yugurish):
    private float headTiltBase = 0f;
    private float headTwitchOffset = 0f;
    private float headTwitchTimer = 0f;
    private float currentSpineHunch = 0f;
    private float animPhaseOffset = 0f;
    private bool isBookHeadModel = false;

    // Animatsiya holati nazorati (har freymda CrossFade chaqirib qotib qolmasligi uchun):
    private string currentAnimState = "";
    private string walkAnimName = "Z_Walk_InPlace";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetMonsterStatics()
    {
        AllActiveMonsters.Clear();
        sharedGlowingEyeMat = null;
        sharedAlphaEyeMat = null;
    }

    void OnEnable()
    {
        if (!AllActiveMonsters.Contains(this)) AllActiveMonsters.Add(this);
    }

    void OnDisable()
    {
        AllActiveMonsters.Remove(this);
    }

    void OnDestroy()
    {
        AllActiveMonsters.Remove(this);
    }

    public void ConfigureArchetype(ZombieArchetype targetType)
    {
        archetype = targetType;
        archetypePresetAssigned = true;
    }

    void Start()
    {
        flankAngleOffset = Random.Range(-55f, 55f);
        animPhaseOffset = Random.Range(0f, 10f);
        headTiltBase = Random.Range(-22f, 22f);
        headTwitchTimer = Random.Range(1.4f, 3.8f);
        lungeCooldownTimer = Random.Range(1.8f, 3.6f);

        isBookHeadModel = (gameObject.name.IndexOf("BookHead", System.StringComparison.OrdinalIgnoreCase) >= 0)
                       || (FindDeepChild(transform, "Teeth") != null && FindDeepChild(transform, "Eye") != null);

        // Agar tashqaridan turi belgilanmagan bo'lsa, xilma-xil dahshatli zombi turini tanlash:
        if (!archetypePresetAssigned)
        {
            if (isBookHeadModel && Random.value < 0.55f)
            {
                archetype = ZombieArchetype.AlphaBrute;
            }
            else
            {
                float r = Random.value;
                if (r < 0.42f) archetype = ZombieArchetype.FeralRunner;
                else if (r < 0.85f) archetype = ZombieArchetype.Stalker;
                else archetype = ZombieArchetype.AlphaBrute;
            }
        }

        ApplyArchetypeTuning();

        animator = GetComponent<Animator>();
        if (animator == null) animator = gameObject.AddComponent<Animator>();

        // Root Motion CharacterController bilan to'qnashmasligi uchun o'chiriladi:
        animator.applyRootMotion = false;

        controller = GetComponent<CharacterController>();
        if (controller == null) controller = gameObject.AddComponent<CharacterController>();
        controller.height = 1.85f;
        controller.radius = 0.36f;
        controller.center = new Vector3(0f, 0.92f, 0f);
        controller.stepOffset = 0.48f;
        controller.slopeLimit = 52f;

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
        }
        audioSource.spatialBlend = 1.0f; // To'liq 3D fazoviy ovoz (uzoqlashganda tabiiy ravishda so'nadi)
        audioSource.minDistance = 7.0f;
        audioSource.maxDistance = 54.0f;
        audioSource.volume = 1.0f;
        audioSource.dopplerLevel = 0f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        ambientGrowlTimer = Random.Range(2.5f, 7.5f);

        // Resurslardan ovoz va animatsiyalarni yuklash:
        LoadAudioClips();
        SetupAnimator();

        // URP shaderlarini to'g'rilash:
        FixRenderersForURP(gameObject);

        // Model skelet suyaklarini topish:
        CacheBonesAndRenderers();

        // Qonli dahshatli ko'rinish va tunda/tumanda yonuvchi qizil ko'zlar:
        if (archetype == ZombieArchetype.AlphaBrute || isCursedZoneResident)
        {
            ApplyBloodMaterials();
        }
        SetupGlowingHorrorEyes();

        player = FirstPersonPlayerController.Instance ?? FindAnyObjectByType<FirstPersonPlayerController>();
        cachedTerrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (homeZoneCenter == Vector3.zero) homeZoneCenter = transform.position;
        PickNewPatrolTarget();

        // Rendererlarni kesh qilish:
        cachedRenderers = GetComponentsInChildren<Renderer>(true);

        // Tunda yaqinlashayotganda ko'zga tashlanuvchi mayin nur va ko'z chaqnashi:
        SetupApproachVisibilityGlow();

        // Boshlang'ich yurish animatsiyasi:
        PlayAnimation(walkAnimName, 0.2f);
    }

    private void ApplyArchetypeTuning()
    {
        switch (archetype)
        {
            case ZombieArchetype.FeralRunner:
                walkAnimName = "Z_Walk_InPlace";
                patrolSpeed = Random.Range(1.85f, 2.15f);
                chaseSpeed = Random.Range(5.85f, 6.45f);
                maxHealth = 175;
                currentHealth = maxHealth;
                attackDamage = 24;
                attackCooldown = 1.05f;
                attackDistance = 2.15f;
                detectionRadius = Mathf.Max(detectionRadius, 44f);
                baseVoicePitch = Random.Range(1.12f, 1.28f);
                transform.localScale = Vector3.one * Random.Range(0.95f, 1.03f);
                break;

            case ZombieArchetype.AlphaBrute:
                walkAnimName = "Z_Walk1_InPlace";
                patrolSpeed = Random.Range(1.50f, 1.75f);
                chaseSpeed = Random.Range(5.15f, 5.55f);
                maxHealth = 340;
                currentHealth = maxHealth;
                headHitsRequired = 4;
                attackDamage = 32;
                attackCooldown = 1.38f;
                attackDistance = 2.45f;
                detectionRadius = Mathf.Max(detectionRadius, 48f);
                baseVoicePitch = Random.Range(0.66f, 0.78f);
                transform.localScale = Vector3.one * Random.Range(1.18f, 1.26f);
                break;

            default: // Stalker
                walkAnimName = (Random.value < 0.65f) ? "Z_Walk1_InPlace" : "Z_Walk_InPlace";
                patrolSpeed = Random.Range(1.55f, 1.85f);
                chaseSpeed = Random.Range(4.95f, 5.45f);
                maxHealth = 215;
                currentHealth = maxHealth;
                attackDamage = 22;
                attackCooldown = 1.20f;
                attackDistance = 2.05f;
                detectionRadius = Mathf.Max(detectionRadius, 40f);
                baseVoicePitch = Random.Range(0.86f, 1.04f);
                transform.localScale = Vector3.one * Random.Range(0.98f, 1.08f);
                break;
        }
    }

    void LoadAudioClips()
    {
        if (roarClip == null) roarClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/RealZombie_Roar.wav");
        if (attackClip == null) attackClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/RealZombie_Attack.wav");
        if (hurtClip == null) hurtClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/RealZombie_Hurt.wav");
        if (deathClip == null) deathClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/RealZombie_Death.wav");
        if (decapitateClip == null) decapitateClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HeadshotImpact.wav");
        if (sliceClip == null) sliceClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HitSound.wav");
    }

    void SetupAnimator()
    {
        bool needsController = (animator.runtimeAnimatorController == null)
                            || !animator.HasState(0, Animator.StringToHash("Z_Walk_InPlace"));

        if (needsController)
        {
            RuntimeAnimatorController zCtrl = IslandAssetRegistry.Load<RuntimeAnimatorController>("Assets/Zombie/Animations/Zombie.controller");
            if (zCtrl != null) animator.runtimeAnimatorController = zCtrl;
        }

        // Kallasida to'rtburchak (kitob) bor zombi (BookHeadMonster) yoki oddiy zombi ekanini aniqlash:
        bool isBookHead = (gameObject.name.IndexOf("BookHead", System.StringComparison.OrdinalIgnoreCase) >= 0)
                       || (animator.avatar != null && animator.avatar.name.IndexOf("BookHead", System.StringComparison.OrdinalIgnoreCase) >= 0)
                       || (FindDeepChild(transform, "Teeth") != null && FindDeepChild(transform, "Eye") != null)
                       || (GetComponentInChildren<SkinnedMeshRenderer>() != null && GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh != null && GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh.name.IndexOf("BookHead", System.StringComparison.OrdinalIgnoreCase) >= 0);

        string targetFbx = isBookHead
            ? "Assets/BookHeadMonster/URP/Meshes/BookHeadMonster.fbx"
            : "Assets/Zombie/FBXs/Zombie1.FBX";

        // Agar avatar bo'sh bo'lsa yoki boshqa modelning avatari ulanib qolgan bo'lsa, to'g'ri Avatarni bog'lash:
        bool needsAvatar = (animator.avatar == null)
                        || (isBookHead && !animator.avatar.name.Contains("BookHead"))
                        || (!isBookHead && animator.avatar.name.Contains("BookHead"));

        if (needsAvatar)
        {
            Avatar av = IslandAssetRegistry.LoadAvatar(targetFbx);
            if (av != null) animator.avatar = av;
        }

        animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
    }

    void CacheBonesAndRenderers()
    {
        headBone = FindDeepChild(transform, "head");
        neckBone = FindDeepChild(transform, "neck") ?? headBone;
        leftArmBone = FindDeepChild(transform, "upperarm_l") ?? FindDeepChild(transform, "LArmUpperarm") ?? FindDeepChild(transform, "LeftArm");
        rightArmBone = FindDeepChild(transform, "upperarm_r") ?? FindDeepChild(transform, "RArmUpperarm") ?? FindDeepChild(transform, "RightArm");
        leftLegBone = FindDeepChild(transform, "thigh_l") ?? FindDeepChild(transform, "LLegThigh") ?? FindDeepChild(transform, "LeftLeg");
        rightLegBone = FindDeepChild(transform, "thigh_r") ?? FindDeepChild(transform, "RThigh") ?? FindDeepChild(transform, "RightLeg");
        spineBone = FindDeepChild(transform, "spine") ?? FindDeepChild(transform, "pelvis") ?? FindDeepChild(transform, "hip");

        Transform eyeTr = FindDeepChild(transform, "Eye");
        if (eyeTr != null) eyeRenderer = eyeTr.GetComponent<SkinnedMeshRenderer>();

        Transform teethTr = FindDeepChild(transform, "Teeth");
        if (teethTr != null) teethRenderer = teethTr.GetComponent<SkinnedMeshRenderer>();

        Transform bodyTr = FindDeepChild(transform, "Body");
        if (bodyTr != null) bodyRenderer = bodyTr.GetComponent<SkinnedMeshRenderer>();
        if (bodyRenderer == null)
        {
            var smrs = GetComponentsInChildren<SkinnedMeshRenderer>();
            if (smrs.Length > 0) bodyRenderer = smrs[0];
        }
    }

    Transform FindDeepChild(Transform parent, string childName)
    {
        if (parent.name.IndexOf(childName, System.StringComparison.OrdinalIgnoreCase) >= 0) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform result = FindDeepChild(parent.GetChild(i), childName);
            if (result != null) return result;
        }
        return null;
    }

    void FixRenderersForURP(GameObject root)
    {
        Shader urpLit = IslandAssetRegistry.TryGetShader("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) return;

        foreach (var rend in root.GetComponentsInChildren<Renderer>(true))
        {
            Material[] mats = rend.materials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                string sName = (mats[i].shader != null) ? mats[i].shader.name : "";
                if (sName.Contains("InternalErrorShader") || sName.Contains("HDRP") || sName == "Standard" || sName == "Hidden/InternalErrorShader" || sName == "")
                {
                    Material newMat = new Material(urpLit);
                    Texture tex = mats[i].mainTexture
                        ?? (mats[i].HasProperty("_BaseColorMap") ? mats[i].GetTexture("_BaseColorMap") : null)
                        ?? (mats[i].HasProperty("_BaseMap") ? mats[i].GetTexture("_BaseMap") : null);
                    Texture norm = (mats[i].HasProperty("_BumpMap") ? mats[i].GetTexture("_BumpMap") : null)
                        ?? (mats[i].HasProperty("_NormalMap") ? mats[i].GetTexture("_NormalMap") : null);
                    if (tex != null)
                    {
                        newMat.SetTexture("_BaseMap", tex);
                        newMat.mainTexture = tex;
                    }
                    if (norm != null)
                    {
                        newMat.SetTexture("_BumpMap", norm);
                        newMat.EnableKeyword("_NORMALMAP");
                    }
                    newMat.color = mats[i].color;
                    mats[i] = newMat;
                    changed = true;
                }
            }
            if (changed) rend.materials = mats;
        }
    }

    void Update()
    {
        if (currentState == MonsterState.Dead) return;

        // O'yinchini tekshirish:
        if (player == null) player = FirstPersonPlayerController.Instance ?? FindAnyObjectByType<FirstPersonPlayerController>();

        bool isNight = (DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight);
        bool inHorrorFog = isCursedZoneResident || IslandZombieHorrorZone.CurrentHorrorBlend > 0.2f;
        float distToPlayer = (player != null) ? Vector3.Distance(transform.position, player.transform.position) : 999f;
        UpdateApproachVisibilityGlow(distToPlayer, isNight || inHorrorFog);

        if (lungeCooldownTimer > 0f) lungeCooldownTimer -= Time.deltaTime;
        if (roarWindupTimer > 0f) roarWindupTimer -= Time.deltaTime;

        // O'yinchi qurgan uy ichiga kirib qolgan zombini darhol tashqariga chiqarish:
        if (PushOutOfPlayerHouseIfInside())
        {
            ApplyGravity();
            return;
        }

        // 1. Agar Boshsiz Jazava (Headless Frenzy) holatida bo'lsa:
        if (currentState == MonsterState.HeadlessFrenzy)
        {
            HandleHeadlessFrenzy();
            ApplyGravity();
            return;
        }

        // 1.5. Zarba yeganda qisqa dovdirash (Hit Stagger / Recoil):
        if (currentState == MonsterState.Stagger)
        {
            HandleStagger(distToPlayer);
            ApplyGravity();
            return;
        }

        if (player == null) return;

        // 2. Olovdan qo'rqish (Campfire & Torch — AlphaBrute va Lunge paytida qo'rqmaydi!):
        bool resistsTorch = (archetype == ZombieArchetype.AlphaBrute || currentState == MonsterState.Lunge);
        if (!resistsTorch && player.isHoldingTorch && distToPlayer <= 2.1f && torchHesitationTimer <= 0f)
        {
            torchHesitationTimer = 2.1f;
            FleeFromCampfire(player.transform.position);
            ApplyGravity();
            return;
        }
        if (torchHesitationTimer > 0f) torchHesitationTimer -= Time.deltaTime;

        Campfire nearestFire = FindNearestCampfire();
        if (nearestFire != null && nearestFire.isLit)
        {
            float distToFire = Vector3.Distance(transform.position, nearestFire.transform.position);
            float safeFireRepel = Mathf.Max(3.6f, nearestFire.warmthRadius * 0.85f);
            if (distToFire <= safeFireRepel)
            {
                FleeFromCampfire(nearestFire.transform.position);
                ApplyGravity();
                return;
            }
        }

        // 2.3. Kunduzgi holat: Zombilar Zonasi aholisi 24/7 tirik, qolgan hududlarda esa dastlabki 2 tasi kunduzi yuradi:
        if (!isNight && !IsAllowedActiveInDaytime())
        {
            HandleDaytimeDormancy(distToPlayer);
            ApplyGravity();
            return;
        }

        // 3. AI Holatlari bo'yicha harakat:
        switch (currentState)
        {
            case MonsterState.Patrol:
                HandlePatrol(distToPlayer);
                break;

            case MonsterState.Chase:
                HandleChase(distToPlayer);
                break;

            case MonsterState.Lunge:
                HandleLunge(distToPlayer);
                break;

            case MonsterState.Attack:
                HandleAttack(distToPlayer);
                break;

            case MonsterState.FleeFromFire:
                HandleFleeFromFire(distToPlayer);
                break;
        }

        // 4. Dahshatli 3D hirillash / vahshiy bo'kirish ovozlari:
        if (distToPlayer <= 36.0f && audioSource != null && roarClip != null)
        {
            ambientGrowlTimer -= Time.deltaTime;
            if (ambientGrowlTimer <= 0f)
            {
                ambientGrowlTimer = (currentState == MonsterState.Chase || currentState == MonsterState.Lunge)
                    ? Random.Range(3.2f, 6.2f)
                    : Random.Range(6.5f, 12.5f);
                if (!audioSource.isPlaying)
                {
                    audioSource.pitch = baseVoicePitch * Random.Range(0.90f, 1.12f);
                    float vol = (currentState == MonsterState.Chase || currentState == MonsterState.Lunge) ? 1.0f : 0.72f;
                    audioSource.PlayOneShot(roarClip, vol * IslandDemoMenuManager.SfxVolume);
                }
            }
        }

        ApplyGravity();
    }

    void ApplyGravity()
    {
        if (controller != null && controller.enabled && controller.gameObject.activeInHierarchy)
        {
            // Barqaror tortish kuchi:
            float grav = controller.isGrounded ? -4.5f : -15.0f;
            controller.Move(new Vector3(0f, grav, 0f) * Time.deltaTime);

            // Zombining oyoqlari yer ostiga kirib ketmasligini ta'minlash:
            if (cachedTerrain == null) cachedTerrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
            if (cachedTerrain != null)
            {
                float groundY = cachedTerrain.SampleHeight(transform.position) + cachedTerrain.transform.position.y;
                if (transform.position.y < groundY - 0.35f)
                {
                    Vector3 p = transform.position;
                    p.y = groundY + 0.02f;
                    transform.position = p;
                }
            }
        }
    }

    /// <summary>
    /// Silliq animatsiya ijrosi va oyoq sirpanmasligi uchun dinamik tezlik sinxronizatsiyasi:
    /// </summary>
    public void PlayAnimation(string stateName, float crossFade = 0.15f, float animSpeed = 1.0f)
    {
        if (animator == null) return;
        animator.speed = Mathf.Clamp(animSpeed, 0.55f, 1.85f);
        if (currentAnimState == stateName) return; // Allaqachon shu animatsiya ijro etilmoqda

        if (animator.HasState(0, Animator.StringToHash(stateName)))
        {
            currentAnimState = stateName;
            animator.CrossFade(stateName, crossFade);
        }
        else
        {
            // Zaxira animatsiyalar:
            if (stateName.Contains("Walk") && animator.HasState(0, Animator.StringToHash("Z_Walk_InPlace")))
            {
                currentAnimState = "Z_Walk_InPlace";
                animator.CrossFade("Z_Walk_InPlace", crossFade);
            }
            else if (stateName.Contains("Run") && animator.HasState(0, Animator.StringToHash("Z_Run_InPlace")))
            {
                currentAnimState = "Z_Run_InPlace";
                animator.CrossFade("Z_Run_InPlace", crossFade);
            }
            else if (animator.HasState(0, Animator.StringToHash("Z_Idle")))
            {
                currentAnimState = "Z_Idle";
                animator.CrossFade("Z_Idle", crossFade);
            }
        }
    }

    /// <summary>
    /// Daraxt va toshlarga urilib qotib qolmaslik uchun chap/o'ng sezgi nurlari bilan silliq aylanib o'tish:
    /// </summary>
    private Vector3 ApplyObstacleAvoidance(Vector3 desiredDir)
    {
        if (desiredDir.sqrMagnitude < 0.001f) return desiredDir;
        Vector3 dir = desiredDir.normalized;
        Vector3 origin = transform.position + Vector3.up * 0.95f;
        float probeDist = 2.15f;

        if (!Physics.Raycast(origin, dir, out RaycastHit centerHit, probeDist, ~0, QueryTriggerInteraction.Ignore))
        {
            return dir;
        }
        if (player != null && centerHit.transform.IsChildOf(player.transform)) return dir;
        if (centerHit.collider.GetComponentInParent<IslandMonsterAI>() != null) return dir;

        Vector3 leftDir = Quaternion.Euler(0f, -38f, 0f) * dir;
        Vector3 rightDir = Quaternion.Euler(0f, 38f, 0f) * dir;
        bool leftBlocked = Physics.Raycast(origin, leftDir, probeDist * 0.95f, ~0, QueryTriggerInteraction.Ignore);
        bool rightBlocked = Physics.Raycast(origin, rightDir, probeDist * 0.95f, ~0, QueryTriggerInteraction.Ignore);

        if (!leftBlocked && rightBlocked) return leftDir;
        if (!rightBlocked && leftBlocked) return rightDir;

        float side = (flankAngleOffset >= 0f) ? 55f : -55f;
        return (Quaternion.Euler(0f, side, 0f) * dir).normalized;
    }

    void HandlePatrol(float distToPlayer)
    {
        SetRenderersVisible(true);
        if (controller != null) controller.enabled = true;

        float activeDetect = isCursedZoneResident ? Mathf.Max(detectionRadius, 46f) : detectionRadius;
        if (distToPlayer <= activeDetect)
        {
            TriggerRoarAndChase();
            return;
        }

        stateTimer -= Time.deltaTime;

        if (isPatrolPausing)
        {
            currentMoveSpeed = Mathf.MoveTowards(currentMoveSpeed, 0f, 8f * Time.deltaTime);
            PlayAnimation("Z_Idle", 0.25f, 0.92f);
            if (stateTimer <= 0f)
            {
                isPatrolPausing = false;
                PickNewPatrolTarget();
            }
            return;
        }

        Vector3 dir = (patrolTarget - transform.position);
        dir.y = 0f;

        if (dir.magnitude <= 1.4f || stateTimer <= 0f)
        {
            isPatrolPausing = true;
            stateTimer = Random.Range(1.4f, 2.8f);
            currentMoveSpeed = 0f;
            PlayAnimation("Z_Idle", 0.25f, 0.95f);
        }
        else
        {
            Vector3 steeredDir = ApplyObstacleAvoidance(dir.normalized);
            Quaternion targetRot = Quaternion.LookRotation(steeredDir);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, 165f * Time.deltaTime);

            currentMoveSpeed = Mathf.MoveTowards(currentMoveSpeed, patrolSpeed, 5.5f * Time.deltaTime);
            MoveMonsterSafely(transform.forward * currentMoveSpeed * Time.deltaTime);
            float walkAnimSpeed = Mathf.Clamp(currentMoveSpeed / 1.55f, 0.80f, 1.32f);
            PlayAnimation(walkAnimName, 0.2f, walkAnimSpeed);
        }
    }

    void HandleChase(float distToPlayer)
    {
        SetRenderersVisible(true);
        if (controller != null) controller.enabled = true;

        // Zombilar Zonasi aholisi uzoqroqqacha quvlaydi, lekin o'z zonasidan juda uzoqqa ketib qolmaydi:
        float loseDist = isCursedZoneResident ? 70.0f : 58.0f;
        if (distToPlayer > loseDist)
        {
            currentState = MonsterState.Patrol;
            PlayAnimation(walkAnimName, 0.2f, 1.0f);
            PickNewPatrolTarget();
            return;
        }

        // Boshpana va uy xavfsizligi (Oqsoqol kulbasi):
        if (IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.houseTransform != null)
        {
            bool isPlayerInHouse = IslandHermitCamp.Instance.IsPlayerInsideHouse(player.transform.position);
            bool isMonsterInHouse = IslandHermitCamp.Instance.IsPointInsideHouse(transform.position);

            if (isMonsterInHouse)
            {
                Vector3 exitDir = (transform.position - IslandHermitCamp.Instance.houseTransform.position);
                exitDir.y = 0f;
                if (exitDir.sqrMagnitude < 0.1f) exitDir = IslandHermitCamp.Instance.houseTransform.forward;
                if (controller != null && controller.enabled && controller.gameObject.activeInHierarchy)
                {
                    controller.Move(exitDir.normalized * 5.2f * Time.deltaTime);
                }
                PlayAnimation(walkAnimName, 0.15f, 1.15f);
                return;
            }

            if (isPlayerInHouse)
            {
                float distToHouse = Vector3.Distance(transform.position, IslandHermitCamp.Instance.houseTransform.position);
                if (distToHouse <= 10.5f)
                {
                    Vector3 faceHouse = (IslandHermitCamp.Instance.houseTransform.position - transform.position);
                    faceHouse.y = 0f;
                    if (faceHouse.sqrMagnitude > 0.1f)
                    {
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(faceHouse.normalized), 140f * Time.deltaTime);
                    }
                    PlayAnimation("Z_Idle", 0.22f, 1.0f);
                    if (Time.time >= lastAttackTime + 2.5f)
                    {
                        lastAttackTime = Time.time;
                        TriggerAnimRoar();
                    }
                    return;
                }
            }
        }

        // O'yinchi qurgan uy himoyasi (devor, eshik va poydevor ichiga kirmaslik):
        IslandBaseBuildingSystem bld = IslandBaseBuildingSystem.Instance;
        if (bld != null && bld.IsPointInsidePlayerHouse(player.transform.position, 0.2f))
        {
            Vector3 toPlayer = player.transform.position - transform.position;
            toPlayer.y = 0f;
            Vector3 stepDir = toPlayer.sqrMagnitude > 0.01f ? toPlayer.normalized : transform.forward;
            if (bld.IsPointInsidePlayerHouse(transform.position, 1.35f) ||
                bld.IsPointInsidePlayerHouse(transform.position + stepDir * 1.1f, 0.65f))
            {
                if (toPlayer.sqrMagnitude > 0.05f)
                {
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(stepDir), 160f * Time.deltaTime);
                }
                PlayAnimation("Z_Idle", 0.22f, 1.0f);
                if (Time.time >= lastAttackTime + 2.2f)
                {
                    lastAttackTime = Time.time;
                    TriggerAnimRoar();
                }
                return;
            }
        }

        // Hujum masofasiga yetsa:
        if (distToPlayer <= attackDistance)
        {
            currentState = MonsterState.Attack;
            return;
        }

        // Vahshiy sakrab tashlanish (Feral Lunge) — FeralRunner va Stalker 3.3m..6.4m masofada tashlanadi!
        bool canLunge = (archetype == ZombieArchetype.FeralRunner || (archetype == ZombieArchetype.Stalker && isCursedZoneResident));
        if (canLunge && lungeCooldownTimer <= 0f && roarWindupTimer <= 0f && distToPlayer >= 3.2f && distToPlayer <= 6.4f)
        {
            StartFeralLunge();
            return;
        }

        // O'yinchiga qarab vahshiy tezlanish va silliq burilish:
        Vector3 targetDir = (player.transform.position - transform.position);
        targetDir.y = 0f;
        Vector3 baseDir = targetDir.normalized;

        if (distToPlayer > attackDistance + 1.6f && distToPlayer <= 20.0f)
        {
            float dynamicFlank = flankAngleOffset * Mathf.InverseLerp(attackDistance + 1.2f, 14f, distToPlayer);
            baseDir = Quaternion.Euler(0f, dynamicFlank, 0f) * baseDir;
        }

        // Bir-biriga urilib qotmaslik (Separation):
        Vector3 separation = Vector3.zero;
        int activeCount = AllActiveMonsters.Count;
        for (int i = 0; i < activeCount; i++)
        {
            var other = AllActiveMonsters[i];
            if (other == null || other == this || other.currentState == MonsterState.Dead) continue;
            Vector3 diff = transform.position - other.transform.position;
            diff.y = 0f;
            float d = diff.magnitude;
            if (d < 1.85f && d > 0.05f)
            {
                separation += (diff / d) * (1.85f - d);
            }
        }

        Vector3 combinedDir = (baseDir + separation * 1.25f).normalized;
        Vector3 moveDir = ApplyObstacleAvoidance(combinedDir);
        if (moveDir.sqrMagnitude > 0.01f)
        {
            float turnSpeed = (archetype == ZombieArchetype.FeralRunner) ? 280f : 220f;
            Quaternion targetRot = Quaternion.LookRotation(moveDir);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, turnSpeed * Time.deltaTime);

            float bloodMult = IslandSurvivalVitals.IsBloodMoonActive ? 1.22f : 1.0f;
            float closeBurst = (distToPlayer < 8.5f) ? 1.12f : 1.0f;
            float targetSpeed = chaseSpeed * bloodMult * closeBurst;
            if (roarWindupTimer > 0f) targetSpeed *= 0.42f; // Bo'kirib tashlanish oldidan kuch yig'ish

            currentMoveSpeed = Mathf.MoveTowards(currentMoveSpeed, targetSpeed, 14.0f * Time.deltaTime);
            MoveMonsterSafely(transform.forward * currentMoveSpeed * Time.deltaTime);

            float runAnimSpeed = Mathf.Clamp(currentMoveSpeed / 4.35f, 0.92f, 1.56f);
            PlayAnimation("Z_Run_InPlace", 0.14f, runAnimSpeed);
        }
    }

    private void StartFeralLunge()
    {
        currentState = MonsterState.Lunge;
        lungeTimer = 0.52f;
        lungeCooldownTimer = (archetype == ZombieArchetype.FeralRunner) ? Random.Range(4.2f, 6.0f) : Random.Range(6.5f, 9.0f);
        lungeHitDealt = false;

        Vector3 toP = (player != null) ? (player.transform.position - transform.position) : transform.forward;
        toP.y = 0f;
        lungeDirection = toP.sqrMagnitude > 0.01f ? toP.normalized : transform.forward;
        transform.rotation = Quaternion.LookRotation(lungeDirection);

        if (audioSource != null && (attackClip != null || roarClip != null))
        {
            audioSource.pitch = baseVoicePitch * Random.Range(1.10f, 1.26f);
            audioSource.PlayOneShot(attackClip != null ? attackClip : roarClip, 1.0f * IslandDemoMenuManager.SfxVolume);
        }
        PlayAnimation("Z_Attack", 0.07f, 1.32f);
    }

    private void HandleLunge(float distToPlayer)
    {
        lungeTimer -= Time.deltaTime;
        float burstFactor = Mathf.Lerp(0.55f, 1.92f, Mathf.Clamp01(lungeTimer / 0.52f));
        float lungeSpeed = chaseSpeed * burstFactor;
        currentMoveSpeed = lungeSpeed;

        if (player != null)
        {
            Vector3 toP = player.transform.position - transform.position;
            toP.y = 0f;
            if (toP.sqrMagnitude > 0.05f)
            {
                lungeDirection = Vector3.RotateTowards(lungeDirection, toP.normalized, 1.8f * Time.deltaTime, 0f).normalized;
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(lungeDirection), 360f * Time.deltaTime);
            }
        }

        MoveMonsterSafely(lungeDirection * lungeSpeed * Time.deltaTime);

        if (!lungeHitDealt && player != null && distToPlayer <= attackDistance + 0.55f)
        {
            lungeHitDealt = true;
            bool protectedInHouse = (IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.IsPlayerInsideHouse(player.transform.position))
                                 || (IslandBaseBuildingSystem.Instance != null && IslandBaseBuildingSystem.Instance.IsPointInsidePlayerHouse(player.transform.position, 0.1f));
            if (!protectedInHouse)
            {
                IslandSurvivalVitals.NotifyCombatEvent(1.0f);
                player.TakeDamage(Mathf.RoundToInt(attackDamage * 1.15f));
                player.TriggerEarthquakeShake(0.30f, 0.34f);
            }
        }

        if (lungeTimer <= 0f)
        {
            lastAttackTime = Time.time;
            currentState = (distToPlayer <= attackDistance + 0.6f) ? MonsterState.Attack : MonsterState.Chase;
        }
    }

    private void HandleStagger(float distToPlayer)
    {
        staggerTimer -= Time.deltaTime;
        float push = Mathf.Clamp01(staggerTimer / 0.28f) * 3.8f;
        MoveMonsterSafely(staggerKnockDir * push * Time.deltaTime);
        PlayAnimation("Z_Idle", 0.08f, 0.85f);

        if (staggerTimer <= 0f)
        {
            currentState = (distToPlayer <= attackDistance + 0.6f) ? MonsterState.Attack : MonsterState.Chase;
        }
    }

    void HandleAttack(float distToPlayer)
    {
        if (distToPlayer > attackDistance + 0.85f)
        {
            currentState = MonsterState.Chase;
            return;
        }

        // Hujum paytida yuzma-yuz turish va tirnoq urish vaqtida oldinga intilish:
        Vector3 dir = (player.transform.position - transform.position);
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir.normalized), 300f * Time.deltaTime);
        }

        if (attackMomentumTimer > 0f)
        {
            attackMomentumTimer -= Time.deltaTime;
            if (distToPlayer > 1.25f)
            {
                MoveMonsterSafely(transform.forward * (2.6f * Time.deltaTime));
            }
        }
        currentMoveSpeed = Mathf.MoveTowards(currentMoveSpeed, 0f, 12f * Time.deltaTime);

        float atkAnimSpeed = (archetype == ZombieArchetype.FeralRunner) ? 1.28f : (archetype == ZombieArchetype.AlphaBrute ? 0.94f : 1.12f);
        PlayAnimation("Z_Attack", 0.09f, atkAnimSpeed);

        if (Time.time >= lastAttackTime + attackCooldown)
        {
            lastAttackTime = Time.time;
            attackMomentumTimer = 0.28f;
            if (attackClip != null && audioSource != null)
            {
                audioSource.pitch = baseVoicePitch * Random.Range(0.92f, 1.12f);
                audioSource.PlayOneShot(attackClip, 1.0f * IslandDemoMenuManager.SfxVolume);
            }
            if (player != null && Vector3.Distance(transform.position, player.transform.position) <= attackDistance + 1.35f)
            {
                IslandSurvivalVitals.NotifyCombatEvent(0.96f);
            }
            float hitDelay = (archetype == ZombieArchetype.FeralRunner) ? 0.26f : 0.34f;
            StartCoroutine(DamagePlayerDelayed(hitDelay));
        }
    }

    IEnumerator DamagePlayerDelayed(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (currentState != MonsterState.Dead && currentState != MonsterState.Stagger && player != null)
        {
            if (IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.IsPlayerInsideHouse(player.transform.position)) yield break;
            if (IslandBaseBuildingSystem.Instance != null && IslandBaseBuildingSystem.Instance.IsPointInsidePlayerHouse(player.transform.position, 0.1f)) yield break;

            float dist = Vector3.Distance(transform.position, player.transform.position);
            if (dist <= attackDistance + 0.72f)
            {
                IslandSurvivalVitals.NotifyCombatEvent(1.0f);
                player.TakeDamage(attackDamage);
                float shakeAmp = (archetype == ZombieArchetype.AlphaBrute) ? 0.36f : 0.22f;
                player.TriggerEarthquakeShake(shakeAmp, 0.28f);
            }
        }
    }

    void TriggerRoarAndChase()
    {
        currentState = MonsterState.Chase;
        if (!hasRoared)
        {
            hasRoared = true;
            roarWindupTimer = 0.32f;
            TriggerAnimRoar();
            if (roarClip != null && audioSource != null)
            {
                audioSource.pitch = baseVoicePitch * Random.Range(0.94f, 1.08f);
                audioSource.PlayOneShot(roarClip, 1.0f * IslandDemoMenuManager.SfxVolume);
            }
            if (player != null)
            {
                float d = Vector3.Distance(transform.position, player.transform.position);
                if (d <= 22f)
                {
                    float screamShake = (archetype == ZombieArchetype.AlphaBrute) ? 0.28f : 0.11f;
                    player.TriggerEarthquakeShake(screamShake, (archetype == ZombieArchetype.AlphaBrute) ? 0.44f : 0.20f);
                }

                if (archetype == ZombieArchetype.AlphaBrute)
                {
                    player.ShowNotification(Loc.T(
                        "<color=#FF2222>👹 <b>BAHAYBAT QONXO'R BO'KIRDI!</b> Qoching yoki olov bilan himoyalaning!</color>",
                        "<color=#FF2222>👹 <b>AN ALPHA BRUTE ROARED!</b> Run or defend with fire!</color>",
                        "<color=#FF2222>👹 <b>ГИГАНТСКИЙ МОНСТР ВЗРЕВЕЛ!</b> Бегите или защищайтесь огнём!</color>"
                    ), 3.4f);
                }
                else
                {
                    player.ShowNotification(Loc.T(
                        "<color=#FF4444>💀 Vahshiy zombi sizni payqadi va tashlanmoqda!</color>",
                        "<color=#FF4444>💀 A savage zombie spotted you and is charging!</color>",
                        "<color=#FF4444>💀 Дикий зомби заметил вас и бросается в атаку!</color>"
                    ), 2.8f);
                }
            }
        }
    }

    void FleeFromCampfire(Vector3 firePos)
    {
        currentState = MonsterState.FleeFromFire;
        fleeTimer = 1.6f;
        fleeDirection = (transform.position - firePos);
        fleeDirection.y = 0f;
        if (fleeDirection.magnitude < 0.1f) fleeDirection = -transform.forward;
        fleeDirection = fleeDirection.normalized;

        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(fleeDirection), 200f * Time.deltaTime);
        if (controller != null && controller.enabled && controller.gameObject.activeInHierarchy)
        {
            controller.Move(fleeDirection * patrolSpeed * 1.4f * Time.deltaTime);
        }
        PlayAnimation(walkAnimName, 0.15f);
    }

    void HandleFleeFromFire(float distToPlayer)
    {
        fleeTimer -= Time.deltaTime;

        if (fleeDirection.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(fleeDirection), 160f * Time.deltaTime);
            MoveMonsterSafely(transform.forward * patrolSpeed * 1.4f * Time.deltaTime);
            PlayAnimation(walkAnimName, 0.15f);
        }

        if (fleeTimer <= 0f)
        {
            currentState = (distToPlayer <= detectionRadius) ? MonsterState.Chase : MonsterState.Patrol;
        }
    }

    Campfire FindNearestCampfire()
    {
        var fires = Campfire.AllCampfires;
        Campfire nearest = null;
        float minDist = Mathf.Infinity;
        for (int i = 0; i < fires.Count; i++)
        {
            Campfire f = fires[i];
            if (f != null && f.isLit)
            {
                float d = Vector3.Distance(transform.position, f.transform.position);
                if (d < minDist)
                {
                    minDist = d;
                    nearest = f;
                }
            }
        }
        return nearest;
    }

    void PickNewPatrolTarget()
    {
        if (isCursedZoneResident && homeZoneCenter != Vector3.zero)
        {
            Vector2 rnd = Random.insideUnitCircle * Mathf.Max(14f, homeZoneRadius * 0.82f);
            patrolTarget = homeZoneCenter + new Vector3(rnd.x, 0f, rnd.y);
            stateTimer = Random.Range(4.0f, 7.5f);
            hasRoared = false;
            isPatrolPausing = false;
            return;
        }

        bool isNight = (DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight);
        if (isNight && player != null)
        {
            Vector3 toPlayer = (player.transform.position - transform.position).normalized;
            Vector2 lateral = Random.insideUnitCircle * 8.0f;
            patrolTarget = transform.position + toPlayer * Random.Range(10f, 20f) + new Vector3(lateral.x, 0f, lateral.y);
        }
        else
        {
            Vector2 circle = Random.insideUnitCircle * 12.0f;
            patrolTarget = transform.position + new Vector3(circle.x, 0f, circle.y);
        }
        stateTimer = Random.Range(4.5f, 8.0f);
        hasRoared = false;
        isPatrolPausing = false;
    }

    void TriggerAnimRoar()
    {
        PlayAnimation("Z_Attack", 0.08f, 1.15f);
    }

    void TriggerAnimDeath()
    {
        string deathState = (Random.value < 0.45f) ? "Z_FallingForward" : "Z_FallingBack";
        PlayAnimation(deathState, 0.10f, 1.0f);
    }

    void HandleHeadlessFrenzy()
    {
        headlessFrenzyTimer -= Time.deltaTime;
        headlessPuddleTimer -= Time.deltaTime;

        if (headlessPuddleTimer <= 0f)
        {
            headlessPuddleTimer = 0.35f;
            IslandGoreSystem.SpawnBloodSpray(transform.position + Vector3.up * 1.5f, Vector3.down, 8);
        }

        if (player != null)
        {
            Vector3 dir = (player.transform.position - transform.position);
            dir.y = 0f;
            if (dir.magnitude > 0.1f)
            {
                Vector3 zigzagDir = Quaternion.Euler(0f, Mathf.Sin(Time.time * 7f) * 25f, 0f) * dir.normalized;
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(zigzagDir), 160f * Time.deltaTime);
                MoveMonsterSafely(transform.forward * chaseSpeed * 1.15f * Time.deltaTime);
                PlayAnimation("Z_Run_InPlace", 0.12f);
            }

            float dist = Vector3.Distance(transform.position, player.transform.position);
            if (dist <= attackDistance + 0.6f && Time.time >= lastAttackTime + 0.75f)
            {
                lastAttackTime = Time.time;
                PlayAnimation("Z_Attack", 0.08f);
                StartCoroutine(DamagePlayerDelayed(0.3f));
            }
        }

        if (headlessFrenzyTimer <= 0f)
        {
            Die();
        }
    }

    private bool IsAllowedActiveInDaytime()
    {
        if (isCursedZoneResident) return true;
        int aliveIndex = 0;
        for (int i = 0; i < AllActiveMonsters.Count; i++)
        {
            IslandMonsterAI m = AllActiveMonsters[i];
            if (m == null || m.currentState == MonsterState.Dead || m.isCursedZoneResident) continue;
            if (m == this) return aliveIndex < 2;
            aliveIndex++;
            if (aliveIndex >= 2) return false;
        }
        return false;
    }

    void HandleDaytimeDormancy(float distToPlayer)
    {
        currentState = MonsterState.Patrol;
        PlayAnimation("Z_Idle", 0.25f);

        SetRenderersVisible(false);
        if (controller != null) controller.enabled = false;
        UpdateApproachVisibilityGlow(999f, false);
    }

    BodyPart DetectHitPart(Vector3 hitPoint)
    {
        Vector3 local = transform.InverseTransformPoint(hitPoint);

        if (local.y >= 1.42f || (headBone != null && Vector3.Distance(hitPoint, headBone.position) < 0.45f))
        {
            return BodyPart.Head;
        }
        if (local.y <= 0.90f)
        {
            return (local.x < 0f) ? BodyPart.LeftLeg : BodyPart.RightLeg;
        }
        if (local.x < -0.18f || (leftArmBone != null && Vector3.Distance(hitPoint, leftArmBone.position) < 0.45f))
        {
            return BodyPart.LeftArm;
        }
        if (local.x > 0.18f || (rightArmBone != null && Vector3.Distance(hitPoint, rightArmBone.position) < 0.45f))
        {
            return BodyPart.RightArm;
        }
        return BodyPart.Torso;
    }

    public void TakeDamage(int damage)
    {
        TakeDamage(damage, transform.position + Vector3.up * 1.1f, Vector3.up);
    }

    public void TakeDamage(int damage, Vector3 hitPoint, Vector3 hitNormal)
    {
        if (!IsActiveAndVisible) return;
        lastDamagedTime = Time.time;

        ApplyBloodMaterials();
        IslandGoreSystem.SpawnBloodSpray(hitPoint, hitNormal, 32);

        BodyPart part = DetectHitPart(hitPoint);
        int finalDamage = damage;

        switch (part)
        {
            case BodyPart.Head:
                if (!isSeveredHead)
                {
                    currentHeadHits++;
                    finalDamage = 35;
                    if (currentHeadHits >= headHitsRequired)
                    {
                        SeverHead(hitPoint, hitNormal);
                    }
                    else
                    {
                        if (decapitateClip != null && audioSource != null) audioSource.PlayOneShot(decapitateClip, 0.7f * IslandDemoMenuManager.SfxVolume);
                        if (hurtClip != null && audioSource != null) audioSource.PlayOneShot(hurtClip, 1.0f * IslandDemoMenuManager.SfxVolume);
                        if (player != null)
                        {
                            player.ShowNotification(Loc.T(
                                $"<color=#FF5555>🩸 Kallasiga qattiq zarba! ({currentHeadHits}/{headHitsRequired})</color>",
                                $"<color=#FF5555>🩸 Heavy headshot! ({currentHeadHits}/{headHitsRequired})</color>",
                                $"<color=#FF5555>🩸 Сильный удар в голову! ({currentHeadHits}/{headHitsRequired})</color>"
                            ), 1.8f);
                        }
                    }
                }
                else
                {
                    finalDamage = 45;
                }
                break;

            case BodyPart.LeftArm:
                if (!isLeftArmInjured)
                {
                    isLeftArmInjured = true;
                    if (leftArmBone != null) ScaleBoneTree(leftArmBone, Vector3.zero);
                    IslandGoreSystem.SpawnSeveredLimb(hitPoint, hitNormal, BodyPart.LeftArm);
                }
                break;

            case BodyPart.RightArm:
                if (!isRightArmInjured)
                {
                    isRightArmInjured = true;
                    if (rightArmBone != null) ScaleBoneTree(rightArmBone, Vector3.zero);
                    IslandGoreSystem.SpawnSeveredLimb(hitPoint, hitNormal, BodyPart.RightArm);
                }
                break;

            case BodyPart.LeftLeg:
            case BodyPart.RightLeg:
                finalDamage = 25;
                patrolSpeed *= 0.75f;
                chaseSpeed *= 0.8f;
                walkAnimName = "Z_Walk1_InPlace"; // Oqsoqlanishga o'tish
                break;
        }

        currentHealth -= finalDamage;

        if (currentHealth <= 0 && currentState != MonsterState.HeadlessFrenzy)
        {
            Die();
        }
        else
        {
            if (hurtClip != null && audioSource != null)
            {
                audioSource.pitch = baseVoicePitch * Random.Range(0.92f, 1.14f);
                audioSource.PlayOneShot(hurtClip, 0.92f * IslandDemoMenuManager.SfxVolume);
            }

            // Zarba yeganda jonli dovdirash va orqaga siltanish (AlphaBrute ga kamroq ta'sir qiladi):
            bool canStagger = (currentState != MonsterState.HeadlessFrenzy)
                           && (Time.time >= lastStaggerTime + (archetype == ZombieArchetype.AlphaBrute ? 2.4f : 1.05f));
            if (canStagger)
            {
                lastStaggerTime = Time.time;
                staggerTimer = (archetype == ZombieArchetype.AlphaBrute) ? 0.18f : 0.28f;
                Vector3 away = (player != null) ? (transform.position - player.transform.position) : -transform.forward;
                away.y = 0f;
                staggerKnockDir = away.sqrMagnitude > 0.01f ? away.normalized : -transform.forward;
                headTwitchOffset = Random.Range(-34f, 34f);
                currentState = MonsterState.Stagger;
            }
            else if (currentState != MonsterState.Chase && currentState != MonsterState.Lunge && currentState != MonsterState.HeadlessFrenzy)
            {
                TriggerRoarAndChase();
            }
        }
    }

    void SeverHead(Vector3 hitPoint, Vector3 hitNormal)
    {
        if (isSeveredHead) return;
        isSeveredHead = true;

        if (headBone != null) ScaleBoneTree(headBone, Vector3.zero);
        if (eyeRenderer != null) eyeRenderer.enabled = false;
        if (teethRenderer != null) teethRenderer.enabled = false;
        SetGlowingEyesVisible(false);

        IslandGoreSystem.SpawnSeveredHead(hitPoint, -hitNormal);
        IslandGoreSystem.SpawnBloodPuddle(transform.position);

        currentState = MonsterState.HeadlessFrenzy;
        headlessFrenzyTimer = 3.5f;
        chaseSpeed = 4.8f;

        if (player != null)
        {
            player.ShowNotification(Loc.T(
                "<color=#FF2222><b>💀 BOSHI CHOPILDI! Qon favvorasi otilib, boshsiz zombi jazavada quvlamoqda!</b></color>",
                "<color=#FF2222><b>💀 DECAPITATED! The headless zombie is charging in blood frenzy!</b></color>",
                "<color=#FF2222><b>💀 ОБЕЗГЛАВЛЕН! Безголовый зомби несётся в ярости!</b></color>"
            ), 4.0f);
        }
    }

    void ScaleBoneTree(Transform rootBone, Vector3 scale)
    {
        if (rootBone == null) return;
        rootBone.localScale = scale;
        foreach (Transform child in rootBone.GetComponentsInChildren<Transform>(true))
        {
            child.localScale = scale;
        }
    }

    void LateUpdate()
    {
        if (isSeveredHead)
        {
            if (bodyRenderer != null && bodyRenderer.materials.Length >= 3 && bodyRenderer.materials[2] != IslandGoreSystem.GetInvisibleMaterial())
            {
                Material[] mats = bodyRenderer.materials;
                mats[2] = IslandGoreSystem.GetInvisibleMaterial();
                bodyRenderer.materials = mats;
            }
            if (eyeRenderer != null && eyeRenderer.enabled) eyeRenderer.enabled = false;
            if (teethRenderer != null && teethRenderer.enabled) teethRenderer.enabled = false;
            SetGlowingEyesVisible(false);
            if (headBone != null) ScaleBoneTree(headBone, Vector3.zero);
            return;
        }

        if (currentState == MonsterState.Dead || !renderersVisible) return;

        // Protsedural dahshat qatlami (Animator ustiga tabiiy yirtqich harakatlar qo'shiladi):
        float dt = Time.deltaTime;
        bool aggressive = (currentState == MonsterState.Chase || currentState == MonsterState.Lunge || currentState == MonsterState.Attack);

        // 1. Bukchaygan yirtqich umurtqa (Feral Sprint Hunch + predator sway):
        float targetHunch = 0f;
        if (currentState == MonsterState.Lunge) targetHunch = 24f;
        else if (currentState == MonsterState.Chase) targetHunch = (archetype == ZombieArchetype.FeralRunner) ? 19f : 12f;
        else if (currentState == MonsterState.Patrol) targetHunch = 6f;
        else if (currentState == MonsterState.Stagger) targetHunch = -16f;
        else if (roarWindupTimer > 0f) targetHunch = -14f;

        currentSpineHunch = Mathf.MoveTowards(currentSpineHunch, targetHunch, 95f * dt);
        if (spineBone != null && Mathf.Abs(currentSpineHunch) > 0.25f)
        {
            float sway = aggressive ? Mathf.Sin(Time.time * 9.5f + animPhaseOffset) * 5.5f : Mathf.Sin(Time.time * 2.2f + animPhaseOffset) * 2.0f;
            spineBone.localRotation *= Quaternion.Euler(currentSpineHunch, 0f, sway);
        }

        // 2. Qo'rqinchli bosh qiyshayishi, keskin siltanishlar (twitch) va o'yinchiga tikilish:
        if (headBone != null)
        {
            headTwitchTimer -= dt;
            if (headTwitchTimer <= 0f)
            {
                headTwitchTimer = aggressive ? Random.Range(0.75f, 1.9f) : Random.Range(1.6f, 4.2f);
                headTwitchOffset = Random.Range(-24f, 24f);
            }
            headTwitchOffset = Mathf.MoveTowards(headTwitchOffset, 0f, 65f * dt);

            float tiltZ = headTiltBase * (aggressive ? 0.55f : 1.0f) + headTwitchOffset;
            float pitchX = (roarWindupTimer > 0f) ? -28f : (currentState == MonsterState.Stagger ? -22f : 0f);
            float yawY = aggressive ? Mathf.Sin(Time.time * 13f + animPhaseOffset) * 4.5f : Mathf.Sin(Time.time * 1.4f + animPhaseOffset) * 9.0f;
            headBone.localRotation *= Quaternion.Euler(pitchX, yawY, tiltZ);
        }
    }

    private void SetupGlowingHorrorEyes()
    {
        if (isSeveredHead) return;
        Shader unlit = IslandAssetRegistry.TryGetShader("Universal Render Pipeline/Unlit")
                    ?? Shader.Find("Universal Render Pipeline/Unlit")
                    ?? Shader.Find("Unlit/Color");
        if (unlit == null) return;

        if (sharedGlowingEyeMat == null)
        {
            sharedGlowingEyeMat = new Material(unlit);
            sharedGlowingEyeMat.color = new Color(2.4f, 0.22f, 0.08f, 1f);
            if (sharedGlowingEyeMat.HasProperty("_BaseColor"))
                sharedGlowingEyeMat.SetColor("_BaseColor", new Color(2.4f, 0.22f, 0.08f, 1f));
        }
        if (sharedAlphaEyeMat == null)
        {
            sharedAlphaEyeMat = new Material(unlit);
            sharedAlphaEyeMat.color = new Color(3.0f, 0.08f, 0.04f, 1f);
            if (sharedAlphaEyeMat.HasProperty("_BaseColor"))
                sharedAlphaEyeMat.SetColor("_BaseColor", new Color(3.0f, 0.08f, 0.04f, 1f));
        }

        Material chosenEyeMat = (archetype == ZombieArchetype.AlphaBrute) ? sharedAlphaEyeMat : sharedGlowingEyeMat;

        if (eyeRenderer != null)
        {
            Material[] ems = eyeRenderer.materials;
            for (int i = 0; i < ems.Length; i++)
            {
                if (ems[i] == null) continue;
                ems[i].EnableKeyword("_EMISSION");
                if (ems[i].HasProperty(EmissionColorProp))
                {
                    ems[i].SetColor(EmissionColorProp, (archetype == ZombieArchetype.AlphaBrute)
                        ? new Color(2.6f, 0.14f, 0.06f)
                        : new Color(1.9f, 0.24f, 0.08f));
                }
            }
            eyeRenderer.materials = ems;
        }

        // Tumanda va qorong'uda chaqnab ko'rinadigan juft qizil ko'z chiroqlari:
        if (!isBookHeadModel && headBone != null)
        {
            glowingEyeOrbs.Clear();
            float eyeScale = (archetype == ZombieArchetype.AlphaBrute) ? 0.032f : 0.025f;
            Vector3[] offsets = { new Vector3(-0.040f, 0.075f, 0.105f), new Vector3(0.040f, 0.075f, 0.105f) };
            for (int i = 0; i < offsets.Length; i++)
            {
                GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                orb.name = i == 0 ? "HorrorEye_L" : "HorrorEye_R";
                orb.transform.SetParent(headBone, false);
                orb.transform.localPosition = offsets[i];
                orb.transform.localScale = Vector3.one * eyeScale;
                Destroy(orb.GetComponent<Collider>());
                Renderer r = orb.GetComponent<Renderer>();
                r.sharedMaterial = chosenEyeMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                glowingEyeOrbs.Add(r);
            }
        }
    }

    private void SetGlowingEyesVisible(bool visible)
    {
        for (int i = 0; i < glowingEyeOrbs.Count; i++)
        {
            if (glowingEyeOrbs[i] != null) glowingEyeOrbs[i].enabled = visible;
        }
    }

    void ApplyBloodMaterials()
    {
        if (hasAppliedBloodMaterials) return;
        hasAppliedBloodMaterials = true;

        if (isBookHeadModel && bodyRenderer != null)
        {
            Material b1 = IslandAssetRegistry.Load<Material>("Assets/BookHeadMonster/URP/Materials/M_BookHeadMonster_withBlood_part_1.mat");
            Material b2 = IslandAssetRegistry.Load<Material>("Assets/BookHeadMonster/URP/Materials/M_BookHeadMonster_withBlood_part_2.mat");
            Material b3 = IslandAssetRegistry.Load<Material>("Assets/BookHeadMonster/URP/Materials/M_BookHeadMonster_withBlood_part_3.mat");
            Material[] cur = bodyRenderer.materials;
            if (cur != null && cur.Length >= 3 && b1 != null && b2 != null && b3 != null)
            {
                cur[0] = new Material(b1);
                cur[1] = new Material(b2);
                cur[2] = new Material(b3);
                bodyRenderer.materials = cur;
                return;
            }
        }

        // Oddiy zombilarga qonli qoramtir-qizil tus va ho'l yaltirash berish:
        if (bodyRenderer != null)
        {
            Material[] mats = bodyRenderer.materials;
            Color bloodTint = (archetype == ZombieArchetype.AlphaBrute)
                ? new Color(0.56f, 0.16f, 0.14f)
                : new Color(0.72f, 0.36f, 0.32f);
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                Color baseCol = mats[i].HasProperty("_BaseColor") ? mats[i].GetColor("_BaseColor") : mats[i].color;
                Color tinted = Color.Lerp(baseCol, bloodTint, 0.45f);
                if (mats[i].HasProperty("_BaseColor")) mats[i].SetColor("_BaseColor", tinted);
                mats[i].color = tinted;
                if (mats[i].HasProperty("_Smoothness")) mats[i].SetFloat("_Smoothness", 0.50f);
            }
            bodyRenderer.materials = mats;
        }
    }

    void SetRenderersVisible(bool visible)
    {
        if (renderersVisible == visible) return;
        renderersVisible = visible;
        if (cachedRenderers == null) cachedRenderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            if (cachedRenderers[i] != null) cachedRenderers[i].enabled = visible;
        }
    }

    public void KillByTitan(Vector3 titanPos)
    {
        if (currentState == MonsterState.Dead) return;
        currentState = MonsterState.Dead;
        currentHealth = 0;
        SetGlowingEyesVisible(false);
        UpdateApproachVisibilityGlow(999f, false);

        TriggerAnimDeath();
        if (deathClip != null && audioSource != null) audioSource.PlayOneShot(deathClip, 0.9f * IslandDemoMenuManager.SfxVolume);
        if (controller != null) controller.enabled = false;

        Vector3 flingDir = (transform.position - titanPos);
        flingDir.y = 0f;
        if (flingDir.sqrMagnitude < 0.01f) flingDir = transform.forward;
        flingDir.Normalize();

        IslandGoreSystem.SpawnBloodSpray(transform.position + Vector3.up * 1.1f, flingDir + Vector3.up * 0.6f, 36);
        IslandGoreSystem.SpawnBloodPuddle(transform.position);
        Destroy(gameObject, 6.0f);
    }

    void Die()
    {
        currentState = MonsterState.Dead;
        currentHealth = 0;
        SetGlowingEyesVisible(false);
        UpdateApproachVisibilityGlow(999f, false);

        TriggerAnimDeath();
        if (deathClip != null && audioSource != null) audioSource.PlayOneShot(deathClip, 1.0f * IslandDemoMenuManager.SfxVolume);
        if (controller != null) controller.enabled = false;

        float distToP = (player != null) ? Vector3.Distance(transform.position, player.transform.position) : 999f;
        bool playerNearby = (distToP <= 24f);
        bool playerAssisted = (Time.time - lastDamagedTime < 7.0f);

        // Faqat o'yinchi yaqinida bo'lsa yoki zarba bergan bo'lsa mukofot va xabar beriladi:
        if (player != null && (playerNearby || playerAssisted))
        {
            player.monstersDefeated++;
            string bonus = "";
            if (Random.value < 0.45f)
            {
                player.healingHerbs++;
                bonus = Loc.T(" (+1 🌿 Malham!)", " (+1 🌿 Herb!)", " (+1 🌿 Трава!)");
            }
            else
            {
                player.woodCount++;
                bonus = Loc.T(" (+1 🪵 Yog'och!)", " (+1 🪵 Wood!)", " (+1 🪵 Дерево!)");
            }
            player.ShowNotification(Loc.T(
                $"<color=#7CFC00>🏆 <b>OROL VAHSHIYSI YENGILDI!</b> ({player.monstersDefeated} ta){bonus}</color>",
                $"<color=#7CFC00>🏆 <b>ISLAND BEAST SLAIN!</b> ({player.monstersDefeated}){bonus}</color>",
                $"<color=#7CFC00>🏆 <b>ЧУДОВИЩЕ ОСТРОВА ПОВЕРЖЕНО!</b> ({player.monstersDefeated}){bonus}</color>"
            ), 4.0f);
        }

        IslandGoreSystem.SpawnBloodSpray(transform.position + Vector3.up * 0.5f, Vector3.up, 28);
        Destroy(gameObject, 8.0f);
    }

    private void MoveMonsterSafely(Vector3 motion)
    {
        if (controller == null || !controller.enabled || !controller.gameObject.activeInHierarchy) return;
        Vector3 flatDir = new Vector3(motion.x, 0f, motion.z);
        if (flatDir.sqrMagnitude > 0.00001f && IslandBaseBuildingSystem.Instance != null)
        {
            Vector3 probePos = transform.position + flatDir.normalized * 0.9f;
            if (IslandBaseBuildingSystem.Instance.IsPointInsidePlayerHouse(probePos, 0.55f))
            {
                return;
            }
        }
        controller.Move(motion);
    }

    private bool PushOutOfPlayerHouseIfInside()
    {
        IslandBaseBuildingSystem bld = IslandBaseBuildingSystem.Instance;
        if (bld == null || controller == null || !controller.enabled || !controller.gameObject.activeInHierarchy) return false;
        if (!bld.IsPointInsidePlayerHouse(transform.position, 0.35f)) return false;

        if (currentState == MonsterState.Attack) currentState = MonsterState.Chase;
        if (bld.TryGetHousePushOutDirection(transform.position, out Vector3 pushDir))
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(pushDir), 220f * Time.deltaTime);
            controller.Move(pushDir * 6.5f * Time.deltaTime);
            PlayAnimation(walkAnimName, 0.15f);
        }
        return true;
    }

    private void SetupApproachVisibilityGlow()
    {
        glowBodyMats.Clear();
        if (cachedRenderers != null)
        {
            for (int i = 0; i < cachedRenderers.Length; i++)
            {
                Renderer r = cachedRenderers[i];
                if (r == null) continue;
                Material[] mats = r.materials;
                for (int j = 0; j < mats.Length; j++)
                {
                    if (mats[j] != null) glowBodyMats.Add(mats[j]);
                }
            }
        }

        GameObject lightObj = new GameObject("Monster_Eye_Glow");
        lightObj.transform.SetParent(transform, false);
        lightObj.transform.localPosition = new Vector3(0f, 1.50f, 0.25f);
        approachGlowLight = lightObj.AddComponent<Light>();
        approachGlowLight.type = LightType.Point;
        approachGlowLight.shadows = LightShadows.None;
        approachGlowLight.range = 6.0f;
        approachGlowLight.intensity = 0f;
        approachGlowLight.color = new Color(0.92f, 0.32f, 0.20f);
        approachGlowLight.enabled = false;
    }

    private void UpdateApproachVisibilityGlow(float distToPlayer, bool isNight)
    {
        bool activeGlow = isNight && currentState != MonsterState.Dead && distToPlayer <= 36f;

        if (!activeGlow)
        {
            if (approachGlowLight != null && approachGlowLight.enabled)
            {
                approachGlowLight.intensity = 0f;
                approachGlowLight.enabled = false;
            }
            SetBodyEmission(Color.black);
            return;
        }

        float prox = 1f - Mathf.InverseLerp(4f, 36f, distToPlayer);
        float pulse = 0.88f + 0.12f * Mathf.Sin(Time.time * 4.5f + flankAngleOffset);
        bool isBloodMoon = IslandSurvivalVitals.IsBloodMoonActive;

        if (approachGlowLight != null)
        {
            bool enableLight = distToPlayer <= 30f;
            if (approachGlowLight.enabled != enableLight) approachGlowLight.enabled = enableLight;
            if (enableLight)
            {
                float maxInt = (currentState == MonsterState.Chase || currentState == MonsterState.Attack) ? 2.4f : 1.7f;
                approachGlowLight.intensity = Mathf.Lerp(0.65f, maxInt, prox) * pulse;
                approachGlowLight.color = isBloodMoon
                    ? new Color(1.0f, 0.18f, 0.14f)
                    : new Color(0.92f, 0.32f, 0.20f);
            }
        }

        Color baseEm = isBloodMoon ? new Color(0.28f, 0.08f, 0.07f) : new Color(0.22f, 0.11f, 0.09f);
        SetBodyEmission(baseEm * Mathf.Lerp(0.45f, 1.0f, prox) * pulse);
    }

    private void SetBodyEmission(Color emCol)
    {
        bool hasEm = emCol.maxColorComponent > 0.001f;
        for (int i = 0; i < glowBodyMats.Count; i++)
        {
            Material m = glowBodyMats[i];
            if (m == null) continue;
            if (hasEm) m.EnableKeyword("_EMISSION");
            else m.DisableKeyword("_EMISSION");
            if (m.HasProperty(EmissionColorProp)) m.SetColor(EmissionColorProp, emCol);
        }
    }

    void OnGUI()
    {
        if (IslandZombieHorrorZone.IsCinemaHudHidden) return;
        if (!IsActiveAndVisible || currentHealth >= maxHealth) return;
        if (cachedMainCam == null) cachedMainCam = Camera.main;
        if (cachedMainCam == null) return;

        Vector3 headPos = transform.position + Vector3.up * (isSeveredHead ? 1.6f : 2.3f);
        Vector3 toHead = headPos - cachedMainCam.transform.position;
        float dist = toHead.magnitude;
        if (dist > 18f) return;

        bool isRecentlyDamaged = (Time.time - lastDamagedTime < 4.0f);
        bool isLookedAt = (Vector3.Angle(cachedMainCam.transform.forward, toHead) < 9.0f && dist < 12.0f);
        if (!isRecentlyDamaged && !isLookedAt) return;

        Vector3 screenPos = cachedMainCam.WorldToScreenPoint(headPos);
        if (screenPos.z > 0f && screenPos.z < 18f)
        {
            float w = 110f;
            float h = 8f;
            float x = screenPos.x - w * 0.5f;
            float y = Screen.height - screenPos.y;

            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(new Rect(x - 2, y - 2, w + 4, h + 4), Texture2D.whiteTexture);

            GUI.color = isSeveredHead ? new Color(1f, 0.15f, 0.15f, 0.9f) : new Color(0.9f, 0.15f, 0.15f, 0.85f);
            float hpPct = Mathf.Clamp01((float)currentHealth / maxHealth);
            GUI.DrawTexture(new Rect(x, y, w * hpPct, h), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}
