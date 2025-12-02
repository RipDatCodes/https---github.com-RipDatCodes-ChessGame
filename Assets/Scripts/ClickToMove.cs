using System.Collections.Generic;
using UnityEngine;
using TMPro;
using Unity.Netcode;



public partial class ClickToMove : NetworkBehaviour
{
    private ChessPiece selectedPiece;
    private PieceHighlight selectedHighlight;
    private Camera cam;

    // ========== En passant tracking ==========
    // The pawn that just moved two squares and can be captured en passant
    private ChessPiece enPassantVulnerablePawn = null;

    // The board position (grid x,y) of the square the pawn "jumped over"
    private Vector2Int enPassantTargetPos;

    // Simple flag so we can quickly check if an en passant capture is even on the table
    private bool enPassantAvailable = false;

    // Tiles currently highlighted as legal move targets
    private List<Tile> highlightedTiles = new List<Tile>();

    // Where to place captured pieces (optional)
    public Transform capturedWhiteArea;
    public Transform capturedBlackArea;
    private int whiteCapturedCount = 0;
    private int blackCapturedCount = 0;

    // Stop input after checkmate/stalemate
    private bool gameOver = false;

    void Start()
    {
        cam = Camera.main;
    }

    void Update()
    {
        if (gameOver)
            return;

        if (Input.GetMouseButtonDown(0))
        {
            HandleClick();
        }
    }
    // ============================
    // Multiplayer helpers
    // ============================
    [ServerRpc(RequireOwnership = false)]
    private void RequestMoveServerRpc(ulong pieceNetworkId, int targetX, int targetY, ServerRpcParams rpcParams = default)
    {
        // This should only ever run on the server/host.
        if (!IsServer)
        {
            Debug.LogWarning("[ServerRpc] RequestMoveServerRpc called, but this instance is not the server.");
            return;
        }

        ulong senderClientId = rpcParams.Receive.SenderClientId;

        Debug.Log($"[Server] Got move request from client {senderClientId} " +
                $"for piece NetId={pieceNetworkId} to ({targetX}, {targetY})");

        // If the game is already over, ignore any move requests.
        if (gameOver)
        {
            Debug.Log("[Server] Ignoring move request because the game is over.");
            return;
        }

        if (TurnManager.Instance == null)
        {
            Debug.LogError("[Server] TurnManager.Instance is NULL; cannot process move.");
            return;
        }

        // ============================
        // 1) Find the NetworkObject and ChessPiece for this NetId
        // ============================
        if (!NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(pieceNetworkId, out NetworkObject netObj))
        {
            Debug.LogWarning($"[Server] No NetworkObject found with NetId={pieceNetworkId}.");
            return;
        }

        ChessPiece piece = netObj.GetComponent<ChessPiece>();
        if (piece == null)
        {
            Debug.LogWarning($"[Server] NetworkObject NetId={pieceNetworkId} has no ChessPiece component.");
            return;
        }

        // ============================
        // 2) Enforce whose turn it is
        // ============================
        PieceColor sideToMove = TurnManager.Instance.IsWhitesTurn()
            ? PieceColor.White
            : PieceColor.Black;

        if (piece.color != sideToMove)
        {
            Debug.Log($"[Server] Illegal move request: it's {sideToMove}'s turn, " +
                    $"but piece is {piece.color}. Ignoring.");
            return;
        }

        // (Optional extra hardening: enforce that White moves must come from Host,
        // and Black from a client, but not strictly required right now.)
        // ============================
        // 2b) Enforce which client controls which color
        // Host = White, Client(s) = Black
        // ============================
        bool senderIsHost = (senderClientId == NetworkManager.Singleton.LocalClientId);

        // White pieces should only be moved by the Host
        if (piece.color == PieceColor.White && !senderIsHost)
        {
            Debug.Log($"[Server] Client {senderClientId} tried to move a WHITE piece, " +
                    "but only the Host can move White. Ignoring.");
            return;
        }

        // Black pieces should only be moved by a non-Host client
        if (piece.color == PieceColor.Black && senderIsHost)
        {
            Debug.Log($"[Server] Host tried to move a BLACK piece via RPC, " +
                    "but Black is controlled by a client. Ignoring.");
            return;
        }

        // ============================
        // 3) Find the target tile GameObject at (targetX, targetY)
        // ============================
        Tile[] allTiles = FindObjectsByType<Tile>(FindObjectsSortMode.None);
        GameObject targetObj = null;

        foreach (Tile tile in allTiles)
        {
            Vector3 pos = tile.transform.position;
            int x = Mathf.RoundToInt(pos.x);
            int y = Mathf.RoundToInt(pos.y);

            if (x == targetX && y == targetY)
            {
                targetObj = tile.gameObject;
                break;
            }
        }

        if (targetObj == null)
        {
            Debug.LogWarning($"[Server] No tile found at ({targetX}, {targetY}). Ignoring move request.");
            return;
        }

        // ============================
        // 4) Use existing move logic on the HOST
        // ============================
        // MoveSelectedPieceToTarget expects 'selectedPiece' to be set.
        selectedPiece = piece;

        bool moved = MoveSelectedPieceToTarget(targetObj);

        if (!moved)
        {
            Debug.Log("[Server] MoveSelectedPieceToTarget returned false. Illegal or failed move.");
            // Clear the selectedPiece so we don't leave stale state around.
            selectedPiece = null;
            return;
        }

        // If we got here, the move succeeded on the Host.

        // Clear server-side selection / highlights (if any)
        if (selectedHighlight != null)
        {
            selectedHighlight.Unhighlight();
            selectedHighlight = null;
        }

        ClearMoveHighlights();
        selectedPiece = null;

        // ============================
        // 5) Advance the turn and evaluate game state on the HOST
        // ============================
        TurnManager.Instance.EndTurn();
        EvaluateGameStateForCurrentTurn();

        // No need to manually sync transforms here:
        // - Your pieces have NetworkObject + NetworkTransform
        // - So the piece's new position on the Host will replicate to all clients automatically.
    }



