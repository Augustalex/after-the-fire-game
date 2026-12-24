using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine.Rendering;
using Mesh = UnityEngine.Mesh;

namespace AfterTheFire
{
    /// A tiny island whose trees haven't been planted yet. They wait until the island is in the physics world.
    public struct PendingForest : IComponentData
    {
        public Random Random;
    }

    /// Things a tiny island prefab carries with it.
    public struct IslandContent : IBufferElementData
    {
        public bool IsSign;
        public float3 Position;
        public quaternion Rotation;
    }

    /// Creates snow, ice, tiny islands, signs and lost hedgehogs around the player, and unloads snow left far behind.
    /// Replaces ProceduralLandscapeGenerator, which kept every tile forever.
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(FixedStepSimulationSystemGroup))]
    [UpdateBefore(typeof(TransformSystemGroup))]
    public partial class WorldStreamingSystem : SystemBase
    {
        private const float IceCellSize = 100f;
        private const float IceLevel = -4.5f;
        private const float ItemCellSize = 80f;
        private const float ForestCellSize = 40f;

        /// Extra tiles kept beyond the view distance so turning around doesn't reload them.
        private const int UnloadMargin = 2;

        private struct LiveTile
        {
            public Entity Entity;
            public Mesh Mesh;
            public BatchMeshID MeshId;
        }

        private readonly Dictionary<int2, LiveTile> _tiles = new();
        private readonly Dictionary<int2, float[]> _tracks = new();
        private readonly HashSet<int2> _visited = new();
        private readonly HashSet<int2> _iceCells = new();
        private readonly HashSet<int2> _itemCells = new();
        private readonly HashSet<int2> _forestCells = new();
        private readonly Stack<(Mesh mesh, BatchMeshID id)> _spareMeshes = new();
        private readonly List<int2> _missing = new();
        private NativeArray<ushort> _indices;
        private Random _random;
        private int2 _iceCenter = int.MaxValue;

        public int LoadedTiles => _tiles.Count;

        /// True once every tile in view exists.
        public bool IsReady { get; private set; }

        /// Lets the bootstrap claim cells that already have ice in the scene.
        public void MarkIce(float3 position) => _iceCells.Add(Cell(position, IceCellSize));

        protected override void OnCreate()
        {
            _indices = SnowMesh.CreateIndices(Allocator.Persistent);
            RequireForUpdate<WorldSettings>();
            RequireForUpdate<SnowSettings>();
            RequireForUpdate<Player>();
        }

        protected override void OnDestroy()
        {
            _indices.Dispose();
            foreach (var tile in _tiles.Values) UnityEngine.Object.DestroyImmediate(tile.Mesh);
            foreach (var (mesh, _) in _spareMeshes) UnityEngine.Object.DestroyImmediate(mesh);
            foreach (var owner in SystemAPI.Query<RefRO<SnowColliderOwner>>()) owner.ValueRO.Value.Dispose();
        }

        protected override void OnUpdate()
        {
            var world = SystemAPI.GetSingleton<WorldSettings>();
            if (_random.state == 0) _random = new Random(math.max(1u, world.Seed));

            CompleteDependency();
            // The islands have to be in the physics world before anything is placed around them.
            if (!SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physics) || physics.NumBodies == 0) return;

            var position = SystemAPI.GetComponent<LocalTransform>(SystemAPI.GetSingletonEntity<Player>()).Position;
            var center = Cell(position, SnowMath.TileSize);

            LoadIce(position, world);
            UnloadTiles(center, world.ViewDistance + UnloadMargin);
            LoadTiles(center, world);
            FurnishIslands(world, physics);
        }

        /// Truncates towards zero, like the original AlignToGrid.
        private static int2 Cell(float3 position, float size) => (int2) (position.xz / size);

        private static float3 Origin(int2 cell, float size, float height = 0f) =>
            new float3(cell.x * size, height, cell.y * size);

        // ---- Snow ---------------------------------------------------------------------------------

        private void LoadTiles(int2 center, in WorldSettings world)
        {
            _missing.Clear();
            for (var z = -world.ViewDistance; z <= world.ViewDistance; z++)
            for (var x = -world.ViewDistance; x <= world.ViewDistance; x++)
            {
                var cell = center + new int2(x, z);
                if (!_tiles.ContainsKey(cell)) _missing.Add(cell);
            }

            IsReady = _missing.Count == 0;
            if (IsReady) return;

            _missing.Sort((a, b) => math.lengthsq(a - center).CompareTo(math.lengthsq(b - center)));
            var count = math.min(_missing.Count, world.MaxTilesPerFrame);

            using var cells = new NativeArray<int2>(count, Allocator.TempJob);
            using var hasHeights = new NativeArray<bool>(count, Allocator.TempJob);
            using var heights = new NativeArray<float>(count * SnowMath.VertexCount, Allocator.TempJob);
            using var vertices = new NativeArray<SnowVertex>(count * SnowMath.VertexCount, Allocator.TempJob);
            using var colliders = new NativeArray<BlobAssetReference<Collider>>(count, Allocator.TempJob);

            for (var i = 0; i < count; i++)
            {
                var cellArray = cells;
                cellArray[i] = _missing[i];
                if (!_tracks.TryGetValue(_missing[i], out var saved)) continue;
                var known = hasHeights;
                known[i] = true;
                NativeArray<float>.Copy(saved, 0, heights, i * SnowMath.VertexCount, SnowMath.VertexCount);
            }

            new GenerateTilesJob
            {
                Cells = cells, HasHeights = hasHeights, Settings = SystemAPI.GetSingleton<SnowSettings>(),
                Heights = heights, Vertices = vertices, Colliders = colliders
            }.Schedule(count, 1).Complete();

            using var entities = EntityManager.Instantiate(world.SnowTile, count, Allocator.Temp);
            for (var i = 0; i < count; i++)
                AddTile(entities[i], cells[i], colliders[i],
                    heights.GetSubArray(i * SnowMath.VertexCount, SnowMath.VertexCount),
                    vertices.GetSubArray(i * SnowMath.VertexCount, SnowMath.VertexCount), hasHeights[i]);

            for (var i = 0; i < count; i++)
                if (_visited.Add(cells[i]))
                    AddContents(cells[i], world);
        }

        private void AddTile(Entity entity, int2 cell, BlobAssetReference<Collider> collider,
            NativeArray<float> heights, NativeArray<SnowVertex> vertices, bool hasTracks)
        {
            var graphics = World.GetExistingSystemManaged<EntitiesGraphicsSystem>();
            var (mesh, id) = _spareMeshes.Count > 0 ? _spareMeshes.Pop() : default;
            if (mesh == null)
            {
                mesh = SnowMesh.Create(_indices);
                id = graphics?.RegisterMesh(mesh) ?? default;
            }

            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Length, 0, SnowMesh.Fast);

            var corner = Origin(cell, SnowMath.TileSize) - new float3(SnowMath.PivotOffset, 0f, SnowMath.PivotOffset);
            EntityManager.AddComponentData(entity, new SnowColliderOwner {Value = collider});
            EntityManager.SetComponentData(entity, new PhysicsCollider {Value = collider});
            EntityManager.SetComponentData(entity, LocalTransform.FromPosition(corner));
            EntityManager.SetComponentData(entity, new SnowTile {Cell = cell, Mesh = id});
            EntityManager.SetComponentEnabled<SnowMeshDirty>(entity, false);
            if (EntityManager.HasComponent<MaterialMeshInfo>(entity))
            {
                var info = EntityManager.GetComponentData<MaterialMeshInfo>(entity);
                info.MeshID = id;
                EntityManager.SetComponentData(entity, info);
            }

            EntityManager.GetBuffer<SnowHeight>(entity).Reinterpret<float>().CopyFrom(heights);
            var originals = EntityManager.GetBuffer<SnowOriginalHeight>(entity).Reinterpret<float>();
            originals.CopyFrom(heights);
            if (hasTracks)
            {
                // Tracks were dug below the untouched surface, so work that surface out again.
                var settings = SystemAPI.GetSingleton<SnowSettings>();
                for (var i = 0; i < originals.Length; i++)
                    originals[i] = math.max(heights[i], SnowMath.GroundHeight(
                        Origin(cell, SnowMath.TileSize).xz + SnowMath.VertexOffset(i), settings));
            }

            _tiles[cell] = new LiveTile {Entity = entity, Mesh = mesh, MeshId = id};
        }

        private void UnloadTiles(int2 center, int distance)
        {
            var far = new NativeList<int2>(Allocator.Temp);
            foreach (var cell in _tiles.Keys)
                if (math.cmax(math.abs(cell - center)) > distance)
                    far.Add(cell);

            foreach (var cell in far)
            {
                var tile = _tiles[cell];
                var heights = EntityManager.GetBuffer<SnowHeight>(tile.Entity, true).Reinterpret<float>().AsNativeArray();
                var original = EntityManager.GetBuffer<SnowOriginalHeight>(tile.Entity, true).Reinterpret<float>()
                    .AsNativeArray();
                if (_tracks.ContainsKey(cell) || !heights.ArraysEqual(original)) _tracks[cell] = heights.ToArray();

                var collider = EntityManager.GetComponentData<SnowColliderOwner>(tile.Entity).Value;
                EntityManager.DestroyEntity(tile.Entity);
                EntityManager.RemoveComponent<SnowColliderOwner>(tile.Entity);
                collider.Dispose();

                _spareMeshes.Push((tile.Mesh, tile.MeshId));
                _tiles.Remove(cell);
            }
        }

        public Mesh GetMesh(int2 cell) => _tiles.TryGetValue(cell, out var tile) ? tile.Mesh : null;

        // ---- Ice ----------------------------------------------------------------------------------

        private void LoadIce(float3 position, in WorldSettings world)
        {
            var center = Cell(position, IceCellSize);
            if (math.all(center == _iceCenter)) return;
            _iceCenter = center;

            for (var z = -world.ViewDistance; z <= world.ViewDistance; z++)
            for (var x = -world.ViewDistance; x <= world.ViewDistance; x++)
            {
                var cell = center + new int2(x, z);
                if (!_iceCells.Add(cell)) continue;
                EntityManager.SetComponentData(EntityManager.Instantiate(world.IceTile),
                    LocalTransform.FromPosition(Origin(cell, IceCellSize, IceLevel)));
            }
        }

        // ---- Islands, signs and hedgehogs ---------------------------------------------------------

        private void AddContents(int2 cell, in WorldSettings world)
        {
            var position = Origin(cell, SnowMath.TileSize);
            var forestCell = Cell(position, ForestCellSize);
            var itemCell = Cell(position, ItemCellSize);

            if (_random.NextFloat() < .28f && !_forestCells.Contains(forestCell) &&
                !_itemCells.Contains(itemCell) && !IslandWithin(position, 20f))
            {
                _forestCells.Add(forestCell);
                AddTinyIsland(position, world);
                return;
            }

            var itemPosition = Origin(itemCell, ItemCellSize);
            if (_itemCells.Contains(itemCell) || IslandWithin(itemPosition, 100f)) return;

            var isSign = math.length(position) > 150f && _random.NextFloat() < .3f;
            if (!isSign && _random.NextFloat() >= .3f) return;

            _itemCells.Add(itemCell);
            Place(isSign ? world.WaySign : world.WildNpc, itemPosition, quaternion.identity);
        }

        private bool IslandWithin(float3 position, float radius)
        {
            foreach (var cell in _forestCells)
                if (math.distance(Origin(cell, ForestCellSize), position) < radius)
                    return true;

            if (!SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physics)) return false;
            return physics.CheckSphere(position, radius, Layers.Query(Layers.Island));
        }

        /// Stands an object on whatever is highest: the snow or the ice.
        private void Place(Entity prefab, float3 position, quaternion rotation)
        {
            position.y = math.max(IceLevel + .5f,
                SnowMath.GroundHeight(position.xz, SystemAPI.GetSingleton<SnowSettings>()));
            Spawn(prefab, position, rotation);
        }

        private Entity Spawn(Entity prefab, float3 position, quaternion rotation)
        {
            var entity = EntityManager.Instantiate(prefab);
            var transform = EntityManager.GetComponentData<LocalTransform>(prefab);
            transform.Position = position;
            transform.Rotation = rotation;
            EntityManager.SetComponentData(entity, transform);

            if (EntityManager.HasComponent<Sway>(entity))
            {
                var sway = EntityManager.GetComponentData<Sway>(entity);
                sway.Rest = rotation;
                EntityManager.SetComponentData(entity, sway);
            }

            if (EntityManager.HasComponent<WildTree>(entity))
            {
                var tree = EntityManager.GetComponentData<WildTree>(entity);
                tree.Random = new Random(_random.NextUInt(1, uint.MaxValue));
                EntityManager.SetComponentData(entity, tree);
            }

            if (EntityManager.HasComponent<Zone>(entity))
            {
                // On a prefab the zone's centre is relative to the object.
                var zone = EntityManager.GetComponentData<Zone>(entity);
                zone.Center = position + math.rotate(rotation, zone.Center);
                zone.Rotation = rotation;
                EntityManager.SetComponentData(entity, zone);
            }

            AimArms(entity, position, rotation);
            return entity;
        }

        private void AimArms(Entity sign, float3 position, quaternion rotation)
        {
            if (!EntityManager.HasBuffer<LinkedEntityGroup>(sign)) return;
            using var parts = EntityManager.GetBuffer<LinkedEntityGroup>(sign, true).ToNativeArray(Allocator.Temp);
            foreach (var part in parts)
            {
                if (!EntityManager.HasComponent<SignArm>(part.Value)) continue;
                var arm = EntityManager.GetComponentData<SignArm>(part.Value);
                var direction = (arm.Target - position) * new float3(1f, 0f, 1f);
                var transform = EntityManager.GetComponentData<LocalTransform>(part.Value);
                transform.Rotation = math.mul(math.conjugate(rotation),
                    quaternion.LookRotationSafe(direction, math.up()));
                EntityManager.SetComponentData(part.Value, transform);
            }
        }

        private void AddTinyIsland(float3 position, in WorldSettings world)
        {
            var prefabs = SystemAPI.GetSingletonBuffer<TinyIslandPrefab>(true);
            if (prefabs.Length == 0) return;

            var choice = prefabs[_random.NextInt(prefabs.Length)];
            position.y = choice.Height;
            EntityManager.AddComponentData(Spawn(choice.Value, position, choice.Rotation),
                new PendingForest {Random = new Random(_random.NextUInt(1, uint.MaxValue))});
        }

        /// Puts the sign, the hedgehog and the trees on new tiny islands. The trees are a port of WildForrestGenerator.
        private void FurnishIslands(in WorldSettings world, in PhysicsWorldSingleton physics)
        {
            if (SystemAPI.QueryBuilder().WithAll<PendingForest>().Build().IsEmpty) return;

            const float reach = SnowMath.TileSize * 2f;
            const float treeSpacing = 3.2f;
            const float jitterGrid = 1.5f;
            const int triesPerTree = 5;

            var spots = new NativeList<float3>(Allocator.Temp);
            var planted = new NativeList<Entity>(Allocator.Temp);
            var contents = new NativeList<IslandContent>(Allocator.Temp);
            foreach (var (pending, transform, furniture, entity) in SystemAPI
                         .Query<RefRW<PendingForest>, RefRO<LocalTransform>, DynamicBuffer<IslandContent>>()
                         .WithEntityAccess())
            {
                if (physics.GetRigidBodyIndex(entity) < 0) continue;
                planted.Add(entity);

                var firstContent = contents.Length;
                foreach (var item in furniture)
                {
                    var placed = item;
                    placed.Position += transform.ValueRO.Position;
                    if (CastDown(physics, placed.Position.xz, Layers.Island | Layers.Ice, out var floor))
                        placed.Position.y = floor.Position.y;
                    contents.Add(placed);
                }

                ref var random = ref pending.ValueRW.Random;
                var taken = new NativeHashSet<int2>(32, Allocator.Temp);
                var tries = random.NextInt(4, 12) * triesPerTree;
                for (var i = 0; i < tries; i++)
                {
                    var spot = transform.ValueRO.Position.xz + random.NextFloat2(-reach, reach);
                    spot -= math.fmod(spot, jitterGrid);
                    spot += random.NextFloat2Direction() * math.sqrt(random.NextFloat());
                    if (taken.Contains((int2) (spot / treeSpacing))) continue;

                    if (!CastDown(physics, spot, Layers.Island | Layers.Ice, out var hit)) continue;
                    if (!IsKind(hit.Entity, SurfaceKind.Island)) continue;
                    if (SignWithin(contents, firstContent, hit.Position, 2f)) continue;

                    taken.Add((int2) (spot / treeSpacing));
                    spots.Add(hit.Position);
                }
            }

            var prefabs = SystemAPI.GetSingletonBuffer<TreePrefab>(true).ToNativeArray(Allocator.Temp);
            foreach (var spot in spots)
                if (prefabs.Length > 0)
                    Spawn(prefabs[_random.NextInt(prefabs.Length)].Value, spot,
                        quaternion.RotateY(_random.NextFloat(0f, 2f * math.PI)));

            foreach (var content in contents)
                Spawn(content.IsSign ? world.WaySign : world.WildNpc, content.Position, content.Rotation);

            EntityManager.RemoveComponent<PendingForest>(planted.AsArray());
        }

        private bool IsKind(Entity entity, SurfaceKind kind) =>
            SystemAPI.HasComponent<Surface>(entity) && SystemAPI.GetComponent<Surface>(entity).Kind == kind;

        private static bool CastDown(in PhysicsWorldSingleton physics, float2 spot, uint layers, out RaycastHit hit) =>
            physics.CastRay(new RaycastInput
            {
                Start = new float3(spot.x, 6f, spot.y), End = new float3(spot.x, -4f, spot.y),
                Filter = Layers.Query(layers)
            }, out hit);

        private static bool SignWithin(NativeList<IslandContent> contents, int first, float3 position, float radius)
        {
            for (var i = first; i < contents.Length; i++)
                if (contents[i].IsSign && math.distance(contents[i].Position, position) < radius)
                    return true;
            return false;
        }
    }

    /// Uploads the tiles the ball has changed to the GPU.
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateBefore(typeof(EntitiesGraphicsSystem))]
    public partial class SnowMeshSystem : SystemBase
    {
        protected override void OnCreate() => RequireForUpdate<SnowSettings>();

        protected override void OnUpdate()
        {
            CompleteDependency();
            var lag = SystemAPI.GetSingleton<SnowSettings>().RenderLag;
            var heights = new NativeList<float>(Allocator.TempJob);
            var cells = new NativeList<int2>(Allocator.Temp);

            foreach (var (tile, snapshotState, snapshots, entity) in SystemAPI
                         .Query<RefRO<SnowTile>, RefRW<SnowSnapshotState>, DynamicBuffer<SnowSnapshot>>()
                         .WithAll<SnowMeshDirty>().WithEntityAccess())
            {
                SystemAPI.SetComponentEnabled<SnowMeshDirty>(entity, false);
                ref var queue = ref snapshotState.ValueRW;
                if (queue.Count == 0) continue;

                // Full queue: show the oldest. Otherwise the ball has left or just arrived, and DeformJob decides.
                if (queue.Count <= lag && !queue.Draining) continue;

                var source = snapshots.Reinterpret<float>().AsNativeArray();
                var slot = queue.First * SnowMath.VertexCount;
                heights.AddRange(source.GetSubArray(slot, SnowMath.VertexCount));
                cells.Add(tile.ValueRO.Cell);
                queue.First = (queue.First + 1) % (lag + 1);
                queue.Count--;
            }

            if (cells.Length > 0) Upload(heights, cells);
            heights.Dispose();
        }

        private void Upload(NativeList<float> heights, NativeList<int2> cells)
        {
            using var vertices = new NativeArray<SnowVertex>(heights.Length, Allocator.TempJob);
            new BuildVerticesJob {Heights = heights.AsArray(), Vertices = vertices}.Schedule(cells.Length, 1).Complete();

            var streaming = World.GetExistingSystemManaged<WorldStreamingSystem>();
            for (var i = 0; i < cells.Length; i++)
            {
                var mesh = streaming.GetMesh(cells[i]);
                if (mesh != null)
                    mesh.SetVertexBufferData(vertices, i * SnowMath.VertexCount, 0, SnowMath.VertexCount, 0, SnowMesh.Fast);
            }
        }
    }
}
