using UnityEngine;
using System.Collections;

/// <summary>
/// Orol Oqsoqoli (Donishmand Chol) Haqiqiy Mustaqil Insoniy Harakati va Sun'iy Idroki (Autonomous Human AI).
/// - Qariya yog'och kulba, o'tinxona, gulxan, o'rindiq va qirg'oq kuzatuv tepaligi bo'ylab mustaqil yuradi.
/// - Haqiqiy odamdek tabiiy qadam tashlab yuradi (Swagger Walk) va to'xtab nafas oladi (Idle).
/// - Yer relyefiga (Terrain height) qat'iy mahkamlangan — yer ostiga cho'kib ketmaydi yoki osilib qolmaydi.
/// - O'yinchi yaqinlashganda (3.5m) darhol yurishdan to'xtab, unga qarab o'giriladi va o'zbek tilida muloqot qiladi [E].
/// - Tunda gulxan yonidan jilmaydi — olovda qo'llarini isitib, maxluqlardan o'zini va o'yinchini himoya qiladi.
/// </summary>
public class HermitAutonomousAI : MonoBehaviour
{
    public static HermitAutonomousAI Instance { get; private set; }

    public enum HermitState
    {
        WalkingToWaypoint,
        IdlingAtWaypoint,
        WarmingAtFire,
        TalkingToPlayer,
        EscortingPlayerToCamp,
        CombatDefense,
        FollowingPlayer,
        HuntingWithPlayer,
        IndependentActivity,
        ShelteringInside
    }

    [Header("Holat va Harakat")]
    public HermitState currentState = HermitState.IdlingAtWaypoint;
    public float walkSpeed = 1.35f;
    public float turnSpeed = 160f;
    public float interactionDistance = 3.8f;

    [Header("Hamrohlik, Ov va Yordam ([K] Squad Mode)")]
    public bool isFollowingPlayer = false;
    public bool IsFollowingPlayer => isFollowingPlayer;
    public bool isRidingBalloon = false;
    private float lastHumanRemarkTime = -60f;
    private int independentActivityKind = 0;
    private Vector3 independentTargetPos;
    private float independentActivityTimer = 0f;

    [Header("Uy Ichiga Kirish va Boshpana (Shelter Navigation)")]
    private NpcShelterPhase shelterPhase = NpcShelterPhase.Outside;
    private NpcShelterTarget activeShelter;
    private int doorSubStep = 0;
    private int interiorSpotIdx = 0;
    private float interiorWaitTimer = 0f;
    private float shelterReevalTimer = 0f;
    private float doorStuckTimer = 0f;
    private int steerTurnBias = 1;
    private Vector3 shelterLastPos;
    private float shelterNoProgressTimer = 0f;
    private float postIntroStayInsideTimer = 0f;

    public NpcShelterPhase CurrentShelterPhase => shelterPhase;
    public NpcShelterTarget ActiveShelter => activeShelter;

    [Header("Jang va Mudofaa (Hermit Combat Defense)")]
    public float attackRange = 2.8f;
    public int staffDamage = 38;
    public float attackCooldown = 1.25f;
    private float lastStaffAttackTime = -10f;
    private Transform combatEnemy;

    [Header("Sohildan Kulbagacha Kuzatish (Escort Mode)")]
    public System.Collections.Generic.List<Vector3> escortPath = new System.Collections.Generic.List<Vector3>();
    public int currentEscortIdx = 0;
    public bool isEscorting = false;
    private float escortReminderTimer = 0f;
    private Vector3 initialCampPos;

    [Header("Harakat Yo'nalishlari (Camp Local Coordinates)")]
    private Vector3[] waypoints;
    private int currentWaypointIndex = 0;
    private float waitTimer = 0f;
    private float currentWaitDuration = 6.0f;
    private float stuckTimer = 0f;
    private Vector3 lastProgressCheckPos;
    private float progressCheckTimer = 0f;

    [Header("Oqsoqol Haqiqiy Inson Ovoz Tizimi (Realistic Human Voice)")]
    private AudioSource voiceSource;
    private AudioClip voiceWakeClip;
    private AudioClip voiceAdvice1Clip;
    private AudioClip voiceAdvice2Clip;
    private AudioClip voiceNightWarningClip;
    private AudioClip voiceHelloClip;
    private AudioClip hitSoundClip;

    private Transform campTransform;
    private Animator animator;
    private CapsuleCollider capsuleCol;
    private FirstPersonPlayerController player;

    [Header("Oqsoqol Omon Qolish Missiyalari")]
    public int currentQuestIndex = 0;
    private int dialogueIndex = 0;
    private bool hasGivenStarterSupplies = false;

    void Awake()
    {
        Instance = this;
    }

    public void Initialize(Transform camp)
    {
        campTransform = camp;

        // Gulxan va oromgoh atrofidagi mutlaqo xavfsiz, ochiq yo'lak nuqtalari:
        // Hech qaysi nuqta va chiziq gulxan (3.2, -1.5) yoki o'rindiq (3.2, -3.2) ustidan kesib o'tmaydi:
        waypoints = new Vector3[]
        {
            new Vector3(0.5f, 0.05f, 1.6f),   // 0: Tashqi ochiq hovli (Yard)
            new Vector3(1.3f, 0.05f, -0.4f),  // 1: Gulxanning xavfsiz shimoliy yonboshi (1.9m narida)
            new Vector3(1.4f, 0.05f, -3.5f),  // 2: Yog'och o'rindiq oldidagi ochiq maydon
            new Vector3(4.8f, 0.15f, -3.5f),  // 3: Janubiy ochiq yo'lak
            new Vector3(5.2f, 0.25f, -0.6f),  // 4: Okean kuzatuv tepaligi (Lookout)
            new Vector3(2.6f, 0.05f, 1.4f)    // 5: Hovliga qaytish yo'li
        };

        // 3D fazoviy jonli ovoz dinamigi:
        voiceSource = GetComponent<AudioSource>();
        if (voiceSource == null) voiceSource = gameObject.AddComponent<AudioSource>();
        voiceSource.spatialBlend = 1.0f; // To'liq 3D tovush
        voiceSource.minDistance = 3.0f;
        voiceSource.maxDistance = 35.0f;
        voiceSource.rolloffMode = AudioRolloffMode.Linear;
        voiceSource.playOnAwake = false;

        voiceWakeClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HermitVoice_Wake.wav");
        voiceAdvice1Clip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HermitVoice_Advice1.wav");
        voiceAdvice2Clip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HermitVoice_Advice2.wav");
        voiceNightWarningClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HermitVoice_NightWarning.wav");
        voiceHelloClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HermitVoice_Hello.wav");
        hitSoundClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HitSound.wav");

        animator = GetComponent<Animator>();
        capsuleCol = GetComponent<CapsuleCollider>();
        if (capsuleCol == null)
        {
            capsuleCol = gameObject.AddComponent<CapsuleCollider>();
            capsuleCol.radius = 0.35f;
            capsuleCol.height = 1.85f;
            capsuleCol.center = new Vector3(0f, 0.92f, 0f);
        }

        currentWaitDuration = Random.Range(6.0f, 12.0f);
        waitTimer = currentWaitDuration;

        // Boshlang'ich animatsiya holatini to'g'rilash (tiz cho'kmaslik uchun):
        if (animator != null)
        {
            animator.SetBool("IsRunning", false);
            animator.SetBool("IsCrouching", false);
            animator.SetBool("IsSprinting", false);
            animator.SetBool("HasWeapon", false);
            animator.SetBool("IsGrounded", true);
        }
    }