    // Is Netcode actually running (host or client active)?
    private bool IsNetworkGame()
    {
        return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
    }

    // Which color does THIS local instance control?
    // - Host = White
    // - Client = Black
    private PieceColor GetLocalSide()
    {
        // Default for offline play: can control both sides (we'll check IsNetworkGame before using this)
        PieceColor side = PieceColor.White;

        if (NetworkManager.Singleton != null)
        {
            if (NetworkManager.Singleton.IsHost)
            {
                side = PieceColor.White;
            }
            else if (NetworkManager.Singleton.IsClient)
            {
                side = PieceColor.Black;
            }
        }

        return side;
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

        // First, check if we clicked a piece
        ChessPiece clickedPiece = hit.collider.GetComponent<ChessPiece>();

        if (clickedPiece != null)
        {
            // ==============================
            // CASE 1: We already have a selected piece
            // ==============================
            if (selectedPiece != null)
            {
                // Same color → re-select / switch piece (respecting turn)
                if (clickedPiece.color == selectedPiece.color)
                {
                    if (TurnManager.Instance != null)
                    {
                        if (TurnManager.Instance.IsWhitesTurn() && clickedPiece.color != PieceColor.White)
                            return;
                        if (TurnManager.Instance.IsBlacksTurn() && clickedPiece.color != PieceColor.Black)
                            return;
                    }

                    if (selectedHighlight != null)
                        selectedHighlight.Unhighlight();

                    ClearMoveHighlights();

                    selectedPiece = clickedPiece;
                    selectedHighlight = selectedPiece.GetComponent<PieceHighlight>();
                    if (selectedHighlight != null)
                        selectedHighlight.Highlight();

                    ShowMoveHighlightsForSelectedPiece();

                    Debug.Log("Selected piece: " + selectedPiece.name);
                    return;
                }
                else
                {
                    // Different color → attempt capture with the currently selected piece
                    // Different color → attempt capture with the currently selected piece
                    bool moved = TryMoveSelectedPiece(clickedPiece.gameObject);

                    // If the move was illegal OR (for Client) the server hasn't processed yet,
                    // do nothing else.
                    if (!moved)
                        return;

                    // Clear selection + highlights after successful capture (Host/offline only)
                    if (selectedHighlight != null)
                        selectedHighlight.Unhighlight();

                    ClearMoveHighlights();

                    selectedPiece = null;
                    selectedHighlight = null;

                    // Only the Host or offline game should advance turns here
                    if (TurnManager.Instance != null && (!IsNetworkGame() || NetworkManager.Singleton.IsHost))
                    {
                        TurnManager.Instance.EndTurn();
                        EvaluateGameStateForCurrentTurn();
                    }

                    return;

                }
            }

            // ==============================
            // CASE 2: No piece selected yet → try to select this piece
            // ==============================
            if (TurnManager.Instance == null)
            {
                Debug.LogError("TurnManager instance not found in scene!");
                return;
            }

            // If we are in a network game:
            // - Host can only control White
            // - Client can only control Black
            if (IsNetworkGame())
            {
                PieceColor localSide = GetLocalSide();

                // If this piece is NOT our color, ignore the click
                if (clickedPiece.color != localSide)
                {
                    // Optional debug:
                    // Debug.Log($"Ignoring click on {clickedPiece.color} piece; local side is {localSide}");
                    return;
                }
            }

            // Only allow selecting a piece whose color matches the current turn
            if (TurnManager.Instance.IsWhitesTurn() && clickedPiece.color != PieceColor.White)
                return;

            if (TurnManager.Instance.IsBlacksTurn() && clickedPiece.color != PieceColor.Black)
                return;

            if (selectedHighlight != null)
                selectedHighlight.Unhighlight();

            ClearMoveHighlights();

            selectedPiece = clickedPiece;
            selectedHighlight = selectedPiece.GetComponent<PieceHighlight>();
            if (selectedHighlight != null)
                selectedHighlight.Highlight();

            ShowMoveHighlightsForSelectedPiece();

            Debug.Log("Selected piece: " + selectedPiece.name);
            return;
        }

        // =========================================
        // If we didn't click a piece, maybe we clicked a TILE
        // =========================================
        if (selectedPiece != null && hit.collider.gameObject.name.StartsWith("Tile_"))
        {
            bool moved = TryMoveSelectedPiece(hit.collider.gameObject);

            // If the move was illegal OR (for Client) the server hasn't processed yet,
            // do nothing else.
            if (!moved)
                return;

            // If the move was successful, clear highlight + selection (Host/offline)
            if (selectedHighlight != null)
                selectedHighlight.Unhighlight();

            ClearMoveHighlights();

            selectedPiece = null;
            selectedHighlight = null;

            // Only Host or offline should drive turns here
            if (TurnManager.Instance != null && (!IsNetworkGame() || NetworkManager.Singleton.IsHost))
            {
                TurnManager.Instance.EndTurn();
                EvaluateGameStateForCurrentTurn();
            }
        }
    }

