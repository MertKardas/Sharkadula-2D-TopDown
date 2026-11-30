using SharkSave;
using UnityEngine;
using VContainer;
using VContainer.Unity;

public sealed class AppLifetimeScope : LifetimeScope {
    [SerializeField] private AudioConfiguration audioConfiguration;
    [SerializeField] private SharkSaveManager saveManager;
    protected override void Configure(IContainerBuilder builder) {
        builder.RegisterInstance(audioConfiguration);
        builder.Register<InputService>(Lifetime.Singleton);
        builder.Register<ItemCatalog>(Lifetime.Singleton);
        builder.RegisterComponent(saveManager);
        builder.RegisterEntryPoint<AudioService>().AsSelf().WithParameter(transform);
        builder.Register<GameService>(Lifetime.Singleton);
        builder.RegisterBuildCallback(container => {
            saveManager.Validator = new SharkadulaSaveValidator(container.Resolve<ItemCatalog>());
            container.Resolve<GameService>();
        });
    }
}
