using AfterTheFire;
using Unity.Entities;
using UnityEngine;

/// Mirrors a scene collider as a static entity for as long as the GameObject is active.
public class ColliderProxy : MonoBehaviour
{
    private EntityConverter _converter;
    private Collider _source;
    private Entity _island;
    private Entity _entity;

    public static void Add(Collider source, EntityConverter converter, Entity island)
    {
        var proxy = source.gameObject.AddComponent<ColliderProxy>();
        proxy._converter = converter;
        proxy._source = source;
        proxy._island = island;
        if (proxy.isActiveAndEnabled) proxy.Create();
    }

    private void OnEnable()
    {
        if (_converter != null) Create();
    }

    private void OnDisable()
    {
        if (GameWorld.IsAlive && _entity != Entity.Null) GameWorld.Entities.DestroyEntity(_entity);
        _entity = Entity.Null;
    }

    private void Create()
    {
        if (_entity != Entity.Null || !_source) return;

        // The entity takes over, so PhysX has nothing left to simulate.
        _source.enabled = true;
        _entity = _converter.ConvertCollider(_source);
        _source.enabled = false;
        // Only the ground of an island counts for planting, not the things that stand on it.
        if (_island != Entity.Null && CompareTag("Island")) GameWorld.Entities.AddComponentData(_entity, new IslandPart {Island = _island});
    }
}
