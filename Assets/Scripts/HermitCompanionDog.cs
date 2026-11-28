using UnityEngine;

/// <summary>
/// Orol Oqsoqolining Sodiq Iti (Hermit's Faithful Companion Dog - Bo'ron).
/// - Orol ichidagi lagerda xo'jayini bilan birga yashaydi.
/// - Tashqi 3D it modeli yuklanganda (masalan Asset Store'dan "Simple Dogs" yoki "Dog Free")
///   'customDogPrefab' maydoniga sudrab tashlash kifoya.
/// - Agar maxsus model yuklanmagan bo'lsa, o'zining chiroyli 3D modeliga,
///   quvnoq likillovchi dumiga, egilgan quloqlariga va vovillovchi ovoziga ega bo'ladi.
/// - O'yinchi yaqinlashganda dumi quvnoq likillab, mehribon vovillaydi [E].
/// - Tunda o'rmon maxluqlari yaqinlashsa, maxluqqa qarab vovillab xavfni bildiradi va xo'jayinini himoya qiladi.
/// </summary>
public class HermitCompanionDog : MonoBehaviour
{
    public static HermitCompanionDog Instance { get; private set; }

    [Header("Maxsus 3D Model (Ixtiyoriy - Asset Store'dan)")]
    [Tooltip("Agar Asset Store yoki internetdan yuklangan it modeli bo'lsa, shu yerga qo'ying:")]
    public GameObject customDogPrefab;

    [Header("Xususiyatlar")]
    public string dogName = "Bo'ron";
    public float interactionDistance = 3.5f;

    [Header("Kuzatuv va Ov Holati (Companion & Hunting)")]
    public bool isEscorting = false;
    public bool isTamedByFish = false;
    public bool isFollowingPlayer = false;
    public bool IsFollowingPlayer => isFollowingPlayer;
    public bool isRidingBalloon = false;
    public Animator dogAnimator;

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // Ichki tana qismlari (Procedural Model uchun):
    private Transform dogRoot;
    private Transform tailTransform;
    private Transform headTransform;
    private AudioSource audioSource;
    private AudioClip barkClip;
    private float lastBarkTime = -10f;

    [Header("Haqiqiy It Ovoz Fayllari (Real Dog Sounds)")]
    public AudioClip barkFriendlyClip;
    public AudioClip barkAlertClip;
    public AudioClip pantClip;
    public AudioClip whineClip;

    private float wagSpeed = 8.0f;
    private float wagAmplitude = 32.0f;
    private float lastGreetBarkTime = -20f;
    private float lastFoodReactionBarkTime = -20f;
    private float ambientBarkTimer = 18f;

    void Start()
    {
        SetupDogModel();
        SetupAudio();
    }

    void SetupDogModel()
    {
        if (customDogPrefab == null)
        {
            // Yangi yuklangan haqiqiy 3D Nemis ovcharkasi kuchukchasini avtomatik yuklash:
            customDogPrefab = IslandAssetRegistry.Load<GameObject>("Assets/RSG_DogsPack/HDRP/Prefabs/P_GermanShepherd.prefab");
        }

        if (customDogPrefab != null)
        {
            GameObject model = Instantiate(customDogPrefab, transform);
            model.name = "GermanShepherd_Puppy";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = new Vector3(1.15f, 1.15f, 1.15f); // Katta, chiroyli va qaddi raso nemis ovcharkasi
            dogRoot = model.transform;

            // URP rendererni to'liq tekshirish (pushti rang xatoligini oldini olish):
            FixRenderersForURP(model);

            // Animator va animatsiyalarni tekshirish:
            dogAnimator = model.GetComponentInChildren<Animator>();
            if (dogAnimator == null) dogAnimator = model.AddComponent<Animator>();
            dogAnimator.applyRootMotion = false;
            dogAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (dogAnimator.runtimeAnimatorController == null)
            {
                var ctrl = IslandAssetRegistry.Load<RuntimeAnimatorController>("Assets/RSG_DogsPack/HDRP/Animations/AC_Dogs_Type_01.controller");
                if (ctrl != null) dogAnimator.runtimeAnimatorController = ctrl;
            }
            if (dogAnimator.avatar == null)
            {
                Object[] subAssets = IslandAssetRegistry.LoadAll("Assets/RSG_DogsPack/HDRP/Models/SK_GermanShepherd_01.fbx");
                foreach (var sub in subAssets)
                {
                    if (sub is Avatar av)
                    {
                        dogAnimator.avatar = av;
                        break;
                    }
                }
            }

            // Kollayder:
            CapsuleCollider modelCC = gameObject.GetComponent<CapsuleCollider>();
            if (modelCC == null) modelCC = gameObject.AddComponent<CapsuleCollider>();
            modelCC.radius = 0.45f;
            modelCC.height = 1.25f;
            modelCC.center = new Vector3(0f, 0.55f, 0f);
            modelCC.direction = 2; // Z-axis

            return;
        }

        // Agar tashqi model berilmagan bo'lsa, chiroyli va qaddi raso 3D sodiq it modelini quramiz:
        dogRoot = new GameObject("Procedural_Dog_Body").transform;
        dogRoot.SetParent(transform, false);
        dogRoot.localScale = new Vector3(1.35f, 1.35f, 1.35f); // Aniq, katta va chiroyli it gavdasi

        Shader s = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard", "Diffuse");

        // Kuchukcha junining issiq jigarrang-sarg'ish materiali:
        Material furMat = new Material(s);
        furMat.color = new Color(0.76f, 0.52f, 0.28f);
        furMat.SetFloat("_Smoothness", 0.15f);

        Material darkFurMat = new Material(s);
        darkFurMat.color = new Color(0.38f, 0.24f, 0.12f);
        darkFurMat.SetFloat("_Smoothness", 0.15f);

        Material noseMat = new Material(s);
        noseMat.color = new Color(0.08f, 0.08f, 0.08f);
        noseMat.SetFloat("_Smoothness", 0.85f);

        Material collarMat = new Material(s);
        collarMat.color = new Color(0.85f, 0.15f, 0.15f); // Qizil charm bo'yinbog'

        Material goldMat = new Material(s);
        goldMat.color = new Color(1.0f, 0.84f, 0.0f); // Oltin tamg'a
        goldMat.SetFloat("_Smoothness", 0.90f);

        // 1. Tana (Torso):
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Dog_Torso";
        body.transform.SetParent(dogRoot, false);
        body.transform.localPosition = new Vector3(0f, 0.45f, 0f);
        body.transform.localScale = new Vector3(0.40f, 0.38f, 0.72f);
        body.GetComponent<Renderer>().sharedMaterial = furMat;

        // 2. Bo'yinbog' (Collar):
        GameObject collar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        collar.name = "Dog_Collar";
        collar.transform.SetParent(dogRoot, false);
        collar.transform.localPosition = new Vector3(0f, 0.58f, 0.30f);
        collar.transform.localScale = new Vector3(0.42f, 0.10f, 0.12f);
        collar.GetComponent<Renderer>().sharedMaterial = collarMat;

        // Oltin tamg'a (Golden tag medallion):
        GameObject goldTag = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        goldTag.name = "Dog_Gold_Tag";
        goldTag.transform.SetParent(collar.transform, false);
        goldTag.transform.localPosition = new Vector3(0f, -0.65f, 0.55f);
        goldTag.transform.localScale = new Vector3(0.35f, 0.08f, 0.35f);
        goldTag.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        goldTag.GetComponent<Renderer>().sharedMaterial = goldMat;

        // 3. Bosh (Head):
        GameObject head = GameObject.CreatePrimitive(PrimitiveType.Cube);
        head.name = "Dog_Head";
        head.transform.SetParent(dogRoot, false);
        head.transform.localPosition = new Vector3(0f, 0.75f, 0.40f);
        head.transform.localScale = new Vector3(0.38f, 0.36f, 0.38f);
        head.GetComponent<Renderer>().sharedMaterial = furMat;
        headTransform = head.transform;

        // 4. Tumshug'i va Burni (Muzzle & Nose):
        GameObject muzzle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        muzzle.name = "Dog_Muzzle";
        muzzle.transform.SetParent(head.transform, false);
        muzzle.transform.localPosition = new Vector3(0f, -0.18f, 0.60f);
        muzzle.transform.localScale = new Vector3(0.60f, 0.50f, 0.65f);
        muzzle.GetComponent<Renderer>().sharedMaterial = darkFurMat;

        GameObject nose = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        nose.name = "Dog_Nose";
        nose.transform.SetParent(muzzle.transform, false);
        nose.transform.localPosition = new Vector3(0f, 0.38f, 0.55f);
        nose.transform.localScale = new Vector3(0.40f, 0.35f, 0.35f);
        nose.GetComponent<Renderer>().sharedMaterial = noseMat;

        // 5. Egilgan quloqlar (Floppy Puppy Ears):
        GameObject earL = GameObject.CreatePrimitive(PrimitiveType.Cube);
        earL.name = "Ear_Left";
        earL.transform.SetParent(head.transform, false);
        earL.transform.localPosition = new Vector3(-0.48f, 0.25f, -0.05f);
        earL.transform.localRotation = Quaternion.Euler(15f, 0f, 25f);
        earL.transform.localScale = new Vector3(0.20f, 0.45f, 0.30f);
        earL.GetComponent<Renderer>().sharedMaterial = darkFurMat;

        GameObject earR = GameObject.CreatePrimitive(PrimitiveType.Cube);
        earR.name = "Ear_Right";
        earR.transform.SetParent(head.transform, false);
        earR.transform.localPosition = new Vector3(0.48f, 0.25f, -0.05f);
        earR.transform.localRotation = Quaternion.Euler(15f, 0f, -25f);
        earR.transform.localScale = new Vector3(0.20f, 0.45f, 0.30f);
        earR.GetComponent<Renderer>().sharedMaterial = darkFurMat;

        // 6. Ko'zlar (Big Puppy Eyes with Glint):
        CreateEye(head.transform, new Vector3(-0.25f, 0.15f, 0.50f), noseMat, s);
        CreateEye(head.transform, new Vector3(0.25f, 0.15f, 0.50f), noseMat, s);

        // 7. Oyoqlar va Panjalar (4 Legs & Paws):
        CreateLeg(dogRoot, new Vector3(-0.16f, 0.20f, 0.25f), furMat, darkFurMat);
        CreateLeg(dogRoot, new Vector3(0.16f, 0.20f, 0.25f), furMat, darkFurMat);
        CreateLeg(dogRoot, new Vector3(-0.16f, 0.20f, -0.25f), furMat, darkFurMat);
        CreateLeg(dogRoot, new Vector3(0.16f, 0.20f, -0.25f), furMat, darkFurMat);

        // 8. Likillovchi Dum (Wagging Tail):
        GameObject tailBase = new GameObject("Tail_Base");
        tailBase.transform.SetParent(dogRoot, false);
        tailBase.transform.localPosition = new Vector3(0f, 0.55f, -0.36f);
        tailTransform = tailBase.transform;

        GameObject tailMesh = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        tailMesh.name = "Tail_Mesh";
        tailMesh.transform.SetParent(tailBase.transform, false);
        tailMesh.transform.localPosition = new Vector3(0f, 0.20f, -0.10f);
        tailMesh.transform.localRotation = Quaternion.Euler(45f, 0f, 0f);
        tailMesh.transform.localScale = new Vector3(0.09f, 0.20f, 0.09f);
        tailMesh.GetComponent<Renderer>().sharedMaterial = darkFurMat;

        // Barcha ichki primitivlarning kollayderlarini olib tashlash (yagona xavfsiz kollayder qo'yiladi):
        foreach (var col in dogRoot.GetComponentsInChildren<Collider>())
        {
            Destroy(col);
        }

        CapsuleCollider procCC = gameObject.GetComponent<CapsuleCollider>();
        if (procCC == null) procCC = gameObject.AddComponent<CapsuleCollider>();
        procCC.radius = 0.28f;
        procCC.height = 0.75f;
        procCC.center = new Vector3(0f, 0.38f, 0f);
        procCC.direction = 2; // Z-axis bo'ylab
    }

