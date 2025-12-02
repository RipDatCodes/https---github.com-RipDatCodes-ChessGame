using UnityEngine;

public class PieceHighlight : MonoBehaviour
{
    private SpriteRenderer outlineRenderer;

    void Awake()
    {
        // Look for a child object called "Outline"
        Transform outline = transform.Find("Outline");
        if (outline != null)
        {
            outlineRenderer = outline.GetComponent<SpriteRenderer>();
        }
        else
        {
            Debug.LogWarning("Outline child not found on " + gameObject.name);
        }
    }

    public void Highlight()
    {
        if (outlineRenderer != null)
        {
            outlineRenderer.enabled = true;
        }
    }

    public void Unhighlight()
    {
        if (outlineRenderer != null)
        {
            outlineRenderer.enabled = false;
        }
    }
}
