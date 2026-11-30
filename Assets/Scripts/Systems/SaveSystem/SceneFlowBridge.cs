using System;
using SharkSave;
using UnityEngine.SceneManagement;
using VContainer.Unity;

// Connects one scene's SharkSave startup to GameService's scene state.
public sealed class SceneFlowBridge : IInitializable, IDisposable {
    private readonly Scene _scene;
    private readonly GameService _game;
    private readonly SharkSaveManager _saves;
    private bool _initialized;
    private Result _earlyResult;

    public SceneFlowBridge(Scene scene, GameService game, SharkSaveManager saves) {
        _scene = scene;
        _game = game;
        _saves = saves;
        // Subscribe at build time: the scene may restore before entry points initialize.
        _saves.SceneRestored += OnSceneRestored;
    }

    public void Initialize() {
        _game.BeginScene(_scene);
        _initialized = true;
        if (_earlyResult != null) _game.CompleteScene(_scene, _earlyResult);
    }

    private void OnSceneRestored(Scene scene, Result result) {
        if (scene != _scene) return;
        if (_initialized) _game.CompleteScene(scene, result);
        else _earlyResult = result;
    }

    public void Dispose() {
        if (_saves != null) _saves.SceneRestored -= OnSceneRestored;
    }
}
