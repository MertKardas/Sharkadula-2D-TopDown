using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SharkSave {
    // One per scene: recreates saved dynamic objects, tracks removals and collects the scene into the session.
    [DefaultExecutionOrder(-4500), DisallowMultipleComponent, AddComponentMenu("SharkSave/Save Scene")]
    public sealed class SharkSaveScene : MonoBehaviour {
        private static readonly Dictionary<Scene, SharkSaveScene> Scenes = new();

        [SerializeField, Tooltip("Unique across the game; owns this scene's dynamic object list.")]
        private string saveId;
        [SerializeField] private SavePrefabRegistry prefabRegistry;

        private readonly Dictionary<string, SaveableEntity> _dynamic = new(StringComparer.Ordinal);
        // Removal decisions outlive destroyed objects until a collect succeeds; value = was dynamic.
        private readonly Dictionary<string, bool> _removed = new(StringComparer.Ordinal);
        private IPrefabProvider _prefabProvider;
        private IObjectInstantiator _instantiator;
        private string _initializationError;
        private Scene _scene;

        public static SharkSaveScene For(Scene scene) => Scenes.TryGetValue(scene, out var saveScene) ? saveScene : null;

        public string SaveId => saveId;
        public bool IsReady { get; private set; }
        public string SceneName => _scene.name;

        public IPrefabProvider PrefabProvider {
            get => _prefabProvider ?? prefabRegistry;
            set => _prefabProvider = value;
        }

        public IObjectInstantiator Instantiator {
            get => _instantiator ?? DefaultObjectInstantiator.Instance;
            set => _instantiator = value;
        }

        private void Awake() {
            _scene = gameObject.scene;
            if (Scenes.TryGetValue(_scene, out var other) && other != null && other != this) {
                ReportInitializationError($"Scene '{_scene.name}' has more than one SharkSaveScene.");
                return;
            }
            Scenes[_scene] = this;
            try {
                if (string.IsNullOrWhiteSpace(saveId)) throw new InvalidOperationException("SharkSaveScene needs a save ID.");
                SpawnSaved();
            } catch (Exception error) {
                ReportInitializationError("Dynamic object creation failed: " + error.Message);
            }
        }

        private void Start() => CompleteStartupAsync().Forget();

        private void OnDestroy() {
            if (For(_scene) == this) Scenes.Remove(_scene);
        }

        // Entities restore in Start; validate once every Start of the first frame has run.
        private async UniTaskVoid CompleteStartupAsync() {
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            if (this == null || !_scene.isLoaded) return;
            var result = ValidateStartup();
            IsReady = result.Success;
            SharkSaveManager.Instance.NotifySceneRestored(_scene, result);
        }

        public void ReportInitializationError(string message) {
            _initializationError ??= message;
            Debug.LogError(message, this);
        }

        internal EntityRecord GetRecord(string id) => SharkSaveManager.Instance.GetRecord(id);

        public SaveableEntity Spawn(string prefabId, Vector3 position, Quaternion rotation) {
            RequireAuthority();
            return Create(prefabId, Guid.NewGuid().ToString(), position, rotation);
        }

        // Clients get spawns and removals from the network, not from SharkSave.
        private static void RequireAuthority() {
            if (!SharkSaveManager.Instance.IsAuthority())
                throw new InvalidOperationException("Only the save authority (single player or host) can spawn or remove saveable objects.");
        }

        private SaveableEntity Create(string prefabId, string id, Vector3 position, Quaternion rotation) {
            var prefab = PrefabProvider?.GetPrefab(prefabId);
            if (prefab == null || prefab.GetComponent<SaveableEntity>() == null)
                throw new ArgumentException($"Unknown prefab '{prefabId}' or it has no SaveableEntity.");
            var obj = Instantiator.Instantiate(prefab, position, rotation, _scene);
            var entity = obj.GetComponent<SaveableEntity>();
            try {
                entity.InitializeDynamic(prefabId, id);
                Track(entity);
                return entity;
            } catch {
                obj.SetActive(false);
                Destroy(obj);
                throw;
            }
        }

        internal void Track(SaveableEntity entity) {
            if (entity.gameObject.scene != _scene || !entity.IsDynamic || entity.IsGlobal || entity.UniqueId == saveId)
                throw new InvalidOperationException("Invalid dynamic entity identity or scene.");
            if (_dynamic.TryGetValue(entity.UniqueId, out var existing) && !ReferenceEquals(existing, entity))
                throw new InvalidOperationException("Duplicate dynamic save ID: " + entity.UniqueId);
            if (_removed.ContainsKey(entity.UniqueId)) throw new InvalidOperationException("Cannot recreate a removed entity before collect.");
            var previous = GetRecord(entity.UniqueId);
            if (previous != null && (previous.Removed || previous.PrefabId != entity.PrefabId))
                throw new InvalidOperationException("The dynamic identity conflicts with an existing record.");
            _dynamic[entity.UniqueId] = entity;
        }

        private bool Tracks(SaveableEntity entity) =>
            _dynamic.TryGetValue(entity.UniqueId, out var tracked) && ReferenceEquals(entity, tracked);

        internal void MarkRemoved(SaveableEntity entity) {
            RequireAuthority();
            if (this == null || entity.gameObject.scene != _scene) throw new InvalidOperationException("The entity does not belong to this scene.");
            if (entity.IsGlobal) throw new InvalidOperationException("A global entity cannot be removed.");
            if (entity.IsDynamic && !Tracks(entity)) throw new InvalidOperationException("The dynamic entity is not tracked by its scene.");
            _removed[entity.UniqueId] = entity.IsDynamic;
        }

        private void SpawnSaved() {
            var record = GetRecord(saveId);
            if (record == null) return;
            if (record.Removed || !record.Components.TryGetValue(EntityRecord.SceneMembershipKey, out var membership)
                || membership is not JObject { } list || list["dynamicIds"] is not JArray ids)
                throw new InvalidOperationException("Invalid scene record.");
            var existing = new Dictionary<string, SaveableEntity>(StringComparer.Ordinal);
            foreach (var entity in SceneEntities())
                if (!existing.TryAdd(entity.UniqueId, entity)) throw new InvalidOperationException("Duplicate save ID: " + entity.UniqueId);
            foreach (var id in ids.Select(token => (string)token)) {
                var item = GetRecord(id);
                if (item == null || item.Removed || string.IsNullOrEmpty(item.PrefabId))
                    throw new InvalidOperationException("Missing dynamic object record: " + id);
                if (existing.TryGetValue(id, out var entity)) {
                    if (!entity.IsDynamic || entity.PrefabId != item.PrefabId)
                        throw new InvalidOperationException("Dynamic identity conflicts with a scene object: " + id);
                    Track(entity);
                    continue;
                }
                Create(item.PrefabId, id, item.SpawnPosition, item.SpawnRotation);
            }
        }

        private IEnumerable<SaveableEntity> SceneEntities() =>
            _scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<SaveableEntity>(true));

        private SaveableEntity[] GetEntities() {
            foreach (var component in _scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true)))
                if (component != null && (component is ISavable || MemberSavable.HasMembers(component.GetType()))
                    && component.GetComponent<SaveableEntity>() == null)
                    throw new InvalidOperationException($"'{component.name}' has saved state but no SaveableEntity.");
            var entities = SceneEntities().ToArray();
            var ids = new HashSet<string>(StringComparer.Ordinal) { saveId };
            foreach (var entity in entities) {
                if (string.IsNullOrWhiteSpace(entity.UniqueId) || !ids.Add(entity.UniqueId))
                    throw new InvalidOperationException($"Missing or duplicate save ID on '{entity.name}'.");
                entity.GetSavables();
            }
            return entities;
        }

        private Result ValidateStartup() {
            try {
                if (_initializationError != null) return Result.Fail(_initializationError);
                // Non-authority peers restore nothing; networked copies of one prefab may share an ID there.
                if (!SharkSaveManager.Instance.IsAuthority()) return Result.Ok();
                foreach (var entity in GetEntities()) {
                    if (entity.StartupError != null) return Result.Fail($"'{entity.name}' could not restore: {entity.StartupError}");
                    if (entity.gameObject.activeInHierarchy && !entity.HasStarted && !entity.IsRemoved)
                        return Result.Fail($"'{entity.name}' did not complete save initialization.");
                }
                CaptureMembership();
                return Result.Ok();
            } catch (Exception error) {
                return Result.Fail("Scene initialization failed: " + error.Message);
            }
        }

        private bool IsRemoved(string id, SaveableEntity entity) => _removed.ContainsKey(id) || (entity != null && entity.IsRemoved);

        private List<string> CaptureMembership() {
            var ids = new List<string>();
            foreach (var (id, entity) in _dynamic) {
                if (IsRemoved(id, entity)) continue;
                if (entity == null) throw new InvalidOperationException("Dynamic entity was destroyed without MarkRemoved: " + id);
                ids.Add(id);
            }
            return ids;
        }

        // Scene records to write, plus dynamic IDs to delete. Records are new objects; the session is not touched.
        internal Dictionary<string, EntityRecord> Capture(out List<string> removedDynamicIds) {
            if (this == null || !_scene.isLoaded) throw new InvalidOperationException("The scene is no longer available.");
            var updates = new Dictionary<string, EntityRecord>(StringComparer.Ordinal);
            foreach (var entity in GetEntities()) {
                if (IsRemoved(entity.UniqueId, entity)) {
                    if (!entity.IsDynamic) updates[entity.UniqueId] = new EntityRecord { Removed = true };
                    continue;
                }
                if (entity.StartupError != null) throw new InvalidOperationException(entity.StartupError);
                if (!entity.HasStarted) {
                    if (entity.gameObject.activeInHierarchy)
                        throw new InvalidOperationException($"'{entity.name}' has not completed startup.");
                    // Never enabled since load: keep what the session already knows.
                    var previous = GetRecord(entity.UniqueId);
                    if (previous != null) updates[entity.UniqueId] = previous;
                    else if (entity.IsDynamic) throw new InvalidOperationException($"Dynamic object '{entity.name}' has not initialized.");
                    continue;
                }
                if (entity.IsDynamic && !Tracks(entity))
                    throw new InvalidOperationException($"Dynamic object '{entity.name}' is not tracked.");
                var record = new EntityRecord { Global = entity.IsGlobal, PrefabId = entity.PrefabId };
                if (entity.IsDynamic) {
                    record.SpawnPosition = entity.transform.position;
                    record.SpawnRotation = entity.transform.rotation;
                }
                foreach (var savable in entity.GetSavables())
                    record.Components[savable.SaveKey] = SaveSerializer.ToToken(savable.CaptureState());
                updates[entity.UniqueId] = record;
            }
            foreach (var (id, dynamic) in _removed)
                if (!dynamic) updates[id] = new EntityRecord { Removed = true };
            var sceneRecord = new EntityRecord();
            sceneRecord.Components[EntityRecord.SceneMembershipKey] = new JObject { ["dynamicIds"] = new JArray(CaptureMembership()) };
            updates[saveId] = sceneRecord;
            removedDynamicIds = _removed.Where(pair => pair.Value).Select(pair => pair.Key).ToList();
            return updates;
        }

        // Forget removals that the committed capture included; later removals wait for the next collect.
        internal void CompleteCollect(IEnumerable<string> capturedRemovals) {
            if (this == null) return;
            foreach (var id in capturedRemovals) {
                _removed.Remove(id);
                _dynamic.Remove(id);
            }
        }

        // Snapshot taken with Capture, passed back to CompleteCollect.
        internal List<string> RemovalKeys() => _removed.Keys.ToList();

        private void OnValidate() {
            if (string.IsNullOrWhiteSpace(saveId)) saveId = Guid.NewGuid().ToString();
        }
    }
}