    bool MoveSelectedPieceToTarget(GameObject targetObj)
    {
        if (selectedPiece == null)
        {
            Debug.LogWarning("MoveSelectedPieceToTarget called with no selectedPiece!");
            return false;
        }

        // Compute from/to positions once
        Vector3 from = selectedPiece.transform.position;
        Vector3 to = targetObj.transform.position;

        int fromX = Mathf.RoundToInt(from.x);
        int fromY = Mathf.RoundToInt(from.y);
        int destX = Mathf.RoundToInt(to.x);
        int destY = Mathf.RoundToInt(to.y);

        // 1) Check piece movement rules (how the piece moves)
        if (!IsLegalMove(selectedPiece, targetObj))
        {
            Debug.Log("Illegal move for " + selectedPiece.type +
                      " from " + selectedPiece.transform.position + " to " + targetObj.name);
            return false;
        }

        // 2) Enforce king safety: do NOT allow a move that would leave our own king in check
        if (WouldLeaveOwnKingInCheck(selectedPiece, targetObj))
        {
            Debug.Log("Move would leave " + selectedPiece.color + " king in check. Move not allowed.");
            return false;
        }

        Vector3 targetPos = to;

        // ==============================
        // EN PASSANT SPECIAL CAPTURE
        // ==============================
        bool isPawn = (selectedPiece.type == PieceType.Pawn);

        if (isPawn && enPassantAvailable)
        {
            if (IsEnPassantCaptureByPawn(selectedPiece, fromX, fromY, destX, destY))
            {
                Debug.Log("Performing EN PASSANT capture!");

                // The pawn being captured is NOT on the destination square,
                // it is still sitting on its original file, one rank behind.
                ChessPiece pawnToCapture = enPassantVulnerablePawn;

                if (pawnToCapture != null)
                {
                    SendPieceToCapturedArea(pawnToCapture);
                }

                // Clear en passant so nobody else can reuse it
                enPassantAvailable = false;
                enPassantVulnerablePawn = null;
            }
        }

        // --- Normal capture: enemy piece ON the destination square ---
        ChessPiece targetPiece = GetPieceAtPosition(targetPos);

        if (targetPiece != null && targetPiece != selectedPiece)
        {
            if (targetPiece.color != selectedPiece.color)
            {
                Debug.Log("Captured " + targetPiece.type + " at " + targetPos);
                SendPieceToCapturedArea(targetPiece);
            }
            else
            {
                // Should not happen because IsLegalMove blocks same-color destinations
                Debug.LogWarning("Tried to move onto same-color piece. This should have been illegal.");
                return false;
            }
        }

        // --- Move our piece onto the target position ---
        Vector3 finalPos = targetPos;
        finalPos.z = selectedPiece.transform.position.z;

        selectedPiece.transform.position = finalPos;
        selectedPiece.hasMoved = true;
        // ===== Pawn promotion detection (Step 1: detect only) =====
        // ===== Pawn promotion (Step 2: auto-queen) =====
        // ===== Pawn promotion (auto-queen) =====
        if (selectedPiece.type == PieceType.Pawn)
        {
            int finalY = Mathf.RoundToInt(selectedPiece.transform.position.y);

            bool whitePromotes = (selectedPiece.color == PieceColor.White && finalY == 7);
            bool blackPromotes = (selectedPiece.color == PieceColor.Black && finalY == 0);

            if (whitePromotes || blackPromotes)
            {
                Debug.Log($"Pawn {selectedPiece.name} PROMOTES at y={finalY}! Auto-promoting to Queen.");

                // 1. Update the internal piece type so rules treat it as a Queen
                selectedPiece.type = PieceType.Queen;

                // 2. Rename the GameObject in the Hierarchy
                string newName = $"{selectedPiece.color}_Queen_{finalY}";
                selectedPiece.gameObject.name = newName;

                // 3. Update any visible text label on the piece (TextMeshPro)
                TMP_Text label = selectedPiece.GetComponentInChildren<TMP_Text>();
                if (label != null)
                {
                    // You can use "Q" or "Queen" depending on your style
                    label.text = "Q";
                    // or: label.text = "Queen";
                }

                // If you use UnityEngine.UI.Text instead of TMP, use this instead:
                // using UnityEngine.UI;
                // Text uiLabel = selectedPiece.GetComponentInChildren<Text>();
                // if (uiLabel != null) uiLabel.text = "Q";
            }
        }

        // ===== Castling: move the rook as well, if this was a castling move =====
        if (selectedPiece.type == PieceType.King &&
            Mathf.Abs(destX - fromX) == 2 && destY == fromY)
        {
            int dx = destX - fromX;
            int dir = (dx > 0) ? 1 : -1;   // +1 = kingside, -1 = queenside

            // On a standard 8x8:
            // - kingside rook is at file 7
            // - queenside rook is at file 0
            int rookStartX = (dir > 0) ? 7 : 0;
            int rookY = fromY;

            ChessPiece[] allPieces = FindObjectsByType<ChessPiece>(FindObjectsSortMode.None);
            ChessPiece rook = null;

            foreach (ChessPiece p in allPieces)
            {
                if (!p.gameObject.activeInHierarchy) continue;
                if (p.color != selectedPiece.color) continue;
                if (p.type != PieceType.Rook) continue;

                int px = Mathf.RoundToInt(p.transform.position.x);
                int py = Mathf.RoundToInt(p.transform.position.y);

                if (px == rookStartX && py == rookY)
                {
                    rook = p;
                    break;
                }
            }

            if (rook != null)
            {
                // Rook destination is the square NEXT to the king, on the inside:
                // - kingside: king at 6 -> rook at 5  (destX - 1)
                // - queenside: king at 2 -> rook at 3 (destX + 1)
                int rookDestX = destX - dir;

                Vector3 rookPos = rook.transform.position;
                rook.transform.position = new Vector3(rookDestX, rookY, rookPos.z);
                rook.hasMoved = true;

                Debug.Log($"Castling: moved rook for {selectedPiece.color} from ({rookStartX},{rookY}) to ({rookDestX},{rookY}).");
            }
        }


        // ========== EN PASSANT: by default, no new opportunity after this move ==========
        enPassantVulnerablePawn = null;
        enPassantAvailable = false;

        // But if THIS move was a pawn double-step, create a new en passant opportunity
        if (selectedPiece.type == PieceType.Pawn)
        {
            int dx = destX - fromX;
            int dy = destY - fromY;

            // Straight 2-square forward move (no sideways)
            if (dx == 0 && Mathf.Abs(dy) == 2)
            {
                enPassantVulnerablePawn = selectedPiece;

                // Middle square the pawn "jumped over"
                int middleY = fromY + (dy / 2);   // e.g. from 1 -> 3 gives middleY = 2
                enPassantTargetPos = new Vector2Int(fromX, middleY);
                enPassantAvailable = true;

                Debug.Log($"En passant now possible: pawn {selectedPiece.name} jumped over ({fromX},{middleY})");
            }
        }

        Debug.Log("Moved piece to: " + targetObj.name);
        return true;
    }
    private bool TryMoveSelectedPiece(GameObject targetObj)
    {
        // If we're offline or we ARE the Host,
        // just do the normal local move.
        if (!IsNetworkGame() || NetworkManager.Singleton.IsHost)
        {
            return MoveSelectedPieceToTarget(targetObj);
        }

        // If we get here, we're in a network game AND this is a Client.
        if (selectedPiece == null)
        {
            Debug.LogWarning("[Client] TryMoveSelectedPiece called but no selectedPiece.");
            return false;
        }

        // Grab the NetworkObject for the selected piece,
        // so we can tell the Host which piece we mean.
        NetworkObject netObj = selectedPiece.GetComponent<NetworkObject>();
        if (netObj == null)
        {
            Debug.LogError("[Client] Selected piece has no NetworkObject, cannot send move request.");
            return false;
        }

        // Convert target world position → board coordinates (x, y)
        Vector3 to = targetObj.transform.position;
        int destX = Mathf.RoundToInt(to.x);
        int destY = Mathf.RoundToInt(to.y);

        // Ask the Host to perform this move
        RequestMoveServerRpc(netObj.NetworkObjectId, destX, destY);

        Debug.Log($"[Client] Sent move request for piece NetId={netObj.NetworkObjectId} to ({destX}, {destY})");

        // On the client:
        // - We DO NOT move the piece locally.
        // - We DO want HandleClick to clear selection/highlights,
        //   so we return true to indicate "request sent".
        // TurnManager.EndTurn is still Host-only because of the checks in HandleClick.
        return true;
    }
    // 🔍 Evaluate CHECK / CHECKMATE / STALEMATE for the side who is now to move
    void EvaluateGameStateForCurrentTurn()
    {
        if (TurnManager.Instance == null) return;
        if (gameOver) return;

        // Whose turn is it now?
        PieceColor sideToMove = TurnManager.Instance.IsWhitesTurn()
            ? PieceColor.White
            : PieceColor.Black;

        bool inCheck = IsKingInCheck(sideToMove);
        bool hasAnyMove = HasAnyLegalMove(sideToMove);

        if (inCheck && !hasAnyMove)
        {
            Debug.Log("CHECKMATE! " + sideToMove + " has no legal moves and is in check.");
            gameOver = true;
            return;
        }

        if (!inCheck && !hasAnyMove)
        {
            Debug.Log("STALEMATE! " + sideToMove + " has no legal moves but is not in check.");
            gameOver = true;
            return;
        }

        if (inCheck && hasAnyMove)
        {
            Debug.Log("CHECK on " + sideToMove + "!");
        }
        // else: normal position, nothing special to log
    }

