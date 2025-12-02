using UnityEngine;

[RequireComponent(typeof(Collider2D))]
public class Tile : MonoBehaviour
{
    private SpriteRenderer sr;

    // The real base color of this tile (light or dark)
    private Color originalColor;
    private bool hasStoredOriginalColor = false;

    [Header("Move Highlight Color")]
    public Color moveHighlightColor = Color.yellow;

    void Awake()
    {
        // Grab SpriteRenderer (parent first, then children)
        sr = GetComponent<SpriteRenderer>();
        if (sr == null)
            sr = GetComponentInChildren<SpriteRenderer>();

        if (sr == null)
        {
            Debug.LogError("Tile '" + name +
                           "' has no SpriteRenderer on itself or children!");
        }
    }

    /// <summary>
    /// Store the tile's base color ONE TIME once the board is fully colored.
    /// </summary>
    private void EnsureOriginalColorStored()
    {
        if (!hasStoredOriginalColor && sr != null)
        {
            originalColor = sr.color;   // captures real board color (#E6E6E6, etc.)
            hasStoredOriginalColor = true;
        }
    }

    // No hover highlight
    void OnMouseEnter() { }
    void OnMouseExit() { }

    /// <summary>
    /// Highlight this tile as a legal move.
    /// </summary>
    public void HighlightMove()
    {
        if (sr == null) return;

        EnsureOriginalColorStored();

        sr.color = moveHighlightColor;
    }

    /// <summary>
    /// Restore this tile to its original board color.
    /// </summary>
    public void ClearHighlight()
    {
        if (sr == null) return;

        EnsureOriginalColorStored();

        sr.color = originalColor;
    }
}
