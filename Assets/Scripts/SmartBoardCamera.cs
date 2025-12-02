using UnityEngine;

[RequireComponent(typeof(Camera))]
public class SmartBoardCamera : MonoBehaviour
{
    [Header("Board Reference")]
    public BoardManager boardManager;  // if left null, we'll use BoardManager.Instance

    [Header("Extra Objects To Keep In View (optional)")]
    public Transform capturedWhiteArea;
    public Transform capturedBlackArea;
    public Transform whitePlayerName;
    public Transform blackPlayerName;

    [Header("Margins (world units)")]
    public float extraHorizontal = 1.5f;
    public float extraVertical = 1.5f;

    [Header("Extras Limits")]
    [Tooltip("Extras farther than this distance from the board center are ignored (likely UI/canvas objects).")]
    public float maxExtraDistanceFromBoard = 30f;

    private Camera cam;
    private int lastW, lastH;
    private bool hasFramedOnce = false;

    void Awake()
    {
        cam = GetComponent<Camera>();
        if (!cam.orthographic)
        {
            cam.orthographic = true;
        }
    }

    void Start()
    {
        if (boardManager == null)
        {
            boardManager = BoardManager.Instance;
        }

        lastW = Screen.width;
        lastH = Screen.height;
    }

    void Update()
    {
        // Try to grab BoardManager if it wasn't ready at Start
        if (boardManager == null)
        {
            boardManager = BoardManager.Instance;
            if (boardManager == null)
            {
                return;
            }
        }

        // Wait until the board has actually been generated
        if (!boardManager.boardBoundsReady)
            return;

        // First time we get valid bounds → frame the board + extras
        if (!hasFramedOnce)
        {
            FrameBoardAndExtras();
            hasFramedOnce = true;
            lastW = Screen.width;
            lastH = Screen.height;
            return;
        }

        // After that, only re-adjust when resolution changes
        if (Screen.width != lastW || Screen.height != lastH)
        {
            lastW = Screen.width;
            lastH = Screen.height;
            FrameBoardAndExtras();
        }
    }

    // Called by BoardManager.GenerateBoard()
    public void AdjustCamera()
    {
        FrameBoardAndExtras();
    }

    // 💡 New logic: always center on board, extras only increase zoom
    private void FrameBoardAndExtras()
    {
        if (boardManager == null || !boardManager.boardBoundsReady)
            return;

        // --- 1) Board base info ---
        Vector2 min = boardManager.boardMin; // (0,0)
        Vector2 max = boardManager.boardMax; // (7,7)

        float boardMinX = min.x;
        float boardMaxX = max.x;
        float boardMinY = min.y;
        float boardMaxY = max.y;

        float boardCenterX = (boardMinX + boardMaxX) * 0.5f;
        float boardCenterY = (boardMinY + boardMaxY) * 0.5f;

        float boardHalfWidth  = (boardMaxX - boardMinX) * 0.5f;
        float boardHalfHeight = (boardMaxY - boardMinY) * 0.5f;

        // These are the minimum half-extents we must show
        float neededHalfWidth  = boardHalfWidth;
        float neededHalfHeight = boardHalfHeight;

        // --- 2) Let extras increase how far we zoom from the board center ---
        ApplyExtraExtent(capturedWhiteArea,  boardCenterX, boardCenterY, ref neededHalfWidth, ref neededHalfHeight);
        ApplyExtraExtent(capturedBlackArea,  boardCenterX, boardCenterY, ref neededHalfWidth, ref neededHalfHeight);
        ApplyExtraExtent(whitePlayerName,    boardCenterX, boardCenterY, ref neededHalfWidth, ref neededHalfHeight);
        ApplyExtraExtent(blackPlayerName,    boardCenterX, boardCenterY, ref neededHalfWidth, ref neededHalfHeight);

        // --- 3) Add margins ---
        neededHalfWidth  += extraHorizontal;
        neededHalfHeight += extraVertical;

        // --- 4) Convert extents into orthographic size ---
        float sizeByHeight = neededHalfHeight;
        float sizeByWidth  = neededHalfWidth / cam.aspect;

        cam.orthographicSize = Mathf.Max(sizeByHeight, sizeByWidth);

        // --- 5) Always center the camera on the board center ---
        cam.transform.position = new Vector3(boardCenterX, boardCenterY, -10f);

        Debug.Log($"[SmartBoardCamera] Centered on board. Center=({boardCenterX},{boardCenterY}) size={cam.orthographicSize}");
    }

    // Extras only affect how far we need to see from the board center, not where we center
    private void ApplyExtraExtent(Transform t, float boardCenterX, float boardCenterY,
                                  ref float halfW, ref float halfH)
    {
        if (t == null) return;

        Vector3 p = t.position;
        float dx = p.x - boardCenterX;
        float dy = p.y - boardCenterY;
        float distSq = dx * dx + dy * dy;

        if (distSq > maxExtraDistanceFromBoard * maxExtraDistanceFromBoard)
        {
            // Likely a canvas/UI object using screen coords, ignore it for world framing
            // Comment out this log if it's too spammy.
            // Debug.LogWarning($"[SmartBoardCamera] Ignoring extra '{t.name}' at {p} (too far from board center).");
            return;
        }

        float absDx = Mathf.Abs(dx);
        float absDy = Mathf.Abs(dy);

        if (absDx > halfW)  halfW  = absDx;
        if (absDy > halfH)  halfH  = absDy;
    }
}
