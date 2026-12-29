using System.Collections.Generic;
using System.Linq;
using AfterTheFire;
using DeformationSnow;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;
using Collider = Unity.Physics.Collider;
using PhysicsMaterial = Unity.Physics.Material;
using SphereCollider = Unity.Physics.SphereCollider;

/// Starts the entity world: turns the prefabs, the player and the scene's islands into entities. From then on
/// WorldStreamingSystem creates the landscape.
[DefaultExecutionOrder(-1000)]
public class ProceduralLandscapeGenerator : MonoBehaviour
{
    private const float FixedStep = 1f / 60f;
    private const float IceSurface = -4f;

    /// The Gallery has cliffs all around, and the only bridge is broken.
    public static readonly SnowDrift GalleryDrift = new()
    {
        Foot = new float2(-128f, 128f), Top = new float2(-102.5f, 131.5f), Height = 5.6f, Width = 7f
    };

    /// Far out in the south there is nothing but snow and wind.
    private static readonly SnowDrift[] Dunes =
    {
        new() {Foot = new float2(-104f, -196f), Top = new float2(-78f, -216f), Height = 6.5f, Width = 24f},
        new() {Foot = new float2(-14f, -214f), Top = new float2(-38f, -240f), Height = 9f, Width = 27f},
        new() {Foot = new float2(-118f, -262f), Top = new float2(-92f, -280f), Height = 8f, Width = 26f},
        new() {Foot = new float2(-22f, -292f), Top = new float2(-52f, -300f), Height = 7f, Width = 24f}
    };

    public GenerationData generationData;
    public GameObject wildNpcTemplate;
    public GameObject waySignTemplate;
    public GameObject terrainTemplate;
    public GameObject iceTemplate;
    public GameObject tinyIslandTemplate;
    public Transform followTarget;

    [Tooltip("Snow tiles of 10 m to keep in every direction around the player.")]
    public int viewDistance = 8;

    [Tooltip("0 gives a new world every time a new game starts.")]
    public uint seed;

    private EntityManager _entities;
    private EntityConverter _converter;
    private SnowSettings _snow;
    private readonly List<Entity> _owned = new();

    public bool IsReady() =>
        World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<WorldStreamingSystem>()?.IsReady ?? false;

    private void Awake()
    {
        var world = World.DefaultGameObjectInjectionWorld;
        _entities = world.EntityManager;
        _converter = new EntityConverter(_entities);
        world.GetExistingSystemManaged<FixedStepSimulationSystemGroup>().Timestep = FixedStep;

        SaveGame.Load();
        if (SaveGame.Loaded != null) seed = SaveGame.Loaded.seed;
        if (seed == 0) seed = (uint) UnityEngine.Random.Range(1, int.MaxValue);
        SaveGame.Seed = seed;
        SaveGame.RestoreSnow(world.GetExistingSystemManaged<WorldStreamingSystem>());

        CreateSettings();
        CreatePlayer(FindFirstObjectByType<PlayerModeController>());
        CreateWorldPrefabs();
        ConvertScene();
        gameObject.AddComponent<WorldPresenter>().Setup(this);
    }

    private void OnDestroy()
    {
        GameWorld.Player = Entity.Null;
        ZoneProxy.Clear();
        if (World.DefaultGameObjectInjectionWorld is not {IsCreated: true} world) return;

        world.GetExistingSystemManaged<WorldStreamingSystem>()?.Clear();
        _entities.CompleteAllTrackedJobs();
        using var bodies = _entities.CreateEntityQuery(new EntityQueryDesc
        {
            Any = new ComponentType[] {typeof(Surface), typeof(Zone)}, Options = EntityQueryOptions.IncludePrefab
        }).ToEntityArray(Allocator.Temp);
        foreach (var entity in _owned.Concat(bodies))
            if (_entities.Exists(entity))
                _entities.DestroyEntity(entity);

        // The next game must not look for collisions with things that are gone.
        world.GetExistingSystem<Unity.Physics.Systems.BuildPhysicsWorld>().Update(world.Unmanaged);
        _entities.CompleteAllTrackedJobs();
        _converter.Dispose();
    }

    /// The ball bumps into this from now on. The collider stays where it is, so it only suits things that don't move.
    public Entity MakeSolid(UnityEngine.Collider source) => _converter.ConvertCollider(source);

    // ---- Settings -------------------------------------------------------------------------------

    private void CreateSettings()
    {
        _snow = new SnowSettings
        {
            HeightOffset = generationData.heightOffset,
            CellNoiseScale = generationData.cellNoiseScale,
            PerlinNoiseScale = generationData.perlinNoiseScale,
            PerlinNoiseAmplitude = generationData.perlinNoiseAmplitude,
            PerlinNoiseOffset = generationData.perlinNoiseOffset
        };
        _snow.Drifts.Add(GalleryDrift);
        foreach (var dune in Dunes)
        {
            var soft = dune;
            soft.IsDune = true;
            _snow.Drifts.Add(soft);
        }
        AddSingleton(_snow);

        var step = PhysicsStep.Default;
        step.Gravity = UnityEngine.Physics.gravity;
        step.SolverIterationCount = UnityEngine.Physics.defaultSolverIterations;
        AddSingleton(step);
    }