    // Simulate a move and see if it would leave our own king in check
    bool WouldLeaveOwnKingInCheck(ChessPiece movingPiece, GameObject targetObj)
    {
        // Save original positions
        Vector3 originalPos = movingPiece.transform.position;
        Vector3 targetPos = targetObj.transform.position;

        int fromX = Mathf.RoundToInt(originalPos.x);
        int fromY = Mathf.RoundToInt(originalPos.y);
        int destX = Mathf.RoundToInt(targetPos.x);
        int destY = Mathf.RoundToInt(targetPos.y);

        // Simulate capturing (temporarily disable any piece on the target square)
        ChessPiece capturedPiece = GetPieceAtPosition(targetPos);

        // Handle en passant in the simulation as well
        if (capturedPiece == null &&
            movingPiece.type == PieceType.Pawn &&
            IsEnPassantCaptureByPawn(movingPiece, fromX, fromY, destX, destY))
        {
            capturedPiece = enPassantVulnerablePawn;
        }

        bool capturedWasActive = false;

        if (capturedPiece != null && capturedPiece != movingPiece)
        {
            capturedWasActive = capturedPiece.gameObject.activeSelf;
            capturedPiece.gameObject.SetActive(false);  // temporarily remove from board
        }

        // Move our piece to the target position (simulation)
        movingPiece.transform.position = targetPos;

        // Check if our own king is in check after this simulated move
        bool kingInCheckAfterMove = IsKingInCheck(movingPiece.color);

        // --- Restore original state ---
        movingPiece.transform.position = originalPos;

        if (capturedPiece != null)
        {
            capturedPiece.gameObject.SetActive(capturedWasActive);
        }

        return kingInCheckAfterMove;
    }

