using System.Collections;
using System.Collections.Generic;
using AfterTheFire;
using Unity.Cinemachine;
using Unity.Entities;
using UnityEngine;

/// The visible part of a burning tree. DeadTreeSystem decides when it goes out and when it falls.
public class DeadTree : MonoBehaviour
{
    private const float CoolingTime = 2.6f;
    private const float AshRadius = 8f;

    public Material burningMaterial;
    public Material deadMaterial;
    public MeshRenderer treeMesh;
    public ParticleSystem fireParticles;

    private CinemachineImpulseSource _impulseSource;
    private bool _isDown;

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
        fireParticles.Stop();
        IsOut = true;
        Growth.Patch(Growth.Kind.Ash, transform.position, AshRadius, 3f);

        // The lowest flames go first.
        for (var i = 0; i < Flames.Count; i++) Props.Vanish(Flames[i], i * .16f);
        if (Story.Instance.Restoring)
        {
            treeMesh.material = deadMaterial;
        }
        else
        {
            for (var i = 0; i < 3; i++) Smoke.Hiss(transform.position + Vector3.up * (.6f + i * 1.5f), i * .16f);
            Smoke.Smoulder(transform, 9f);
            StartCoroutine(CoolDown());
        }

        Flames.Clear();
        Shake();
    }

    /// The glow fades out of the bark.
    private IEnumerator CoolDown()
    {
        var bark = treeMesh.material;
        for (var t = 0f; t < 1f; t += Time.deltaTime / CoolingTime)
        {
            bark.Lerp(burningMaterial, deadMaterial, t);
            yield return null;
        }

        treeMesh.material = deadMaterial;
    }

    // ---- Falling --------------------------------------------------------------------------------

    /// Tips over. The way is free at once, so that nobody bumps into a tree that is on its way down.
    public void Fell()
    {
        Shake();
        _isDown = true;
        foreach (var solid in GetComponentsInChildren<ColliderProxy>()) solid.enabled = false;
        Smoke.Ash(transform.position + transform.up * 4f, 1.2f, 16);
        Sounds.Vary("creak", .9f, .95f, transform.position);
    }

    public void Land(float strength)
    {
        _impulseSource.GenerateImpulse();
        for (var i = 1; i < 5; i++) Smoke.Dust(transform.position + transform.up * (i * 1.2f), .5f, 6);
        Smoke.Ash(transform.position + transform.up * 3f, 1.8f, 12);
        Sounds.Vary("crash", .3f + strength * .25f, 1f, transform.position);
    }

    /// Falls apart into logs.
    public void BreakUp()
    {
        if (!_isDown) return;
        for (var i = 0; i < 5; i++) Smoke.Ash(transform.position + transform.up * (.5f + i * 1.1f), .35f, 6);
        Sounds.Vary("knock", .8f, .7f, transform.position);
        Sounds.Vary("knock", .5f, 1.1f, transform.position);
    }
}
