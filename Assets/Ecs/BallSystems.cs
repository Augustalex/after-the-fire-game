using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace AfterTheFire
{
    /// Same numbers as the project's Unity layers, as bit masks.
    public static class Layers
    {
        public const uint Default = 1u << 0;
        public const uint Island = 1u << 3;
        public const uint Tree = 1u << 6;
        public const uint Item = 1u << 7;
        public const uint Terrain = 1u << 8;
        public const uint Ice = 1u << 9;
        public const uint Player = 1u << 10;

        /// Houses and the like, which the camera stays out of.
        public const int BuildingNumber = 11;
        public const uint Building = 1u << BuildingNumber;
        public const uint Ground = Island | Terrain | Ice;

        /// Trees ignore items and terrain.
        public static CollisionFilter Filter(uint layer) => new CollisionFilter
        {
            BelongsTo = layer,
            CollidesWith = layer switch
            {
                Tree => ~(Item | Terrain),
                Player => ~Terrain,
                Item => ~Tree,
                Terrain => ~(Tree | Player), // The ball reads the snow grid instead.
                _ => ~0u
            }
        };

        public static CollisionFilter Query(uint layers) => new CollisionFilter
        {
            BelongsTo = ~0u,
            CollidesWith = layers
        };
    }

    public static class GroundExtensions
    {
        /// Still counts as on the ground for a moment after rolling off an edge.
        public static bool IsGrounded(this in Ground ground, double now, in BallSettings settings) =>
            ground.Touching || now - ground.LeftAt < settings.CoyoteTime && ground.LeftAt > ground.JumpedAt;

        public static bool IsOn(this in Ground ground, GroundType type) => ground.Touching && ground.Type == type;
    }

    /// Finds what the ball rests on: the snow grid, or a solid surface below it.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    public partial struct GroundCheckSystem : ISystem
    {
        /// Radius of the ball before scaling. The collider is exactly as big as the visible ball.
        public const float BallRadius = .5f;

        /// The ball stays in contact while the ground falls away by less than this, unless it flies off.
        private const float Reach = .1f;
        private const float FlyOffSpeed = 2.2f;
        private const float SolidGap = .04f;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<PhysicsWorldSingleton>();
            state.RequireForUpdate<SnowField>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            state.CompleteDependency();
            var physics = SystemAPI.GetSingleton<PhysicsWorldSingleton>();
            ref readonly var field = ref SystemAPI.GetSingletonRW<SnowField>().ValueRO;
            var now = SystemAPI.Time.ElapsedTime;

            foreach (var (ground, player, transform, velocity, events) in SystemAPI
                         .Query<RefRW<Ground>, RefRO<Player>, RefRO<LocalTransform>, RefRO<PhysicsVelocity>,
                             DynamicBuffer<GameEvent>>())
            {
                ref var g = ref ground.ValueRW;
                g.WasTouching = g.Touching;
                g.Landed = false;
                if (player.ValueRO.Mode != PlayerMode.Ball) continue;

                var position = transform.ValueRO.Position;
                var radius = BallRadius * transform.ValueRO.Scale;
                g.Touching = false;
                g.Gap = float.MaxValue;
                g.Normal = math.up();

                if (field.IsLoaded(position.xz)) TouchSnow(ref g, field, position, radius);
                TouchSolid(ref state, ref g, physics, position, radius);

                var away = math.dot(velocity.ValueRO.Linear, g.Normal);
                var justJumped = now - g.JumpedAt < .1f;
                // The physics engine keeps the ball a hair above solid ground, so that also counts as landing.
                var resting = g.Type != GroundType.Snow && g.Gap < SolidGap && g.Normal.y > .4f && away < .5f;
                g.Touching = g.Gap <= 0f || resting || g.Gap < Reach && g.WasTouching && away < FlyOffSpeed;
                if (justJumped && away > 0f) g.Touching = false;

                if (g.Touching && !g.WasTouching)
                {
                    g.Landed = true;
                    g.Impact = math.max(0f, -away);
                    if (g.Impact > 8f)
                        events.Add(new GameEvent
                            {Type = GameEventType.Landed, Position = position, Strength = g.Impact});
                }

                if (g.WasTouching && !g.Touching) g.LeftAt = now;
            }
        }

        private static void TouchSnow(ref Ground g, in SnowField field, float3 position, float radius)
        {
            field.Fit(position.xz, math.max(.4f, radius * .85f), SnowBrush.Sink(radius), out var height, out var normal);
            g.Gap = (position.y - height) * normal.y - radius;
            g.Normal = normal;
            g.Type = GroundType.Snow;

            // Far below the surface means the ball is under an island or in a cave, not in the snow.
            if (g.Gap < -radius * 6f) g.Gap = float.MaxValue;
        }

        private void TouchSolid(ref SystemState state, ref Ground g, in PhysicsWorldSingleton physics, float3 position,
            float radius)
        {
            const float margin = .04f;
            const float reach = .5f;
            if (!physics.SphereCast(position + math.up() * margin, radius * .92f, math.down(), reach + margin,
                    out var hit, Layers.Query(Layers.Island | Layers.Ice | Layers.Default | Layers.Building)))
                return;

            // Tops of trees and signs are no place to stand.
            var kind = SystemAPI.HasComponent<Surface>(hit.Entity)
                ? SystemAPI.GetComponent<Surface>(hit.Entity).Kind
                : SurfaceKind.Other;
            var gap = (hit.Fraction * (reach + margin) - margin) * hit.SurfaceNormal.y - radius * .08f;
            if (gap >= g.Gap || hit.SurfaceNormal.y < .2f || kind is SurfaceKind.Tree or SurfaceKind.WaySign) return;

            g.Gap = gap;
            g.Normal = hit.SurfaceNormal;
            g.Type = kind == SurfaceKind.Ice ? GroundType.Ice : GroundType.Other;
        }
    }

    /// Moves the ball. Steering works towards a wanted velocity, so the same input always gives the same result, and the
    /// shape of the snow does the rest: slopes push, tracks speed up and ramps throw the ball into the air.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(GroundCheckSystem))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    public partial struct BallMoveSystem : ISystem
    {
        private const float HighestJump = 90f;

        /// How much of the pull of a slope the ball can hold against.
        private const float ClimbGrip = .9f;

        /// The spines spin this much faster than the ball rolls while it digs, in radians per second.
        private const float DigSpin = 24f;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<BallSettings>();
            state.RequireForUpdate<SnowField>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            state.CompleteDependency();
            var settings = SystemAPI.GetSingleton<BallSettings>();
            ref readonly var field = ref SystemAPI.GetSingletonRW<SnowField>().ValueRO;
            var now = SystemAPI.Time.ElapsedTime;
            var deltaTime = SystemAPI.Time.DeltaTime;

            foreach (var (ballRef, inputRef, groundRef, velocityRef, events, player, transform) in SystemAPI
                         .Query<RefRW<Ball>, RefRW<PlayerInput>, RefRW<Ground>, RefRW<PhysicsVelocity>,
                             DynamicBuffer<GameEvent>, RefRO<Player>, RefRO<LocalTransform>>())
            {
                ref var ball = ref ballRef.ValueRW;
                ref var input = ref inputRef.ValueRW;
                ref var ground = ref groundRef.ValueRW;
                ref var velocity = ref velocityRef.ValueRW.Linear;

                if (input.JumpPressed) ball.JumpRequestedAt = now;
                input.JumpPressed = false;
                if (player.ValueRO.Mode != PlayerMode.Ball)
                {
                    ball.JumpRequestedAt = double.MinValue;
                    continue;
                }

                if (ball.StunTime > 0f) ball.StunTime -= deltaTime;
                var frozen = player.ValueRO.InIntro || player.ValueRO.Busy;
                var move = ball.StunTime > 0f || frozen ? float2.zero : input.Move;
                if (math.length(move) > 1f) move = math.normalize(move);
                if (frozen) velocity.xz = 0f;

                if (ground.Touching)
                {
                    ball.Slamming &= ground.Landed;
                    Roll(ref velocity, ball, ground, move, input, Grip(field, ground, velocity, transform.ValueRO),
                        deltaTime, settings);
                }
                else
                {
                    Fly(ref velocity, ball, input, move, deltaTime, settings);
                }

                if (!frozen && ball.StunTime <= 0f) Jump(ref ball, ref ground, ref velocity, events, transform.ValueRO.Position, now, settings);
                velocity = math.clamp(velocity, -60f, 60f);

                // The ball turns exactly as far as it rolls, unless it spins on the spot to dig.
                if (math.lengthsq(velocity.xz) > 1f) ball.Heading = math.normalize(velocity.xz);
                var radius = GroundCheckSystem.BallRadius * transform.ValueRO.Scale;
                var spin = math.cross(ground.Touching ? ground.Normal : math.up(), velocity) / radius;
                if (ball.Digging) spin += math.cross(math.up(), new float3(ball.Heading.x, 0f, ball.Heading.y)) * DigSpin;
                velocityRef.ValueRW.Angular = math.rotate(math.conjugate(transform.ValueRO.Rotation), spin);
            }
        }

        private struct Surface
        {
            /// How well the ball can push itself forward and brake.
            public float Traction;
            public float SpeedFactor;
        }

        private static Surface Grip(in SnowField field, in Ground ground, float3 velocity, in LocalTransform transform)
        {
            if (ground.Type == GroundType.Ice) return new Surface {Traction = .22f, SpeedFactor = 1.1f};
            if (ground.Type != GroundType.Snow) return new Surface {Traction = 1f, SpeedFactor = 1f};

            // The ball packs the snow under it, so look ahead for an older track.
            var ahead = math.normalizesafe(velocity.xz) * (transform.Scale * .5f + .4f);
            var packed = field.PackedAt(transform.Position.xz + ahead);
            return new Surface {Traction = 1f, SpeedFactor = 1f + .2f * packed};
        }

        private static void Roll(ref float3 velocity, in Ball ball, in Ground ground, float2 move, in PlayerInput input,
            in Surface surface, float deltaTime, in BallSettings settings)
        {
            var normal = ground.Normal;
            var into = math.dot(velocity, normal);
            velocity -= normal * into;

            // Only the part of gravity along the slope matters while something holds the ball up. The spines grip when the
            // hedgehog steers uphill, so that every slope it can stand on can also be climbed.
            var gravity = new float3(0f, -settings.RiseGravity, 0f);
            var uphill = math.saturate(-math.dot(math.normalizesafe(normal.xz), move));
            var grip = ClimbGrip * uphill * surface.Traction * math.smoothstep(.45f, .6f, normal.y);
            velocity += (gravity - normal * math.dot(gravity, normal)) * ((1f - grip) * deltaTime);

            var topSpeed = (input.Sprint ? settings.SprintSpeed : settings.RollSpeed) * surface.SpeedFactor *
                           math.lerp(1f, 1.15f, ball.Growth);

            // Building takes care: the ball slows down while it lays snow, so ramps get steep enough to use.
            var building = input.Release > 0f && ball.Snow > 0f && ground.Type == GroundType.Snow;
            if (building) topSpeed = settings.BuildSpeed * math.clamp(ball.BuildPace, .25f, 1f);
            else if (ball.Digging) topSpeed = settings.DigSpeed;
            var wanted = new float3(move.x, 0f, move.y);
            wanted -= normal * math.dot(wanted, normal);
            var strength = math.length(move);
            wanted = strength > .05f ? math.normalizesafe(wanted) * strength * topSpeed : float3.zero;

            var speed = math.length(velocity);
            float acceleration;
            if (strength <= .05f)
            {
                // Steep slopes keep the ball rolling, gentle ones let it rest.
                var steepness = math.sqrt(math.max(0f, 1f - normal.y * normal.y));
                acceleration = settings.Braking * (1f - .85f * math.smoothstep(.15f, .4f, steepness));
            }
            else
            {
                var along = math.dot(velocity, wanted) / math.max(.01f, speed * math.length(wanted));
                acceleration = math.lerp(settings.TurnAcceleration, settings.Acceleration, math.saturate(along)) *
                               math.lerp(1f, .85f, ball.Growth);

                // Speed gained downhill or from a jump is kept. Steering only turns it.
                if (along > .3f && speed > topSpeed && !building && !ball.Digging)
                    wanted = math.normalize(wanted) * math.max(topSpeed, speed * (1f - .6f * deltaTime));
            }

            // On top of a growing tower the ball stays where it is.
            if (building && strength <= .05f && speed < 2f) velocity = float3.zero;
            velocity = Approach(velocity, wanted, acceleration * surface.Traction * deltaTime);

            // Sit on the surface: softly up when pressed into it, down when just above it.
            if (ground.Gap < 0f) velocity += normal * math.min(-ground.Gap * 14f, 7f);
            else velocity -= normal * math.min(ground.Gap / deltaTime * .5f, 6f);
        }

        private static void Fly(ref float3 velocity, in Ball ball, in PlayerInput input, float2 move, float deltaTime,
            in BallSettings settings)
        {
            var rising = velocity.y > 0f && (input.Jump || !ball.Jumping);
            var floating = input.Release > 0f && ball.Snow > .02f && velocity.y < 3f;
            velocity.y -= (floating ? settings.RiseGravity * .25f : rising ? settings.RiseGravity : settings.FallGravity) *
                          deltaTime;
            if (ball.Slamming) return;

            var flat = velocity.xz;
            var speed = math.length(flat);
            var strength = math.length(move);
            if (strength <= .05f) return;
            var top = math.max(input.Sprint ? settings.SprintSpeed : settings.RollSpeed, speed);
            velocity.xz = Approach(new float3(flat.x, 0f, flat.y), new float3(move.x, 0f, move.y) * top,
                settings.AirAcceleration * deltaTime).xz;
        }

        private static void Jump(ref Ball ball, ref Ground ground, ref float3 velocity,
            DynamicBuffer<GameEvent> events, float3 position, double now, in BallSettings settings)
        {
            if (ground.Touching && now - ground.JumpedAt > .15f) ball.Jumping = false;
            if (now - ball.JumpRequestedAt > settings.JumpBuffer || !ground.IsGrounded(now, settings) || ball.Jumping ||
                position.y > HighestJump) return;

            // Jumping right out of a slam turns its force around.
            var bounce = ball.SlammedAt > 0d && now - ball.SlammedAt < .3d;
            var thinAir = 1f + 1.4f * math.saturate((position.y - 15f) / 45f);
            var height = (bounce ? settings.SlamJumpHeight : settings.JumpHeight) * thinAir;
            var jump = math.sqrt(2f * settings.RiseGravity * height);
            velocity.y = math.max(0f, velocity.y) * .8f + jump;
            ball.Jumping = true;
            ball.JumpRequestedAt = double.MinValue;
            ball.SlammedAt = 0d;
            ground.JumpedAt = now;
            ground.Touching = false;
            events.Add(new GameEvent
                {Type = GameEventType.Jumped, Position = position, Strength = bounce ? 2f : 1f});
        }

        private static float3 Approach(float3 from, float3 to, float step)
        {
            var difference = to - from;
            var distance = math.length(difference);
            return distance <= step ? to : from + difference / distance * step;
        }
    }

    /// Remembers how fast the ball was going into the physics step.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(SnowDeformSystem))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    public partial struct IncomingVelocitySystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            foreach (var (ball, velocity) in SystemAPI.Query<RefRW<Ball>, RefRO<PhysicsVelocity>>())
                ball.ValueRW.IncomingVelocity = velocity.ValueRO.Linear;
        }
    }

    public static class BallActions
    {
        /// Drops part of the carried snow where the ball is.
        public static void DropSnow(ref Ball ball, DynamicBuffer<SnowStamp> stamps, float2 position, float share)
        {
            var amount = ball.Snow * share;
            ball.Snow -= amount;
            if (amount > .05f)
                stamps.Add(new SnowStamp {Kind = SnowStampKind.Mound, Position = position, Size = amount});
        }

        /// Throws the ball back from what it hit.
        public static void Bounce(ref Ball ball, ref PhysicsVelocity velocity, float3 from, float3 position,
            in BallSettings settings)
        {
            ball.StunTime = settings.HitStunTime;
            var away = (position - from) * new float3(1f, 0f, 1f);
            var speed = math.clamp(math.length(ball.IncomingVelocity.xz) * settings.HitBounce, 3f, 9f);
            velocity.Linear = math.normalizesafe(away, -math.normalizesafe(ball.IncomingVelocity)) * speed +
                              math.up() * 3f;
        }
    }
}