    // Is the given side's king currently in check on the *current* board?
    bool IsKingInCheck(PieceColor side)
    {
        ChessPiece[] allPieces = FindObjectsByType<ChessPiece>(FindObjectsSortMode.None);

        // 1) Find this side's king
        ChessPiece king = null;
        foreach (ChessPiece p in allPieces)
        {
            if (!p.gameObject.activeInHierarchy) continue;
            if (p.color == side && p.type == PieceType.King)
            {
                king = p;
                break;
            }
        }

        if (king == null)
        {
            // No king found (captured?) – treat as "in check" to be safe
            return true;
        }

        GameObject kingObj = king.gameObject;

        // 2) See if ANY enemy piece has a legal move to the king's square
        foreach (ChessPiece enemy in allPieces)
        {
            if (!enemy.gameObject.activeInHierarchy) continue;
            if (enemy.color == side) continue; // skip same color

            if (IsLegalMove(enemy, kingObj))
            {
                // This enemy could capture the king -> king is in check
                return true;
            }
        }

        // No enemy could legally move to the king's square
        return false;
    }

    // Decide if a given piece can move to a given GameObject's position
    // Decide if a given piece can move to a given GameObject's position
    bool IsLegalMove(ChessPiece piece, GameObject targetObj)
    {
        // Get world positions of the piece and the target tile
        Vector3 from = piece.transform.position;
        Vector3 to = targetObj.transform.position;

        // ============================
        // 1) Check what is on the destination square
        // ============================
        ChessPiece[] allPieces = FindObjectsByType<ChessPiece>(FindObjectsSortMode.None);

        int fromX = Mathf.RoundToInt(from.x);
        int fromY = Mathf.RoundToInt(from.y);
        int destX = Mathf.RoundToInt(to.x);
        int destY = Mathf.RoundToInt(to.y);

        // Don't allow moving to the same square
        if (fromX == destX && fromY == destY)
            return false;

        ChessPiece pieceOnDest = null;

        foreach (ChessPiece other in allPieces)
        {
            if (other == piece) continue;

            Vector3 pos = other.transform.position;
            int otherX = Mathf.RoundToInt(pos.x);
            int otherY = Mathf.RoundToInt(pos.y);

            if (otherX == destX && otherY == destY)
            {
                pieceOnDest = other;
                break;
            }
        }

        // If there is a piece of the SAME COLOR on the destination square → illegal
        if (pieceOnDest != null && pieceOnDest.color == piece.color)
            return false;

        // ============================
        // 2) Piece-specific movement rules
        // ============================
        int dx = destX - fromX;
        int dy = destY - fromY;

        switch (piece.type)
        {
            case PieceType.Pawn:
            {
                int dir = (piece.color == PieceColor.White) ? 1 : -1;

                // FORWARD MOVES (no capture)
                if (dx == 0)
                {
                    // One square forward: must be empty
                    if (dy == dir)
                        return pieceOnDest == null;

                    // Two squares forward: only if pawn has NOT moved yet
                    if (dy == 2 * dir && !piece.hasMoved)
                    {
                        // Check the square in between is empty
                        int midY = fromY + dir;
                        bool midOccupied = false;

                        foreach (ChessPiece other in allPieces)
                        {
                            if (other == piece) continue;

                            Vector3 pos = other.transform.position;
                            int ox = Mathf.RoundToInt(pos.x);
                            int oy = Mathf.RoundToInt(pos.y);

                            if (ox == fromX && oy == midY)
                            {
                                midOccupied = true;
                                break;
                            }
                        }

                        // For a valid 2-step:
                        // - middle square empty
                        // - destination empty
                        return !midOccupied && pieceOnDest == null;
                    }

                    // Any other forward distance is illegal
                    return false;
                }

                // DIAGONAL CAPTURE (normal capture or en passant)
                if (Mathf.Abs(dx) == 1 && dy == dir)
                {
                    // Normal capture onto an enemy piece
                    if (pieceOnDest != null && pieceOnDest.color != piece.color)
                    {
                        return true;
                    }

                    // En passant capture onto the "jumped over" square
                    if (IsEnPassantCaptureByPawn(piece, fromX, fromY, destX, destY))
                    {
                        return true;
                    }

                    // No piece to capture and not matching the en passant pattern
                    return false;
                }

                // Anything else is illegal
                return false;
            }

            case PieceType.Rook:
            {
                // ROOK: straight only
                if (dx != 0 && dy != 0)
                    return false;

                if (!IsRookPathClear(piece, fromX, fromY, destX, destY))
                    return false;

                return true;
            }

            case PieceType.Bishop:
            {
                // BISHOP: diagonal only
                if (Mathf.Abs(dx) != Mathf.Abs(dy))
                    return false;

                if (!IsBishopPathClear(piece, fromX, fromY, destX, destY))
                    return false;

                return true;
            }

            case PieceType.Queen:
            {
                // QUEEN: rook OR bishop
                bool isStraight = (dx == 0 || dy == 0);
                bool isDiagonal = (Mathf.Abs(dx) == Mathf.Abs(dy));

                if (!isStraight && !isDiagonal)
                    return false;

                if (isStraight && !IsRookPathClear(piece, fromX, fromY, destX, destY))
                    return false;

                if (isDiagonal && !IsBishopPathClear(piece, fromX, fromY, destX, destY))
                    return false;

                return true;
            }

            case PieceType.Knight:
            {
                // Knight L-shape: 1^2 + 2^2 = 5
                int distanceSquared = dx * dx + dy * dy;
                return distanceSquared == 5;
            }

            case PieceType.King:
            {
                int absDx = Mathf.Abs(dx);
                int absDy = Mathf.Abs(dy);

                if (absDx == 0 && absDy == 0)
                    return false;

                // Normal king move: one square in any direction
                if (absDx <= 1 && absDy <= 1)
                    return true;

                // Castling-style move (2 squares horizontally, same rank)
                if (IsCastlingAttempt(piece, fromX, fromY, destX, destY))
                {
                    // Step 2: check rook + empty path
                if (IsCastlingFullyLegal(piece, fromX, fromY, destX, destY))
                {
                    Debug.Log($"Castling move is FULLY LEGAL for {piece.color} king from ({fromX},{fromY}) to ({destX},{destY}).");
                    return true; // <-- NOW treated as a legal move
                }
                else
                {
                    Debug.Log($"Castling attempt is NOT legal for {piece.color} king from ({fromX},{fromY}) to ({destX},{destY}).");
                    return false;
                }

                }

                // Anything else is illegal
                return false;
            }

        }
        // Safety net: if somehow we hit an unknown PieceType
        return false;
    }


