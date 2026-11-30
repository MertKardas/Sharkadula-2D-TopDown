using SharkSave;
using UnityEngine;
using UnityEngine.SceneManagement;
using VContainer;
using VContainer.Unity;

public sealed class VContainerInstantiator : IObjectInstantiator {
    private readonly IObjectResolver _resolver;
    public VContainerInstantiator(IObjectResolver resolver) { _resolver = resolver; }

    public GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation, Scene scene) {
        // The scene resolver injects before Awake; an explicit parent avoids the persistent app scope.
        var obj = _resolver.Instantiate(prefab, position, rotation, null);
        if (obj.scene != scene) SceneManager.MoveGameObjectToScene(obj, scene);
        return obj;
    }
}
