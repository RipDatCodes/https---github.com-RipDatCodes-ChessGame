using UnityEngine;
using TMPro;

public enum PieceType
{
    Pawn,
    Rook,
    Knight,
    Bishop,
    Queen,
    King
}

public enum PieceColor
{
    White,
    Black
}

public class ChessPiece : MonoBehaviour
{
    public PieceType type;
    public PieceColor color;
    public bool hasMoved = false;

    private TextMeshPro label;

    void Start()
    {
        label = GetComponentInChildren<TextMeshPro>();

        if (label != null)
        {
            label.text = type.ToString();
        }
    }
}