    private Entity AddSingleton<T>(T value) where T : unmanaged, IComponentData
    {
        var entity = _entities.CreateEntity();
        _entities.AddComponentData(entity, value);
        _owned.Add(entity);
        return entity;
    }

    private static BallSettings CreateBallSettings(PlayerData data) => new BallSettings
    {
        Pace = 1f, RollSpeed = data.rollSpeed, SprintSpeed = data.sprintSpeed, BuildSpeed = data.buildSpeed,
        DigSpeed = data.digSpeed, Acceleration = data.acceleration, TurnAcceleration = data.turnAcceleration, Braking = data.braking, AirAcceleration = data.airAcceleration,
        RiseGravity = data.riseGravity, FallGravity = data.fallGravity, JumpHeight = data.jumpHeight,
        SlamJumpHeight = data.slamJumpHeight, JumpBuffer = data.jumpBuffer, CoyoteTime = data.coyoteTime,
        SlamSpeed = data.slamSpeed, HitStunTime = data.hitStunTime, HitBounce = data.hitBounce, MaxScale = data.maxScale
    };

    // ---- Player ---------------------------------------------------------------------------------

    private void CreatePlayer(PlayerModeController view)
    {
        AddSingleton(CreateBallSettings(view.ballRoot.GetComponent<PlayerBallEffects>().data));

        var material = PhysicsMaterial.Default;
        // BallMoveSystem decides how the ball grips, so contacts only have to stop it.
        material.Friction = 0f;
        material.FrictionCombinePolicy = PhysicsMaterial.CombinePolicy.Minimum;
        material.CollisionResponse = CollisionResponsePolicy.CollideRaiseCollisionEvents;
        var collider = _converter.Keep(SphereCollider.Create(new SphereGeometry {Radius = GroundCheckSystem.BallRadius},
            Layers.Filter(Layers.Player), material));

        var start = view.ballRoot.transform;
        var introLength = PlayerModeController.IntroLength;
        if (SaveGame.Loaded is { } saved)
        {
            start.position = saved.position + Vector3.up * .5f;
            introLength = .2f;
        }

        var player = _entities.CreateEntity();
        _entities.SetName(player, "Player");
        _entities.AddSharedComponent(player, new PhysicsWorldIndex());
        _entities.AddComponentData(player, LocalTransform.FromPositionRotationScale(start.position, start.rotation,
            start.localScale.x));
        _entities.AddComponentData(player, new LocalToWorld {Value = start.localToWorldMatrix});
        _entities.AddComponentData(player, new PhysicsCollider {Value = collider});
        _entities.AddComponentData(player, new BallCollider {Value = collider});
        _entities.AddComponentData(player, new Surface {Kind = SurfaceKind.Player});
        _converter.MakeDynamic(player, 1f, 0f, 0f);
        _entities.AddComponentData(player, new PhysicsGravityFactor {Value = 0f});
        _entities.SetComponentData(player, new PhysicsDamping());

        _entities.AddComponentData(player, new Player {Mode = PlayerMode.Ball, InIntro = view.intro});
        _entities.AddComponentData(player, new Intro
            {Length = introLength, TimeLeft = introLength});
        _entities.AddComponentData(player, new PlayerInput());
        _entities.AddComponentData(player, new Ground {Normal = math.up(), JumpedAt = -10d, LeftAt = -20d});
        _entities.AddComponentData(player, new AfterTheFire.Inventory());
        _entities.AddComponentData(player, new Ball
            {StartScale = start.localScale.x, JumpRequestedAt = -10d, Random = Unity.Mathematics.Random.CreateFromIndex(NextSeed())});
        _entities.AddComponentData(player, new Hog
            {Position = start.position, Rotation = start.rotation, Radius = .28f, Center = new float3(0f, .93f, 0f)});
        _entities.AddBuffer<GameEvent>(player);
        _entities.AddBuffer<ZoneEvent>(player);
        _entities.AddBuffer<BallContact>(player);
        _entities.AddBuffer<SnowStamp>(player);
        _entities.AddBuffer<Splash>(player);

        _owned.Add(player);
        GameWorld.Player = player;
        AddSingleton(new SnowballPrefab {Value = CreateSnowball(view.GetComponentInChildren<PlayerFakeBall>())});
    }

    private uint _seedsUsed;
    private uint NextSeed() => math.hash(new uint2(seed, _seedsUsed++));

