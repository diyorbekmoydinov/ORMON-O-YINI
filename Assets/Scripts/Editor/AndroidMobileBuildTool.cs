using System.Collections.Generic;
using System.IO;
using System.Xml;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Orolda Omon Qolish — Android (APK) Sozlash va Bir Bosishda Build Qilish Vositasi.
/// Menyu: Orol O'yini -> Android (APK) Sozlamalarini Tayyorlash / Android APK Chiqarish
/// </summary>
public static class AndroidMobileBuildTool
{
    private const string AndroidAppId = "com.islandsurvival.oroldaomonqolish";
    private const string DefaultScenePath = "Assets/Scenes/IslandSurvival.unity";

    [MenuItem("Orol O'yini/📱 Android (APK) Sozlamalarini Tayyorlash", false, 100)]
    public static void ConfigureAndroidSettingsMenu()
    {
        ApplyAndroidPlayerSettings();
        EditorUtility.DisplayDialog(
            "Android Sozlamalari Tayyor!",
            "Android (APK) sozlamalari muvaffaqiyatli qo'llandi:\n\n" +
            $"• Paket ID: {AndroidAppId}\n" +
            "• Grafika: OpenGLES3 + Vulkan\n" +
            "• Arxitektura: ARM64 (IL2CPP)\n" +
            "• Minimal Android: 7.0 (API 24)\n" +
            "• Ekran: Gorizontal (Landscape)\n" +
            "• Ruxsatlar: Internet + Wi-Fi + Mikrofon",
            "Zo'r!"
        );
    }

    [MenuItem("Orol O'yini/📦 Android APK Chiqarish", false, 101)]
    public static void BuildAndroidApkMenu()
    {
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
        {
            EditorUtility.DisplayDialog(
                "Android Moduli O'rnatilmagan",
                "Unity 6 da Android Build Support hali o'rnatilmagan.\n\n" +
                "O'rnatish (2 qadam):\n" +
                "1. Unity Hub -> Installs -> 6000.6.8f1 (tishli g'ildirak ⚙️) -> Add Modules\n" +
                "2. 'Android Build Support' (Android SDK & NDK + OpenJDK) belgilab Install bosing.\n\n" +
                "O'rnatilgandan keyin ushbu tugmani yana bosing — tayyor APK chiqariladi!",
                "Tushunarli"
            );
            return;
        }

        string savePath = EditorUtility.SaveFilePanel(
            "Android APK Faylini Saqlash",
            EnvironmentDesktopOrProject(),
            "OroldaOmonQolish",
            "apk"
        );
        if (string.IsNullOrEmpty(savePath)) return;

        ApplyAndroidPlayerSettings();

        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
        }

        string[] scenes = CollectBuildScenes();
        if (scenes.Length == 0)
        {
            EditorUtility.DisplayDialog("Xato", "Build uchun sahna topilmadi!", "Yopish");
            return;
        }

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = savePath,
            target = BuildTarget.Android,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result == BuildResult.Succeeded)
        {
            EditorUtility.RevealInFinder(savePath);
            EditorUtility.DisplayDialog(
                "APK Tayyor!",
                $"Android APK muvaffaqiyatli yaratildi:\n{savePath}\n\n" +
                "Endi ushbu faylni telefoningizga tashlab o'rnatishingiz mumkin!",
                "Ajoyib!"
            );
        }
        else
        {
            EditorUtility.DisplayDialog(
                "Build Xatoligi",
                $"APK yaratishda xato yuz berdi: {report.summary.result}\nConsole oynasini tekshiring.",
                "Yopish"
            );
        }
    }

    public static void ApplyAndroidPlayerSettings()
    {
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, AndroidAppId);
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3, GraphicsDeviceType.Vulkan });
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.forceInternetPermission = true;

        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;

        AssetDatabase.SaveAssets();
    }

    private static string[] CollectBuildScenes()
    {
        List<string> scenes = new List<string>();
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
        {
            if (scene != null && scene.enabled && File.Exists(scene.path))
            {
                scenes.Add(scene.path);
            }
        }

        if (scenes.Count == 0 && File.Exists(DefaultScenePath))
        {
            scenes.Add(DefaultScenePath);
        }

        return scenes.ToArray();
    }

    private static string EnvironmentDesktopOrProject()
    {
        string buildsDir = Path.Combine(Directory.GetCurrentDirectory(), "Builds");
        if (!Directory.Exists(buildsDir)) Directory.CreateDirectory(buildsDir);
        return buildsDir;
    }
}

#if UNITY_ANDROID
/// <summary>
/// Unity 6 standart Activity/Launcher tuzilmasini buzmasdan kerakli ruxsatlarni Gradle Manifestiga xavfsiz qo'shadi.
/// </summary>
public class AndroidManifestPermissionPatcher : UnityEditor.Android.IPostGenerateGradleAndroidProject
{
    private const string AndroidNs = "http://schemas.android.com/apk/res/android";

    private static readonly string[] RequiredPermissions =
    {
        "android.permission.INTERNET",
        "android.permission.ACCESS_NETWORK_STATE",
        "android.permission.ACCESS_WIFI_STATE",
        "android.permission.CHANGE_WIFI_MULTICAST_STATE",
        "android.permission.RECORD_AUDIO"
    };

    public int callbackOrder => 1;

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        string manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
        if (!File.Exists(manifestPath)) return;

        XmlDocument doc = new XmlDocument();
        doc.Load(manifestPath);

        XmlElement root = doc.DocumentElement;
        if (root == null) return;

        HashSet<string> existing = new HashSet<string>();
        foreach (XmlNode node in root.ChildNodes)
        {
            if (node is XmlElement el && el.Name == "uses-permission")
            {
                string permName = el.GetAttribute("name", AndroidNs);
                if (!string.IsNullOrEmpty(permName)) existing.Add(permName);
            }
        }

        bool changed = false;
        for (int i = 0; i < RequiredPermissions.Length; i++)
        {
            string perm = RequiredPermissions[i];
            if (existing.Contains(perm)) continue;

            XmlElement el = doc.CreateElement("uses-permission");
            XmlAttribute attr = doc.CreateAttribute("android", "name", AndroidNs);
            attr.Value = perm;
            el.Attributes.Append(attr);
            root.PrependChild(el);
            changed = true;
        }

        if (changed) doc.Save(manifestPath);
    }
}
#endif
