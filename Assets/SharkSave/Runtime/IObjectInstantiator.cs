using UnityEngine;
using UnityEngine.SceneManagement;

namespace SharkSave {
    // Replace to create dynamic objects through a DI container or a pool.
    public interface IObjectInstantiator {
        GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation, Scene scene);
    }

    internal sealed class DefaultObjectInstantiator : IObjectInstantiator {
        public static readonly DefaultObjectInstantiator Instance = new();

        public GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation, Scene scene) {
            var obj = Object.Instantiate(prefab, position, rotation);
            if (obj.scene != scene) SceneManager.MoveGameObjectToScene(obj, scene);
            return obj;
        }
    }
}
