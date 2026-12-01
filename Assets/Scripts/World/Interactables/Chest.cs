using VContainer;
using UnityEngine;
using SharkSave;

public class Chest : InteractableBase
{
    private AudioService _audio;

    [Inject]
    public void Construct(AudioService audio) {
        _audio = audio;
    }

    [SerializeField] private int _gold = 100;
    [SerializeField] private AudioData _openSound;
    [SerializeField] private string _openAnimationTrigger = "isOpen";
    [SerializeField] private string _interactableAnimationBool = "isInteractable";

    private Animator _animator;
    [Save("isOpen")] private bool _isOpen;

    public int Gold => _gold;
    public bool IsOpen => _isOpen;

    public override bool CanInteract => base.CanInteract && !_isOpen;

    private void Awake()
    {
        _animator = GetComponent<Animator>();
    }

    // SaveableEntity restores _isOpen before Start.
    private void Start()
    {
        if (_isOpen && _animator != null)
        {
            _animator.Play("Chest_Open", -1, 1f);
        }
    }

    protected override void OnRangeChanged(bool inRange)
    {
        if (_animator != null)
        {
            _animator.SetBool(_interactableAnimationBool, inRange);
        }
    }

    public override void Interact(PlayerController player)
    {
        if (!CanInteract) return;

        int goldReceived = OpenChest();
        player.Inventory.AddCoin(goldReceived);
    }

    private int OpenChest()
    {
        _isOpen = true;

        if (_animator != null)
        {
            _animator.SetTrigger(_openAnimationTrigger);
        }

        if (_openSound != null)
        {
            _audio.PlaySound(_openSound);
        }

        return _gold;
    }
}
