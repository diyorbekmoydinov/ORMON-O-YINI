using System.Collections;
using UnityEngine;

/// <summary>
/// Omon Qolish Boltasi (Survival Axe).
/// - Daraxtlarni chopish va o'zini himoya qilish uchun yagona haqiqiy 3D asbob.
/// - Har bir zarbada daraxtga 1 zarar yetkazadi (daraxt yiqilishi uchun 6 ta to'liq zarba kerak).
/// - Zarbada yog'och parchalari va qirindilar uchib chiqadi.
/// - Ortiqcha dublikat va soxta boltalarsiz, 100% toza bitta qurol.
/// </summary>
public class SurvivalAxe : MonoBehaviour
{
    [Header("Bolta Xususiyatlari")]
    public string axeName = "Omon Qolish Boltasi";
    public int chopDamage = 1; // 6 ta zarbada daraxt qulaydi
    public int monsterDamage = 35; // Maxluqqa nisbatan jangovar zarar
    public float swingSpeed = 0.32f; // Tezkor va vaznli zarba tezligi

    private static Material s_WoodChipMaterial;
    private static Mesh s_WoodChipMesh;

    // Object Pool: 24 talik aylana yog'och qirindilari (~6 zarba x 4 dona):
    private const int CHIP_POOL_SIZE = 24;
    private static readonly WoodChipMover[] s_chipPool = new WoodChipMover[CHIP_POOL_SIZE];
    private static int s_chipCursor = 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetChipPool()
    {
        System.Array.Clear(s_chipPool, 0, s_chipPool.Length);
        s_chipCursor = 0;
        s_WoodChipMaterial = null;
        s_WoodChipMesh = null;
    }

