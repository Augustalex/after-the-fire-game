using System.Collections.Generic;
using System.Linq;
using AfterTheFire;
using Unity.Collections;
using Unity.Entities;
using Unity.Entities.Graphics;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;
using BoxCollider = Unity.Physics.BoxCollider;
using CapsuleCollider = Unity.Physics.CapsuleCollider;
using Collider = Unity.Physics.Collider;
using Material = UnityEngine.Material;
using Mesh = UnityEngine.Mesh;
using MeshCollider = Unity.Physics.MeshCollider;
using PhysicsMaterial = Unity.Physics.Material;
using SphereCollider = Unity.Physics.SphereCollider;

/// Turns GameObjects and prefabs into entities at startup. Scale is baked into meshes and colliders, and parts that share
/// a material are merged, so each object costs as few entities and draw calls as possible.
public class EntityConverter
{
    private const float BevelRadius = .01f;

    private readonly EntityManager _entities;

    /// Blobs that live as long as the world does.
    private readonly List<BlobAssetReference<Collider>> _colliders = new();
    private readonly List<Mesh> _meshes = new();

    public EntityConverter(EntityManager entities) => _entities = entities;

    public void Dispose()
    {
        foreach (var collider in _colliders) collider.Dispose();
        foreach (var mesh in _meshes) Object.Destroy(mesh);
    }

    /// Creates an entity that looks like the source and collides like it.
    public Entity Convert(GameObject source, SurfaceKind kind, bool isPrefab)
    {
        var root = CreateBody(source.transform, kind);
        var parts = new List<Entity> {root};
        AddMesh(root, source.transform, Renderers(source.transform).ToList());

        foreach (var arm in source.GetComponentsInChildren<SignAim>())
        {
            var target = IslandBeacon.Find(arm.targetTag);
            var entity = CreatePart(root, source.transform, arm.transform);
            _entities.AddComponentData(entity,
                new SignArm {Target = target ? target.transform.position : source.transform.position + Vector3.forward});
            AddMesh(entity, arm.transform, Renderers(arm.transform).ToList());
            parts.Add(entity);
        }

        var collider = CreateCollider(source.transform, source.GetComponentsInChildren<UnityEngine.Collider>());
        if (collider.IsCreated) _entities.AddComponentData(root, new PhysicsCollider {Value = collider});

        if (parts.Count > 1)
        {
            var group = _entities.AddBuffer<LinkedEntityGroup>(root);
            foreach (var part in parts) group.Add(part);
        }

        if (isPrefab)
            foreach (var part in parts)
                _entities.AddComponent<Prefab>(part);
        return root;
    }

    /// Creates an invisible static body from a collider that is already in the scene.
    public Entity ConvertCollider(UnityEngine.Collider source)
    {
        var kind = source.tag switch
        {
            "Island" => SurfaceKind.Island,
            "Ice" => SurfaceKind.Ice,
            "WaySign" => SurfaceKind.WaySign,
            _ => SurfaceKind.Other
        };
        var entity = CreateBody(source.transform, kind);
        _entities.AddComponentData(entity,
            new PhysicsCollider {Value = CreateCollider(source.transform, new[] {source})});
        return entity;
    }

    /// Lets physics move the entity.
    public void MakeDynamic(Entity entity, float mass, float damping, float angularDamping)
    {
        var collider = _entities.GetComponentData<PhysicsCollider>(entity).Value;
        _entities.AddComponentData(entity, PhysicsMass.CreateDynamic(collider.Value.MassProperties, mass));
        _entities.AddComponentData(entity, new PhysicsVelocity());
        _entities.AddComponentData(entity, new PhysicsDamping {Linear = damping, Angular = angularDamping});
        _entities.AddComponentData(entity, new PhysicsGravityFactor {Value = 1f});
        _entities.AddComponentData(entity, new Unity.Physics.GraphicsIntegration.PhysicsGraphicalSmoothing
            {ApplySmoothing = 1});
        _entities.AddComponentData(entity,
            new Unity.Physics.GraphicsIntegration.PhysicsGraphicalInterpolationBuffer());
    }

    /// A trigger collider becomes a zone that reports when the player enters and leaves.
    /// People notice who stands beside or behind them too, and not only within the box in front of them.
    public static Zone CreateMeeting(UnityEngine.BoxCollider box, Transform frame = null)
    {
        const float reach = 1.8f;
        var zone = CreateZone(box, frame);
        float3 person = frame ? Vector3.zero : box.transform.position;
        var middle = math.rotate(math.conjugate(zone.Rotation), zone.Center - person);
        var least = math.min(middle - zone.Extents, new float3(-reach, float.MaxValue, -reach));
        var most = math.max(middle + zone.Extents, new float3(reach, float.MinValue, reach));
        zone.Extents = (most - least) * .5f;
        zone.Center = person + math.rotate(zone.Rotation, (least + most) * .5f);
        return zone;
    }