    // ---- Prefabs --------------------------------------------------------------------------------

    private void CreateWorldPrefabs()
    {
        var forest = tinyIslandTemplate.GetComponent<WildForrestGenerator>();
        var ice = _converter.Convert(iceTemplate, SurfaceKind.Ice, true);

        var world = AddSingleton(new WorldSettings
        {
            SnowTile = CreateSnowTile(), IceTile = ice,
            WaySign = ConvertSign(waySignTemplate, true),
            WildNpc = ConvertWildNpc(wildNpcTemplate),
            ViewDistance = viewDistance, MaxTilesPerFrame = 24, Seed = seed
        });

        var trees = forest.treeTemplates.Select(t => ConvertTree(t, true)).ToArray();
        var treeBuffer = _entities.AddBuffer<TreePrefab>(world);
        foreach (var tree in trees) treeBuffer.Add(new TreePrefab {Value = tree});

        var islands = tinyIslandTemplate.GetComponent<TinyIsland>().islandTemplates
            .Select(t => new TinyIslandPrefab
            {
                Value = ConvertTinyIsland(t), Height = t.transform.position.y, Rotation = t.transform.rotation
            }).ToArray();
        var islandBuffer = _entities.AddBuffer<TinyIslandPrefab>(world);
        foreach (var island in islands) islandBuffer.Add(island);

        GreenTrees.Create(forest.treeTemplates[0].GetComponent<WildTree>().itemTemplate);
        var templates = FindFirstObjectByType<TemplateLibrary>();
        AddSingleton(new ItemPrefabs
        {
            PineCone = ConvertItem(forest.treeTemplates[0].GetComponent<WildTree>().itemTemplate, ItemKind.PineCone),
            Log = ConvertItem(templates ? templates.logTemplate : null, ItemKind.Log), LogAxis = math.forward()
        });
    }

    private Entity CreateSnowTile()
    {
        var graphics = World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<EntitiesGraphicsSystem>();
        var renderer = terrainTemplate.GetComponentInChildren<MeshRenderer>();

        var tile = _entities.CreateEntity();
        _entities.SetName(tile, "Snow tile");
        _entities.AddSharedComponent(tile, new PhysicsWorldIndex());
        _entities.AddComponentData(tile, LocalTransform.Identity);
        _entities.AddComponentData(tile, new LocalToWorld {Value = float4x4.identity});
        _entities.AddComponentData(tile, new PhysicsCollider());
        _entities.AddComponentData(tile, new Surface {Kind = SurfaceKind.Snow});
        _entities.AddComponentData(tile, new SnowTile());
        if (graphics != null)
        {
            // Streaming gives every tile its own mesh. This one only makes the prefab complete.
            using var indices = SnowMesh.CreateIndices(Allocator.Temp);
            var placeholder = _converter.Keep(SnowMesh.Create(indices));
            RenderMeshUtility.AddComponents(tile, _entities, new RenderMeshDescription(renderer),
                new MaterialMeshInfo(graphics.RegisterMaterial(renderer.sharedMaterial),
                    graphics.RegisterMesh(placeholder)));
        }

        _entities.AddComponent<Prefab>(tile);
        return tile;
    }

    private Entity CreateSnowball(PlayerFakeBall view)
    {
        var snowball = _entities.CreateEntity();
        _entities.AddComponentData(snowball, LocalTransform.Identity);
        _entities.AddComponentData(snowball, new LocalToWorld {Value = float4x4.identity});
        _entities.AddComponentData(snowball, new Snowball());
        var renderer = view.GetComponent<MeshRenderer>();
        var graphics = World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<EntitiesGraphicsSystem>();
        if (graphics != null)
            RenderMeshUtility.AddComponents(snowball, _entities, new RenderMeshDescription(renderer),
                new MaterialMeshInfo(graphics.RegisterMaterial(renderer.sharedMaterial),
                    graphics.RegisterMesh(view.GetComponent<MeshFilter>().sharedMesh)));
        _entities.AddComponent<Prefab>(snowball);
        _owned.Add(snowball);
        return snowball;
    }

    private Entity ConvertTree(GameObject source, bool isPrefab)
    {
        var tree = _converter.Convert(source, SurfaceKind.Tree, isPrefab);
        _entities.AddComponentData(tree, new Sway {Rest = source.transform.rotation});
        _entities.AddComponentData(tree, new AfterTheFire.WildTree
            {HarvestedAt = double.MinValue, Random = Unity.Mathematics.Random.CreateFromIndex(NextSeed())});
        return tree;
    }

    private Entity ConvertSign(GameObject source, bool isPrefab)
    {
        var sign = _converter.Convert(source, SurfaceKind.WaySign, isPrefab);
        _entities.AddComponentData(sign, new Sway {Rest = source.transform.rotation});
        return sign;
    }

