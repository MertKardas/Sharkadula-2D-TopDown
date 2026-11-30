using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using SharkSave;
using UnityEngine;
using VContainer;
using VContainer.Unity;

public static class DIRegressionChecks {
    public static string JsonConstructorIsDataOnly() {
        var model = new InventoryItem("__di_unknown_item__", 3);
        if (model.item != "__di_unknown_item__" || model.quantity != 3 || model.itemData != null)
            throw new Exception("InventoryItem JSON constructor must only store ID and quantity.");
        return "PASS: InventoryItem constructor stores data without global services.";
    }

    public static string CheckScene() {
        Check(Application.isPlaying, "Run scene checks in Play Mode.");
        var scope = UnityEngine.Object.FindAnyObjectByType<SceneLifetimeScope>();
        Check(scope != null && scope.Parent is AppLifetimeScope && scope.Container != null, "Scene scope must inherit the app scope.");
        Check(UnityEngine.Object.FindObjectsByType<AppLifetimeScope>().Length == 1, "Exactly one root must exist.");
        var plain = new[] { typeof(GameService), typeof(InputService), typeof(AudioService), typeof(ItemCatalog) };
        var services = plain.Append(typeof(SharkSaveManager)).ToArray();
        foreach (var type in plain) Check(!typeof(MonoBehaviour).IsAssignableFrom(type), "Service must be a plain C# class: " + type.Name);
        foreach (var type in services)
            Check(ReferenceEquals(scope.Container.Resolve(type), scope.Parent.Container.Resolve(type)), "Scene must share root instance: " + type.Name);
        Check(SharkSaveScene.For(scope.gameObject.scene)?.gameObject == scope.gameObject, "Scene scope object must carry the SharkSaveScene.");
        foreach (var root in scope.gameObject.scene.GetRootGameObjects()) {
            foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(true)) {
                Check(component != null, "Scene has a missing script.");
                foreach (var field in component.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) {
                    if (services.Contains(field.FieldType))
                        Check(ReferenceEquals(field.GetValue(component), scope.Container.Resolve(field.FieldType)), "Missing/wrong injection: " + component.GetType().Name + "." + field.Name);
                }
            }
        }
        return "PASS: " + scope.gameObject.scene.name + " has one root, a child scene scope and injected services, including inactive objects.";
    }

    public static async Task<string> RunLifetimes() {
        CheckScene();
        var scene = UnityEngine.Object.FindAnyObjectByType<SceneLifetimeScope>();
        var sceneSave = SharkSaveScene.For(scene.gameObject.scene);
        var root = scene.Parent;
        var resolver = root.Container;
        var game = resolver.Resolve<GameService>();
        var input = resolver.Resolve<InputService>();
        var audio = resolver.Resolve<AudioService>();
        var saves = resolver.Resolve<SharkSaveManager>();
        var catalog = resolver.Resolve<ItemCatalog>();
        game.StartNewGame("Episode(01)");
        await WaitForScene("Episode(01)");
        CheckScene();
        Check(scene == null, "Previous scene scope must be destroyed.");
        var next = UnityEngine.Object.FindAnyObjectByType<SceneLifetimeScope>();
        Check(sceneSave == null && SharkSaveScene.For(next.gameObject.scene) != null,
            "Each scene must own a new SharkSaveScene.");
        Check(next.Parent == root && ReferenceEquals(next.Container.Resolve<GameService>(), game), "GameService must survive a scene change.");
        Check(ReferenceEquals(next.Container.Resolve<InputService>(), input) && ReferenceEquals(next.Container.Resolve<AudioService>(), audio)
            && ReferenceEquals(next.Container.Resolve<SharkSaveManager>(), saves) && ReferenceEquals(next.Container.Resolve<ItemCatalog>(), catalog), "All global services must survive.");
        var sound = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioData>("Assets/Audio/Audios/HoverSound.asset");
        var source = audio.PlaySound(sound);
        Check(source.transform.IsChildOf(root.transform), "Pooled sources belong to the root scope.");
        await Task.Delay((int)(source.clip.length / source.pitch * 1000f) + 250);
        Check(!source.gameObject.activeSelf, "AudioService ITickable must return completed sounds to its pool.");
        game.EndGame();
        await WaitForScene("EndGame");
        CheckScene();
        Check(UnityEngine.Object.FindAnyObjectByType<SceneLifetimeScope>().Parent == root, "EndGame must share the same root.");
        game.ReturnToMainMenu();
        await WaitForScene("MainMenu");
        CheckScene();
        return "PASS: global service identity across three scenes, scene-scope destruction, injected inactive objects and audio Tick cleanup.";
    }

    public static async Task<string> RunDynamicItem() {
        CheckScene();
        var scope = UnityEngine.Object.FindAnyObjectByType<SceneLifetimeScope>();
        var game = scope.Container.Resolve<GameService>();
        game.StartNewGame("Episode(01)");
        await WaitForScene("Episode(01)");
        scope = UnityEngine.Object.FindAnyObjectByType<SceneLifetimeScope>();
        var catalog = scope.Container.Resolve<ItemCatalog>();
        var saves = scope.Container.Resolve<SharkSaveManager>();
        var item = UnityEditor.AssetDatabase.FindAssets("t:ItemData")
            .Select(g => UnityEditor.AssetDatabase.LoadAssetAtPath<ItemData>(UnityEditor.AssetDatabase.GUIDToAssetPath(g)))
            .First(i => i.Prefab != null && i.Prefab.GetComponent<DropObject>() != null);
        var stored = (InventoryItem)SaveSerializer.FromToken(JToken.Parse("{\"item\":\"" + item.ID + "\",\"quantity\":2}"), typeof(InventoryItem));
        Check(stored.itemData == null, "Saved inventory JSON must deserialize without service lookup.");
        var player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
        player.Inventory.LoadInventory(new List<InventoryItem> { stored });
        Check(stored.itemData == null && ReferenceEquals(player.Inventory.GetInventory()[0].itemData, catalog.GetItem(item.ID)),
            "Live inventory must bind to the catalog without mutating loaded data.");

        var spawned = SharkSaveScene.For(scope.gameObject.scene).Spawn(item.ID, new Vector3(10000f, 10000f), Quaternion.identity);
        var id = spawned.UniqueId;
        var drop = spawned.GetComponent<DropObject>();
        drop.Initialize(item, 2);
        CheckInjectedDrop(drop, scope.Container);
        Check(spawned.gameObject.scene == scope.gameObject.scene, "Spawned items must belong to the gameplay scene.");
        await Task.Delay(100);
        Check(game.ChangeScene("Episode(01)", saves.CollectForSceneChange).Success, "Scene change with collect must start.");
        await WaitForRestore(saves, "Episode(01)");
        Check(spawned == null, "The old scene's item must be destroyed.");
        scope = UnityEngine.Object.FindAnyObjectByType<SceneLifetimeScope>();
        var restored = UnityEngine.Object.FindObjectsByType<SaveableEntity>(FindObjectsInactive.Include).Single(e => e.UniqueId == id);
        Check(restored.gameObject.scene == scope.gameObject.scene, "Restored world items must belong to the gameplay scene, not the persistent root.");
        Check(restored.PrefabId == item.ID, "Restored item must keep its prefab ID.");
        CheckInjectedDrop(restored.GetComponent<DropObject>(), scope.Container);
        Check(restored.GetComponent<DropObject>().Collect(player).quantity == 2, "Restored dynamic item must keep its quantity.");
        Check(saves.Collect().Success && saves.Current.Objects.ContainsKey(id), "Restored world items must participate in the next collect.");
        game.ReturnToMainMenu();
        await WaitForScene("MainMenu");
        Check(restored == null, "Restored world items must be destroyed with the gameplay scene.");
        return "PASS: inventory JSON catalog rebinding, injected dynamic item spawn, scene-transition restore and destruction; no files written.";
    }

    private static void CheckInjectedDrop(DropObject drop, IObjectResolver resolver) {
        foreach (var field in typeof(DropObject).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
            if (field.FieldType == typeof(AudioService) || field.FieldType == typeof(ItemCatalog))
                Check(ReferenceEquals(field.GetValue(drop), resolver.Resolve(field.FieldType)), "Dynamic drop injection: " + field.Name);
    }

    public static async Task<string> RunInvalidSaveRegression() {
        Check(Application.isPlaying, "Run validation checks in Play Mode.");
        var saves = UnityEngine.Object.FindAnyObjectByType<SceneLifetimeScope>().Container.Resolve<SharkSaveManager>();
        string tempRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Temp/DIWork/Validation"));
        string folder = System.IO.Path.Combine(tempRoot, Guid.NewGuid().ToString("N"));
        var previousStorage = saves.Storage;
        var disk = new FileSaveStorage(folder);
        saves.Storage = disk;
        try {
            var before = saves.Current;
            var data = new SaveData { ResumeScene = "Episode(01)" };
            var player = new EntityRecord { Global = true };
            player.Components[nameof(PlayerController)] = SaveSerializer.ToToken(new PlayerSaveData {
                health = 10, maxHealth = 10, items = new List<InventoryItem> { new InventoryItem("__unknown_item__", 1) } });
            data.Objects[PlayerController.SaveId] = player;
            Check((await disk.WriteAsync("quickSave", SaveSerializer.Serialize(File(data), false))).Success, "Validation fixture must save.");
            Check(!(await saves.LoadAsync()).Success && ReferenceEquals(saves.Current, before), "Unknown items must fail without replacing current data.");
            data.ResumeScene = "__missing_scene__";
            data.Objects.Clear();
            Check((await disk.WriteAsync("quickSave", SaveSerializer.Serialize(File(data), false))).Success, "Invalid scene fixture must save.");
            Check(!(await saves.LoadAsync()).Success && ReferenceEquals(saves.Current, before), "Invalid scene data must fail without replacing current data.");
        } finally {
            saves.Storage = previousStorage;
            string resolved = System.IO.Path.GetFullPath(folder);
            if (resolved.StartsWith(tempRoot + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && System.IO.Directory.Exists(resolved))
                System.IO.Directory.Delete(resolved, true);
        }
        return "PASS: unknown item and invalid scene data return failure without overwriting loaded game; real saves untouched.";
    }

    private static SaveFile File(SaveData data) => new() {
        FormatVersion = SaveFile.CurrentFormatVersion, Data = data,
        Metadata = new SaveMetadata { Slot = "quickSave", DisplayName = "DI test", GameVersion = "test", SavedAtUtc = DateTime.UtcNow }
    };

    private static async Task WaitForRestore(SharkSaveManager saves, string name) {
        Result result = null;
        void OnRestored(UnityEngine.SceneManagement.Scene scene, Result r) { if (scene.name == name) result = r; }
        saves.SceneRestored += OnRestored;
        try {
            for (int i = 0; i < 100 && result == null; i++) await Task.Delay(100);
        } finally {
            saves.SceneRestored -= OnRestored;
        }
        Check(result != null && result.Success, $"{name} must restore: {result?.ErrorMessage ?? "timeout"}");
        await Task.Delay(150);
    }

    private static async Task WaitForScene(string name) {
        for (int i = 0; i < 100; i++) {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == name) {
                await Task.Delay(150);
                return;
            }
            await Task.Delay(100);
        }
        throw new Exception("DI regression: scene transition timeout: " + name);
    }

    private static void Check(bool condition, string message) {
        if (!condition) throw new Exception("DI regression: " + message);
    }
}
