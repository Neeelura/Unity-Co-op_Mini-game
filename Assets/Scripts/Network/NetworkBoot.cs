using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

/// <summary>
/// 配置本地网络地址，并根据构建类型自动启动服务器或客户端
/// </summary>
using System;
using System.Collections;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

/// <summary>
/// 配置本地网络地址，并根据构建类型自动启动服务器或客户端。
/// 客户端断线后使用固定 token 尝试恢复原玩家槽位。
/// </summary>
public class NetworkBoot : MonoBehaviour
{
    public NetworkManager networkManager;
    public UnityTransport transport;
    public NetworkRoom networkRoom;

    public string ip = "127.0.0.1";
    public ushort port = 7777;

    private const float ReconnectTimeoutSeconds = 60f;
    private const float ReconnectIntervalSeconds = 2f;

    private string _reconnectToken;
    private Coroutine _reconnectRoutine;

    private void Start()
    {
        transport.SetConnectionData(ip, port, ip);

#if UNITY_SERVER
        if (!networkManager.StartServer())
            Debug.LogError("[NetworkBoot] 启动服务端失败");
#else
        _reconnectToken = Guid.NewGuid().ToString("N");
        networkManager.OnClientConnectedCallback += HandleClientConnected;
        networkManager.OnClientDisconnectCallback += HandleClientDisconnected;
        StartClientConnection();
#endif
    }

#if !UNITY_SERVER
    private void OnDestroy()
    {
        if (networkManager == null)
            return;

        networkManager.OnClientConnectedCallback -= HandleClientConnected;
        networkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
    }

    private void StartClientConnection()
    {
        networkRoom.BeginConnecting();
        networkManager.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(_reconnectToken);

        if (!networkManager.StartClient())
            StartReconnect();
    }

    private void HandleClientConnected(ulong clientId)
    {
        if (networkManager.IsServer || clientId != networkManager.LocalClientId)
            return;

        if (_reconnectRoutine != null)
        {
            StopCoroutine(_reconnectRoutine);
            _reconnectRoutine = null;
        }

        networkRoom.ConnectionSucceeded();
    }

    private void HandleClientDisconnected(ulong clientId)
    {
        if (networkManager.IsServer || clientId != networkManager.LocalClientId)
            return;

        string reason = networkManager.DisconnectReason;
        if (!string.IsNullOrEmpty(reason) && reason.Contains("Room is full"))
        {
            networkRoom.ConnectionFailed(reason);
            return;
        }

        StartReconnect();
    }

    private void StartReconnect()
    {
        if (_reconnectRoutine == null)
            _reconnectRoutine = StartCoroutine(ReconnectLoop());
    }

    private IEnumerator ReconnectLoop()
    {
        networkRoom.BeginReconnecting();
        float deadline = Time.unscaledTime + ReconnectTimeoutSeconds;

        while (Time.unscaledTime < deadline)
        {
            if (networkManager.IsListening)
                networkManager.Shutdown();

            yield return new WaitForSecondsRealtime(ReconnectIntervalSeconds);

            networkManager.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(_reconnectToken);
            if (networkManager.StartClient())
                yield return null;
        }

        networkRoom.ReconnectTimedOut();
        _reconnectRoutine = null;
    }
#endif
}