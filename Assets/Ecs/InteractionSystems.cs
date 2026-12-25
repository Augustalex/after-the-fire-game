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
        public const float HarvestSeconds = 60f * 10f;

        /// A tree only drops its cone when a big ball hits it at speed.
        public const float GrowthToShakeTree = .5f;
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
                            tree.ValueRW.DropWay = math.normalizesafe((transform.ValueRO.Position -
                                SystemAPI.GetComponent<LocalTransform>(other).Position) * new float3(1f, 0f, 1f));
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

            events.Add(new GameEvent
            {
                Type = GameEventType.ItemCollected, Strength = (float) item.ValueRO.Kind,
                Position = SystemAPI.GetComponent<LocalTransform>(entity).Position
            });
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
            state.RequireForUpdate<PhysicsWorldSingleton>();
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
                    Fell(ref tree, SystemAPI.GetSingleton<PhysicsWorldSingleton>(),
                        SystemAPI.GetComponent<LocalTransform>(change.Zone).Position, position, hit.Strength);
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
                if (tree.State != DeadTreeState.Felled)
                    SwaySystem.Shake(ref SystemAPI.GetComponentRW<Sway>(change.Zone).ValueRW, treeTransform.Rotation,
                        ref tree.Random);
                BallActions.Bounce(ref ball.ValueRW, ref velocity.ValueRW, treeTransform.Position, position, settings);
            }
        }

        /// Pushed by the ball, but it rather comes down where there is level ground than over the edge of the island.
        private static void Fell(ref DeadTree tree, in PhysicsWorldSingleton physics, float3 foot, float3 from, float strength)
        {
            const float upright = math.PI * .5f;
            var push = math.normalizesafe((foot - from) * new float3(1f, 0f, 1f), math.forward());
            var best = float.MaxValue;
            for (var i = 0; i < 9; i++)
            {
                var turn = (i + 1) / 2 * (i % 2 == 0 ? 1f : -1f) * math.radians(20f);
                var way = math.rotate(quaternion.RotateY(turn), push);
                var bend = math.abs(turn) * .8f;
                var end = upright;
                for (var distance = 1.5f; distance <= SwaySystem.TrunkLength; distance += 1.5f)
                {
                    var spot = foot + way * distance;
                    var hasGround = physics.CastRay(new RaycastInput
                    {
                        Start = spot + math.up() * 5f, End = spot - math.up() * 5f,
                        Filter = Layers.Query(Layers.Ground)
                    }, out var ground);
                    var rise = hasGround ? ground.Position.y - foot.y : -5f;
                    end = math.min(end, upright - math.atan2(rise + .15f, distance));
                    bend += math.abs(rise) * .35f;
                }

                if (bend >= best) continue;
                best = bend;
                tree.FallWay = way;
                tree.FallTo = math.clamp(end, math.radians(35f), math.radians(110f));
            }

            tree.FallAngle = .02f;
            tree.FallSpeed = .45f + math.min(strength, 20f) * .02f;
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

    /// Logs and cones sink in a little where they land and stay there, also on a hillside. They fall again when somebody
    /// digs the snow away under them.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(PhysicsSystemGroup))]
    [UpdateBefore(typeof(BallCollisionSystem))]
    public partial struct ItemRestSystem : ISystem
    {
        private const float Reach = .5f;
        private const float SettleTime = .7f;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<PhysicsWorldSingleton>();
            state.RequireForUpdate<Item>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var physics = SystemAPI.GetSingleton<PhysicsWorldSingleton>();
            var delta = SystemAPI.Time.DeltaTime;
            foreach (var (item, velocity, gravity, transform) in SystemAPI
                         .Query<RefRW<Item>, RefRW<PhysicsVelocity>, RefRW<PhysicsGravityFactor>, RefRO<LocalTransform>>())
            {
                var position = transform.ValueRO.Position;
                var hasGround = physics.CastRay(new RaycastInput
                {
                    Start = position + math.up() * .3f, End = position - math.up() * 200f,
                    Filter = Layers.Query(Layers.Ground)
                }, out var ground);
                var isLying = hasGround && position.y - ground.Position.y < Reach;
                item.ValueRW.LyingFor = isLying ? item.ValueRO.LyingFor + delta : 0f;

                // The snow far away from the player isn't loaded. Things wait there instead of falling out of the world.
                var stays = !hasGround || item.ValueRO.LyingFor > SettleTime;
                gravity.ValueRW.Value = stays ? 0f : 1f;
                if (stays) velocity.ValueRW = default;
                else if (isLying)
                {
                    var drag = math.exp(-(4f + 25f * item.ValueRO.LyingFor) * delta);
                    velocity.ValueRW.Linear *= drag;
                    velocity.ValueRW.Angular *= drag;
                }
            }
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

        /// The part of a dead tree that is good for logs.
        public const float TrunkLength = 5f;
        public const int LogsPerTree = 3;
        private const float LogSpacing = 1.55f;
        private const float LiesFor = .5f;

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
                var way = tree.ValueRO.DropWay;
                Drop(ref ecb, prefabs.PineCone, transform.ValueRO.Position + way * 1.7f + math.up() * 3.4f,
                    tree.ValueRW.Random.NextQuaternionRotation(), way * 1.6f + math.up(), ref tree.ValueRW.Random);
            }

            var events = SystemAPI.GetSingletonBuffer<GameEvent>();
            foreach (var (treeRef, sway, transform, entity) in SystemAPI
                         .Query<RefRW<DeadTree>, RefRW<Sway>, RefRW<LocalTransform>>().WithEntityAccess())
            {
                ref var tree = ref treeRef.ValueRW;
                if (!tree.IsFalling) continue;

                sway.ValueRW.Next = sway.ValueRO.Count;
                if (Topple(ref tree, SystemAPI.Time.DeltaTime, out var impact))
                    events.Add(new GameEvent
                    {
                        Type = GameEventType.DeadTreeLanded, Source = entity, Strength = impact,
                        Position = transform.ValueRO.Position + Along(tree) * TrunkLength * .5f
                    });
                var turn = quaternion.AxisAngle(math.cross(math.up(), tree.FallWay), tree.FallAngle);
                transform.ValueRW.Rotation = math.mul(turn, sway.ValueRO.Rest);
                if (tree.LyingFor < LiesFor) continue;

                // The trunk breaks into logs where it lies.
                tree.LogsDropped = true;
                var trunk = Along(tree);
                var physics = SystemAPI.GetSingleton<PhysicsWorldSingleton>();
                for (var i = 0; i < LogsPerTree; i++)
                {
                    var lean = quaternion.AxisAngle(math.up(), tree.Random.NextFloat(-.12f, .12f));
                    var middle = transform.ValueRO.Position + trunk * (1f + i * LogSpacing) + math.up() * .32f;

                    // What sticks out over an edge ends up on top of the others.
                    for (var pull = 1; pull <= 2 * i && !(HasGround(physics, middle) && HasGround(physics, middle + trunk)); pull++)
                        middle += math.up() * .22f - trunk * (LogSpacing * .5f);
                    Drop(ref ecb, prefabs.Log, middle + math.up() * Buried(physics, middle, trunk),
                        math.mul(lean, FromTo(prefabs.LogAxis, trunk)), math.up() * 1.7f, ref tree.Random);
                }

                ecb.DestroyEntity(entity);
            }

            ecb.Playback(state.EntityManager);
        }

        private static bool HasGround(in PhysicsWorldSingleton physics, float3 spot) => physics.CastRay(new RaycastInput
        {
            Start = spot + math.up() * 3f, End = spot - math.up() * 2.5f, Filter = Layers.Query(Layers.Ground)
        });

        /// How far a log has to be lifted to be clear of the ground. One that starts inside it would be shot out.
        private static float Buried(in PhysicsWorldSingleton physics, float3 middle, float3 trunk)
        {
            const float halfLength = .67f;
            const float clear = .28f;
            var lift = 0f;
            for (var end = -1; end <= 1; end++)
            {
                var spot = middle + trunk * (end * halfLength);
                if (physics.CastRay(new RaycastInput
                    {
                        Start = spot + math.up() * 3f, End = spot - math.up(), Filter = Layers.Query(Layers.Ground)
                    }, out var ground)) lift = math.max(lift, ground.Position.y + clear - spot.y);
            }

            return lift;
        }

        public static float3 Along(in DeadTree tree) =>
            tree.FallWay * math.sin(tree.FallAngle) + math.up() * math.cos(tree.FallAngle);

        private static quaternion FromTo(float3 from, float3 to)
        {
            var axis = math.cross(from, to);
            var length = math.length(axis);
            return length < .001f
                ? quaternion.identity
                : quaternion.AxisAngle(axis / length, math.atan2(length, math.dot(from, to)));
        }

        /// Slow at first and then faster and faster, like anything tall that tips over. True when it hits the ground hard.
        private static bool Topple(ref DeadTree tree, float delta, out float impact)
        {
            const float pull = 4.4f;
            const float bounce = .2f;
            impact = 0f;
            if (tree.LyingFor > 0f)
            {
                tree.LyingFor += delta;
                return false;
            }

            tree.FallSpeed += pull * math.sin(tree.FallAngle + .04f) * delta;
            tree.FallAngle += tree.FallSpeed * delta;
            if (tree.FallAngle < tree.FallTo) return false;

            tree.FallAngle = tree.FallTo;
            impact = tree.FallSpeed;
            tree.FallSpeed *= -bounce;
            if (impact < .6f) tree.LyingFor = .001f;
            return impact > 1f;
        }

        private static void Drop(ref EntityCommandBuffer ecb, Entity prefab, float3 position, quaternion rotation, float3 velocity,
            ref Random random)
        {
            if (prefab == Entity.Null) return;

            var item = ecb.Instantiate(prefab);
            ecb.SetComponent(item, LocalTransform.FromPositionRotation(position, rotation));
            ecb.SetComponent(item, new PhysicsVelocity {Linear = velocity, Angular = random.NextFloat3Direction() * .8f});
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
                    island.GreensDelay = 1.7f;
                }

                if (island.GreensDelay <= 0f) continue;
                island.GreensDelay -= SystemAPI.Time.DeltaTime;
                if (island.GreensDelay <= 0f)
                    events.Add(new GameEvent {Type = GameEventType.IslandGreen, Source = entity});
            }
        }
    }
}