    bool IsRookPathClear(ChessPiece piece, int fromX, int fromY, int toX, int toY)
    {
        int stepX = 0;
        int stepY = 0;

        if (toX > fromX) stepX = 1;
        if (toX < fromX) stepX = -1;
        if (toY > fromY) stepY = 1;
        if (toY < fromY) stepY = -1;

        int distance = Mathf.Abs(toX - fromX) + Mathf.Abs(toY - fromY);

        ChessPiece[] allPieces = FindObjectsByType<ChessPiece>(FindObjectsSortMode.None);

        for (int i = 1; i < distance; i++)
        {
            int checkX = fromX + stepX * i;
            int checkY = fromY + stepY * i;

            foreach (ChessPiece other in allPieces)
            {
                if (other == piece) continue;

                Vector3 pos = other.transform.position;
                int otherX = Mathf.RoundToInt(pos.x);
                int otherY = Mathf.RoundToInt(pos.y);

                if (otherX == checkX && otherY == checkY)
                    return false;
            }
        }

        return true;
    }

    bool IsBishopPathClear(ChessPiece piece, int fromX, int fromY, int toX, int toY)
    {
        int stepX = (toX > fromX) ? 1 : -1;
        int stepY = (toY > fromY) ? 1 : -1;

        int distance = Mathf.Abs(toX - fromX);

        ChessPiece[] allPieces = FindObjectsByType<ChessPiece>(FindObjectsSortMode.None);

        for (int i = 1; i < distance; i++)
        {
            int checkX = fromX + stepX * i;
            int checkY = fromY + stepY * i;

            foreach (ChessPiece other in allPieces)
            {
                if (other == piece) continue;

                Vector3 pos = other.transform.position;
                int otherX = Mathf.RoundToInt(pos.x);
                int otherY = Mathf.RoundToInt(pos.y);

                if (otherX == checkX && otherY == checkY)
                    return false;
            }
        }

        return true;
    }

    // Find a piece at a board position (grid-aligned)
    ChessPiece GetPieceAtPosition(Vector3 worldPos)
    {
        int targetX = Mathf.RoundToInt(worldPos.x);
        int targetY = Mathf.RoundToInt(worldPos.y);

        ChessPiece[] allPieces = FindObjectsByType<ChessPiece>(FindObjectsSortMode.None);

        foreach (ChessPiece p in allPieces)
        {
            Vector3 pos = p.transform.position;
            int x = Mathf.RoundToInt(pos.x);
            int y = Mathf.RoundToInt(pos.y);

            if (x == targetX && y == targetY)
                return p;
        }

        return null;
    }

