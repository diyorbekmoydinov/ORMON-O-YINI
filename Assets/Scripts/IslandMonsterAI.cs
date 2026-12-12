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
    public enum MonsterState { Idle, Patrol, Chase, Attack, FleeFromFire, HeadlessFrenzy, Dead }
    public enum BodyPart { Head, LeftArm, RightArm, LeftLeg, RightLeg, Torso }

    [Header("Holat va Xususiyatlar")]
    public MonsterState currentState = MonsterState.Patrol;
    public int maxHealth = 200;
    public int currentHealth = 200;
    public float patrolSpeed = 1.75f; // Tabiiy odamdek qadam tashlash tezligi
    public float chaseSpeed = 4.85f;  // Tabiiy insoniy quvish yugurishi
    public float detectionRadius = 36.0f;
    public float attackDistance = 1.9f;
    public int attackDamage = 20;
    public float attackCooldown = 1.35f;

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
    private static readonly int EmissionColorProp = Shader.PropertyToID("_EmissionColor");
    private Camera cachedMainCam;

    // Mustaqil to'da va qochish parametrlari:
    public static List<IslandMonsterAI> AllActiveMonsters = new List<IslandMonsterAI>();
    public float flankAngleOffset = 0f;
    private float fleeTimer = 0f;
    private Vector3 fleeDirection = Vector3.forward;

    // Harakat va vaqt parametrlari:
    private Vector3 patrolTarget;
    private float stateTimer = 0f;
    private bool isPatrolPausing = false;
    private float lastAttackTime = -10f;
    private float lastDamagedTime = -99f;
    private float ambientGrowlTimer = 0f;
    private bool hasRoared = false;
    private float headlessFrenzyTimer = 0f;
    private float headlessPuddleTimer = 0f;

    // Animatsiya holati nazorati (har freymda CrossFade chaqirib qotib qolmasligi uchun):
    private string currentAnimState = "";
    private string walkAnimName = "Z_Walk_InPlace";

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

    void Start()
    {
        flankAngleOffset = Random.Range(-65f, 65f);

        // Har bir zombining o'ziga xos insoniy yurish uslubi (Shuffling vs Limping):
        int monsterVariant = Random.Range(0, 3);
        if (monsterVariant == 0)
        {
            walkAnimName = "Z_Walk_InPlace"; // Oddiy zombi qadamlari
            patrolSpeed = 1.70f;
            chaseSpeed = 4.80f;
        }
        else if (monsterVariant == 1)
        {
            walkAnimName = "Z_Walk1_InPlace"; // Oqsoqlanib sudrab yurish (creepy limp)
            patrolSpeed = 1.55f;
            chaseSpeed = 4.50f;
        }
        else
        {
            walkAnimName = "Z_Walk_InPlace";
            patrolSpeed = 1.85f;
            chaseSpeed = 5.20f;
        }

        animator = GetComponent<Animator>();
        if (animator == null) animator = gameObject.AddComponent<Animator>();

        // Root Motion CharacterController bilan to'qnashmasligi uchun o'chiriladi:
        animator.applyRootMotion = false;

        controller = GetComponent<CharacterController>();
        if (controller == null) controller = gameObject.AddComponent<CharacterController>();
        controller.height = 1.85f;
        controller.radius = 0.35f;
        controller.center = new Vector3(0f, 0.92f, 0f);

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
        }
        audioSource.spatialBlend = 1.0f; // To'liq 3D fazoviy ovoz (uzoqlashganda tabiiy ravishda so'nadi)
        audioSource.minDistance = 6.0f;
        audioSource.maxDistance = 45.0f;
        audioSource.volume = 1.0f;
        audioSource.dopplerLevel = 0f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        ambientGrowlTimer = Random.Range(3.0f, 9.0f);

        // Resurslardan ovoz va animatsiyalarni yuklash:
        LoadAudioClips();
        SetupAnimator();

        // URP shaderlarini to'g'rilash:
        FixRenderersForURP(gameObject);

        // Model skelet suyaklarini topish:
        CacheBonesAndRenderers();

        player = FirstPersonPlayerController.Instance ?? FindAnyObjectByType<FirstPersonPlayerController>();
        cachedTerrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        PickNewPatrolTarget();

        // Rendererlarni kesh qilish:
        cachedRenderers = GetComponentsInChildren<Renderer>(true);

        // Tunda yaqinlashayotganda ko'zga tashlanuvchi mayin nur va ko'z chaqnashi:
        SetupApproachVisibilityGlow();

        // Boshlang'ich yurish animatsiyasi:
        PlayAnimation(walkAnimName, 0.2f);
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
        float distToPlayer = (player != null) ? Vector3.Distance(transform.position, player.transform.position) : 999f;
        UpdateApproachVisibilityGlow(distToPlayer, isNight);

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

        if (player == null) return;

        // 2. Olovdan qo'rqish (Campfire & Torch):
        if (player.isHoldingTorch && distToPlayer <= 2.2f && torchHesitationTimer <= 0f)
        {
            torchHesitationTimer = 1.6f;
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

        // 2.3. Kunduzgi holat: dastlabki 2 ta tirik zombi kunduzi ham ko'rinib yuradi, qolganlari tunda chiqadi:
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

            case MonsterState.Attack:
                HandleAttack(distToPlayer);
                break;

            case MonsterState.FleeFromFire:
                HandleFleeFromFire(distToPlayer);
                break;
        }

        // 4. Tungi jonli zombi hirillashi / bo'kirish ovozlari (yaqin masofada vaqti-vaqti bilan):
        if (distToPlayer <= 30.0f && audioSource != null && roarClip != null)
        {
            ambientGrowlTimer -= Time.deltaTime;
            if (ambientGrowlTimer <= 0f)
            {
                ambientGrowlTimer = (currentState == MonsterState.Chase)
                    ? Random.Range(4.5f, 8.0f)
                    : Random.Range(8.0f, 15.0f);
                if (!audioSource.isPlaying)
                {
                    audioSource.pitch = Random.Range(0.84f, 1.16f);
                    audioSource.PlayOneShot(roarClip, (currentState == MonsterState.Chase ? 0.95f : 0.65f) * IslandDemoMenuManager.SfxVolume);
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
    /// Silliq animatsiya ijrosi (Har freymda CrossFade chaqirishdan saqlaydi):
    /// </summary>
    public void PlayAnimation(string stateName, float crossFade = 0.15f)
    {
        if (animator == null) return;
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

    void HandlePatrol(float distToPlayer)
    {
        // Tunda renderlarni yoqish:
        SetRenderersVisible(true);
        if (controller != null) controller.enabled = true;

        // Tunda o'yinchi yaqinlashsa (25-30 metr) darhol yugurib quvlaydi:
        if (distToPlayer <= detectionRadius)
        {
            TriggerRoarAndChase();
            return;
        }

        stateTimer -= Time.deltaTime;

        // Odamdek tabiiy patrullash: Bir oz yuradi, so'ng to'xtab atrofga qaraydi:
        if (isPatrolPausing)
        {
            PlayAnimation("Z_Idle", 0.25f);
            if (stateTimer <= 0f)
            {
                isPatrolPausing = false;
                PickNewPatrolTarget();
            }
            return;
        }

        Vector3 dir = (patrolTarget - transform.position);
        dir.y = 0f;

        if (dir.magnitude <= 1.2f || stateTimer <= 0f)
        {
            // To'xtab dam olish (2-3 soniya):
            isPatrolPausing = true;
            stateTimer = Random.Range(2.0f, 3.5f);
            PlayAnimation("Z_Idle", 0.25f);
        }
        else
        {
            // Odamga o'xshab qadam tashlab yurish:
            Quaternion targetRot = Quaternion.LookRotation(dir.normalized);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, 140f * Time.deltaTime);

            MoveMonsterSafely(transform.forward * patrolSpeed * Time.deltaTime);
            PlayAnimation(walkAnimName, 0.2f);
        }
    }

    void HandleChase(float distToPlayer)
    {
        SetRenderersVisible(true);
        if (controller != null) controller.enabled = true;

        // O'yinchi juda uzoqlashsa (55m), quvishni to'xtatadi:
        if (distToPlayer > 55.0f)
        {
            currentState = MonsterState.Patrol;
            PlayAnimation(walkAnimName, 0.2f);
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
                    controller.Move(exitDir.normalized * 5.0f * Time.deltaTime);
                }
                PlayAnimation(walkAnimName, 0.15f);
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
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(faceHouse.normalized), 120f * Time.deltaTime);
                    }
                    PlayAnimation("Z_Idle", 0.25f);
                    TriggerAnimRoar();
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
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(stepDir), 140f * Time.deltaTime);
                }
                PlayAnimation("Z_Idle", 0.25f);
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

        // Odamga o'xshab o'yinchiga qarab yugurish:
        Vector3 targetDir = (player.transform.position - transform.position);
        targetDir.y = 0f;
        Vector3 baseDir = targetDir.normalized;

        if (distToPlayer > attackDistance + 0.8f && distToPlayer <= 22.0f)
        {
            baseDir = Quaternion.Euler(0f, flankAngleOffset, 0f) * baseDir;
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
            if (d < 1.8f && d > 0.05f)
            {
                separation += (diff / d) * (1.8f - d);
            }
        }

        Vector3 moveDir = (baseDir + separation * 1.2f).normalized;
        if (moveDir.sqrMagnitude > 0.01f)
        {
            Quaternion targetRot = Quaternion.LookRotation(moveDir);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, 180f * Time.deltaTime);
            float bloodMult = IslandSurvivalVitals.IsBloodMoonActive ? 1.22f : 1.0f;
            MoveMonsterSafely(transform.forward * (chaseSpeed * bloodMult) * Time.deltaTime);
            PlayAnimation("Z_Run_InPlace", 0.15f);
        }
    }

    void HandleAttack(float distToPlayer)
    {
        if (distToPlayer > attackDistance + 0.8f)
        {
            currentState = MonsterState.Chase;
            return;
        }

        // Hujum paytida yuzma-yuz turish:
        Vector3 dir = (player.transform.position - transform.position);
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir.normalized), 220f * Time.deltaTime);
        }

        PlayAnimation("Z_Attack", 0.1f);

        if (Time.time >= lastAttackTime + attackCooldown)
        {
            lastAttackTime = Time.time;
            if (attackClip != null && audioSource != null) audioSource.PlayOneShot(attackClip, 1.0f * IslandDemoMenuManager.SfxVolume);
            if (player != null && Vector3.Distance(transform.position, player.transform.position) <= attackDistance + 1.2f)
            {
                IslandSurvivalVitals.NotifyCombatEvent(0.92f);
            }
            StartCoroutine(DamagePlayerDelayed(0.35f));
        }
    }

    IEnumerator DamagePlayerDelayed(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (currentState != MonsterState.Dead && player != null)
        {
            if (IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.IsPlayerInsideHouse(player.transform.position)) yield break;
            if (IslandBaseBuildingSystem.Instance != null && IslandBaseBuildingSystem.Instance.IsPointInsidePlayerHouse(player.transform.position, 0.1f)) yield break;

            float dist = Vector3.Distance(transform.position, player.transform.position);
            if (dist <= attackDistance + 0.6f)
            {
                IslandSurvivalVitals.NotifyCombatEvent(1.0f);
                player.TakeDamage(attackDamage);
            }
        }
    }

    void TriggerRoarAndChase()
    {
        currentState = MonsterState.Chase;
        if (!hasRoared)
        {
            hasRoared = true;
            TriggerAnimRoar();
            if (roarClip != null && audioSource != null) audioSource.PlayOneShot(roarClip, 1.0f * IslandDemoMenuManager.SfxVolume);
            if (player != null) player.ShowNotification(Loc.T(
                "<color=red>💀 Maxluq sizni payqadi va quvlamoqda!</color>",
                "<color=red>💀 A monster spotted you and is chasing you!</color>",
                "<color=red>💀 Монстр заметил вас и преследует!</color>"
            ), 3.0f);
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
        PlayAnimation("Z_Attack", 0.1f);
    }

    void TriggerAnimDeath()
    {
        PlayAnimation("Z_FallingBack", 0.12f);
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
        int aliveIndex = 0;
        for (int i = 0; i < AllActiveMonsters.Count; i++)
        {
            IslandMonsterAI m = AllActiveMonsters[i];
            if (m == null || m.currentState == MonsterState.Dead) continue;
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
            if (hurtClip != null && audioSource != null && !audioSource.isPlaying)
            {
                audioSource.PlayOneShot(hurtClip, 0.85f * IslandDemoMenuManager.SfxVolume);
            }
            if (currentState != MonsterState.Chase && currentState != MonsterState.HeadlessFrenzy)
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
            if (headBone != null) ScaleBoneTree(headBone, Vector3.zero);
        }
    }

    void ApplyBloodMaterials()
    {
        if (hasAppliedBloodMaterials) return;
        hasAppliedBloodMaterials = true;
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
