using UnityEngine;

/// <summary>
/// Orol Tabiat Hayoti va Jonli Muhit Nazoratchisi (Island Wildlife & Living Ambiance).
/// - Osmonda muallaq suzuvchi va aylanuvchi orol qushlari (Seagulls & Island Eagles).
/// - Kun va tun tabiat tovushlari (qushlar chug'uri, dengiz shabadasi, tungi chigirtkalar).
/// - Orolni jonli va nafas oluvchi tabiatga aylantirish.
/// </summary>
public class IslandWildlifeAmbiance : MonoBehaviour
{
    public static IslandWildlifeAmbiance Instance { get; private set; }

    [Header("Osmondagi Qushlar To'dasi")]
    public int birdCount = 8;
    public float birdFlightRadius = 450.0f;
    public float birdFlightAltitude = 65.0f;
    public float birdSpeed = 9.5f;

    private GameObject[] birds;
    private float[] birdAngles;
    private float[] birdRadii;
    private float[] birdYOffsets;

    private AudioSource dayForestAudio;
    private AudioSource nightCricketsAudio;

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        SpawnSoaringBirds();
        SetupAmbientAudio();
    }

    void SetupAmbientAudio()
    {
        dayForestAudio = gameObject.AddComponent<AudioSource>();
        dayForestAudio.playOnAwake = false;
        dayForestAudio.loop = true;
        dayForestAudio.spatialBlend = 0f;
        dayForestAudio.volume = 0f;
        AudioClip forestClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ForestAmbience.mp3");
        if (forestClip != null) dayForestAudio.clip = forestClip;

        nightCricketsAudio = gameObject.AddComponent<AudioSource>();
        nightCricketsAudio.playOnAwake = false;
        nightCricketsAudio.loop = true;
        nightCricketsAudio.spatialBlend = 0f;
        nightCricketsAudio.volume = 0f;
        AudioClip cricketsClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_NightCrickets.mp3");
        if (cricketsClip != null) nightCricketsAudio.clip = cricketsClip;
    }

    void UpdateAmbientAudio()
    {
        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        bool muteAll = IslandDemoMenuManager.IsMenuOpen
                    || player == null
                    || player.isOnShipDeck
                    || player.isIntroCutsceneActive
                    || player.isHeadUnderwater;

        bool isNight = (DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight);
        float ambScale = IslandDemoMenuManager.AmbientVolume;
        float rainQuiet = (IslandWeatherSystem.Instance != null)
            ? Mathf.Lerp(1f, 0.28f, IslandWeatherSystem.Instance.RainIntensity)
            : 1f;

        float targetDay = (!muteAll && !isNight) ? (0.32f * ambScale * rainQuiet) : 0f;
        float targetNight = (!muteAll && isNight) ? (0.36f * ambScale * rainQuiet) : 0f;

        UpdateAmbienceSource(dayForestAudio, targetDay);
        UpdateAmbienceSource(nightCricketsAudio, targetNight);
    }

    private void UpdateAmbienceSource(AudioSource src, float targetVol)
    {
        if (src == null || src.clip == null) return;
        if (targetVol > 0.005f && !src.isPlaying)
        {
            src.Play();
        }
        src.volume = Mathf.MoveTowards(src.volume, targetVol, Time.deltaTime * 0.35f);
        if (targetVol <= 0.001f && src.volume <= 0.005f && src.isPlaying)
        {
            src.volume = 0f;
            src.Pause();
        }
    }

    public static void EnsureAmbianceAtRuntime()
    {
        if (Instance != null) return;
        GameObject aObj = GameObject.Find("Orol_Jonli_Tabiat_Nazoratchisi");
        if (aObj == null) aObj = new GameObject("Orol_Jonli_Tabiat_Nazoratchisi");
        if (aObj.GetComponent<IslandWildlifeAmbiance>() == null)
        {
            aObj.AddComponent<IslandWildlifeAmbiance>();
        }
    }

    void SpawnSoaringBirds()
    {
        birds = new GameObject[birdCount];
        birdAngles = new float[birdCount];
        birdRadii = new float[birdCount];
        birdYOffsets = new float[birdCount];

        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");
        Material birdMat = new Material(lit);
        birdMat.color = new Color(0.92f, 0.94f, 0.95f); // Oppoq chiroyli dengiz qushlari
        birdMat.SetFloat("_Smoothness", 0.2f);

        GameObject flockContainer = new GameObject("Osmondagi_Qushlar_Flock");
        flockContainer.transform.SetParent(transform);

        for (int i = 0; i < birdCount; i++)
        {
            GameObject bird = new GameObject($"Orol_Qushi_{i + 1}");
            bird.transform.SetParent(flockContainer.transform);

            // Tana:
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Bird_Body";
            body.transform.SetParent(bird.transform, false);
            body.transform.localScale = new Vector3(0.22f, 0.16f, 0.75f);
            body.GetComponent<Renderer>().material = birdMat;
            Destroy(body.GetComponent<Collider>());

            // Chap qanot:
            GameObject leftWing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leftWing.name = "Left_Wing";
            leftWing.transform.SetParent(bird.transform, false);
            leftWing.transform.localPosition = new Vector3(-0.65f, 0.05f, 0.05f);
            leftWing.transform.localScale = new Vector3(1.1f, 0.03f, 0.35f);
            leftWing.transform.localRotation = Quaternion.Euler(0f, 15f, 5f);
            leftWing.GetComponent<Renderer>().material = birdMat;
            Destroy(leftWing.GetComponent<Collider>());

            // O'ng qanot:
            GameObject rightWing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rightWing.name = "Right_Wing";
            rightWing.transform.SetParent(bird.transform, false);
            rightWing.transform.localPosition = new Vector3(0.65f, 0.05f, 0.05f);
            rightWing.transform.localScale = new Vector3(1.1f, 0.03f, 0.35f);
            rightWing.transform.localRotation = Quaternion.Euler(0f, -15f, -5f);
            rightWing.GetComponent<Renderer>().material = birdMat;
            Destroy(rightWing.GetComponent<Collider>());

            birds[i] = bird;
            birdAngles[i] = (float)i / birdCount * Mathf.PI * 2.0f;
            birdRadii[i] = Random.Range(280.0f, birdFlightRadius);
            birdYOffsets[i] = Random.Range(-8.0f, 14.0f);
        }
    }

    void Update()
    {
        UpdateAmbientAudio();
        if (birds == null) return;

        float dt = Time.deltaTime;
        float islandCenterX = 600.0f;
        float islandCenterZ = 700.0f;

        for (int i = 0; i < birds.Length; i++)
        {
            if (birds[i] == null) continue;

            birdAngles[i] += (birdSpeed / birdRadii[i]) * dt;
            float ang = birdAngles[i];

            float x = islandCenterX + Mathf.Cos(ang) * birdRadii[i];
            float z = islandCenterZ + Mathf.Sin(ang) * birdRadii[i];
            float y = birdFlightAltitude + birdYOffsets[i] + Mathf.Sin(Time.time * 1.5f + i) * 2.5f;

            Vector3 newPos = new Vector3(x, y, z);
            birds[i].transform.position = newPos;

            // Uchish yo'nalishiga qarab burilish:
            Vector3 tangentDir = new Vector3(-Mathf.Sin(ang), 0f, Mathf.Cos(ang));
            birds[i].transform.rotation = Quaternion.LookRotation(tangentDir);

            // Qanotlarning mayin harakati:
            Transform lw = birds[i].transform.Find("Left_Wing");
            Transform rw = birds[i].transform.Find("Right_Wing");
            float flapAngle = Mathf.Sin(Time.time * 6.0f + i * 1.5f) * 18.0f;

            if (lw != null) lw.localRotation = Quaternion.Euler(0f, 15f, flapAngle);
            if (rw != null) rw.localRotation = Quaternion.Euler(0f, -15f, -flapAngle);
        }
    }
}
