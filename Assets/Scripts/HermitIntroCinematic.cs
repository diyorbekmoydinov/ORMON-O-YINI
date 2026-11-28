using UnityEngine;
using System.Collections;

/// <summary>
/// Orol Oqsoqoli Shinam Uyi va Kutilmagan Hujum Kinematik Sahnalashtirishi (Hermit Intro Cinematic).
/// 1. O'yinchi uyga kirganda avval Oqsoqol bilan sokin suhbatlashadi.
/// 2. So'ng eshik ortidan dahshatli maxluq tovushlari eshitiladi va sekin-asta eshikdan maxluq kirib keladi.
/// 3. Orol Oqsoqoli stoldan sapchib turib, oyboltasi bilan maxluqning boshini BIR URISHDA UZIB TASHLAYDI!
/// 4. Bosh polga sachrab dumalaydi, qon otiladi, maxluq tanasi polga butunlay qulaydi va tutun bo'lib yo'qoladi (bosh va qon qoladi).
/// 5. Oqsoqol orol qarg'ishini tushuntirib, qurollarni beradi va personaj harakatini qayta yoqadi.
/// (Oqsoqolning ovoz fayllari olib tashlangan - faqat tushunarli o'zbekcha subtitrlar ko'rsatiladi).
/// </summary>
public class HermitIntroCinematic : MonoBehaviour
{
    public static HermitIntroCinematic Instance { get; private set; }
    public static bool isCinematicPlaying = false;

    [Header("Holat")]
    public bool hasPlayedIntro = false;
    private bool isExecutingRoutine = false;

    [Header("Qo'rqinchli Tovushlar (Faqat Maxluq va Zarb Ovozlar)")]
    private AudioSource audioSource;
    private AudioClip sfxThunderRumble;
    private AudioClip sfxZombieRoar;
    private AudioClip sfxZombieAttack;
    private AudioClip sfxDecapitateHit;
    private AudioClip sfxWoodChop;
    private AudioClip sfxZombieDeath;

    [Header("Subtitr va GUI")]
    private string currentSubtitle = "";
    private float subtitleTimer = 0f;
    private GUIStyle subtitleStyle;
    private GUIStyle cachedHousePromptStyle;
    private Texture2D boxBgTexture;

    private FirstPersonPlayerController player;
    private GameObject monsterObj;
    private GameObject severedHeadObj;

    // Haqiqiy oybolta zarbasi (suyaklar orqali tabiiy egilishsiz bosh uzish harakati):
    private bool isAxeStrikeActive = false;
    private Transform strikeSpineBone;
    private Transform strikeChestBone;
    private Transform strikeRightUpperArm;
    private Transform strikeRightLowerArm;
    private Transform strikeLeftUpperArm;
    private float strikeSpineYaw = 0f;
    private float strikeSpinePitch = 0f;
    private float strikeArmRaise = 0f;
    private float strikeArmSweep = 0f;
    private float strikeForearmBend = 0f;

    void LateUpdate()
    {
        if (!isAxeStrikeActive) return;

        if (strikeSpineBone != null)
        {
            strikeSpineBone.localRotation *= Quaternion.Euler(strikeSpinePitch * 0.45f, strikeSpineYaw * 0.45f, 0f);
        }
        if (strikeChestBone != null)
        {
            strikeChestBone.localRotation *= Quaternion.Euler(strikeSpinePitch * 0.55f, strikeSpineYaw * 0.55f, 0f);
        }
        if (strikeRightUpperArm != null)
        {
            strikeRightUpperArm.localRotation *= Quaternion.Euler(strikeArmRaise, strikeArmSweep, -strikeArmRaise * 0.25f);
        }
        if (strikeRightLowerArm != null)
        {
            strikeRightLowerArm.localRotation *= Quaternion.Euler(strikeForearmBend, 0f, 0f);
        }
        if (strikeLeftUpperArm != null)
        {
            strikeLeftUpperArm.localRotation *= Quaternion.Euler(strikeArmRaise * 0.35f, -strikeArmSweep * 0.25f, 0f);
        }
    }

    private void CacheHermitStrikeBones(GameObject hermitObj, Animator hermitAnim)
    {
        strikeSpineBone = null;
        strikeChestBone = null;
        strikeRightUpperArm = null;
        strikeRightLowerArm = null;
        strikeLeftUpperArm = null;

        if (hermitAnim != null && hermitAnim.isHuman)
        {
            strikeSpineBone = hermitAnim.GetBoneTransform(HumanBodyBones.Spine);
            strikeChestBone = hermitAnim.GetBoneTransform(HumanBodyBones.UpperChest) ?? hermitAnim.GetBoneTransform(HumanBodyBones.Chest);
            strikeRightUpperArm = hermitAnim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            strikeRightLowerArm = hermitAnim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            strikeLeftUpperArm = hermitAnim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        }

        if (hermitObj != null)
        {
            if (strikeSpineBone == null) strikeSpineBone = FindChildRecursive(hermitObj.transform, "Spine");
            if (strikeChestBone == null) strikeChestBone = FindChildRecursive(hermitObj.transform, "Spine2") ?? FindChildRecursive(hermitObj.transform, "Spine1");
            if (strikeRightUpperArm == null) strikeRightUpperArm = FindChildRecursive(hermitObj.transform, "RightArm");
            if (strikeRightLowerArm == null) strikeRightLowerArm = FindChildRecursive(hermitObj.transform, "RightForeArm");
            if (strikeLeftUpperArm == null) strikeLeftUpperArm = FindChildRecursive(hermitObj.transform, "LeftArm");
        }
    }

    private void SetHermitAnim(Animator anim, string stateName, bool isRunning, bool hasWeapon, float speed = 1.0f)
    {
        if (anim == null) return;
        anim.speed = speed;
        anim.SetBool("IsCrouching", false);
        anim.SetBool("IsSprinting", false);
        anim.SetBool("IsGrounded", true);
        anim.SetBool("IsRunning", isRunning);
        anim.SetBool("HasWeapon", hasWeapon);

        if (anim.HasState(0, Animator.StringToHash(stateName)))
        {
            anim.CrossFade(stateName, 0.12f, 0);
        }
    }

    void Awake()
    {
        Instance = this;
        if (PlayerPrefs.GetInt("HermitCinematicWatched", 0) == 1)
        {
            hasPlayedIntro = true;
        }
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0.35f;

        LoadAudioClips();
    }

    void LoadAudioClips()
    {
        sfxThunderRumble = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Thunder.ogg")
                        ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/ThunderRumble.wav");
        sfxZombieRoar = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/RealZombie_Roar.wav");
        sfxZombieAttack = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/RealZombie_Attack.wav");
        sfxDecapitateHit = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HeadshotImpact.wav");
        sfxWoodChop = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_WoodChop.ogg")
                   ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/WoodChop.wav");
        sfxZombieDeath = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/RealZombie_Death.wav");
    }

    private bool isPlayerInsideHousePrompt = false;

