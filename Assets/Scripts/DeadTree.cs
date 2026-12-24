using System.Collections.Generic;
using Unity.Cinemachine;
using Unity.Entities;
using UnityEngine;

/// The visible part of a burning tree. DeadTreeSystem decides when it goes out and when it falls.
public class DeadTree : MonoBehaviour
{
    public Material burningMaterial;
    public Material deadMaterial;
    public MeshRenderer treeMesh;
    public ParticleSystem fireParticles;

    private CinemachineImpulseSource _impulseSource;

    public Entity Entity { get; set; }
    public bool IsOut { get; private set; }

    /// Go away when the fire is out.
    public List<GameObject> Flames { get; } = new();

    /// True while the tree follows the swinging of its entity.
    public bool Shaking { get; set; }

    private void Awake() => _impulseSource = GetComponent<CinemachineImpulseSource>();

    public void Shake()
    {
        Shaking = true;
        _impulseSource.GenerateImpulse();
    }

    public void PutOut()
    {
        treeMesh.material = deadMaterial;
        fireParticles.Stop();
        IsOut = true;
        foreach (var flame in Flames) Props.Vanish(flame);
        if (Flames.Count > 0) Smoke.Hiss(transform.position + Vector3.up);
        Flames.Clear();
        Shake();
    }
}
