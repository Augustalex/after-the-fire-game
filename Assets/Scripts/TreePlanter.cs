using UnityEngine;

/// Shows a seed growing where PlantingSystem planted a pine cone.
public class TreePlanter : MonoBehaviour
{
    public GameObject seedTemplate;

    public void ShowPlanted(Vector3 position) => Instantiate(seedTemplate, position, seedTemplate.transform.rotation);
}
