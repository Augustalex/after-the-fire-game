using System.Collections.Generic;
using System.Linq;
using Unity.Entities;
using UnityEngine;

/// The visible part of an island with a quest. IslandSystem keeps track of fires and planted trees.
public class Island : MonoBehaviour
{
    public Npc npc;
    public List<DeadTree> trees;
    public GameObject successObjects;
    public MeshRenderer islandMesh;
    public Material fireMaterial;
    public Material ashMaterial;
    public Material grassMaterial;

    /// Art/green_music.py has the same times: a bar for the camera to get there, and three for the green to spread.
    private const float GreenWaits = 2.353f;
    private const float GreenSpreads = 7.059f;

    public Entity Entity { get; set; }

    /// Ash or grass is on its way over the whole island, or already there.
    public bool IsFertile { get; private set; }
    public bool IsGreen { get; private set; }

    private void OnEnable()
    {
        islandMesh.material = fireMaterial;
        successObjects.SetActive(false);
    }

    /// The ground keeps its material. Growth paints ash and grass over it.
    public void ShowFertile()
    {
        npc.ComeOut();
        if (IsFertile) return;
        IsFertile = true;
        Growth.Cover(Growth.Kind.Ash, islandMesh.bounds, trees.Where(tree => tree).Select(tree => tree.transform.position), 4f);
    }

    public void ShowGreen(IEnumerable<Vector3> planted)
    {
        if (IsGreen) return;
        IsGreen = true;
        successObjects.SetActive(true);
        foreach (Transform sapling in successObjects.transform) Growth.Sprout(sapling);
        var bounds = islandMesh.bounds;
        var near = bounds;
        near.Expand(4f);
        Growth.Cover(Growth.Kind.Grass, bounds, planted.Where(near.Contains), GreenSpreads, GreenWaits);
        if (!Story.Instance.Restoring) Story.Instance.Music.Perform("green");
    }

    public AfterTheFire.Island State => GameWorld.Entities.GetComponentData<AfterTheFire.Island>(Entity);

    public int GetNumberOfReceivedBeetles() => npc.HasGivenBeetle ? 1 : 0;
}
