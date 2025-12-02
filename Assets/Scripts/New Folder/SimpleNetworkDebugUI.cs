using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

public class SimpleNetworkDebugUI : MonoBehaviour
{
    [Header("Connection Settings")]
    public string address = "127.0.0.1"; // for local testing, client connects here
    public ushort port = 7777;

    private UnityTransport transport;

    void Awake()
    {
        if (NetworkManager.Singleton == null)
        {
            Debug.LogError("[SimpleNetworkDebugUI] No NetworkManager in scene!");
            return;
        }

        transport = NetworkManager.Singleton.NetworkConfig.NetworkTransport as UnityTransport;
        if (transport == null)
        {
            Debug.LogError("[SimpleNetworkDebugUI] No UnityTransport found on NetworkManager.");
        }

        // Log basic lifecycle events
        NetworkManager.Singleton.OnServerStarted += OnServerStarted;
        NetworkManager.Singleton.OnClientConnectedCallback += OnClientConnected;
        NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;
    }

    private void SetConnectionData()
    {
        if (transport == null) return;

        transport.ConnectionData.Address = address;
        transport.ConnectionData.Port = port;

        Debug.Log($"[SimpleNetworkDebugUI] SetConnectionData -> address={address}, port={port}");
    }

    public void StartHost()
    {
        if (NetworkManager.Singleton == null)
        {
            Debug.LogError("[SimpleNetworkDebugUI] StartHost() but NetworkManager.Singleton is null!");
            return;
        }

        SetConnectionData();
        bool result = NetworkManager.Singleton.StartHost();
        Debug.Log("[SimpleNetworkDebugUI] StartHost() called, result = " + result);
    }

    public void StartClient()
    {
        if (NetworkManager.Singleton == null)
        {
            Debug.LogError("[SimpleNetworkDebugUI] StartClient() but NetworkManager.Singleton is null!");
            return;
        }

        SetConnectionData();
        bool result = NetworkManager.Singleton.StartClient();
        Debug.Log("[SimpleNetworkDebugUI] StartClient() called, result = " + result);
    }

    public void StopAll()
    {
        if (NetworkManager.Singleton == null)
        {
            Debug.LogError("[SimpleNetworkDebugUI] StopAll() but NetworkManager.Singleton is null!");
            return;
        }

        Debug.Log("[SimpleNetworkDebugUI] Shutdown called");
        NetworkManager.Singleton.Shutdown();
    }

    private void OnServerStarted()
    {
        Debug.Log("[SimpleNetworkDebugUI] Server started (Host is listening). IsServer=" 
                  + NetworkManager.Singleton.IsServer 
                  + " IsHost=" + NetworkManager.Singleton.IsHost);
    }

    private void OnClientConnected(ulong clientId)
    {
        Debug.Log("[SimpleNetworkDebugUI] Client CONNECTED: clientId=" + clientId +
                  " IsServer=" + NetworkManager.Singleton.IsServer +
                  " IsClient=" + NetworkManager.Singleton.IsClient);
    }

    private void OnClientDisconnected(ulong clientId)
    {
        Debug.Log("[SimpleNetworkDebugUI] Client DISCONNECTED: clientId=" + clientId);
    }
}
