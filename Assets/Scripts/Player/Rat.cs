using UnityEngine;
using UnityEngine.SceneManagement;

public class Rat : MonoBehaviour
{
    public void Kill() {
        Debug.Log("Player Died");
        // TODO: Add Animation
        if (GameUI.Instance != null) { GameUI.Instance.ShowCaught(); return; }   // capture screen (Retry / Main menu)
        SceneManager.LoadScene(SceneManager.GetActiveScene().name); // Reload the current scene
    }

    public void Win() {
        Debug.Log("Player Won!");
        // TODO: Move to next scene
        if (GameUI.Instance != null) { GameUI.Instance.ShowEscaped(); return; }  // escape screen (New lab / Main menu)
        SceneManager.LoadScene(SceneManager.GetActiveScene().name); // TEMP: Reload the current scene
    }
}