    // Does this side have ANY legal move that does NOT leave its own king in check?
    bool HasAnyLegalMove(PieceColor side)
    {
        ChessPiece[] allPieces = FindObjectsByType<ChessPiece>(FindObjectsSortMode.None);
        Tile[] allTiles = FindObjectsByType<Tile>(FindObjectsSortMode.None);

        foreach (ChessPiece piece in allPieces)
        {
            if (!piece.gameObject.activeInHierarchy) continue;
            if (piece.color != side) continue;

            foreach (Tile tile in allTiles)
            {
                GameObject targetObj = tile.gameObject;

                // Movement rules
                if (!IsLegalMove(piece, targetObj))
                    continue;

                // Simulate move
                Vector3 originalPos = piece.transform.position;
                Vector3 targetPos = targetObj.transform.position;

                int fromX = Mathf.RoundToInt(originalPos.x);
                int fromY = Mathf.RoundToInt(originalPos.y);
                int destX = Mathf.RoundToInt(targetPos.x);
                int destY = Mathf.RoundToInt(targetPos.y);

                ChessPiece capturedPiece = GetPieceAtPosition(targetPos);

                // Handle en passant capture in this simulation too
                if (capturedPiece == null &&
                    piece.type == PieceType.Pawn &&
                    IsEnPassantCaptureByPawn(piece, fromX, fromY, destX, destY))
                {
                    capturedPiece = enPassantVulnerablePawn;
                }

                bool capturedWasActive = false;

                if (capturedPiece != null && capturedPiece != piece)
                {
                    capturedWasActive = capturedPiece.gameObject.activeSelf;
                    capturedPiece.gameObject.SetActive(false);
                }

                piece.transform.position = targetPos;

                bool kingInCheckAfterMove = IsKingInCheck(side);

                // Restore
                piece.transform.position = originalPos;

                if (capturedPiece != null)
                    capturedPiece.gameObject.SetActive(capturedWasActive);

                if (!kingInCheckAfterMove)
                    return true;
            }
        }

        return false;
    }

    // Moves a captured piece into its team's captured area (if provided),
    // otherwise just deactivates it.
    // Moves a captured piece into its team's captured area (if provided),
    // otherwise just destroys it.
    // Moves a captured piece near its team's captured area anchor in WORLD space.
// Does NOT change parent, so Netcode's OnTransformParentChanged never fires.
    private void SendPieceToCapturedArea(ChessPiece piece)
    {
        if (piece == null)
        {
            Debug.LogWarning("SendPieceToCapturedArea called with null piece.");
            return;
        }

        // Decide which capture anchor to use based on PieceColor
        bool isWhitePiece = (piece.color == PieceColor.White);
        Transform anchor = isWhitePiece ? capturedWhiteArea : capturedBlackArea;

        if (anchor == null)
        {
            Debug.LogWarning($"No capture area anchor set for {(isWhitePiece ? "white" : "black")} pieces. Disabling piece instead.");
            piece.gameObject.SetActive(false);
            return;
        }

        // Determine index for this captured piece so we can stack them nicely
        int index;
        if (isWhitePiece)
        {
            index = whiteCapturedCount;
            whiteCapturedCount++;
        }
        else
        {
            index = blackCapturedCount;
            blackCapturedCount++;
        }

        // How far apart to stack captured pieces
        float verticalOffset = 0.4f;   // distance between pieces; tweak to taste

        // New world position relative to the anchor
        Vector3 basePos = anchor.position;
        Vector3 newPos = basePos + new Vector3(0f, -index * verticalOffset, 0f);

        // Actually move the piece (no parent change!)
        piece.transform.position = newPos;

        // Optional: make sure it doesn't interfere with clicks on the board
        Collider2D col = piece.GetComponent<Collider2D>();
        if (col != null)
            col.enabled = false;

        // Optional: clear any highlighting
        PieceHighlight ph = piece.GetComponent<PieceHighlight>();
        if (ph != null)
            ph.Unhighlight();

        // You can also shrink the piece slightly if you want captured pieces smaller:
        // piece.transform.localScale = Vector3.one * 0.8f;
    }

    // ============================
    // Move highlight helpers
    // ============================
    void ClearMoveHighlights()
    {
        foreach (Tile tile in highlightedTiles)
        {
            if (tile != null)
                tile.ClearHighlight();
        }

        highlightedTiles.Clear();
    }

    void ShowMoveHighlightsForSelectedPiece()
    {
        ClearMoveHighlights();

        if (selectedPiece == null)
            return;

        Tile[] allTiles = FindObjectsByType<Tile>(FindObjectsSortMode.None);

        foreach (Tile tile in allTiles)
        {
            if (IsLegalMove(selectedPiece, tile.gameObject) &&
                !WouldLeaveOwnKingInCheck(selectedPiece, tile.gameObject))
            {
                tile.HighlightMove();
                highlightedTiles.Add(tile);
            }
        }
    }

