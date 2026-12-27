using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;

/// Mirrors a trigger collider as a zone entity and passes its events on to the scripts on the same GameObject.
public class ZoneProxy : MonoBehaviour
{
    private static readonly Dictionary<Entity, IPlayerZone> Listeners = new();

    private BoxCollider _source;
    private Entity _entity;

    public static IPlayerZone Find(Entity zone) => Listeners.GetValueOrDefault(zone);
    public static void Register(Entity zone, IPlayerZone listener) => Listeners[zone] = listener;
    public static void Clear() => Listeners.Clear();

    public static void Add(BoxCollider source)
    {
        var proxy = source.gameObject.AddComponent<ZoneProxy>();
        proxy._source = source;
        source.enabled = false;
        if (proxy.isActiveAndEnabled) proxy.OnEnable();
    }

    private void OnEnable()
    {
        if (!_source || _entity != Entity.Null) return;
        _entity = GameWorld.Entities.CreateEntity();
        var listener = GetComponent<IPlayerZone>();
        GameWorld.Entities.AddComponentData(_entity, listener is Npc ? EntityConverter.CreateMeeting(_source) : EntityConverter.CreateZone(_source));
        if (listener != null) Register(_entity, listener);
    }

    private void OnDisable()
    {
        Listeners.Remove(_entity);
        if (GameWorld.IsAlive && _entity != Entity.Null) GameWorld.Entities.DestroyEntity(_entity);
        _entity = Entity.Null;
    }
}
