using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using SharkSave;
using UnityEngine;
using UnityEngine.SceneManagement;
using VContainer;
using VContainer.Unity;
using Object = UnityEngine.Object;

// Play Mode: real game flow with SharkSave. Saves go to <project>/Temp/SharkSaveChecks, not persistentDataPath.
// New game -> change player/inventory, open chest, collect key (MarkRemoved) -> save (F5 path) -> main menu -> continue
// -> same state; unsaved change -> restart -> saved state again. Ends in Episode(01); leave Play Mode afterwards.
public static class SharkSaveGameFlowCheck {
    private static void Check(bool condition, string message) {
        if (!condition) throw new Exception(message);
    }

    private static async Task WaitScene(SharkSaveManager manager, string name) {
        Result result = null;
        void OnRestored(Scene scene, Result r) {
            if (scene.name == name) result = r;
        }
        manager.SceneRestored += OnRestored;
        try {
            await UniTask.WaitUntil(() => result != null).Timeout(TimeSpan.FromSeconds(30));
        } finally {
            manager.SceneRestored -= OnRestored;
        }
        Check(result.Success, $"{name} failed to start: {result.ErrorMessage}");
        await UniTask.NextFrame();
        Check(Time.timeScale == 1f, $"{name} did not resume time.");
    }

    // Play Mode in Episode(01): F5 must not save while GameService is loading a scene (end door, level change).
    public static async Task<string> QuickSaveBlockedWhileLoading() {
        Check(Application.isPlaying && SceneManager.GetActiveScene().name == "Episode(01)", "Run in Play Mode in Episode(01).");
        var manager = SharkSaveManager.Instance;
        var game = LifetimeScope.Find<AppLifetimeScope>().Container.Resolve<GameService>();
        var loading = typeof(GameService).GetField("_isLoadingScene", BindingFlags.Instance | BindingFlags.NonPublic);
        var quickSave = typeof(PlayerController).GetMethod("TryQuickSave", BindingFlags.Instance | BindingFlags.NonPublic);
        var player = Object.FindFirstObjectByType<PlayerController>();
        var previousStorage = manager.Storage;
        var directory = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Temp", "SharkSaveChecks", Guid.NewGuid().ToString("N"));
        var file = Path.Combine(directory, "quickSave.json");
        manager.Storage = new FileSaveStorage(directory);
        Check(!(bool)loading.GetValue(game), "Start with no scene loading.");
        try {
            loading.SetValue(game, true);
            Check(!(bool)quickSave.Invoke(player, null), "Quick save must be refused while a scene is loading.");
            await UniTask.NextFrame();
            Check(!File.Exists(file), "No save may be written while a scene is loading.");
            loading.SetValue(game, false);
            Check((bool)quickSave.Invoke(player, null), "Quick save must run once loading is over.");
            await UniTask.NextFrame();
            Check(File.Exists(file), "Quick save must write the file.");
            return "PASS: F5 quick save is refused during scene loading and works otherwise.";
        } finally {
            loading.SetValue(game, false);
            manager.Storage = previousStorage;
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    public static async Task<string> Run() {
        Check(Application.isPlaying, "Run in Play Mode.");
        var manager = SharkSaveManager.Instance;
        var game = LifetimeScope.Find<AppLifetimeScope>().Container.Resolve<GameService>();
        var previousStorage = manager.Storage;
        var directory = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Temp", "SharkSaveChecks", Guid.NewGuid().ToString("N"));
        manager.Storage = new FileSaveStorage(directory);
        try {
            if (SceneManager.GetActiveScene().name != "MainMenu") {
                game.ReturnToMainMenu();
                await WaitScene(manager, "MainMenu");
            }
            game.StartNewGame("Episode(01)");
            await WaitScene(manager, "Episode(01)");

            var player = Object.FindFirstObjectByType<PlayerController>();
            player.transform.position += new Vector3(1.5f, -0.5f, 0);
            player.Health.TakeDamage(1);
            player.Inventory.AddCoin(7);
            var drop = Object.FindObjectsByType<DropObject>(FindObjectsSortMode.None)
                .First(d => d.GetComponent<SaveableEntity>() != null);
            var dropId = drop.GetComponent<SaveableEntity>().UniqueId;
            int added = player.Inventory.AddItem(drop.Collect(player));
            drop.OnItemsCollected(added);
            Check(added > 0 && drop.GetComponent<SaveableEntity>().IsRemoved, "Collecting the key must remove its entity.");
            var chest = Object.FindFirstObjectByType<Chest>();
            var chestId = chest.GetComponent<SaveableEntity>().UniqueId;
            if (!chest.IsOpen) typeof(Chest).GetMethod("OpenChest", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(chest, null);
            Check(chest.IsOpen, "Chest must open.");

            var position = (Vector2)player.transform.position;
            int health = player.Health.Health, coin = player.Inventory.Coin;
            var items = string.Join(",", player.Inventory.CaptureInventory().Select(i => i.item + "x" + i.quantity));
            var saved = await manager.SaveAsync();
            Check(saved.Success, "Quick save failed: " + saved.ErrorMessage);
            Check(File.Exists(Path.Combine(directory, "quickSave.json")), "Save file must be written to the temp folder.");

            string Verify(string step) {
                var p = Object.FindFirstObjectByType<PlayerController>();
                var c = Object.FindObjectsByType<Chest>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .First(x => x.GetComponent<SaveableEntity>().UniqueId == chestId);
                var key = Object.FindObjectsByType<SaveableEntity>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .FirstOrDefault(e => e.UniqueId == dropId);
                var now = string.Join(",", p.Inventory.CaptureInventory().Select(i => i.item + "x" + i.quantity));
                Check(Vector2.Distance(p.transform.position, position) < 0.01f, $"{step}: position {p.transform.position} != {position}");
                Check(p.Health.Health == health && p.Inventory.Coin == coin && now == items,
                    $"{step}: health/coin/items {p.Health.Health}/{p.Inventory.Coin}/{now} != {health}/{coin}/{items}");
                Check(c.IsOpen, $"{step}: chest must stay open.");
                Check(key == null || (key.IsRemoved && !key.gameObject.activeSelf), $"{step}: collected key came back.");
                return step;
            }

            game.ReturnToMainMenu();
            await WaitScene(manager, "MainMenu");
            var resumed = await game.ContinueGameAsync();
            Check(resumed.Success, "Continue failed: " + resumed.ErrorMessage);
            await WaitScene(manager, "Episode(01)");
            Verify("continue");

            Object.FindFirstObjectByType<PlayerController>().Inventory.AddCoin(100);
            await game.RestartGameAsync();
            await WaitScene(manager, "Episode(01)");
            Verify("restart");
            return $"PASS: save -> main menu -> continue and restart restore position {position}, health {health}, coin {coin}, items [{items}], open chest, removed key.";
        } finally {
            manager.Storage = previousStorage;
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }
}
