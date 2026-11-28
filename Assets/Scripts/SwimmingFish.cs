using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Haqiqiy 3D Tropik Baliq Tizimi (Realistic 3D Swimming Fish & Fishing AI).
/// - Dengizning tiniq suvida to'da bo'lib suzib yuradi.
/// - Dumini tebratib (tail wagging), suvda erkin manyovr qiladi.
/// - O'yinchi yaqin kelganda [E] yoki bolta bilan ovlab (tutib) oladi.
/// - Tutilgan baliqni [F3] bilan yeb jonni to'ldirish yoki gulxanda pishirish mumkin.
/// </summary>
public class SwimmingFish : MonoBehaviour
{
    public static List<SwimmingFish> allFish = new List<SwimmingFish>();

    [Header("Baliq Turi va Xususiyatlari")]
    public string speciesName = "Tropik Koral Baliq";
    public Color bodyColor = new Color(1.0f, 0.45f, 0.1f);
    public Color finColor = new Color(1.0f, 0.85f, 0.2f);
    public float baseScale = 0.55f;

    [Header("Suzish Fizikasi va AI")]
    public float swimSpeed = 2.2f;
    public float turnSpeed = 3.5f;
    public float wagFrequency = 8.0f;
    public float wagAngle = 24.0f;
    public float catchDistance = 2.5f;

    private Transform tailTransform;
    private Vector3 targetWaypoint;
    private float changeWaypointTimer = 0f;
    private float phaseOffset;
    private bool isStartled = false;
    private float startleTimer = 0f;
    private Collider fishCollider;

    // Lagunadagi tabiiy suzish maydoni (Orol qirg'og'idagi tiniq sayozlik va rif):
    public static readonly Vector2 lagoonCenter = new Vector2(805f, 1135f);
    public static readonly Vector2 lagoonRadius = new Vector2(75f, 75f);
    public const float minDepthY = -3.2f;
    public const float maxDepthY = -0.55f;

    void OnEnable()
    {
        if (!allFish.Contains(this)) allFish.Add(this);
    }

    void OnDisable()
    {
        allFish.Remove(this);
    }

    void Awake()
    {
        phaseOffset = Random.Range(0f, 100f);
    }

    void Start()
    {
        PickNewWaypoint();
        BuildFishBody();
    }

    /// <summary>
    /// Haqiqiy 3D baliq modelini (Fish.fbx + Fish_Diffuse.png) URP material va to'g'ri o'lcham bilan yaratish.
    /// Baliq tanasini suvda ham, o'yinchi qo'lida ham bir xil ishlatish mumkin.
    /// </summary>
    public static GameObject CreateRealFishVisual(Transform parent, float targetLength, Color tintColor)
    {
        GameObject fishPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Models/RealisticFish/Fish.fbx");
        if (fishPrefab == null) return null;

        Texture2D fishTex = IslandAssetRegistry.Load<Texture2D>("Assets/Models/RealisticFish/Fish_Diffuse.png");

        GameObject pivot = new GameObject("Real_Fish_Pivot");
        pivot.transform.localPosition = Vector3.zero;
        pivot.transform.localRotation = Quaternion.identity;
        pivot.transform.localScale = Vector3.one;

        GameObject inst = Object.Instantiate(fishPrefab, pivot.transform);
        inst.name = "Fish_Model";
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        inst.transform.localScale = Vector3.one;

        foreach (var col in inst.GetComponentsInChildren<Collider>(true))
        {
            Destroy(col);
        }

        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");
        Material fishMat = new Material(lit);
        fishMat.name = "RealFish_URP_Mat";
        Color finalTint = Color.Lerp(Color.white, tintColor, 0.28f);
        fishMat.color = finalTint;
        if (fishMat.HasProperty("_BaseColor")) fishMat.SetColor("_BaseColor", finalTint);
        if (fishTex != null)
        {
            fishMat.mainTexture = fishTex;
            if (fishMat.HasProperty("_BaseMap")) fishMat.SetTexture("_BaseMap", fishTex);
        }
        if (fishMat.HasProperty("_Smoothness")) fishMat.SetFloat("_Smoothness", 0.78f);
        if (fishMat.HasProperty("_Metallic")) fishMat.SetFloat("_Metallic", 0.08f);

        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            Material[] mats = r.sharedMaterials;
            if (mats == null || mats.Length == 0)
            {
                r.sharedMaterial = fishMat;
            }
            else
            {
                for (int i = 0; i < mats.Length; i++) mats[i] = fishMat;
                r.sharedMaterials = mats;
            }
        }

