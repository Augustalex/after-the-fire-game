using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace AfterTheFire
{
    /// Presses the ball into the snow and rebuilds the colliders of the tiles it touches, just before physics runs.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(BallMoveSystem))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    public partial struct SnowDeformSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SnowSettings>();
            state.RequireForUpdate<Player>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var settings = SystemAPI.GetSingleton<SnowSettings>();
            var deltaTime = SystemAPI.Time.DeltaTime;
            var imprint = default(BallImprint);
            var ballPosition = float3.zero;
            var active = false;

            foreach (var (ball, player, input, ground, velocity, transform) in SystemAPI
                         .Query<RefRO<Ball>, RefRO<Player>, RefRO<PlayerInput>, RefRO<Ground>, RefRO<PhysicsVelocity>,
                             RefRO<LocalTransform>>())
            {
                var speed = math.length(velocity.ValueRO.Linear);
                ballPosition = transform.ValueRO.Position;
                active = player.ValueRO.Mode == PlayerMode.Ball && speed > 0f;
                if (!active) break;

                var diameter = transform.ValueRO.Scale;
                var moveFactor = math.saturate(ball.ValueRO.MoveTime / 6f);
                imprint = new BallImprint
                {
                    Position = ballPosition + velocity.ValueRO.Linear * (deltaTime * settings.LookAheadSteps),
                    Diameter = diameter,
                    DigSpeed = .5f * diameter * speed *
                               (.3f + moveFactor * (ball.ValueRO.MaxSizeReached ? .2f : .3f)),
                    BoostFactor = math.saturate(ball.ValueRO.BoostTime / 3f),
                    Boosting = input.ValueRO.Sprint,
                    Release = input.ValueRO.Release,
                    Depositing = input.ValueRO.Release > 0f && ball.ValueRO.Growth > .01f &&
                                 ground.ValueRO.IsOn(GroundType.Snow, SystemAPI.Time.ElapsedTime,
                                     SystemAPI.GetSingleton<BallSettings>())
                };
            }

            if (!active) return;
            if (TouchesSolidObject(ref state, ballPosition, imprint.Diameter * .6f)) return;

            state.Dependency = new DeformJob
            {
                Ball = imprint,
                BallPosition = ballPosition,
                Settings = settings,
                DeltaTime = deltaTime
            }.ScheduleParallel(state.Dependency);
        }

        /// The snow keeps still while the ball is pushed up against a tree or a sign.
        private bool TouchesSolidObject(ref SystemState state, float3 position, float radius)
        {
            var hits = new NativeList<DistanceHit>(Allocator.Temp);
            var physics = SystemAPI.GetSingleton<PhysicsWorldSingleton>();
            physics.OverlapSphere(position, radius, ref hits, Layers.Query(Layers.Default | Layers.Tree));
            foreach (var hit in hits)
            {
                if (!SystemAPI.HasComponent<Surface>(hit.Entity)) continue;
                var kind = SystemAPI.GetComponent<Surface>(hit.Entity).Kind;
                if (kind is SurfaceKind.Tree or SurfaceKind.WaySign) return true;
            }

            return false;
        }

        [BurstCompile]
        [WithPresent(typeof(SnowMeshDirty))]
        private partial struct DeformJob : IJobEntity
        {
            public BallImprint Ball;
            public float3 BallPosition;
            public SnowSettings Settings;
            public float DeltaTime;

            private void Execute(in LocalTransform transform, DynamicBuffer<SnowHeight> heights,
                DynamicBuffer<SnowOriginalHeight> originals, DynamicBuffer<SnowSnapshot> snapshots,
                ref SnowSnapshotState snapshotState, ref PhysicsCollider collider, ref SnowColliderOwner owner,
                EnabledRefRW<SnowMeshDirty> dirty)
            {
                // The transform sits on the tile's corner. The original measured from the mesh pivot.
                var pivot = transform.Position + new float3(SnowMath.PivotOffset, 0f, SnowMath.PivotOffset);
                var near = math.distance(BallPosition, pivot) < SnowMath.TileSize + .5f;
                if (!near)
                {
                    // Show the last few snapshots once the ball has left.
                    snapshotState.Draining = snapshotState.Count > 0;
                    if (snapshotState.Draining) dirty.ValueRW = true;
                    return;
                }

                var height = heights.Reinterpret<float>().AsNativeArray();
                var original = originals.Reinterpret<float>().AsNativeArray();
                var changed = false;

                for (var i = 0; i < SnowMath.VertexCount; i++)
                {
                    var world = transform.Position.xz + new float2(i % SnowMath.Side, i / SnowMath.Side) *
                        SnowMath.VertexSpacing;
                    var distance = math.distance(Ball.Position.xz, world);
                    if (distance >= SnowMath.InfluenceRadius) continue;

                    var before = height[i];
                    if (Ball.Depositing)
                    {
                        height[i] = SnowMath.Deposit(before, distance, Ball, DeltaTime);
                        original[i] = math.max(original[i], height[i]);
                    }
                    else if (Ball.Position.y - (transform.Position.y + before) < Ball.Diameter * .9f)
                    {
                        height[i] = SnowMath.Dig(before, original[i], distance, Ball, Settings.SnowDepth, DeltaTime);
                    }

                    changed |= height[i] != before;
                }

                snapshotState.Draining = false;
                PushSnapshot(snapshots, ref snapshotState, height);
                dirty.ValueRW = true;
                if (!changed) return;

                owner.Value.Dispose();
                owner.Value = SnowTiles.CreateCollider(height);
                collider.Value = owner.Value;
            }

            private void PushSnapshot(DynamicBuffer<SnowSnapshot> snapshots, ref SnowSnapshotState snapshotState,
                NativeArray<float> height)
            {
                var capacity = Settings.RenderLag + 1;
                if (snapshots.Length != capacity * SnowMath.VertexCount)
                    snapshots.ResizeUninitialized(capacity * SnowMath.VertexCount);

                var slot = (snapshotState.First + snapshotState.Count) % capacity;
                if (snapshotState.Count == capacity) snapshotState.First = (snapshotState.First + 1) % capacity;
                else snapshotState.Count++;

                NativeArray<float>.Copy(height, 0, snapshots.Reinterpret<float>().AsNativeArray(),
                    slot * SnowMath.VertexCount, SnowMath.VertexCount);
            }
        }
    }

    public static class SnowTiles
    {
        public static BlobAssetReference<Collider> CreateCollider(NativeArray<float> heights)
        {
            var material = Material.Default;
            material.Friction = 0f;
            material.FrictionCombinePolicy = Material.CombinePolicy.ArithmeticMean;
            material.CollisionResponse = CollisionResponsePolicy.CollideRaiseCollisionEvents;

            return TerrainCollider.Create(heights, new int2(SnowMath.Side),
                new float3(SnowMath.VertexSpacing, 1f, SnowMath.VertexSpacing),
                TerrainCollider.CollisionMethod.Triangles, Layers.Filter(Layers.Terrain), material, true);
        }
    }
}
