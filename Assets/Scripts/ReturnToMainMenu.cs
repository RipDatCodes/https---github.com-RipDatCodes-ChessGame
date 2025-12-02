using UnityEngine;
using UnityEngine.SceneManagement;   // Needed to change scenes

public class ReturnToMainMenu : MonoBehaviour
{
    // This is called by Unity when you click on this object
    // (as long as it has a Collider2D and is visible to the camera)
    private void OnMouseDown()
    {
        // Make sure this matches the EXACT name of your main menu scene
        SceneManager.LoadScene("MainMenu");
    }
}
