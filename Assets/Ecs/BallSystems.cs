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
        public const uint Ground = Island | Terrain | Ice;

        /// Collision matrix from DynamicsManager: trees ignore items and terrain.
        public static CollisionFilter Filter(uint layer) => new CollisionFilter
        {
            BelongsTo = layer,
            CollidesWith = layer switch
            {
                Tree => ~(Item | Terrain),
                Item => ~Tree,
                Terrain => ~Tree,
                _ => ~0u
            }
        };

        public static CollisionFilter Query(uint layers) => new CollisionFilter
        {
            BelongsTo = ~0u,
            CollidesWith = layers
        };
    }

    /// The rules from GroundCheck.cs.
    public static class GroundExtensions
    {
        private const double TimeBeforeCountedAsOffGround = .25;

        public static bool IsGrounded(this in Ground ground, double now, in BallSettings settings) =>
            ground.Touching || ground.WasTouching || now - ground.LeftAt < settings.CoyoteTime;

        public static float TimeOffGround(this in Ground ground, double now) =>
            ground.Touching ? 0f : (float) (now - ground.LeftAt);

        public static bool IsOffGround(this in Ground ground, double now, in BallSettings settings) =>
            !ground.IsGrounded(now, settings) && ground.TimeOffGround(now) > TimeBeforeCountedAsOffGround;

        public static bool IsOn(this in Ground ground, GroundType type, double now, in BallSettings settings) =>
            ground.Type == type && !ground.IsOffGround(now, settings);

        public static bool JustLanded(this in Ground ground, double now) =>
            ground.Touching && !ground.WasTouching && now - ground.LeftAt > TimeBeforeCountedAsOffGround;
    }

    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    public partial struct GroundCheckSystem : ISystem
    {
        private const float RayLengthFactor = 4f;

        /// Radius of the ball's collider before scaling.
        public const float BallRadius = .3f;

        [BurstCompile]
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<PhysicsWorldSingleton>();

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var physics = SystemAPI.GetSingleton<PhysicsWorldSingleton>();
            var now = SystemAPI.Time.ElapsedTime;

            foreach (var (ground, player, transform, events) in SystemAPI
                         .Query<RefRW<Ground>, RefRO<Player>, RefRO<LocalTransform>, DynamicBuffer<GameEvent>>())
            {
                if (player.ValueRO.Mode != PlayerMode.Ball) continue;

                ref var g = ref ground.ValueRW;
                var start = transform.ValueRO.Position + new float3(0f, BallRadius, 0f);
                var ray = new RaycastInput
                {
                    Start = start,
                    End = start - new float3(0f, BallRadius * RayLengthFactor, 0f),
                    Filter = Layers.Query(Layers.Ground)
                };

                g.WasTouching = g.Touching;
                g.Touching = physics.CastRay(ray, out var hit);
                if (g.Touching)
                {
                    var kind = SystemAPI.HasComponent<Surface>(hit.Entity)
                        ? SystemAPI.GetComponent<Surface>(hit.Entity).Kind
                        : SurfaceKind.Other;
                    g.Type = kind switch
                    {
                        SurfaceKind.Ice => GroundType.Ice,
                        SurfaceKind.Snow => GroundType.Snow,
                        _ => GroundType.Other
                    };
                }

                if (g.JustLanded(now))
                    events.Add(new GameEvent {Type = GameEventType.Landed, Position = transform.ValueRO.Position});

                if (g.WasTouching && !g.Touching) g.LeftAt = now;
            }
        }
    }

    /// Port of PlayerBallMover. That script ran every frame and added `force * Time.deltaTime`, which the physics step
    /// multiplied by the fixed step again. Running once per step therefore uses `deltaTime * deltaTime`.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(GroundCheckSystem))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    public partial struct BallMoveSystem : ISystem
    {
        private const float MaxJumpHeight = 8f;
        private const float HoverForce = 2750f;

        [BurstCompile]
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<BallSettings>();

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var settings = SystemAPI.GetSingleton<BallSettings>();
            var now = SystemAPI.Time.ElapsedTime;
            var deltaTime = SystemAPI.Time.DeltaTime;

            foreach (var (ballRef, inputRef, groundRef, velocityRef, dampingRef, player, transform) in SystemAPI
                         .Query<RefRW<Ball>, RefRW<PlayerInput>, RefRW<Ground>, RefRW<PhysicsVelocity>,
                             RefRW<PhysicsDamping>, RefRO<Player>, RefRO<LocalTransform>>())
            {
                ref var ball = ref ballRef.ValueRW;
                ref var input = ref inputRef.ValueRW;
                ref var ground = ref groundRef.ValueRW;
                ref var velocity = ref velocityRef.ValueRW.Linear;

                UpdateJumpButton(ref ball, ref input, now);
                if (player.ValueRO.Mode != PlayerMode.Ball) continue;
                if (player.ValueRO.InIntro) velocity = float3.zero;

                if (ground.IsOffGround(now, settings))
                {
                    dampingRef.ValueRW.Linear = settings.InAirDrag;
                    velocity.y -= ExtraGravity(ground.TimeOffGround(now), settings) * deltaTime * deltaTime;
                }
                else
                {
                    dampingRef.ValueRW.Linear = Drag(ball, input, ground, now, settings);
                }

                if (ball.StunTime > 0f) ball.StunTime -= deltaTime;
                if (ball.StunTime > 0f || player.ValueRO.InIntro) continue;

                if (ground.IsGrounded(now, settings)) TrackMoveTime(ref ball, input, velocity, deltaTime);
                Jump(ref ball, ref ground, ref velocity, input, transform.ValueRO.Position.y, now, deltaTime, settings);
                Hover(ref velocity, ball, input, ground, now, deltaTime, settings);
                Move(ref ball, ref velocity, input, ground, now, deltaTime, settings);
            }
        }

        private static void UpdateJumpButton(ref Ball ball, ref PlayerInput input, double now)
        {
            if (input.JumpPressed && !ball.JumpHeld)
            {
                ball.JumpHeld = true;
                ball.JumpRequestedAt = now;
            }
            else if (!input.Jump)
            {
                ball.JumpHeld = false;
            }

            input.JumpPressed = false;
        }

        private static float ExtraGravity(float timeOffGround, in BallSettings settings)
        {
            var growth = math.pow(timeOffGround * settings.GravityMultiplierBase, settings.GravityMultiplierExponent);
            return settings.Gravity * math.clamp(1f + growth, 1f, settings.GravityMultiplierMax);
        }

        private static float Drag(in Ball ball, in PlayerInput input, in Ground ground, double now,
            in BallSettings settings)
        {
            if (ground.IsOn(GroundType.Ice, now, settings)) return settings.OnIceDrag;
            if (input.Sprint) return settings.BoostDrag;
            return ball.Moving ? settings.MovingDrag : settings.StillDrag;
        }

        private static void TrackMoveTime(ref Ball ball, in PlayerInput input, float3 velocity, float deltaTime)
        {
            if (math.length(velocity) > 2f) ball.MoveTime += deltaTime;
            else if (math.length(input.Move) < .25f) ball.MoveTime = 0f;

            ball.BoostTime = input.Sprint ? ball.BoostTime + deltaTime : 0f;
        }

        private static void Jump(ref Ball ball, ref Ground ground, ref float3 velocity, in PlayerInput input,
            float height, double now, float deltaTime, in BallSettings settings)
        {
            var grounded = ground.IsGrounded(now, settings);
            if (!ball.JumpHeld || !(ball.JumpStarted || grounded))
            {
                if (!grounded) return;
                ball.JumpStarted = false;
                ball.JumpHeld = false;
                return;
            }

            if (!ball.JumpStarted && now - ground.JumpedAt > settings.MinTimeBetweenJumps)
            {
                ball.JumpStarted = true;
                ground.JumpedAt = now;
                velocity += new float3(input.Move.x * settings.JumpDirectionalPush, settings.InitialJumpForce,
                    input.Move.y * settings.JumpDirectionalPush);
                return;
            }

            var timeJumping = (float) (now - ball.JumpRequestedAt);
            if (timeJumping >= settings.JumpTime) return;

            var force = height > MaxJumpHeight
                ? settings.JumpForce * (height - MaxJumpHeight)
                : settings.JumpForce * settings.JumpCurve.Value.Evaluate(timeJumping / settings.JumpTime);
            velocity.y += force * deltaTime * deltaTime;
        }

        /// Letting go of snow in mid air gives a little lift.
        private static void Hover(ref float3 velocity, in Ball ball, in PlayerInput input, in Ground ground, double now,
            float deltaTime, in BallSettings settings)
        {
            if (input.Release > 0f && ball.Growth > .01f && ground.IsOffGround(now, settings))
                velocity.y += HoverForce * deltaTime * deltaTime;
        }

        private static void Move(ref Ball ball, ref float3 velocity, in PlayerInput input, in Ground ground, double now,
            float deltaTime, in BallSettings settings)
        {
            var direction = new float3(input.Move.x, 0f, input.Move.y);
            if (math.all(direction == 0f))
            {
                if (ball.StopDelay < 0f)
                {
                    ball.StopDelay = .2f;
                    ball.Moving = false;
                }
                else
                {
                    ball.StopDelay -= deltaTime;
                }

                return;
            }

            ball.Moving = true;

            var startBoost = math.max(0f, settings.MinSpeed - math.length(velocity)) / settings.MinSpeed *
                             settings.StartBoost;
            var force = math.normalize(direction) *
                        (settings.Speed + startBoost + (input.Sprint ? settings.ShiftBoost : 0f));

            if (ground.IsOn(GroundType.Ice, now, settings))
            {
                var wobble = ball.Random.NextFloat3Direction() * math.pow(ball.Random.NextFloat(), 1f / 3f);
                force = force * settings.IceMovementMultiplier + wobble *
                    ball.Random.NextFloat(settings.IceMinRandomMotion, settings.IceMaxRandomMotion);
            }

            var airPenalty = ground.IsOffGround(now, settings) ? .3f : 1f;
            velocity += force * (airPenalty * deltaTime * deltaTime);
        }
    }

    /// Remembers how fast the ball was going into the physics step.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(BallMoveSystem))]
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

    /// Port of PlayerGrower: the ball picks up snow while it rolls and shrinks while it lets go.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(PhysicsSystemGroup))]
    public partial struct BallGrowSystem : ISystem
    {
        public const float MaxScale = 2f;

        [BurstCompile]
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<BallSettings>();

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var settings = SystemAPI.GetSingleton<BallSettings>();
            var now = SystemAPI.Time.ElapsedTime;
            var deltaTime = SystemAPI.Time.DeltaTime;

            foreach (var (ballRef, transform, player, input, ground, velocity) in SystemAPI
                         .Query<RefRW<Ball>, RefRW<LocalTransform>, RefRO<Player>, RefRO<PlayerInput>, RefRO<Ground>,
                             RefRO<PhysicsVelocity>>())
            {
                if (player.ValueRO.Mode != PlayerMode.Ball) continue;

                ref var ball = ref ballRef.ValueRW;
                ref var scale = ref transform.ValueRW.Scale;

                if (scale > ball.StartScale) ball.Visible = true;
                if (ball.StunTime > 0f || player.ValueRO.InIntro) continue;

                if (input.ValueRO.Release > 0f)
                {
                    scale = math.clamp(scale - input.ValueRO.Release * deltaTime * .5f, ball.StartScale, MaxScale);
                }
                else if (ground.ValueRO.IsOn(GroundType.Snow, now, settings) &&
                         math.length(velocity.ValueRO.Linear) > 1f)
                {
                    var moveTime = math.saturate(math.max(ball.MoveTime - .5f, 0f) / 12f);
                    var rate = .004f + (input.ValueRO.Sprint ? 4f : .8f) * moveTime;

                    ball.MaxSizeReached = scale >= MaxScale * .98f;
                    scale = math.min(MaxScale, scale + rate * RoomToGrow(scale, ball.StartScale) * deltaTime);
                }

                ball.Growth = Progress(scale, ball.StartScale);
            }
        }

        public static float Progress(float scale, float startScale) =>
            math.saturate((scale - startScale) / (MaxScale - startScale));

        /// 1 for a bare ball, easing to 0 at full size.
        public static float RoomToGrow(float scale, float startScale) =>
            math.saturate(SnowMath.OutSine(1f - Progress(scale, startScale)));
    }

    public static class BallActions
    {
        public static void ReleaseAllSnow(ref Ball ball, ref LocalTransform transform)
        {
            ball.MoveTime = 0f;
            ball.BoostTime = 0f;
            transform.Scale = ball.StartScale;
            ball.Growth = 0f;
        }

        public static void ReleaseThirdOfSnow(ref Ball ball, ref LocalTransform transform)
        {
            var amount = (BallGrowSystem.MaxScale - ball.StartScale) * .36f;
            transform.Scale = math.clamp(transform.Scale - amount, ball.StartScale, BallGrowSystem.MaxScale);
            ball.Growth = BallGrowSystem.Progress(transform.Scale, ball.StartScale);
        }

        public static void Bounce(ref Ball ball, ref PhysicsVelocity velocity, in BallSettings settings)
        {
            ball.StunTime = settings.TreeHitStunTime;
            velocity.Linear -= velocity.Linear * settings.HitTreeReturnForce;
        }
    }
}
