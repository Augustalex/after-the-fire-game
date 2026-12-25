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
        Crater,

        /// Snow that is gone, without anything thrown up around the hole.
        Melt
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
        /// Share of the loosened snow that sticks to the ball. The rest ends up beside the track, and so does everything
        /// that a full ball has no room for. No snow is ever lost.
        private const float PickUp = .9f;

        /// How fast the ball digs itself down, in metres per second.
        private const float DigRate = 4.5f;

        /// Cubic metres a full-size ball can let go of per second.
        private const float LayRate = 10f;
        private const float RampRate = 17f;
        private const float RampSlope = .6f;

        /// How fast a ramp can bend, in radians per second. Slow enough to forgive a shaky hand.
        private const float RampBend = 1.6f;

        /// How much deeper a track gets every time it is used, in metres per metre rolled.
        private const float Wear = .08f;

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
                var touching = ground.ValueRO.Touching;
                var onSnow = touching && ground.ValueRO.Type == GroundType.Snow;
                var able = ball.StunTime <= 0f && !player.ValueRO.Busy;
                var releasing = input.ValueRO.Release > 0f;
                ball.Emptied &= releasing;
                var laying = able && releasing && !ball.Emptied && ball.Snow > 0f && (onSnow || !touching);
                ball.Digging = able && !laying && input.ValueRO.Dig && onSnow;

                if (ground.ValueRO.Landed) Land(ref field, ref ball, position, radius, ground.ValueRO.Impact, onSnow);
                if (ball.Slamming && ground.ValueRO.Landed)
                {
                    var size = SlamSize(radius, ground.ValueRO.Impact);
                    ball.Slamming = false;
                    ball.SlammedAt = SystemAPI.Time.ElapsedTime;
                    events.Add(new GameEvent {Type = GameEventType.Slammed, Position = position, Strength = size, Ground = ground.ValueRO.Type});
                    splashes.Add(new Splash {Position = position, Radius = size + 1f});
                }

                if (laying)
                {
                    var time = input.ValueRO.Release * deltaTime;
                    ball.Snow -= Lay(ref field, ref ball, position, speed > 1.5f ? flat / speed : input.ValueRO.Move,
                        math.lengthsq(input.ValueRO.Move) > .04f, radius, time, deltaTime, onSnow, out var share);
                    ball.BuildPace = math.lerp(ball.BuildPace, share, .3f);
                    ball.Emptied = ball.Snow <= .01f;
                }
                else
                {
                    // Whatever is in the way gives way, also when the ball flies through a pile.
                    ball.BuildPace = 1f;
                    ball.Ramping = false;
                    var from = math.distance(ball.PressedAt, position) < 2f ? ball.PressedAt : position;
                    var removed = SnowBrush.Press(ref field, from, position, radius, onSnow ? Wear * speed * deltaTime : 0f);
                    if (ball.Digging) removed += SnowBrush.Dig(ref field, position, radius, DigRate * deltaTime);

                    var taken = math.min(removed * PickUp, BallSize.MaxSnow(settings.MaxScale, ball.StartScale) - ball.Snow);
                    ball.Snow += math.max(0f, taken);
                    if (removed > 0f)
                        SnowBrush.Bank(ref field, position.xz, ball.Heading, speed < 1f, radius, removed - math.max(0f, taken));
                }

                ball.PressedAt = position;
                BallSize.Apply(ref ball, ref transformRef.ValueRW, settings.MaxScale);
            }
        }

        /// Lets go of snow for `time` seconds, or as long as there is any. Returns the volume that was used.
        private static float Lay(ref SnowField field, ref Ball ball, float3 position, float2 way, bool steering,
            float radius, float time, float deltaTime, bool onSnow, out float share)
        {
            share = 1f;
            var pace = math.lerp(.6f, 1f, ball.Growth);
            var loose = math.min(ball.Snow, LayRate * time * pace);
            if (!onSnow)
            {
                // Falling snow lands below the ball.
                ball.Ramping = false;
                if (position.y - field.HeightAt(position.xz) < 14f) SnowBrush.Pile(ref field, position.xz, radius, loose);
                return loose;
            }

            // The ball always sits in a dent of its own, so that isn't a hole to someone who wants to build.
            var deep = ball.Levelling ? .12f : SnowBrush.Sink(radius) + (steering ? .5f : .1f);
            if (!ball.Ramping && SnowBrush.IsInHole(field, position.xz, radius, deep))
                return SnowBrush.Fill(ref field, position.xz, radius, loose);

            if (!steering || math.lengthsq(way) < .01f)
            {
                ball.Ramping = false;
                SnowBrush.Pile(ref field, position.xz, radius, loose);
                return loose;
            }

            var under = field.HeightAt(position.xz);
            way = math.normalize(way);
            if (!ball.Ramping)
            {
                ball.Ramping = true;
                ball.RampWay = way;
                ball.RampHeight = under;
            }

            var bend = math.clamp(math.atan2(ball.RampWay.x * way.y - ball.RampWay.y * way.x, math.dot(ball.RampWay, way)),
                -RampBend * deltaTime, RampBend * deltaTime);
            math.sincos(bend, out var sin, out var cos);
            ball.RampWay = new float2(ball.RampWay.x * cos - ball.RampWay.y * sin, ball.RampWay.x * sin + ball.RampWay.y * cos);

            // Rises as far as the ball has come, and never far above what is really there.
            var rolled = math.dot(position.xz - ball.PressedAt.xz, ball.RampWay);
            ball.RampHeight = math.clamp(ball.RampHeight + math.clamp(rolled, 0f, 1f) * RampSlope, under, under + .5f);
            return SnowBrush.Ramp(ref field, position.xz, ball.RampHeight, ball.RampWay, radius, RampSlope,
                math.min(ball.Snow, RampRate * time * pace), out share);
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
                ball.Snow += SnowBrush.Crater(ref field, position.xz, radius * 1.2f,
                    math.min(radius * .7f, (impact - softLanding) * .02f));
        }

        private static void Apply(ref SnowField field, in SnowStamp stamp)
        {
            if (!field.IsLoaded(stamp.Position)) return;
            if (stamp.Kind == SnowStampKind.Mound) SnowBrush.Mound(ref field, stamp.Position, stamp.Size);
            else SnowBrush.Crater(ref field, stamp.Position, stamp.Size, stamp.Depth, stamp.Kind == SnowStampKind.Melt ? 0f : .55f);
        }
    }

    /// The size of the ball follows from the snow it carries.
    public static class BallSize
    {
        /// Powder gets this much smaller when it is rolled into a ball.
        private const float Density = 1.6f;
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
        /// Pine cones and logs are fine with every second vertex.
        private const int Step = 2;
        private const int Side = SnowField.CellsPerTile / Step + 1;

        public static BlobAssetReference<Collider> CreateCollider(in SnowField field, int2 tile)
        {
            var heights = new NativeArray<float>(Side * Side, Allocator.Temp);
            var corner = tile * SnowField.CellsPerTile;
            for (var z = 0; z < Side; z++)
            for (var x = 0; x < Side; x++)
                heights[z * Side + x] = field.Height[SnowField.Index(corner.x + x * Step, corner.y + z * Step)];

            var material = Material.Default;
            material.Friction = .5f;
            return TerrainCollider.Create(heights, new int2(Side),
                new float3(SnowField.Spacing * Step, 1f, SnowField.Spacing * Step), TerrainCollider.CollisionMethod.Triangles,
                Layers.Filter(Layers.Terrain), material, true);
        }
    }

    /// Lets snow slide until no slope is steeper than snow can hold. Only looks where something has changed.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(SnowDeformSystem))]
    [UpdateBefore(typeof(SnowColliderSystem))]
    public partial struct SnowSlideSystem : ISystem
    {
        private const int BlocksPerStep = 64;

        [BurstCompile]
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SnowField>();

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            ref var field = ref SystemAPI.GetSingletonRW<SnowField>().ValueRW;
            if (field.Restless.IsEmpty) return;
            state.CompleteDependency();

            using var blocks = field.Restless.ToNativeArray(Allocator.Temp);
            var count = math.min(blocks.Length, BlocksPerStep);
            for (var i = 0; i < count; i++) field.Restless.Remove(blocks[i]);
            for (var i = 0; i < count; i++)
            {
                var min = blocks[i] * SnowField.BlockSize;
                var max = min + SnowField.BlockSize;
                if (!field.IsLoaded(SnowField.World(min)) || !field.IsLoaded(SnowField.World(max))) continue;
                if (SnowBrush.Settle(ref field, blocks[i])) field.Disturb(min, max);
            }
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
