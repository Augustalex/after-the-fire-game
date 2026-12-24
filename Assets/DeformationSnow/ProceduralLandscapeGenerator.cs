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
    private const int JumpCurveSamples = 64;
    private const float IceSurface = -4f;

    public GenerationData generationData;
    public GameObject wildNpcTemplate;
    public GameObject waySignTemplate;
    public GameObject terrainTemplate;
    public GameObject iceTemplate;
    public GameObject tinyIslandTemplate;
    public Transform followTarget;

    [Tooltip("Snow tiles of 10 m to keep in every direction around the player.")]
    public int viewDistance = 8;

    [Tooltip("0 gives a new world every time.")]
    public uint seed;

    private EntityManager _entities;
    private EntityConverter _converter;
    private BlobAssetReference<SampledCurve> _jumpCurve;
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
        if (World.DefaultGameObjectInjectionWorld is not {IsCreated: true}) return;

        _entities.CompleteAllTrackedJobs();
        using var bodies = _entities.CreateEntityQuery(new EntityQueryDesc
        {
            All = new ComponentType[] {typeof(Surface)}, Options = EntityQueryOptions.IncludePrefab
        }).ToEntityArray(Allocator.Temp);
        foreach (var entity in _owned.Concat(bodies))
            if (_entities.Exists(entity))
                _entities.DestroyEntity(entity);
        _jumpCurve.Dispose();
        _converter.Dispose();
    }

    // ---- Settings -------------------------------------------------------------------------------

    private void CreateSettings()
    {
        var snow = terrainTemplate.GetComponentInChildren<ProceduralSnow>();
        _snow = new SnowSettings
        {
            HeightOffset = generationData.heightOffset,
            CellNoiseScale = generationData.cellNoiseScale,
            PerlinNoiseScale = generationData.perlinNoiseScale,
            PerlinNoiseAmplitude = generationData.perlinNoiseAmplitude,
            PerlinNoiseOffset = generationData.perlinNoiseOffset,
            SnowDepth = snow.snowHeight,
            LookAheadSteps = snow.snowDeformationData.interpolationVelocityMultiplier,
            RenderLag = snow.snowDeformationData.renderFrameLag
        };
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

    private BallSettings CreateBallSettings(PlayerData data)
    {
        using var builder = new BlobBuilder(Allocator.Temp);
        ref var curve = ref builder.ConstructRoot<SampledCurve>();
        var samples = builder.Allocate(ref curve.Samples, JumpCurveSamples);
        for (var i = 0; i < JumpCurveSamples; i++)
            samples[i] = data.jumpForceOverTime.Evaluate(i / (JumpCurveSamples - 1f));
        _jumpCurve = builder.CreateBlobAssetReference<SampledCurve>(Allocator.Persistent);

        return new BallSettings
        {
            ShiftBoost = data.shiftBoost, Speed = data.speed, StartBoost = data.startBoost, MinSpeed = data.minSpeed,
            InAirDrag = data.inAirDrag, OnIceDrag = data.onIceDrag, HighSpeedDrag = data.highSpeedDrag,
            HighSpeedDragThreshold = data.highSpeedDragVelocityThreshold, BoostDrag = data.boostDrag,
            MovingDrag = data.movingDrag, StillDrag = data.stillDrag,
            Gravity = data.gravity, GravityMultiplierBase = data.gravityMultiplierBase,
            GravityMultiplierExponent = data.gravityMultiplierGrowthExponent,
            GravityMultiplierMax = data.gravityMultiplierMax,
            InitialJumpForce = data.initialJumpForce, JumpTime = data.jumpTime, JumpForce = data.jumpForce,
            JumpDirectionalPush = data.jumpDirectionalPush, MinTimeBetweenJumps = data.minTimeBetweenJumps,
            CoyoteTime = data.coyoteTime,
            IceMovementMultiplier = data.onIceMovementMultiplier, IceMinRandomMotion = data.onIceMinRandomMotion,
            IceMaxRandomMotion = data.onIceMaxRandomMotion,
            TreeHitStunTime = data.treeHitStunTime, HitTreeReturnForce = data.hitTreeReturnForceMultiplier,
            JumpCurve = _jumpCurve
        };
    }

    // ---- Player ---------------------------------------------------------------------------------

    private void CreatePlayer(PlayerModeController view)
    {
        AddSingleton(CreateBallSettings(view.ballRoot.GetComponent<PlayerBallEffects>().data));

        var material = PhysicsMaterial.Default;
        material.Friction = .6f;
        material.FrictionCombinePolicy = PhysicsMaterial.CombinePolicy.ArithmeticMean;
        material.CollisionResponse = CollisionResponsePolicy.CollideRaiseCollisionEvents;
        var collider = _converter.Keep(SphereCollider.Create(new SphereGeometry {Radius = GroundCheckSystem.BallRadius},
            Layers.Filter(Layers.Player), material));

        var start = view.ballRoot.transform;
        var player = _entities.CreateEntity();
        _entities.SetName(player, "Player");
        _entities.AddSharedComponent(player, new PhysicsWorldIndex());
        _entities.AddComponentData(player, LocalTransform.FromPositionRotationScale(start.position, start.rotation,
            start.localScale.x));
        _entities.AddComponentData(player, new LocalToWorld {Value = start.localToWorldMatrix});
        _entities.AddComponentData(player, new PhysicsCollider {Value = collider});
        _entities.AddComponentData(player, new BallCollider {Value = collider});
        _entities.AddComponentData(player, new Surface {Kind = SurfaceKind.Player});
        _converter.MakeDynamic(player, 1f, .01f);

        _entities.AddComponentData(player, new Player {Mode = PlayerMode.Ball, InIntro = view.intro});
        _entities.AddComponentData(player, new Intro
            {Length = PlayerModeController.IntroLength, TimeLeft = PlayerModeController.IntroLength});
        _entities.AddComponentData(player, new PlayerInput());
        _entities.AddComponentData(player, new Ground());
        _entities.AddComponentData(player, new AfterTheFire.Inventory());
        _entities.AddComponentData(player, new Ball
            {StartScale = start.localScale.x, Random = Unity.Mathematics.Random.CreateFromIndex(NextSeed())});
        _entities.AddComponentData(player, new Hog
            {Position = start.position, Rotation = start.rotation, Radius = .28f, Center = new float3(0f, .93f, 0f)});
        _entities.AddBuffer<GameEvent>(player);
        _entities.AddBuffer<ZoneEvent>(player);
        _entities.AddBuffer<BallContact>(player);

        _owned.Add(player);
        GameWorld.Player = player;
    }

    private uint NextSeed() => seed != 0 ? seed : (uint) UnityEngine.Random.Range(1, int.MaxValue);

    // ---- Prefabs --------------------------------------------------------------------------------

    private void CreateWorldPrefabs()
    {
        var forest = tinyIslandTemplate.GetComponent<WildForrestGenerator>();
        var ice = _converter.Convert(iceTemplate, SurfaceKind.Ice, true);
        _entities.AddComponentData(ice, new IceCrackLevel());

        var world = AddSingleton(new WorldSettings
        {
            SnowTile = CreateSnowTile(), IceTile = ice,
            WaySign = ConvertSign(waySignTemplate, true),
            WildNpc = ConvertWildNpc(wildNpcTemplate),
            ViewDistance = viewDistance, MaxTilesPerFrame = 24, Seed = NextSeed()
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

        var templates = FindFirstObjectByType<TemplateLibrary>();
        AddSingleton(new ItemPrefabs
        {
            PineCone = ConvertItem(forest.treeTemplates[0].GetComponent<WildTree>().itemTemplate, ItemKind.PineCone),
            Log = ConvertItem(templates ? templates.logTemplate : null, ItemKind.Log)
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
        _entities.AddComponentData(tile, new SnowSnapshotState());
        _entities.AddComponentData(tile, new SnowMeshDirty());
        _entities.AddBuffer<SnowHeight>(tile);
        _entities.AddBuffer<SnowOriginalHeight>(tile);
        _entities.AddBuffer<SnowSnapshot>(tile);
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
        _entities.AddComponentData(npc, EntityConverter.CreateZone(trigger, source.transform));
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
        _converter.MakeDynamic(item, 1f, .05f);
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
