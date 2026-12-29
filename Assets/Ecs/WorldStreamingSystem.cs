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
        private const int TilesPerSquare = 4;

        /// Metres of snow between the last tiny island and the ice.
        private const float LastIsland = 30f;

        /// Extra tiles kept beyond the view distance so turning around doesn't reload them.
        private const int UnloadMargin = 2;

        /// Tiles in every direction that are drawn in full detail.
        private const int FineDistance = 3;
        private int2 _detailCenter = int.MaxValue;
        private int _detailTiles;

        public struct LiveTile
        {
            public Entity Entity;
            public Mesh Mesh;
            public BatchMeshID MeshId;
        }

        private readonly Dictionary<int2, LiveTile> _tiles = new();

        /// Height, base and packing of tiles that were changed and then left behind.
        private readonly Dictionary<int2, ushort[]> _tracks = new();

        /// Squares whose tiny island, sign or hedgehog is there already.
        private readonly HashSet<int2> _furnished = new();
        private readonly List<int2> _bare = new();
        private int2 _contentCenter = int.MaxValue;
        private float _contentReach;

        private readonly HashSet<int2> _iceCells = new();
        private readonly List<float3> _reserved = new();
        private readonly Stack<(Mesh mesh, BatchMeshID id)> _spareMeshes = new();
        private readonly List<int2> _missing = new();
        private NativeArray<ushort> _indices;
        private Random _random;
        private int2 _iceCenter = int.MaxValue;

        private readonly Queue<(BlobAssetReference<Collider> collider, double since)> _released = new();

        public int LoadedTiles => _tiles.Count;

        /// The tiles that are drawn, and a number that changes whenever they do.
        public Dictionary<int2, LiveTile>.KeyCollection Tiles => _tiles.Keys;
        public int TilesVersion { get; private set; }
        public bool HasTile(int2 tile) => _tiles.ContainsKey(tile);

        /// Metres that one can see through the haze. Whatever stands on the snow is there before it comes into sight.
        public float Sight { get; set; }

        /// Loads the world around this place instead of around the player, for looking at something far away.
        public float3? Focus { get; set; }

        /// True once every tile in view exists.
        public bool IsReady { get; private set; }

        /// Tiles the player has changed, for saving.
        public Dictionary<int2, ushort[]> CollectTracks()
        {
            CompleteDependency();
            var field = SystemAPI.GetSingleton<SnowField>();
            foreach (var tile in field.Touched)
                if (field.Loaded.Contains(tile))
                    _tracks[tile] = Copy(field, tile);
            return _tracks;
        }

        /// Puts saved snow back. Call before the tiles are loaded.
        public void RestoreTrack(int2 tile, ushort[] track)
        {
            // Tracks from before the snow became finer don't fit any more.
            if (track.Length == TrackSize * 3) _tracks[tile] = track;
        }

        /// Forgets the whole world, for when the scene is loaded again.
        public void Clear()
        {
            Focus = null;
            CompleteDependency();
            UnloadTiles(int.MaxValue / 2, 0);
            _tracks.Clear();
            _furnished.Clear();
            _contentCenter = int.MaxValue;
            Sight = 0f;
            _iceCells.Clear();
            _reserved.Clear();
            _iceCenter = int.MaxValue;
            _random = default;
            IsReady = false;
        }

        public void ClearTracks() => _tracks.Clear();

        /// Keeps a circle free from tiny islands, for the big islands and the places where the story happens.
        public void Reserve(float x, float z, float radius) => _reserved.Add(new float3(x, z, radius));

        protected override void OnCreate()
        {
            _indices = SnowMesh.CreateIndices(Allocator.Persistent);
            EntityManager.CreateSingleton(SnowField.Create());
            RequireForUpdate<WorldSettings>();
            RequireForUpdate<SnowSettings>();
            RequireForUpdate<Player>();
        }

        protected override void OnDestroy()
        {
            _indices.Dispose();
            SystemAPI.GetSingleton<SnowField>().Dispose();
            foreach (var tile in _tiles.Values) UnityEngine.Object.DestroyImmediate(tile.Mesh);
            foreach (var (mesh, _) in _spareMeshes) UnityEngine.Object.DestroyImmediate(mesh);
            foreach (var owner in SystemAPI.Query<RefRO<SnowColliderOwner>>()) owner.ValueRO.Value.Dispose();
            DisposeReleased(double.MaxValue);
        }

        protected override void OnUpdate()
        {
            var world = SystemAPI.GetSingleton<WorldSettings>();
            if (_random.state == 0) _random = new Random(math.max(1u, world.Seed));

            CompleteDependency();
            // The islands have to be in the physics world before anything is placed around them.
            if (!SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physics) || physics.NumBodies == 0) return;

            var position = Focus ??
                SystemAPI.GetComponent<LocalTransform>(SystemAPI.GetSingletonEntity<Player>()).Position;
            var center = SnowField.Tile(position.xz);

            DisposeReleased(SystemAPI.Time.ElapsedTime - 1.0);
            LoadIce(position, world);
            UnloadTiles(center, world.ViewDistance + UnloadMargin);
            LoadTiles(center, world);
            LoadContents(position.xz, world);
            ChooseDetail(center);
            FurnishIslands(world, physics);
        }

        /// Truncates towards zero, like the original AlignToGrid.
        private static int2 Cell(float3 position, float size) => (int2) (position.xz / size);

        private static float3 Origin(int2 cell, float size, float height = 0f) =>
            new float3(cell.x * size, height, cell.y * size);

        // ---- Snow ---------------------------------------------------------------------------------

        private void LoadTiles(int2 center, in WorldSettings world)
        {
            ref var field = ref SystemAPI.GetSingletonRW<SnowField>().ValueRW;

            _missing.Clear();
            for (var z = -world.ViewDistance; z <= world.ViewDistance; z++)
            for (var x = -world.ViewDistance; x <= world.ViewDistance; x++)
            {
                var tile = center + new int2(x, z);
                if (!_tiles.ContainsKey(tile)) _missing.Add(tile);
            }

            IsReady = _missing.Count == 0;
            if (IsReady) return;

            _missing.Sort((a, b) => math.lengthsq(a - center).CompareTo(math.lengthsq(b - center)));
            var count = math.min(_missing.Count, world.MaxTilesPerFrame);
            using var tiles = new NativeArray<int2>(_missing.GetRange(0, count).ToArray(), Allocator.TempJob);
            FillAround(field, tiles);

            using var vertices = new NativeArray<SnowVertex>(count * SnowMesh.VertexCount, Allocator.TempJob);
            using var colliders = new NativeArray<BlobAssetReference<Collider>>(count, Allocator.TempJob);
            var build = new BuildVerticesJob {Tiles = tiles, Field = field, Vertices = vertices}.Schedule(count, 1);
            new BuildCollidersJob {Tiles = tiles, Field = field, Colliders = colliders}.Schedule(count, 1, build).Complete();

            using var entities = EntityManager.Instantiate(world.SnowTile, count, Allocator.Temp);
            for (var i = 0; i < count; i++)
                AddTile(entities[i], tiles[i], colliders[i],
                    vertices.GetSubArray(i * SnowMesh.VertexCount, SnowMesh.VertexCount));
            TilesVersion++;
        }

        /// Close to the player every vertex is drawn.
        private void ChooseDetail(int2 center)
        {
            if (math.all(center == _detailCenter) && _detailTiles == _tiles.Count) return;
            _detailCenter = center;
            _detailTiles = _tiles.Count;
            foreach (var (tile, info) in SystemAPI.Query<RefRO<SnowTile>, RefRW<MaterialMeshInfo>>())
                info.ValueRW.SubMesh = math.cmax(math.abs(tile.ValueRO.Cell - center)) <= FineDistance
                    ? SnowMesh.Fine
                    : SnowMesh.Coarse;
        }

        /// A tile shows the first vertices of its neighbours, so their heights have to be there too.
        private void FillAround(SnowField field, NativeArray<int2> tiles)
        {
            using var empty = new NativeList<int2>(Allocator.TempJob);
            foreach (var tile in tiles)
                for (var z = -1; z <= 1; z++)
                for (var x = -1; x <= 1; x++)
                {
                    var near = tile + new int2(x, z);
                    if (field.Loaded.Add(near)) empty.Add(near);
                }

            if (empty.Length == 0) return;
            new FillTilesJob
            {
                Tiles = empty.AsArray(), Settings = SystemAPI.GetSingleton<SnowSettings>(), Height = field.Height,
                Base = field.Base, Packed = field.Packed
            }.Schedule(empty.Length, 1).Complete();

            foreach (var tile in empty)
            {
                if (!_tracks.TryGetValue(tile, out var track)) continue;
                field.Touched.Add(tile);
                ForEachVertex(tile, (i, k) =>
                {
                    field.Height[i] = math.f16tof32(track[k]);
                    field.Base[i] = math.f16tof32(track[k + TrackSize]);
                    field.Packed[i] = math.f16tof32(track[k + 2 * TrackSize]);
                });
            }
        }

        private const int TrackSize = SnowField.CellsPerTile * SnowField.CellsPerTile;

        private static ushort[] Copy(SnowField field, int2 tile)
        {
            var track = new ushort[TrackSize * 3];
            ForEachVertex(tile, (i, k) =>
            {
                track[k] = (ushort) math.f32tof16(field.Height[i]);
                track[k + TrackSize] = (ushort) math.f32tof16(field.Base[i]);
                track[k + 2 * TrackSize] = (ushort) math.f32tof16(field.Packed[i]);
            });
            return track;
        }

        private static void ForEachVertex(int2 tile, System.Action<int, int> action)
        {
            var corner = tile * SnowField.CellsPerTile;
            var k = 0;
            for (var z = 0; z < SnowField.CellsPerTile; z++)
            for (var x = 0; x < SnowField.CellsPerTile; x++)
                action(SnowField.Index(corner.x + x, corner.y + z), k++);
        }

        private void AddTile(Entity entity, int2 tile, BlobAssetReference<Collider> collider,
            NativeArray<SnowVertex> vertices)
        {
            var graphics = World.GetExistingSystemManaged<EntitiesGraphicsSystem>();
            var (mesh, id) = _spareMeshes.Count > 0 ? _spareMeshes.Pop() : default;
            if (mesh == null)
            {
                mesh = SnowMesh.Create(_indices);
                id = graphics?.RegisterMesh(mesh) ?? default;
            }

            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Length, 0, SnowMesh.Fast);

            EntityManager.AddComponentData(entity, new SnowColliderOwner {Value = collider});
            EntityManager.SetComponentData(entity, new PhysicsCollider {Value = collider});
            EntityManager.SetComponentData(entity, LocalTransform.FromPosition(Origin(tile, SnowField.TileSize)));
            EntityManager.SetComponentData(entity, new SnowTile {Cell = tile, Mesh = id});
            if (EntityManager.HasComponent<MaterialMeshInfo>(entity))
            {
                var info = EntityManager.GetComponentData<MaterialMeshInfo>(entity);
                info.MeshID = id;
                EntityManager.SetComponentData(entity, info);
            }

            _tiles[tile] = new LiveTile {Entity = entity, Mesh = mesh, MeshId = id};
        }

        private void UnloadTiles(int2 center, int distance)
        {
            var far = new List<int2>();
            foreach (var tile in _tiles.Keys)
                if (math.cmax(math.abs(tile - center)) > distance)
                    far.Add(tile);

            foreach (var tile in far)
            {
                var live = _tiles[tile];
                var collider = EntityManager.GetComponentData<SnowColliderOwner>(live.Entity).Value;
                EntityManager.DestroyEntity(live.Entity);
                EntityManager.RemoveComponent<SnowColliderOwner>(live.Entity);
                _released.Enqueue((collider, SystemAPI.Time.ElapsedTime));
                _spareMeshes.Push((live.Mesh, live.MeshId));
                _tiles.Remove(tile);
            }

            if (far.Count == 0) return;
            TilesVersion++;

            // Heights reach one tile further than the meshes.
            ref var field = ref SystemAPI.GetSingletonRW<SnowField>().ValueRW;
            using var loaded = field.Loaded.ToNativeArray(Allocator.Temp);
            foreach (var tile in loaded)
            {
                if (math.cmax(math.abs(tile - center)) <= distance + 1) continue;
                if (field.Touched.Contains(tile)) _tracks[tile] = Copy(field, tile);
                field.Loaded.Remove(tile);
                field.Touched.Remove(tile);
            }
        }

        /// The physics world points at a collider until it is built again, and others may still cast rays before that.
        private void DisposeReleased(double before)
        {
            while (_released.Count > 0 && _released.Peek().since <= before) _released.Dequeue().collider.Dispose();
        }

        public Mesh GetMesh(int2 tile) => _tiles.TryGetValue(tile, out var live) ? live.Mesh : null;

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

        /// Furnishes the closest squares first, a few in every frame.
        private void LoadContents(float2 around, in WorldSettings world)
        {
            const float size = TilesPerSquare * SnowField.TileSize;
            const int perFrame = 12;

            var center = (int2) math.floor(around / size);
            var reach = math.max((world.ViewDistance + 1) * SnowField.TileSize, Sight + size);
            if (math.any(center != _contentCenter) || reach != _contentReach)
            {
                (_contentCenter, _contentReach) = (center, reach);
                _bare.Clear();
                var squares = (int) math.ceil(reach / size) + 1;
                var last = (int) math.ceil(SnowMath.SnowEnds / size);
                for (var z = -squares; z <= squares; z++)
                for (var x = -squares; x <= squares; x++)
                {
                    var square = center + new int2(x, z);
                    if (math.cmax(math.abs(square)) > last || _furnished.Contains(square)) continue;
                    var away = math.max(0, math.abs(new int2(x, z)) - 1);
                    if (math.length(away) * size <= reach) _bare.Add(square);
                }

                _bare.Sort((a, b) => math.lengthsq(b - center).CompareTo(math.lengthsq(a - center)));
            }

            for (var i = 0; i < perFrame && _bare.Count > 0; i++)
            {
                var square = _bare[^1];
                _bare.RemoveAt(_bare.Count - 1);
                if (_furnished.Add(square)) AddContents(square, world);
            }

            IsReady &= _bare.Count == 0;
        }

        /// As far as there is snow, every square of 40 m has a tiny island, or now and then a sign or a hedgehog. The seed alone decides what goes
        /// where, so the world is the same however the player travels through it.
        private void AddContents(int2 square, in WorldSettings world)
        {
            var random = Random.CreateFromIndex(math.hash(new int3(square, (int) world.Seed)));
            var tile = square * TilesPerSquare + random.NextInt2(TilesPerSquare - 1);

            // Nobody lives on the ice.
            var position = Origin(tile, SnowField.TileSize);
            if (math.length(position.xz) > SnowMath.SnowEnds - LastIsland || IsReserved(position.xz)) return;

            var kind = random.NextFloat();
            if (kind < .86f) AddTinyIsland(position, random);
            else Place(kind < .93f ? world.WaySign : world.WildNpc, position, quaternion.identity);
        }

        private bool IsReserved(float2 position)
        {
            foreach (var place in _reserved)
                if (math.distance(place.xy, position) < place.z)
                    return true;
            return false;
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

        private void AddTinyIsland(float3 position, Random random)
        {
            var prefabs = SystemAPI.GetSingletonBuffer<TinyIslandPrefab>(true);
            if (prefabs.Length == 0) return;

            var choice = prefabs[random.NextInt(prefabs.Length)];
            position.y = choice.Height;
            EntityManager.AddComponentData(Spawn(choice.Value, position, choice.Rotation),
                new PendingForest {Random = new Random(random.NextUInt(1, uint.MaxValue))});
        }

        /// Puts the sign, the hedgehog and the trees on new tiny islands. The trees are a port of WildForrestGenerator.
        private void FurnishIslands(in WorldSettings world, in PhysicsWorldSingleton physics)
        {
            if (SystemAPI.QueryBuilder().WithAll<PendingForest>().Build().IsEmpty) return;

            const float reach = SnowField.TileSize * 2f;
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

    /// Uploads the tiles whose snow has changed to the GPU.
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateBefore(typeof(EntitiesGraphicsSystem))]
    public partial class SnowMeshSystem : SystemBase
    {
        protected override void OnCreate() => RequireForUpdate<SnowField>();

        protected override void OnUpdate()
        {
            CompleteDependency();
            var field = SystemAPI.GetSingletonRW<SnowField>().ValueRW;
            if (field.StaleMeshes.IsEmpty) return;

            using var tiles = field.StaleMeshes.ToNativeArray(Allocator.TempJob);
            field.StaleMeshes.Clear();
            using var vertices = new NativeArray<SnowVertex>(tiles.Length * SnowMesh.VertexCount, Allocator.TempJob,
                NativeArrayOptions.UninitializedMemory);
            new BuildVerticesJob {Tiles = tiles, Field = field, Vertices = vertices}.Schedule(tiles.Length, 1).Complete();

            var streaming = World.GetExistingSystemManaged<WorldStreamingSystem>();
            for (var i = 0; i < tiles.Length; i++)
            {
                var mesh = streaming.GetMesh(tiles[i]);
                if (mesh != null)
                    mesh.SetVertexBufferData(vertices, i * SnowMesh.VertexCount, 0, SnowMesh.VertexCount, 0, SnowMesh.Fast);
            }
        }
    }
}
