using System;
using System.Collections;
using System.Text;
using System.Threading;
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

    private const string NetworkDelayArgument = "-networkDelayMs=";
    private const string LongNetworkDelayArgument = "--network-delay-ms=";
    private const string NetworkJitterArgument = "-networkJitterMs=";
    private const string LongNetworkJitterArgument = "--network-jitter-ms=";
    private const string NetworkDropRateArgument = "-networkDropRate=";
    private const string LongNetworkDropRateArgument = "--network-drop-rate=";

#if !UNITY_SERVER
    private const string ClientKeyArgument = "-clientKey=";
    private const string LongClientKeyArgument = "--client-key=";
    private const int AutomaticClientCount = 2;

    private string _reconnectToken;
    private Coroutine _reconnectRoutine;
    private Mutex _clientIdentityMutex;
#endif

    private void Start()
    {
        ConfigureNetworkSimulator();
        transport.SetConnectionData(ip, port, ip);

#if UNITY_SERVER
        if (!networkManager.StartServer())
            Debug.LogError("[NetworkBoot] 启动服务端失败");
#else
        _reconnectToken = ResolveReconnectToken();
        networkManager.OnClientConnectedCallback += HandleClientConnected;
        networkManager.OnClientDisconnectCallback += HandleClientDisconnected;
        StartClientConnection();
#endif
    }

    private void ConfigureNetworkSimulator()
    {
        int delay = GetCommandLineInt(NetworkDelayArgument, LongNetworkDelayArgument, 0, 2000);
        int jitter = GetCommandLineInt(NetworkJitterArgument, LongNetworkJitterArgument, 0, 1000);
        int dropRate = GetCommandLineInt(NetworkDropRateArgument, LongNetworkDropRateArgument, 0, 100);

        transport.SetDebugSimulatorParameters(delay, jitter, dropRate);
        Debug.Log($"[NetworkBoot] Network simulator: delay={delay} ms, jitter={jitter} ms, drop={dropRate}%.");
    }

    private static int GetCommandLineInt(string argumentName, string longArgumentName, int min, int max)
    {
        string value = GetCommandLineValue(argumentName, longArgumentName);
        return int.TryParse(value, out int result) ? Mathf.Clamp(result, min, max) : 0;
    }

    private static string GetCommandLineValue(string argumentName, string longArgumentName)
    {
        foreach (string argument in Environment.GetCommandLineArgs())
        {
            if (argument.StartsWith(argumentName, StringComparison.OrdinalIgnoreCase))
                return argument.Substring(argumentName.Length).Trim();

            if (argument.StartsWith(longArgumentName, StringComparison.OrdinalIgnoreCase))
                return argument.Substring(longArgumentName.Length).Trim();
        }

        return string.Empty;
    }

#if !UNITY_SERVER
    private void OnDestroy()
    {
        if (networkManager != null)
        {
            networkManager.OnClientConnectedCallback -= HandleClientConnected;
            networkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
        }

        ReleaseClientIdentity();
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

        StopReconnect();
        networkRoom.ConnectionSucceeded();
    }

    private void HandleClientDisconnected(ulong clientId)
    {
        if (networkManager.IsServer || clientId != networkManager.LocalClientId)
            return;

        string reason = networkManager.DisconnectReason;
        if (!string.IsNullOrEmpty(reason) && reason.Contains("Room is full"))
        {
            StopReconnect();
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

    private void StopReconnect()
    {
        if (_reconnectRoutine == null)
            return;

        StopCoroutine(_reconnectRoutine);
        _reconnectRoutine = null;
    }

    private IEnumerator ReconnectLoop()
    {
        networkRoom.BeginReconnecting();
        float deadline = Time.unscaledTime + ReconnectTimeoutSeconds;

        while (Time.unscaledTime < deadline)
        {
            if (networkManager.IsListening)
            {
                networkManager.Shutdown();

                while (networkManager.ShutdownInProgress)
                    yield return null;
            }

            float nextAttemptTime = Time.unscaledTime + ReconnectIntervalSeconds;
            networkManager.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(_reconnectToken);

            if (networkManager.StartClient())
            {
                while (networkManager.IsListening &&
                       !networkManager.IsConnectedClient &&
                       Time.unscaledTime < nextAttemptTime)
                {
                    yield return null;
                }

                if (networkManager.IsConnectedClient)
                    yield break;
            }

            while (Time.unscaledTime < nextAttemptTime)
                yield return null;
        }

        if (networkManager.IsListening)
            networkManager.Shutdown();

        networkRoom.ReconnectTimedOut();
        _reconnectRoutine = null;
    }

    private string ResolveReconnectToken()
    {
        string clientKey = GetCommandLineClientKey();
        if (string.IsNullOrEmpty(clientKey))
            clientKey = ClaimAutomaticClientKey();

        return $"two-player-capture:{clientKey}";
    }

    private static string GetCommandLineClientKey()
    {
        return GetCommandLineValue(ClientKeyArgument, LongClientKeyArgument);
    }

    private string ClaimAutomaticClientKey()
    {
        for (int index = 1; index <= AutomaticClientCount; index++)
        {
            Mutex mutex = new(false, $"Two_Player_Platform_Capture_Client_{index}");
            bool acquired;

            try
            {
                acquired = mutex.WaitOne(0);
            }
            catch (AbandonedMutexException)
            {
                acquired = true;
            }

            if (acquired)
            {
                _clientIdentityMutex = mutex;
                return $"local{index}";
            }

            mutex.Dispose();
        }

        // 第三个客户端仍可连接并收到服务器的房间已满提示。
        return Guid.NewGuid().ToString("N");
    }

    private void ReleaseClientIdentity()
    {
        if (_clientIdentityMutex == null)
            return;

        try
        {
            _clientIdentityMutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // 进程退出或域重载时互斥锁可能已由系统释放。
        }

        _clientIdentityMutex.Dispose();
        _clientIdentityMutex = null;
    }
#endif
}
