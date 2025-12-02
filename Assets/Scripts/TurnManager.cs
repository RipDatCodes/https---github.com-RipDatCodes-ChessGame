using UnityEngine;

public class TurnManager : MonoBehaviour
{
    // This lets other scripts easily access the TurnManager:
    // TurnManager.Instance
    public static TurnManager Instance { get; private set; }

    public enum PlayerTurn
    {
        White,
        Black
    }

    // Starts as White's turn
    public PlayerTurn CurrentTurn { get; private set; } = PlayerTurn.White;

    private void Awake()
    {
        // Simple singleton pattern so there's only one TurnManager
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    // Call this after a successful move to switch turns
    public void EndTurn()
    {
        if (CurrentTurn == PlayerTurn.White)
        {
            CurrentTurn = PlayerTurn.Black;
        }
        else
        {
            CurrentTurn = PlayerTurn.White;
        }
    }

    // Helper functions for readability in other scripts
    public bool IsWhitesTurn()
    {
        return CurrentTurn == PlayerTurn.White;
    }

    public bool IsBlacksTurn()
    {
        return CurrentTurn == PlayerTurn.Black;
    }
}
