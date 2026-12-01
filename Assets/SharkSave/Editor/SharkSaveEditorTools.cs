using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SharkSave {
    public static class SharkSaveEditorTools {
        [MenuItem("Tools/SharkSave/Validate Build Scene IDs")]
        private static void ValidateMenu() {
            var result = ValidateBuildScenes();
            if (result.Success) Debug.Log("SharkSave IDs are valid across all enabled build scenes.");
            else Debug.LogError(result.ErrorMessage);
        }

        // Every SaveableEntity ID and SharkSaveScene save ID in the enabled build scenes.
        public static Result ValidateBuildScenes() {
            if (Application.isPlaying) return Result.Fail("Validate scene IDs outside Play Mode.");
            var ids = new List<(string id, bool global, string scene)>();
            foreach (var entry in EditorBuildSettings.scenes.Where(entry => entry.enabled)) {
                var scene = SceneManager.GetSceneByPath(entry.path);
                bool opened = !scene.isLoaded;
                if (opened) scene = EditorSceneManager.OpenScene(entry.path, OpenSceneMode.Additive);
                try {
                    foreach (var root in scene.GetRootGameObjects()) {
                        foreach (var saveScene in root.GetComponentsInChildren<SharkSaveScene>(true))
                            ids.Add((saveScene.SaveId, false, entry.path));
                        foreach (var entity in root.GetComponentsInChildren<SaveableEntity>(true))
                            ids.Add((entity.UniqueId, entity.IsGlobal, entry.path));
                    }
                } finally {
                    if (opened) EditorSceneManager.CloseScene(scene, true);
                }
            }
            return CheckIds(ids);
        }

        // Global IDs may repeat across scenes, once per scene; every other ID is unique across the build.
        public static Result CheckIds(IEnumerable<(string id, bool global, string scene)> ids) {
            var seen = new Dictionary<string, (bool global, HashSet<string> scenes)>(StringComparer.Ordinal);
            foreach (var (id, global, scene) in ids) {
                if (string.IsNullOrWhiteSpace(id)) return Result.Fail($"Missing save ID in '{scene}'.");
                if (!seen.TryGetValue(id, out var previous)) {
                    seen.Add(id, (global, new HashSet<string> { scene }));
                    continue;
                }
                if (previous.global != global)
                    return Result.Fail($"Save ID '{id}' is global in one place and not in another ('{scene}').");
                if (!global || !previous.scenes.Add(scene))
                    return Result.Fail($"Duplicate save ID '{id}' in '{scene}'.");
            }
            return Result.Ok();
        }

        [MenuItem("Tools/SharkSave/Fix Duplicate Scene IDs")]
        public static void FixDuplicateSceneIds() {
            if (Application.isPlaying) throw new InvalidOperationException("Fix scene IDs outside Play Mode.");
            int changed = 0;
            var scenes = UnityEngine.Object.FindObjectsByType<SaveableEntity>(FindObjectsInactive.Include)
                .Where(entity => entity.gameObject.scene.IsValid() && entity.gameObject.scene.isLoaded)
                .GroupBy(entity => entity.gameObject.scene);
            foreach (var scene in scenes) {
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var entity in scene.OrderBy(entity => HierarchyPath(entity.transform), StringComparer.Ordinal)) {
                    if (!string.IsNullOrWhiteSpace(entity.UniqueId) && ids.Add(entity.UniqueId)) continue;
                    Undo.RecordObject(entity, "Assign unique save ID");
                    entity.GenerateNewId();
                    ids.Add(entity.UniqueId);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(entity);
                    EditorUtility.SetDirty(entity);
                    EditorSceneManager.MarkSceneDirty(scene.Key);
                    changed++;
                }
            }
            Debug.Log($"Assigned {changed} missing or duplicate scene save IDs. Save the scene to keep them.");
        }

        private static string HierarchyPath(Transform target) {
            return target.parent == null ? target.name : HierarchyPath(target.parent) + "/" + target.name;
        }
    }

    // Gives a fresh ID to saveables that are dropped, duplicated or pasted into a scene with a missing or taken ID.
    [InitializeOnLoad]
    internal static class SaveIdAutoAssign {
        static SaveIdAutoAssign() => ObjectChangeEvents.changesPublished += OnChanges;

        private static void OnChanges(ref ObjectChangeEventStream stream) {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            for (int i = 0; i < stream.length; i++) {
                if (stream.GetEventType(i) != ObjectChangeKind.CreateGameObjectHierarchy) continue;
                stream.GetCreateGameObjectHierarchyEvent(i, out var data);
                if (EditorUtility.EntityIdToObject(data.entityId) is not GameObject root || !root.scene.isLoaded
                    || EditorSceneManager.IsPreviewSceneObject(root)) continue;
                foreach (var entity in root.GetComponentsInChildren<SaveableEntity>(true))
                    if (!entity.IsGlobal && (string.IsNullOrWhiteSpace(entity.UniqueId) || IsTaken(entity))) Assign(entity);
            }
        }

        private static bool IsTaken(SaveableEntity entity) =>
            UnityEngine.Object.FindObjectsByType<SaveableEntity>(FindObjectsInactive.Include)
                .Any(other => other != entity && other.gameObject.scene.isLoaded && other.UniqueId == entity.UniqueId);

        private static void Assign(SaveableEntity entity) {
            Undo.RecordObject(entity, "Assign unique save ID");
            entity.GenerateNewId();
            PrefabUtility.RecordPrefabInstancePropertyModifications(entity);
            EditorSceneManager.MarkSceneDirty(entity.gameObject.scene);
        }
    }

    public sealed class SaveIdBuildCheck : IPreprocessBuildWithReport {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report) {
            var result = SharkSaveEditorTools.ValidateBuildScenes();
            if (!result.Success) throw new BuildFailedException(result.ErrorMessage);
        }
    }
}
