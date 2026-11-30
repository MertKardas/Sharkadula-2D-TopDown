using System.Linq;
using SharkSave;
using UnityEngine;
using VContainer;
using VContainer.Unity;

// Runs before SharkSaveScene (-4500), so its hooks are set before saved objects are recreated.
[DefaultExecutionOrder(-5000)]
public sealed class SceneLifetimeScope : LifetimeScope {
    protected override void Configure(IContainerBuilder builder) {
        builder.RegisterEntryPoint<SceneFlowBridge>().WithParameter(gameObject.scene);
        builder.RegisterBuildCallback(container => {
            var saveScene = GetComponent<SharkSaveScene>();
            saveScene.Instantiator = new VContainerInstantiator(container);
            saveScene.PrefabProvider = new ItemCatalogPrefabProvider(container.Resolve<ItemCatalog>());
        });
        autoInjectGameObjects = gameObject.scene.GetRootGameObjects()
            .Where(root => root != gameObject).ToList();
    }
}