    private Entity ConvertWildNpc(GameObject source)
    {
        var npc = _converter.Convert(source, SurfaceKind.Other, true);
        var trigger = source.GetComponents<UnityEngine.BoxCollider>().First(c => c.isTrigger);
        _entities.AddComponentData(npc, EntityConverter.CreateMeeting(trigger, source.transform));
        _entities.AddComponent<WildNpcBody>(npc);
        return npc;
    }

    private Entity ConvertTinyIsland(GameObject source)
    {
        // Signs and hedgehogs become entities of their own, so convert the island without them.
        var bare = Instantiate(source);
        var contents = new List<IslandContent>();
        foreach (Transform child in bare.transform)
        {
            contents.Add(new IslandContent
            {
                IsSign = child.GetComponent<WaySign>(), Position = child.position - bare.transform.position,
                Rotation = child.rotation
            });
            child.gameObject.SetActive(false);
        }

        var island = _converter.Convert(bare, SurfaceKind.Island, true);
        var buffer = _entities.AddBuffer<IslandContent>(island);
        foreach (var content in contents) buffer.Add(content);
        Retire(bare);
        return island;
    }

    private Entity ConvertItem(GameObject source, ItemKind kind)
    {
        if (!source)
        {
            Debug.LogWarning($"There is no prefab for {kind}, so none will drop.");
            return Entity.Null;
        }

        var item = _converter.Convert(source, SurfaceKind.Other, true);

        // Comes to rest soon, so that nothing rolls away over the edge of an island.
        _converter.MakeDynamic(item, 1f, .35f, kind == ItemKind.Log ? 2.2f : 1.2f);
        _entities.AddComponentData(item, new Item {Kind = kind});
        return item;
    }

    // ---- Scene ----------------------------------------------------------------------------------

    private void ConvertScene()
    {
        foreach (var tree in FindObjectsByType<global::WildTree>()) ConvertPlaced(tree.gameObject, ConvertTree);
        foreach (var sign in FindObjectsByType<WaySign>()) ConvertPlaced(sign.gameObject, ConvertSign);

        var islands = FindObjectsByType<global::Island>().ToDictionary(i => i, CreateIsland);
        var player = GameWorld.Player;
        foreach (var source in FindObjectsByType<UnityEngine.Collider>(FindObjectsInactive.Include))
        {
            if (source.GetComponentInParent<PlayerModeController>(true) || IsRetired(source.transform)) continue;
            if (source is UnityEngine.BoxCollider {isTrigger: true} trigger)
            {
                if (trigger.GetComponent<IPlayerZone>() != null) ZoneProxy.Add(trigger);
                continue;
            }

            if (source.isTrigger || !source.enabled) continue;
            var island = source.GetComponentInParent<global::Island>(true);
            ColliderProxy.Add(source, _converter, island ? islands.GetValueOrDefault(island) : Entity.Null);
        }
    }

    private readonly HashSet<Transform> _retired = new();
    private bool IsRetired(Transform source) => _retired.Contains(source.root) || source.GetComponentsInParent<Transform>(true).Any(_retired.Contains);

    private void Retire(GameObject source)
    {
        _retired.Add(source.transform);
        source.SetActive(false);
        Destroy(source);
    }

    /// Trees and signs used to drop to the ground during the first seconds. They now start out there.
    private void ConvertPlaced(GameObject source, System.Func<GameObject, bool, Entity> convert)
    {
        if (source.GetComponent<Rigidbody>())
        {
            var position = source.transform.position;
            var ground = math.max(IceSurface, SnowMath.GroundHeight(new float2(position.x, position.z), _snow));
            if (UnityEngine.Physics.Raycast(position + Vector3.up * 2f, Vector3.down, out var hit, 60f,
                    LayerMask.GetMask("Island")))
                ground = math.max(ground, hit.point.y);
            position.y = ground;
            source.transform.position = position;
        }

        convert(source, false);
        Retire(source);
    }

    private Entity CreateIsland(global::Island view)
    {
        var island = AddSingleton(new AfterTheFire.Island
            {TreesTotal = view.trees.Count, TreesNeeded = view.npc.numberOfConesToFetch});
        view.Entity = island;

        foreach (var tree in view.trees)
        {
            var entity = AddSingleton(new AfterTheFire.DeadTree
                {Island = island, Random = Unity.Mathematics.Random.CreateFromIndex((uint) tree.GetHashCode())});
            var frame = tree.transform;
            _entities.AddComponentData(entity, LocalTransform.FromPositionRotation(frame.position, frame.rotation));
            _entities.AddComponentData(entity, new Sway {Rest = frame.rotation});

            var trigger = tree.GetComponents<UnityEngine.BoxCollider>().First(c => c.isTrigger);
            _entities.AddComponentData(entity, EntityConverter.CreateZone(trigger));
            tree.Entity = entity;
        }

        return island;
    }
}
