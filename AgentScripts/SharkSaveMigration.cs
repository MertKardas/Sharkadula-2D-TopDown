using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SharkSave;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// One-time Edit Mode migration to SharkSave: AppLifetimeScope prefab gets SharkSaveManager; each build scene's
// SceneLifetimeScope object gets SharkSaveScene (saveId = old spawnerSaveId); the Episode player becomes global.
public static class SharkSaveMigration {
    private const string AppScopePath = "Assets/Prefabs/AppLifetimeScope.prefab";
    private static readonly string[] ScenePaths = { "Assets/Scenes/MainMenu.unity", "Assets/Scenes/Episode(01).unity", "Assets/Scenes/EndGame.unity" };

    public static string Run() {
        if (Application.isPlaying) throw new Exception("Run outside Play Mode.");
        var report = new List<string> { MigratePrefab() };
        report.AddRange(ScenePaths.Select(MigrateScene));
        return "PASS: " + string.Join("; ", report);
    }

    private static string MigratePrefab() {
        var root = PrefabUtility.LoadPrefabContents(AppScopePath);
        try {
            var manager = root.GetComponent<SharkSaveManager>() ?? root.AddComponent<SharkSaveManager>();
            var scope = new SerializedObject(root.GetComponent<AppLifetimeScope>());
            scope.FindProperty("saveManager").objectReferenceValue = manager;
            scope.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, AppScopePath);
        } finally {
            PrefabUtility.UnloadPrefabContents(root);
        }
        return "AppLifetimeScope prefab has SharkSaveManager";
    }

    private static string MigrateScene(string path) {
        var oldId = Regex.Match(File.ReadAllText(path), @"spawnerSaveId: ([0-9a-fA-F-]{36})");
        var scene = SceneManager.GetSceneByPath(path);
        bool opened = !scene.isLoaded;
        if (!opened && scene.isDirty) throw new Exception($"'{path}' has unsaved changes; save or close it first.");
        if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try {
            var scopes = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<SceneLifetimeScope>(true)).ToArray();
            if (scopes.Length != 1) throw new Exception($"'{path}' must have one SceneLifetimeScope, found {scopes.Length}.");
            var saveScene = scopes[0].GetComponent<SharkSaveScene>() ?? scopes[0].gameObject.AddComponent<SharkSaveScene>();
            var serialized = new SerializedObject(saveScene);
            serialized.FindProperty("saveId").stringValue = oldId.Success ? oldId.Groups[1].Value : Guid.NewGuid().ToString();
            serialized.ApplyModifiedPropertiesWithoutUndo();

            int players = 0;
            foreach (var player in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<PlayerController>(true))) {
                var entity = new SerializedObject(player.GetComponent<SaveableEntity>());
                entity.FindProperty("isGlobal").boolValue = true;
                entity.ApplyModifiedPropertiesWithoutUndo();
                players++;
            }
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Could not save " + path);
            return $"{Path.GetFileNameWithoutExtension(path)} saveId {(oldId.Success ? "kept" : "new")}, {players} global player(s)";
        } finally {
            if (opened) EditorSceneManager.CloseScene(scene, true);
        }
    }
}