    void Update()
    {
        if (subtitleTimer > 0f)
        {
            subtitleTimer -= Time.deltaTime;
            if (subtitleTimer <= 0f) currentSubtitle = "";
        }

        if (hasPlayedIntro || isExecutingRoutine)
        {
            isPlayerInsideHousePrompt = false;
            return;
        }

        if (player == null)
        {
            player = FirstPersonPlayerController.Instance ?? FindAnyObjectByType<FirstPersonPlayerController>();
        }

        if (player != null && IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.houseTransform != null)
        {
            // O'yinchi faqat va faqat uy eshigidan ichkariga to'liq kirganidagina (local.z <= 2.1f):
            Vector3 localP = IslandHermitCamp.Instance.houseTransform.InverseTransformPoint(player.transform.position);
            bool isInside = (localP.x >= -4.5f && localP.x <= 1.5f &&
                             localP.z >= -1.8f && localP.z <= 2.1f &&
                             localP.y >= 0.05f && localP.y <= 3.5f);

            isPlayerInsideHousePrompt = isInside;

            // Foydalanuvchi talabiga binoan: Uyga kirgandan so'ng [E] bosilgandagina kinematika boshlanadi:
            if (isInside && Input.GetKeyDown(KeyCode.E))
            {
                IslandInteractionFocus.ConsumeThisFrame();
                isPlayerInsideHousePrompt = false;
                StartCoroutine(PlayCinematicSequence());
            }
        }
        else
        {
            isPlayerInsideHousePrompt = false;
        }
    }

    IEnumerator PlayCinematicSequence()
    {
        isExecutingRoutine = true;
        isCinematicPlaying = true;
        hasPlayedIntro = true;
        PlayerPrefs.SetInt("HermitCinematicWatched", 1);
        PlayerPrefs.Save();

        if (player != null)
        {
            player.isIntroCutsceneActive = true;
            // Personajning o'z tanasi (qizil sharf/bo'yin) kamerani mutlaqo to'smasligi uchun darhol yashirish:
            player.HideBodyFromFirstPersonCamera();
            if (player.characterBodyTransform != null)
            {
                foreach (var r in player.characterBodyTransform.GetComponentsInChildren<Renderer>(true))
                {
                    if (r != null) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                }
            }

            // O'yinchini uy ichidagi hech narsa to'smaydigan ochiq ko'rish nuqtasiga silliq joylashtirish:
            Vector3 clearViewSpot = transform.TransformPoint(new Vector3(-1.35f, 0.35f, 0.35f));
            CharacterController pcc = player.GetComponent<CharacterController>();
            if (pcc != null) pcc.enabled = false;
            player.transform.position = clearViewSpot;
            Physics.SyncTransforms();
            if (pcc != null) pcc.enabled = true;
            if (player.cameraTransform != null)
            {
                player.cameraTransform.localPosition = new Vector3(0f, 1.55f, 0f);
            }
        }

        Transform houseTransform = transform;
        IslandHermitCamp camp = IslandHermitCamp.Instance;
        GameObject hermitObj = (camp != null) ? camp.hermitObject : GameObject.Find("Orol_Oqsoqoli_Hermit");
        Animator hermitAnim = (hermitObj != null) ? hermitObj.GetComponent<Animator>() : null;

        // Oqsoqol stol ustida turadi:
        Vector3 tablePos = houseTransform.TransformPoint(new Vector3(0.55f, 0.34f, -1.15f));
        Vector3 doorPos = houseTransform.TransformPoint(new Vector3(-3.01f, 1.2f, 2.5f));

        // =========================================================================
        // 1-BOSQICH: UYGA KIRGANDA TINCH VA SOKIN KASHFIYOT (Ozginadan keyin maxluq keladi):
        // =========================================================================
        ShowSubtitle("<color=#87CEEB>🏡 Shinam Yog'och Kulba: Sovuq okean va dahshatli bo'ron nihoyat ortda qoldi...</color>", 3.8f);
        yield return new WaitForSeconds(3.8f);

        ShowSubtitle("<color=#FFD700>🔥 Kaminning iliq nafasi va xavfsiz boshpana. Nihoyat bir nafas rostlash mumkin...</color>", 4.0f);
        yield return new WaitForSeconds(4.0f);

        // =========================================================================
        // 2-BOSQICH: VAHIMA VA QO'RQINCHLI TOVUSH (Terrifying Suspense Sounds):
        // =========================================================================
        bool stormCloudsOutside = IslandWeatherSystem.Instance != null && IslandWeatherSystem.Instance.CloudCoverage >= 0.60f;
        if (stormCloudsOutside && sfxThunderRumble != null && audioSource != null)
        {
            audioSource.PlayOneShot(sfxThunderRumble, 1.0f * IslandDemoMenuManager.SfxVolume);
        }
        yield return new WaitForSeconds(1.2f);

        if (sfxZombieRoar != null && audioSource != null)
        {
            audioSource.pitch = 0.72f; // Past, vahimali, qonxo'r o'kirish
            audioSource.PlayOneShot(sfxZombieRoar, 1.3f * IslandDemoMenuManager.SfxVolume);
        }

        ShowSubtitle("<color=#FF4500>⚠️ VAHIMA: Kulba eshigi ortidan og'ir qadam tovushlari va dahshatli o'kirish eshitilmoqda! Xavf yaqinlashmoqda!</color>", 4.2f);

        // O'yinchi kamerasini eshik tomon silliq burish (Pan to door):
        if (player != null && player.cameraTransform != null)
        {
            float panElapsed = 0f;
            Quaternion camStart = player.cameraTransform.rotation;
            Vector3 toDoor = (doorPos - player.cameraTransform.position).normalized;
            Quaternion camTarget = Quaternion.LookRotation(toDoor);
            while (panElapsed < 2.2f)
            {
                panElapsed += Time.deltaTime;
                player.cameraTransform.rotation = Quaternion.Slerp(camStart, camTarget, panElapsed / 2.2f);
                yield return null;
            }
        }
        else
        {
            yield return new WaitForSeconds(2.2f);
        }

        // =========================================================================
        // 3-BOSQICH: MAXLUQ ESHIKDAN SEKIN-ASTA KIRIB KELADI (Slow Creepy Monster Entry):
        // =========================================================================
        Vector3 monsterSpawnLocal = new Vector3(-3.01f, 0.35f, 4.4f);
        Vector3 monsterSpawnWorld = houseTransform.TransformPoint(monsterSpawnLocal);

        GameObject monsterPrefab = null;
        monsterPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Zombie/Prefabs/Zombie1.prefab");
        if (monsterPrefab == null)
        {
            monsterPrefab = IslandAssetRegistry.Load<GameObject>("Assets/BookHeadMonster/URP/Prefabs/BookHeadMonster_withBlood.prefab");
        }
        if (monsterPrefab != null)
        {
            monsterObj = Instantiate(monsterPrefab, monsterSpawnWorld, houseTransform.rotation * Quaternion.Euler(0f, 180f, 0f));
            monsterObj.name = "Cinematic_Invader_Monster";
            FixMaterialsToURP(monsterObj);
        }
        else
        {
            monsterObj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            monsterObj.transform.position = monsterSpawnWorld;
            monsterObj.transform.rotation = houseTransform.rotation * Quaternion.Euler(0f, 180f, 0f);
            monsterObj.name = "Cinematic_Invader_Monster";
        }

        Animator monsterAnim = monsterObj.GetComponent<Animator>();
        if (monsterAnim != null)
        {
            monsterAnim.Play("Z_Walk_InPlace");
        }

        if (sfxZombieAttack != null && audioSource != null)
        {
            audioSource.pitch = 0.85f;
            audioSource.PlayOneShot(sfxZombieAttack, 1.1f * IslandDemoMenuManager.SfxVolume);
        }

        ShowSubtitle("<color=#FF2222>💀 QONXO'R MAXLUQ: U o'rmon qa'ridan sizning izingizdan kelgan! Qochishga joy yo'q!</color>", 4.5f);

        // Maxluq eshikdan sekin-asta, qadam-baqadam 6.2 soniya davomida ichkariga kiradi:
        Vector3 monsterTargetLocal = new Vector3(-2.85f, 0.35f, 1.35f);
        Vector3 monsterTargetWorld = houseTransform.TransformPoint(monsterTargetLocal);

        float creepDur = 6.2f;
        float creepElapsed = 0f;
        Vector3 mStartP = monsterObj.transform.position;
        while (creepElapsed < creepDur)
        {
            creepElapsed += Time.deltaTime;
            float t = creepElapsed / creepDur;
            if (monsterObj != null)
            {
                monsterObj.transform.position = Vector3.Lerp(mStartP, monsterTargetWorld, t);
            }
            yield return null;
        }

        // =========================================================================
        // 4-BOSQICH: CHOL TASHQARIDAN SHIDDAT BILAN YUGURIB KIRADI:
        // =========================================================================
        ShowSubtitle("<color=#FFD700>👴 Orol Oqsoqoli:</color> <b>'Hax! Qonxo'r iblis! Mening boshpanamga va musofirga teginishga qanday jur'at etding?!'</b>", 3.2f);

        // Oqsoqol qo'liga haqiqiy oybolta berish:
        AttachSpearToHermit(hermitObj);
        CacheHermitStrikeBones(hermitObj, hermitAnim);

        // Oqsoqol tashqarida eshik ostonasiga tik holatda joylanadi:
        Vector3 hermitDoorOutside = houseTransform.TransformPoint(new Vector3(-3.01f, 0.36f, 3.8f));
        if (hermitObj != null)
        {
            hermitObj.transform.position = hermitDoorOutside;
            hermitObj.transform.rotation = houseTransform.rotation * Quaternion.Euler(0f, 180f, 0f);
        }

        // Qat'iy tik yugurish (Unarmed_Run — eski otishmadagi miltiq ushlash pozasiga o'tmasligi uchun HasWeapon = false!):
        SetHermitAnim(hermitAnim, "Unarmed_Run", true, false, 1.05f);

        // Oqsoqol maxluqning yonginasiga (zarba masofasiga) shiddat bilan yugurib kiradi:
        Vector3 strikeDirFromMonster = (hermitDoorOutside - monsterTargetWorld);
        strikeDirFromMonster.y = 0f;
        if (strikeDirFromMonster.sqrMagnitude < 0.01f) strikeDirFromMonster = houseTransform.forward;
        strikeDirFromMonster.Normalize();
        Vector3 hermitStrikePos = monsterTargetWorld + strikeDirFromMonster * 1.15f;
        hermitStrikePos.y = houseTransform.position.y + 0.36f;

        float runElapsed = 0f;
        float runDur = 0.95f;
        while (runElapsed < runDur)
        {
            runElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(runElapsed / runDur);
            if (hermitObj != null)
            {
                Vector3 p = Vector3.Lerp(hermitDoorOutside, hermitStrikePos, t);
                p.y = houseTransform.position.y + 0.36f;
                hermitObj.transform.position = p;
                Vector3 toMon = (monsterTargetWorld - p);
                toMon.y = 0f;
                if (toMon.sqrMagnitude > 0.01f) hermitObj.transform.rotation = Quaternion.LookRotation(toMon);
            }
            yield return null;
        }

        // Tik tabiiy holatga o'tish (miltiq ushlagan pozaga o'tmasdan, bolta zarbasini suyaklar orqali berish):
        SetHermitAnim(hermitAnim, "Unarmed_Idle", false, false, 1.0f);

        // =========================================================================
        // 5-BOSQICH: HAQIQIY OYBOLTA ZARBASINI KO'TARISH VA BIR URISHDA BOSHINI UZISH:
        // =========================================================================
        isAxeStrikeActive = true;

        // 5.1. O'ng qo'l va gavdani orqaga burib oyboltani baland ko'tarish (Wind-up: 0.28s):
        float windupDur = 0.28f;
        float wEl = 0f;
        while (wEl < windupDur)
        {
            wEl += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, wEl / windupDur);
            strikeSpineYaw = Mathf.Lerp(0f, 38f, k);
            strikeSpinePitch = Mathf.Lerp(0f, -10f, k);
            strikeArmRaise = Mathf.Lerp(0f, -105f, k);
            strikeArmSweep = Mathf.Lerp(0f, 55f, k);
            strikeForearmBend = Mathf.Lerp(0f, -35f, k);
            yield return null;
        }

