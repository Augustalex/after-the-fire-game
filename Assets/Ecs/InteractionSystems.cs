using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace AfterTheFire
{
    /// Bodies the ball touched during the previous step, so a hit only counts once per touch.
    [InternalBufferCapacity(8)]
    public struct BallContact : IBufferElementData
    {
        public Entity Value;
    }

    /// Replaces the OnCollisionEnter methods on trees, signs, ice and items.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(PhysicsSystemGroup))]
    public partial struct BallCollisionSystem : ISystem
    {
        private const float HardHitSpeed = 6f;
        private const float IceCrackSpeed = 15f;
        private const float HarvestSeconds = 60f * 10f;

        /// A tree only drops its cone when a big ball hits it at speed.
        private const float GrowthToShakeTree = .6f;
        private const float SpeedToShakeTree = 5f;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SimulationSingleton>();
            state.RequireForUpdate<BallSettings>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            state.CompleteDependency();

            var settings = SystemAPI.GetSingleton<BallSettings>();
            var now = SystemAPI.Time.ElapsedTime;
            var ecb = new EntityCommandBuffer(Allocator.Temp);

            foreach (var (ballRef, transform, velocityRef, inventory, contacts, events, player, entity) in SystemAPI
                         .Query<RefRW<Ball>, RefRO<LocalTransform>, RefRW<PhysicsVelocity>, RefRW<Inventory>,
                             DynamicBuffer<BallContact>, DynamicBuffer<GameEvent>, RefRO<Player>>().WithEntityAccess())
            {
                if (player.ValueRO.Mode != PlayerMode.Ball)
                {
                    contacts.Clear();
                    continue;
                }

                var touching = new NativeList<Entity>(8, Allocator.Temp);
                foreach (var collision in SystemAPI.GetSingleton<SimulationSingleton>().AsSimulation().CollisionEvents)
                {
                    var other = collision.EntityA == entity ? collision.EntityB :
                        collision.EntityB == entity ? collision.EntityA : Entity.Null;
                    if (other != Entity.Null && !touching.Contains(other)) touching.Add(other);
                }

                ref var ball = ref ballRef.ValueRW;
                foreach (var other in touching)
                {
                    if (Contains(contacts, other)) continue;

                    var fallSpeed = -ball.IncomingVelocity.y;
                    var speed = math.length(ball.IncomingVelocity);
                    if (fallSpeed > HardHitSpeed)
                        events.Add(new GameEvent {Type = GameEventType.HitHard, Source = other, Strength = fallSpeed});

                    if (fallSpeed > IceCrackSpeed && SystemAPI.HasComponent<IceCrackLevel>(other))
                    {
                        var crack = SystemAPI.GetComponentRW<IceCrackLevel>(other);
                        crack.ValueRW.Value = math.min(1f, crack.ValueRO.Value + .1f);
                    }

                    if (SystemAPI.HasComponent<Item>(other))
                        Collect(ref state, ref ecb, other, ref inventory.ValueRW, events);

                    if (!SystemAPI.HasComponent<Sway>(other) || !SystemAPI.HasComponent<Surface>(other)) continue;
                    var sway = SystemAPI.GetComponentRW<Sway>(other);
                    if (sway.ValueRO.Active) continue;

                    var kind = SystemAPI.GetComponent<Surface>(other).Kind;
                    var isTree = SystemAPI.HasComponent<WildTree>(other);
                    if (isTree && (ball.Growth < GrowthToShakeTree || speed < SpeedToShakeTree))
                    {
                        events.Add(new GameEvent
                            {Type = GameEventType.TreeHitTooSoftly, Source = other, Strength = speed});
                        continue;
                    }

                    if (!isTree && kind != SurfaceKind.WaySign) continue;

                    var type = GameEventType.SignHit;
                    if (isTree)
                    {
                        var tree = SystemAPI.GetComponentRW<WildTree>(other);
                        var ready = now - tree.ValueRO.HarvestedAt > HarvestSeconds;
                        if (ready)
                        {
                            tree.ValueRW.HarvestedAt = now;
                            tree.ValueRW.ConePending = true;
                        }

                        type = ready ? GameEventType.TreeConeReleased : GameEventType.TreeAlreadyHarvested;
                    }

                    events.Add(new GameEvent {Type = type, Source = other, Strength = speed});
                    SwaySystem.Shake(ref sway.ValueRW, SystemAPI.GetComponent<LocalTransform>(other).Rotation,
                        ref ball.Random);
                    var stamps = SystemAPI.GetBuffer<SnowStamp>(entity);
                    BallActions.Bounce(ref ball, ref velocityRef.ValueRW,
                        SystemAPI.GetComponent<LocalTransform>(other).Position, transform.ValueRO.Position, settings);
                    BallActions.DropSnow(ref ball, stamps, transform.ValueRO.Position.xz, .5f);
                }

                contacts.Clear();
                foreach (var other in touching) contacts.Add(new BallContact {Value = other});
            }

            ecb.Playback(state.EntityManager);
        }

        private static bool Contains(DynamicBuffer<BallContact> contacts, Entity entity)
        {
            foreach (var contact in contacts)
                if (contact.Value == entity)
                    return true;
            return false;
        }

        private void Collect(ref SystemState state, ref EntityCommandBuffer ecb, Entity entity,
            ref Inventory inventory, DynamicBuffer<GameEvent> events)
        {
            var item = SystemAPI.GetComponentRW<Item>(entity);
            if (item.ValueRO.Collected) return;

            item.ValueRW.Collected = true;
            if (item.ValueRO.Kind == ItemKind.Log) inventory.Logs++;
            else inventory.PineCones++;

            events.Add(new GameEvent {Type = GameEventType.ItemCollected, Strength = (float) item.ValueRO.Kind});
            ecb.DestroyEntity(entity);
        }
    }

    /// An area that reacts to the player. Replaces trigger colliders.
    public struct Zone : IComponentData
    {
        public float3 Center;
        public quaternion Rotation;
        public float3 Extents;
        public bool BallInside;
        public bool HogInside;

        public bool Overlaps(float3 point, float radius)
        {
            var local = math.mul(math.conjugate(Rotation), point - Center);
            var closest = math.clamp(local, -Extents, Extents);
            return math.distancesq(local, closest) <= radius * radius;
        }
    }

    public enum ZoneChange : byte
    {
        Entered,
        Exited
    }

    [InternalBufferCapacity(8)]
    public struct ZoneEvent : IBufferElementData
    {
        public Entity Zone;
        public ZoneChange Change;
        public PlayerMode Mode;

        /// Set once the simulation has acted on it. The presentation layer removes it later.
        public bool Handled;
    }

    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(BallCollisionSystem))]
    public partial struct ZoneSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<Player>();

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var playerEntity = SystemAPI.GetSingletonEntity<Player>();
            var isBall = SystemAPI.GetComponent<Player>(playerEntity).Mode == PlayerMode.Ball;
            var transform = SystemAPI.GetComponent<LocalTransform>(playerEntity);
            var hog = SystemAPI.GetComponent<Hog>(playerEntity);
            var events = SystemAPI.GetBuffer<ZoneEvent>(playerEntity);

            foreach (var (zoneRef, entity) in SystemAPI.Query<RefRW<Zone>>().WithEntityAccess())
            {
                ref var zone = ref zoneRef.ValueRW;
                var ballInside = isBall && zone.Overlaps(transform.Position, GroundCheckSystem.BallRadius * transform.Scale);
                var hogInside = !isBall && zone.Overlaps(hog.Position + hog.Center, hog.Radius);

                // Leaving comes first, so switching modes inside a zone ends on the arrival.
                if (isBall) Report(events, entity, zone.HogInside, hogInside, PlayerMode.Walking);
                Report(events, entity, zone.BallInside, ballInside, PlayerMode.Ball);
                if (!isBall) Report(events, entity, zone.HogInside, hogInside, PlayerMode.Walking);
                zone.BallInside = ballInside;
                zone.HogInside = hogInside;
            }
        }

        private static void Report(DynamicBuffer<ZoneEvent> events, Entity zone, bool was, bool isNow, PlayerMode mode)
        {
            if (was == isNow) return;
            events.Add(new ZoneEvent
                {Zone = zone, Mode = mode, Change = isNow ? ZoneChange.Entered : ZoneChange.Exited});
        }
    }

    /// Burning trees: put out by a big enough ball, felled for logs on the next hit.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(ZoneSystem))]
    public partial struct DeadTreeSystem : ISystem
    {
        private const float GrowthNeeded = .2f;
        private const float SpeedToFell = 5f;

        /// Share of the ball it takes to put out a tree.
        private const float SnowUsed = .4f;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<BallSettings>();
            state.RequireForUpdate<Player>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var settings = SystemAPI.GetSingleton<BallSettings>();
            var player = SystemAPI.GetSingletonEntity<Player>();
            var events = SystemAPI.GetBuffer<GameEvent>(player);
            var ball = SystemAPI.GetComponentRW<Ball>(player);
            var velocity = SystemAPI.GetComponentRW<PhysicsVelocity>(player);
            var position = SystemAPI.GetComponent<LocalTransform>(player).Position;
            var cheating = SystemAPI.HasComponent<Cheating>(player);

            PutOutFromAfar(ref state, player, events);

            var changes = SystemAPI.GetBuffer<ZoneEvent>(player);
            for (var i = 0; i < changes.Length; i++)
            {
                var change = changes[i];
                if (change.Handled) continue;
                changes.ElementAt(i).Handled = true;
                if (change.Change != ZoneChange.Entered || change.Mode != PlayerMode.Ball) continue;
                if (!SystemAPI.HasComponent<DeadTree>(change.Zone)) continue;

                var treeRef = SystemAPI.GetComponentRW<DeadTree>(change.Zone);
                ref var tree = ref treeRef.ValueRW;
                if (tree.State == DeadTreeState.Felled) continue;

                var hit = new GameEvent
                    {Source = change.Zone, Position = position, Strength = math.length(ball.ValueRO.IncomingVelocity)};

                if (tree.State == DeadTreeState.Dead)
                {
                    if (hit.Strength < SpeedToFell) continue;
                    tree.State = DeadTreeState.Felled;
                    hit.Type = GameEventType.DeadTreeFelled;
                }
                else if (ball.ValueRO.Growth > GrowthNeeded || cheating)
                {
                    BallActions.DropSnow(ref ball.ValueRW, SystemAPI.GetBuffer<SnowStamp>(player), position.xz, SnowUsed);
                    hit.Type = GameEventType.FireExtinguished;
                    PutOut(ref state, ref tree);
                }
                else
                {
                    hit.Type = GameEventType.FireHitWithoutSnow;
                }

                events.Add(hit);
                var treeTransform = SystemAPI.GetComponent<LocalTransform>(change.Zone);
                SwaySystem.Shake(ref SystemAPI.GetComponentRW<Sway>(change.Zone).ValueRW, treeTransform.Rotation,
                    ref tree.Random);
                BallActions.Bounce(ref ball.ValueRW, ref velocity.ValueRW, treeTransform.Position, position, settings);
            }
        }

        private void PutOut(ref SystemState state, ref DeadTree tree)
        {
            tree.State = DeadTreeState.Dead;
            if (SystemAPI.HasComponent<Island>(tree.Island))
                SystemAPI.GetComponentRW<Island>(tree.Island).ValueRW.TreesExtinguished++;
        }

        /// Snowballs and slams reach fires the ball doesn't touch.
        private void PutOutFromAfar(ref SystemState state, Entity player, DynamicBuffer<GameEvent> events)
        {
            var splashes = SystemAPI.GetBuffer<Splash>(player);
            if (splashes.Length == 0) return;

            var burning = SystemAPI.QueryBuilder().WithAll<DeadTree, Zone>().Build().ToEntityArray(Allocator.Temp);
            foreach (var splash in splashes)
            foreach (var entity in burning)
            {
                var tree = SystemAPI.GetComponentRW<DeadTree>(entity);
                if (tree.ValueRO.State != DeadTreeState.Burning) continue;
                if (!SystemAPI.GetComponent<Zone>(entity).Overlaps(splash.Position, splash.Radius)) continue;

                PutOut(ref state, ref tree.ValueRW);
                events.Add(new GameEvent
                    {Type = GameEventType.FireExtinguished, Source = entity, Position = splash.Position});
                SwaySystem.Shake(ref SystemAPI.GetComponentRW<Sway>(entity).ValueRW,
                    SystemAPI.GetComponent<LocalTransform>(entity).Rotation, ref tree.ValueRW.Random);
            }

            splashes.Clear();
        }
    }

    /// Present on the player while cheat mode is on.
    public struct Cheating : IComponentData
    {
    }

    /// Swings trees and signs after a hit, then lets them drop what they were holding.
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(FixedStepSimulationSystemGroup))]
    [UpdateBefore(typeof(TransformSystemGroup))]
    public partial struct SwaySystem : ISystem
    {
        private const float SwingTime = .15f;
        private const float MaxAngle = 4f;

        [BurstCompile]
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<ItemPrefabs>();

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            state.Dependency = new SwingJob {DeltaTime = SystemAPI.Time.DeltaTime}.ScheduleParallel(state.Dependency);
            state.CompleteDependency();

            var prefabs = SystemAPI.GetSingleton<ItemPrefabs>();
            var ecb = new EntityCommandBuffer(Allocator.Temp);

            foreach (var (tree, sway, transform) in SystemAPI
                         .Query<RefRW<WildTree>, RefRO<Sway>, RefRO<LocalTransform>>())
            {
                if (!tree.ValueRO.ConePending || sway.ValueRO.Remaining > 1) continue;
                tree.ValueRW.ConePending = false;
                Drop(ref ecb, prefabs.PineCone, transform.ValueRO.Position + math.up() * 3f, ref tree.ValueRW.Random);
            }

            foreach (var (tree, sway, transform, entity) in SystemAPI
                         .Query<RefRW<DeadTree>, RefRO<Sway>, RefRO<LocalTransform>>().WithEntityAccess())
            {
                if (tree.ValueRO.State != DeadTreeState.Felled || sway.ValueRO.Remaining > 1) continue;

                if (!tree.ValueRO.LogsDropped)
                {
                    tree.ValueRW.LogsDropped = true;
                    for (var i = 0; i < 3; i++)
                        Drop(ref ecb, prefabs.Log, transform.ValueRO.Position + math.up() * 2f,
                            ref tree.ValueRW.Random);
                }

                if (!sway.ValueRO.Active) ecb.DestroyEntity(entity);
            }

            ecb.Playback(state.EntityManager);
        }

        private static void Drop(ref EntityCommandBuffer ecb, Entity prefab, float3 position, ref Random random)
        {
            if (prefab == Entity.Null) return;

            var offset = random.NextFloat3Direction() * math.pow(random.NextFloat(), 1f / 3f);
            ecb.SetComponent(ecb.Instantiate(prefab),
                LocalTransform.FromPositionRotation(position + offset, random.NextQuaternionRotation()));
        }

        public static void Shake(ref Sway sway, quaternion current, ref Random random)
        {
            var big = Offset(1f, ref random);
            var medium = Offset(.5f, ref random);

            sway.Swings.Clear();
            sway.Swings.Add(big);
            sway.Swings.Add(math.inverse(big));
            sway.Swings.Add(medium);
            sway.Swings.Add(math.inverse(medium));
            sway.Swings.Add(Offset(.1f, ref random));
            sway.Swings.Add(quaternion.identity);
            sway.Next = 0;
            sway.Count = 6;
            sway.From = current;
            sway.TimeLeft = SwingTime;
        }

        private static quaternion Offset(float scale, ref Random random) =>
            quaternion.Euler(math.radians(random.NextFloat3Direction() * MaxAngle * scale));

        [BurstCompile]
        private partial struct SwingJob : IJobEntity
        {
            public float DeltaTime;

            private void Execute(ref Sway sway, ref LocalTransform transform)
            {
                if (!sway.Active) return;

                sway.TimeLeft -= DeltaTime;
                var target = math.mul(sway.Swings[sway.Next], sway.Rest);
                var progress = math.saturate(1f - sway.TimeLeft / SwingTime);
                transform.Rotation = math.nlerp(sway.From, target, progress);
                if (progress < 1f) return;

                sway.Next++;
                sway.TimeLeft = SwingTime;
                sway.From = transform.Rotation;
                if (!sway.Active) transform.Rotation = sway.Rest;
            }
        }
    }

    /// Moves islands from burning, to fertile soil, to forest.
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(FixedStepSimulationSystemGroup))]
    public partial struct IslandSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<Player>();

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var events = SystemAPI.GetBuffer<GameEvent>(SystemAPI.GetSingletonEntity<Player>());

            foreach (var (islandRef, entity) in SystemAPI.Query<RefRW<Island>>().WithEntityAccess())
            {
                ref var island = ref islandRef.ValueRW;
                if (island.State == IslandState.OnFire && island.TreesExtinguished >= island.TreesTotal)
                {
                    island.State = IslandState.FertileSoil;
                    events.Add(new GameEvent {Type = GameEventType.IslandFertile, Source = entity});
                }

                if (island.State == IslandState.FertileSoil && island.TreesPlanted >= island.TreesNeeded)
                {
                    island.State = IslandState.LushGreens;
                    island.GreensDelay = 1f;
                }

                if (island.GreensDelay <= 0f) continue;
                island.GreensDelay -= SystemAPI.Time.DeltaTime;
                if (island.GreensDelay <= 0f)
                    events.Add(new GameEvent {Type = GameEventType.IslandGreen, Source = entity});
            }
        }
    }
}
