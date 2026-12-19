using UnityEngine;

public class TerrainChecker : MonoBehaviour
{
    public Terrain terrain;

    private TerrainData terrainData;

    private void Start()
    {
        InitializeTerrain();
    }

    private bool InitializeTerrain()
    {
        if (terrain == null)
        {
            terrain = Terrain.activeTerrain;
        }

        if (terrain == null)
        {
            terrainData = null;
            return false;
        }

        terrainData = terrain.terrainData;
        return terrainData != null;
    }

    public int GetActiveTerrainTextureIdx(Vector3 worldPosition)
    {
        if (terrainData == null && !InitializeTerrain())
        {
            return 0;
        }

        Vector3 terrainPosition = worldPosition - terrain.transform.position;

        float normalizedX = Mathf.Clamp01(terrainPosition.x / terrainData.size.x);
        float normalizedZ = Mathf.Clamp01(terrainPosition.z / terrainData.size.z);

        int xCoord = Mathf.Clamp(
            Mathf.FloorToInt(normalizedX * terrainData.alphamapWidth),
            0,
            terrainData.alphamapWidth - 1);

        int zCoord = Mathf.Clamp(
            Mathf.FloorToInt(normalizedZ * terrainData.alphamapHeight),
            0,
            terrainData.alphamapHeight - 1);

        float[,,] alphaMap = terrainData.GetAlphamaps(xCoord, zCoord, 1, 1);

        int primaryIndex = 0;
        float maxOpacity = float.MinValue;

        int layerCount = alphaMap.GetLength(2);

        for (int i = 0; i < layerCount; i++)
        {
            float opacity = alphaMap[0, 0, i];

            if (opacity > maxOpacity)
            {
                maxOpacity = opacity;
                primaryIndex = i;
            }
        }

        return primaryIndex;
    }
}
