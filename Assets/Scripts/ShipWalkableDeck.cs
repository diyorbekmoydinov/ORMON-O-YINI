using UnityEngine;
#if UNITY_6000_0_OR_NEWER || UNITY_6
// Unity 6 uses PhysicsMaterial natively
#else
using PhysicsMaterial = UnityEngine.PhysicMaterial;
using PhysicsMaterialCombine = UnityEngine.PhysicMaterialCombine;
#endif

/// <summary>
/// Kema Palubasidagi Asl 3D Modellarga asoslangan Toza Fizik To'qnashuv Tizimi.
/// - Ortiqcha soxta narsalar (traplar, platformalar, qutilar, soxta xonalar) butunlay olib tashlandi.
/// - Faqat kemaning asl 3D modellari: Floor, Staircase, Wheel_Area, Small_Steps, Rail, Ship_Body va Doors ga aniq MeshCollider beriladi.
/// - O'yinchi haqiqiy yog'och taxtalar ustida, to'siqlar himoyasida toza va erkin yuradi.
/// </summary>
public class ShipWalkableDeck : MonoBehaviour
{
    private static PhysicsMaterial smoothDeckMat;

    void Awake()
    {
        EnsureDeckColliders();
    }

    void Start()
    {
        EnsureDeckColliders();
    }

