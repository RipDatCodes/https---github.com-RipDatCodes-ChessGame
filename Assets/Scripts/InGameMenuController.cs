using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

public class InGameMenuController : MonoBehaviour
{
    [Header("Scene Settings")]
    [SerializeField] private string mainMenuSceneName = "MainMenu";

    [Header("UI References")]
    [SerializeField] private GameObject pauseMenuPanel;

    private void Start()
    {
        // Make sure the pause menu starts hidden
        if (pauseMenuPanel != null)
        {
            pauseMenuPanel.SetActive(false);
        }
        else
        {
            Debug.LogWarning("[InGameMenu] PauseMenuPanel is not assigned in the Inspector.");
        }
    }

    private void Update()
    {
        // Press Esc to toggle the pause menu
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            TogglePauseMenu();
        }
    }

    public void TogglePauseMenu()
    {
        if (pauseMenuPanel == null)
        {
            Debug.LogWarning("[InGameMenu] Cannot toggle pause menu; pauseMenuPanel is null.");
            return;
        }

        bool newActive = !pauseMenuPanel.activeSelf;
        pauseMenuPanel.SetActive(newActive);

        Debug.Log("[InGameMenu] Pause menu " + (newActive ? "opened" : "closed"));
    }

    // Called by your "Back to Main Menu" button
    public void BackToMainMenu()
    {
        Debug.Log("[InGameMenu] BackToMainMenu pressed.");

        // 1) Cleanly stop Netcode if it's running (Host or Client)
        if (NetworkManager.Singleton != null)
        {
            if (NetworkManager.Singleton.IsListening)
            {
                Debug.Log("[InGameMenu] NetworkManager is listening, calling Shutdown().");
                NetworkManager.Singleton.Shutdown();
            }
        }

        // 2) Load the Main Menu scene
        Debug.Log($"[InGameMenu] Loading scene: {mainMenuSceneName}");
        SceneManager.LoadScene(mainMenuSceneName);
    }
}
