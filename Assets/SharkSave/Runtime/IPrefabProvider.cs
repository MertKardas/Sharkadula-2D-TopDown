using UnityEngine;

namespace SharkSave {
    public interface IPrefabProvider {
        GameObject GetPrefab(string prefabId);
    }
}
