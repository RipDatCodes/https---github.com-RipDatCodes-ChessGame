using UnityEngine;
using TMPro;

public class TurnIndicatorUI : MonoBehaviour
{
    [Header("UI Labels")]
    public TMP_Text whiteTurnText;
    public TMP_Text blackTurnText;

    [Header("Colors")]
    public Color activeColor = Color.white;
    public Color inactiveColor = Color.gray;
    
    private void Start()
    {
        // 🔍 LOG WHAT WE SEE WHEN CHESS SCENE STARTS
        Debug.Log($"[TurnIndicatorUI] At Start: White='{PlayerNames.WhiteName}', Black='{PlayerNames.BlackName}'");

        if (whiteTurnText != null)
            whiteTurnText.text = PlayerNames.WhiteName ?? "Player (White)";

        if (blackTurnText != null)
            blackTurnText.text = PlayerNames.BlackName ?? "Player (Black)";
    }
    private void Update()
    {
        if (TurnManager.Instance == null) return;

        bool whitesTurn = TurnManager.Instance.IsWhitesTurn();

        if (whitesTurn)
        {
            SetActivePlayer(whiteTurnText, blackTurnText);
        }
        else
        {
            SetActivePlayer(blackTurnText, whiteTurnText);
        }
    }

    private void SetActivePlayer(TMP_Text activeText, TMP_Text inactiveText)
    {
        if (activeText != null)
        {
            activeText.color = activeColor;
            activeText.fontStyle = FontStyles.Bold;
        }

        if (inactiveText != null)
        {
            inactiveText.color = inactiveColor;
            inactiveText.fontStyle = FontStyles.Normal;
        }
    }
}