    private static Transform FindChildRecursive(Transform parent, string targetName)
    {
        if (parent == null) return null;
        Transform direct = parent.Find(targetName);
        if (direct != null) return direct;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform res = FindChildRecursive(parent.GetChild(i), targetName);
            if (res != null) return res;
        }
        return null;
    }

    private static Bounds ComputeLocalBounds(Transform spaceRoot, Transform searchRoot)
    {
        Bounds b = new Bounds(Vector3.zero, Vector3.zero);
        bool has = false;
        Matrix4x4 inv = spaceRoot.worldToLocalMatrix;

        foreach (var mf in searchRoot.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 m = inv * mf.transform.localToWorldMatrix;
            Vector3 c = mb.center;
            Vector3 e = mb.extents;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 pt = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                        if (!has)
                        {
                            b = new Bounds(pt, Vector3.zero);
                            has = true;
                        }
                        else
                        {
                            b.Encapsulate(pt);
                        }
                    }
                }
            }
        }
        return b;
    }

    /// <summary>
    /// Omon Qolish Boltasining to'liq mustaqil, bitta yagona 3D modelini yaratish
    /// (Haqiqiy Michal Sekela Axes_low 3D modeli, kundasiz, to'g'ri yo'nalish va URP materiali bilan):
    /// </summary>
    public static GameObject CreateSurvivalAxeObject()
    {
        GameObject axeRoot = new GameObject("Omon_Qolish_Boltasi");
        axeRoot.transform.localScale = Vector3.one;

        SurvivalAxe axeComp = axeRoot.AddComponent<SurvivalAxe>();
        axeComp.axeName = "Omon Qolish Boltasi";
        axeComp.chopDamage = 1;
        axeComp.monsterDamage = 35;
        axeComp.swingSpeed = 0.32f;

        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");

        // Vizual konteyner (tutqich markazi aniq Vector3.zero da):
        GameObject visual = new GameObject("Axe_Visual");
        visual.transform.SetParent(axeRoot.transform, false);
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.identity;
        visual.transform.localScale = Vector3.one;

        bool builtRealAxe = false;
        GameObject axePrefab = IslandAssetRegistry.Load<GameObject>("Assets/Michal Sekela/Axes prop/Prefabs/axes.prefab")
                            ?? IslandAssetRegistry.Load<GameObject>("Assets/Michal Sekela/Axes prop/Models/axes.FBX");
        if (axePrefab != null)
        {
            GameObject pivot = new GameObject("Axe_FBX_Pivot");
            pivot.transform.SetParent(visual.transform, false);
            pivot.transform.localPosition = Vector3.zero;
            pivot.transform.localRotation = Quaternion.identity;
            pivot.transform.localScale = Vector3.one;

            GameObject inst = Object.Instantiate(axePrefab, pivot.transform);
            inst.name = "MichalSekela_Axe_Model";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

            foreach (var col in inst.GetComponentsInChildren<Collider>(true)) Object.Destroy(col);
            foreach (var cam in inst.GetComponentsInChildren<Camera>(true)) Object.Destroy(cam.gameObject);
            foreach (var lgt in inst.GetComponentsInChildren<Light>(true)) Object.Destroy(lgt.gameObject);

            Transform axesLowTr = FindChildRecursive(inst.transform, "Axes_low") ?? FindChildRecursive(inst.transform, "Axes");
            if (axesLowTr != null)
            {
                // Wood_low to'nkasini va boshqa ortiqcha meshlarni butunlay olib tashlash (faqat yagona bolta qoladi):
                foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null) continue;
                    if (r.transform != axesLowTr && !r.transform.IsChildOf(axesLowTr) && !axesLowTr.IsChildOf(r.transform))
                    {
                        r.gameObject.SetActive(false);
                        Object.Destroy(r.gameObject);
                    }
                }

                // Haqiqiy URP material va teksturalar (yog'och dasta + zarb qilingan po'lat tig'):
                Texture2D axeColor = IslandAssetRegistry.Load<Texture2D>("Assets/Michal Sekela/Axes prop/Textures/axes_Color.png");
                Texture2D axeBump = IslandAssetRegistry.Load<Texture2D>("Assets/Michal Sekela/Axes prop/Textures/axes_bump.png");
                Material axeMat = new Material(s);
                axeMat.name = "MichalSekela_Axe_URP_Mat";
                axeMat.color = Color.white;
                if (axeMat.HasProperty("_BaseColor")) axeMat.SetColor("_BaseColor", Color.white);
                if (axeColor != null)
                {
                    axeMat.mainTexture = axeColor;
                    if (axeMat.HasProperty("_BaseMap")) axeMat.SetTexture("_BaseMap", axeColor);
                }
                if (axeBump != null)
                {
                    if (axeMat.HasProperty("_BumpMap")) axeMat.SetTexture("_BumpMap", axeBump);
                    if (axeMat.HasProperty("_BumpScale")) axeMat.SetFloat("_BumpScale", 0.65f);
                    axeMat.EnableKeyword("_NORMALMAP");
                }
                if (axeMat.HasProperty("_Metallic")) axeMat.SetFloat("_Metallic", 0.25f);
                if (axeMat.HasProperty("_Smoothness")) axeMat.SetFloat("_Smoothness", 0.45f);

                foreach (var r in axesLowTr.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null) continue;
                    Material[] mats = r.sharedMaterials;
                    if (mats == null || mats.Length == 0)
                    {
                        r.sharedMaterial = axeMat;
                    }
                    else
                    {
                        for (int m = 0; m < mats.Length; m++) mats[m] = axeMat;
                        r.sharedMaterials = mats;
                    }
                }

                // Dastani tik +Y o'qiga, o'tkir po'lat tig'ini oldinga +Z o'qiga tekislash va o'lchamni 0.78m ga keltirish:
                inst.transform.localRotation = Quaternion.Euler(-98.8f, 0f, 0f);
                Bounds rotB = ComputeLocalBounds(pivot.transform, axesLowTr);
                float scaleFactor = 0.78f / Mathf.Max(0.01f, rotB.size.y);
                pivot.transform.localScale = Vector3.one * scaleFactor;
                pivot.transform.localPosition = new Vector3(
                    -rotB.center.x * scaleFactor,
                    0.34f - rotB.max.y * scaleFactor,
                    -0.02f - rotB.min.z * scaleFactor
                );

                builtRealAxe = true;
            }
            else
            {
                Object.Destroy(pivot);
            }
        }

        if (!builtRealAxe)
        {
            visual.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            Texture2D barkTex = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1.png");
            Texture2D barkNorm = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1_Normal.png");

            // 1. Yog'och dasta materiali:
            Material woodMat = new Material(s);
            woodMat.name = "Axe_Wood_Mat";
            woodMat.color = new Color(0.64f, 0.45f, 0.28f);
            if (barkTex != null)
            {
                woodMat.mainTexture = barkTex;
                if (woodMat.HasProperty("_BaseMap")) woodMat.SetTexture("_BaseMap", barkTex);
            }
            if (barkNorm != null)
            {
                woodMat.SetTexture("_BumpMap", barkNorm);
                woodMat.EnableKeyword("_NORMALMAP");
            }
            woodMat.SetFloat("_Smoothness", 0.32f);

            // 2. Charm tutqich materiali (Leather Grip):
            Material leatherMat = new Material(s);
            leatherMat.name = "Axe_Leather_Mat";
            leatherMat.color = new Color(0.24f, 0.16f, 0.09f);
            leatherMat.SetFloat("_Smoothness", 0.28f);

            // 3. To'q po'lat kallak materiali (Forged Steel):
            Material forgedSteelMat = new Material(s);
            forgedSteelMat.name = "Axe_ForgedSteel_Mat";
            forgedSteelMat.color = new Color(0.22f, 0.23f, 0.26f);
            forgedSteelMat.SetFloat("_Metallic", 0.88f);
            forgedSteelMat.SetFloat("_Smoothness", 0.45f);

            // 4. O'tkir yaltiroq tig' materiali (Polished Chrome Blade):
            Material chromeBladeMat = new Material(s);
            chromeBladeMat.name = "Axe_ChromeBlade_Mat";
            chromeBladeMat.color = new Color(0.92f, 0.94f, 0.97f);
            chromeBladeMat.SetFloat("_Metallic", 0.98f);
            chromeBladeMat.SetFloat("_Smoothness", 0.95f);

            // Dasta qismlari:
            GameObject neck = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            neck.name = "Neck";
            neck.transform.SetParent(visual.transform, false);
            neck.transform.localPosition = new Vector3(0, 0.14f, 0);
            neck.transform.localScale = new Vector3(0.034f, 0.14f, 0.044f);
            neck.GetComponent<Renderer>().sharedMaterial = woodMat;
            Object.Destroy(neck.GetComponent<Collider>());

            GameObject grip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            grip.name = "Grip";
            grip.transform.SetParent(visual.transform, false);
            grip.transform.localPosition = new Vector3(0, -0.06f, 0);
            grip.transform.localScale = new Vector3(0.040f, 0.14f, 0.050f);
            grip.GetComponent<Renderer>().sharedMaterial = leatherMat;
            Object.Destroy(grip.GetComponent<Collider>());

            GameObject lowerShaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            lowerShaft.name = "LowerShaft";
            lowerShaft.transform.SetParent(visual.transform, false);
            lowerShaft.transform.localPosition = new Vector3(0, -0.19f, 0.008f);
            lowerShaft.transform.localScale = new Vector3(0.036f, 0.10f, 0.046f);
            lowerShaft.GetComponent<Renderer>().sharedMaterial = woodMat;
            Object.Destroy(lowerShaft.GetComponent<Collider>());

            GameObject pommel = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            pommel.name = "Pommel";
            pommel.transform.SetParent(visual.transform, false);
            pommel.transform.localPosition = new Vector3(0, -0.28f, -0.012f);
            pommel.transform.localScale = new Vector3(0.046f, 0.045f, 0.064f);
            pommel.GetComponent<Renderer>().sharedMaterial = woodMat;
            Object.Destroy(pommel.GetComponent<Collider>());

            GameObject topTenon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            topTenon.name = "TopTenon";
            topTenon.transform.SetParent(visual.transform, false);
            topTenon.transform.localPosition = new Vector3(0, 0.33f, 0);
            topTenon.transform.localScale = new Vector3(0.026f, 0.035f, 0.036f);
            topTenon.GetComponent<Renderer>().sharedMaterial = woodMat;
            Object.Destroy(topTenon.GetComponent<Collider>());

            GameObject wedge = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wedge.name = "Wedge";
            wedge.transform.SetParent(visual.transform, false);
            wedge.transform.localPosition = new Vector3(0, 0.35f, 0);
            wedge.transform.localScale = new Vector3(0.008f, 0.012f, 0.025f);
            wedge.GetComponent<Renderer>().sharedMaterial = forgedSteelMat;
            Object.Destroy(wedge.GetComponent<Collider>());

            GameObject eyeSocket = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            eyeSocket.name = "EyeSocket";
            eyeSocket.transform.SetParent(visual.transform, false);
            eyeSocket.transform.localPosition = new Vector3(0, 0.28f, 0);
            eyeSocket.transform.localScale = new Vector3(0.046f, 0.085f, 0.065f);
            eyeSocket.GetComponent<Renderer>().sharedMaterial = forgedSteelMat;
            Object.Destroy(eyeSocket.GetComponent<Collider>());

            GameObject poll = GameObject.CreatePrimitive(PrimitiveType.Cube);
            poll.name = "Poll";
            poll.transform.SetParent(visual.transform, false);
            poll.transform.localPosition = new Vector3(0, 0.28f, -0.055f);
            poll.transform.localScale = new Vector3(0.040f, 0.065f, 0.050f);
            poll.GetComponent<Renderer>().sharedMaterial = forgedSteelMat;
            Object.Destroy(poll.GetComponent<Collider>());

            GameObject cheek = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cheek.name = "Cheek";
            cheek.transform.SetParent(visual.transform, false);
            cheek.transform.localPosition = new Vector3(0, 0.28f, 0.048f);
            cheek.transform.localScale = new Vector3(0.030f, 0.10f, 0.075f);
            cheek.GetComponent<Renderer>().sharedMaterial = forgedSteelMat;
            Object.Destroy(cheek.GetComponent<Collider>());

            GameObject beard = GameObject.CreatePrimitive(PrimitiveType.Cube);
            beard.name = "Beard";
            beard.transform.SetParent(visual.transform, false);
            beard.transform.localPosition = new Vector3(0, 0.235f, 0.075f);
            beard.transform.localScale = new Vector3(0.022f, 0.065f, 0.060f);
            beard.transform.localRotation = Quaternion.Euler(-18f, 0f, 0f);
            beard.GetComponent<Renderer>().sharedMaterial = forgedSteelMat;
            Object.Destroy(beard.GetComponent<Collider>());

            GameObject blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
            blade.name = "Blade";
            blade.transform.SetParent(visual.transform, false);
            blade.transform.localPosition = new Vector3(0, 0.275f, 0.115f);
            blade.transform.localScale = new Vector3(0.005f, 0.155f, 0.065f);
            blade.GetComponent<Renderer>().sharedMaterial = chromeBladeMat;
            Object.Destroy(blade.GetComponent<Collider>());

            GameObject toe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            toe.name = "Toe";
            toe.transform.SetParent(visual.transform, false);
            toe.transform.localPosition = new Vector3(0, 0.34f, 0.095f);
            toe.transform.localScale = new Vector3(0.007f, 0.035f, 0.045f);
            toe.transform.localRotation = Quaternion.Euler(22f, 0f, 0f);
            toe.GetComponent<Renderer>().sharedMaterial = chromeBladeMat;
            Object.Destroy(toe.GetComponent<Collider>());

            GameObject collar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            collar.name = "Collar";
            collar.transform.SetParent(visual.transform, false);
            collar.transform.localPosition = new Vector3(0, 0.23f, 0);
            collar.transform.localScale = new Vector3(0.044f, 0.016f, 0.056f);
            collar.GetComponent<Renderer>().sharedMaterial = forgedSteelMat;
            Object.Destroy(collar.GetComponent<Collider>());
        }

        // BoxCollider va Rigidbody:
        BoxCollider bc = axeRoot.AddComponent<BoxCollider>();
        bc.size = new Vector3(0.14f, 0.82f, 0.32f);
        bc.center = new Vector3(0f, -0.04f, 0.06f);

        Rigidbody rb = axeRoot.AddComponent<Rigidbody>();
        rb.mass = 2.4f;
        rb.isKinematic = true;
        rb.useGravity = false;

        return axeRoot;
    }

    private static void EnsureWoodChipAssets()
    {
        if (s_WoodChipMaterial == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");
            s_WoodChipMaterial = new Material(s);
            s_WoodChipMaterial.name = "WoodChip_SharedMat";
            s_WoodChipMaterial.color = new Color(0.75f, 0.52f, 0.28f);
            s_WoodChipMaterial.enableInstancing = true;
        }

        if (s_WoodChipMesh == null)
        {
            GameObject tempCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            s_WoodChipMesh = tempCube.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tempCube);
        }
    }

    /// <summary>
    /// Daraxtga bolta urilganda yog'och qirindilari (wood chips) sachrashi:
    /// </summary>
    public static void SpawnWoodChips(Vector3 hitPoint, Vector3 hitNormal)
    {
        EnsureWoodChipAssets();

        int chipCount = Random.Range(3, 5);
        for (int i = 0; i < chipCount; i++)
        {
            int slot = s_chipCursor;
            s_chipCursor = (s_chipCursor + 1) % CHIP_POOL_SIZE;
            WoodChipMover mover = s_chipPool[slot];
            if (mover == null)
            {
                mover = CreatePooledChip();
                s_chipPool[slot] = mover;
            }

            float sz = Random.Range(0.04f, 0.07f);
            Transform tr = mover.transform;
            tr.SetPositionAndRotation(hitPoint + hitNormal * 0.04f + Random.insideUnitSphere * 0.08f, Random.rotation);
            tr.localScale = new Vector3(sz, sz, sz);

            Vector3 forceDir = (hitNormal + Random.insideUnitSphere * 0.75f).normalized;
            mover.Launch(forceDir * Random.Range(2.2f, 4.0f) + Vector3.up * 1.5f, Random.onUnitSphere, Random.Range(280f, 540f));
        }
    }

    private static WoodChipMover CreatePooledChip()
    {
        GameObject chip = new GameObject("Yog'och_Qirindisi");
        MeshFilter mf = chip.AddComponent<MeshFilter>();
        mf.sharedMesh = s_WoodChipMesh;
        MeshRenderer mr = chip.AddComponent<MeshRenderer>();
        mr.sharedMaterial = s_WoodChipMaterial;
        WoodChipMover mover = chip.AddComponent<WoodChipMover>();
        chip.SetActive(false);
        return mover;
    }
}

public class WoodChipMover : MonoBehaviour
{
    private const float CHIP_LIFETIME = 0.55f;

    public Vector3 velocity;
    public Vector3 rotAxis;
    public float rotSpeed;
    private float life = CHIP_LIFETIME;

    public void Launch(Vector3 vel, Vector3 axis, float rotationSpeed)
    {
        velocity = vel;
        rotAxis = axis;
        rotSpeed = rotationSpeed;
        life = CHIP_LIFETIME;
        enabled = true;
        gameObject.SetActive(true);
    }

    void Update()
    {
        velocity.y -= 9.8f * Time.deltaTime;
        transform.position += velocity * Time.deltaTime;
        transform.Rotate(rotAxis, rotSpeed * Time.deltaTime, Space.World);

        life -= Time.deltaTime;
        if (life <= 0f)
        {
            gameObject.SetActive(false);
        }
    }
}
