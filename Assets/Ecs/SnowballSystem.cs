using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace AfterTheFire
{
    /// A snowball in flight.
    public struct Snowball : IComponentData
    {
        public float3 Velocity;
        public float Volume;
        public float TimeLeft;
    }

    public struct SnowballPrefab : IComponentData
    {
        public Entity Value;
    }

    /// Throws part of the ball ahead. It becomes a heap where it lands, or puts out a fire.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(PlantingSystem))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    public partial struct SnowballSystem : ISystem
    {
        private const float Speed = 19f;
        private const float Lift = 9f;
        private const float Gravity = 26f;
        private const float Volume = .55f;
        private const float Cooldown = .22f;
        private const float SplashRadius = 1.6f;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SnowballPrefab>();
            state.RequireForUpdate<PhysicsWorldSingleton>();
            state.RequireForUpdate<SnowField>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            state.CompleteDependency();
            var settings = SystemAPI.GetSingleton<BallSettings>();
            var physics = SystemAPI.GetSingleton<PhysicsWorldSingleton>();
            ref readonly var field = ref SystemAPI.GetSingletonRW<SnowField>().ValueRO;
            var now = SystemAPI.Time.ElapsedTime;
            var deltaTime = SystemAPI.Time.DeltaTime;
            var player = SystemAPI.GetSingletonEntity<Player>();
            var stamps = SystemAPI.GetBuffer<SnowStamp>(player);
            var splashes = SystemAPI.GetBuffer<Splash>(player);
            var events = SystemAPI.GetBuffer<GameEvent>(player);
            var ecb = new EntityCommandBuffer(Allocator.Temp);

            foreach (var (ballRef, inputRef, who, transform, velocity) in SystemAPI
                         .Query<RefRW<Ball>, RefRW<PlayerInput>, RefRO<Player>, RefRO<LocalTransform>,
                             RefRO<PhysicsVelocity>>())
            {
                var wants = inputRef.ValueRO.UsePressed;
                inputRef.ValueRW.UsePressed = false;
                ref var ball = ref ballRef.ValueRW;
                if (!wants || !settings.CanThrow || who.ValueRO.Mode != PlayerMode.Ball || who.ValueRO.Busy) continue;
                if (ball.Snow < Volume * .5f || now - ball.ThrewAt < Cooldown) continue;

                var amount = math.min(ball.Snow, Volume);
                var aim = math.lengthsq(inputRef.ValueRO.Move) > .01f ? inputRef.ValueRO.Move : velocity.ValueRO.Linear.xz;
                var direction = math.normalizesafe(new float3(aim.x, 0f, aim.y), math.forward());
                var position = transform.ValueRO.Position +
                               (direction + math.up()) * GroundCheckSystem.BallRadius * transform.ValueRO.Scale;
                ball.Snow -= amount;
                ball.ThrewAt = now;

                var ahead = math.max(0f, math.dot(velocity.ValueRO.Linear, direction));
                var snowball = ecb.Instantiate(SystemAPI.GetSingleton<SnowballPrefab>().Value);
                ecb.SetComponent(snowball, LocalTransform.FromPositionRotationScale(position, quaternion.identity, .55f));
                ecb.SetComponent(snowball, new Snowball
                    {Velocity = direction * (Speed + ahead * .6f) + math.up() * Lift, Volume = amount, TimeLeft = 6f});
                events.Add(new GameEvent {Type = GameEventType.SnowballThrown, Position = position});
            }

            foreach (var (snowball, transform, entity) in SystemAPI.Query<RefRW<Snowball>, RefRW<LocalTransform>>()
                         .WithEntityAccess())
            {
                ref var s = ref snowball.ValueRW;
                ref var position = ref transform.ValueRW.Position;
                s.Velocity.y -= Gravity * deltaTime;
                s.TimeLeft -= deltaTime;
                var step = s.Velocity * deltaTime;
                var hitSolid = physics.CastRay(new RaycastInput
                {
                    Start = position, End = position + step,
                    Filter = Layers.Query(Layers.Island | Layers.Ice | Layers.Tree | Layers.Default | Layers.Building)
                }, out var hit);
                position = hitSolid ? hit.Position : position + step;
                transform.ValueRW.Rotation = math.mul(quaternion.RotateX(12f * deltaTime), transform.ValueRO.Rotation);

                var onSnow = field.IsLoaded(position.xz) && position.y < field.HeightAt(position.xz);
                var inFire = false;
                foreach (var (tree, zone) in SystemAPI.Query<RefRO<DeadTree>, RefRO<Zone>>())
                    inFire |= tree.ValueRO.State == DeadTreeState.Burning && zone.ValueRO.Overlaps(position, .5f);

                if (!hitSolid && !onSnow && !inFire && s.TimeLeft > 0f) continue;
                if (onSnow && !hitSolid)
                    stamps.Add(new SnowStamp {Kind = SnowStampKind.Mound, Position = position.xz, Size = s.Volume});
                splashes.Add(new Splash {Position = position, Radius = SplashRadius});
                events.Add(new GameEvent {Type = GameEventType.SnowballLanded, Position = position});
                ecb.DestroyEntity(entity);
            }

            ecb.Playback(state.EntityManager);
        }
    }
}
