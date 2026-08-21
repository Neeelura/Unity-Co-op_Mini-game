using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

public class NetworkBoot : MonoBehaviour
{
    public NetworkManager networkManager;
    public UnityTransport transport;

    public string ip = "127.0.0.1";
    public ushort port = 7777;

    void Start()
    {
        transport.SetConnectionData(ip, port, ip);

#if UNITY_SERVER
        if (!networkManager.StartServer())
            Debug.LogError("[NetworkBoot] 启动服务端失败");
#else
        if (!networkManager.StartClient())
            Debug.LogError("[NetworkBoot] 启动客户端失败");
#endif
    }
}
