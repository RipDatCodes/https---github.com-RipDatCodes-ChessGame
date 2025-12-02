using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;   // for TMP_InputField
using Unity.Netcode;   // ⬅️ NEW for Netcode
using Unity.Netcode.Transports.UTP;  // add this at the top of the file too

public class MainMenuController : MonoBehaviour
{
    // These can be assigned via Inspector, but are optional now
    public TMP_InputField whiteNameInput;
    public TMP_InputField blackNameInput;
    public TMP_InputField addressInput;


    public void PlayGame()
    {
        // 1) Prefer the Inspector references if they exist
        TMP_InputField whiteField = whiteNameInput;
        TMP_InputField blackField = blackNameInput;

        // 2) If they're still null, try to find them by name in the scene
        if (whiteField == null)
        {
            GameObject whiteObj = GameObject.Find("WhiteNameInput");
            if (whiteObj != null)
                whiteField = whiteObj.GetComponent<TMP_InputField>();
        }

        if (blackField == null)
        {
            GameObject blackObj = GameObject.Find("BlackNameInput");
            if (blackObj != null)
                blackField = blackObj.GetComponent<TMP_InputField>();
        }

        // 3) Default names
        string whiteName = "Player (White)";
        string blackName = "Player (Black)";

        // 4) Use whatever we ended up with
        if (whiteField != null && !string.IsNullOrWhiteSpace(whiteField.text))
            whiteName = whiteField.text;

        if (blackField != null && !string.IsNullOrWhiteSpace(blackField.text))
            blackName = blackField.text;

        // 5) Store them for the chess scene
        PlayerNames.WhiteName = whiteName;
        PlayerNames.BlackName = blackName;

        Debug.Log($"[MainMenuController] Final names going into ChessScene: White='{whiteName}', Black='{blackName}' " +
                  $"(whiteField={(whiteField != null ? whiteField.name : "null")}, blackField={(blackField != null ? blackField.name : "null")})");

        // 6) Load the chess scene
        SceneManager.LoadScene("ChessScene"); // make sure this matches your chess scene name exactly
    }
    public void HostGame()
    {
        // 1) Get names from the TMP input fields (same logic as PlayGame)
        TMP_InputField whiteField = whiteNameInput;
        TMP_InputField blackField = blackNameInput;

        string whiteName = "Player (White)";
        string blackName = "Player (Black)";

        if (whiteField != null && !string.IsNullOrWhiteSpace(whiteField.text))
            whiteName = whiteField.text;

        if (blackField != null && !string.IsNullOrWhiteSpace(blackField.text))
            blackName = blackField.text;

        PlayerNames.WhiteName = whiteName;
        PlayerNames.BlackName = blackName;

        Debug.Log($"[MainMenuController] HOST: Using names White='{whiteName}', Black='{blackName}'");

        // 2) Make sure we have a NetworkManager
        if (NetworkManager.Singleton == null)
        {
            Debug.LogError("[MainMenuController] Cannot start Host: NetworkManager.Singleton is NULL. " +
                        "Make sure there is a NetworkManager in this scene.");
            return;
        }
        var transport = GetTransport();
        if (transport == null)
            return;

        // Host listens on all interfaces on port 7777
        transport.SetConnectionData("0.0.0.0", 7777);

        // 3) Try to start hosting
        bool started = NetworkManager.Singleton.StartHost();
        if (!started)
        {
            Debug.LogError("[MainMenuController] Failed to start Host.");
            return;
        }

        Debug.Log("[MainMenuController] Host started successfully. Loading ChessScene via Netcode...");

        // 4) Use Netcode's scene manager so clients follow scene changes
        NetworkManager.Singleton.SceneManager.LoadScene("ChessScene", LoadSceneMode.Single);
    }
    public void JoinGame()
    {
        // Make sure NetworkManager exists
        if (NetworkManager.Singleton == null)
        {
            Debug.LogError("[MainMenuController] Cannot start Client: NetworkManager.Singleton is NULL.");
            return;
        }
        var transport = GetTransport();
        if (transport == null)
            return;

        // Read address from the AddressInput field (or default to localhost)
        string address = "127.0.0.1";
        if (addressInput != null && !string.IsNullOrWhiteSpace(addressInput.text))
        {
            address = addressInput.text.Trim();
        }

        Debug.Log($"[MainMenuController] Client will try to connect to {address}:7777");
        transport.SetConnectionData(address, 7777);

        // Try starting as a client
        bool started = NetworkManager.Singleton.StartClient();
        if (!started)
        {
            Debug.LogError("[MainMenuController] Failed to start Client.");
            return;
        }

        Debug.Log("[MainMenuController] Client started. Waiting to connect to Host...");
        // Note: When the client connects, Netcode will auto-sync the scene to match the Host.
    }
    private UnityTransport GetTransport()
    {
        if (NetworkManager.Singleton == null)
        {
            Debug.LogError("[MainMenuController] NetworkManager.Singleton is NULL.");
            return null;
        }

        var transport = NetworkManager.Singleton.NetworkConfig.NetworkTransport as UnityTransport;
        if (transport == null)
        {
            Debug.LogError("[MainMenuController] NetworkConfig.Transport is not UnityTransport.");
        }
        return transport;
    }

    public void QuitGame()
    {
        Application.Quit();
    }
}
