using UnityEngine;
using Unity.Netcode;

public class BoardManager : MonoBehaviour
{
    // ============================
    // Singleton & board bounds
    // ============================
    public static BoardManager Instance { get; private set; }

    [Header("Board Bounds (auto-filled)")]
    [Tooltip("Bottom-left tile position in world space.")]
    public Vector2 boardMin;

    [Tooltip("Top-right tile position in world space.")]
    public Vector2 boardMax;

    [Tooltip("True once tiles have been generated and bounds are valid.")]
    public bool boardBoundsReady = false;

    [Header("Prefabs")]
    public GameObject tilePrefab;
    public GameObject whitePiecePrefab;
    public GameObject blackPiecePrefab;

    [Header("Board Settings")]
    public int width = 8;
    public int height = 8;
    public float tileSize = 1f;

    // ============================
    // Network helpers
    // ============================
    private bool IsNetworkGame()
    {
        return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
    }

    private void Awake()
    {
        // Basic singleton pattern so other scripts (like SmartBoardCamera)
        // can easily access BoardManager.Instance
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[BoardManager] Multiple instances detected. Keeping the first one.");
            return;
        }

        Instance = this;
    }

    void Start()
    {
        // ✅ Tiles should exist on BOTH Host and Client
        GenerateBoard();

        // ✅ Pieces should ONLY be spawned by the Host in a network game
        if (IsNetworkGame() && !NetworkManager.Singleton.IsHost)
        {
            Debug.Log("[BoardManager] Network game & not Host → skipping SpawnPieces on this client.");
            return;
        }

        // Offline game OR Host in an online game: spawn pieces
        SpawnPieces();
    }

    void GenerateBoard()
    {
        if (tilePrefab == null)
        {
            Debug.LogError("tilePrefab is NULL on " + gameObject.name, this);
            return;
        }

        // Track min/max as we place tiles
        float minX = float.PositiveInfinity;
        float maxX = float.NegativeInfinity;
        float minY = float.PositiveInfinity;
        float maxY = float.NegativeInfinity;

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                Vector3 position = new Vector3(x * tileSize, y * tileSize, 0);
                GameObject tile = Instantiate(tilePrefab, position, Quaternion.identity, transform);

                // Optional: color like a chessboard
                SpriteRenderer sr = tile.GetComponent<SpriteRenderer>();
                if (sr != null)
                {
                    if ((x + y) % 2 == 0)
                        sr.color = new Color(0.9f, 0.9f, 0.9f); // light
                    else
                        sr.color = new Color(0.3f, 0.3f, 0.3f); // dark
                }

                tile.name = $"Tile_{x}_{y}";

                // Update board bounds
                if (position.x < minX) minX = position.x;
                if (position.x > maxX) maxX = position.x;
                if (position.y < minY) minY = position.y;
                if (position.y > maxY) maxY = position.y;
            }
        }

        // Save bounds so the camera (and anything else) can use them
        boardMin = new Vector2(minX, minY);
        boardMax = new Vector2(maxX, maxY);
        boardBoundsReady = true;

        Debug.Log($"[BoardManager] Board bounds ready: min=({boardMin.x}, {boardMin.y}) max=({boardMax.x}, {boardMax.y})");

        // Optional: tell a SmartBoardCamera to update immediately if one exists
        var cam = FindAnyObjectByType<SmartBoardCamera>();
        if (cam != null)
        {
            cam.AdjustCamera();
        }
    }

    void SpawnPieces()
    {
        // White side at bottom (rows 0 and 1)
        SpawnBackRank(PieceColor.White, 0);
        for (int x = 0; x < width; x++)
        {
            SpawnPiece(PieceType.Pawn, PieceColor.White, x, 1);
        }

        // Black side at top (rows 7 and 6)
        SpawnBackRank(PieceColor.Black, 7);
        for (int x = 0; x < width; x++)
        {
            SpawnPiece(PieceType.Pawn, PieceColor.Black, x, 6);
        }
    }

    void SpawnBackRank(PieceColor color, int yRow)
    {
        // Standard chess order: R N B Q K B N R
        PieceType[] order = new PieceType[]
        {
            PieceType.Rook,
            PieceType.Knight,
            PieceType.Bishop,
            PieceType.Queen,
            PieceType.King,
            PieceType.Bishop,
            PieceType.Knight,
            PieceType.Rook
        };

        for (int x = 0; x < width; x++)
        {
            SpawnPiece(order[x], color, x, yRow);
        }
    }

    // ============================
    // New helper: instantiate + network-spawn a piece
    // ============================
    private ChessPiece CreatePiece(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        GameObject pieceObj = Instantiate(prefab, position, rotation, transform);

        // If we're in a network game, Host must spawn the NetworkObject
        if (IsNetworkGame())
        {
            NetworkObject netObj = pieceObj.GetComponent<NetworkObject>();
            if (netObj != null && !netObj.IsSpawned)
            {
                netObj.Spawn(); // 🔥 This makes the piece appear on all connected clients
            }
            else if (netObj == null)
            {
                Debug.LogWarning("[BoardManager] Created a piece without NetworkObject. " +
                                 "Did you forget to add NetworkObject to the piece prefab?");
            }
        }

        ChessPiece cp = pieceObj.GetComponent<ChessPiece>();
        return cp;
    }

    void SpawnPiece(PieceType type, PieceColor color, int x, int y)
    {
        GameObject prefab = (color == PieceColor.White) ? whitePiecePrefab : blackPiecePrefab;
        Vector3 pos = new Vector3(x * tileSize, y * tileSize, -0.1f);

        // ✅ Use network-aware creation
        ChessPiece cp = CreatePiece(prefab, pos, Quaternion.identity);

        if (cp != null)
        {
            cp.type = type;
            cp.color = color;  // keep consistent
            cp.gameObject.name = $"{color}_{type}_{x}_{y}";
        }
    }
}
