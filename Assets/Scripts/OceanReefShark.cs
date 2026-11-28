using UnityEngine;

/// <summary>
/// Haqiqiy 3D Yirtqich Akula Tizimi (Ocean Reef Shark AI).
/// - Faqat va faqat OKEAN SUVIDA suzadi (suv sathi Y = 0m, suzish chuqurligi Y = -0.7m .. -3.5m).
/// - Hech qachon osmonga uchmaydi yoki quruqlikka chiqmaydi!
/// - Faqat gorizontal tekislikda (pitch = 0) qomatini tekis tutib, ilonizi to'lqinlanib suzadi.
/// - Suv yuzasiga yaqin suzganda mashhur orqa qanoti (dorsal fin) suv to'lqinlarini yorib ko'rinadi.
/// - O'yinchi kemada yoki sohilda bo'lsa teginmaydi, faqat o'yinchi chuqur suvda suzganda xavf soladi.
/// </summary>
public class OceanReefShark : MonoBehaviour
{
    public static OceanReefShark Instance { get; private set; }

    [Header("Akula Parametrlari")]
    public float sharkScale = 0.38f; // ~3.4 metr uzunlikdagi yirtqich
    public float patrolSpeed = 2.8f;
    public float turnSpeed = 1.8f;
    public int sharkHealth = 150;

    [Header("Okean Patrul Hududi (Faqat Chuqur Suv)")]
    public Vector2 patrolCenter = new Vector2(860f, 1220f); // Kema va rifdan tashqaridagi ochiq chuqur dengiz
    public Vector2 patrolRadius = new Vector2(70f, 65f);
    public float normalDepthY = -1.42f; // Orqa qanoti suv yuzasiga yaqin, tanasi to'liq suv ostida

    private GameObject modelInstance;
    private Vector3 targetWaypoint;
    private float changeWaypointTimer = 0f;
    private float attackCooldown = 0f;
    private bool isFleeing = false;
    private float fleeTimer = 0f;

    void Awake()
    {
        Instance = this;
    }

    private float SampleGroundY(float x, float z)
    {
        Terrain activeT = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (activeT == null) return -10f;
        return activeT.SampleHeight(new Vector3(x, 0f, z)) + activeT.transform.position.y;
    }

    private bool IsDeepWater(float x, float z, float minDepth = 3.0f)
    {
        return SampleGroundY(x, z) <= -minDepth;
    }

    void Start()
    {
        normalDepthY = -1.42f;
        if (patrolCenter.y < 1210f) patrolCenter = new Vector2(860f, 1220f);

        Vector2 dirOffshore = new Vector2(0.45f, 0.90f).normalized;
        int guard = 0;
        while (!IsDeepWater(patrolCenter.x, patrolCenter.y, 3.5f) && guard++ < 40)
        {
            patrolCenter += dirOffshore * 5.0f;
        }

        // 1. Agar akula avval osmonda yoki sayozlikda qolib ketgan bo'lsa, uni darhol chuqur suvga tushiramiz:
        Vector3 startPos = new Vector3(patrolCenter.x, normalDepthY, patrolCenter.y);
        if (!IsDeepWater(startPos.x, startPos.z, 3.2f))
        {
            startPos = new Vector3(patrolCenter.x + 25f, normalDepthY, patrolCenter.y + 35f);
        }
        transform.position = startPos;

        SetupSharkModel();
        PickNewWaypoint();
    }

