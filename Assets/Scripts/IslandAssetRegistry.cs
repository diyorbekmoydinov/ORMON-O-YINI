using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Standalone (.exe) Build va Editor uchun yagona Asset Registry tizimi.
/// Editor'dagi AssetDatabase.LoadAssetAtPath o'rnini to'liq bosadi —
/// Build qilinganda barcha prefab, ovoz, tekstura, material, animatsiya va avatarlar ishlaydi.
/// </summary>
public class IslandAssetRegistry : ScriptableObject
{
    [Serializable]
    public struct AssetEntry
    {
        public string path;
        public UnityEngine.Object asset;
    }

    [Serializable]
    public struct AvatarEntry
    {
        public string path;
        public Avatar avatar;
    }

    [Serializable]
    public struct ShaderEntry
    {
        public string name;
        public Shader shader;
    }

    public List<AssetEntry> entries = new List<AssetEntry>();
    public List<AvatarEntry> avatars = new List<AvatarEntry>();
    public List<ShaderEntry> shaders = new List<ShaderEntry>();

    private static IslandAssetRegistry _instance;
    private Dictionary<string, UnityEngine.Object> _assetMap;
    private Dictionary<string, Avatar> _avatarMap;
    private Dictionary<string, Shader> _shaderMap;

    public static IslandAssetRegistry Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = Resources.Load<IslandAssetRegistry>("IslandAssetRegistry");
                if (_instance != null) _instance.BuildLookup();
            }
            return _instance;
        }
    }

    private void BuildLookup()
    {
        _assetMap = new Dictionary<string, UnityEngine.Object>(StringComparer.OrdinalIgnoreCase);
        if (entries != null)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (!string.IsNullOrEmpty(entries[i].path) && entries[i].asset != null)
                {
                    _assetMap[NormalizePath(entries[i].path)] = entries[i].asset;
                }
            }
        }

        _avatarMap = new Dictionary<string, Avatar>(StringComparer.OrdinalIgnoreCase);
        if (avatars != null)
        {
            for (int i = 0; i < avatars.Count; i++)
            {
                if (!string.IsNullOrEmpty(avatars[i].path) && avatars[i].avatar != null)
                {
                    _avatarMap[NormalizePath(avatars[i].path)] = avatars[i].avatar;
                }
            }
        }

        _shaderMap = new Dictionary<string, Shader>(StringComparer.OrdinalIgnoreCase);
        if (shaders != null)
        {
            for (int i = 0; i < shaders.Count; i++)
            {
                Shader sh = shaders[i].shader;
                if (sh == null) continue;
                if (!string.IsNullOrEmpty(shaders[i].name))
                {
                    _shaderMap[shaders[i].name.Trim()] = sh;
                }
                if (!string.IsNullOrEmpty(sh.name))
                {
                    _shaderMap[sh.name.Trim()] = sh;
                }
            }
        }
    }

    public static Shader TryGetShader(string shaderName)
    {
        if (string.IsNullOrEmpty(shaderName)) return null;
        string trimmed = shaderName.Trim();

        IslandAssetRegistry reg = Instance;
        if (reg != null)
        {
            if (reg._shaderMap == null) reg.BuildLookup();
            if (reg._shaderMap.TryGetValue(trimmed, out Shader cached) && cached != null)
            {
                return cached;
            }
        }

        return Shader.Find(trimmed);
    }

    public static Shader FindShader(params string[] preferredNames)
    {
        if (preferredNames != null)
        {
            for (int i = 0; i < preferredNames.Length; i++)
            {
                Shader found = TryGetShader(preferredNames[i]);
                if (found != null) return found;
            }
        }

        string[] fallbacks =
        {
            "Universal Render Pipeline/Unlit",
            "Universal Render Pipeline/Lit",
            "Custom/SoftParticleURP",
            "Universal Render Pipeline/Particles/Unlit",
            "Sprites/Default",
            "Unlit/Color",
            "Standard"
        };
        for (int i = 0; i < fallbacks.Length; i++)
        {
            Shader found = TryGetShader(fallbacks[i]);
            if (found != null) return found;
        }

        IslandAssetRegistry reg = Instance;
        if (reg != null)
        {
            if (reg._shaderMap == null) reg.BuildLookup();
            foreach (var kv in reg._shaderMap)
            {
                if (kv.Value != null) return kv.Value;
            }
        }

        return Shader.Find("Hidden/InternalErrorShader");
    }

    public static Shader FindTransparentShader()
    {
        return FindShader("Custom/SoftParticleURP", "Sprites/Default", "Unlit/Transparent");
    }

    private static string NormalizePath(string path)
    {
        return string.IsNullOrEmpty(path) ? "" : path.Replace('\\', '/').Trim();
    }

    public static T Load<T>(string assetPath) where T : UnityEngine.Object
    {
        if (string.IsNullOrEmpty(assetPath)) return null;
        string norm = NormalizePath(assetPath);

        IslandAssetRegistry reg = Instance;
        if (reg != null)
        {
            if (reg._assetMap == null) reg.BuildLookup();
            if (reg._assetMap.TryGetValue(norm, out UnityEngine.Object obj) && obj != null)
            {
                if (obj is T typed) return typed;
                if (typeof(T) == typeof(Sprite) && obj is Texture2D)
                {
                    // Fallback to editor if needed
                }
            }
            if (typeof(T) == typeof(Avatar) && reg._avatarMap.TryGetValue(norm, out Avatar av) && av != null)
            {
                return av as T;
            }
        }

#if UNITY_EDITOR
        return UnityEditor.AssetDatabase.LoadAssetAtPath<T>(norm);
#else
        return null;
#endif
    }

    public static Avatar LoadAvatar(string fbxPath)
    {
        if (string.IsNullOrEmpty(fbxPath)) return null;
        string norm = NormalizePath(fbxPath);

        IslandAssetRegistry reg = Instance;
        if (reg != null)
        {
            if (reg._avatarMap == null) reg.BuildLookup();
            if (reg._avatarMap.TryGetValue(norm, out Avatar av) && av != null)
            {
                return av;
            }
        }

#if UNITY_EDITOR
        UnityEngine.Object[] subAssets = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(norm);
        if (subAssets != null)
        {
            foreach (var sub in subAssets)
            {
                if (sub is Avatar found) return found;
            }
        }
#endif
        return null;
    }

    public static UnityEngine.Object[] LoadAll(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath)) return Array.Empty<UnityEngine.Object>();
        string norm = NormalizePath(assetPath);

        IslandAssetRegistry reg = Instance;
        if (reg != null)
        {
            if (reg._assetMap == null) reg.BuildLookup();
            List<UnityEngine.Object> result = new List<UnityEngine.Object>();
            if (reg._assetMap.TryGetValue(norm, out UnityEngine.Object mainObj) && mainObj != null)
            {
                result.Add(mainObj);
            }
            if (reg._avatarMap != null && reg._avatarMap.TryGetValue(norm, out Avatar av) && av != null)
            {
                result.Add(av);
            }
            if (result.Count > 0) return result.ToArray();
        }

#if UNITY_EDITOR
        return UnityEditor.AssetDatabase.LoadAllAssetsAtPath(norm) ?? Array.Empty<UnityEngine.Object>();
#else
        return Array.Empty<UnityEngine.Object>();
#endif
    }
}