        // 5.2. Chaqmoqdek tezlikda bo'yin bo'ylab ko'ndalang oybolta zarbasi (Slash: 0.13s):
        if (sfxWoodChop != null && audioSource != null)
        {
            audioSource.pitch = 1.25f;
            audioSource.PlayOneShot(sfxWoodChop, 0.55f * IslandDemoMenuManager.SfxVolume); // Havoni yorib o'tish tovushi
        }

        Vector3 lungePos = hermitStrikePos - strikeDirFromMonster * 0.22f;
        lungePos.y = houseTransform.position.y + 0.36f;

        float slashDur = 0.13f;
        float sEl = 0f;
        while (sEl < slashDur)
        {
            sEl += Time.deltaTime;
            float k = Mathf.Clamp01(sEl / slashDur);
            float ease = k * k;
            strikeSpineYaw = Mathf.Lerp(38f, -46f, ease);
            strikeSpinePitch = Mathf.Lerp(-10f, 14f, ease);
            strikeArmRaise = Mathf.Lerp(-105f, -22f, ease);
            strikeArmSweep = Mathf.Lerp(55f, -72f, ease);
            strikeForearmBend = Mathf.Lerp(-35f, -10f, ease);
            if (hermitObj != null)
            {
                hermitObj.transform.position = Vector3.Lerp(hermitStrikePos, lungePos, ease);
            }
            yield return null;
        }

