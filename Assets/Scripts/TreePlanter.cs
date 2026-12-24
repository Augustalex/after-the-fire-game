using System.Collections.Generic;
using UnityEngine;

/// Shows a seed growing where PlantingSystem planted a pine cone.
public class TreePlanter : MonoBehaviour
{
    public GameObject seedTemplate;

    private readonly List<Vector3> _planted = new();
    public IReadOnlyList<Vector3> Planted => _planted;

    public void ShowPlanted(Vector3 position)
    {
        _planted.Add(position);
        Instantiate(seedTemplate, position, seedTemplate.transform.rotation);
    }
}
