using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

/// <summary>
/// 配置本地网络地址，并根据构建类型自动启动服务器或客户端
/// </summary>
public class NetworkBoot : MonoBehaviour
{
    public NetworkManager networkManager;
    public UnityTransport transport;
    public NetworkRoom networkRoom;

    public string ip = "127.0.0.1";
    public ushort port = 7777;

    void Start()
    {
        transport.SetConnectionData(ip, port, ip);

        // 专用服务器构建启动服务端，普通构建和编辑器启动客户端
#if UNITY_SERVER
        if (!networkManager.StartServer())
            Debug.LogError("[NetworkBoot] 启动服务端失败");
#else
        networkRoom.BeginConnecting();

        if (!networkManager.StartClient())
        {
            networkRoom.ConnectionStartFailed();
            Debug.LogError("[NetworkBoot] 启动客户端失败");
        }
#endif
    }
}