        // 5.3. ANIQ ZARBA LAHZASI — BO'YIN KESILISHI, QON FAVVORASI VA KALLA UCHISHI:
        audioSource.pitch = 0.95f;
        if (sfxDecapitateHit != null && audioSource != null) audioSource.PlayOneShot(sfxDecapitateHit, 1.4f * IslandDemoMenuManager.SfxVolume);
        if (sfxWoodChop != null && audioSource != null) audioSource.PlayOneShot(sfxWoodChop, 1.15f * IslandDemoMenuManager.SfxVolume);
        if (sfxZombieDeath != null && audioSource != null) audioSource.PlayOneShot(sfxZombieDeath, 1.0f * IslandDemoMenuManager.SfxVolume);

        // Qisqa kinematik kamera silkinishi (Impact punch):
        if (player != null && player.cameraTransform != null)
        {
            StartCoroutine(PlayImpactCameraPunch(player.cameraTransform, 0.055f, 0.18f));
        }

        // Bosh suyagini topish va butunlay ko'rinmas qilish (scale = 0) + qonli kesilgan bo'yin qoldig'i qo'yish:
        Transform headBone = FindHeadBone(monsterObj);
        Vector3 decapHeadWorldPos = (headBone != null) ? headBone.position : monsterTargetWorld + Vector3.up * 1.52f;
        if (headBone != null)
        {
            Transform neckParent = headBone.parent != null ? headBone.parent : monsterObj.transform;
            CreateBloodyNeckStump(neckParent, decapHeadWorldPos);
            headBone.localScale = Vector3.zero;
            foreach (Transform ch in headBone.GetComponentsInChildren<Transform>(true))
            {
                ch.localScale = Vector3.zero;
            }
        }

        // Kesilgan realistik zombi kallasini zarba yo'nalishida uchirish:
        severedHeadObj = CreateSeveredHead(decapHeadWorldPos);
        Rigidbody headRb = severedHeadObj.GetComponent<Rigidbody>();
        if (headRb != null)
        {
            Vector3 slashRight = hermitObj != null ? -hermitObj.transform.right : houseTransform.TransformDirection(new Vector3(-1f, 0f, 0f));
            Vector3 slashFwd = hermitObj != null ? hermitObj.transform.forward : -houseTransform.forward;
            Vector3 headImpulse = (slashRight * 2.1f + slashFwd * 2.4f + Vector3.up * 2.6f);
            headRb.AddForce(headImpulse * 2.2f, ForceMode.Impulse);
            headRb.AddTorque(new Vector3(18f, 26f, -22f), ForceMode.Impulse);
        }

        // Bo'yindan kuchli real qon favvorasi (URP crimson particles + pol qon hovuzi):
        SpawnDecapitationBlood(decapHeadWorldPos, houseTransform);

        // 5.4. Oybolta zarbasini silliq tugatib tik turishga qaytish (Follow-through: 0.36s):
        // Shu paytda boshsiz zombi avval bir qadam orqaga chayqalib, so'ng og'ir gursillab polga qulaydi!
        if (monsterAnim != null) monsterAnim.enabled = false;
        Vector3 mStartP2 = monsterObj != null ? monsterObj.transform.position : monsterTargetWorld;
        Quaternion startMrot = monsterObj != null ? monsterObj.transform.rotation : Quaternion.identity;
        Vector3 staggerDir = (hermitObj != null) ? hermitObj.transform.forward : -houseTransform.forward;
        staggerDir.y = 0f;
        staggerDir.Normalize();

        float recoverDur = 0.36f;
        float rEl = 0f;
        while (rEl < recoverDur)
        {
            rEl += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, rEl / recoverDur);
            strikeSpineYaw = Mathf.Lerp(-46f, 0f, k);
            strikeSpinePitch = Mathf.Lerp(14f, 0f, k);
            strikeArmRaise = Mathf.Lerp(-22f, 0f, k);
            strikeArmSweep = Mathf.Lerp(-72f, 0f, k);
            strikeForearmBend = Mathf.Lerp(-10f, 0f, k);

