using System.Collections.Generic;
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

    public Entity Entity { get; set; }

    private void OnEnable()
    {
        npc.island = this;
        islandMesh.material = fireMaterial;
        successObjects.SetActive(false);
    }

    public void ShowFertile()
    {
        islandMesh.material = ashMaterial;
        npc.OnPart1Complete();
    }

    public void ShowGreen()
    {
        successObjects.SetActive(true);
        islandMesh.material = grassMaterial;
    }

    public int TreesGrown() => GameWorld.Entities.GetComponentData<AfterTheFire.Island>(Entity).TreesPlanted;

    public int GetNumberOfReceivedBeetles() => npc.GetNumberOfCompletedQuests();
}
