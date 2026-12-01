using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SharkSave {
    [DefaultExecutionOrder(-4000), DisallowMultipleComponent, AddComponentMenu("SharkSave/Saveable Entity")]
    public sealed class SaveableEntity : MonoBehaviour {
        [SerializeField] private string uniqueId;
        [SerializeField, Tooltip("Shared by every scene that contains this ID (e.g. the player). Cannot be removed or spawned.")]
        private bool isGlobal;
        private ISavable[] _savables;

        public string UniqueId => uniqueId;
        public bool IsGlobal => isGlobal;
        public string PrefabId { get; private set; }
        public bool IsDynamic => !string.IsNullOrEmpty(PrefabId);
        public bool IsRemoved { get; private set; }
        public bool HasStarted { get; private set; }
        public string StartupError { get; private set; }

        private void OnEnable() {
            if (IsRemoved) gameObject.SetActive(false);
        }

        // Savables on this GameObject in component order: ISavable components and components with [Save] members.
        // Children belong to their own entity.
        public IReadOnlyList<ISavable> GetSavables() {
            if (_savables != null) return _savables;
            var found = new List<ISavable>();
            foreach (var component in GetComponents<MonoBehaviour>()) {
                if (component == null) continue;
                var members = MemberSavable.For(component);
                if (component is ISavable savable) {
                    if (members != null)
                        throw new InvalidOperationException($"{component.GetType().Name} implements ISavable and has [Save] members; use one of them.");
                    found.Add(savable);
                } else if (members != null) found.Add(members);
            }
            var savables = found.ToArray();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var savable in savables)
                if (string.IsNullOrEmpty(savable.SaveKey) || !keys.Add(savable.SaveKey))
                    throw new InvalidOperationException($"'{name}' has a missing or duplicate save key '{savable.SaveKey}'.");
            return _savables = savables;
        }

        private void Start() {
            try {
                var scene = SharkSaveScene.For(gameObject.scene)
                            ?? throw new InvalidOperationException("The scene has no SharkSaveScene.");
                var savables = GetSavables();
                var record = scene.GetRecord(UniqueId);
                if (record is { Removed: true }) {
                    IsRemoved = true;
                    HasStarted = true;
                    gameObject.SetActive(false);
                    return;
                }
                if (record != null) {
                    if ((record.PrefabId ?? "") != (PrefabId ?? ""))
                        throw new InvalidOperationException("Saved entity origin does not match: " + UniqueId);
                    foreach (var savable in savables)
                        if (record.Components.TryGetValue(savable.SaveKey, out var token))
                            savable.RestoreState(SaveSerializer.FromToken(token, savable.StateType));
                    foreach (var key in record.Components.Keys)
                        if (savables.All(savable => savable.SaveKey != key))
                            Debug.LogWarning($"'{name}' ({UniqueId}) has no component for saved key '{key}'; it is dropped on the next save.", this);
                }
                HasStarted = true;
            } catch (Exception error) {
                StartupError = error.Message;
                Debug.LogError($"Could not initialize saveable '{name}' ({UniqueId}): {StartupError}", this);
                gameObject.SetActive(false);
            }
        }

        public void MarkRemoved() {
            if (IsRemoved) return;
            if (IsGlobal) throw new InvalidOperationException($"Global entity '{name}' cannot be removed.");
            var scene = SharkSaveScene.For(gameObject.scene) ?? throw new InvalidOperationException("The scene has no SharkSaveScene.");
            scene.MarkRemoved(this);
            IsRemoved = true;
            gameObject.SetActive(false);
        }

        public void SetUniqueId(string id) {
            if (HasStarted) throw new InvalidOperationException("Cannot change a started saveable's identity.");
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("An entity ID is required.", nameof(id));
            uniqueId = id;
        }

        public void InitializeDynamic(string prefabId, string id) {
            if (string.IsNullOrWhiteSpace(prefabId)) throw new ArgumentException("A prefab ID is required.", nameof(prefabId));
            if (IsGlobal) throw new InvalidOperationException("A global entity cannot be dynamic.");
            if (IsDynamic) throw new InvalidOperationException("A dynamic identity can only be assigned once.");
            SetUniqueId(id);
            PrefabId = prefabId;
        }

        public void GenerateNewId() => SetUniqueId(Guid.NewGuid().ToString());

        private void OnValidate() {
#if UNITY_EDITOR
            // Prefabs carry no ID; each scene instance gets its own (see SharkSaveEditorTools).
            if (UnityEditor.PrefabUtility.IsPartOfPrefabAsset(this)
                || UnityEditor.SceneManagement.EditorSceneManager.IsPreviewSceneObject(this)) return;
#endif
            if (!string.IsNullOrEmpty(uniqueId)) return;
            uniqueId = Guid.NewGuid().ToString();
#if UNITY_EDITOR
            UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(this);
#endif
        }
    }
}
