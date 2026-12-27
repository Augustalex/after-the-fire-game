using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace AfterTheFire
{
    /// The ball's collider, kept while the hedgehog is on foot and the player has no physics body.
    public struct BallCollider : IComponentData
    {
        public BlobAssetReference<Collider> Value;
    }

    /// Time left of the opening shot, during which the player can't move.
    public struct Intro : IComponentData
    {
        public const float WalkingAt = .1f;
        public float Length;
        public float TimeLeft;
    }

    /// Switches between rolling and walking. Port of PlayerModeController and the input rules next to it.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateBefore(typeof(GroundCheckSystem))]
    public partial struct PlayerModeSystem : ISystem
    {
        private const float MinTimeOnFoot = .25f;
        private const float SnowNeededForBurst = .25f;
        private const float MinSlamHeight = .8f;
        private const float TalkingDistance = 1.7f;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<BallSettings>();
            state.RequireForUpdate<PhysicsWorldSingleton>();
            state.RequireForUpdate<SnowField>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            state.CompleteDependency();
            var settings = SystemAPI.GetSingleton<BallSettings>();
            var now = SystemAPI.Time.ElapsedTime;
            var deltaTime = SystemAPI.Time.DeltaTime;

            foreach (var (player, intro, input, ground, events, entity) in SystemAPI
                         .Query<RefRW<Player>, RefRW<Intro>, RefRW<PlayerInput>, RefRO<Ground>, DynamicBuffer<GameEvent>>()
                         .WithEntityAccess())
            {
                var isBall = player.ValueRO.Mode == PlayerMode.Ball;
                var wantsSwitch = input.ValueRO.SwitchModePressed;
                var wantsSprint = input.ValueRO.SprintPressed;
                input.ValueRW.SwitchModePressed = false;
                input.ValueRW.SprintPressed = false;

                if (player.ValueRO.InIntro)
                {
                    intro.ValueRW.TimeLeft -= deltaTime;
                    if (isBall && intro.ValueRO.TimeLeft <= intro.ValueRO.Length * Intro.WalkingAt)
                        StartWalking(ref state, entity, events, now);
                    if (intro.ValueRO.TimeLeft > 0f) continue;

                    player.ValueRW.InIntro = false;
                    events.Add(new GameEvent {Type = GameEventType.IntroEnded});
                }
                else if (isBall)
                {
                    if (!wantsSwitch || player.ValueRO.Busy) continue;
                    if (ground.ValueRO.IsGrounded(now, settings)) StartWalking(ref state, entity, events, now);
                    else if (settings.CanSlam && ground.ValueRO.Gap > MinSlamHeight) Slam(ref state, entity, settings);
                }
                else if (!player.ValueRO.Busy && (wantsSprint || wantsSwitch || math.length(input.ValueRO.Move) > .1f &&
                         now - player.ValueRO.LastStartedWalking > MinTimeOnFoot))
                {
                    BecomeBall(ref state, entity, events, now);
                }
            }
        }

        private void Slam(ref SystemState state, Entity entity, in BallSettings settings)
        {
            ref var velocity = ref SystemAPI.GetComponentRW<PhysicsVelocity>(entity).ValueRW.Linear;
            velocity = new float3(velocity.x * .3f, -settings.SlamSpeed, velocity.z * .3f);
            SystemAPI.GetComponentRW<Ball>(entity).ValueRW.Slamming = true;
        }

        private void StartWalking(ref SystemState state, Entity entity, DynamicBuffer<GameEvent> events, double now)
        {
            var player = SystemAPI.GetComponentRW<Player>(entity);
            var ball = SystemAPI.GetComponentRW<Ball>(entity);
            var transform = SystemAPI.GetComponentRW<LocalTransform>(entity);
            var position = transform.ValueRO.Position;

            if (ball.ValueRO.Growth > SnowNeededForBurst)
                events.Add(new GameEvent {Type = GameEventType.SnowBurst, Position = position});

            // The snow of the ball stays behind, and the hedgehog stands on top of it. Whoever comes to talk leaves it a few
            // steps away instead, and stands face to face.
            var radius = GroundCheckSystem.BallRadius * transform.ValueRO.Scale;
            var heading = ball.ValueRO.Heading;
            var forward = math.lengthsq(heading) > .01f
                ? new float3(heading.x, 0f, heading.y)
                : math.mul(transform.ValueRO.Rotation, math.forward()) * new float3(1f, 0f, 1f);
            var feet = position - new float3(0f, radius, 0f);
            var heap = position.xz;
            if (FindCompany(position, radius, out var company))
            {
                var away = math.normalizesafe((position - company).xz, -math.normalizesafe(forward.xz, new float2(0f, 1f)));
                feet = StandingAt(company.xz + away * TalkingDistance, math.min(feet.y, company.y));
                heap = company.xz + away * (TalkingDistance + 2f + radius * 2f);
                forward = new float3(-away.x, 0f, -away.y);
            }

            if (SystemAPI.GetComponent<Ground>(entity).Type == GroundType.Snow)
                BallActions.DropSnow(ref ball.ValueRW, SystemAPI.GetBuffer<SnowStamp>(entity), heap, 1f);
            ball.ValueRW.Snow = 0f;
            ball.ValueRW.Growth = 0f;
            ball.ValueRW.Visible = false;
            transform.ValueRW.Scale = ball.ValueRO.StartScale;

            var hog = SystemAPI.GetComponentRW<Hog>(entity);
            hog.ValueRW.Position = feet;
            hog.ValueRW.Rotation = quaternion.LookRotationSafe(forward, math.up());
            hog.ValueRW.VerticalSpeed = 0f;

            // Without a collider the body stays where the hedgehog puts it.
            SystemAPI.SetComponent(entity, new PhysicsCollider());
            SystemAPI.SetComponent(entity, new PhysicsVelocity());

            player.ValueRW.Mode = PlayerMode.Walking;
            player.ValueRW.LastStartedWalking = now;
            events.Add(new GameEvent {Type = GameEventType.StartedWalking, Position = position});
        }

        /// Somebody within reach, and where their middle is.
        private bool FindCompany(float3 position, float radius, out float3 company)
        {
            company = default;
            var physics = SystemAPI.GetSingleton<PhysicsWorldSingleton>();
            if (!physics.CalculateDistance(new PointDistanceInput
                {
                    Position = position, MaxDistance = radius + TalkingDistance, Filter = Layers.Query(Layers.Character)
                }, out var closest)) return false;
            company = physics.Bodies[closest.RigidBodyIndex].CalculateAabb().Center;
            return true;
        }

        /// The ground there, if it is about as high as here.
        private float3 StandingAt(float2 spot, float height)
        {
            var physics = SystemAPI.GetSingleton<PhysicsWorldSingleton>();
            var isGround = physics.CastRay(new RaycastInput
            {
                Start = new float3(spot.x, height + 1.6f, spot.y), End = new float3(spot.x, height - 5f, spot.y),
                Filter = Layers.Query(Layers.Island | Layers.Ice | Layers.Default | Layers.Building)
            }, out var hit);
            if (isGround) height = hit.Position.y;
            ref readonly var field = ref SystemAPI.GetSingletonRW<SnowField>().ValueRO;
            if (field.IsLoaded(spot) && math.abs(field.HeightAt(spot) - height) < 2.5f)
                height = isGround ? math.max(height, field.HeightAt(spot)) : field.HeightAt(spot);
            return new float3(spot.x, height, spot.y);
        }

        private void BecomeBall(ref SystemState state, Entity entity, DynamicBuffer<GameEvent> events, double now)
        {
            var player = SystemAPI.GetComponentRW<Player>(entity);
            var transform = SystemAPI.GetComponentRW<LocalTransform>(entity);
            var hog = SystemAPI.GetComponent<Hog>(entity);

            // Turns the way it is about to roll.
            var move = SystemAPI.GetComponent<PlayerInput>(entity).Move;
            var way = math.lengthsq(move) > .01f ? move : math.rotate(hog.Rotation, math.forward()).xz;
            SystemAPI.GetComponentRW<Ball>(entity).ValueRW.Heading = math.normalizesafe(way, new float2(0f, 1f));

            transform.ValueRW.Rotation = hog.Rotation;
            transform.ValueRW.Position = hog.Position +
                                         new float3(0f, GroundCheckSystem.BallRadius * transform.ValueRO.Scale + .02f, 0f);
            SystemAPI.SetComponent(entity,
                new PhysicsCollider {Value = SystemAPI.GetComponent<BallCollider>(entity).Value});

            player.ValueRW.Mode = PlayerMode.Ball;
            player.ValueRW.LastTurnedToBall = now;
            events.Add(new GameEvent {Type = GameEventType.BecameBall, Position = transform.ValueRO.Position});
        }
    }

    /// The hedgehog on foot only stands or falls: moving turns it into a ball.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(PlayerModeSystem))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    public partial struct HogSystem : ISystem
    {
        private const float Gravity = -15f;
        private const float IslandGravity = -30f;
        private const float StepHeight = .25f;

        /// The heap of the ball piles up below whoever stands up, not over them.
        private const float StandingUp = .3f;
        private const uint Solid = Layers.Island | Layers.Ice | Layers.Default | Layers.Tree | Layers.Building;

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
            var deltaTime = SystemAPI.Time.DeltaTime;
            var now = SystemAPI.Time.ElapsedTime;

            foreach (var (hogRef, player, transform) in SystemAPI
                         .Query<RefRW<Hog>, RefRO<Player>, RefRW<LocalTransform>>())
            {
                ref var hog = ref hogRef.ValueRW;
                if (player.ValueRO.Mode == PlayerMode.Ball)
                {
                    hog.Position = transform.ValueRO.Position;
                    hog.Rotation = transform.ValueRO.Rotation;
                    continue;
                }

                var nearIsland = physics.CheckSphere(hog.Position, 2f, Layers.Query(Layers.Island));
                hog.VerticalSpeed = math.max(-53f, hog.VerticalSpeed + (nearIsland ? IslandGravity : Gravity) * deltaTime);

                var fall = -hog.VerticalSpeed * deltaTime;
                var start = hog.Position + new float3(0f, hog.Radius + StepHeight, 0f);
                hog.Grounded = physics.SphereCast(start, hog.Radius, math.down(), StepHeight + fall, out var hit,
                    Layers.Query(Solid));
                if (hog.Grounded)
                {
                    hog.Position.y += StepHeight - hit.Fraction * (StepHeight + fall);
                    hog.VerticalSpeed = -2f;
                }
                else
                {
                    hog.Position.y -= fall;
                }

                // Snow lifts whoever stands on it, a bit at a time.
                var below = field.IsLoaded(hog.Position.xz) ? field.HeightAt(hog.Position.xz) - hog.Position.y : -1f;
                if (below > 0f && below < 3f)
                {
                    var isStandingUp = now - player.ValueRO.LastStartedWalking < StandingUp;
                    hog.Position.y += isStandingUp ? below : math.min(below, deltaTime * 6f);
                    hog.VerticalSpeed = -2f;
                    hog.Grounded = true;
                }

                transform.ValueRW.Position = hog.Position;
                transform.ValueRW.Rotation = hog.Rotation;
            }
        }
    }

    /// Points a static collider at the island it's part of.
    public struct IslandPart : IComponentData
    {
        public Entity Island;
    }

    /// Plants a pine cone on an island whose fires are out.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(HogSystem))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    public partial struct PlantingSystem : ISystem
    {
        private const float Reach = 2f;

        /// Far enough that the tree doesn't grow up around whoever plants it.
        private const float ArmsLength = 1.9f;

        [BurstCompile]
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<PhysicsWorldSingleton>();

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var physics = SystemAPI.GetSingleton<PhysicsWorldSingleton>();
            foreach (var (input, inventory, player, hog, transform, events) in SystemAPI
                         .Query<RefRW<PlayerInput>, RefRW<Inventory>, RefRO<Player>, RefRO<Hog>, RefRO<LocalTransform>,
                             DynamicBuffer<GameEvent>>())
            {
                if (!input.ValueRO.UsePressed) continue;
                if (inventory.ValueRO.PineCones <= 0) continue;

                var feet = player.ValueRO.Mode == PlayerMode.Ball
                    ? transform.ValueRO.Position - new float3(0f, transform.ValueRO.Scale * .5f, 0f)
                    : hog.ValueRO.Position;
                var inAir = !physics.CastRay(new RaycastInput
                {
                    Start = hog.ValueRO.Position + new float3(0f, .1f, 0f), End = hog.ValueRO.Position - new float3(0f, 2f, 0f),
                    Filter = Layers.Query(~Layers.Player)
                });
                if (inAir) continue;

                var islandEntity = FindIsland(ref state, physics, feet);
                if (islandEntity == Entity.Null) continue;

                var island = SystemAPI.GetComponentRW<Island>(islandEntity);
                if (island.ValueRO.State == IslandState.OnFire) continue;

                input.ValueRW.UsePressed = false;
                inventory.ValueRW.PineCones--;
                island.ValueRW.TreesPlanted++;
                events.Add(new GameEvent
                {
                    Type = GameEventType.TreePlanted, Source = islandEntity,
                    Position = InFront(physics, feet, math.rotate(hog.ValueRO.Rotation, math.forward()))
                });
            }
        }

        /// At arm's length, if there is ground of about the same height there. Otherwise right here.
        private static float3 InFront(in PhysicsWorldSingleton physics, float3 feet, float3 way)
        {
            var spot = feet + math.normalizesafe(way * new float3(1f, 0f, 1f), math.forward()) * ArmsLength;
            return physics.CastRay(new RaycastInput
            {
                Start = spot + math.up() * 1.5f, End = spot - math.up() * 1.5f, Filter = Layers.Query(Layers.Island)
            }, out var ground)
                ? ground.Position
                : feet;
        }

        private Entity FindIsland(ref SystemState state, in PhysicsWorldSingleton physics, float3 position)
        {
            var hits = new NativeList<DistanceHit>(Allocator.Temp);
            physics.OverlapSphere(position, Reach, ref hits, Layers.Query(Layers.Island));
            foreach (var hit in hits)
                if (SystemAPI.HasComponent<IslandPart>(hit.Entity))
                    return SystemAPI.GetComponent<IslandPart>(hit.Entity).Island;
            return Entity.Null;
        }
    }
}