    private static Material s_eyeGlintMat;
    private static readonly System.Collections.Generic.Dictionary<Material, Material> s_dogUrpMatCache = new System.Collections.Generic.Dictionary<Material, Material>();

    void CreateEye(Transform parent, Vector3 localPos, Material mat, Shader s)
    {
        GameObject eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        eye.transform.SetParent(parent, false);
        eye.transform.localPosition = localPos;
        eye.transform.localScale = Vector3.one * 0.13f;
        eye.GetComponent<Renderer>().sharedMaterial = mat;

        // Ko'zdagi quvnoq oq nur / yaltirash (Eye Glint):
        GameObject glint = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        glint.name = "Eye_Glint";
        glint.transform.SetParent(eye.transform, false);
        glint.transform.localPosition = new Vector3(0.25f, 0.28f, 0.35f);
        glint.transform.localScale = Vector3.one * 0.35f;
        if (s_eyeGlintMat == null)
        {
            s_eyeGlintMat = new Material(s);
            s_eyeGlintMat.color = Color.white;
            s_eyeGlintMat.enableInstancing = true;
        }
        glint.GetComponent<Renderer>().sharedMaterial = s_eyeGlintMat;
    }

    void CreateLeg(Transform parent, Vector3 localPos, Material legMat, Material pawMat)
    {
        GameObject leg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        leg.transform.SetParent(parent, false);
        leg.transform.localPosition = localPos;
        leg.transform.localScale = new Vector3(0.13f, 0.20f, 0.13f);
        leg.GetComponent<Renderer>().sharedMaterial = legMat;

        // Panja (Cute puppy paw):
        GameObject paw = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        paw.name = "Dog_Paw";
        paw.transform.SetParent(leg.transform, false);
        paw.transform.localPosition = new Vector3(0f, -0.92f, 0.30f);
        paw.transform.localScale = new Vector3(1.25f, 0.45f, 1.40f);
        paw.GetComponent<Renderer>().sharedMaterial = pawMat;
    }

    void FixRenderersForURP(GameObject root)
    {
        Shader urpLit = IslandAssetRegistry.TryGetShader("Universal Render Pipeline/Lit");
        if (urpLit == null) return;

        foreach (var rend in root.GetComponentsInChildren<Renderer>(true))
        {
            if (rend == null) continue;
            Material[] mats = rend.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                Material src = mats[i];
                if (src == null) continue;
                string sName = (src.shader != null) ? src.shader.name : "";
                if (sName.Contains("InternalErrorShader") || sName.Contains("HDRP") || sName == "Standard" || sName == "Hidden/InternalErrorShader" || sName == "")
                {
                    if (!s_dogUrpMatCache.TryGetValue(src, out Material newMat) || newMat == null)
                    {
                        newMat = new Material(urpLit);
                        Texture tex = src.mainTexture
                            ?? (src.HasProperty("_BaseColorMap") ? src.GetTexture("_BaseColorMap") : null)
                            ?? (src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") : null);
                        Texture norm = (src.HasProperty("_BumpMap") ? src.GetTexture("_BumpMap") : null)
                            ?? (src.HasProperty("_NormalMap") ? src.GetTexture("_NormalMap") : null);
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
                        newMat.color = src.HasProperty("_Color") ? src.color : (src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : Color.white);
                        newMat.enableInstancing = true;
                        s_dogUrpMatCache[src] = newMat;
                    }
                    mats[i] = newMat;
                    changed = true;
                }
            }
            if (changed) rend.sharedMaterials = mats;
        }
    }

    void SetupAudio()
    {
        audioSource = gameObject.GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.spatialBlend = 0.85f; // 3D fazoviy tovush
        audioSource.minDistance = 4.0f;
        audioSource.maxDistance = 35.0f;
        audioSource.volume = 1.0f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        audioSource.playOnAwake = false;

        barkFriendlyClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Dog_Bark_Friendly.wav")
                        ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Dog_Bark_Friendly.wav");
        barkAlertClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Dog_Bark_Alert.wav")
                     ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Dog_Bark_Alert.wav");
        pantClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Dog_Pant_Happy.wav");
        whineClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Dog_Whine_Pet.wav");

        if (barkFriendlyClip == null) barkFriendlyClip = CreateDogBarkAudio();
        if (barkAlertClip == null) barkAlertClip = barkFriendlyClip;
        barkClip = barkFriendlyClip;
    }

