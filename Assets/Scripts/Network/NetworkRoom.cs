using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 管理房间连接、Player1/Player2 槽位分配以及网络玩家的注册和移除
/// </summary>
public class NetworkRoom : MonoBehaviour
{
    public NetworkManager networkManager;
    public MatchController matchController;

    [Header("Player Prefabs")]
    public NetworkObject player1Prefab;
    public NetworkObject player2Prefab;

    [Header("Spawn Points")]
    public Transform player1SpawnPoint;
    public Transform player2SpawnPoint;

    private readonly Dictionary<ulong, PlayerSlot> _slots = new();

    private void Awake()
    {
        // 连接审批由服务器决定是否接纳客户端以及使用哪个玩家预制体
        networkManager.NetworkConfig.ConnectionApproval = true;
        networkManager.ConnectionApprovalCallback += ApproveConnection;

        networkManager.OnClientConnectedCallback += HandleConnected;
        networkManager.OnClientDisconnectCallback += HandleDisconnected;
    }

    private void OnDestroy()
    {
        if (networkManager == null)
            return;

        networkManager.ConnectionApprovalCallback -= ApproveConnection;
        networkManager.OnClientConnectedCallback -= HandleConnected;
        networkManager.OnClientDisconnectCallback -= HandleDisconnected;
    }

    private void ApproveConnection(
        NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        PlayerSlot slot = GetFreeSlot();
        bool approved = slot != PlayerSlot.None;

        if (approved)
        {
            _slots.Add(request.ClientNetworkId, slot);

            // NGO 会按审批结果直接在对应出生点创建玩家对象
            Transform spawnPoint = GetSpawnPoint(slot);
            response.PlayerPrefabHash = GetPlayerPrefab(slot).PrefabIdHash;
            response.Position = spawnPoint.position;
            response.Rotation = spawnPoint.rotation;
        }

        response.Approved = approved;
        response.CreatePlayerObject = approved;
        response.Pending = false;
        response.Reason = approved ? string.Empty : "Room is full.";
    }

    private void HandleConnected(ulong clientId)
    {
        if (!networkManager.IsServer)
            return;

        PlayerSlot slot = _slots[clientId];
        Transform spawnPoint = GetSpawnPoint(slot);
        NetworkObject playerObject = networkManager.ConnectedClients[clientId].PlayerObject;
        NetworkPlayer networkPlayer = playerObject.GetComponent<NetworkPlayer>();

        // 网络对象创建完成后，再交给比赛模块登记运行时玩家
        networkPlayer.ConfigureServer(slot, spawnPoint);
        matchController.RegisterPlayer(networkPlayer.Player);
    }

    private PlayerSlot GetFreeSlot()
    {
        // 首个客户端成为 Player1，第二个成为 Player2
        if (!_slots.ContainsValue(PlayerSlot.Player1))
            return PlayerSlot.Player1;

        if (!_slots.ContainsValue(PlayerSlot.Player2))
            return PlayerSlot.Player2;

        return PlayerSlot.None;
    }

    private void HandleDisconnected(ulong clientId)
    {
        if (!networkManager.IsServer)
            return;

        if (_slots.TryGetValue(clientId, out PlayerSlot slot))
        {
            matchController.UnregisterPlayer(slot);
            _slots.Remove(clientId);
        }
    }

    private NetworkObject GetPlayerPrefab(PlayerSlot slot)
    {
        return slot == PlayerSlot.Player1 ? player1Prefab : player2Prefab;
    }

    private Transform GetSpawnPoint(PlayerSlot slot)
    {
        return slot == PlayerSlot.Player1 ? player1SpawnPoint : player2SpawnPoint;
    }
}