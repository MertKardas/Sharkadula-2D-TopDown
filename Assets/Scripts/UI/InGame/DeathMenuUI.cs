using Cysharp.Threading.Tasks;
using SharkSave;
using VContainer;
using UnityEngine;
using UnityEngine.UI;

public class DeathMenuUI : MonoBehaviour
{
    private GameService _game;
    private SharkSaveManager _saves;

    [Inject]
    public void Construct(GameService game, SharkSaveManager saves) {
        _game = game;
        _saves = saves;
    }

    [SerializeField] private Button restartButton;

    private void OnEnable() {
        if (restartButton == null) return;
        restartButton.gameObject.SetActive(false);
        RefreshRestartAsync().Forget();
    }

    private async UniTaskVoid RefreshRestartAsync() {
        var result = await _saves.ListAsync();
        if (!result.Success) Debug.LogError(result.ErrorMessage);
        if (this != null && isActiveAndEnabled) restartButton.gameObject.SetActive(result.Success && result.Value.Count > 0);
    }

    public void RestartLevel()
    {
        _game.RestartGameAsync().Forget();
    }
    public void ReturnToMainMenu()
    {
        _game.ReturnToMainMenu();
    }
    public void QuitGame() { _game.QuitGame(); }

}