    AudioClip CreateDogBarkAudio()
    {
        int sampleRate = 22050;
        int samples = (int)(sampleRate * 0.24f);
        float[] data = new float[samples];

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / sampleRate;
            float freq = Mathf.Lerp(480f, 220f, t / 0.24f);
            float env = Mathf.Sin(Mathf.Clamp01(t / 0.24f) * Mathf.PI);
            float wave = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.7f 
                       + Mathf.Sin(2f * Mathf.PI * (freq * 0.5f) * t) * 0.3f;
            float noise = (Random.value * 2f - 1f) * 0.12f;
            data[i] = Mathf.Clamp((wave + noise) * env * 0.85f, -1f, 1f);
        }

        AudioClip clip = AudioClip.Create("DogBarkGenerated", samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    /// <summary>
    /// Kema halokatidan so'ng sohil qumida uyg'ongan o'yinchi oldida turish va xo'jayini bilan kuzatib borish:
    /// </summary>
    public void StartBeachEscort(Vector3 beachPos, Vector3 campPos)
    {
        isEscorting = true;
        Terrain t = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        float tY = (t != null) ? (t.SampleHeight(beachPos) + t.transform.position.y) : beachPos.y;

        Vector3 inlandDir = (campPos - beachPos).normalized;
        inlandDir.y = 0f;
        Vector3 sideDir = Vector3.Cross(Vector3.up, inlandDir).normalized;

        Vector3 startDogPos = beachPos + inlandDir * 2.8f - sideDir * 1.0f;
        if (t != null) startDogPos.y = t.SampleHeight(startDogPos) + t.transform.position.y;
        else startDogPos.y = tY;

        transform.position = startDogPos;
        Vector3 toPlayer = (beachPos - startDogPos).normalized;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(toPlayer);

        PlayBark();
    }

    public enum DogAIState
    {
        Patrolling,
        Sniffing,
        PlayingWithStick,
        RestingByCampfire,
        GreetPlayer,
        AlertToMonster,
        AttackingMonster, // Maxluqqa tashlanib kurashish
        FollowingPlayer,
        HuntingPrey,
        ShelteringInside
    }

    [Header("Mustaqil Sun'iy Idrok (Autonomous Canine AI)")]
    public DogAIState currentAIState = DogAIState.RestingByCampfire;
    public float biteRange = 2.2f;
    public int biteDamage = 25;
    public float biteCooldown = 1.15f;
    private float lastBiteTime = -10f;
    private float lastHuntBiteTime = -10f;
    private float feedCooldown = 0f;
    private Transform combatTarget;
    private int currentWaypointIdx = 0;
    private float stateTimer = 5.0f;
    private float petCooldown = 0f;

    [Header("Uy Ichiga Kirish va Boshpana (Dog Shelter)")]
    private NpcShelterPhase shelterPhase = NpcShelterPhase.Outside;
    private NpcShelterTarget activeShelter;
    private int doorSubStep = 0;
    private int interiorSpotIdx = 0;
    private float interiorWaitTimer = 0f;
    private float shelterReevalTimer = 0f;
    private float doorStuckTimer = 0f;
    private int dogSteerBias = 1;
    private Vector3 dogLastProgressPos;
    private float dogStuckTimer = 0f;
    private float dogProgressSampleTimer = 0f;
    private float dogShelterNoProgressTimer = 0f;
    private Vector3 dogShelterLastPos;

    private static readonly Vector3[] CampDogWaypoints = new Vector3[]
    {
        new Vector3(2.2f, 0f, -2.5f),   // 0. Gulxan yonidagi sokin oromgoh
        new Vector3(4.2f, 0f, -0.6f),   // 1. Sharqiy hovli, toshlar va o'tloq
        new Vector3(1.2f, 0f, 3.2f),    // 2. Shimoliy o'rmon kirish yo'lagi (kuzatuv)
        new Vector3(-0.6f, 0f, -1.8f),  // 3. Kundak va o'tinxona burchagi
        new Vector3(3.2f, 0f, -4.5f)    // 4. Janubiy yog'och o'rindiq atrofidagi maysazor
    };

    public void ResetShelterForNewGame()
    {
        activeShelter = null;
        shelterPhase = NpcShelterPhase.Outside;
        doorSubStep = 0;
        doorStuckTimer = 0f;
        dogStuckTimer = 0f;
        dogShelterNoProgressTimer = 0f;
        dogSteerBias = 1;
        isTamedByFish = false;
        isFollowingPlayer = false;
        isRidingBalloon = false;
        currentAIState = DogAIState.RestingByCampfire;
        currentWaypointIdx = 0;

        if (IslandHermitCamp.Instance != null)
        {
            Vector3 p = IslandHermitCamp.Instance.transform.TransformPoint(CampDogWaypoints[0]);
            p.y = NpcShelterNavigator.SampleWalkableSurfaceY(p, transform, p.y);
            transform.position = p;
        }
        PlayDogAnim("1 type_Idle Breathing");
    }

    public void SetRidingBalloon(bool riding)
    {
        isRidingBalloon = riding;
        if (riding)
        {
            shelterPhase = NpcShelterPhase.Outside;
            activeShelter = null;
            PlayDogAnim("1 type_Idle Breathing");
        }
    }

    public void SetFollowingPlayer(bool follow, bool silent = false, bool skipDefaultBark = false)
    {
        isFollowingPlayer = follow;
        if (follow)
        {
            isTamedByFish = true;
            if (shelterPhase != NpcShelterPhase.Outside && activeShelter != null && activeShelter.doorComponent != null)
            {
                activeShelter.doorComponent.OpenTemporarilyForNPC(3.5f);
            }
            shelterPhase = NpcShelterPhase.Outside;
            activeShelter = null;
            currentAIState = DogAIState.FollowingPlayer;
            wagSpeed = 16.0f;
            wagAmplitude = 26.0f;
            if (!skipDefaultBark)
            {
                PlayBark(true);
                StartCoroutine(PuppyJoyHopRoutine());
            }
        }
        else
        {
            currentAIState = DogAIState.Patrolling;
        }

        if (!silent)
        {
            FirstPersonPlayerController p = FirstPersonPlayerController.Instance ?? FindAnyObjectByType<FirstPersonPlayerController>();
            if (p != null)
            {
                p.ShowNotification(follow
                    ? Loc.T($"<color=#7CFC00>🐶 <b>{dogName}</b> endi sizga ergashadi va ovda yordam beradi!</color>", $"<color=#7CFC00>🐶 <b>{dogName}</b> is now following you and hunting alongside you!</color>", $"<color=#7CFC00>🐶 <b>{dogName}</b> теперь следует за вами и помогает на охоте!</color>")
                    : Loc.T($"<color=#FFD700>🐶 <b>{dogName}</b> oromgohda erkin yurishga qaytdi.</color>", $"<color=#FFD700>🐶 <b>{dogName}</b> returned to roam the camp freely.</color>", $"<color=#FFD700>🐶 <b>{dogName}</b> вернулась в лагерь.</color>"), 3.0f);
            }
        }
    }

    private void PlayDogAnim(string stateName, string fallbackState = null)
    {
        if (dogAnimator != null && dogAnimator.runtimeAnimatorController != null)
        {
            int hash = Animator.StringToHash(stateName);
            if (dogAnimator.HasState(0, hash))
            {
                dogAnimator.Play(hash, 0);
            }
            else if (!string.IsNullOrEmpty(fallbackState))
            {
                int fbHash = Animator.StringToHash(fallbackState);
                if (dogAnimator.HasState(0, fbHash))
                {
                    dogAnimator.Play(fbHash, 0);
                }
            }
        }
    }

    private void FeedFishToDog(FirstPersonPlayerController player)
    {
        if (player == null) return;
        bool gaveMeat = false;
        bool gaveCooked = false;
        bool gaveTreat = false;

        if (IslandSurvivalVitals.Instance != null && IslandSurvivalVitals.Instance.cookedMeatCount > 0)
        {
            IslandSurvivalVitals.Instance.cookedMeatCount--;
            gaveMeat = true;
            gaveCooked = true;
            gaveTreat = true;
        }
        else if (player.rawMeatCount > 0)
        {
            player.rawMeatCount--;
            gaveMeat = true;
            gaveTreat = true;
        }
        else if (IslandSurvivalVitals.Instance != null && IslandSurvivalVitals.Instance.cookedFishCount > 0)
        {
            IslandSurvivalVitals.Instance.cookedFishCount--;
            gaveCooked = true;
            gaveTreat = true;
        }
        else if (player.fishCount > 0)
        {
            player.fishCount--;
            gaveTreat = true;
        }
        if (!gaveTreat) return;

        player.ApplyActiveHotbarSlot();
        wagSpeed = 32.0f;
        wagAmplitude = 36.0f;
        isTamedByFish = true;
        SetFollowingPlayer(true, true, skipDefaultBark: true);
        StartCoroutine(JoyfulTreatCelebrationRoutine(gaveMeat, gaveCooked));

        string msg;
        if (gaveMeat)
        {
            msg = gaveCooked
                ? Loc.T(
                    $"<color=#7CFC00>🐶🥩 <b>{dogName}</b> qovurilgan go'shtni maza qilib yedi! Xursandchilikdan \"Vov-vov!\" deb sakradi!</color>",
                    $"<color=#7CFC00>🐶🥩 <b>{dogName}</b> devoured the grilled meat and barked \"Woof-woof!\" with pure joy!</color>",
                    $"<color=#7CFC00>🐶🥩 <b>{dogName}</b> с удовольствием съела жареное мясо и радостно залаяла «Гав-гав!»</color>")
                : Loc.T(
                    $"<color=#7CFC00>🐶🥩 <b>{dogName}</b> xom go'shtni mazza qilib yedi! \"Vov-vov!\" — Endi yoningizda sodiq yuradi!</color>",
                    $"<color=#7CFC00>🐶🥩 <b>{dogName}</b> happily gobbled the meat and barked \"Woof-woof!\"</color>",
                    $"<color=#7CFC00>🐶🥩 <b>{dogName}</b> радостно съела мясо и залаяла «Гав-гав!»</color>");
        }
        else
        {
            msg = Loc.T(
                $"<color=#7CFC00>🐟 <b>{dogName}</b> baliqni maza qilib yedi! Xursandchilikdan \"Vov-vov!\" deb sizga ergashmoqda!</color>",
                $"<color=#7CFC00>🐟 <b>{dogName}</b> happily ate the fish and barked \"Woof-woof!\"</color>",
                $"<color=#7CFC00>🐟 <b>{dogName}</b> с радостью съела рыбу и залаяла «Гав-гав!»</color>");
        }
        player.ShowNotification(msg, 4.5f);
    }

    private System.Collections.IEnumerator JoyfulTreatCelebrationRoutine(bool isMeat, bool isCooked)
    {
        PlayBarkWithPitch(isCooked ? 1.06f : 1.02f);
        yield return StartCoroutine(PuppyJoyHopRoutine());

        PlayBarkWithPitch(isMeat ? 1.15f : 1.10f);
        if (pantClip != null && audioSource != null)
        {
            audioSource.PlayOneShot(pantClip, 0.72f * IslandDemoMenuManager.SfxVolume);
        }
        if (isMeat)
        {
            yield return StartCoroutine(PuppyJoyHopRoutine());
        }
        wagSpeed = 24.0f;
        wagAmplitude = 32.0f;
    }

    public void NotifySmelledCookingFood(Vector3 firePos)
    {
        if (audioSource == null || !gameObject.activeInHierarchy) return;
        float dist = Vector3.Distance(transform.position, firePos);
        if (dist > 14f) return;

        wagSpeed = 28.0f;
        wagAmplitude = 34.0f;
        if (Time.time - lastFoodReactionBarkTime >= 4.5f)
        {
            lastFoodReactionBarkTime = Time.time;
            PlayBarkWithPitch(1.08f);
        }
    }

    public void NotifyPlayerAteMeatNearDog(Vector3 eaterPos)
    {
        if (audioSource == null || !gameObject.activeInHierarchy) return;
        float dist = Vector3.Distance(transform.position, eaterPos);
        if (dist > 10f) return;

        wagSpeed = 30.0f;
        wagAmplitude = 35.0f;
        if (Time.time - lastFoodReactionBarkTime >= 3.0f)
        {
            lastFoodReactionBarkTime = Time.time;
            PlayBarkWithPitch(1.12f);
        }
    }

    void Update()
    {
        FirstPersonPlayerController player = FirstPersonPlayerController.Instance ?? FindAnyObjectByType<FirstPersonPlayerController>();
        if (player == null || IslandDreamArenaSystem.IsDreamActive) return;

        float dt = Time.deltaTime;
        if (petCooldown > 0f) petCooldown -= dt;
        if (feedCooldown > 0f) feedCooldown -= dt;

        // Global [K] tugmasi — faqat sodiq it Bo'ronni o'ziga ergashtirish / qaytarish (Oqsoqol o'z ishini qilib qoladi):
        bool canPressK = !player.isOnShipDeck && !player.isIntroCutsceneActive && !HermitIntroCinematic.isCinematicPlaying &&
                         !IslandDemoMenuManager.IsMenuOpen && !IslandWorldMap.IsMapOpen &&
                         !HermitBarterShop.IsShopOpen && !IslandBackpackUI.IsBackpackOpen &&
                         !IslandCargoStorage.IsAnyStorageOpen && !IslandBaseBuildingSystem.IsBuildMode &&
                         !IslandMysteryAndFinale.IsReadingNote && !IslandWeaponAndCraftSystem.IsCraftMenuOpen;
        if (canPressK && Input.GetKeyDown(KeyCode.K))
        {
            SetFollowingPlayer(!isFollowingPlayer, false);
        }

        if (isRidingBalloon)
        {
            PlayDogAnim("1 type_Idle Breathing");
            wagSpeed = 6.0f;
            wagAmplitude = 10.0f;
            AnimateTailAndHead();
            return;
        }

        // 0. Yomg'ir, maxluq yoki o'yinchi uyida eshikdan ichkariga kirib/chiqib yurish (ergashmaganda):
        if (!isFollowingPlayer && UpdateDogShelterBehavior(player, dt))
        {
            AnimateTailAndHead();
            return;
        }

        CheckAndRecoverDogIfTrapped(dt);

        float distToPlayer = Vector3.Distance(transform.position, player.transform.position);
        bool isPlayerInHouse = (IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.IsPlayerInsideHouse(player.transform.position));
        bool isNight = (DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight);

        // Tabiiy vovullash (faqat o'yinchi yaqinda, menyu yopiq va kinematika bo'lmaganda):
        if (!IslandDemoMenuManager.IsMenuOpen && !HermitIntroCinematic.isCinematicPlaying && !player.isIntroCutsceneActive)
        {
            ambientBarkTimer -= dt;
            if (ambientBarkTimer <= 0f)
            {
                ambientBarkTimer = Random.Range(24f, 40f);
                if (distToPlayer <= 24f) PlayBark();
            }
        }

        // 0.5. O'yinchi yaqinda bo'lganda [E] interaksiyasi (Go'sht yoki Baliq berish / Silash):
        if (distToPlayer <= interactionDistance && !player.isOnShipDeck)
        {
            bool hasCookedMeat = (IslandSurvivalVitals.Instance != null && IslandSurvivalVitals.Instance.cookedMeatCount > 0);
            bool hasRawMeat = player.rawMeatCount > 0;
            bool hasCookedFish = (IslandSurvivalVitals.Instance != null && IslandSurvivalVitals.Instance.cookedFishCount > 0);
            bool hasRawFish = player.fishCount > 0;
            if (hasCookedMeat || hasRawMeat || hasCookedFish || hasRawFish)
            {
                string promptTxt;
                if (hasCookedMeat || hasRawMeat)
                {
                    promptTxt = !isTamedByFish
                        ? Loc.T($"🥩 [E] {dogName}ga Go'sht Berish (Xursand bo'lib sizga ergashadi!)", $"🥩 [E] Give Meat to {dogName} (Follows & hunts with you!)", $"🥩 [E] Дать мясо {dogName} (Пойдёт за вами!)")
                        : Loc.T($"🥩 [E] {dogName}ga Go'sht Berish (\"Vov-vov!\" deb xursand bo'ladi)", $"🥩 [E] Give Meat to {dogName} (Barks happily!)", $"🥩 [E] Угостить {dogName} мясом (Радостно залает!)");
                }
                else
                {
                    promptTxt = !isTamedByFish
                        ? Loc.T($"🐟 [E] {dogName}ga Baliq Berish (Siz bilan yuradi va ov qiladi!)", $"🐟 [E] Feed Fish to {dogName} (Follows & hunts with you!)", $"🐟 [E] Покормить {dogName} рыбой (Будет ходить и охотиться с вами!)")
                        : Loc.T($"🐟 [E] {dogName}ga Baliq Berish", $"🐟 [E] Feed Fish to {dogName}", $"🐟 [E] Покормить {dogName} рыбой");
                }
                IslandInteractionFocus.RegisterCandidate(
                    "companion_dog_" + GetEntityId(),
                    promptTxt,
                    transform.position + Vector3.up * 0.45f,
                    3.4f,
                    0.55f,
                    false,
                    0f,
                    -0.1f,
                    () =>
                    {
                        if (feedCooldown <= 0f)
                        {
                            feedCooldown = 1.5f;
                            FeedFishToDog(player);
                        }
                    });
            }
            else
            {
                IslandInteractionFocus.RegisterCandidate(
                    "companion_dog_" + GetEntityId(),
                    Loc.T(
                        $"🐶 [E] {dogName}ni silash (Sodiq do'stingiz)",
                        $"🐶 [E] Pet {dogName} (Loyal companion)",
                        $"🐶 [E] Погладить {dogName} (Верный друг)"
                    ),
                    transform.position + Vector3.up * 0.45f,
                    3.2f,
                    0.55f,
                    false,
                    0f,
                    -0.3f,
                    () =>
                    {
                        if (petCooldown <= 0f)
                        {
                            petCooldown = 2.0f;
                            PetDog(player);
                        }
                    });
            }
        }

        // 1. Yaqin atrofdagi maxluqlar tekshiruvi:
        bool hasMonsterNear = CheckForNearbyMonsters();
        if (hasMonsterNear)
        {
            AnimateTailAndHead();
            return;
        }

        // 1.5. Agar it o'yinchiga ergashayotgan bo'lsa (Baliq bilan o'rgatilgan yoki [K] bosilgan):
        if (isFollowingPlayer)
        {
            // Yovvoyi kiyik va to'ng'izlarni birgalikda ovlash:
            if (CheckAndHuntWildAnimals(player, dt))
            {
                AnimateTailAndHead();
                return;
            }

            // O'yinchi bilan tabiiy masofani saqlab yurish (kamera burilganda atrofda aylanib ketmaydi va yopishmaydi):
            currentAIState = DogAIState.FollowingPlayer;
            Vector3 toPlayer = player.transform.position - transform.position;
            toPlayer.y = 0f;
            float distToP = toPlayer.magnitude;

            if (distToP > 55.0f && !player.isOnShipDeck && !player.isInWater && !IslandHotAirBalloon.IsPlayerFlying)
            {
                Vector3 catchUp = player.transform.position - player.transform.forward * 3.0f + player.transform.right * 1.5f;
                catchUp.y = NpcShelterNavigator.SampleWalkableSurfaceY(catchUp, transform, player.transform.position.y);
                transform.position = catchUp;
            }
            else if (distToP > 4.4f)
            {
                Vector3 desiredPos = player.transform.position - toPlayer.normalized * 2.6f;
                float moveSpd = (distToP > 8.0f) ? 7.8f : 3.4f;
                MoveDogSafely(desiredPos - transform.position, moveSpd, dt);
                PlayDogAnim(distToP > 8.0f ? "1 type_Run_Loop" : "1 type_Walk_Loop", "1 type_Walk_Loop");
                wagSpeed = (distToP > 8.0f) ? 14.0f : 10.0f;
                wagAmplitude = (distToP > 8.0f) ? 22.0f : 18.0f;
            }
            else if (distToP < 1.5f && toPlayer.sqrMagnitude > 0.001f)
            {
                MoveDogSafely(-toPlayer.normalized, 2.0f, dt);
                PlayDogAnim("1 type_Walk_Loop");
                wagSpeed = 8.0f;
                wagAmplitude = 14.0f;
            }
            else
            {
                if (toPlayer.sqrMagnitude > 0.01f)
                {
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(toPlayer.normalized), 140f * dt);
                }
                PlayDogAnim("1 type_Idle Breathing", "1 type_Idle_Playing");
                wagSpeed = 8.0f;
                wagAmplitude = 14.0f;
            }

            AnimateTailAndHead();
            return;
        }

        // 2. O'yinchi tashqarida va yaqinda (<= 3.5m) bo'lsa — mehr bilan kutib olish:
        if (distToPlayer <= interactionDistance && !isPlayerInHouse)
        {
            if (currentAIState != DogAIState.GreetPlayer && Time.time - lastGreetBarkTime >= 12f)
            {
                lastGreetBarkTime = Time.time;
                PlayBark();
            }
            currentAIState = DogAIState.GreetPlayer;
            Vector3 toPlayer = (player.transform.position - transform.position);
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(toPlayer.normalized), 160f * dt);
            }

