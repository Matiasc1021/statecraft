// ═══════════════════════════════════════════════════════════════════════
//  Deterrence Era — Editor setup
//  Menu: Deterrence Era ▶ Open Game Scene / Build Windows Game
//
//  The game builds itself from code (MatchBootstrap + AutoBoot), so pressing
//  Play in any scene works. A BUILD still needs one scene in Build Settings.
//  On editor load this makes sure Assets/Scenes/DeterrenceEra.unity exists and
//  is the first (and only valid) scene in the build.
// ═══════════════════════════════════════════════════════════════════════
#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Deterrence.Core;

namespace Deterrence.EditorTools
{
    [InitializeOnLoad]
    public static class DeterrenceSceneSetup
    {
        public const string ScenePath = "Assets/Scenes/DeterrenceEra.unity";

        static DeterrenceSceneSetup()
        {
            // Defer: the asset database is not ready inside the static constructor.
            EditorApplication.delayCall += EnsureGameScene;
        }

        /// <summary>Create the game scene if missing and make it the build's first scene. Never touches the open scene.</summary>
        static void EnsureGameScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            if (!File.Exists(ScenePath))
            {
                // Unity refuses to add a scene additively while an unsaved Untitled scene is open,
                // which is exactly how a freshly opened project starts. Pick a safe mode instead.
                if (!HasUntitledScene())
                    CreateSceneAsset(NewSceneMode.Additive);   // leave the user's open scene untouched
                else if (!HasDirtyScene())
                    CreateSceneAsset(NewSceneMode.Single);     // replace the empty throwaway Untitled scene
                else
                {
                    Debug.LogWarning("[Deterrence] Game scene missing. Save or discard the Untitled scene, then use Deterrence Era > Open Game Scene.");
                    return;
                }
                Debug.Log($"[Deterrence] Created {ScenePath}.");
            }

            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
            foreach (var s in EditorBuildSettings.scenes)
                if (s.path != ScenePath && File.Exists(s.path)) scenes.Add(s);   // drop missing entries

            bool changed = EditorBuildSettings.scenes.Length != scenes.Count;
            for (int i = 0; !changed && i < scenes.Count; i++)
                changed = EditorBuildSettings.scenes[i].path != scenes[i].path || !EditorBuildSettings.scenes[i].enabled;
            if (changed)
            {
                EditorBuildSettings.scenes = scenes.ToArray();
                Debug.Log("[Deterrence] Build Settings now start with the Deterrence Era scene.");
            }

            if (PlayerSettings.productName == "Statecraft") PlayerSettings.productName = "Deterrence Era";
        }

        static bool HasUntitledScene()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (string.IsNullOrEmpty(SceneManager.GetSceneAt(i).path)) return true;
            return false;
        }

        static bool HasDirtyScene()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) return true;
            return false;
        }

        /// <summary>Writes the game scene containing a single MatchBootstrap.</summary>
        static void CreateSceneAsset(NewSceneMode mode)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, mode);
            var go = new GameObject("Match Bootstrap");
            go.AddComponent<MatchBootstrap>();
            SceneManager.MoveGameObjectToScene(go, scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            if (mode == NewSceneMode.Additive)
                EditorSceneManager.CloseScene(scene, true);
            AssetDatabase.Refresh();
        }

        [MenuItem("Deterrence Era/Open Game Scene", false, 0)]
        public static void OpenGameScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!File.Exists(ScenePath))
            {
                CreateSceneAsset(NewSceneMode.Single);
                Debug.Log($"[Deterrence] Created {ScenePath}.");
            }
            EnsureGameScene();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        [MenuItem("Deterrence Era/Build Windows Game", false, 20)]
        public static void BuildWindows()
        {
            EnsureGameScene();
            string folder = EditorUtility.SaveFolderPanel("Build Deterrence Era to…", Path.GetFullPath("Builds"), "Windows");
            if (string.IsNullOrEmpty(folder)) return;

            var options = new BuildPlayerOptions
            {
                scenes           = new[] { ScenePath },
                locationPathName = Path.Combine(folder, "DeterrenceEra.exe"),
                target           = BuildTarget.StandaloneWindows64,
                options          = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            if (report != null && report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                Debug.Log($"[Deterrence] Build succeeded: {options.locationPathName}");
                EditorUtility.RevealInFinder(options.locationPathName);
            }
            else Debug.LogError("[Deterrence] Build failed — see the Console.");
        }

        [MenuItem("Deterrence Era/Add Bootstrap To Current Scene", false, 41)]
        public static void AddBootstrap()
        {
            if (Object.FindAnyObjectByType<MatchBootstrap>() != null)
            {
                Debug.LogWarning("[Deterrence] This scene already has a MatchBootstrap.");
                return;
            }
            var go = new GameObject("Match Bootstrap");
            go.AddComponent<MatchBootstrap>();
            Selection.activeGameObject = go;
            EditorSceneManager.MarkSceneDirty(go.scene);
        }
    }
}
#endif