        // MeshFilter chegaralari orqali aniq lokal o'lcham va markazni hisoblash (faol bo'lmasa ham ishlaydi):
        Bounds combinedBounds = new Bounds(Vector3.zero, Vector3.zero);
        bool hasBounds = false;
        Matrix4x4 pivotWorldToLocal = pivot.transform.worldToLocalMatrix;

        foreach (var mf in inst.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 m = pivotWorldToLocal * mf.transform.localToWorldMatrix;
            Vector3 c = mb.center;
            Vector3 e = mb.extents;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 pt = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                        if (!hasBounds)
                        {
                            combinedBounds = new Bounds(pt, Vector3.zero);
                            hasBounds = true;
                        }
                        else
                        {
                            combinedBounds.Encapsulate(pt);
                        }
                    }
                }
            }
        }

        if (hasBounds)
        {
            float maxDim = Mathf.Max(combinedBounds.size.x, Mathf.Max(combinedBounds.size.y, combinedBounds.size.z));
            float s = (maxDim > 0.0001f) ? (targetLength / maxDim) : 1f;
            pivot.transform.localScale = Vector3.one * s;
            inst.transform.localPosition = -combinedBounds.center;
        }

        if (parent != null)
        {
            pivot.transform.SetParent(parent, false);
        }

        return pivot;
    }

    /// <summary>
    /// Chiroyli 3D tropik baliq tanasini, suzgichlarini va harakatlanuvchi dumini yaratish:
    /// </summary>
    void BuildFishBody()
    {
        GameObject realFish = CreateRealFishVisual(transform, 0.65f * baseScale, bodyColor);
        if (realFish != null)
        {
            tailTransform = realFish.transform;

            // Baliq uchun Capsule Collider (interaksiya va nishonga olish uchun):
            CapsuleCollider realCap = gameObject.AddComponent<CapsuleCollider>();
            realCap.radius = 0.28f * baseScale;
            realCap.height = 1.35f * baseScale;
            realCap.direction = 2; // Z-axis forward
            realCap.isTrigger = true;
            fishCollider = realCap;
            return;
        }

        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");

        // 1. Asosiy tana (Fusiform Tana):
        GameObject bodyObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        bodyObj.name = "Fish_Body";
        bodyObj.transform.SetParent(transform, false);
        bodyObj.transform.localPosition = Vector3.zero;
        bodyObj.transform.localRotation = Quaternion.identity;
        bodyObj.transform.localScale = new Vector3(0.24f, 0.48f, 0.95f) * baseScale;

        Material bodyMat = new Material(s);
        bodyMat.color = bodyColor;
        if (bodyMat.HasProperty("_BaseColor")) bodyMat.SetColor("_BaseColor", bodyColor);
        if (bodyMat.HasProperty("_Smoothness")) bodyMat.SetFloat("_Smoothness", 0.85f);
        if (bodyMat.HasProperty("_Metallic")) bodyMat.SetFloat("_Metallic", 0.15f);
        bodyObj.GetComponent<Renderer>().sharedMaterial = bodyMat;

        Collider bc = bodyObj.GetComponent<Collider>();
        if (bc != null) Destroy(bc);

        // 2. Dum pivo'ti va dum suzgichi (Wagging Caudal Fin):
        GameObject tailPivot = new GameObject("Tail_Pivot");
        tailPivot.transform.SetParent(transform, false);
        tailPivot.transform.localPosition = new Vector3(0f, 0f, -0.42f * baseScale);
        tailTransform = tailPivot.transform;

        GameObject finObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        finObj.name = "Caudal_Fin";
        finObj.transform.SetParent(tailPivot.transform, false);
        finObj.transform.localPosition = new Vector3(0f, 0f, -0.22f * baseScale);
        finObj.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        finObj.transform.localScale = new Vector3(0.04f, 0.38f, 0.38f) * baseScale;

        Material finMat = new Material(s);
        finMat.color = finColor;
        if (finMat.HasProperty("_BaseColor")) finMat.SetColor("_BaseColor", finColor);
        if (finMat.HasProperty("_Smoothness")) finMat.SetFloat("_Smoothness", 0.80f);
        finObj.GetComponent<Renderer>().sharedMaterial = finMat;

        Collider fc = finObj.GetComponent<Collider>();
        if (fc != null) Destroy(fc);

        // 3. Orqa suzgich (Dorsal Fin):
        GameObject dorsalObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        dorsalObj.name = "Dorsal_Fin";
        dorsalObj.transform.SetParent(transform, false);
        dorsalObj.transform.localPosition = new Vector3(0f, 0.28f * baseScale, 0.05f * baseScale);
        dorsalObj.transform.localRotation = Quaternion.Euler(30f, 0f, 0f);
        dorsalObj.transform.localScale = new Vector3(0.035f, 0.28f, 0.35f) * baseScale;
        dorsalObj.GetComponent<Renderer>().sharedMaterial = finMat;
        Collider dc = dorsalObj.GetComponent<Collider>();
        if (dc != null) Destroy(dc);

        // 4. Yon suzgichlar (Pectoral Fins):
        for (int dir = -1; dir <= 1; dir += 2)
        {
            GameObject pecObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pecObj.name = dir > 0 ? "Pectoral_R" : "Pectoral_L";
            pecObj.transform.SetParent(transform, false);
            pecObj.transform.localPosition = new Vector3(dir * 0.16f * baseScale, -0.05f * baseScale, 0.12f * baseScale);
            pecObj.transform.localRotation = Quaternion.Euler(15f, dir * 35f, dir * 25f);
            pecObj.transform.localScale = new Vector3(0.02f, 0.14f, 0.24f) * baseScale;
            pecObj.GetComponent<Renderer>().sharedMaterial = finMat;
            Collider pc = pecObj.GetComponent<Collider>();
            if (pc != null) Destroy(pc);
        }

        // 5. Baliq uchun Capsule Collider (interaksiya va nishonga olish uchun):
        CapsuleCollider cap = gameObject.AddComponent<CapsuleCollider>();
        cap.radius = 0.28f * baseScale;
        cap.height = 1.35f * baseScale;
        cap.direction = 2; // Z-axis forward
        cap.isTrigger = true;
        fishCollider = cap;
    }

    void Update()
    {
        // 1. Dinamik Dum Tebranishi (Procedural Tail Wagging):
        float currentSpeed = swimSpeed;
        if (isStartled)
        {
            currentSpeed *= 2.3f;
            startleTimer -= Time.deltaTime;
            if (startleTimer <= 0f) isStartled = false;
        }

        if (tailTransform != null)
        {
            float wag = Mathf.Sin((Time.time * wagFrequency * (currentSpeed / swimSpeed)) + phaseOffset) * wagAngle;
            if (tailTransform.name == "Real_Fish_Pivot")
            {
                tailTransform.localRotation = Quaternion.Euler(0f, wag * 0.38f, 0f);
            }
            else
            {
                tailTransform.localRotation = Quaternion.Euler(0f, wag, 0f);
            }
        }

        // 2. Waypoint navigatsiyasi:
        changeWaypointTimer -= Time.deltaTime;
        if (changeWaypointTimer <= 0f || Vector3.Distance(transform.position, targetWaypoint) < 1.2f)
        {
            PickNewWaypoint();
        }

        // 3. O'yinchidan cho'chish (agar o'yinchi 3.5m dan tez suzib kelsa):
        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (player != null)
        {
            float distToPlayer = Vector3.Distance(transform.position, player.transform.position);
            if (distToPlayer < 3.2f && !isStartled)
            {
                // O'yinchidan uzoqroqqa suzib qochish:
                Vector3 escapeDir = (transform.position - player.transform.position).normalized;
                targetWaypoint = transform.position + escapeDir * 12.0f;
                ClampTargetWaypoint();
                isStartled = true;
                startleTimer = 3.5f;
            }
        }

        // 4. Mo''tadil burilish va oldinga suzish:
        Vector3 moveDir = (targetWaypoint - transform.position);
        if (moveDir.sqrMagnitude > 0.01f)
        {
            Quaternion targetRot = Quaternion.LookRotation(moveDir.normalized, Vector3.up);
            // Burilganda mayin yonga egilish (Bank roll):
            float turnAngle = Vector3.SignedAngle(transform.forward, moveDir.normalized, Vector3.up);
            Quaternion bankRot = targetRot * Quaternion.Euler(0f, 0f, -Mathf.Clamp(turnAngle, -40f, 40f) * 0.45f);

            transform.rotation = Quaternion.Slerp(transform.rotation, bankRot, Time.deltaTime * turnSpeed);
            transform.position += transform.forward * (currentSpeed * Time.deltaTime);
        }
    }

    void PickNewWaypoint()
    {
        changeWaypointTimer = Random.Range(6.0f, 12.0f);

        float randX = lagoonCenter.x + Random.Range(-lagoonRadius.x, lagoonRadius.x);
        float randZ = lagoonCenter.y + Random.Range(-lagoonRadius.y, lagoonRadius.y);
        float randY = Random.Range(minDepthY, maxDepthY);

        targetWaypoint = new Vector3(randX, randY, randZ);
        ClampTargetWaypoint();
    }

    void ClampTargetWaypoint()
    {
        // Dengiz tubidan (Terrain) kamida 0.35m balandda bo'lishini ta'minlash:
        if (Terrain.activeTerrain != null)
        {
            float groundY = Terrain.activeTerrain.SampleHeight(targetWaypoint) + Terrain.activeTerrain.transform.position.y;
            if (targetWaypoint.y < groundY + 0.35f)
            {
                targetWaypoint.y = groundY + 0.45f;
            }
        }

        // Suv sathidan pastda bo'lishi:
        if (targetWaypoint.y > maxDepthY)
        {
            targetWaypoint.y = maxDepthY;
        }
    }

    void LateUpdate()
    {
        // Baliq har doim suvda bo'lishini qat'iy ta'minlash:
        float clampedY = Mathf.Clamp(transform.position.y, minDepthY, maxDepthY);
        transform.position = new Vector3(transform.position.x, clampedY, transform.position.z);
    }

    /// <summary>
    /// Baliqni ovlash (Qo'l yoki bolta bilan):
    /// </summary>
    public void Catch(FirstPersonPlayerController player)
    {
        if (player == null) return;

        // Suv sachrash effekti va ovoz:
        SurvivalAxe.SpawnWoodChips(transform.position, Vector3.up);

        player.CatchFish(speciesName);

        // Baliqni vaqtincha yashirish va 15 soniyadan so'ng lagunada yangi nuqtada qayta tiriltirish:
        StartCoroutine(RespawnRoutine());
    }

    private System.Collections.IEnumerator RespawnRoutine()
    {
        gameObject.SetActive(false);
        yield return new WaitForSeconds(Random.Range(14f, 22f));

        // Yangi joyda qayta paydo bo'lish:
        PickNewWaypoint();
        transform.position = targetWaypoint;
        gameObject.SetActive(true);
    }

    /// <summary>
    /// Berilgan masofadagi eng yaqin baliqni topish:
    /// </summary>
    public static SwimmingFish FindClosestFish(Vector3 pos, float maxDist)
    {
        SwimmingFish closest = null;
        float minDistSq = maxDist * maxDist;

        for (int i = 0; i < allFish.Count; i++)
        {
            SwimmingFish f = allFish[i];
            if (f == null || !f.gameObject.activeInHierarchy) continue;

            float dSq = (f.transform.position - pos).sqrMagnitude;
            if (dSq < minDistSq)
            {
                minDistSq = dSq;
                closest = f;
            }
        }

        return closest;
    }
}
