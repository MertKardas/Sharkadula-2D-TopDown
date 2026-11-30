using Cysharp.Threading.Tasks;
using SharkSave;
using UnityEngine;
using UnityEngine.UI;
using VContainer;

public class UIManager : MonoBehaviour {
    [SerializeField] private string firstLevel;
    [SerializeField] private Button resumeGameButton;
    [SerializeField] private Button firstSelectedButton;
    private GameService _game;
    private SharkSaveManager _saves;
    private bool _started;

    [Inject]
    public void Construct(GameService game, SharkSaveManager saves) {
        _game = game;
        _saves = saves;
    }

    private void OnEnable() {
        resumeGameButton.interactable = false;
        RefreshResumeAsync().Forget();
        if (_started) UISelection.Select(gameObject, firstSelectedButton);
    }

    private async UniTaskVoid RefreshResumeAsync() {
        var result = await _saves.ListAsync();
        if (!result.Success) Debug.LogError(result.ErrorMessage);
        if (this != null) resumeGameButton.interactable = result.Success && result.Value.Count > 0;
    }

    private void Start() {
        _started = true;
        UISelection.Select(gameObject, firstSelectedButton);
    }

    public void LoadNewgameScene() { _game.StartNewGame(firstLevel); }

    public void ResumeGame() => ResumeGameAsync().Forget();

    private async UniTaskVoid ResumeGameAsync() {
        var result = await _game.ContinueGameAsync();
        if (!result.Success) Debug.LogError("Failed to load save: " + result.ErrorMessage);
    }

    public void QuitGame() { _game.QuitGame(); }

    public void OpenURL(string url) {
        try {
            Application.OpenURL(url);
        } catch (System.Exception e) {
            Debug.LogError("Failed to open URL: " + e.Message);
        }
    }
}
