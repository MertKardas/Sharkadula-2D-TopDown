using VContainer;
using UnityEngine;
using SharkSave;

public class Door : InteractableBase
{
    private AudioService _audio;
    private GameService _game;

    [Inject]
    public void Construct(AudioService audio, GameService game) {
        _audio = audio;
        _game = game;
    }


    [Header("Door Audio")]
    [SerializeField] private AudioData _lockedDoorAudio;
    [SerializeField] private AudioData _unlockDoorAudio;
    [SerializeField] private AudioData _openDoorAudio;
    [SerializeField] private GameObject _highlightObject;
    [SerializeField] private ItemData _keyItem;
    private string _keyItemId => _keyItem != null ? _keyItem.ID : string.Empty;

    [Save("isLocked")] private bool _isLocked = true;

    public override bool CanInteract => base.CanInteract;

    public override void Interact(PlayerController player)
    {
        if (!_isLocked)
        {
            if(_openDoorAudio != null)
                _audio.PlaySound3D(_openDoorAudio, transform.position);
            _game.EndGame();
            return;
        }

        // Kapı kilitli - anahtar kontrolü yap
        if (player.Inventory.HasItem(_keyItemId, 1))
        {
            if(_unlockDoorAudio != null)
                _audio.PlaySound3D(_unlockDoorAudio, transform.position);
            Unlock();
            player.Inventory.RemoveItem(_keyItemId, 1);
        }
        else
        {
            if(_lockedDoorAudio != null)
                _audio.PlaySound3D(_lockedDoorAudio, transform.position);
        }
    }
    protected override void OnRangeChanged(bool inRange)   
    {
        _highlightObject.SetActive(inRange);
    }
    public void Unlock() => _isLocked = false;
    public void Lock() => _isLocked = true;
}