    public void PlayVoice(AudioClip clip)
    {
        // Foydalanuvchi talabiga binoan cholning barcha sun'iy ovozlari butkul o'chirildi
        return;
    }

    [Header("Kulba Ichida Doimiy Turish")]
    public bool isStationaryInsideHouse = false;
    private Vector3 houseStationaryPos;

    public void SetStationaryInsideHouse(Vector3 pos)
    {
        houseStationaryPos = pos;
        transform.position = pos;
        isStationaryInsideHouse = false; // Mustaqil AI faol — erkin harakatlanadi!
        currentWaitDuration = 6.0f;
        waitTimer = currentWaitDuration;

        if (IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.IsPointInsideHouse(pos) &&
            NpcShelterNavigator.TryBuildHermitCabinShelter(false, out NpcShelterTarget cab))
        {
            activeShelter = cab;
            shelterPhase = NpcShelterPhase.InsideHouse;
            currentState = HermitState.ShelteringInside;
            interiorSpotIdx = 0;
            interiorWaitTimer = 4.0f;
            postIntroStayInsideTimer = 3.5f;
            doorStuckTimer = 0f;
            shelterNoProgressTimer = 0f;
        }
        else
        {
            shelterPhase = NpcShelterPhase.Outside;
            currentState = HermitState.IdlingAtWaypoint;
        }

        if (animator != null)
        {
            animator.SetBool("IsRunning", false);
            animator.SetBool("IsCrouching", false);
            animator.SetBool("IsSprinting", false);
            animator.SetBool("HasWeapon", false);
            animator.SetBool("IsGrounded", true);
        }
    }

    public void ResetShelterForNewGame()
    {
        activeShelter = null;
        shelterPhase = NpcShelterPhase.Outside;
        doorSubStep = 0;
        doorStuckTimer = 0f;
        shelterNoProgressTimer = 0f;
        postIntroStayInsideTimer = 0f;
        steerTurnBias = 1;
        isStationaryInsideHouse = false;
        isEscorting = false;
        isFollowingPlayer = false;
        isRidingBalloon = false;
        independentActivityKind = 0;
        independentActivityTimer = 0f;
        currentState = HermitState.IdlingAtWaypoint;
        waitTimer = 6.0f;

        if (campTransform != null && waypoints != null && waypoints.Length > 0)
        {
            Vector3 p = campTransform.TransformPoint(waypoints[0]);
            p.y = NpcShelterNavigator.SampleWalkableSurfaceY(p, transform, p.y);
            transform.position = p;
        }
        if (animator != null)
        {
            animator.SetBool("IsRunning", false);
            animator.SetBool("IsSprinting", false);
            animator.SetBool("IsCrouching", false);
        }
    }

    private bool MoveSafely(Vector3 desiredDir, float speed, float dt, float extraTurnMult = 1.0f)
    {
        desiredDir.y = 0f;
        if (desiredDir.sqrMagnitude < 0.0001f) return false;
        desiredDir.Normalize();

        float checkDist = Mathf.Max(0.85f, speed * dt + 0.50f);
        Vector3 bestDir = NpcShelterNavigator.ComputeSmartMoveDirection(
            transform.position, desiredDir, checkDist, 0.28f, 0.65f, 1.65f, transform, ref steerTurnBias);

        if (bestDir.sqrMagnitude > 0.01f)
        {
            Quaternion targetRot = Quaternion.LookRotation(bestDir);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, turnSpeed * extraTurnMult * dt);
            transform.position += bestDir * speed * dt;
            return true;
        }

