using UnityEngine;

public class DynamicCameraScaler : MonoBehaviour
{
    [Header("Fallback Board Settings (used if no tiles found)")]
    public int boardWidth = 8;
    public int boardHeight = 8;
    public float tileSize = 1f;

    [Header("Capture Areas (optional)")]
    public Transform capturedWhiteArea;
    public Transform capturedBlackArea;

    [Header("Player Name Indicators (optional)")]
    public Transform whitePlayerName;
    public Transform blackPlayerName;

    [Header("Margins")]
    public float sideMarginTiles = 1.5f; // extra padding

    private Camera cam;
    private int lastW, lastH;

    void Start()
    {
        cam = Camera.main;
        lastW = Screen.width;
        lastH = Screen.height;
        AdjustCamera();
    }

    void Update()
    {
        if (Screen.width != lastW || Screen.height != lastH)
        {
            lastW = Screen.width;
            lastH = Screen.height;
            AdjustCamera();
        }
    }

    void AdjustCamera()
    {
        float minX = 0f, maxX = 0f, minY = 0f, maxY = 0f;
        bool hasBounds = false;

        // 1) Find all tiles directly (no tags!)
        Tile[] tiles = FindObjectsByType<Tile>(FindObjectsSortMode.None);

        if (tiles.Length > 0)
        {
            foreach (Tile t in tiles)
            {
                Vector3 p = t.transform.position;

                if (!hasBounds)
                {
                    minX = maxX = p.x;
                    minY = maxY = p.y;
                    hasBounds = true;
                }
                else
                {
                    if (p.x < minX) minX = p.x;
                    if (p.x > maxX) maxX = p.x;
                    if (p.y < minY) minY = p.y;
                    if (p.y > maxY) maxY = p.y;
                }
            }
        }

        // 2) Fallback if no tiles found (should only happen if board spawns late)
        if (!hasBounds)
        {
            float w = boardWidth * tileSize;
            float h = boardHeight * tileSize;

            minX = 0f;
            maxX = w;
            minY = 0f;
            maxY = h;

            hasBounds = true;
        }

        // 3) Include capture areas
        ExpandBounds(capturedWhiteArea, ref minX, ref maxX, ref minY, ref maxY);
        ExpandBounds(capturedBlackArea, ref minX, ref maxX, ref minY, ref maxY);

        // 4) Include player names
        ExpandBounds(whitePlayerName, ref minX, ref maxX, ref minY, ref maxY);
        ExpandBounds(blackPlayerName, ref minX, ref maxX, ref minY, ref maxY);

        // 5) Add margins
        float margin = sideMarginTiles * tileSize;
        minX -= margin;
        maxX += margin;
        minY -= margin;
        maxY += margin;

        float worldWidth = maxX - minX;
        float worldHeight = maxY - minY;

        // 6) Scale camera
        float sizeByWidth = worldWidth / (2f * cam.aspect);
        float sizeByHeight = worldHeight / 2f;
        cam.orthographicSize = Mathf.Max(sizeByWidth, sizeByHeight);

        // 7) Center camera
        cam.transform.position = new Vector3(
            (minX + maxX) / 2f,
            (minY + maxY) / 2f,
            -10f
        );
    }

    // Expand bounding box to include a Transform
    void ExpandBounds(Transform t, ref float minX, ref float maxX, ref float minY, ref float maxY)
    {
        if (t == null) return;

        Vector3 p = t.position;
        if (p.x < minX) minX = p.x;
        if (p.x > maxX) maxX = p.x;
        if (p.y < minY) minY = p.y;
        if (p.y > maxY) maxY = p.y;
    }
}
