using UnityEngine;

public class ClickToMoveOld : MonoBehaviour
{
    private ChessPiece selectedPiece;
    private PieceHighlight selectedHighlight;
    private Camera cam;

    void Start()
    {
        cam = Camera.main;
    }

    void Update()
    {
        if (Input.GetMouseButtonDown(0))
        {
            HandleClick();
        }
    }

    void HandleClick()
    {
        Vector3 mouseWorldPos = cam.ScreenToWorldPoint(Input.mousePosition);
        Vector2 mousePos2D = new Vector2(mouseWorldPos.x, mouseWorldPos.y);

        RaycastHit2D hit = Physics2D.Raycast(mousePos2D, Vector2.zero);

        if (hit.collider == null)
        {
            return;
        }

        // Did we click a piece?
        ChessPiece clickedPiece = hit.collider.GetComponent<ChessPiece>();
        if (clickedPiece != null)
        {
            // Unhighlight previous selection
            if (selectedHighlight != null)
            {
                selectedHighlight.Unhighlight();
            }

            // Select new piece
            selectedPiece = clickedPiece;
            selectedHighlight = selectedPiece.GetComponent<PieceHighlight>();
            if (selectedHighlight != null)
            {
                selectedHighlight.Highlight();
            }

            Debug.Log("Selected piece: " + selectedPiece.name);
            return;
        }

        // If we clicked a tile while a piece is selected
        if (selectedPiece != null && hit.collider.gameObject.name.StartsWith("Tile_"))
        {
            MoveSelectedPieceToTile(hit.collider.gameObject);

            // Unhighlight after moving
            if (selectedHighlight != null)
            {
                selectedHighlight.Unhighlight();
            }

            selectedPiece = null;
            selectedHighlight = null;
        }
    }

    void MoveSelectedPieceToTile(GameObject tile)
    {
        Vector3 tilePos = tile.transform.position;
        tilePos.z = selectedPiece.transform.position.z;

        selectedPiece.transform.position = tilePos;

        Debug.Log("Moved piece to: " + tile.name);
    }
}
