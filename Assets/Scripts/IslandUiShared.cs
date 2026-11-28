using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Yagona umumiy UI tekstura va URP material yordamchisi (IslandUiShared):
/// - MakeTex va MakeBevelTex teksturalari rang/o'lcham kaliti bo'yicha bir marta yaratilib keshlanadi
///   va barcha IMGUI oynalar (Menyu, Sumka, Sandiq, Do'kon, Xarita, Kundalik, HUD) tomonidan ulashiladi.
/// - FixMaterialsToURP barcha Standard/Legacy/HDRP materiallarni yagona kesh orqali URP Lit + GPU Instancing ga o'tkazadi.
/// </summary>
public static class IslandUiShared
{
    private readonly struct BevelKey : IEquatable<BevelKey>
    {
        public readonly uint top;
        public readonly uint bot;
        public readonly uint border;
        public readonly int size;

        public BevelKey(Color32 t, Color32 b, Color32 br, int s)
        {
            top = Pack(t);
            bot = Pack(b);
            border = Pack(br);
            size = s;
        }

        public static uint Pack(Color32 c)
        {
            return ((uint)c.r << 24) | ((uint)c.g << 16) | ((uint)c.b << 8) | c.a;
        }

        public bool Equals(BevelKey other)
        {
            return top == other.top && bot == other.bot && border == other.border && size == other.size;
        }

        public override bool Equals(object obj) => obj is BevelKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int h = (int)top;
                h = (h * 397) ^ (int)bot;
                h = (h * 397) ^ (int)border;
                h = (h * 397) ^ size;
                return h;
            }
        }
    }

    private static readonly Dictionary<uint, Texture2D> s_solidTexCache = new Dictionary<uint, Texture2D>(64);
    private static readonly Dictionary<BevelKey, Texture2D> s_bevelTexCache = new Dictionary<BevelKey, Texture2D>(32);
    private static readonly Dictionary<Material, Material> s_urpMaterialCache = new Dictionary<Material, Material>(64);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticCaches()
    {
        s_solidTexCache.Clear();
        s_bevelTexCache.Clear();
        s_urpMaterialCache.Clear();
    }

    /// <summary>
    /// Bir xil rangli UI teksturasini yaratadi yoki keshdan qaytaradi (barcha oynalar ulashadi):
    /// </summary>
    public static Texture2D MakeTex(Color col)
    {
        Color32 c32 = col;
        uint key = BevelKey.Pack(c32);
        if (s_solidTexCache.TryGetValue(key, out Texture2D cached) && cached != null)
        {
            return cached;
        }

        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
        {
            name = $"SharedUI_Solid_{key:X8}",
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.DontSave
        };
        tex.SetPixels32(new Color32[] { c32, c32, c32, c32 });
        tex.Apply(false, false);
        s_solidTexCache[key] = tex;
        return tex;
    }

    /// <summary>
    /// Hoshiyali gradient (bevel) UI teksturasini yaratadi yoki keshdan qaytaradi:
    /// </summary>
    public static Texture2D MakeBevelTex(Color topCol, Color botCol, Color borderCol, int size = 32)
    {
        int s = Mathf.Max(4, size);
        BevelKey key = new BevelKey(topCol, botCol, borderCol, s);
        if (s_bevelTexCache.TryGetValue(key, out Texture2D cached) && cached != null)
        {
            return cached;
        }

        Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
        {
            name = $"SharedUI_Bevel_{s}",
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.DontSave
        };

        Color32[] pixels = new Color32[s * s];
        Color32 border32 = borderCol;
        for (int y = 0; y < s; y++)
        {
            Color32 row32 = Color.Lerp(botCol, topCol, y / (float)(s - 1));
            int rowOffset = y * s;
            bool borderY = (y == 0 || y == s - 1);
            for (int x = 0; x < s; x++)
            {
                bool isBorder = borderY || x == 0 || x == s - 1;
                pixels[rowOffset + x] = isBorder ? border32 : row32;
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        s_bevelTexCache[key] = tex;
        return tex;
    }

    /// <summary>
    /// Berilgan obyekt va uning bolalaridagi Standard/Legacy/HDRP materiallarni URP Lit + GPU Instancing ga o'tkazadi:
    /// </summary>
    public static void FixMaterialsToURP(GameObject root)
    {
        if (root == null) return;
        Shader urpLit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");
        if (urpLit == null) return;

        foreach (Renderer rend in root.GetComponentsInChildren<Renderer>(true))
        {
            if (rend == null) continue;
            Material[] mats = rend.sharedMaterials;
            bool changed = false;

            for (int i = 0; i < mats.Length; i++)
            {
                Material src = mats[i];
                if (src == null) continue;
                string sName = src.shader != null ? src.shader.name : "";
                if (string.IsNullOrEmpty(sName) ||
                    sName == "Standard" ||
                    sName == "Hidden/InternalErrorShader" ||
                    sName.Contains("InternalErrorShader") ||
                    sName.Contains("HDRP") ||
                    sName.Contains("Legacy"))
                {
                    if (!s_urpMaterialCache.TryGetValue(src, out Material newMat) || newMat == null)
                    {
                        newMat = new Material(urpLit)
                        {
                            name = src.name + "_URP_Shared"
                        };
                        Texture tex = src.mainTexture
                            ?? (src.HasProperty("_BaseColorMap") ? src.GetTexture("_BaseColorMap") : null)
                            ?? (src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") : null);
                        Texture norm = (src.HasProperty("_BumpMap") ? src.GetTexture("_BumpMap") : null)
                            ?? (src.HasProperty("_NormalMap") ? src.GetTexture("_NormalMap") : null);

                        if (tex != null)
                        {
                            if (newMat.HasProperty("_BaseMap")) newMat.SetTexture("_BaseMap", tex);
                            newMat.mainTexture = tex;
                        }
                        if (norm != null && newMat.HasProperty("_BumpMap"))
                        {
                            newMat.SetTexture("_BumpMap", norm);
                            newMat.EnableKeyword("_NORMALMAP");
                        }

                        Color col = src.HasProperty("_Color")
                            ? src.color
                            : (src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : Color.white);
                        newMat.color = col;
                        if (newMat.HasProperty("_BaseColor")) newMat.SetColor("_BaseColor", col);
                        newMat.enableInstancing = true;
                        s_urpMaterialCache[src] = newMat;
                    }
                    mats[i] = newMat;
                    changed = true;
                }
            }

            if (changed)
            {
                rend.sharedMaterials = mats;
            }
        }
    }
}