    /// <summary>
    /// Foydalanuvchi yuklagan 3D Shark modelini yuklash va material berish:
    /// </summary>
    void SetupSharkModel()
    {
        GameObject sharkPrefab = null;
        sharkPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Models/Shark/Shark_1.obj");

        if (sharkPrefab != null)
        {
            modelInstance = Instantiate(sharkPrefab, transform);
            modelInstance.name = "Shark_Model_Mesh";
            modelInstance.transform.localPosition = Vector3.zero;
            modelInstance.transform.localRotation = Quaternion.identity;
            modelInstance.transform.localScale = Vector3.one * sharkScale;

            Shader litShader = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard", "Diffuse");

            // Akula terisi uchun PBR material (Glistening Oceanic Predator Skin):
            Material skinMat = new Material(litShader);
            Color skinColor = new Color(0.20f, 0.28f, 0.36f);
            skinMat.color = skinColor;
            if (skinMat.HasProperty("_BaseColor")) skinMat.SetColor("_BaseColor", skinColor);
            if (skinMat.HasProperty("_Smoothness")) skinMat.SetFloat("_Smoothness", 0.78f);
            if (skinMat.HasProperty("_Metallic")) skinMat.SetFloat("_Metallic", 0.05f);

            // Ko'zlari:
            Material eyeMat = new Material(litShader);
            Color eyeColor = new Color(0.04f, 0.04f, 0.04f);
            eyeMat.color = eyeColor;
            if (eyeMat.HasProperty("_BaseColor")) eyeMat.SetColor("_BaseColor", eyeColor);
            if (eyeMat.HasProperty("_Smoothness")) eyeMat.SetFloat("_Smoothness", 0.95f);

            // Tishlari:
            Material teethMat = new Material(litShader);
            Color teethColor = new Color(0.92f, 0.90f, 0.85f);
            teethMat.color = teethColor;
            if (teethMat.HasProperty("_BaseColor")) teethMat.SetColor("_BaseColor", teethColor);
            if (teethMat.HasProperty("_Smoothness")) teethMat.SetFloat("_Smoothness", 0.45f);

            Renderer[] rends = modelInstance.GetComponentsInChildren<Renderer>();
            for (int i = 0; i < rends.Length; i++)
            {
                Material[] mats = rends[i].sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] != null)
                    {
                        string mName = mats[m].name.ToLowerInvariant();
                        if (mName.Contains("sphere") || mName.Contains("eye"))
                        {
                            mats[m] = eyeMat;
                        }
                        else if (mName.Contains("teeth") || mName.Contains("jaw"))
                        {
                            mats[m] = teethMat;
                        }
                        else
                        {
                            mats[m] = skinMat;
                        }
                    }
                    else
                    {
                        mats[m] = skinMat;
                    }
                }
                rends[i].sharedMaterials = mats;
            }
        }
        else
        {
            modelInstance = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            modelInstance.name = "Fallback_Shark";
            modelInstance.transform.SetParent(transform, false);
            modelInstance.transform.localScale = new Vector3(0.9f, 0.8f, 3.2f);
            modelInstance.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }

        BoxCollider box = gameObject.AddComponent<BoxCollider>();
        box.size = new Vector3(1.6f, 1.4f, 4.2f);
        box.isTrigger = true;
    }

    void Update()
    {
        attackCooldown -= Time.deltaTime;

        // 1. Ilonizi to'lqinlanib suzish (Serpentine undulation - faqat gorizontal burilish):
        float speed = isFleeing ? patrolSpeed * 2.2f : patrolSpeed;
        if (modelInstance != null)
        {
            float waveWiggle = Mathf.Sin(Time.time * 4.5f * (speed / patrolSpeed)) * 6.5f;
            modelInstance.transform.localRotation = Quaternion.Euler(0f, waveWiggle, 0f);
        }

        // 2. Qochish rejimi taymeri:
        if (isFleeing)
        {
            fleeTimer -= Time.deltaTime;
            if (fleeTimer <= 0f) isFleeing = false;
        }

        // 3. O'yinchi FAQAT chuqur suvda suzayotganda ta'qib qilish (Kemada yoki quruqlikda bo'lsa teginmaydi):
        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (!isFleeing && player != null && player.isSwimming && !player.isOnShipDeck &&
            IsDeepWater(player.transform.position.x, player.transform.position.z, 2.5f))
        {
            float distToPlayer = Vector3.Distance(transform.position, player.transform.position);

            // Agar o'yinchi chuqur suvda va akulaga 24m masofada bo'lsa:
            if (distToPlayer < 24.0f)
            {
                // Gorizontal aylanib suzish:
                Vector3 playerDir = (player.transform.position - transform.position);
                playerDir.y = 0f; // Aslo vertikal ko'tarilmaydi!
                playerDir.Normalize();

                Vector3 sideCircle = Vector3.Cross(playerDir, Vector3.up);
                Vector3 candidate = new Vector3(player.transform.position.x + sideCircle.x * 12.0f, normalDepthY, player.transform.position.z + sideCircle.z * 12.0f);
                if (IsDeepWater(candidate.x, candidate.z, 2.8f))
                {
                    targetWaypoint = candidate;
                }

                // Agar juda yaqin kelsa va chaqsa:
                if (distToPlayer < 2.5f && attackCooldown <= 0f)
                {
                    player.TakeDamage(18);
                    attackCooldown = 3.5f;
                    player.ShowNotification(Loc.T(
                        "<color=red>🦈 <b>DIQQAT! Akula tishladi!</b> Tezroq qirg'oqqa yoki kemaga chiqing!</color>",
                        "<color=red>🦈 <b>WARNING! Shark bite!</b> Swim to shore or board the ship quickly!</color>",
                        "<color=red>🦈 <b>ОСТОРОЖНО! Укус акулы!</b> Плывите к берегу или на корабль!</color>"
                    ), 3.0f);
                }
            }
        }

        // Sayozlikka yoki quruqlikka kirib qolsa darhol chuqur suvga qaytish:
        if (SampleGroundY(transform.position.x, transform.position.z) > -2.4f)
        {
            Vector3 bestEscape = Vector3.zero;
            float deepest = 999f;
            for (int i = 0; i < 8; i++)
            {
                float ang = i * (Mathf.PI * 0.25f);
                Vector3 probe = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                float g = SampleGroundY(transform.position.x + probe.x * 15f, transform.position.z + probe.z * 15f);
                if (g < deepest)
                {
                    deepest = g;
                    bestEscape = probe;
                }
            }
            if (bestEscape.sqrMagnitude > 0.01f)
            {
                transform.position += bestEscape.normalized * (patrolSpeed * 2.0f * Time.deltaTime);
                targetWaypoint = transform.position + bestEscape.normalized * 25f;
            }
        }

        // 4. Waypoint vaqtini yangilash:
        changeWaypointTimer -= Time.deltaTime;
        float distH = Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(targetWaypoint.x, targetWaypoint.z));
        if (changeWaypointTimer <= 0f || distH < 2.5f)
        {
            PickNewWaypoint();
        }

        // Oldinda sayozlik bo'lsa darhol boshqa chuqur yo'nalish tanlash:
        Vector3 ahead = transform.position + transform.forward * 6.0f;
        if (!IsDeepWater(ahead.x, ahead.z, 2.8f))
        {
            PickNewWaypoint();
        }

        // 5. FAQAT GORIZONTAL HARAKAT VA BURILISH (Pitch aslo ko'tarilmaydi!):
        Vector3 moveDir = (targetWaypoint - transform.position);
        moveDir.y = 0f; // Vertikal ko'tarilishni butunlay nol qilamiz!

        if (moveDir.sqrMagnitude > 0.1f)
        {
            Quaternion lookRot = Quaternion.LookRotation(moveDir.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, lookRot, Time.deltaTime * (IsDeepWater(ahead.x, ahead.z, 2.8f) ? turnSpeed : turnSpeed * 2.8f));
            Vector3 nextPos = transform.position + transform.forward * (speed * Time.deltaTime);
            if (IsDeepWater(nextPos.x, nextPos.z, 2.5f))
            {
                transform.position = nextPos;
            }
        }
    }

    void LateUpdate()
    {
        // 6. QAT'IY SUV BALANDLIGI CHEKLOVI (ABSOLUTE WATER LEVEL CLAMP):
        // Shark_1.obj markazi qorin pastida bo'lgani uchun (balandligi ~1.31m), tana doimo suv ichida qoladi!
        float groundY = SampleGroundY(transform.position.x, transform.position.z);
        float maxAllowedY = -1.28f;
        float minAllowedY = Mathf.Clamp(groundY + 0.35f, -3.6f, maxAllowedY);
        float desiredY = normalDepthY + Mathf.Sin(Time.time * 1.15f) * 0.10f;

        float clampedY = Mathf.Clamp(desiredY, minAllowedY, maxAllowedY);
        transform.position = new Vector3(transform.position.x, clampedY, transform.position.z);

        // Qomatni gorizontal tekis tutish (Akula osmonga qarab qiyshayib qolmasligi uchun):
        Vector3 euler = transform.rotation.eulerAngles;
        transform.rotation = Quaternion.Euler(0f, euler.y, 0f);
    }

    void PickNewWaypoint()
    {
        changeWaypointTimer = Random.Range(10f, 18f);

        for (int attempt = 0; attempt < 24; attempt++)
        {
            float randX = patrolCenter.x + Random.Range(-patrolRadius.x, patrolRadius.x);
            float randZ = patrolCenter.y + Random.Range(-patrolRadius.y, patrolRadius.y);
            if (IsDeepWater(randX, randZ, 3.2f) &&
                IsDeepWater((transform.position.x + randX) * 0.5f, (transform.position.z + randZ) * 0.5f, 2.8f))
            {
                targetWaypoint = new Vector3(randX, normalDepthY, randZ);
                return;
            }
        }

        targetWaypoint = new Vector3(patrolCenter.x + 25f, normalDepthY, patrolCenter.y + 35f);
    }

    /// <summary>
    /// O'yinchi bolta bilan zarba berganda:
    /// </summary>
    public void TakeAxeHit(int damage, FirstPersonPlayerController player)
    {
        sharkHealth -= damage;
        SurvivalAxe.SpawnWoodChips(transform.position, Vector3.up);

        if (player != null)
        {
            player.ShowNotification(Loc.T(
                $"<color=#FF4444>🦈 Akulaga bolta bilan zarba berildi! ({sharkHealth} HP)</color>",
                $"<color=#FF4444>🦈 Shark struck with axe! ({sharkHealth} HP)</color>",
                $"<color=#FF4444>🦈 Удар топором по акуле! ({sharkHealth} HP)</color>"
            ), 3.0f);
        }

        // Chuqur dengizga qarab qochish:
        isFleeing = true;
        fleeTimer = 8.0f;
        Vector3 fleeDir = (transform.position - (player != null ? player.transform.position : transform.position));
        fleeDir.y = 0f;
        fleeDir.Normalize();

        targetWaypoint = new Vector3(transform.position.x + fleeDir.x * 45.0f, normalDepthY - 0.5f, transform.position.z + fleeDir.z * 45.0f);
    }
}