            if (distToPlayer > 1.8f)
            {
                MoveDogSafely(toPlayer, 1.5f, dt);
                PlayDogAnim("1 type_Walk_Loop");
            }
            else
            {
                PlayDogAnim("1 type_Idle_Playing");
            }

            wagSpeed = 16.0f;
            wagAmplitude = 28.0f;
        }
        else
        {
            // 3. Tun va Kunduzgi Mustaqil It Idroki (Autonomous Patrol / Life Routine):
            if (isNight)
            {
                // Tunda gulxan yonida (0-nuqta) sokin qo'riqlaydi va dam oladi:
                currentAIState = DogAIState.RestingByCampfire;
                Vector3 nightCampfirePos = (IslandHermitCamp.Instance != null)
                    ? IslandHermitCamp.Instance.transform.TransformPoint(CampDogWaypoints[0])
                    : transform.position;

                Vector3 toFire = nightCampfirePos - transform.position;
                toFire.y = 0f;
                if (toFire.magnitude > 0.5f)
                {
                    MoveDogSafely(toFire, 1.4f, dt);
                    PlayDogAnim("1 type_Walk_Loop");
                }
                else
                {
                    PlayDogAnim("1 type_Idle Breathing");
                }
                wagSpeed = 4.0f;
                wagAmplitude = 8.0f;
            }
            else
            {
                // Kunduzi butun oromgoh hovlisini aylanib va xo'jayini oldiga borib mustaqil yashaydi:
                stateTimer -= dt;

                Vector3 targetYardPos = (IslandHermitCamp.Instance != null)
                    ? IslandHermitCamp.Instance.transform.TransformPoint(CampDogWaypoints[currentWaypointIdx])
                    : transform.position;
                if (currentWaypointIdx == 2 && HermitAutonomousAI.Instance != null &&
                    HermitAutonomousAI.Instance.CurrentShelterPhase == NpcShelterPhase.Outside)
                {
                    targetYardPos = HermitAutonomousAI.Instance.transform.position + HermitAutonomousAI.Instance.transform.right * 1.4f;
                }

                Vector3 toTarget = targetYardPos - transform.position;
                toTarget.y = 0f;

                if (toTarget.magnitude > 0.6f && (currentAIState == DogAIState.Patrolling || stateTimer <= 0f))
                {
                    currentAIState = DogAIState.Patrolling;
                    MoveDogSafely(toTarget, 1.5f, dt);
                    PlayDogAnim("1 type_Walk_Loop");
                    wagSpeed = 7.0f;
                    wagAmplitude = 14.0f;
                }
                else
                {
                    // Nuqtaga yetib kelgach bir muddat hidlaydi, o'ynaydi yoki dam oladi:
                    if (currentAIState == DogAIState.Patrolling)
                    {
                        currentAIState = (Random.value > 0.5f) ? DogAIState.Sniffing : DogAIState.PlayingWithStick;
                        stateTimer = Random.Range(6.0f, 12.0f);
                    }

                    if (stateTimer <= 0f)
                    {
                        currentWaypointIdx = (currentWaypointIdx + 1) % CampDogWaypoints.Length;
                        currentAIState = DogAIState.Patrolling;
                    }

                    if (currentAIState == DogAIState.PlayingWithStick)
                    {
                        PlayDogAnim("1 type_Idle_Playing");
                        wagSpeed = 12.0f;
                        wagAmplitude = 20.0f;
                    }
                    else
                    {
                        PlayDogAnim("1 type_Idle Breathing");
                        wagSpeed = 4.0f;
                        wagAmplitude = 9.0f;
                    }
                }
            }
        }

        AnimateTailAndHead();
    }

    void AnimateTailAndHead()
    {
        if (tailTransform != null)
        {
            float wag = Mathf.Sin(Time.time * wagSpeed) * wagAmplitude;
            tailTransform.localRotation = Quaternion.Euler(0f, wag, 0f);
        }

        if (headTransform != null)
        {
            float headTilt = Mathf.Sin(Time.time * 2.2f) * 4.0f;
            headTransform.localRotation = Quaternion.Euler(headTilt, 0f, 0f);
        }
    }

    void LateUpdate()
    {
        if (isRidingBalloon) return;

        // Ham tashqarida, ham kulba/qurilgan uy polida oyoqlari silliq sathga tekislanadi:
        float targetY = NpcShelterNavigator.SampleWalkableSurfaceY(transform.position, transform, transform.position.y);
        Vector3 cur = transform.position;
        cur.y = Mathf.MoveTowards(cur.y, targetY, Time.deltaTime * 12f);
        transform.position = cur;
    }

    private void MoveDogDoorCenterline(Vector3 targetPos, float speed, float dt)
    {
        Vector3 dir = targetPos - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return;
        dir.Normalize();
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 220f * dt);
        transform.position += dir * speed * dt;
    }

    private bool UpdateDogShelterBehavior(FirstPersonPlayerController player, float dt)
    {
        if (player == null) return false;

        if (activeShelter != null && !activeShelter.IsStillValid())
        {
            activeShelter = null;
            shelterPhase = NpcShelterPhase.Outside;
            currentAIState = DogAIState.Patrolling;
            return false;
        }

        shelterReevalTimer -= dt;
        NpcShelterTarget desiredShelter = activeShelter;
        bool shouldStayInside = false;

        if (shelterReevalTimer <= 0f || shelterPhase == NpcShelterPhase.Outside)
        {
            shelterReevalTimer = 0.65f;
            NpcShelterNavigator.TrySelectBestShelter(transform.position, player.transform.position, true, out desiredShelter, out shouldStayInside);
        }
        else
        {
            NpcShelterNavigator.TrySelectBestShelter(transform.position, player.transform.position, true, out NpcShelterTarget peek, out shouldStayInside);
            if (peek != null) desiredShelter = peek;
        }

        // Xo'jayin (Oqsoqol) bilan uyg'unlik: agar Chol boshpanada bo'lmasa va yomon ob-havo bo'lmasa, it ham tashqarida erkin yuradi
        if (HermitAutonomousAI.Instance != null && HermitAutonomousAI.Instance.CurrentShelterPhase != NpcShelterPhase.Outside)
        {
            NpcShelterTarget elderShelter = HermitAutonomousAI.Instance.ActiveShelter;
            if (elderShelter != null && elderShelter.isValid &&
                (HermitAutonomousAI.Instance.CurrentShelterPhase == NpcShelterPhase.ApproachingDoorOutside ||
                 HermitAutonomousAI.Instance.CurrentShelterPhase == NpcShelterPhase.CrossingDoorIn ||
                 HermitAutonomousAI.Instance.CurrentShelterPhase == NpcShelterPhase.InsideHouse))
            {
                if (elderShelter.isPlayerHouse &&
                    IslandBaseBuildingSystem.Instance != null &&
                    IslandBaseBuildingSystem.Instance.TryFindBestPlayerHouseShelter(transform.position, player.transform.position, 62f, true, out NpcShelterTarget alignedPlayer))
                {
                    desiredShelter = alignedPlayer;
                }
                else if (!elderShelter.isPlayerHouse &&
                         NpcShelterNavigator.TryBuildHermitCabinShelter(true, out NpcShelterTarget alignedCabin))
                {
                    desiredShelter = alignedCabin;
                }
            }
        }

        // Eshik oldida turgan maxluqqa darhol tishlash bilan javob berish:
        if (shouldStayInside && (shelterPhase == NpcShelterPhase.Outside || shelterPhase == NpcShelterPhase.ApproachingDoorOutside))
        {
            var monsters = IslandMonsterAI.AllActiveMonsters;
            for (int i = 0; i < monsters.Count; i++)
            {
                IslandMonsterAI m = monsters[i];
                if (m == null || !m.IsActiveAndVisible) continue;
                if (Vector3.Distance(transform.position, m.transform.position) <= biteRange + 0.4f)
                {
                    if (Time.time - lastBiteTime >= biteCooldown)
                    {
                        lastBiteTime = Time.time;
                        StartCoroutine(PuppyJoyHopRoutine());
                        m.TakeDamage(biteDamage, transform.position + Vector3.up * 0.6f, transform.forward);
                    }
                    break;
                }
            }
        }

        if (shelterPhase == NpcShelterPhase.Outside)
        {
            bool inCabin = (IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.IsPointInsideHouse(transform.position));
            bool inBuilt = (IslandBaseBuildingSystem.Instance != null && IslandBaseBuildingSystem.Instance.TryGetFloorHeightAt(transform.position, out _));
            if (inCabin && NpcShelterNavigator.TryBuildHermitCabinShelter(true, out NpcShelterTarget cab))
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

        currentAIState = DogAIState.ShelteringInside;
        float dogMoved = Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(dogShelterLastPos.x, dogShelterLastPos.z));
        dogShelterLastPos = transform.position;
        if (dogMoved < 0.01f * Mathf.Max(0.1f, dt * 60f)) dogShelterNoProgressTimer += dt;
        else dogShelterNoProgressTimer = 0f;

        switch (shelterPhase)
        {
            case NpcShelterPhase.ApproachingDoorOutside:
            {
                if (!shouldStayInside)
                {
                    shelterPhase = NpcShelterPhase.Outside;
                    activeShelter = null;
                    dogShelterNoProgressTimer = 0f;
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
                    dogShelterNoProgressTimer = 0f;
                }
                else
                {
                    doorStuckTimer += dt;
                    Vector3 approachPt = NpcShelterNavigator.GetCabinApproachPoint(transform.position, activeShelter);
                    if (dogShelterNoProgressTimer > 3.5f)
                    {
                        dogSteerBias *= -1;
                    }
                    if (doorStuckTimer > 7.5f || dogShelterNoProgressTimer > 5.5f)
                    {
                        transform.position = activeShelter.outsideDoor;
                        shelterPhase = NpcShelterPhase.CrossingDoorIn;
                        doorSubStep = 0;
                        doorStuckTimer = 0f;
                        dogShelterNoProgressTimer = 0f;
                        return true;
                    }
                    bool moved = MoveDogSafely(approachPt - transform.position, 2.4f, dt);
                    if (!moved) MoveDogDoorCenterline(approachPt, 1.6f, dt);
                    PlayDogAnim("1 type_Walk_Loop");
                    wagSpeed = 10f;
                    wagAmplitude = 18f;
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
                        PlayDogAnim("1 type_Idle Breathing");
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
                        dogShelterNoProgressTimer = 0f;
                        PlayDogAnim("1 type_Idle Breathing");
                    }
                }
                else
                {
                    MoveDogDoorCenterline(wp, 2.15f, dt);
                    PlayDogAnim("1 type_Walk_Loop");
                }
                return true;
            }

            case NpcShelterPhase.InsideHouse:
            {
                if (!shouldStayInside || (desiredShelter != null && !desiredShelter.IsSameShelter(activeShelter)))
                {
                    shelterPhase = NpcShelterPhase.ApproachingDoorInside;
                    doorStuckTimer = 0f;
                    dogShelterNoProgressTimer = 0f;
                    return true;
                }

                float distToPlayer = Vector3.Distance(transform.position, player.transform.position);
                if (distToPlayer <= interactionDistance)
                {
                    Vector3 toP = player.transform.position - transform.position;
                    toP.y = 0f;
                    if (toP.sqrMagnitude > 0.01f)
                    {
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(toP.normalized), 160f * dt);
                    }
                    PlayDogAnim("1 type_Idle_Playing");
                    wagSpeed = 16.0f;
                    wagAmplitude = 26.0f;

                    IslandInteractionFocus.RegisterCandidate(
                        "companion_dog_" + GetEntityId(),
                        Loc.T(
                            $"🐶 [E] {dogName}ni silash (Sodiq do'stingiz)",
                            $"🐶 [E] Pet {dogName} (Loyal companion)",
                            $"🐶 [E] Погладить {dogName} (Верный друг)"
                        ),
                        transform.position + Vector3.up * 0.45f,
                        3.2f,
                        0.55f,
                        false,
                        0f,
                        -0.3f,
                        () =>
                        {
                            if (petCooldown <= 0f)
                            {
                                petCooldown = 2.0f;
                                PetDog(player);
                            }
                        });
                    return true;
                }

                if (activeShelter.interiorWalkPoints.Count == 0)
                {
                    PlayDogAnim("1 type_Idle Breathing");
                    wagSpeed = 5f;
                    wagAmplitude = 10f;
                    return true;
                }

                Vector3 targetPt = activeShelter.interiorWalkPoints[interiorSpotIdx % activeShelter.interiorWalkPoints.Count];
                float dSpot = Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(targetPt.x, targetPt.z));
                if (dSpot > 0.45f)
                {
                    if (dogShelterNoProgressTimer > 1.5f)
                    {
                        interiorSpotIdx = (interiorSpotIdx + 1) % activeShelter.interiorWalkPoints.Count;
                        dogShelterNoProgressTimer = 0f;
                    }
                    else
                    {
                        bool moved = MoveDogSafely(targetPt - transform.position, 1.35f, dt);
                        if (!moved) MoveDogDoorCenterline(targetPt, 1.15f, dt);
                    }
                    PlayDogAnim("1 type_Walk_Loop");
                    wagSpeed = 7f;
                    wagAmplitude = 14f;
                }
                else
                {
                    PlayDogAnim("1 type_Idle Breathing");
                    wagSpeed = 4.5f;
                    wagAmplitude = 9f;
                    interiorWaitTimer -= dt;
                    if (interiorWaitTimer <= 0f)
                    {
                        interiorSpotIdx = (interiorSpotIdx + 1) % activeShelter.interiorWalkPoints.Count;
                        interiorWaitTimer = Random.Range(4.5f, 9.0f);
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
                    dogShelterNoProgressTimer = 0f;
                }
                else
                {
                    bool moved = (dogShelterNoProgressTimer <= 1.0f) && MoveDogSafely(activeShelter.insideEntry - transform.position, 1.95f, dt);
                    if (!moved)
                    {
                        MoveDogDoorCenterline(activeShelter.insideEntry, 1.95f, dt);
                    }
                    PlayDogAnim("1 type_Walk_Loop");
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
                        PlayDogAnim("1 type_Idle Breathing");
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
                        currentWaypointIdx = 0;
                        currentAIState = DogAIState.Patrolling;
                        doorStuckTimer = 0f;
                        dogShelterNoProgressTimer = 0f;
                    }
                }
                else
                {
                    MoveDogDoorCenterline(wp, 2.15f, dt);
                    PlayDogAnim("1 type_Walk_Loop");
                }
                return true;
            }
        }

        return false;
    }

    public void PlayBark(bool bypassCooldown = false)
    {
        PlayBarkWithPitch(Random.Range(0.94f, 1.06f), bypassCooldown);
    }

    public void PlayBarkWithPitch(float pitch, bool bypassCooldown = true)
    {
        if (audioSource == null) return;
        if (barkFriendlyClip == null)
        {
            barkFriendlyClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Dog_Bark_Friendly.wav")
                            ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Dog_Bark_Friendly.wav");
        }
        if (barkFriendlyClip == null) return;
        if (!bypassCooldown && Time.time - lastBarkTime < 2.5f) return;
        lastBarkTime = Time.time;
        audioSource.pitch = Mathf.Clamp(pitch, 0.7f, 1.4f);
        audioSource.PlayOneShot(barkFriendlyClip, 0.90f * IslandDemoMenuManager.SfxVolume);
    }

    public void PlayAlertBark()
    {
        if (audioSource == null) return;
        if (barkAlertClip == null)
        {
            barkAlertClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Dog_Bark_Alert.wav")
                         ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Dog_Bark_Alert.wav");
        }
        if (barkAlertClip == null || Time.time - lastBarkTime < 3.5f) return;
        lastBarkTime = Time.time;
        audioSource.pitch = Random.Range(0.95f, 1.05f);
        audioSource.PlayOneShot(barkAlertClip, 0.95f * IslandDemoMenuManager.SfxVolume);
    }

    public void PlayPant()
    {
        // Pant ovozi jimgina saqlanadi
    }

    void PetDog(FirstPersonPlayerController player)
    {
        wagSpeed = 24.0f;
        PlayBark(true);
        StartCoroutine(PuppyJoyHopRoutine());
        if (!isTamedByFish)
        {
            player.ShowNotification(Loc.T(
                $"<color=#FFB6C1>🐶 <b>{dogName}:</b> Erkalashdan xursand! Agar unga [E] bilan <b>Baliq</b> bersangiz, siz bilan yuradi va ovda yordam beradi!</color>",
                $"<color=#FFB6C1>🐶 <b>{dogName}:</b> Loves the pets! Feed her a <b>Fish</b> with [E] and she will follow and hunt with you!</color>",
                $"<color=#FFB6C1>🐶 <b>{dogName}:</b> Рада ласке! Дайте ей <b>Рыбу</b> [E], и она пойдёт на охоту с вами!</color>"
            ), 3.8f);
        }
        else
        {
            player.ShowNotification(Loc.T(
                $"<color=#FFB6C1>🐶 <b>{dogName} (Sodiq Nemis ovcharkasi):</b> Quvnoq vovullab erkalanganingizdan xursand bo'ldi!</color>",
                $"<color=#FFB6C1>🐶 <b>{dogName} (Loyal German Shepherd):</b> Barked happily and wagged its tail!</color>",
                $"<color=#FFB6C1>🐶 <b>{dogName} (Верная овчарка):</b> Радостно залаяла и завиляла хвостом!</color>"
            ), 3.0f);
        }
    }

    private bool CheckAndHuntWildAnimals(FirstPersonPlayerController player, float dt)
    {
        if (player == null) return false;
        var animals = IslandWildAnimalAI.AllActiveAnimals;
        IslandWildAnimalAI bestPrey = null;
        float bestScore = float.MaxValue;

        for (int i = 0; i < animals.Count; i++)
        {
            IslandWildAnimalAI a = animals[i];
            if (a == null || !a.IsAlive) continue;
            float distToPlayer = Vector3.Distance(player.transform.position, a.transform.position);
            if (distToPlayer > 24.0f) continue;

            float distToDog = Vector3.Distance(transform.position, a.transform.position);
            float score = distToDog;
            if (a.currentHealth < a.maxHealth || a.IsFleeing) score -= 8.0f;
            if (score < bestScore)
            {
                bestScore = score;
                bestPrey = a;
            }
        }

        if (bestPrey == null) return false;

        currentAIState = DogAIState.HuntingPrey;
        wagSpeed = 18.0f;
        wagAmplitude = 26.0f;

        Vector3 toPrey = bestPrey.transform.position - transform.position;
        toPrey.y = 0f;
        float preyDist = toPrey.magnitude;

        if (preyDist > 2.25f)
        {
            MoveDogSafely(toPrey, 12.6f, dt);
            PlayDogAnim("1 type_Run_Loop", "1 type_Walk_Loop");
        }
        else
        {
            if (toPrey.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(toPrey.normalized), 280f * dt);
            }
            PlayDogAnim("1 type_Idle_Playing");
            if (Time.time - lastHuntBiteTime >= 0.95f)
            {
                lastHuntBiteTime = Time.time;
                StartCoroutine(PuppyJoyHopRoutine());
                PlayAlertBark();
                bool willKill = (bestPrey.currentHealth <= 32);
                bestPrey.TakeDamage(32, bestPrey.transform.position + Vector3.up * 0.7f, transform.forward, player);
                if (willKill)
                {
                    player.ShowNotification(Loc.T(
                        $"<color=#7CFC00>🐶 <b>{dogName}</b> ovni tutdi! Go'shtini [E] bilan oling.</color>",
                        $"<color=#7CFC00>🐶 <b>{dogName}</b> caught the prey! Harvest meat with [E].</color>",
                        $"<color=#7CFC00>🐶 <b>{dogName}</b> поймала добычу! Соберите мясо [E].</color>"
                    ), 3.5f);
                }
            }
        }
        return true;
    }

    private System.Collections.IEnumerator PuppyJoyHopRoutine()
    {
        if (dogRoot == null) yield break;
        Vector3 initialPos = dogRoot.localPosition;
        float duration = 0.35f;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / duration;
            float hop = Mathf.Sin(t * Mathf.PI) * 0.18f;
            dogRoot.localPosition = initialPos + Vector3.up * hop;
            yield return null;
        }
        dogRoot.localPosition = initialPos;
    }

    private void CheckAndRecoverDogIfTrapped(float dt)
    {
        if (shelterPhase != NpcShelterPhase.Outside || IslandHermitCamp.Instance == null)
        {
            dogStuckTimer = 0f;
            return;
        }

        bool insideBuilt = (IslandBaseBuildingSystem.Instance != null &&
                            IslandBaseBuildingSystem.Instance.IsPointInsidePlayerStructure(transform.position, 0.55f));

        dogProgressSampleTimer += dt;
        if (dogProgressSampleTimer >= 0.5f)
        {
            dogProgressSampleTimer = 0f;
            float movedSq = (transform.position - dogLastProgressPos).sqrMagnitude;
            dogLastProgressPos = transform.position;
            if ((currentAIState == DogAIState.Patrolling || currentAIState == DogAIState.AttackingMonster) && movedSq < 0.04f)
            {
                dogStuckTimer += 0.5f;
            }
            else if (movedSq >= 0.09f)
            {
                dogStuckTimer = 0f;
            }
        }

        if (!insideBuilt && dogStuckTimer < 2.0f) return;

        dogStuckTimer = 0f;
        dogSteerBias *= -1;
        if (insideBuilt)
        {
            Vector3 bestSafe = IslandHermitCamp.Instance.transform.TransformPoint(CampDogWaypoints[0]);
            for (int i = 0; i < CampDogWaypoints.Length; i++)
            {
                Vector3 wp = IslandHermitCamp.Instance.transform.TransformPoint(CampDogWaypoints[i]);
                if (!IslandBaseBuildingSystem.Instance.IsPointInsidePlayerStructure(wp, 0.7f))
                {
                    bestSafe = wp;
                    currentWaypointIdx = (i + 1) % CampDogWaypoints.Length;
                    break;
                }
            }
            bestSafe.y = NpcShelterNavigator.SampleWalkableSurfaceY(bestSafe, transform, bestSafe.y);
            transform.position = bestSafe;
            currentAIState = DogAIState.Patrolling;
        }
        else
        {
            currentWaypointIdx = (currentWaypointIdx + 1) % CampDogWaypoints.Length;
        }
    }

    private bool MoveDogSafely(Vector3 desiredDir, float speed, float dt)
    {
        desiredDir.y = 0f;
        if (desiredDir.sqrMagnitude < 0.0001f) return false;
        desiredDir.Normalize();

        float checkDist = Mathf.Max(0.75f, speed * dt + 0.45f);
        Vector3 chosen = NpcShelterNavigator.ComputeSmartMoveDirection(
            transform.position, desiredDir, checkDist, 0.24f, 0.45f, 1.00f, transform, ref dogSteerBias);

        if (chosen.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(chosen), 200f * dt);
            transform.position += chosen * speed * dt;
            return true;
        }
        dogStuckTimer += dt;
        return false;
    }

    bool CheckForNearbyMonsters()
    {
        FirstPersonPlayerController player = FirstPersonPlayerController.Instance ?? FindAnyObjectByType<FirstPersonPlayerController>();
        float dt = Time.deltaTime;

        // 1. Zombilar va oddiy maxluqlarni tekshirish:
        Transform nearestTarget = null;
        IslandMonsterAI nearestMonster = null;
        float closestDist = 28.0f;

        var monsters = IslandMonsterAI.AllActiveMonsters;
        for (int i = 0; i < monsters.Count; i++)
        {
            IslandMonsterAI m = monsters[i];
            if (m == null || !m.IsActiveAndVisible) continue;

            float dist = Vector3.Distance(transform.position, m.transform.position);
            if (dist < closestDist)
            {
                closestDist = dist;
                nearestMonster = m;
                nearestTarget = m.transform;
            }
        }

        if (nearestTarget != null)
        {
            combatTarget = nearestTarget;
            currentAIState = DogAIState.AttackingMonster;

            float distToPlayerNow = (player != null) ? Vector3.Distance(transform.position, player.transform.position) : 999f;
            if (distToPlayerNow <= 32f) PlayAlertBark();

            // Maxluq tomonga o'girilish:
            Vector3 mDir = (nearestTarget.position - transform.position);
            mDir.y = 0f;
            if (mDir.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(mDir.normalized), dt * 10f);
            }

            // Maxluqqa tashlanish va yugurish:
            if (closestDist > biteRange)
            {
                MoveDogSafely(mDir, 5.4f, dt);
                PlayDogAnim("1 type_Run Loop");
            }
            else
            {
                // Tishlash masofasida:
                PlayDogAnim("1 type_Idle_Playing");

                if (Time.time - lastBiteTime >= biteCooldown)
                {
                    lastBiteTime = Time.time;
                    StartCoroutine(PuppyJoyHopRoutine()); // Oldinga sakrab tishlash

                    float distToPlayer = (player != null) ? Vector3.Distance(transform.position, player.transform.position) : 999f;
                    bool playerIsNear = (distToPlayer <= 20f);
                    if (playerIsNear) PlayAlertBark();

                    IslandMonsterAI mAI = nearestMonster;
                    if (mAI != null)
                    {
                        mAI.TakeDamage(biteDamage, transform.position + Vector3.up * 0.6f, transform.forward);
                        if (player != null && playerIsNear)
                        {
                            player.ShowNotification(Loc.T(
                                $"<color=#FF7777>🐕 <b>{dogName} (Sodiq It):</b> Maxluqqa tashlanib tishlab oldi! (-{biteDamage} HP)</color>",
                                $"<color=#FF7777>🐕 <b>{dogName} (Loyal Dog):</b> Lunged and bit the monster! (-{biteDamage} HP)</color>",
                                $"<color=#FF7777>🐕 <b>{dogName} (Верный пёс):</b> Бросилась и укусила монстра! (-{biteDamage} HP)</color>"
                            ), 1.8f);
                        }
                    }

                    IslandGoreSystem.SpawnBloodSpray(transform.position + transform.forward * 1.2f + Vector3.up * 0.5f, Vector3.up, 16);
                }
            }

            wagSpeed = 20.0f;
            wagAmplitude = 26.0f;
            return true;
        }

        combatTarget = null;
        return false;
    }
}
