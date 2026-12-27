using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace AfterTheFire
{
    /// The plane that fits a handful of heights best. Those near the middle count the most, and those at the rim hardly at all,
    /// so the plane turns smoothly as it moves along.
    public struct PlaneFit
    {
        private float _h, _xx, _zz, _xz;
        private float2 _offset, _heightOffset;

        public float Weight { get; private set; }

        /// How much a height this far from the middle counts.
        public static float Share(float2 offset, float reach)
        {
            var falloff = math.max(0f, 1f - math.lengthsq(offset) / (reach * reach));
            return falloff * falloff;
        }

        public void Add(float2 offset, float height, float weight)
        {
            Weight += weight;
            _h += weight * height;
            _offset += weight * offset;
            _heightOffset += weight * height * offset;
            _xx += weight * offset.x * offset.x;
            _zz += weight * offset.y * offset.y;
            _xz += weight * offset.x * offset.y;
        }

        public void Solve(out float height, out float3 normal)
        {
            var meanOffset = _offset / Weight;
            var mean = _h / Weight;
            var xx = _xx - Weight * meanOffset.x * meanOffset.x;
            var zz = _zz - Weight * meanOffset.y * meanOffset.y;
            var xz = _xz - Weight * meanOffset.x * meanOffset.y;
            var heightOffset = _heightOffset - Weight * mean * meanOffset;

            var determinant = xx * zz - xz * xz;
            var slope = new float2(heightOffset.x * zz - heightOffset.y * xz, heightOffset.y * xx - heightOffset.x * xz) /
                        determinant;
            height = mean - math.dot(slope, meanOffset);
            normal = math.normalize(new float3(-slope.x, 1f, -slope.y));
        }
    }

    /// Islands are made of flat triangles. A ball that touches them one at a time bumps against every edge, so it rests on the
    /// average of the ground around it instead, like it does in the snow.
    public static class RockGround
    {
        /// Rays from the middle to the rim. The rim itself has no weight.
        private const int Rings = 3;

        /// What rises more than this per metre is a wall, and what falls more is a cliff. Neither is a part of the ground.
        private const float Steepest = 1f;
        private const float Unevenness = .16f;
        private const float Fading = .35f;

        /// Where the ball is, the rock has to be flat enough to roll on.
        private const float Rollable = .72f;

        /// Rock and ice that only just show through the snow don't count.
        private const float Covered = .02f;

        /// False where there is only snow, or nothing that a ball could rest on.
        public static bool Fit(in PhysicsWorldSingleton physics, in SnowField field, float3 position, float radius,
            out float height, out float3 normal, out Entity rock)
        {
            (height, normal, rock) = (0f, math.up(), Entity.Null);
            var foot = position.y - radius;
            var reach = math.clamp(radius, .7f, 1.1f);
            var sink = SnowBrush.Sink(radius);
            if (!Sample(physics, field, position.xz, foot, radius, sink, out var middle, out var flatness, out rock)) return false;
            if (rock != Entity.Null && flatness < Rollable) return false;

            var plane = new PlaneFit();
            var hasRock = rock != Entity.Null;
            var all = 0f;
            for (var z = -Rings; z <= Rings; z++)
            for (var x = -Rings; x <= Rings; x++)
            {
                var offset = new float2(x, z) * (reach / (Rings + .5f));
                var share = PlaneFit.Share(offset, reach);
                if (share <= 0f) continue;
                all += share;
                var most = math.length(offset) * Steepest + Unevenness;
                if (!Sample(physics, field, position.xz + offset, middle, most, sink, out var ground, out _, out var other)) continue;

                // Fades out towards the limit, so that nothing changes all at once.
                share *= math.saturate((most - math.abs(ground - middle)) / (most * Fading));
                if (share <= 0f) continue;
                hasRock |= other != Entity.Null;
                plane.Add(offset, ground, share);
            }

            if (!hasRock || plane.Weight < all * .4f) return false;
            plane.Solve(out height, out normal);
            return true;
        }

        /// The height of the snow or the rock, whichever is on top. Looks no higher than `above`.
        private static bool Sample(in PhysicsWorldSingleton physics, in SnowField field, float2 spot, float from, float above,
            float sink, out float height, out float flatness, out Entity rock)
        {
            const float below = 1.5f;
            (height, flatness, rock) = (float.MinValue, 1f, Entity.Null);
            if (field.IsLoaded(spot)) height = field.RestAt(spot, sink);
            if (!physics.CastRay(new RaycastInput
                {
                    Start = new float3(spot.x, from + above + .01f, spot.y), End = new float3(spot.x, from - below, spot.y),
                    Filter = Layers.Query(Layers.Island | Layers.Ice | Layers.Default | Layers.Building)
                }, out var hit)) return height > from - below;
            if (hit.Position.y < height + Covered) return true;
            (height, flatness, rock) = (hit.Position.y, hit.SurfaceNormal.y, hit.Entity);
            return true;
        }
    }

    /// While the ball rests on the average of the ground, it doesn't collide with the edges below it. Everything that sticks up
    /// from the ground is still in its way.
    [UpdateInGroup(typeof(PhysicsSimulationGroup))]
    [UpdateAfter(typeof(PhysicsCreateContactsGroup))]
    [UpdateBefore(typeof(PhysicsCreateJacobiansGroup))]
    public partial struct SmoothRollingSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SimulationSingleton>();
            state.RequireForUpdate<PhysicsWorldSingleton>();
            state.RequireForUpdate<Player>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var player = SystemAPI.GetSingletonEntity<Player>();
            var ground = SystemAPI.GetComponent<Ground>(player);
            if (!ground.Touching || !ground.IsSmooth || SystemAPI.GetComponent<Player>(player).Mode != PlayerMode.Ball) return;
            var transform = SystemAPI.GetComponent<LocalTransform>(player);
            var radius = GroundCheckSystem.BallRadius * transform.Scale;
            state.Dependency = new LeaveOutJob
            {
                Player = player, Normal = ground.Normal,
                Foot = transform.Position - ground.Normal * (radius + ground.Gap), Unevenness = math.min(radius * .35f, .25f)
            }.Schedule(SystemAPI.GetSingleton<SimulationSingleton>(), ref SystemAPI.GetSingletonRW<PhysicsWorldSingleton>().ValueRW.PhysicsWorld,
                state.Dependency);
        }

        [BurstCompile]
        private struct LeaveOutJob : IContactsJob
        {
            public Entity Player;
            public float3 Normal, Foot;
            public float Unevenness;

            public void Execute(ref ModifiableContactHeader header, ref ModifiableContactPoint contact)
            {
                if (header.EntityA != Player && header.EntityB != Player) return;
                if (math.dot(contact.Position - Foot, Normal) < Unevenness) header.JacobianFlags |= JacobianFlags.Disabled;
            }
        }
    }
}