    public static Zone CreateZone(UnityEngine.BoxCollider box, Transform frame = null)
    {
        var center = box.transform.TransformPoint(box.center);
        var rotation = box.transform.rotation;
        if (frame)
        {
            center = Quaternion.Inverse(frame.rotation) * (center - frame.position);
            rotation = Quaternion.Inverse(frame.rotation) * rotation;
        }

        return new Zone
        {
            Center = center, Rotation = rotation,
            Extents = math.abs(Vector3.Scale(box.size, box.transform.lossyScale)) * .5f
        };
    }

    public BlobAssetReference<Collider> Keep(BlobAssetReference<Collider> collider)
    {
        _colliders.Add(collider);
        return collider;
    }

    public Mesh Keep(Mesh mesh)
    {
        _meshes.Add(mesh);
        return mesh;
    }

    private Entity CreateBody(Transform source, SurfaceKind kind)
    {
        var entity = _entities.CreateEntity();
#if UNITY_EDITOR
        _entities.SetName(entity, source.name);
#endif
        _entities.AddComponentData(entity, LocalTransform.FromPositionRotation(source.position, source.rotation));
        _entities.AddComponentData(entity,
            new LocalToWorld {Value = float4x4.TRS(source.position, source.rotation, 1f)});
        _entities.AddComponentData(entity, new Surface {Kind = kind});
        _entities.AddSharedComponent(entity, new PhysicsWorldIndex());
        return entity;
    }

    private Entity CreatePart(Entity root, Transform rootTransform, Transform source)
    {
        var frame = Frame(rootTransform).inverse;
        var entity = _entities.CreateEntity();
        _entities.AddComponentData(entity, new Parent {Value = root});
        _entities.AddComponentData(entity, LocalTransform.FromPositionRotation(frame.MultiplyPoint3x4(source.position),
            Quaternion.Inverse(rootTransform.rotation) * source.rotation));
        _entities.AddComponentData(entity, new LocalToWorld {Value = Frame(source)});
        return entity;
    }

