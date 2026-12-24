using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace AfterTheFire
{
    public enum SnowStampKind : byte
    {
        Mound,
        Crater
    }

    /// Asks for snow to be added or blown away somewhere. Lives on the player entity.
    [InternalBufferCapacity(4)]
    public struct SnowStamp : IBufferElementData
    {
        public SnowStampKind Kind;
        public float2 Position;

        /// Cubic metres for a mound, metres for a crater.
        public float Size;
        public float Depth;
    }

    /// Flying snow came down here. Puts out fires. Lives on the player entity.
    [InternalBufferCapacity(4)]
    public struct Splash : IBufferElementData
    {
        public float3 Position;
        public float Radius;
    }

    /// Lets the ball shape the snow it rolls on. The ball collects what it digs up and builds with what it lets go of.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(BallMoveSystem))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    public partial struct SnowDeformSystem : ISystem
    {
        /// Share of the loosened snow that sticks to the ball. The rest ends up beside the track or is pressed together.
        private const float PickUp = .9f;
        private const float Bank = .1f;
        private const float BankWhenFull = .7f;

        /// Cubic metres a full-size ball can let go of per second.
        private const float LayRate = 9f;
        private const float RampSlope = .55f;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SnowField>();
            state.RequireForUpdate<BallSettings>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            state.CompleteDependency();
            ref var field = ref SystemAPI.GetSingletonRW<SnowField>().ValueRW;
            var settings = SystemAPI.GetSingleton<BallSettings>();
            var deltaTime = SystemAPI.Time.DeltaTime;

            var self = SystemAPI.GetSingletonEntity<Player>();
            var events = SystemAPI.GetBuffer<GameEvent>(self);
            var splashes = SystemAPI.GetBuffer<Splash>(self);
            foreach (var (ballRef, transformRef, stamps, player, input, ground, velocity) in SystemAPI
                         .Query<RefRW<Ball>, RefRW<LocalTransform>, DynamicBuffer<SnowStamp>, RefRO<Player>,
                             RefRO<PlayerInput>, RefRO<Ground>, RefRO<PhysicsVelocity>>())
            {
                foreach (var stamp in stamps) Apply(ref field, stamp);
                stamps.Clear();

                ref var ball = ref ballRef.ValueRW;
                if (player.ValueRO.Mode != PlayerMode.Ball || player.ValueRO.InIntro) continue;

                var position = transformRef.ValueRO.Position;
                if (!field.IsLoaded(position.xz)) continue;

                var radius = BallSize.Radius(transformRef.ValueRO.Scale);
                var flat = velocity.ValueRO.Linear.xz;
                var speed = math.length(flat);
                var direction = speed > .2f ? flat / speed : new float2(0f, 1f);
                var onSnow = ground.ValueRO.Touching && ground.ValueRO.Type == GroundType.Snow;
                var laying = input.ValueRO.Release > 0f && ball.Snow > 0f && ball.StunTime <= 0f;

                if (ground.ValueRO.Landed) Land(ref field, ref ball, position, radius, ground.ValueRO.Impact, onSnow);
                if (ball.Slamming && ground.ValueRO.Landed)
                {
                    var size = SlamSize(radius, ground.ValueRO.Impact);
                    ball.Slamming = false;
                    ball.SlammedAt = SystemAPI.Time.ElapsedTime;
                    events.Add(new GameEvent {Type = GameEventType.Slammed, Position = position, Strength = size});
                    splashes.Add(new Splash {Position = position, Radius = size + 1f});
                }

                if (laying && (onSnow || !ground.ValueRO.Touching))
                {
                    var budget = math.min(ball.Snow, LayRate * input.ValueRO.Release * deltaTime *
                                                     math.lerp(.5f, 1f, ball.Growth));
                    ball.Snow -= Lay(ref field, position, flat, speed, radius, budget, onSnow, out var share);
                    ball.BuildPace = math.lerp(ball.BuildPace, share, .3f);
                }
                else if (onSnow)
                {
                    ball.BuildPace = 1f;
                    var lead = speed > .2f ? math.max(radius * .8f, .45f) : 0f;
                    var wear = .06f * speed * deltaTime;
                    var removed = SnowBrush.Roll(ref field, position,
                        -ground.ValueRO.Normal.xz / ground.ValueRO.Normal.y, direction, lead, radius, wear);
                    var before = ball.Snow;
                    ball.Snow = math.min(ball.Snow + removed * PickUp, BallSize.MaxSnow(settings.MaxScale, ball.StartScale));
                    var full = ball.Snow - before < removed * PickUp * .5f;
                    if (removed > 0f && speed > .2f)
                        SnowBrush.Berm(ref field, position.xz, direction, radius, removed * (full ? BankWhenFull : Bank));
                }

                BallSize.Apply(ref ball, ref transformRef.ValueRW, settings.MaxScale);
            }
        }

        /// Returns the volume that was used.
        private static float Lay(ref SnowField field, float3 position, float2 velocity, float speed, float radius,
            float budget, bool onSnow, out float share)
        {
            share = 1f;
            if (!onSnow)
            {
                // Falling snow lands below the ball.
                if (position.y - field.HeightAt(position.xz) < 14f) SnowBrush.Pile(ref field, position.xz, radius, budget);
                return budget;
            }

            if (speed < .6f)
            {
                SnowBrush.Pile(ref field, position.xz, radius, budget);
                return budget;
            }

            var direction = velocity / speed;
            var used = SnowBrush.Ramp(ref field, position.xz, field.HeightAt(position.xz), direction, radius, RampSlope,
                budget, out share);
            var min = (int2) math.floor((position.xz - 3f * radius - 1f) / SnowField.Spacing);
            var max = (int2) math.ceil((position.xz + 3f * radius + 1f) / SnowField.Spacing);
            SnowBrush.Settle(ref field, min, max);
            return used;
        }

        private static float SlamSize(float radius, float impact) => radius * 1.8f + impact * .045f;

        private static void Land(ref SnowField field, ref Ball ball, float3 position, float radius, float impact,
            bool onSnow)
        {
            const float softLanding = 9f;
            if (!onSnow) return;
            if (ball.Slamming)
                ball.Snow += SnowBrush.Crater(ref field, position.xz, SlamSize(radius, impact),
                    .35f + radius * .5f + impact * .012f);
            else if (impact > softLanding)
                ball.Snow += SnowBrush.Crater(ref field, position.xz, radius * 1.5f,
                    math.min(radius * .7f, (impact - softLanding) * .02f));
        }

        private static void Apply(ref SnowField field, in SnowStamp stamp)
        {
            if (!field.IsLoaded(stamp.Position)) return;
            if (stamp.Kind == SnowStampKind.Mound) SnowBrush.Mound(ref field, stamp.Position, stamp.Size);
            else SnowBrush.Crater(ref field, stamp.Position, stamp.Size, stamp.Depth);
        }
    }

    /// The size of the ball follows from the snow it carries.
    public static class BallSize
    {
        /// Powder gets this much smaller when it is rolled into a ball.
        private const float Density = 3f;
        private const float SphereFactor = 4f / 3f * math.PI;

        public static float Radius(float scale) => scale * .5f;

        public static float MaxSnow(float maxScale, float startScale) =>
            (Volume(Radius(maxScale)) - Volume(Radius(startScale))) * Density;

        public static float SnowForScale(float scale, float startScale) =>
            math.max(0f, Volume(Radius(scale)) - Volume(Radius(startScale))) * Density;

        public static float Progress(float scale, float startScale, float maxScale) =>
            math.saturate((scale - startScale) / (maxScale - startScale));

        public static void Apply(ref Ball ball, ref LocalTransform transform, float maxScale)
        {
            ball.Snow = math.clamp(ball.Snow, 0f, MaxSnow(maxScale, ball.StartScale));
            var target = 2f * math.pow((Volume(Radius(ball.StartScale)) + ball.Snow / Density) / SphereFactor, 1f / 3f);

            // Growing never jumps, so the ball can't be pushed through the ground.
            transform.Scale = math.clamp(target, transform.Scale - .06f, transform.Scale + .03f);
            ball.Growth = Progress(target, ball.StartScale, maxScale);
            ball.Visible = target > ball.StartScale * 1.02f;
        }

        private static float Volume(float radius) => SphereFactor * radius * radius * radius;
    }

    public static class SnowTiles
    {
        public static BlobAssetReference<Collider> CreateCollider(in SnowField field, int2 tile)
        {
            var heights = new NativeArray<float>(SnowMesh.VertexCount, Allocator.Temp);
            var corner = tile * SnowField.CellsPerTile;
            for (var z = 0; z < SnowMesh.Side; z++)
            for (var x = 0; x < SnowMesh.Side; x++)
                heights[z * SnowMesh.Side + x] = field.Height[SnowField.Index(corner.x + x, corner.y + z)];

            var material = Material.Default;
            material.Friction = .5f;
            return TerrainCollider.Create(heights, new int2(SnowMesh.Side),
                new float3(SnowField.Spacing, 1f, SnowField.Spacing), TerrainCollider.CollisionMethod.Triangles,
                Layers.Filter(Layers.Terrain), material, true);
        }
    }

    /// Keeps the colliders under pine cones and logs up to date. The ball doesn't need them: it reads the grid itself.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(SnowDeformSystem))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    public partial struct SnowColliderSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SnowField>();

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            ref var field = ref SystemAPI.GetSingletonRW<SnowField>().ValueRW;
            if (field.StaleColliders.IsEmpty) return;
            state.CompleteDependency();

            // One tile per step is plenty for things that only lie around.
            var tile = default(int2);
            foreach (var stale in field.StaleColliders)
            {
                tile = stale;
                break;
            }

            field.StaleColliders.Remove(tile);
            foreach (var (snow, collider, owner) in SystemAPI
                         .Query<RefRO<SnowTile>, RefRW<PhysicsCollider>, RefRW<SnowColliderOwner>>())
            {
                if (!math.all(snow.ValueRO.Cell == tile)) continue;
                owner.ValueRW.Value.Dispose();
                owner.ValueRW.Value = SnowTiles.CreateCollider(field, tile);
                collider.ValueRW.Value = owner.ValueRO.Value;
                break;
            }
        }
    }
}
