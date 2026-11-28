using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Sahnada tasodifan Ctrl+D bosilib qolgan "(1)" va "(2)" nusxa obyektlarni
/// (ikkinchi kema, ikkinchi o'yinchi, ikkinchi terren va h.k.) Edit rejimida avtomatik tozalaydi.
/// </summary>
[InitializeOnLoad]
public static class CleanupDuplicateSceneObjects
{
    static CleanupDuplicateSceneObjects()
    {
        EditorApplication.delayCall += CleanActiveSceneIfSafe;
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            EditorApplication.delayCall += CleanActiveSceneIfSafe;
        }
    }

    private static void CleanActiveSceneIfSafe()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        RemoveDuplicatesFromActiveScene(false);
    }

    [MenuItem("Tools/Island/Remove Duplicate (1) Scene Objects")]
    public static void MenuRemoveDuplicates()
    {
        RemoveDuplicatesFromActiveScene(true);
    }

    private static void RemoveDuplicatesFromActiveScene(bool logWhenClean)
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded) return;

        GameObject[] roots = scene.GetRootGameObjects();
        HashSet<string> rootNames = new HashSet<string>(roots.Length);
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] != null) rootNames.Add(roots[i].name);
        }

        bool hasCoreDuplicate = rootNames.Contains("Orol_Yelkanli_Kemasi (1)")
                             || rootNames.Contains("FirstPerson_Player (1)")
                             || rootNames.Contains("Orol_Terrain (1)")
                             || rootNames.Contains("Kema_Halokati_Tizimi (1)");
        if (!hasCoreDuplicate)
        {
            if (logWhenClean)
            {
                Debug.Log("[CleanupDuplicateSceneObjects] Sahnada ortiqcha (1) nusxa obyektlar topilmadi.");
            }
            return;
        }

        int removed = 0;
        for (int i = 0; i < roots.Length; i++)
        {
            GameObject go = roots[i];
            if (go == null) continue;

            string baseName = null;
            if (go.name.EndsWith(" (1)")) baseName = go.name.Substring(0, go.name.Length - 4);
            else if (go.name.EndsWith(" (2)")) baseName = go.name.Substring(0, go.name.Length - 4);

            if (!string.IsNullOrEmpty(baseName) && rootNames.Contains(baseName))
            {
                Object.DestroyImmediate(go);
                removed++;
            }
        }

        if (removed > 0)
        {
            Debug.Log($"[CleanupDuplicateSceneObjects] Editor sahnasidan {removed} ta tasodifiy '(1)' nusxa obyekt tozalandi.");
        }
    }
}