        stuckTimer += dt;
        return false;
    }

    private void CheckAndRecoverIfTrapped()
    {
        if (campTransform == null) return;
        if (shelterPhase != NpcShelterPhase.Outside)
        {
            stuckTimer = 0f;
            return;
        }

        bool insideBuilt = (IslandBaseBuildingSystem.Instance != null &&
                            IslandBaseBuildingSystem.Instance.IsPointInsidePlayerStructure(transform.position, 0.65f));

        progressCheckTimer += Time.deltaTime;
        if (progressCheckTimer >= 0.5f)
        {
            progressCheckTimer = 0f;
            float movedSq = (transform.position - lastProgressCheckPos).sqrMagnitude;
            lastProgressCheckPos = transform.position;
            if ((currentState == HermitState.WalkingToWaypoint || currentState == HermitState.CombatDefense || currentState == HermitState.WarmingAtFire) && movedSq < 0.04f)
            {
                stuckTimer += 0.5f;
            }
            else if (movedSq >= 0.09f)
            {
                stuckTimer = 0f;
            }
        }

        if (!insideBuilt && stuckTimer < 1.8f) return;

        stuckTimer = 0f;
        steerTurnBias *= -1;
        if (insideBuilt && waypoints != null && waypoints.Length > 0)
        {
            Vector3 bestSafe = campTransform.TransformPoint(waypoints[0]);
            for (int i = 0; i < waypoints.Length; i++)
            {
                Vector3 wp = campTransform.TransformPoint(waypoints[i]);
                if (!IslandBaseBuildingSystem.Instance.IsPointInsidePlayerStructure(wp, 0.8f))
                {
                    bestSafe = wp;
                    currentWaypointIndex = (i + 1) % waypoints.Length;
                    break;
                }
            }
            bestSafe.y = NpcShelterNavigator.SampleWalkableSurfaceY(bestSafe, transform, bestSafe.y);
            transform.position = bestSafe;
            currentState = HermitState.IdlingAtWaypoint;
            waitTimer = 2.0f;
        }
        else if (waypoints != null && waypoints.Length > 0)
        {
            currentWaypointIndex = (currentWaypointIndex + 1) % waypoints.Length;
        }
    }

    public void SetRidingBalloon(bool riding)
    {
        isRidingBalloon = riding;
        if (riding)
        {
            shelterPhase = NpcShelterPhase.Outside;
            activeShelter = null;
            if (animator != null)
            {
                animator.SetBool("IsRunning", false);
                animator.SetBool("IsSprinting", false);
            }
        }
    }

    public void SetFollowingPlayer(bool follow)
    {
        // Foydalanuvchi talabi: Oqsoqol doim mustaqil yashaydi va o'yinchiga yopishmaydi; faqat It ([K]) birga yuradi.
        isFollowingPlayer = false;
        combatEnemy = null;
        if (currentState == HermitState.FollowingPlayer || currentState == HermitState.HuntingWithPlayer)
        {
            currentState = HermitState.IdlingAtWaypoint;
            waitTimer = 1.5f;
        }
    }

    void Update()
    {
        // Agar uy ichidagi kinematik sahna (maxluq hujumi va Oqsoqol suhbati) davom etayotgan bo'lsa:
        if (HermitIntroCinematic.isCinematicPlaying) return;

        if (player == null)
        {
            player = FirstPersonPlayerController.Instance ?? FindAnyObjectByType<FirstPersonPlayerController>();
        }

        if (isRidingBalloon)
        {
            if (animator != null)
            {
                animator.SetBool("IsRunning", false);
                animator.SetBool("IsSprinting", false);
            }
            return;
        }

        // 0. SOHILDAN KULBAGACHA KUZATUV HARAKATI (Escort Player to Camp):
        if (currentState == HermitState.EscortingPlayerToCamp)
        {
            HandleEscortToCamp();
            return;
        }

        CheckAndRecoverIfTrapped();

        // 0.5. YOMG'IR, MAXLUQ YOKI BOSHQA XAVFDA ESHIKDAN UYGA KIRISH/CHIQISH:
        if (UpdateShelterBehavior(Time.deltaTime))
        {
            return;
        }

        // 1. MAXLUQLAR VA TOG' DEVIGA QARSHI JANG VA MUDOFAA (Hermit Combat Defense):
        if (CheckForThreatsAndDefend())
        {
            return;
        }

        bool isNight = (DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight);

        // 1. O'YINCHI BILAN MULOQOT MASOFASI TEKSHIRUVI:
        if (player != null)
        {
            float distToPlayer = Vector3.Distance(transform.position, player.transform.position);
            if (distToPlayer <= 3.0f)
            {
                currentState = HermitState.TalkingToPlayer;
                HandleTalkingToPlayer();
                TrySayContextualHumanRemark();
                return;
            }
        }

        // 2. TUN REJIMIDA GULXAN YONIDA TURISH:
        if (isNight)
        {
            currentState = HermitState.WarmingAtFire;
            HandleNightFireWarmth();
            return;
        }

        // 3. KUNDUZGI MUSTAQIL INSONIY HARAKAT (Patrol / Forest Foraging / Visit Dog / Lookout):
        switch (currentState)
        {
            case HermitState.IndependentActivity:
                HandleIndependentHumanRoutine(Time.deltaTime);
                break;

            case HermitState.WalkingToWaypoint:
                HandleWalking();
                break;

            case HermitState.IdlingAtWaypoint:
            case HermitState.TalkingToPlayer:
            case HermitState.WarmingAtFire:
                HandleIdling();
                break;
        }
    }

    /// <summary>
    /// Kema halokatidan so'ng sohil qumida uyg'ongan o'yinchini kulbaga boshlab borish (Escort Intro):
    /// </summary>
    public void StartBeachEscort(Vector3 beachPos, Vector3 campPos)
    {
        isEscorting = true;
        initialCampPos = campPos;
        currentEscortIdx = 0;
        escortPath.Clear();

        // 1. Oqsoqolni sohil qumiga, o'yinchining ko'z o'ngiga joylashtirish:
        Terrain t = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        float tY = (t != null) ? (t.SampleHeight(beachPos) + t.transform.position.y) : beachPos.y;

        Vector3 inlandDir = (campPos - beachPos).normalized;
        inlandDir.y = 0f;
        Vector3 sideDir = Vector3.Cross(Vector3.up, inlandDir).normalized;

        Vector3 startHermitPos = beachPos + inlandDir * 3.0f + sideDir * 0.8f;
        if (t != null) startHermitPos.y = t.SampleHeight(startHermitPos) + t.transform.position.y;
        else startHermitPos.y = tY;

        transform.position = startHermitPos;
        Vector3 toPlayer = (beachPos - startHermitPos).normalized;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(toPlayer);

        // 2. Yo'lak nuqtalarini tuzish (Sohil -> O'rmonga kirish -> So'lim vodiy -> Kulba va olov):
        Vector3 p0 = beachPos + inlandDir * 8.0f;
        Vector3 p1 = beachPos + inlandDir * 28.0f + sideDir * 3.5f;
        Vector3 p2 = beachPos + inlandDir * 58.0f - sideDir * 2.0f;
        Vector3 p3 = Vector3.Lerp(beachPos, campPos, 0.68f) + sideDir * 4.0f;
        Vector3 p4 = Vector3.Lerp(beachPos, campPos, 0.88f);
        Vector3 p5 = campPos + Vector3.forward * -2.2f;

        Vector3[] rawPoints = new Vector3[] { p0, p1, p2, p3, p4, p5 };
        foreach (var p in rawPoints)
        {
            Vector3 pt = p;
            if (t != null) pt.y = t.SampleHeight(pt) + t.transform.position.y;
            escortPath.Add(pt);
        }

        currentState = HermitState.EscortingPlayerToCamp;
        if (animator != null)
        {
            animator.SetBool("IsRunning", false);
            animator.SetBool("IsGrounded", true);
        }

        // Qariyaning o'yinchini sohil qumida uyg'otuvchi jonli ovozi:
        PlayVoice(voiceWakeClip);
    }

    void HandleEscortToCamp()
    {
        if (player == null || escortPath == null || escortPath.Count == 0) return;

        // Agar o'yinchi allaqachon uyga yetib borgan bo'lsa yoki oromgoh hududiga kirsa:
        if ((IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.IsPlayerInsideHouse(player.transform.position)) || Vector3.Distance(player.transform.position, initialCampPos) < 22f)
        {
            ArrivedAtCamp();
            return;
        }

        float distToPlayer = Vector3.Distance(transform.position, player.transform.position);

        // Agar o'yinchi orqada qolib ketsa (> 8.5m): Oqsoqol to'xtaydi va orqaga qaraydi:
        if (distToPlayer > 8.5f)
        {
            Vector3 lookBack = (player.transform.position - transform.position);
            lookBack.y = 0f;
            if (lookBack.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookBack), Time.deltaTime * 5.0f);
            }

            if (animator != null)
            {
                animator.SetBool("IsRunning", false);
                animator.SetBool("IsGrounded", true);
            }

            escortReminderTimer -= Time.deltaTime;
            if (escortReminderTimer <= 0f)
            {
                escortReminderTimer = 8.0f;
                PlayVoice(voiceNightWarningClip);
                player.ShowNotification(Loc.T(
                    "<color=#FFD700>👴 <b>Orol Oqsoqoli:</b></color> 'Tezroq, o'g'lim! Orqada qolma, shom tushmasidan oldin kulbaga yetib olishimiz kerak!'",
                    "<color=#FFD700>👴 <b>Island Elder:</b></color> 'Hurry, son! Don't fall behind, we must reach the cabin before dusk!'",
                    "<color=#FFD700>👴 <b>Старейшина:</b></color> 'Быстрее, сынок! Не отставай, нужно дойти до хижины до заката!'"
                ), 4.0f);
            }
            return;
        }

        // O'yinchi yaqinda: Yo'l bo'ylab oldinga yurish:
        if (currentEscortIdx < escortPath.Count)
        {
            Vector3 target = escortPath[currentEscortIdx];
            Vector3 toTarget = target - transform.position;
            toTarget.y = 0f;

            if (toTarget.magnitude > 1.2f)
            {
                Quaternion rot = Quaternion.LookRotation(toTarget.normalized);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, rot, turnSpeed * Time.deltaTime);
                transform.position += transform.forward * (walkSpeed * 1.35f) * Time.deltaTime;

                if (animator != null)
                {
                    animator.SetBool("IsRunning", true);
                    animator.SetBool("IsGrounded", true);
                }
            }
            else
            {
                currentEscortIdx++;
            }
        }
        else
        {
            ArrivedAtCamp();
        }
    }

    void ArrivedAtCamp()
    {
        isEscorting = false;
        currentState = HermitState.IdlingAtWaypoint;

        if (animator != null)
        {
            animator.SetBool("IsRunning", false);
            animator.SetBool("IsGrounded", true);
        }

        // Kulbaga yetib kelgandagi xursandchilik va maslahat ovozi:
        PlayVoice(voiceAdvice1Clip);

        if (player != null)
        {
            Vector3 toP = player.transform.position - transform.position;
            toP.y = 0f;
            if (toP.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(toP);

            player.ShowNotification(Loc.T(
                "<color=#FFD700>👴 <b>Orol Oqsoqoli:</b></color> 'Mana, nihoyat o'z kulbamizga ham yetib keldik! Bu yerda xavfsizsan. Orol maxluqlari gulxandan qo'rqadi. Mana bu resurslarni ol va omon qolishga tayyorlan!'",
                "<color=#FFD700>👴 <b>Island Elder:</b></color> 'Here we are at our cabin at last! You're safe here. The island monsters fear campfires. Take these supplies and prepare to survive!'",
                "<color=#FFD700>👴 <b>Старейшина:</b></color> 'Вот мы и добрались до нашей хижины! Здесь ты в безопасности. Монстры боятся костров. Возьми эти припасы и готовься выживать!'"
            ), 7.0f);

            if (!hasGivenStarterSupplies)
            {
                hasGivenStarterSupplies = true;
                player.woodCount += 4;
                player.stoneCount += 3;
                player.hasFlint = true;
                player.ShowNotification(Loc.T(
                    "<color=#7CFC00>🎁 <b>Sovg'a:</b> Oqsoqol sizga 4 ta Yog'och, 3 ta Tosh va Chaqmoqtosh berdi! [T] Gulxan yoqish, [H] Mash'ala olish.</color>",
                    "<color=#7CFC00>🎁 <b>Gift:</b> The Elder gave you 4 Wood, 3 Stones, and Flint! [T] Build Campfire, [H] Torch.</color>",
                    "<color=#7CFC00>🎁 <b>Подарок:</b> Старейшина дал вам 4 Дерева, 3 Камня и Кремень! [T] Разжечь костёр, [H] Факел.</color>"
                ), 5.5f);
            }
        }
    }

    void LateUpdate()
    {
        // 0. Kinematik sahna yoki Havo Sharda uchish vaqtida balandlikni yerga tortmaslik:
        if (HermitIntroCinematic.isCinematicPlaying || isRidingBalloon) return;

        // 1. Agar Oqsoqol uy ichida barqaror turgan bo'lsa (oyoqlari yog'och pol ustida barqaror turadi):
        if (isStationaryInsideHouse)
        {
            transform.position = houseStationaryPos;
            return;
        }

        // 2. Ham tashqarida ham ichkarida haqiqiy pol va yer sathiga silliq tekislash:
        float targetY = NpcShelterNavigator.SampleWalkableSurfaceY(transform.position, transform, transform.position.y);
        Vector3 cur = transform.position;
        cur.y = Mathf.MoveTowards(cur.y, targetY, Time.deltaTime * 10f);
        transform.position = cur;
    }

    private void MoveAlongDoorCenterline(Vector3 targetPos, float speed, float dt)
    {
        Vector3 dir = targetPos - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return;
        dir.Normalize();
        Quaternion targetRot = Quaternion.LookRotation(dir);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, turnSpeed * 1.4f * dt);
        transform.position += dir * speed * dt;
    }

    private bool UpdateShelterBehavior(float dt)
    {
        if (player == null) return false;

        if (activeShelter != null && !activeShelter.IsStillValid())
        {
            activeShelter = null;
            shelterPhase = NpcShelterPhase.Outside;
            currentState = HermitState.IdlingAtWaypoint;
            return false;
        }

        shelterReevalTimer -= dt;
        NpcShelterTarget desiredShelter = activeShelter;
        bool shouldStayInside = false;

        bool needEval = (shelterReevalTimer <= 0f) || (shelterPhase == NpcShelterPhase.Outside);
        if (needEval)
        {
            shelterReevalTimer = 0.65f;
            NpcShelterNavigator.TrySelectBestShelter(transform.position, player.transform.position, false, out desiredShelter, out shouldStayInside);
        }
        else
        {
            // Orada-budada tez holatni yangilash:
            NpcShelterNavigator.TrySelectBestShelter(transform.position, player.transform.position, false, out NpcShelterTarget peek, out shouldStayInside);
            if (peek != null) desiredShelter = peek;
        }

        // Tashqarida turib boshpanaga kirayotganda yuzma-yuz kelgan maxluqqa bir zarba bilan o'zini himoya qilish:
        if (shouldStayInside && (shelterPhase == NpcShelterPhase.Outside || shelterPhase == NpcShelterPhase.ApproachingDoorOutside))
        {
            var monsters = IslandMonsterAI.AllActiveMonsters;
            for (int i = 0; i < monsters.Count; i++)
            {
                IslandMonsterAI m = monsters[i];
                if (m == null || !m.IsActiveAndVisible) continue;
                if (Vector3.Distance(transform.position, m.transform.position) <= attackRange + 0.45f)
                {
                    if (Time.time - lastStaffAttackTime >= attackCooldown)
                    {
                        lastStaffAttackTime = Time.time;
                        StartCoroutine(SpearStrikeRoutine());
                        m.TakeDamage(48, transform.position + Vector3.up * 1.2f, transform.forward);
                    }
                    break;
                }
            }
        }

        if (shelterPhase == NpcShelterPhase.Outside)
        {
            // Agar chol tasodifan uy ichida qolib ketgan bo'lsa (masalan kinematikadan keyin):
            bool inCabin = (IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.IsPointInsideHouse(transform.position));
            bool inBuilt = (IslandBaseBuildingSystem.Instance != null && IslandBaseBuildingSystem.Instance.TryGetFloorHeightAt(transform.position, out _));
            if (inCabin && NpcShelterNavigator.TryBuildHermitCabinShelter(false, out NpcShelterTarget cab))
            {
                activeShelter = cab;
                shelterPhase = shouldStayInside ? NpcShelterPhase.InsideHouse : NpcShelterPhase.ApproachingDoorInside;
                doorStuckTimer = 0f;
            }
            else if (inBuilt && desiredShelter != null && desiredShelter.isPlayerHouse)
            {
                activeShelter = desiredShelter;
                shelterPhase = shouldStayInside ? NpcShelterPhase.InsideHouse : NpcShelterPhase.ApproachingDoorInside;
                doorStuckTimer = 0f;
            }
            else if (shouldStayInside && desiredShelter != null)
            {
                activeShelter = desiredShelter;
                shelterPhase = NpcShelterPhase.ApproachingDoorOutside;
                doorStuckTimer = 0f;
            }
            else
            {
                return false;
            }
        }

        if (activeShelter == null || !activeShelter.IsStillValid())
        {
            shelterPhase = NpcShelterPhase.Outside;
            activeShelter = null;
            return false;
        }

        currentState = HermitState.ShelteringInside;
        if (postIntroStayInsideTimer > 0f)
        {
            postIntroStayInsideTimer -= dt;
            if (postIntroStayInsideTimer > 0f) shouldStayInside = true;
        }

        float horizMoved = Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(shelterLastPos.x, shelterLastPos.z));
        shelterLastPos = transform.position;
        if (horizMoved < 0.01f * Mathf.Max(0.1f, dt * 60f)) shelterNoProgressTimer += dt;
        else shelterNoProgressTimer = 0f;

        switch (shelterPhase)
        {
            case NpcShelterPhase.ApproachingDoorOutside:
            {
                if (!shouldStayInside)
                {
                    shelterPhase = NpcShelterPhase.Outside;
                    activeShelter = null;
                    shelterNoProgressTimer = 0f;
                    return false;
                }
                if (desiredShelter != null && !desiredShelter.IsSameShelter(activeShelter))
                {
                    activeShelter = desiredShelter;
                }

                float dThresh = Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(activeShelter.doorThreshold.x, activeShelter.doorThreshold.z));
                if (dThresh <= 3.8f && activeShelter.doorComponent != null)
                {
                    activeShelter.doorComponent.OpenTemporarilyForNPC(3.5f);
                }

                float dOut = Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(activeShelter.outsideDoor.x, activeShelter.outsideDoor.z));
                if (dOut <= 0.85f || dThresh <= 1.45f)
                {
                    shelterPhase = NpcShelterPhase.CrossingDoorIn;
                    doorSubStep = (dThresh <= 0.65f) ? 1 : 0;
                    doorStuckTimer = 0f;
                    shelterNoProgressTimer = 0f;
                }
                else
                {
                    doorStuckTimer += dt;
                    Vector3 approachPt = NpcShelterNavigator.GetCabinApproachPoint(transform.position, activeShelter);
                    if (shelterNoProgressTimer > 3.5f)
                    {
                        steerTurnBias *= -1;
                    }
                    if (doorStuckTimer > 7.5f || shelterNoProgressTimer > 5.5f)
                    {
                        transform.position = activeShelter.outsideDoor;
                        shelterPhase = NpcShelterPhase.CrossingDoorIn;
                        doorSubStep = 0;
                        doorStuckTimer = 0f;
                        shelterNoProgressTimer = 0f;
                        return true;
                    }
                    bool moved = MoveSafely(approachPt - transform.position, 2.35f, dt, 1.3f);
                    if (!moved) MoveAlongDoorCenterline(approachPt, 1.5f, dt);
                    if (animator != null)
                    {
                        animator.SetBool("IsRunning", true);
                        animator.SetBool("IsSprinting", false);
                        animator.SetBool("IsCrouching", false);
                    }
                }
                return true;
            }

            case NpcShelterPhase.CrossingDoorIn:
            {
                if (activeShelter.doorComponent != null)
                {
                    activeShelter.doorComponent.OpenTemporarilyForNPC(3.5f);
                    if (!activeShelter.doorComponent.IsOpenForPass)
                    {
                        Vector3 face = activeShelter.doorThreshold - transform.position;
                        face.y = 0f;
                        if (face.sqrMagnitude > 0.001f)
                        {
                            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(face.normalized), turnSpeed * dt);
                        }
                        if (animator != null) animator.SetBool("IsRunning", false);
                        return true;
                    }
                }

                doorStuckTimer += dt;
                Vector3 wp = (doorSubStep == 0) ? activeShelter.doorThreshold : activeShelter.insideEntry;
                float dist = Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(wp.x, wp.z));
                if (dist <= 0.45f || doorStuckTimer > 4.5f)
                {
                    if (doorSubStep == 0 && doorStuckTimer <= 4.5f)
                    {
                        doorSubStep = 1;
                    }
                    else
                    {
                        if (doorStuckTimer > 4.5f)
                        {
                            transform.position = new Vector3(activeShelter.insideEntry.x, activeShelter.floorY, activeShelter.insideEntry.z);
                        }
                        shelterPhase = NpcShelterPhase.InsideHouse;
                        interiorSpotIdx = 0;
                        interiorWaitTimer = Random.Range(4.0f, 8.0f);
                        doorStuckTimer = 0f;
                        shelterNoProgressTimer = 0f;
                        if (animator != null) animator.SetBool("IsRunning", false);
                    }
                }
                else
                {
                    MoveAlongDoorCenterline(wp, 1.95f, dt);
                    if (animator != null)
                    {
                        animator.SetBool("IsRunning", true);
                        animator.SetBool("IsSprinting", false);
                    }
                }
                return true;
            }

            case NpcShelterPhase.InsideHouse:
            {
                if (!shouldStayInside || (desiredShelter != null && !desiredShelter.IsSameShelter(activeShelter)))
                {
                    shelterPhase = NpcShelterPhase.ApproachingDoorInside;
                    doorStuckTimer = 0f;
                    shelterNoProgressTimer = 0f;
                    return true;
                }

                float distToPlayer = Vector3.Distance(transform.position, player.transform.position);
                if (distToPlayer <= interactionDistance)
                {
                    HandleTalkingToPlayer();
                    return true;
                }

                if (activeShelter.interiorWalkPoints.Count == 0)
                {
                    if (animator != null) animator.SetBool("IsRunning", false);
                    return true;
                }

                Vector3 targetPt = activeShelter.interiorWalkPoints[interiorSpotIdx % activeShelter.interiorWalkPoints.Count];
                float dSpot = Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(targetPt.x, targetPt.z));
                if (dSpot > 0.45f)
                {
                    if (shelterNoProgressTimer > 1.5f)
                    {
                        interiorSpotIdx = (interiorSpotIdx + 1) % activeShelter.interiorWalkPoints.Count;
                        shelterNoProgressTimer = 0f;
                    }
                    else
                    {
                        bool moved = MoveSafely(targetPt - transform.position, 1.15f, dt);
                        if (!moved) MoveAlongDoorCenterline(targetPt, 1.0f, dt);
                    }
                    if (animator != null)
                    {
                        animator.SetBool("IsRunning", true);
                        animator.SetBool("IsSprinting", false);
                    }
                }
                else
                {
                    if (animator != null) animator.SetBool("IsRunning", false);
                    interiorWaitTimer -= dt;
                    if (interiorWaitTimer <= 0f)
                    {
                        interiorSpotIdx = (interiorSpotIdx + 1) % activeShelter.interiorWalkPoints.Count;
                        interiorWaitTimer = Random.Range(5.0f, 10.0f);
                    }
                }
                return true;
            }

            case NpcShelterPhase.ApproachingDoorInside:
            {
                if (activeShelter.doorComponent != null &&
                    Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(activeShelter.doorThreshold.x, activeShelter.doorThreshold.z)) <= 3.6f)
                {
                    activeShelter.doorComponent.OpenTemporarilyForNPC(3.5f);
                }

                doorStuckTimer += dt;
                float dIn = Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(activeShelter.insideEntry.x, activeShelter.insideEntry.z));
                if (dIn <= 0.60f || doorStuckTimer > 4.0f)
                {
                    shelterPhase = NpcShelterPhase.CrossingDoorOut;
                    doorSubStep = 0;
                    doorStuckTimer = 0f;
                    shelterNoProgressTimer = 0f;
                }
                else
                {
                    bool moved = (shelterNoProgressTimer <= 1.0f) && MoveSafely(activeShelter.insideEntry - transform.position, 1.75f, dt);
                    if (!moved)
                    {
                        MoveAlongDoorCenterline(activeShelter.insideEntry, 1.75f, dt);
                    }
                    if (animator != null) animator.SetBool("IsRunning", true);
                }
                return true;
            }

            case NpcShelterPhase.CrossingDoorOut:
            {
                if (activeShelter.doorComponent != null)
                {
                    activeShelter.doorComponent.OpenTemporarilyForNPC(3.5f);
                    if (!activeShelter.doorComponent.IsOpenForPass)
                    {
                        if (animator != null) animator.SetBool("IsRunning", false);
                        return true;
                    }
                }

                doorStuckTimer += dt;
                Vector3 wp = (doorSubStep == 0) ? activeShelter.doorThreshold : activeShelter.outsideDoor;
                float dist = Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(wp.x, wp.z));
                if (dist <= 0.50f || doorStuckTimer > 4.5f)
                {
                    if (doorSubStep == 0 && doorStuckTimer <= 4.5f)
                    {
                        doorSubStep = 1;
                    }
                    else
                    {
                        if (doorStuckTimer > 4.5f)
                        {
                            Vector3 exitPos = activeShelter.outsideDoor;
                            exitPos.y = NpcShelterNavigator.SampleWalkableSurfaceY(exitPos, transform, exitPos.y);
                            transform.position = exitPos;
                        }
                        shelterPhase = NpcShelterPhase.Outside;
                        activeShelter = null;
                        currentWaypointIndex = 0;
                        currentState = HermitState.WalkingToWaypoint;
                        doorStuckTimer = 0f;
                        shelterNoProgressTimer = 0f;
                        if (animator != null) animator.SetBool("IsRunning", false);
                    }
                }
                else
                {
                    MoveAlongDoorCenterline(wp, 1.95f, dt);
                    if (animator != null) animator.SetBool("IsRunning", true);
                }
                return true;
            }
        }

        return false;
    }

    void HandleWalking()
    {
        if (campTransform == null || waypoints == null || waypoints.Length == 0) return;

        // Gulxanning olovi va toshlaridan xavfsiz masofa saqlash (Hech qachon olov ustida yurmaydi):
        Vector3 fireCenter = (campTransform != null) ? campTransform.TransformPoint(new Vector3(3.2f, 0.05f, -1.5f)) : Vector3.zero;
        float distToFire = Vector3.Distance(transform.position, fireCenter);
        if (distToFire < 2.1f)
        {
            Vector3 pushDir = (transform.position - fireCenter);
            pushDir.y = 0f;
            if (pushDir.sqrMagnitude > 0.001f)
            {
                MoveSafely(pushDir.normalized, walkSpeed * 1.5f, Time.deltaTime);
            }
        }

        Vector3 targetWorldPos = campTransform.TransformPoint(waypoints[currentWaypointIndex]);
        Vector3 toTarget = targetWorldPos - transform.position;
        toTarget.y = 0f;

        float distance = toTarget.magnitude;

        if (distance > 0.45f)
        {
            // Devor va to'siqlarni chetlab xavfsiz yurish:
            MoveSafely(toTarget, walkSpeed, Time.deltaTime);

            // Qadam animatsiyasi:
            if (animator != null)
            {
                animator.SetBool("IsRunning", true);
                animator.SetBool("IsSprinting", false);
                animator.SetBool("IsCrouching", false);
            }
        }
        else
        {
            // Nuqtaga yetib keldi:
            if (animator != null)
            {
                animator.SetBool("IsRunning", false);
            }

            currentState = HermitState.IdlingAtWaypoint;
            currentWaitDuration = Random.Range(7.0f, 15.0f);
            waitTimer = currentWaitDuration;
        }
    }

    void HandleIdling()
    {
        if (animator != null)
        {
            animator.SetBool("IsRunning", false);
        }

        waitTimer -= Time.deltaTime;

        // Vaqti-vaqti bilan atrofga muloyim qarash:
        if (waitTimer <= 0f)
        {
            // Mustaqil insoniy faoliyat yoki navbatdagi nuqtaga borish:
            if (Random.value < 0.45f)
            {
                StartNextIndependentActivity();
            }
            else
            {
                currentWaypointIndex = (currentWaypointIndex + 1) % waypoints.Length;
                currentState = HermitState.WalkingToWaypoint;
            }
        }
    }

    private void StartNextIndependentActivity()
    {
        if (campTransform == null)
        {
            currentState = HermitState.WalkingToWaypoint;
            return;
        }

        independentActivityKind = (independentActivityKind + 1) % 4;
        independentActivityTimer = Random.Range(10.0f, 18.0f);
        currentState = HermitState.IndependentActivity;

        switch (independentActivityKind)
        {
            case 1:
                // O'rmon chetiga borib o't-malham va o'tin ko'zdan kechirish:
                float ang = Random.Range(0f, Mathf.PI * 2f);
                float dist = Random.Range(11f, 22f);
                independentTargetPos = campTransform.position + new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                independentTargetPos.y = NpcShelterNavigator.SampleWalkableSurfaceY(independentTargetPos, transform, campTransform.position.y);
                break;

            case 2:
                // Qirg'oq kuzatuv tepaligi (Lookout):
                independentTargetPos = campTransform.TransformPoint(waypoints[Mathf.Min(4, waypoints.Length - 1)]);
                break;

            case 3:
                // Sodiq iti Bo'ron agar oromgoh atrofida bo'lsa, yoniga borib hol-ahvol so'rash:
                if (HermitCompanionDog.Instance != null && !HermitCompanionDog.Instance.IsFollowingPlayer &&
                    Vector3.Distance(HermitCompanionDog.Instance.transform.position, campTransform.position) <= 22f)
                {
                    independentTargetPos = HermitCompanionDog.Instance.transform.position + Vector3.right * 1.6f;
                }
                else
                {
                    independentTargetPos = campTransform.TransformPoint(waypoints[0]);
                }
                break;

            default:
                // Gulxan va o'tinxona atrofi:
                independentTargetPos = campTransform.TransformPoint(waypoints[1]);
                break;
        }
    }

    private void HandleIndependentHumanRoutine(float dt)
    {
        independentActivityTimer -= dt;
        Vector3 toTarget = independentTargetPos - transform.position;
        toTarget.y = 0f;

        if (toTarget.magnitude > 0.7f)
        {
            MoveSafely(toTarget, walkSpeed, dt);
            if (animator != null)
            {
                animator.SetBool("IsRunning", true);
                animator.SetBool("IsSprinting", false);
            }
        }
        else
        {
            if (animator != null)
            {
                animator.SetBool("IsRunning", false);
                animator.SetBool("IsSprinting", false);
            }

            if (independentActivityKind == 3 && HermitCompanionDog.Instance != null)
            {
                Vector3 toDog = HermitCompanionDog.Instance.transform.position - transform.position;
                toDog.y = 0f;
                if (toDog.sqrMagnitude > 0.01f)
                {
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(toDog.normalized), 120f * dt);
                }
            }

            if (independentActivityTimer <= 0f)
            {
                currentWaypointIndex = (currentWaypointIndex + 1) % waypoints.Length;
                currentState = HermitState.WalkingToWaypoint;
                waitTimer = Random.Range(4.0f, 8.0f);
            }
        }
    }

    private void TrySayContextualHumanRemark()
    {
        if (player == null || Time.time - lastHumanRemarkTime < 45f) return;
        lastHumanRemarkTime = Time.time;

        bool isRaining = (IslandWeatherSystem.Instance != null && IslandWeatherSystem.Instance.IsRaining);
        bool isNight = (DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight);

        string line;
        if (isRaining)
        {
            line = Loc.T(
                "<color=#FFD700>👴 Oqsoqol:</color> 'Yomg'ir boshlandi, shamol ham sovuq. Boshpana ostida jon saqlang, itimiz Bo'ronni esa [K] bilan o'zingizga hamroh qilishingiz mumkin.'",
                "<color=#FFD700>👴 Elder:</color> 'Rain has started—stay warm under shelter, and press [K] anytime if you want Storm the dog to travel with you.'",
                "<color=#FFD700>👴 Старейшина:</color> 'Пошёл дождь. Укройтесь в тепле, а собаку Бурю всегда можно взять с собой на [K].'"
            );
        }
        else if (isNight)
        {
            line = Loc.T(
                "<color=#FFD700>👴 Oqsoqol:</color> 'Tun tushdi, men oromgoh va uy atrofini qo'riqlab turaman. Bo'ron bilan birga yurish uchun [K] bosing!'",
                "<color=#FFD700>👴 Elder:</color> 'Night has fallen. I will watch over the camp—press [K] if you want Storm the dog at your side!'",
                "<color=#FFD700>👴 Старейшина:</color> 'Наступила ночь. Я присмотрю за лагерем, а на [K] можете взять с собой Бурю!'"
            );
        }
        else
        {
            line = Loc.T(
                "<color=#FFD700>👴 Oqsoqol:</color> 'Salom, o'g'lim! Men o'zim oromgohdagi yumushlarim bilan mashg'ulman. Ovga borsangiz Bo'ronga baliq bering yoki [K] bosing — u siz bilan birga yuguradi!'",
                "<color=#FFD700>👴 Elder:</color> 'Hello, son! I am tending the camp here. Feed Storm a fish or press [K] and she will run and hunt with you!'",
                "<color=#FFD700>👴 Старейшина:</color> 'Привет! Я занимаюсь делами в лагере. Покормите Бурю рыбой или нажмите [K] — она пойдёт с вами на охоту!'"
            );
        }

        player.ShowNotification(line, 4.5f);
    }

    void HandleNightFireWarmth()
    {
        if (campTransform == null) return;

        Vector3 firePos = campTransform.TransformPoint(new Vector3(3.2f, 0.05f, -1.5f));
        // Gulxandan 1.85m xavfsiz narida turish (Olov ustiga chiqib ketmaydi):
        Vector3 fireStandTarget = campTransform.TransformPoint(new Vector3(1.35f, 0.05f, -1.5f));
        Vector3 toFireStand = fireStandTarget - transform.position;
        toFireStand.y = 0f;

        if (toFireStand.magnitude > 0.35f)
        {
            MoveSafely(toFireStand, walkSpeed, Time.deltaTime);

            if (animator != null) animator.SetBool("IsRunning", true);
        }
        else
        {
            if (animator != null) animator.SetBool("IsRunning", false);
            // Gulxan oloviga qarab isinish:
            Vector3 lookAtFire = firePos - transform.position;
            lookAtFire.y = 0f;
            if (lookAtFire.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookAtFire), Time.deltaTime * 4.0f);
            }
        }
    }

    void HandleTalkingToPlayer()
    {
        if (player == null) return;

        // O'yinchiga qarab muloyim yuzlanish:
        Vector3 lookDir = player.transform.position - transform.position;
        lookDir.y = 0f;
        if (lookDir.sqrMagnitude > 0.01f)
        {
            Quaternion rot = Quaternion.LookRotation(lookDir);
            transform.rotation = Quaternion.Slerp(transform.rotation, rot, Time.deltaTime * 5.0f);
        }

        if (animator != null)
        {
            animator.SetBool("IsRunning", false);
        }
    }

    /// <summary>
    /// Orol oqsoqoli bilan erkin donishmandona muloqot va omon qolish maslahatlari:
    /// </summary>
    public void TriggerDialogue(FirstPersonPlayerController p)
    {
        if (p == null) return;

        string[] elderDialogues = new string[]
        {
            Loc.T(
                "<color=#FFD700>👴 <b>Orol Oqsoqoli:</b></color> 'Xush ko'ribmiz, o'g'lim! Men sodiq itim Bo'ron bilan shu orolda ko'p yillardan beri yashayman. Bu orol sirlarga to'la, bemalol o'rmon va qoyalarni kashf et!'",
                "<color=#FFD700>👴 <b>Island Elder:</b></color> 'Welcome, son! I have lived on this island for many years with my loyal dog Storm. This island holds many secrets—explore the woods and cliffs freely!'",
                "<color=#FFD700>👴 <b>Старейшина:</b></color> 'Добро пожаловать, сынок! Я живу на этом острове много лет со своим верным псом Бурей. Остров полон тайн — смело исследуй леса и скалы!'"
            ),
            Loc.T(
                "<color=#FFD700>👴 <b>Orol Oqsoqoli:</b></color> 'Baland qoyalardan sakrashni xohlasang, mendan [B] orqali <b>Parashyut</b> yasab ol! Oddiy parashyut bir martalik, lekin uni <b>Mustahkam Parashyut</b>ga kuchaytirsang, ancha uzoqqa uchib, 3 martagacha xavfsiz qo'na olasan!'",
                "<color=#FFD700>👴 <b>Island Elder:</b></color> 'If you want to leap from high cliffs, get a <b>Parachute</b> from my shop [B]! A basic parachute has 1 use, but upgrading to the <b>Reinforced Parachute</b> lets you glide farther and land safely up to 3 times!'",
                "<color=#FFD700>👴 <b>Старейшина:</b></color> 'Хочешь прыгать с высоких скал — возьми у меня в лавке [B] <b>Парашют</b>! Обычный на 1 прыжок, а <b>Усиленный парашют</b> позволит лететь дальше и приземляться до 3 раз!'"
            ),
            Loc.T(
                "<color=#FFD700>👴 <b>Orol Oqsoqoli:</b></color> 'Tunda o'rmon qorong'usida yolg'iz qolma! Zombi va maxluqlar faqat olovdan qo'rqadi. Har doim [H] bilan mash'ala yoq yoki [T] bilan gulxan atrofida bo'l.'",
                "<color=#FFD700>👴 <b>Island Elder:</b></color> 'Never stay alone in the dark forest at night! Zombies and monsters fear fire. Always light a torch with [H] or stay near a campfire [T].'",
                "<color=#FFD700>👴 <b>Старейшина:</b></color> 'Не оставайся один в тёмном лесу ночью! Зомби и монстры боятся огня. Всегда держи факел [H] или оставайся у костра [T].'"
            ),
            Loc.T(
                "<color=#FFD700>👴 <b>Orol Oqsoqoli:</b></color> 'Daraxtlar chopib yog'och, toshlar to'plab [Z] tugmasi orqali o'z qal'ang va xavfsiz uyingni qurishing mumkin. Resurslaringni esa mening do'konimda [B] foydali qurollarga almashtira olasan!'",
                "<color=#FFD700>👴 <b>Island Elder:</b></color> 'Chop trees for wood, gather stones, and press [Z] to build your own fortress and safe house. Trade your resources at my shop [B] for useful gear!'",
                "<color=#FFD700>👴 <b>Старейшина:</b></color> 'Руби деревья, собирай камни и нажми [Z], чтобы построить крепость и безопасный дом. А в моей лавке [B] можно обменять ресурсы на снаряжение!'"
            ),
            Loc.T(
                "<color=#FFD700>👴 <b>Orol Oqsoqoli:</b></color> 'Agar qattiq charchasang, kemadagi kapitan kayutasiga tushib to'shakda dam ol [E], yoki mening gulxanim yonida Bo'ron bilan birga o'tirib jon saqla!'",
                "<color=#FFD700>👴 <b>Island Elder:</b></color> 'If you get exhausted, head to the ship captain's cabin and rest on the bed [E], or sit by my campfire with Storm to stay safe!'",
                "<color=#FFD700>👴 <b>Старейшина:</b></color> 'Если сильно устанешь, отдохни на кровати в каюте капитана на корабле [E] или посиди у моего костра вместе с Бурей!'"
            )
        };

        string text = elderDialogues[dialogueIndex % elderDialogues.Length];
        dialogueIndex++;

        p.ShowNotification(text, 8.0f);
    }

    private void EnsureCombatSpear()
    {
        HermitIntroCinematic.AttachSpearToHermit(gameObject);
    }

    private GameObject GetHermitSpear()
    {
        HermitIntroCinematic.AttachSpearToHermit(gameObject);
        foreach (Transform ch in GetComponentsInChildren<Transform>(true))
        {
            if (ch.name == "Hermit_Combat_Spear") return ch.gameObject;
        }
        return null;
    }

    bool CheckForThreatsAndDefend()
    {
        float dt = Time.deltaTime;
        Transform nearestTarget = null;
        float closestDist = 26.0f;

        // 1. Yaqin atrofdagi maxluqlarni tekshirish:
        var monsters = IslandMonsterAI.AllActiveMonsters;
        for (int i = 0; i < monsters.Count; i++)
        {
            IslandMonsterAI m = monsters[i];
            if (m == null || !m.IsActiveAndVisible) continue;
            float dist = Vector3.Distance(transform.position, m.transform.position);
            if (dist < closestDist)
            {
                closestDist = dist;
                nearestTarget = m.transform;
            }
        }

        if (nearestTarget != null)
        {
            currentState = HermitState.CombatDefense;
            combatEnemy = nearestTarget;
            EnsureCombatSpear();
            GameObject sp = GetHermitSpear();
            if (sp != null) sp.SetActive(true);

            // Dushmanga qarab yuzlanish:
            Vector3 toEnemy = nearestTarget.position - transform.position;
            toEnemy.y = 0f;
            if (toEnemy.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(toEnemy.normalized), turnSpeed * 1.5f * dt);
            }

            if (closestDist > attackRange)
            {
                // Dushmanga qarab tezkor qadam tashlash (devor va to'siqlarni aylanib):
                MoveSafely(toEnemy, 3.2f, dt, 1.5f);
                if (animator != null)
                {
                    animator.SetBool("IsRunning", true);
                    animator.SetBool("IsSprinting", true);
                }
            }
            else
            {
                // Hujum masofasida:
                if (animator != null)
                {
                    animator.SetBool("IsRunning", false);
                }

                if (Time.time - lastStaffAttackTime >= attackCooldown)
                {
                    lastStaffAttackTime = Time.time;
                    StartCoroutine(SpearStrikeRoutine());

                    float distToPlayer = (player != null) ? Vector3.Distance(transform.position, player.transform.position) : 999f;
                    bool playerIsNear = (distToPlayer <= 22f);

                    IslandMonsterAI mAI = nearestTarget.GetComponentInParent<IslandMonsterAI>();
                    if (mAI != null)
                    {
                        bool willKill = (mAI.currentHealth <= 48);
                        mAI.TakeDamage(48, transform.position + Vector3.up * 1.2f, transform.forward);

                        if (willKill)
                        {
                            // Foydalanuvchi talabi: Maxluq o'ldirilganda ovoz va xabar FAQAT o'yinchi yaqinida bo'lsa chiqadi:
                            if (playerIsNear && player != null)
                            {
                                if (voiceSource != null)
                                {
                                    voiceSource.pitch = 1.08f;
                                    if (hitSoundClip == null) hitSoundClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HitSound.wav");
                                    if (hitSoundClip != null) voiceSource.PlayOneShot(hitSoundClip, 1.0f * IslandDemoMenuManager.SfxVolume);
                                }
                                player.ShowNotification(Loc.T(
                                    "<color=#FFD700>👴 <b>Orol Oqsoqoli:</b></color> 'Yovuz maxluq yer tishladi! Nayzamiz oromgohimizni asradi!'",
                                    "<color=#FFD700>👴 <b>Island Elder:</b></color> 'The vile beast is down! Our spear protected the camp!'",
                                    "<color=#FFD700>👴 <b>Старейшина:</b></color> 'Злое чудовище повержено! Наше копьё защитило лагерь!'"
                                ), 4.0f);
                            }
                        }
                        else if (playerIsNear && player != null)
                        {
                            player.ShowNotification(Loc.T(
                                "<color=#FFD700>👴 <b>Orol Oqsoqoli:</b></color> 'Qora orol maxluqi, orqaga chekin!' O'tkir jangovar nayza bilan sanchib zarba berdi! (-48 HP)",
                                "<color=#FFD700>👴 <b>Island Elder:</b></color> 'Back off, dark island beast!' Struck with his sharp spear! (-48 HP)",
                                "<color=#FFD700>👴 <b>Старейшина:</b></color> 'Отступи, тёмный зверь!' Ударил острым копьём! (-48 HP)"
                            ), 2.5f);
                        }
                    }

                    IslandGoreSystem.SpawnBloodSpray(transform.position + transform.forward * 1.5f + Vector3.up * 1.2f, Vector3.up, 20);
                }
            }
            return true;
        }

        if (currentState == HermitState.CombatDefense)
        {
            GameObject sp = GetHermitSpear();
            if (sp != null) sp.SetActive(true);
            bool isNight = (DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight);
            currentState = isNight ? HermitState.WarmingAtFire : HermitState.IdlingAtWaypoint;
        }
        return false;
    }

    private IEnumerator SpearStrikeRoutine()
    {
        GameObject spear = GetHermitSpear();
        if (spear == null) yield break;

        HermitSpearGripAligner aligner = spear.GetComponent<HermitSpearGripAligner>();
        if (aligner != null)
        {
            float elapsed = 0f;
            float dur = 0.32f;
            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / dur);
                aligner.thrustAmount = Mathf.Sin(t * Mathf.PI);
                yield return null;
            }
            aligner.thrustAmount = 0f;
            yield break;
        }

        Vector3 initPos = spear.transform.localPosition;
        Quaternion initRot = spear.transform.localRotation;
        float el = 0f;
        float duration = 0.32f;
        while (el < duration)
        {
            el += Time.deltaTime;
            float t = el / duration;
            float thrust = Mathf.Sin(t * Mathf.PI) * 0.75f;
            spear.transform.localPosition = initPos + Vector3.forward * thrust;
            spear.transform.localRotation = initRot * Quaternion.Euler(thrust * 15f, 0f, 0f);
            yield return null;
        }
        spear.transform.localPosition = initPos;
        spear.transform.localRotation = initRot;
    }
}