    // ============================
    // En passant helper
    // ============================
    bool IsEnPassantCaptureByPawn(ChessPiece pawn, int fromX, int fromY, int destX, int destY)
    {
        // No en passant available at all?
        if (!enPassantAvailable)
            return false;

        // Must be a pawn
        if (pawn.type != PieceType.Pawn)
            return false;

        // We must have a vulnerable pawn recorded
        if (enPassantVulnerablePawn == null)
            return false;

        // Can't capture your own pawn en passant
        if (pawn.color == enPassantVulnerablePawn.color)
            return false;

        int dir = (pawn.color == PieceColor.White) ? 1 : -1;

        int dx = destX - fromX;
        int dy = destY - fromY;

        // En passant is always a diagonal 1-step forward move
        if (Mathf.Abs(dx) != 1 || dy != dir)
            return false;

        // The destination square must be the "jumped over" square
        if (destX != enPassantTargetPos.x || destY != enPassantTargetPos.y)
            return false;

        // If we got here, this move is exactly the pattern of an en passant capture
        return true;
    }
    // ============================
    // Castling helper (Step 1: detect attempt)
    // ============================
    bool IsCastlingAttempt(ChessPiece king, int fromX, int fromY, int destX, int destY)
    {
        // Must be a king
        if (king.type != PieceType.King)
            return false;

        // King must not have moved yet
        if (king.hasMoved)
            return false;

        int dx = destX - fromX;
        int dy = destY - fromY;

        // Castling is a 2-square horizontal move (right or left), same rank
        if (Mathf.Abs(dx) == 2 && dy == 0)
        {
            return true;
        }

        return false;
    }
    // ============================
    // Castling helper (Step 2: rook + path)
    // ============================
    bool IsBasicCastlingPathAndRookOK(ChessPiece king, int fromX, int fromY, int destX, int destY)
    {
        // We assume IsCastlingAttempt already checked:
        // - piece is a King
        // - king has not moved
        // - move is 2 squares horizontally, dy == 0

        int dx = destX - fromX;
        int dir = (dx > 0) ? 1 : -1;   // +1 = king side (short), -1 = queen side (long)

        // On a standard 8x8:
        // - kingside rook is at file 7 (h-file)
        // - queenside rook is at file 0 (a-file)
        int rookX = (dir > 0) ? 7 : 0;
        int rookY = fromY;

        ChessPiece[] allPieces = FindObjectsByType<ChessPiece>(FindObjectsSortMode.None);

        // 1) Find the rook on that side
        ChessPiece rook = null;
        foreach (ChessPiece p in allPieces)
        {
            if (!p.gameObject.activeInHierarchy) continue;
            if (p.color != king.color) continue;
            if (p.type != PieceType.Rook) continue;

            int px = Mathf.RoundToInt(p.transform.position.x);
            int py = Mathf.RoundToInt(p.transform.position.y);

            if (px == rookX && py == rookY)
            {
                rook = p;
                break;
            }
        }

        if (rook == null)
        {
            Debug.Log($"Castling FAIL: no rook found at ({rookX},{rookY}) for {king.color}.");
            return false;
        }

        if (rook.hasMoved)
        {
            Debug.Log($"Castling FAIL: rook at ({rookX},{rookY}) for {king.color} has already moved.");
            return false;
        }

        // 2) Check that all squares between king and rook are empty
        int startX = Mathf.Min(fromX, rookX) + 1;
        int endX = Mathf.Max(fromX, rookX) - 1;

        for (int x = startX; x <= endX; x++)
        {
            foreach (ChessPiece p in allPieces)
            {
                if (!p.gameObject.activeInHierarchy) continue;

                Vector3 pos = p.transform.position;
                int px = Mathf.RoundToInt(pos.x);
                int py = Mathf.RoundToInt(pos.y);

                if (px == x && py == fromY)
                {
                    Debug.Log($"Castling FAIL: path blocked at ({x},{fromY}) for {king.color}.");
                    return false;
                }
            }
        }

        // If we get here, rook exists, hasn't moved, and path is empty
        return true;
    }
    // ============================
    // Castling helper (Step 3: full legality with check rules)
    // ============================
    bool IsCastlingFullyLegal(ChessPiece king, int fromX, int fromY, int destX, int destY)
    {
        // 1) First, all the basic conditions: rook + path + rook not moved
        if (!IsBasicCastlingPathAndRookOK(king, fromX, fromY, destX, destY))
            return false;

        // 2) Now enforce check rules: king cannot
        // - be in check now
        // - pass through a checked square
        // - land on a checked square

        int dx = destX - fromX;
        int dir = (dx > 0) ? 1 : -1;  // +1 = kingside, -1 = queenside

        // Squares we need to test for check:
        // - current king square (fromX)
        // - the square king passes through (fromX + dir)
        // - the final destination (destX)
        int[] testXs = new int[]
        {
            fromX,
            fromX + dir,
            destX
        };

        Vector3 originalPos = king.transform.position;

        foreach (int testX in testXs)
        {
            king.transform.position = new Vector3(testX, fromY, originalPos.z);

            if (IsKingInCheck(king.color))
            {
                Debug.Log($"Castling FAIL: king would be in check on square ({testX},{fromY}) for {king.color}.");
                king.transform.position = originalPos;
                return false;
            }
        }

        // Restore original king position
        king.transform.position = originalPos;

        // All tested squares are safe
        return true;
    }

}
