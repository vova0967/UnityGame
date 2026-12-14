using UnityEngine;

public class RopeVisualizer : MonoBehaviour
{
    public LineRenderer lineRenderer;
    public Transform[] ropeLinks;

    private Vector3[] positions;

    private void Awake()
    {
        if (lineRenderer == null || ropeLinks == null || ropeLinks.Length == 0)
        {
            enabled = false;
            return;
        }

        positions = new Vector3[ropeLinks.Length];
        lineRenderer.positionCount = ropeLinks.Length;
    }

    private void LateUpdate()
    {
        for (int i = 0; i < ropeLinks.Length; i++)
        {
            Transform link = ropeLinks[i];

            if (link != null)
            {
                positions[i] = link.position;
            }
        }

        lineRenderer.SetPositions(positions);
    }
}
