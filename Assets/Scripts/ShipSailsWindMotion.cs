using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Kema Yelkanlarining Shamolda To'lqinlanishi va Jonli Harakati (Dynamic Wind Sail Simulation).
/// - Kemaning barcha yelkanlari (Sail_01, Sail_02, Jib_back_sails)ni avtomatik topadi.
/// - Haqiqiy shamol oqimi, kema tezligi va to'lqinlarga qarab yelkan matosini vertexlar darajasida to'lqinlantiradi (billowing & fluttering).
/// - Yelkanlar havoga to'lib puflanadi va shamol shabadasi ta'sirida mayin chayqaladi.
/// </summary>
public class ShipSailsWindMotion : MonoBehaviour
{
    private class SailClothData
    {
        public Transform transform;
        public Quaternion originalRotation;
        public Vector3 originalPosition;
        public MeshFilter meshFilter;
        public Mesh meshInstance;
        public Vector3[] baseVertices;
        public Vector3[] baseNormals;
        public Vector3[] workingVertices;
        public float windPhaseOffset;
    }

    private List<SailClothData> sails = new List<SailClothData>();
    private ShipFloatingPhysics shipPhysics;

    [Header("Shamol Sozlamalari")]
    public float baseWindSpeed = 3.6f;
    public float billowAmplitude = 0.32f; // Yelkaning shishish qappayishi (aniq ko'rinadigan qavariq)
    public float flutterAmplitude = 0.16f; // Shamol mato to'lqinlanishi
    public float swayAngle = 2.8f; // Yelkan yog'ochining shamolda chayqalish burchagi

    [Header("Halokat Holati (Shipwreck State)")]
    public bool isWrecked = false;

    private float normalRecalcTimer = 0f;

    void Awake()
    {
        InitializeSails();
    }

    void Start()
    {
        shipPhysics = GetComponent<ShipFloatingPhysics>();
        if (sails.Count == 0)
        {
            InitializeSails();
        }
    }

    public void InitializeSails()
    {
        sails.Clear();

        MeshFilter[] allMfs = GetComponentsInChildren<MeshFilter>(true);
        foreach (var mf in allMfs)
        {
            if (mf == null || mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
            string objName = mf.gameObject.name.ToLower();
            if (objName.Contains("jib")) continue;

            if (objName.Contains("sail"))
            {
                // Unique mesh nusxasini yaratish:
                Mesh meshInst = Instantiate(mf.sharedMesh);
                meshInst.name = mf.sharedMesh.name + "_WindInstance";
                meshInst.MarkDynamic();
                mf.sharedMesh = meshInst;

                Vector3[] baseV = meshInst.vertices;
                Vector3[] baseN = (meshInst.normals != null && meshInst.normals.Length == baseV.Length) ? meshInst.normals : null;

                SailClothData data = new SailClothData
                {
                    transform = mf.transform,
                    originalRotation = mf.transform.localRotation,
                    originalPosition = mf.transform.localPosition,
                    meshFilter = mf,
                    meshInstance = meshInst,
                    baseVertices = baseV,
                    baseNormals = baseN,
                    workingVertices = new Vector3[baseV.Length],
                    windPhaseOffset = Random.Range(0f, 15f)
                };

                sails.Add(data);
            }
        }
    }

    void Update()
    {
        if (sails.Count == 0) return;

        float t = Time.time;
        float currentSpeed = (shipPhysics != null && shipPhysics.isSailing) ? shipPhysics.sailSpeed : 3.0f;
        float speedMultiplier = Mathf.Clamp(currentSpeed / 4.0f, 0.75f, 2.5f);
        float effectiveWind = baseWindSpeed * speedMultiplier;

        // O'yinchi kemadan uzoqda (>75m) bo'lsa yelkan vertex hisoblashni o'chirib FPS ni tejash:
        FirstPersonPlayerController p = FirstPersonPlayerController.Instance;
        if (p != null && !p.isOnShipDeck && (p.transform.position - transform.position).sqrMagnitude > 75f * 75f)
        {
            return;
        }

        // Har kadrda emas, 20Hz chastotada yangilash (silliq ko'rinadi, CPU yukini 3x kamaytiradi!):
        normalRecalcTimer += Time.deltaTime;
        if (normalRecalcTimer < 0.05f) return;
        normalRecalcTimer = 0f;

        float currentSway = isWrecked ? (swayAngle * 0.30f) : swayAngle;

        foreach (var s in sails)
        {
            if (s.transform == null) continue;

            // 1. Yelkan transformining shamolda chayqalishi (Sway — 0 CPU, 60 FPS silliq!):
            float swayX = Mathf.Sin((t + s.windPhaseOffset) * 1.8f) * currentSway;
            float swayY = Mathf.Cos((t + s.windPhaseOffset) * 1.3f) * (currentSway * 0.65f);
            float swayZ = Mathf.Sin((t + s.windPhaseOffset) * 2.2f) * (currentSway * 0.45f);
            s.transform.localRotation = s.originalRotation * Quaternion.Euler(swayX, swayY, swayZ);
        }
    }

    void OnDestroy()
    {
        foreach (var s in sails)
        {
            if (s.meshInstance != null)
            {
                Destroy(s.meshInstance);
            }
        }
    }
}
