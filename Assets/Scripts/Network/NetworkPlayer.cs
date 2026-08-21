using Unity.Netcode;
using UnityEngine;

public class NetworkPlayer : NetworkBehaviour
{
    private readonly NetworkVariable<PlayerSlot> _slot = new(PlayerSlot.None);

    private PlayerController _controller;
    private PlayerInputReader _inputReader;
    private Rigidbody2D _body;

    public PlayerSlot Slot => _slot.Value;
    public PlayerController Controller => _controller;

    private void Awake()
    {
        _controller = GetComponent<PlayerController>();
        _inputReader = GetComponent<PlayerInputReader>();
        _body = GetComponent<Rigidbody2D>();
    }

    public override void OnNetworkSpawn()
    {
        _slot.OnValueChanged += HandleSlotChanged;

        _inputReader.enabled = false;
        _controller.enabled = false;
        _body.simulated = false;

        HandleSlotChanged(PlayerSlot.None, _slot.Value);
    }

    public void ConfigureServer(PlayerSlot slot, Transform spawnPoint)
    {
        if (!IsServer)
            return;

        _slot.Value = slot;
        _controller.Configure(slot, spawnPoint);

        _body.simulated = true;
        _controller.enabled = true;
    }

    public override void OnNetworkDespawn()
    {
        _slot.OnValueChanged -= HandleSlotChanged;
    }

    private void HandleSlotChanged(PlayerSlot previous, PlayerSlot current)
    {
        if (current == PlayerSlot.None)
            return;

        _controller.playerSlot = current;
        gameObject.name = current.ToString();

        Debug.Log($"[NetworkPlayer] Client {OwnerClientId} assigned to {current}.");
    }
}