    [ContextMenu("Rebuild All Ship Colliders")]
    public void EnsureDeckColliders()
    {
        // 0. Silliq, ammo mustahkam va sirpantirmaydigan Fizik Material:
        if (smoothDeckMat == null)
        {
            smoothDeckMat = new PhysicsMaterial("SolidShipDeckMaterial")
            {
                dynamicFriction = 0.85f,
                staticFriction = 0.95f,
                bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Maximum,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
        }

        // 1. Ortiqcha soxta vizual narsalarni tozalash (ko'rinishni buzmasligi uchun):
        string[] extraObjectsToDestroy = new string[]
        {
            "Cannon_Barrier_Left",
            "Cannon_Barrier_Right",
            "Ship_Deck_Hatch",
            "Cabin_Ladder_Exit",
            "Sohil_Kema_Trapi",
            "Sohil_Kema_Trapi_Port",
            "Sohil_Kema_Trapi_Starboard",
            "Captain_Cabin_Interior",
            "Mast_Front_Col",
            "Mast_Main_Col",
            "Landing_Platform",
            "Main_Ramp",
            "Ground_Transition_Ramp",
            "Deck_Solid_Quarterdeck",
            "Deck_Solid_Main",
            "Deck_Solid_Forecastle",
            "Ladder_Smooth_Ramp_Port",
            "Ladder_Smooth_Ramp_Starboard",
            "Beach_Boarding_Access",
            "Doors"
        };

        foreach (var colName in extraObjectsToDestroy)
        {
            Transform t = transform.Find(colName);
            if (t != null)
            {
                if (Application.isPlaying) Destroy(t.gameObject);
                else DestroyImmediate(t.gameObject);
            }
        }

        // Rekursiv barcha ortiqcha qo'shimchalarni ildizi bilan yo'qotish:
        Transform[] allChildren = GetComponentsInChildren<Transform>(true);
        foreach (Transform ch in allChildren)
        {
            if (ch == null || ch == transform) continue;
            string name = ch.name;
            if (name.StartsWith("Sohil_Kema_Trapi") ||
                name.StartsWith("Captain_Cabin") ||
                name.StartsWith("Landing_Platform") || name.StartsWith("Main_Ramp") ||
                name.StartsWith("Ground_Transition"))
            {
                if (Application.isPlaying) Destroy(ch.gameObject);
                else DestroyImmediate(ch.gameObject);
            }
        }

        // 2. Mayda to'siq detallardan (to'plar, o'qlar) xavfli mesh kollayderlarni yo'qotish:
        MeshCollider[] allMeshCols = GetComponentsInChildren<MeshCollider>(true);
        foreach (var mc in allMeshCols)
        {
            if (mc == null) continue;
            string lowName = mc.gameObject.name.ToLower();

            // Faqat pol, lyuklar (Hatch1-4), zinapoya, shturval maydoni, bort, korpus, eshik va narvonlar qoladi:
            if (!lowName.Equals("floor") && !lowName.Equals("staircase") && !lowName.Equals("wheel_area") 
                && !lowName.Equals("rail") && !lowName.Equals("ship_body") && !lowName.Equals("small_steps")
                && !lowName.Equals("doors") && !lowName.Equals("ladders")
                && !lowName.StartsWith("hatch"))
            {
                if (Application.isPlaying) Destroy(mc);
                else DestroyImmediate(mc);
            }
        }

        // 2.1. Ekranda ko'ndalang osilib turgan buzilgan arqonlar ("Ropes") ni to'liq o'chirish:
        Transform ropes = transform.Find("Ropes");
        if (ropes != null) ropes.gameObject.SetActive(false);
        foreach (Transform ch in GetComponentsInChildren<Transform>(true))
        {
            if (ch != null && ch.name.Equals("Ropes", System.StringComparison.OrdinalIgnoreCase))
            {
                ch.gameObject.SetActive(false);
            }
        }

        // 2.2. Asl 3D eshik ("Doors") butunlay olib tashlandi:
        Transform doorsTr = transform.Find("Doors");
        if (doorsTr == null)
        {
            foreach (Transform ch in GetComponentsInChildren<Transform>(true))
            {
                if (ch != null && ch.name.Equals("Doors", System.StringComparison.OrdinalIgnoreCase))
                {
                    doorsTr = ch;
                    break;
                }
            }
        }
        if (doorsTr != null)
        {
            doorsTr.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(doorsTr.gameObject);
            else DestroyImmediate(doorsTr.gameObject);
        }

        // 3. KEMANING ASL 3D MODELLARIGA ANIQ MESH KOLLAYDERLAR (Yo'lni to'smaydigan silliq pol va zinapoyalar):
        EnsureMeshColliderChild("Floor", smoothDeckMat);
        EnsureMeshColliderChild("Hatch1", smoothDeckMat);
        EnsureMeshColliderChild("Hatch2", smoothDeckMat);
        EnsureMeshColliderChild("Hatch3", smoothDeckMat);
        EnsureMeshColliderChild("Hatch4", smoothDeckMat);
        EnsureMeshColliderChild("Wheel_Area", smoothDeckMat);
        EnsureMeshColliderChild("Staircase", smoothDeckMat);
        EnsureMeshColliderChild("Small_Steps", smoothDeckMat);
        EnsureMeshColliderChild("Ship_Body", smoothDeckMat);
        EnsureMeshColliderChild("Rail", smoothDeckMat);
        EnsureMeshColliderChild("Ladders", smoothDeckMat);

        // 4. KEMADAN SUVGA TUSHIB KETMASLIK VA POL TAGIDAN CHIQIB KETMASLIK UCHUN KO'RINMAS MUSTAHKAM BOX TO'SIQLAR:
        // B) Ko'rinmas to'siq devorlari (Kemaning haqiqiy tashqi bortlari X: +-8.8m va orqa zabor):
        EnsureBoxCollider("Bulwark_Stern", new Vector3(0f, 9.5f, -30.0f), new Vector3(18.0f, 6.0f, 0.6f), smoothDeckMat);
        EnsureBoxCollider("Bulwark_Left", new Vector3(-8.8f, 6.5f, 0f), new Vector3(0.6f, 9.0f, 60.0f), smoothDeckMat);
        // O'ng bort: Sohildan kemaga chiqish yo'lagi (Z=0.5 dan 3.5 gacha ochiq darvoza) qoldiriladi:
        EnsureBoxCollider("Bulwark_Right_Back", new Vector3(8.8f, 6.5f, -14.0f), new Vector3(0.6f, 9.0f, 30.0f), smoothDeckMat);
        EnsureBoxCollider("Bulwark_Right_Front", new Vector3(8.8f, 6.5f, 17.0f), new Vector3(0.6f, 9.0f, 26.0f), smoothDeckMat);
        // Eski noto'g'ri tor to'siqlarni tozalash:
        Transform oldBRight = transform.Find("Bulwark_Right");
        if (oldBRight != null) { if (Application.isPlaying) Destroy(oldBRight.gameObject); else DestroyImmediate(oldBRight.gameObject); }

        EnsureBoxCollider("Bulwark_Bow", new Vector3(0f, 8.5f, 32.0f), new Vector3(10.0f, 8.0f, 0.6f), smoothDeckMat);

        // Kabina oldi butun balandlikdagi mustahkam to'siq devori (X: -4.1 dan +4.1 gacha):
        // Balandligi Y = 3.2m dan 9.5m gacha to'liq yopiq, o'yinchi hech qachon o'rtadagi devor ustiga chiqa olmaydi!
        EnsureBoxCollider("Cabin_Front_Barrier", new Vector3(0f, 6.2f, -18.6f), new Vector3(8.2f, 6.5f, 0.6f), smoothDeckMat);
        EnsureBoxCollider("Balcony_Front_Barrier", new Vector3(0f, 8.2f, -19.8f), new Vector3(8.2f, 2.2f, 0.5f), smoothDeckMat);
        EnsureBoxCollider("Staircase_Left_Inner_Barrier", new Vector3(-4.1f, 6.2f, -17.0f), new Vector3(0.3f, 6.5f, 6.2f), smoothDeckMat);
        EnsureBoxCollider("Staircase_Right_Inner_Barrier", new Vector3(4.1f, 6.2f, -17.0f), new Vector3(0.3f, 6.5f, 6.2f), smoothDeckMat);

        // ZINAPOYALAR UCHUN SILLIQ VA TEKIS HARAKATLANISH RAMPLARI (Smooth Stair Ramps):
        // Chap zinapoya rampasi (X = -5.85m, Z: -14.1m dan -20.0m gacha, Y: 3.45m dan 7.11m gacha):
        EnsureBoxColliderWithRot("Staircase_Smooth_Ramp_Left", new Vector3(-5.85f, 5.28f, -17.05f), new Vector3(3.2f, 0.20f, 6.8f), Quaternion.Euler(-31.5f, 0f, 0f), smoothDeckMat);
        // O'ng zinapoya rampasi (X = +5.85m, Z: -14.1m dan -20.0m gacha, Y: 3.45m dan 7.11m gacha):
        EnsureBoxColliderWithRot("Staircase_Smooth_Ramp_Right", new Vector3(5.85f, 5.28f, -17.05f), new Vector3(3.2f, 0.20f, 6.8f), Quaternion.Euler(-31.5f, 0f, 0f), smoothDeckMat);

        // C) Kema ichki tubi xavfsizlik to'ri (suv sathidan baland, paluba ostiga tushib ketishni oldini oladi):
        EnsureBoxCollider("Ship_Bottom_Safety_Net", new Vector3(0f, 2.2f, 0f), new Vector3(17.5f, 0.5f, 52.0f), smoothDeckMat);
    }

    private BoxCollider EnsureBoxColliderWithRot(string name, Vector3 localCenter, Vector3 localSize, Quaternion localRot, PhysicsMaterial mat)
    {
        Transform t = transform.Find(name);
        GameObject go;
        if (t == null)
        {
            go = new GameObject(name);
            go.transform.SetParent(transform, false);
        }
        else
        {
            go = t.gameObject;
        }

        go.transform.localPosition = localCenter;
        go.transform.localRotation = localRot;
        go.layer = gameObject.layer;

        BoxCollider bc = go.GetComponent<BoxCollider>();
        if (bc == null) bc = go.AddComponent<BoxCollider>();
        bc.center = Vector3.zero;
        bc.size = localSize;
        bc.material = mat;
        bc.enabled = true;

        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        if (mr != null) { if (Application.isPlaying) Destroy(mr); else DestroyImmediate(mr); }
        MeshFilter mf = go.GetComponent<MeshFilter>();
        if (mf != null) { if (Application.isPlaying) Destroy(mf); else DestroyImmediate(mf); }

        return bc;
    }

    private BoxCollider EnsureBoxCollider(string name, Vector3 localCenter, Vector3 localSize, PhysicsMaterial mat)
    {
        Transform t = transform.Find(name);
        GameObject go;
        if (t == null)
        {
            go = new GameObject(name);
            go.transform.SetParent(transform, false);
        }
        else
        {
            go = t.gameObject;
        }

        go.layer = gameObject.layer;
        BoxCollider bc = go.GetComponent<BoxCollider>();
        if (bc == null) bc = go.AddComponent<BoxCollider>();
        bc.center = localCenter;
        bc.size = localSize;
        bc.material = mat;
        bc.enabled = true;

        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        if (mr != null) { if (Application.isPlaying) Destroy(mr); else DestroyImmediate(mr); }
        MeshFilter mf = go.GetComponent<MeshFilter>();
        if (mf != null) { if (Application.isPlaying) Destroy(mf); else DestroyImmediate(mf); }

        return bc;
    }

    private void EnsureMeshColliderChild(string childName, PhysicsMaterial mat)
    {
        Transform t = transform.Find(childName);
        if (t == null) return;

        MeshFilter mf = t.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return;

        MeshCollider mc = t.GetComponent<MeshCollider>();
        if (mc == null) mc = t.gameObject.AddComponent<MeshCollider>();
        mc.sharedMesh = mf.sharedMesh;
        mc.material = mat;
        mc.convex = false;
        mc.enabled = true;
    }

    public void SetGangwayActive(bool active)
    {
        // Traplar butunlay bekor qilingan, barcha mavjudlarini tozalash:
        Transform t1 = transform.Find("Sohil_Kema_Trapi_Port");
        if (t1 != null) { if (Application.isPlaying) Destroy(t1.gameObject); else DestroyImmediate(t1.gameObject); }
        Transform t2 = transform.Find("Sohil_Kema_Trapi_Starboard");
        if (t2 != null) { if (Application.isPlaying) Destroy(t2.gameObject); else DestroyImmediate(t2.gameObject); }
        Transform tOld = transform.Find("Sohil_Kema_Trapi");
        if (tOld != null) { if (Application.isPlaying) Destroy(tOld.gameObject); else DestroyImmediate(tOld.gameObject); }
    }
}
