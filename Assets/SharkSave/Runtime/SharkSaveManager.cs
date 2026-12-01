using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SharkSave {
    // Central entry point: owns the in-memory session and the storage, and saves/loads the active scene.
    [DefaultExecutionOrder(-6000), AddComponentMenu("SharkSave/Save Manager")]
    public sealed class SharkSaveManager : MonoBehaviour {
        private static SharkSaveManager _instance;

        [SerializeField] private string folderName = "SaveData";
        [SerializeField] private string defaultSlot = "quickSave";
        [SerializeField] private string displayName = "Quick Save";
        [SerializeField] private bool prettyPrint = true;
        [SerializeField] private bool dontDestroyOnLoad = true;

        // In-memory save: replaced only by a validated (and, for SaveAsync, written) candidate.
        private SaveData _current;
        private ISaveStorage _storage;
        private bool _operationRunning;
        private bool _sceneChangePending;

        public static SharkSaveManager Instance {
            get {
                if (_instance != null) return _instance;
                Debug.LogWarning("No SharkSaveManager in the scene; creating one with default settings.");
                return new GameObject(nameof(SharkSaveManager)).AddComponent<SharkSaveManager>();
            }
        }

        public ISaveStorage Storage {
            get => _storage ??= new FileSaveStorage(Path.Combine(Application.persistentDataPath, folderName));
            set => _storage = value;
        }

        public ISaveValidator Validator { get; set; }
        // Only the authority saves, loads and restores. Single player: always. NGO: e.g. () => NetworkManager.Singleton.IsServer.
        public Func<bool> IsAuthority { get; set; } = () => true;
        // Scene check for the saved resume scene; replace for scenes outside the build list.
        public Func<string, bool> SceneExists { get; set; } = Application.CanStreamedLevelBeLoaded;
        public RestoreReason RestoreReason { get; private set; }
        public SaveData Current => _current;
        public string ResumeScene => _current?.ResumeScene;
        public bool HasSession => _current != null;
        public bool IsBusy => _operationRunning || _sceneChangePending;

        public event Action<Result> Saved;
        public event Action<Result> Loaded;
        public event Action<Scene, Result> SceneRestored;

        private void Awake() {
            if (_instance != null && _instance != this) {
                Debug.LogWarning("A second SharkSaveManager was destroyed.", this);
                Destroy(this);
                return;
            }
            _instance = this;
            if (dontDestroyOnLoad && transform.parent == null) DontDestroyOnLoad(gameObject);
        }

        private void OnDestroy() {
            if (_instance == this) _instance = null;
        }

        internal EntityRecord GetRecord(string id) =>
            IsAuthority() && id != null && _current != null && _current.Objects.TryGetValue(id, out var record) ? record : null;

        internal void NotifySceneRestored(Scene scene, Result result) {
            _sceneChangePending = false;
            RestoreReason = RestoreReason.None;
            if (!result.Success) Debug.LogError($"Scene '{scene.name}' could not restore: {result.ErrorMessage}");
            SceneRestored?.Invoke(scene, result);
        }

        private Result Validate(SaveData data) {
            var result = StructuralValidator.Validate(data, SceneExists);
            return result.Success && Validator != null ? Validator.Validate(data) : result;
        }

        // Null when allowed; otherwise why the session cannot change now.
        private string BusyReason() {
            if (!IsAuthority()) return "Only the save authority (single player or host) can save or load.";
            if (IsBusy) return "A save, load or scene change is already running.";
            var scene = SharkSaveScene.For(SceneManager.GetActiveScene());
            return scene != null && !scene.IsReady ? "The scene has not completed save initialization." : null;
        }

        // The session plus the active scene's capture, as a new copy; the session itself is not touched.
        private SaveData Candidate(out SharkSaveScene scene, out List<string> removals) {
            scene = SharkSaveScene.For(SceneManager.GetActiveScene());
            if (scene == null) throw new InvalidOperationException("The active scene has no SharkSaveScene.");
            if (!scene.IsReady) throw new InvalidOperationException("The scene has not completed save initialization.");
            removals = scene.RemovalKeys();
            var updates = scene.Capture(out var removedIds);
            var candidate = _current?.ShallowCopy() ?? new SaveData();
            candidate.ResumeScene = scene.SceneName;
            foreach (var id in removedIds) candidate.Objects.Remove(id);
            foreach (var (id, record) in updates) candidate.Objects[id] = record;
            return candidate;
        }

        public Result Collect() {
            var busy = BusyReason();
            if (busy != null) return Result.Fail(busy);
            try {
                var candidate = Candidate(out var scene, out var removals);
                var result = Validate(candidate);
                if (!result.Success) return result;
                _current = candidate;
                scene.CompleteCollect(removals);
                return result;
            } catch (Exception error) {
                return Result.Fail("Could not collect the scene: " + error.Message);
            }
        }

        public async UniTask<Result> SaveAsync(string slot = null) {
            var result = await SaveCoreAsync(slot ?? defaultSlot);
            Saved?.Invoke(result);
            return result;
        }

        private async UniTask<Result> SaveCoreAsync(string slot) {
            var busy = BusyReason();
            if (busy != null) return Result.Fail(busy);
            _operationRunning = true;
            try {
                var candidate = Candidate(out var scene, out var removals);
                var result = Validate(candidate);
                if (!result.Success) return result;
                var file = new SaveFile {
                    FormatVersion = SaveFile.CurrentFormatVersion,
                    Metadata = new SaveMetadata { Slot = slot, DisplayName = displayName, GameVersion = Application.version, SavedAtUtc = DateTime.UtcNow },
                    Data = candidate
                };
                result = await Storage.WriteAsync(slot, SaveSerializer.Serialize(file, prettyPrint));
                if (!result.Success) return result;
                _current = candidate;
                scene.CompleteCollect(removals);
                return Result.Ok();
            } catch (Exception error) {
                return Result.Fail("Could not save the game: " + error.Message);
            } finally {
                _operationRunning = false;
            }
        }

        public async UniTask<Result> LoadAsync(string slot = null) {
            var result = await LoadCoreAsync(slot ?? defaultSlot);
            Loaded?.Invoke(result);
            return result;
        }

        private async UniTask<Result> LoadCoreAsync(string slot) {
            var busy = BusyReason();
            if (busy != null) return Result.Fail(busy);
            _operationRunning = true;
            try {
                var file = await ReadAsync(slot);
                if (!file.Success) return file;
                var result = Validate(file.Value.Data);
                if (!result.Success) return result;
                _current = file.Value.Data;
                RestoreReason = RestoreReason.LoadedGame;
                return Result.Ok();
            } catch (Exception error) {
                return Result.Fail("Could not load the game: " + error.Message);
            } finally {
                _operationRunning = false;
            }
        }

        private async UniTask<Result<SaveFile>> ReadAsync(string slot) {
            var json = await Storage.ReadAsync(slot);
            if (!json.Success) return Result<SaveFile>.Fail(json.ErrorMessage);
            var file = SaveSerializer.Deserialize(json.Value);
            if (file.Success && file.Value.Metadata.Slot != slot)
                return Result<SaveFile>.Fail($"Save file '{slot}' belongs to slot '{file.Value.Metadata.Slot}'.");
            return file;
        }

        public async UniTask<Result> LoadAndOpenAsync(string slot = null) {
            var result = await LoadAsync(slot);
            return result.Success ? await OpenSceneAsync(ResumeScene) : result;
        }

        public Result CollectForSceneChange() {
            var result = Collect();
            if (result.Success) RestoreReason = RestoreReason.SceneTransition;
            return result;
        }

        public async UniTask<Result> ChangeSceneAsync(string sceneName) {
            if (string.IsNullOrEmpty(sceneName) || !SceneExists(sceneName)) return Result.Fail($"Scene '{sceneName}' is not available.");
            var result = CollectForSceneChange();
            return result.Success ? await OpenSceneAsync(sceneName) : result;
        }

        private async UniTask<Result> OpenSceneAsync(string sceneName) {
            var operation = SceneManager.LoadSceneAsync(sceneName);
            if (operation == null) {
                RestoreReason = RestoreReason.None;
                return Result.Fail($"Could not start loading scene '{sceneName}'.");
            }
            _sceneChangePending = true;
            await operation;
            // A scene without SharkSaveScene never reports SceneRestored.
            if (SharkSaveScene.For(SceneManager.GetActiveScene()) == null) {
                _sceneChangePending = false;
                RestoreReason = RestoreReason.None;
            }
            return Result.Ok();
        }

        public Result NewGame() {
            if (IsBusy) return Result.Fail("A save, load or scene change is already running.");
            _current = null;
            RestoreReason = RestoreReason.None;
            return Result.Ok();
        }

        public UniTask<Result> DeleteAsync(string slot) => Storage.DeleteAsync(slot);

        // Newest first; unreadable, wrong-version or renamed slots are skipped with a warning.
        public async UniTask<Result<IReadOnlyList<SaveMetadata>>> ListAsync() {
            try {
                var slots = await Storage.ListSlotsAsync();
                if (!slots.Success) return Result<IReadOnlyList<SaveMetadata>>.Fail(slots.ErrorMessage);
                var list = new List<SaveMetadata>();
                foreach (var slot in slots.Value) {
                    var file = await ReadAsync(slot);
                    if (file.Success) list.Add(file.Value.Metadata);
                    else Debug.LogWarning($"Skipping save '{slot}': {file.ErrorMessage}");
                }
                return Result<IReadOnlyList<SaveMetadata>>.Ok(list.OrderByDescending(meta => meta.SavedAtUtc).ToList());
            } catch (Exception error) {
                return Result<IReadOnlyList<SaveMetadata>>.Fail("Could not list saves: " + error.Message);
            }
        }
    }
}
