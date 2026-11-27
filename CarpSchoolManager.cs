using UnityEngine;
using System.Collections.Generic;

public class CarpSchoolManager : MonoBehaviour
{
    [Header("School Setup")]
    public GameObject carpPrefab;
    public int fishCount = 5;
    public Vector3 schoolCenter;

    [Header("Flocking AI Weights")]
    public float separationDistance = 1.5f;
    public float neighborRadius = 4f;
    public float separationWeight = 1.5f;
    public float alignmentWeight = 1f;
    public float cohesionWeight = 0.5f;
    public float centerReturnWeight = 2f;

    [Header("Roam Volume")]
    public float areaWidthX = 8f;
    public float areaDepthZ = 4f;
    public float areaHeightY = 0.5f;

    [Header("Speed Range")]
    public float minSpeed = 1.5f;
    public float maxSpeed = 3.0f;

    [Header("Terrain & Shore Boundaries")]
    public float waterLevelY = 9.83f;
    public float shoreBoundaryZ = -6.9f;
    [Tooltip("Select the terrain/ground layer for accurate depth-based spawning")]
    public LayerMask groundLayer;

    [HideInInspector] public List<Transform> schoolMembers = new List<Transform>();

    void Start()
    {
        SpawnSchool();
    }

    void SpawnSchool()
    {
        Vector3 spawnClusterCenter = schoolCenter + new Vector3(
            Random.Range(-areaWidthX / 2f, areaWidthX / 2f),
            0f,
            Random.Range(-areaDepthZ / 2f, areaDepthZ / 2f)
        );

        float spawnRadius = 2.0f;

        for (int i = 0; i < fishCount; i++)
        {
            Vector3 spawnPos = spawnClusterCenter + new Vector3(
                Random.Range(-spawnRadius, spawnRadius),
                0f,
                Random.Range(-spawnRadius, spawnRadius)
            );

            // Raycast downward from just above the water surface to place fish accurately above the riverbed
            Vector3 rayOrigin = new Vector3(spawnPos.x, waterLevelY + 1f, spawnPos.z);

            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, Mathf.Infinity, groundLayer))
            {
                spawnPos.y = hit.point.y + 0.20f;
            }

            GameObject fishInstance = Instantiate(carpPrefab, spawnPos, Quaternion.identity);
            fishInstance.transform.parent = transform;
            fishInstance.SetActive(true);

            CarpController controller = fishInstance.GetComponent<CarpController>();
            if (controller == null) controller = fishInstance.AddComponent<CarpController>();

            controller.schoolManager = this;
            controller.fishIndex = i;
            schoolMembers.Add(fishInstance.transform);
        }
    }

    public List<Transform> GetNearbyFish(Vector3 position, int selfIndex)
    {
        List<Transform> neighbors = new List<Transform>();
        for (int i = 0; i < schoolMembers.Count; i++)
        {
            if (i != selfIndex && Vector3.Distance(position, schoolMembers[i].position) < neighborRadius)
            {
                neighbors.Add(schoolMembers[i]);
            }
        }
        return neighbors;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.3f);
        Gizmos.DrawCube(schoolCenter, new Vector3(areaWidthX, areaHeightY, areaDepthZ));
    }
}
