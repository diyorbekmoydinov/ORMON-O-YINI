using System.IO;
using UnityEditor;
using UnityEngine;

public static class RestoreIslandTerrainLayers
{
    [MenuItem("Tools/Island/Restore Terrain Textures")]
    public static void RestoreAllTerrainLayers()
    {
        const string layerDir = "Assets/Free Island Collection/Environment/Terrain/Layers";
        if (!AssetDatabase.IsValidFolder(layerDir))
        {
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "Free Island Collection/Environment/Terrain/Layers"));
            AssetDatabase.Refresh();
        }

        const string texRoot = "Assets/Free Island Collection/Environment/Terrain/Textures";
        const string fvTexRoot = "Assets/ForestVision/Materials/Grounds/Textures";

        TerrainLayer[] catalog = new TerrainLayer[]
        {
            GetOrCreateLayer(layerDir + "/Layer_0_Sand.terrainlayer",       texRoot + "/Sand/Sand_Diffuse.tif",                         texRoot + "/Sand/Sand_Normal.png",                         5f),
            GetOrCreateLayer(layerDir + "/Layer_1_Grass1.terrainlayer",     fvTexRoot + "/gnd_Grassland_Ground_Base_Color.png",         fvTexRoot + "/gnd_Grassland_Ground_Normal.png",            5.5f),
            GetOrCreateLayer(layerDir + "/Layer_2_Grass2.terrainlayer",     fvTexRoot + "/gnd_GrassyFloor_Albedo.png",                  fvTexRoot + "/gnd_GrassyFloor_Normal.png",                 6f),
            GetOrCreateLayer(layerDir + "/Layer_3_Dirt1.terrainlayer",      fvTexRoot + "/gnd_ForestGround_base.png",                   fvTexRoot + "/gnd_ForestGround_normal.png",                5f),
            GetOrCreateLayer(layerDir + "/Layer_4_Cliff1.terrainlayer",     fvTexRoot + "/gnd_LichenRock_Base_Color.png",               fvTexRoot + "/gnd_LichenRock_Normal.png",                  12f),
            GetOrCreateLayer(layerDir + "/Layer_5_MossyRock.terrainlayer",  fvTexRoot + "/gnd_MossyRock_Base_Color.png",                fvTexRoot + "/gnd_MossyRock_Normal.png",                   10f),
            GetOrCreateLayer(layerDir + "/Layer_6_Dirt2.terrainlayer",      fvTexRoot + "/gnd_CoveredWithLeaves_Base_Color.png",        fvTexRoot + "/gnd_CoveredWithLeaves_Normal.png",           5f),
            GetOrCreateLayer(layerDir + "/Layer_7_Cliff2.terrainlayer",     fvTexRoot + "/gnd_MuddyRock_Base_Color.png",                fvTexRoot + "/gnd_MuddyRock_Normal.png",                   12f),
        };

        int restoredCount = 0;
        Terrain[] terrains = Object.FindObjectsByType<Terrain>();
        foreach (var t in terrains)
        {
            if (t == null || t.terrainData == null) continue;
            TerrainData td = t.terrainData;

            int neededCount = td.alphamapLayers;
            if (neededCount <= 0) neededCount = td.terrainLayers != null ? td.terrainLayers.Length : 0;
            if (neededCount <= 0) neededCount = 4;

            TerrainLayer[] existing = td.terrainLayers;
            TerrainLayer[] updated = new TerrainLayer[neededCount];
            for (int i = 0; i < neededCount; i++)
            {
                if (existing != null && i < existing.Length && existing[i] != null && existing[i].diffuseTexture != null)
                {
                    updated[i] = existing[i];
                }
                else
                {
                    updated[i] = catalog[i % catalog.Length];
                }
            }

            td.terrainLayers = updated;
            EditorUtility.SetDirty(td);
            t.Flush();
            restoredCount++;
        }

        if (restoredCount > 0)
        {
            AssetDatabase.SaveAssets();
            Debug.Log($"[RestoreIslandTerrainLayers] Restored terrain textures on {restoredCount} terrain(s).");
        }
    }

    private static TerrainLayer GetOrCreateLayer(string assetPath, string diffusePath, string normalPath, float tileSize)
    {
        TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(assetPath);
        if (layer == null)
        {
            layer = new TerrainLayer();
            layer.tileSize = new Vector2(tileSize, tileSize);
            layer.smoothness = 0.1f;
            layer.metallic = 0f;
            AssetDatabase.CreateAsset(layer, assetPath);
        }

        Texture2D diff = AssetDatabase.LoadAssetAtPath<Texture2D>(diffusePath);
        Texture2D norm = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
        if (diff != null) layer.diffuseTexture = diff;
        if (norm != null) layer.normalMapTexture = norm;
        layer.tileSize = new Vector2(tileSize, tileSize);
        EditorUtility.SetDirty(layer);
        return layer;
    }
}
