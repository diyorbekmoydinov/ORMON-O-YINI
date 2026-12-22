using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Skriptlardagi barcha "Assets/..." yo'llarini avtomatik yig'ib,
/// Assets/Resources/IslandAssetRegistry.asset ichiga saqlaydi.
/// Faqat menyu (MenuItem) bosilganda va Build oldidan (IPreprocessBuildWithReport) ishlaydi.
/// </summary>
public class BuildIslandAssetRegistry : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    private const string RegistryPath = "Assets/Resources/IslandAssetRegistry.asset";

    public void OnPreprocessBuild(BuildReport report)
    {
        RebuildRegistry();
    }

    [MenuItem("Tools/Island/Rebuild Asset Registry (For EXE Build)")]
    public static void RebuildRegistry()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
        {
            AssetDatabase.CreateFolder("Assets", "Resources");
        }

        IslandAssetRegistry registry = AssetDatabase.LoadAssetAtPath<IslandAssetRegistry>(RegistryPath);
        if (registry == null)
        {
            registry = ScriptableObject.CreateInstance<IslandAssetRegistry>();
            AssetDatabase.CreateAsset(registry, RegistryPath);
        }

        HashSet<string> collectedPaths = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        HashSet<string> collectedShaderNames = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase)
        {
            "Universal Render Pipeline/Lit",
            "Universal Render Pipeline/Unlit",
            "Universal Render Pipeline/Particles/Unlit",
            "Universal Render Pipeline/Terrain/Lit",
            "Sprites/Default",
            "Unlit/Color",
            "Unlit/Transparent",
            "Particles/Standard Unlit",
            "Standard",
            "Diffuse",
            "Custom/RealisticWaterURP",
            "Custom/SoftParticleURP",
            "Custom/Invisible"
        };

        // 1. Barcha runtime skriptlardagi "Assets/..." yo'llarini va shader nomlarini skanerlash:
        string scriptsDir = Path.Combine(Application.dataPath, "Scripts");
        if (Directory.Exists(scriptsDir))
        {
            Regex pathRegex = new Regex("\"(Assets/[^\"]+)\"", RegexOptions.Compiled);
            Regex shaderFindRegex = new Regex(@"(?:Shader\.Find|TryGetShader)\s*\(\s*""([^""]+)""\s*\)", RegexOptions.Compiled);
            Regex findShaderArgsRegex = new Regex(@"FindShader\s*\(([^)]+)\)", RegexOptions.Compiled);
            Regex stringLiteralRegex = new Regex(@"""([^""]+)""", RegexOptions.Compiled);
            foreach (string file in Directory.GetFiles(scriptsDir, "*.cs", SearchOption.AllDirectories))
            {
                if (file.IndexOf(Path.DirectorySeparatorChar + "Editor" + Path.DirectorySeparatorChar, System.StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                string content = File.ReadAllText(file);
                foreach (Match m in pathRegex.Matches(content))
                {
                    string p = m.Groups[1].Value.Replace('\\', '/').Trim();
                    if (!p.EndsWith("/") && !p.Contains("{"))
                    {
                        collectedPaths.Add(p);
                    }
                }

                foreach (Match m in shaderFindRegex.Matches(content))
                {
                    string sName = m.Groups[1].Value.Trim();
                    if (!string.IsNullOrEmpty(sName)) collectedShaderNames.Add(sName);
                }

                foreach (Match callMatch in findShaderArgsRegex.Matches(content))
                {
                    foreach (Match argMatch in stringLiteralRegex.Matches(callMatch.Groups[1].Value))
                    {
                        string sName = argMatch.Groups[1].Value.Trim();
                        if (!string.IsNullOrEmpty(sName)) collectedShaderNames.Add(sName);
                    }
                }
            }
        }

        // 2. Dinamik yuklanadigan olov teksturalarini (Assets/Textures/Fire/*) qo'shish:
        string fireDir = Path.Combine(Application.dataPath, "Textures/Fire");
        if (Directory.Exists(fireDir))
        {
            foreach (string f in Directory.GetFiles(fireDir))
            {
                if (f.EndsWith(".meta")) continue;
                string rel = "Assets/Textures/Fire/" + Path.GetFileName(f);
                collectedPaths.Add(rel);
            }
        }

        registry.entries.Clear();
        registry.avatars.Clear();
        if (registry.shaders == null) registry.shaders = new List<IslandAssetRegistry.ShaderEntry>();
        registry.shaders.Clear();

        foreach (string path in collectedPaths)
        {
            Object mainAsset = AssetDatabase.LoadAssetAtPath<Object>(path);
            if (mainAsset != null)
            {
                registry.entries.Add(new IslandAssetRegistry.AssetEntry
                {
                    path = path,
                    asset = mainAsset
                });
            }

            // FBX ichidagi Avatar'ni ham saqlash:
            if (path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase))
            {
                Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(path);
                if (subAssets != null)
                {
                    foreach (var sub in subAssets)
                    {
                        if (sub is Avatar av)
                        {
                            registry.avatars.Add(new IslandAssetRegistry.AvatarEntry
                            {
                                path = path,
                                avatar = av
                            });
                            break;
                        }
                    }
                }
            }
        }

        foreach (string shaderName in collectedShaderNames)
        {
            Shader sh = Shader.Find(shaderName);
            if (sh == null)
            {
                if (string.Equals(shaderName, "Custom/RealisticWaterURP", System.StringComparison.OrdinalIgnoreCase))
                {
                    sh = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/RealisticWaterURP.shader");
                }
                else if (string.Equals(shaderName, "Custom/SoftParticleURP", System.StringComparison.OrdinalIgnoreCase))
                {
                    sh = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/SoftParticleURP.shader");
                }
                else if (string.Equals(shaderName, "Custom/Invisible", System.StringComparison.OrdinalIgnoreCase))
                {
                    sh = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Invisible.shader");
                }
            }

            if (sh != null)
            {
                registry.shaders.Add(new IslandAssetRegistry.ShaderEntry
                {
                    name = shaderName,
                    shader = sh
                });
            }
        }

        EditorUtility.SetDirty(registry);
        AssetDatabase.SaveAssets();
        Debug.Log($"[BuildIslandAssetRegistry] Built registry with {registry.entries.Count} assets, {registry.avatars.Count} avatars, and {registry.shaders.Count} shaders for standalone EXE build.");
    }

    [MenuItem("Orol O'yini/🖥️ Kompyuter O'yini (.EXE) Chiqarish", false, 99)]
    public static void BuildPcGameExeMenu()
    {
        BuildPcGameExeInternal(interactive: true);
    }

    public static void BuildPcGameExeBatch()
    {
        BuildPcGameExeInternal(interactive: false);
    }

    private static void BuildPcGameExeInternal(bool interactive)
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
        {
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
        }

        RebuildRegistry();
        PlayerSettings.productName = "Orolda Omon Qolish";
        PlayerSettings.bundleVersion = "1.0.0-pc";
        PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
        PlayerSettings.runInBackground = true;
        AssetDatabase.SaveAssets();

        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "OroldaOmonQolish_PC"));
        if (!Directory.Exists(outDir))
        {
            Directory.CreateDirectory(outDir);
        }
        string exePath = Path.Combine(outDir, "Orolda Omon Qolish.exe");

        BuildPlayerOptions opts = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/IslandSurvival.unity" },
            locationPathName = exePath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(opts);
        if (report.summary.result == BuildResult.Succeeded)
        {
            foreach (string subDir in Directory.GetDirectories(outDir))
            {
                string folderName = Path.GetFileName(subDir);
                if (folderName.EndsWith("_BackUpThisFolder_ButDontShipItWithYourGame", System.StringComparison.OrdinalIgnoreCase) ||
                    folderName.EndsWith("_BurstDebugInformation_DoNotShip", System.StringComparison.OrdinalIgnoreCase))
                {
                    try { Directory.Delete(subDir, true); } catch { }
                }
            }

            double mb = report.summary.totalSize / (1024.0 * 1024.0);
            Debug.Log($"[BuildPcGameExe] Build SUCCEEDED: {exePath} ({mb:F1} MB)");
            if (interactive && !Application.isBatchMode)
            {
                EditorUtility.DisplayDialog(
                    "Kompyuter O'yini (.EXE) Tayyor!",
                    $"Kompyuter versiyasi muvaffaqiyatli yaratildi:\n{exePath}\nHajmi: {mb:F1} MB\n\nEndi bemalol ochib o'ynashingiz va video olishingiz mumkin!",
                    "Ajoyib!");
                EditorUtility.RevealInFinder(exePath);
            }
        }
        else
        {
            Debug.LogError($"[BuildPcGameExe] Build FAILED: {report.summary.result}");
            if (interactive && !Application.isBatchMode)
            {
                EditorUtility.DisplayDialog(
                    "Build Xatoligi",
                    $"Kompyuter build xato bilan tugadi: {report.summary.result}\nConsole oynasini tekshiring.",
                    "Yopish");
            }
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(1);
            }
        }
    }

    [MenuItem("Tools/Island/Build Windows Demo (.exe)")]
    public static void BuildWindowsDemoExe()
    {
        RebuildRegistry();
        IslandAssetRegistry builtReg = AssetDatabase.LoadAssetAtPath<IslandAssetRegistry>(RegistryPath);
        if (builtReg == null || builtReg.shaders == null || builtReg.shaders.Count == 0)
        {
            Debug.LogWarning("[BuildWindowsDemoExe] IslandAssetRegistry shaders list is empty after RebuildRegistry().");
        }
        PlayerSettings.bundleVersion = "0.1.0-demo";

        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "OroldaOmonQolish_Demo_v0.1"));
        if (!Directory.Exists(outDir))
        {
            Directory.CreateDirectory(outDir);
        }
        string exePath = Path.Combine(outDir, "OroldaOmonQolish.exe");

        BuildPlayerOptions opts = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/IslandSurvival.unity" },
            locationPathName = exePath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(opts);
        if (report.summary.result == BuildResult.Succeeded)
        {
            foreach (string subDir in Directory.GetDirectories(outDir))
            {
                string folderName = Path.GetFileName(subDir);
                if (folderName.EndsWith("_BackUpThisFolder_ButDontShipItWithYourGame", System.StringComparison.OrdinalIgnoreCase) ||
                    folderName.EndsWith("_BurstDebugInformation_DoNotShip", System.StringComparison.OrdinalIgnoreCase))
                {
                    try { Directory.Delete(subDir, true); } catch { }
                }
            }

            double mb = report.summary.totalSize / (1024.0 * 1024.0);
            Debug.Log($"[BuildWindowsDemoExe] Build SUCCEEDED: {exePath} ({mb:F1} MB)");
            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayDialog(
                    "Demo Build Tayyor!",
                    $"Windows Demo v0.1 muvaffaqiyatli yig'ildi:\n{exePath}\nHajmi: {mb:F1} MB\n\nEndi shu papkani ZIP qilib do'stlaringizga yoki Itch.io ga yuklashingiz mumkin!",
                    "OK");
                EditorUtility.RevealInFinder(exePath);
            }
        }
        else
        {
            Debug.LogError($"[BuildWindowsDemoExe] Build FAILED: {report.summary.result}");
            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayDialog(
                    "Build Xatoligi",
                    $"Windows Demo build muvaffaqiyatsiz tugadi: {report.summary.result}\nConsole oynasidagi xatoliklarni tekshiring.",
                    "OK");
            }
        }
    }
}

