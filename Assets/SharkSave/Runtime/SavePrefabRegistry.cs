using System;
using System.Collections.Generic;
using UnityEngine;

namespace SharkSave {
    [CreateAssetMenu(menuName = "SharkSave/Prefab Registry")]
    public sealed class SavePrefabRegistry : ScriptableObject, IPrefabProvider {
        [Serializable]
        public sealed class Entry {
            public string id;
            public GameObject prefab;
        }

        [SerializeField] private List<Entry> entries = new();

        public GameObject GetPrefab(string prefabId) {
            foreach (var entry in entries)
                if (entry != null && entry.id == prefabId) return entry.prefab;
            return null;
        }
    }
}
