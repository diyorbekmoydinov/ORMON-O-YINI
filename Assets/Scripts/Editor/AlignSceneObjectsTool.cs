using UnityEditor;
// Domain trigger update
using UnityEngine;

/// <summary>
/// Sahna obyektlarini yer sirtiga to'g'rilash va yer ostiga tushib ketishni tuzatish vositasi.
/// </summary>
public class AlignSceneObjectsTool : Editor
{
    [MenuItem("Tools/Island Survival/Kemani va Personajni Sohil Qumiga To'g'rilash (Snap Ship & Player)")]
    public static void SnapShipAndPlayerToGround()
    {
        Terrain t = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (t == null)
        {
            EditorUtility.DisplayDialog("Xatolik", "Sahnada Terrain topilmadi!", "OK");
            return;
        }

        float tBaseY = t.transform.position.y;

        // 1. Personajni sohil qumi ustiga to'g'rilash:
        FirstPersonPlayerController player = FindAnyObjectByType<FirstPersonPlayerController>();
        if (player != null)
        {
            Vector3 pPos = new Vector3(785.0f, 0f, 1075.0f);
            pPos.y = t.SampleHeight(pPos) + tBaseY + 0.25f;
            player.transform.position = pPos;
            player.transform.rotation = Quaternion.Euler(0f, 25f, 0f);
            EditorUtility.SetDirty(player.gameObject);
        }

        // 2. Kemani sohil rifiga to'g'rilash:
        GameObject ship = GameObject.Find("Kema");
        if (ship != null)
        {
            Vector3 shipPos = new Vector3(830.0f, -0.45f, 1170.0f);
            ship.transform.position = shipPos;
            ship.transform.rotation = Quaternion.Euler(5.0f, -150.0f, 10.0f);
            EditorUtility.SetDirty(ship);
        }

        // 3. Sahna kamerasi qirqilishini to'g'rilash:
        if (SceneView.lastActiveSceneView != null)
        {
            SceneView.lastActiveSceneView.camera.nearClipPlane = 0.1f;
            SceneView.lastActiveSceneView.Repaint();
        }

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
        EditorUtility.DisplayDialog("Muvaffaqiyatli", "Kema va Personaj sohil qumi ustiga xavfsiz to'g'rilandi!\nUlar endi yer ostiga kirib ketmaydi.", "Tushunarli");
    }

    [MenuItem("Tools/Island Survival/Haqiqiy Tropik Okean va To'lqinlarni Yangilash (Rebuild Realistic Ocean)")]
    public static void RebuildRealisticOceanInScene()
    {
        RealisticOceanWater ocean = FindAnyObjectByType<RealisticOceanWater>();
        if (ocean != null)
        {
            ocean.SetupRealisticOcean();
            EditorUtility.SetDirty(ocean.gameObject);
        }

        Material waterMat = IslandAssetRegistry.Load<Material>("Assets/Materials/OceanWater_URP.mat");
        if (waterMat != null)
        {
            RealisticOceanWater.ConfigureTransparentWaterMaterial(waterMat);
            EditorUtility.SetDirty(waterMat);
        }

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
        Debug.Log("<color=#00FFFF>🌊 [RealisticOceanWater] Yangi AAA tropik okean va to'lqinlar to'liq yangilandi!</color>");
    }
}
