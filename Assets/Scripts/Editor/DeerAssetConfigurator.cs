using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Assets/Models/Deer/deer.fbx va deer.png fayllarini
/// Generic Avatar, ajratilgan animatsiya kliplari (Idle, Graze, Walk, Run, Death),
/// Unity URP materiali (Deer_URP.mat) hamda Animator Controller (Deer.controller)
/// bilan sozlab, IslandAssetRegistry'ga qo'shadi.
/// Faqat menyu (MenuItem) bosilganda yoki Build oldidan (IPreprocessBuildWithReport) ishlaydi.
/// </summary>
public class DeerAssetConfigurator : IPreprocessBuildWithReport
{
    public int callbackOrder => -1;

    private const string DeerFbxPath = "Assets/Models/Deer/deer.fbx";
    private const string DeerTexPath = "Assets/Models/Deer/deer.png";
    private const string DeerMatPath = "Assets/Models/Deer/Deer_URP.mat";
    private const string DeerCtrlPath = "Assets/Models/Deer/Deer.controller";

    public void OnPreprocessBuild(BuildReport report)
    {
        EnsureDeerConfiguredOnce();
    }

    private static void EnsureDeerConfiguredOnce()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!File.Exists(DeerFbxPath)) return;

        ModelImporter importer = AssetImporter.GetAtPath(DeerFbxPath) as ModelImporter;
        bool needsAvatarOrClips = importer != null &&
                                  (importer.animationType != ModelImporterAnimationType.Generic ||
                                   importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel ||
                                   importer.clipAnimations == null ||
                                   importer.clipAnimations.Length < 4);

        bool missingAssets = !File.Exists(DeerMatPath) || !File.Exists(DeerCtrlPath);
        if (needsAvatarOrClips || missingAssets)
        {
            ConfigureDeerAssetInternal(rebuildRegistry: true);
        }
    }

    [MenuItem("Tools/Island/Configure Deer Asset")]
    public static void ConfigureDeerAssetMenu()
    {
        ConfigureDeerAssetInternal(rebuildRegistry: true);
    }

    private static void ConfigureDeerAssetInternal(bool rebuildRegistry)
    {
        if (!File.Exists(DeerFbxPath))
        {
            Debug.LogWarning("[DeerAssetConfigurator] Missing FBX at " + DeerFbxPath);
            return;
        }

        // 1. ModelImporter sozlamalari (Generic rig + CreateFromThisModel Avatar + bo'lingan animatsiya kliplari):
        ModelImporter importer = AssetImporter.GetAtPath(DeerFbxPath) as ModelImporter;
        if (importer == null)
        {
            AssetDatabase.ImportAsset(DeerFbxPath, ImportAssetOptions.ForceSynchronousImport);
            importer = AssetImporter.GetAtPath(DeerFbxPath) as ModelImporter;
        }

        if (importer != null)
        {
            bool changed = false;
            if (importer.animationType != ModelImporterAnimationType.Generic)
            {
                importer.animationType = ModelImporterAnimationType.Generic;
                changed = true;
            }
            if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                changed = true;
            }
            if (!importer.importAnimation)
            {
                importer.importAnimation = true;
                changed = true;
            }

            string takeName = "Take 001";
            if (importer.defaultClipAnimations != null && importer.defaultClipAnimations.Length > 0 &&
                !string.IsNullOrEmpty(importer.defaultClipAnimations[0].takeName))
            {
                takeName = importer.defaultClipAnimations[0].takeName;
            }

            if (importer.clipAnimations == null || importer.clipAnimations.Length < 5)
            {
                importer.clipAnimations = new ModelImporterClipAnimation[]
                {
                    BuildClipSegment("Idle", takeName, 75f, 118f, true),
                    BuildClipSegment("Graze", takeName, 168f, 295f, true),
                    BuildClipSegment("Walk", takeName, 300f, 358f, true),
                    BuildClipSegment("Run", takeName, 360f, 418f, true),
                    BuildClipSegment("Death", takeName, 75f, 95f, false)
                };
                changed = true;
            }

            if (changed)
            {
                importer.SaveAndReimport();
            }
        }

        // 2. URP Material yaratish (Deer_URP.mat):
        Material deerMat = AssetDatabase.LoadAssetAtPath<Material>(DeerMatPath);
        Texture2D deerTex = AssetDatabase.LoadAssetAtPath<Texture2D>(DeerTexPath);
        if (deerMat == null)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            deerMat = new Material(urpLit);
            deerMat.name = "Deer_URP";
            deerMat.color = Color.white;
            deerMat.SetFloat("_Smoothness", 0.14f);
            deerMat.enableInstancing = true;
            if (deerTex != null)
            {
                deerMat.SetTexture("_BaseMap", deerTex);
                deerMat.mainTexture = deerTex;
            }
            AssetDatabase.CreateAsset(deerMat, DeerMatPath);
        }
        else if (deerTex != null && deerMat.GetTexture("_BaseMap") == null)
        {
            deerMat.SetTexture("_BaseMap", deerTex);
            deerMat.mainTexture = deerTex;
            EditorUtility.SetDirty(deerMat);
        }

        // 3. Ajratilgan AnimationClip'larni yig'ish va Animator Controller yaratish:
        List<AnimationClip> embeddedClips = new List<AnimationClip>();
        UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(DeerFbxPath);
        if (subAssets != null)
        {
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    embeddedClips.Add(clip);
                }
            }
        }

        if (embeddedClips.Count > 0)
        {
            AnimationClip idleClip = PickClipExactOrContains(embeddedClips, "Idle", "stand") ?? embeddedClips[0];
            AnimationClip grazeClip = PickClipExactOrContains(embeddedClips, "Graze", "eat") ?? idleClip;
            AnimationClip walkClip = PickClipExactOrContains(embeddedClips, "Walk", "trot") ?? PickClipExactOrContains(embeddedClips, "Run", "gallop") ?? idleClip;
            AnimationClip runClip = PickClipExactOrContains(embeddedClips, "Run", "gallop") ?? walkClip;
            AnimationClip deathClip = PickClipExactOrContains(embeddedClips, "Death", "die") ?? idleClip;

            AnimatorController ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(DeerCtrlPath);
            if (ctrl == null)
            {
                ctrl = AnimatorController.CreateAnimatorControllerAtPath(DeerCtrlPath);
            }

            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            ClearStates(sm);

            AnimatorState idleState = sm.AddState("Idle");
            idleState.motion = idleClip;
            sm.defaultState = idleState;

            AnimatorState grazeState = sm.AddState("Graze");
            grazeState.motion = grazeClip;

            AnimatorState walkState = sm.AddState("Walk");
            walkState.motion = walkClip;

            AnimatorState runState = sm.AddState("Run");
            runState.motion = runClip;

            AnimatorState deathState = sm.AddState("Death");
            deathState.motion = deathClip;

            EditorUtility.SetDirty(ctrl);
        }

        AssetDatabase.SaveAssets();
        if (rebuildRegistry)
        {
            BuildIslandAssetRegistry.RebuildRegistry();
        }
        Debug.Log($"[DeerAssetConfigurator] Configured Deer Avatar, {embeddedClips.Count} clips & Animator Controller.");
    }

    private static ModelImporterClipAnimation BuildClipSegment(string clipName, string takeName, float firstFrame, float lastFrame, bool loop)
    {
        return new ModelImporterClipAnimation
        {
            name = clipName,
            takeName = takeName,
            firstFrame = firstFrame,
            lastFrame = lastFrame,
            loopTime = loop,
            keepOriginalPositionY = true
        };
    }

    private static AnimationClip PickClipExactOrContains(List<AnimationClip> clips, params string[] keywords)
    {
        for (int k = 0; k < keywords.Length; k++)
        {
            string kw = keywords[k];
            for (int i = 0; i < clips.Count; i++)
            {
                if (clips[i] != null && string.Equals(clips[i].name, kw, StringComparison.OrdinalIgnoreCase))
                    return clips[i];
            }
            for (int i = 0; i < clips.Count; i++)
            {
                if (clips[i] != null && clips[i].name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                    return clips[i];
            }
        }
        return null;
    }

    private static void ClearStates(AnimatorStateMachine sm)
    {
        if (sm == null || sm.states == null) return;
        ChildAnimatorState[] existing = sm.states;
        for (int i = 0; i < existing.Length; i++)
        {
            sm.RemoveState(existing[i].state);
        }
    }
}