            // Boshsiz tana avval biroz orqaga chayqaladi va egiladi:
            if (monsterObj != null)
            {
                Vector3 stagPos = mStartP2 + staggerDir * (0.28f * k);
                stagPos.y = houseTransform.position.y + 0.35f;
                monsterObj.transform.position = stagPos;
                monsterObj.transform.rotation = Quaternion.Slerp(startMrot, Quaternion.Euler(-22f, startMrot.eulerAngles.y, 6f), k);
            }
            yield return null;
        }

        isAxeStrikeActive = false;

        // 5.5. Boshsiz zombi tanasi og'irlik bilan polga qulab yotadi (Hech qanday cho'kkalashsiz):
        if (monsterObj != null)
        {
            float fallDur = 0.44f;
            float fallElapsed = 0f;
            Quaternion midRot = monsterObj.transform.rotation;
            Quaternion flatRot = Quaternion.Euler(-90f, startMrot.eulerAngles.y, 4f);
            Vector3 midPos = monsterObj.transform.position;
            Vector3 flatPos = midPos + staggerDir * 0.45f;
            flatPos.y = houseTransform.position.y + 0.40f;

            while (fallElapsed < fallDur)
            {
                fallElapsed += Time.deltaTime;
                float t = Mathf.Clamp01(fallElapsed / fallDur);
                float accel = t * t; // Gravitatsiya bilan tezlashib qulash
                if (monsterObj != null)
                {
                    monsterObj.transform.rotation = Quaternion.Slerp(midRot, flatRot, accel);
                    monsterObj.transform.position = Vector3.Lerp(midPos, flatPos, accel);
                }
                yield return null;
            }
        }

        yield return new WaitForSeconds(1.6f);

        // O'lik zombi tanasi tutun bo'lib yo'qoladi (Eshik ochiq va ozoda qoladi, qon va kalla qoladi):
        if (monsterObj != null)
        {
            SpawnDissolveSmoke(monsterObj.transform.position, houseTransform);
            Destroy(monsterObj);
            monsterObj = null;
        }

        // =========================================================================
        // 6-BOSQICH: OQSOQOL O'YINCHIGA YUZLANIB BATAFSIL SUHBATLASHADI ("sal koproq qilgin", ovozlar o'chirilgan):
        // =========================================================================
        if (hermitObj != null && player != null)
        {
            Vector3 toPlayer = (player.transform.position - hermitObj.transform.position);
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > 0.01f) hermitObj.transform.rotation = Quaternion.LookRotation(toPlayer);
        }
        SetHermitAnim(hermitAnim, "Unarmed_Idle", false, false, 1.0f);

        ShowSubtitle("<color=#FFD700>👴 Orol Oqsoqoli:</color> 'Nafasingni rostla, musofir! Bu yer xavfsiz boshpana. Dengizdagi dahshatli bo'rondan so'ng zo'rg'a omon qolganga o'xshaysan...'", 5.8f);
        yield return new WaitForSeconds(6.0f);

        ShowSubtitle("<color=#FFD700>👴 Orol Oqsoqoli:</color> 'Mening ismim Qosim oqsoqol. 15 yildirki, mana shu qadimiy orolda yakka-yolg'iz yashab, tirik qolish sirlarini o'rganib kelaman.'", 5.8f);
        yield return new WaitForSeconds(6.0f);

        ShowSubtitle("<color=#FFD700>👴 Orol Oqsoqoli:</color> 'Ko'rdingmi? Bu orol shunchaki orol emas — u qadimiy qarg'ish girdobida! Quyosh botib shom tushishi bilanoq, o'rmon qa'ridan mana shunday qonxo'r maxluqlar tiriladi.'", 6.0f);
        yield return new WaitForSeconds(6.2f);

        ShowSubtitle("<color=#FFD700>👴 Orol Oqsoqoli:</color> 'Ularning yagona ashaddiy dushmani — bu <b>MUQADDAS OLOV</b> va mustahkam yog'och boshpana! Olov bor joyga bu maxluqlar aslo yaqinlasha olmaydi.'", 6.0f);
        yield return new WaitForSeconds(6.2f);

        ShowSubtitle("<color=#FFD700>👴 Orol Oqsoqoli:</color> 'Mana bu boshlang'ich qurollar, o'tin va mash'alani ol. Bu kulbada xohlagancha yashashing, divanda dam olib kuch to'plashing mumkin!'", 6.0f);
        yield return new WaitForSeconds(6.2f);

        // =========================================================================
        // 7-BOSQICH: QUROL VA BUYUMLARNI BERISH, OQSOQOL BOLTANI TOPSHIRADI:
        if (player != null)
        {
            player.woodCount += 15;
            player.stoneCount += 10;
            player.hasFlint = true;
            player.hasTorch = true;
            if (player.torchBurnRemaining <= 0f)
            {
                player.torchBurnRemaining = player.torchMaxBurnSeconds;
            }

            // Foydalanuvchi talabiga asosan: Bolta bevosita qo'lga berilmaydi, uy oldidagi kundada sanchilgan bo'lib turadi!
            // O'yinchi eshikdan tashqariga chiqib, yog'och kundadagi boltani [E] bilan sug'urib oladi:
            player.ShowNotification(Loc.T(
                "<color=#7CFC00>✅ 15x Yog'och, 10x Tosh, Chaqmoqtosh va Mash'ala topshirildi!</color>\n<color=#FFE066>🪓 Oqsoqol: \"Eshigim oldidagi yog'och kundada bolta sanchilgan. Borib o'shani [E] bilan sug'urib ol!\"</color>\n<color=#FFD700>🏠 [Z] tugmasi bilan o'zingizga 2 qavatli shinam uy, zina va divan quring!</color>",
                "<color=#7CFC00>✅ 15x Wood, 10x Stones, Flint, and Torch received!</color>\n<color=#FFE066>🪓 Elder: \"An axe is stuck in the log stump outside my door. Go pull it out with [E]!\"</color>\n<color=#FFD700>🏠 Press [Z] to build your own 2-story cozy house, stairs, and sofa!</color>",
                "<color=#7CFC00>✅ Получено 15x Дерева, 10x Камней, Кремень и Факел!</color>\n<color=#FFE066>🪓 Старейшина: \"У двери в пень воткнут топор. Иди и вытащи его [E]!\"</color>\n<color=#FFD700>🏠 Нажмите [Z], чтобы построить уютный 2-этажный дом, лестницу и диван!</color>"
            ), 7.5f);
        }

        // Oqsoqol qo'lidagi haqiqiy jangovar nayzasini mustahkam ushlab turadi:
        if (hermitObj != null)
        {
            AttachSpearToHermit(hermitObj);
        }

        // Oqsoqol shoshmasdan o'zining keng va ochiq ish burchagiga borib o'rnashadi (tik holatda, cho'kkalamay!):
        SetHermitAnim(hermitAnim, "Unarmed_Run", true, false, 0.55f);
        // Oyoqlari pol taxtalari ustida turishi uchun Y = 0.38f (cho'kmaydi):
        Vector3 studySpotWorld = houseTransform.TransformPoint(new Vector3(0.55f, 0.38f, -0.7f));
        if (hermitObj != null)
        {
            float walkToTableDur = 1.8f;
            float walkToTableElapsed = 0f;
            Vector3 hermitP0 = hermitObj.transform.position;
            Vector3 walkDir = studySpotWorld - hermitP0;
            walkDir.y = 0f;
            Quaternion walkRot = walkDir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(walkDir) : hermitObj.transform.rotation;
            while (walkToTableElapsed < walkToTableDur)
            {
                walkToTableElapsed += Time.deltaTime;
                float t = Mathf.Clamp01(walkToTableElapsed / walkToTableDur);
                Vector3 p = Vector3.Lerp(hermitP0, studySpotWorld, t);
                p.y = houseTransform.position.y + 0.38f;
                hermitObj.transform.position = p;
                hermitObj.transform.rotation = Quaternion.Slerp(hermitObj.transform.rotation, walkRot, Time.deltaTime * 8f);
                yield return null;
            }
            hermitObj.transform.position = studySpotWorld;
            hermitObj.transform.rotation = houseTransform.rotation * Quaternion.Euler(0f, -90f, 0f);
        }

        SetHermitAnim(hermitAnim, "Unarmed_Idle", false, false, 1.0f);

        // Oqsoqolni doimiy uy ichida barqaror qilish (stolga yoki devorga qisilib qolmaydi):
        if (hermitObj != null)
        {
            HermitAutonomousAI hermitAI = hermitObj.GetComponent<HermitAutonomousAI>();
            if (hermitAI != null)
            {
                hermitAI.SetStationaryInsideHouse(studySpotWorld);
            }
        }

        // O'yinchi harakati to'liq qayta yoqiladi:
        if (player != null)
        {
            player.isIntroCutsceneActive = false;
            player.ApplyActiveHotbarSlot();
        }
        if (IslandQuestSystem.Instance != null)
        {
            IslandQuestSystem.Instance.OnHermitMet();
        }

        hasPlayedIntro = true;
        PlayerPrefs.SetInt("HermitCinematicWatched", 1);
        PlayerPrefs.Save();
        isCinematicPlaying = false;
        isExecutingRoutine = false;
    }

    Transform FindHeadBone(GameObject root)
    {
        if (root == null) return null;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            string nl = t.name.ToLower();
            if (nl.Contains("head") && !nl.Contains("top") && !nl.Contains("nub"))
            {
                return t;
            }
        }
        return null;
    }

    IEnumerator PlayImpactCameraPunch(Transform camTr, float amount, float duration)
    {
        if (camTr == null) yield break;
        Vector3 baseLocal = camTr.localPosition;
        float el = 0f;
        while (el < duration)
        {
            el += Time.deltaTime;
            float damp = 1f - Mathf.Clamp01(el / duration);
            camTr.localPosition = baseLocal + Random.insideUnitSphere * (amount * damp);
            yield return null;
        }
        camTr.localPosition = baseLocal;
    }

    void CreateBloodyNeckStump(Transform neckParent, Vector3 worldNeckPos)
    {
        if (neckParent == null) return;
        GameObject stump = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stump.name = "Bloody_Neck_Stump_NoPickup";
        stump.transform.SetParent(neckParent, true);
        stump.transform.position = worldNeckPos - Vector3.up * 0.08f;
        stump.transform.localScale = new Vector3(0.14f, 0.04f, 0.14f);
        stump.layer = 2;
        Destroy(stump.GetComponent<Collider>());

        Shader urpLit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");
        Material fleshMat = new Material(urpLit);
        fleshMat.color = new Color(0.42f, 0.03f, 0.03f);
        fleshMat.SetFloat("_Smoothness", 0.78f);
        stump.GetComponent<Renderer>().material = fleshMat;
    }

    GameObject CreateSeveredHead(Vector3 worldPos)
    {
        GameObject headRoot = new GameObject("Severed_Monster_Head_NoPickup");
        headRoot.transform.position = worldPos;
        headRoot.transform.localScale = Vector3.one;
        headRoot.layer = 2; // Layer 2 = Ignore Raycast (qo'lga mutlaqo olib bo'lmaydi!)

        Shader urpLit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");

        // Zombi bosh terisi materiali:
        Material skinMat = new Material(urpLit);
        skinMat.color = new Color(0.32f, 0.35f, 0.28f);
        skinMat.SetFloat("_Smoothness", 0.18f);

        Material bloodCutMat = new Material(urpLit);
        bloodCutMat.color = new Color(0.45f, 0.02f, 0.02f);
        bloodCutMat.SetFloat("_Smoothness", 0.80f);

        Material boneMat = new Material(urpLit);
        boneMat.color = new Color(0.84f, 0.78f, 0.66f);

        // 1. Bosh suyagi (Cranium):
        GameObject cranium = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        cranium.name = "Head_Cranium_NoPickup";
        cranium.transform.SetParent(headRoot.transform, false);
        cranium.transform.localPosition = new Vector3(0f, 0.03f, 0f);
        cranium.transform.localScale = new Vector3(0.24f, 0.27f, 0.27f);
        cranium.layer = 2;
        Destroy(cranium.GetComponent<Collider>());
        cranium.GetComponent<Renderer>().material = skinMat;

        // 2. Jag' va yuz qismi (Jaw):
        GameObject jaw = GameObject.CreatePrimitive(PrimitiveType.Cube);
        jaw.name = "Head_Jaw_NoPickup";
        jaw.transform.SetParent(headRoot.transform, false);
        jaw.transform.localPosition = new Vector3(0f, -0.09f, 0.055f);
        jaw.transform.localRotation = Quaternion.Euler(10f, 0f, 0f);
        jaw.transform.localScale = new Vector3(0.15f, 0.11f, 0.15f);
        jaw.layer = 2;
        Destroy(jaw.GetComponent<Collider>());
        jaw.GetComponent<Renderer>().material = skinMat;

        // 3. Kesilgan qonli bo'yin qismi va oq umurtqa suyagi:
        GameObject neckCut = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        neckCut.name = "Head_NeckCut_NoPickup";
        neckCut.transform.SetParent(headRoot.transform, false);
        neckCut.transform.localPosition = new Vector3(0f, -0.145f, -0.01f);
        neckCut.transform.localScale = new Vector3(0.13f, 0.025f, 0.13f);
        neckCut.layer = 2;
        Destroy(neckCut.GetComponent<Collider>());
        neckCut.GetComponent<Renderer>().material = bloodCutMat;

        GameObject spineBit = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        spineBit.name = "Head_Spine_NoPickup";
        spineBit.transform.SetParent(headRoot.transform, false);
        spineBit.transform.localPosition = new Vector3(0f, -0.165f, -0.02f);
        spineBit.transform.localScale = new Vector3(0.035f, 0.028f, 0.035f);
        spineBit.layer = 2;
        Destroy(spineBit.GetComponent<Collider>());
        spineBit.GetComponent<Renderer>().material = boneMat;

        // 4. Qonli ochiq og'iz va ko'z chuqurliklari:
        GameObject mouth = GameObject.CreatePrimitive(PrimitiveType.Cube);
        mouth.name = "Head_Mouth_NoPickup";
        mouth.transform.SetParent(headRoot.transform, false);
        mouth.transform.localPosition = new Vector3(0f, -0.085f, 0.125f);
        mouth.transform.localScale = new Vector3(0.095f, 0.045f, 0.03f);
        mouth.layer = 2;
        Destroy(mouth.GetComponent<Collider>());
        mouth.GetComponent<Renderer>().material = bloodCutMat;

        Material eyeMat = new Material(urpLit);
        eyeMat.color = new Color(0.85f, 0.10f, 0.05f);
        eyeMat.EnableKeyword("_EMISSION");
        eyeMat.SetColor("_EmissionColor", new Color(0.9f, 0.1f, 0.05f) * 1.4f);

        for (int e = -1; e <= 1; e += 2)
        {
            GameObject eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            eye.name = $"Eye_{e}_NoPickup";
            eye.transform.SetParent(headRoot.transform, false);
            eye.transform.localPosition = new Vector3(e * 0.052f, 0.025f, 0.122f);
            eye.transform.localScale = Vector3.one * 0.036f;
            eye.layer = 2;
            Destroy(eye.GetComponent<Collider>());
            eye.GetComponent<Renderer>().material = eyeMat;
        }

        Rigidbody rb = headRoot.AddComponent<Rigidbody>();
        rb.mass = 3.2f;
        rb.linearDamping = 0.45f;
        rb.angularDamping = 0.65f;

        SphereCollider sc = headRoot.AddComponent<SphereCollider>();
        sc.radius = 0.16f;

        // Yerga tushgandan so'ng (2.8 soniya) fizikani to'xtatish va colliderrni butunlay yo'q qilish:
        StartCoroutine(DisableSeveredHeadPhysics(headRoot, sc, rb));

        // 20 soniyadan keyin kesilgan kallani xaritadan butunlay tozalash:
        Destroy(headRoot, 20.0f);

        return headRoot;
    }

    IEnumerator DisableSeveredHeadPhysics(GameObject head, SphereCollider sc, Rigidbody rb)
    {
        yield return new WaitForSeconds(2.5f);
        if (sc != null) Destroy(sc);
        if (rb != null)
        {
            rb.isKinematic = true;
            rb.useGravity = false;
        }
    }

    void SpawnDecapitationBlood(Vector3 bloodPos, Transform houseTransform)
    {
        GameObject bloodFx = new GameObject("Decapitation_Blood_FX");
        bloodFx.transform.position = bloodPos;
        bloodFx.transform.SetParent(houseTransform, true);

        ParticleSystem ps = bloodFx.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 3.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
        main.startColor = new Color(0.55f, 0.02f, 0.02f, 0.96f);
        main.gravityModifier = 1.8f;
        main.maxParticles = 140;
        main.loop = false;

        var emission = ps.emission;
        emission.rateOverTime = 0;
        emission.SetBursts(new ParticleSystem.Burst[]
        {
            new ParticleSystem.Burst(0.0f, 65, 95),
            new ParticleSystem.Burst(0.18f, 25, 40)
        });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 32f;
        shape.radius = 0.06f;

        // URP uchun haqiqiy qon zarrachasi materiali (pushti kvadrat chiqmasligi uchun!):
        var psr = bloodFx.GetComponent<ParticleSystemRenderer>();
        if (psr != null)
        {
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            Shader pShader = IslandAssetRegistry.FindTransparentShader();
            if (pShader != null)
            {
                Texture2D dropTex = IslandGoreSystem.GetBloodDropletTexture();
                Material pMat = new Material(pShader);
                if (dropTex != null)
                {
                    if (pMat.HasProperty("_BaseMap")) pMat.SetTexture("_BaseMap", dropTex);
                    pMat.mainTexture = dropTex;
                }
                pMat.color = new Color(0.52f, 0.015f, 0.015f, 0.95f);
                if (pMat.HasProperty("_BaseColor")) pMat.SetColor("_BaseColor", pMat.color);
                if (pMat.HasProperty("_UseVertexColor")) pMat.SetFloat("_UseVertexColor", 1f);
                if (pMat.HasProperty("_SrcBlend")) pMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (pMat.HasProperty("_DstBlend")) pMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (pMat.HasProperty("_ZWrite")) pMat.SetInt("_ZWrite", 0);
                pMat.renderQueue = 3020;
                psr.material = pMat;
            }
        }

        // Poldagi katta qon hovuzi (Blood Puddle):
        GameObject bloodPuddle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        bloodPuddle.name = "Blood_Puddle_Floor";
        bloodPuddle.transform.SetParent(houseTransform, true);
        bloodPuddle.transform.position = new Vector3(bloodPos.x, houseTransform.position.y + 0.365f, bloodPos.z);
        bloodPuddle.transform.localScale = new Vector3(1.15f, 0.005f, 1.15f);
        Destroy(bloodPuddle.GetComponent<Collider>());

        Shader urpLit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");
        Material puddleMat = new Material(urpLit);
        puddleMat.color = new Color(0.35f, 0.015f, 0.015f, 0.94f);
        puddleMat.SetFloat("_Smoothness", 0.78f);
        bloodPuddle.GetComponent<Renderer>().material = puddleMat;
    }

    void SpawnDissolveSmoke(Vector3 pos, Transform parent)
    {
        GameObject smokeObj = new GameObject("Monster_Death_Smoke");
        smokeObj.transform.position = pos + Vector3.up * 0.4f;
        smokeObj.transform.SetParent(parent, true);

        ParticleSystem ps = smokeObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.startLifetime = 2.0f;
        main.startSpeed = 0.6f;
        main.startSize = 0.45f;
        main.startColor = new Color(0.14f, 0.12f, 0.16f, 0.65f);
        main.maxParticles = 50;
        main.loop = false;

        var emission = ps.emission;
        emission.rateOverTime = 0;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0.0f, 35, 45) });

        var psr = smokeObj.GetComponent<ParticleSystemRenderer>();
        if (psr != null)
        {
            Shader pShader = IslandAssetRegistry.FindTransparentShader();
            if (pShader != null)
            {
                Material sMat = new Material(pShader);
                sMat.color = new Color(0.16f, 0.14f, 0.18f, 0.60f);
                if (sMat.HasProperty("_BaseColor")) sMat.SetColor("_BaseColor", sMat.color);
                if (sMat.HasProperty("_UseVertexColor")) sMat.SetFloat("_UseVertexColor", 1f);
                if (sMat.HasProperty("_SrcBlend")) sMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (sMat.HasProperty("_DstBlend")) sMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (sMat.HasProperty("_ZWrite")) sMat.SetInt("_ZWrite", 0);
                sMat.renderQueue = 3020;
                psr.material = sMat;
            }
        }

        Destroy(smokeObj, 3.0f);
    }

    public static void AttachSpearToHermit(GameObject hermit)
    {
        if (hermit == null) return;
        Transform rightHand = null;
        Transform oldStaff = null;
        foreach (Transform ch in hermit.GetComponentsInChildren<Transform>(true))
        {
            string nl = ch.name.ToLower();
            if (rightHand == null && (nl.Contains("righthand") || nl.Contains("hand.r") || nl.Contains("hand_r")))
            {
                rightHand = ch;
            }
            if (ch.name == "Oqsoqol_Hassasi")
            {
                oldStaff = ch;
            }
        }
        if (oldStaff != null) Destroy(oldStaff.gameObject);
        if (rightHand == null) return;

        Transform oldAxe = rightHand.Find("Hermit_Battle_Axe");
        if (oldAxe != null) Destroy(oldAxe.gameObject);

        Transform existingSpear = rightHand.Find("Hermit_Combat_Spear");
        if (existingSpear != null)
        {
            HermitSpearGripAligner existingAligner = existingSpear.GetComponent<HermitSpearGripAligner>();
            if (existingAligner == null) existingAligner = existingSpear.gameObject.AddComponent<HermitSpearGripAligner>();
            existingAligner.hermitRoot = hermit.transform;
            existingAligner.handBone = rightHand;
            return;
        }

        GameObject spearObj = new GameObject("Hermit_Combat_Spear");
        spearObj.transform.SetParent(rightHand, false);
        spearObj.transform.localPosition = Vector3.zero;
        spearObj.transform.localRotation = Quaternion.identity;
        spearObj.transform.localScale = Vector3.one * 0.95f;

        Shader urpLit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");

        Material woodMat = new Material(urpLit);
        woodMat.color = new Color(0.28f, 0.16f, 0.08f);
        woodMat.SetFloat("_Smoothness", 0.45f);

        Material steelMat = new Material(urpLit);
        steelMat.color = new Color(0.85f, 0.88f, 0.92f);
        steelMat.SetFloat("_Metallic", 0.92f);
        steelMat.SetFloat("_Smoothness", 0.85f);

        Material redClothMat = new Material(urpLit);
        redClothMat.color = new Color(0.85f, 0.12f, 0.12f);

        // 1. Uzun yong'oq yog'ochi dasta (+Y tik o'qi bo'yicha, tutqich markazi qo'lda):
        GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        shaft.name = "Spear_Shaft";
        shaft.transform.SetParent(spearObj.transform, false);
        shaft.transform.localPosition = new Vector3(0f, 0.22f, 0f);
        shaft.transform.localRotation = Quaternion.identity;
        shaft.transform.localScale = new Vector3(0.034f, 1.05f, 0.034f);
        shaft.GetComponent<Renderer>().material = woodMat;
        Destroy(shaft.GetComponent<Collider>());

        // 2. Qizil jangovar tasma (Red Tassel):
        GameObject wrap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        wrap.name = "Spear_Tassel";
        wrap.transform.SetParent(spearObj.transform, false);
        wrap.transform.localPosition = new Vector3(0f, 1.18f, 0f);
        wrap.transform.localRotation = Quaternion.identity;
        wrap.transform.localScale = new Vector3(0.048f, 0.05f, 0.048f);
        wrap.GetComponent<Renderer>().material = redClothMat;
        Destroy(wrap.GetComponent<Collider>());

        // 3. Po'lat bo'g'iz (Collar/Socket):
        GameObject collar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        collar.name = "Spear_Collar";
        collar.transform.SetParent(spearObj.transform, false);
        collar.transform.localPosition = new Vector3(0f, 1.26f, 0f);
        collar.transform.localRotation = Quaternion.identity;
        collar.transform.localScale = new Vector3(0.044f, 0.07f, 0.044f);
        collar.GetComponent<Renderer>().material = steelMat;
        Destroy(collar.GetComponent<Collider>());

        // 4. Po'lat o'tkir nayza tig'i (Double-edged Steel Blade):
        GameObject blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
        blade.name = "Spear_Blade";
        blade.transform.SetParent(spearObj.transform, false);
        blade.transform.localPosition = new Vector3(0f, 1.48f, 0f);
        blade.transform.localRotation = Quaternion.identity;
        blade.transform.localScale = new Vector3(0.085f, 0.38f, 0.022f);
        blade.GetComponent<Renderer>().material = steelMat;
        Destroy(blade.GetComponent<Collider>());

        // 5. Nayza uch qismi (Spear Tip):
        GameObject tip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        tip.name = "Spear_Point";
        tip.transform.SetParent(spearObj.transform, false);
        tip.transform.localPosition = new Vector3(0f, 1.72f, 0f);
        tip.transform.localRotation = Quaternion.identity;
        tip.transform.localScale = new Vector3(0.035f, 0.12f, 0.016f);
        tip.GetComponent<Renderer>().material = steelMat;
        Destroy(tip.GetComponent<Collider>());

        HermitSpearGripAligner aligner = spearObj.AddComponent<HermitSpearGripAligner>();
        aligner.hermitRoot = hermit.transform;
        aligner.handBone = rightHand;
    }

    Transform FindChildRecursive(Transform parent, string name)
    {
        if (parent == null) return null;
        if (parent.name.ToLower().Contains(name.ToLower())) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform found = FindChildRecursive(parent.GetChild(i), name);
            if (found != null) return found;
        }
        return null;
    }

    void FixMaterialsToURP(GameObject root) => IslandUiShared.FixMaterialsToURP(root);

    public void ShowSubtitle(string text, float duration)
    {
        currentSubtitle = text;
        subtitleTimer = duration;
    }

    void OnGUI()
    {
        // 1. Uy ichida [E] bosish ko'rsatmasi:
        if (isPlayerInsideHousePrompt && !hasPlayedIntro && !isExecutingRoutine)
        {
            float pWidth = 460f;
            float pHeight = 44f;
            float pX = (Screen.width - pWidth) * 0.5f;
            float pY = Screen.height * 0.72f;

            GUI.color = new Color(0.05f, 0.05f, 0.08f, 0.88f);
            GUI.DrawTexture(new Rect(pX, pY, pWidth, pHeight), Texture2D.whiteTexture);

            GUI.color = new Color(1.0f, 0.85f, 0.25f, 0.95f);
            GUI.Box(new Rect(pX, pY, pWidth, pHeight), GUIContent.none);

            if (cachedHousePromptStyle == null)
            {
                cachedHousePromptStyle = new GUIStyle(GUI.skin.label);
                cachedHousePromptStyle.alignment = TextAnchor.MiddleCenter;
                cachedHousePromptStyle.fontSize = 17;
                cachedHousePromptStyle.fontStyle = FontStyle.Bold;
                cachedHousePromptStyle.normal.textColor = Color.white;
            }

            GUI.Label(new Rect(pX, pY, pWidth, pHeight),
                Loc.T("<b>[E]</b> Boshpanaga joylashish / Kulbani ko'zdan kechirish",
                      "<b>[E]</b> Settle In / Inspect Cabin",
                      "<b>[E]</b> Осмотреть хижину и устроиться"),
                cachedHousePromptStyle);
        }

        // 2. Kinematik subtitrlar:
        if (string.IsNullOrEmpty(currentSubtitle)) return;
        string localizedSub = Loc.Auto(currentSubtitle);

        if (boxBgTexture == null)
        {
            boxBgTexture = new Texture2D(1, 1);
            boxBgTexture.SetPixel(0, 0, new Color(0.04f, 0.04f, 0.06f, 0.90f));
            boxBgTexture.Apply();
        }

        if (subtitleStyle == null)
        {
            subtitleStyle = new GUIStyle(GUI.skin.label);
            subtitleStyle.alignment = TextAnchor.MiddleCenter;
            subtitleStyle.fontSize = Mathf.Clamp(Screen.width / 72, 16, 23);
            subtitleStyle.fontStyle = FontStyle.Bold;
            subtitleStyle.wordWrap = true;
            subtitleStyle.richText = true;
            subtitleStyle.normal.textColor = Color.white;
        }

        float boxWidth = Mathf.Min(Screen.width * 0.90f, 1080f);
        float padX = 30f;
        float padY = 20f;
        float contentWidth = boxWidth - padX * 2f;
        float calcTextH = subtitleStyle.CalcHeight(new GUIContent(localizedSub), contentWidth);
        float boxHeight = Mathf.Max(110f, calcTextH + padY * 2f + 16f);
        float boxX = (Screen.width - boxWidth) * 0.5f;
        float boxY = Screen.height - boxHeight - 45f;

        GUI.DrawTexture(new Rect(boxX, boxY, boxWidth, boxHeight), boxBgTexture);

        // Oltin hoshiya:
        GUI.color = new Color(1.0f, 0.85f, 0.35f, 0.95f);
        GUI.Box(new Rect(boxX, boxY, boxWidth, boxHeight), GUIContent.none);
        GUI.color = Color.white;

        GUI.Label(new Rect(boxX + padX, boxY + padY, contentWidth, boxHeight - padY * 2f), localizedSub, subtitleStyle);
    }
}

/// <summary>
/// Oqsoqolning jangovar nayzasini har kadrda aniq o'ng kafti ichida va tik holatda ushlab turadi.
/// </summary>
public class HermitSpearGripAligner : MonoBehaviour
{
    public Transform hermitRoot;
    public Transform handBone;
    public float thrustAmount = 0f;

    void LateUpdate()
    {
        if (handBone == null || hermitRoot == null) return;

        float thrust = Mathf.Clamp01(thrustAmount);
        transform.position = handBone.TransformPoint(new Vector3(0.015f, 0.06f, 0.015f))
                           + hermitRoot.forward * (thrust * 0.55f);

        Vector3 uprightAxis = (Vector3.up + hermitRoot.forward * 0.14f).normalized;
        Vector3 thrustAxis = (hermitRoot.forward + Vector3.up * 0.12f).normalized;
        Vector3 targetUp = Vector3.Slerp(uprightAxis, thrustAxis, thrust).normalized;

        Vector3 fwd = Vector3.Cross(hermitRoot.right, targetUp);
        if (fwd.sqrMagnitude < 0.0001f) fwd = hermitRoot.forward;
        transform.rotation = Quaternion.LookRotation(fwd.normalized, targetUp);
    }
}
