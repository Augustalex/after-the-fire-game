using System.Collections.Generic;
using UnityEngine;

/// Shows a seed growing where PlantingSystem planted a pine cone.
public class TreePlanter : MonoBehaviour
{
    private const float PatchRadius = 5f;

    public GameObject seedTemplate;

    private readonly List<Vector3> _planted = new();
    public IReadOnlyList<Vector3> Planted => _planted;

    public void ShowPlanted(Vector3 position)
    {
        _planted.Add(position);
        Growth.Patch(Growth.Kind.Grass, position, PatchRadius, 2.5f);
        if (!Story.Instance.Restoring)
        {
            Smoke.Dirt(position);
            Firework.Sparkle(position + Vector3.up * .5f, 4, 10);
            Sounds.Vary("pop", .8f, .8f);
            Sounds.Bell(_planted.Count, .45f);
        }

        Instantiate(seedTemplate, position, seedTemplate.transform.rotation);
    }
}