    private static Matrix4x4 Frame(Transform transform) =>
        Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);

    /// Mesh renderers that move with the root. Sign arms turn by themselves, so they are left out.
    private static IEnumerable<MeshRenderer> Renderers(Transform root) =>
        root.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled && Pivot(r.transform, root) == root);

    private static Transform Pivot(Transform part, Transform root)
    {
        while (part != root && !part.GetComponent<SignAim>()) part = part.parent;
        return part;
    }

    private void AddMesh(Entity entity, Transform frame, List<MeshRenderer> renderers)
    {
        if (renderers.Count == 0) return;

        var toLocal = Frame(frame).inverse;
        var byMaterial = new Dictionary<Material, List<CombineInstance>>();
        foreach (var renderer in renderers)
        {
            var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            var materials = renderer.sharedMaterials;
            for (var i = 0; i < Mathf.Min(mesh.subMeshCount, materials.Length); i++)
            {
                if (!byMaterial.TryGetValue(materials[i], out var list)) byMaterial[materials[i]] = list = new();
                list.Add(new CombineInstance
                {
                    mesh = mesh, subMeshIndex = i, transform = toLocal * renderer.transform.localToWorldMatrix
                });
            }
        }

        var pieces = byMaterial.Values.Select(list =>
        {
            var piece = new Mesh {indexFormat = IndexFormat.UInt32};
            piece.CombineMeshes(list.ToArray(), true, true);
            return piece;
        }).ToList();

        var combined = new Mesh {name = frame.name, indexFormat = IndexFormat.UInt32};
        combined.CombineMeshes(pieces.Select(p => new CombineInstance {mesh = p}).ToArray(), false, false);
        combined.RecalculateBounds();
        combined.UploadMeshData(false);
        foreach (var piece in pieces) Object.Destroy(piece);
        Keep(combined);

        var parts = byMaterial.Keys.Select((_, i) => new MaterialMeshIndex {MaterialIndex = i, MeshIndex = 0, SubMeshIndex = i})
            .ToArray();
        RenderMeshUtility.AddComponents(entity, _entities,
            new RenderMeshDescription(renderers[0]),
            new RenderMeshArray(byMaterial.Keys.ToArray(), new[] {combined}, parts),
            MaterialMeshInfo.FromMaterialMeshIndexRange(0, parts.Length));
    }

    private BlobAssetReference<Collider> CreateCollider(Transform frame, IEnumerable<UnityEngine.Collider> sources)
    {
        var shapes = sources.Where(c => c.enabled && !c.isTrigger).Select(c => CreateShape(frame, c))
            .Where(c => c.IsCreated).ToList();
        if (shapes.Count == 0) return default;
        if (shapes.Count == 1) return Keep(shapes[0]);

        using var children = new NativeArray<CompoundCollider.ColliderBlobInstance>(
            shapes.Select(s => new CompoundCollider.ColliderBlobInstance
                {Collider = s, CompoundFromChild = RigidTransform.identity}).ToArray(), Allocator.Temp);
        var compound = CompoundCollider.Create(children);
        foreach (var shape in shapes) shape.Dispose();
        return Keep(compound);
    }

    private static BlobAssetReference<Collider> CreateShape(Transform frame, UnityEngine.Collider source)
    {
        var isCharacter = source.GetComponentInParent<Npc>(true) || source.GetComponentInParent<WildNpc>(true);
        var filter = Layers.Filter(isCharacter ? Layers.Character : 1u << source.gameObject.layer);
        var material = CreateMaterial(source);
        var toLocal = Frame(frame).inverse * source.transform.localToWorldMatrix;
        quaternion rotation = Quaternion.Inverse(frame.rotation) * source.transform.rotation;
        var scale = source.transform.lossyScale;

        switch (source)
        {
            case UnityEngine.BoxCollider box:
                var size = math.max(math.abs(Vector3.Scale(box.size, scale)), .02f);
                return BoxCollider.Create(new BoxGeometry
                {
                    Center = toLocal.MultiplyPoint3x4(box.center), Orientation = rotation, Size = size,
                    BevelRadius = math.min(BevelRadius, math.cmin(size) * .25f)
                }, filter, material);

            case UnityEngine.SphereCollider sphere:
                return SphereCollider.Create(new SphereGeometry
                {
                    Center = toLocal.MultiplyPoint3x4(sphere.center),
                    Radius = sphere.radius * math.cmax(math.abs(scale))
                }, filter, material);

            case UnityEngine.CapsuleCollider capsule:
                var axis = new Vector3 {[capsule.direction] = 1f};
                var width = Vector3.Scale(Vector3.one - axis, scale);
                var radius = capsule.radius * math.cmax(math.abs(width));
                var half = math.max(0f, capsule.height * .5f * math.abs(scale[capsule.direction]) - radius);
                var direction = math.rotate(rotation, axis) * half;
                float3 center = toLocal.MultiplyPoint3x4(capsule.center);
                return CapsuleCollider.Create(new CapsuleGeometry
                    {Vertex0 = center - direction, Vertex1 = center + direction, Radius = radius}, filter, material);

            case UnityEngine.MeshCollider {sharedMesh: not null} mesh:
                return CreateMeshShape(mesh, toLocal, filter, material);

            default:
                return default;
        }
    }

    private static BlobAssetReference<Collider> CreateMeshShape(UnityEngine.MeshCollider source, Matrix4x4 toLocal,
        CollisionFilter filter, PhysicsMaterial material)
    {
        using var points = new NativeArray<float3>(
            source.sharedMesh.vertices.Select(v => (float3) toLocal.MultiplyPoint3x4(v)).ToArray(), Allocator.Temp);
        if (source.convex)
            return ConvexCollider.Create(points,
                new ConvexHullGenerationParameters {BevelRadius = BevelRadius, SimplificationTolerance = .01f}, filter,
                material);

        var indices = source.sharedMesh.triangles;
        using var triangles = new NativeArray<int3>(indices.Length / 3, Allocator.Temp);
        var writable = triangles;
        for (var i = 0; i < writable.Length; i++)
            writable[i] = new int3(indices[i * 3], indices[i * 3 + 1], indices[i * 3 + 2]);
        return MeshCollider.Create(points, triangles, filter, material);
    }

    /// Unity's default physics material is friction .6. The project's own materials are Ice and Island.
    private static PhysicsMaterial CreateMaterial(UnityEngine.Collider source)
    {
        var material = PhysicsMaterial.Default;
        var original = source.sharedMaterial;
        material.Friction = original ? original.dynamicFriction : .6f;
        material.Restitution = original ? original.bounciness : 0f;
        material.FrictionCombinePolicy = original && original.frictionCombine == PhysicsMaterialCombine.Maximum
            ? PhysicsMaterial.CombinePolicy.Maximum
            : PhysicsMaterial.CombinePolicy.ArithmeticMean;
        material.RestitutionCombinePolicy = original && original.bounceCombine == PhysicsMaterialCombine.Maximum
            ? PhysicsMaterial.CombinePolicy.Maximum
            : PhysicsMaterial.CombinePolicy.ArithmeticMean;
        return material;
    }
}
