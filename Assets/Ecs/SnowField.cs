using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace AfterTheFire
{
    /// All snow around the player in one grid. The grid wraps around, so it slides along with the player without moving
    /// any data, and neighbouring tiles share their edges. Vertices are addressed by world position / Spacing.
    public struct SnowField : IComponentData
    {
        public const int CellsPerTile = 40;
        public const float TileSize = 10f;
        public const float Spacing = TileSize / CellsPerTile;
        public const float CellArea = Spacing * Spacing;

        /// Vertices along one side of the grid. A power of two, wider than everything that is loaded at once.
        public const int Size = 1024;
        private const int Mask = Size - 1;

        /// Top of the ice. Snow can't be dug away below it.
        public const float Floor = -4f;
        private const float Relief = 2.4f;

        /// Surface of the snow. This is what the ball rolls on and what is drawn.
        public NativeArray<float> Height;

        /// Where the surface settled before the ball pressed it. Rolling digs a groove of a fixed depth below this.
        public NativeArray<float> Base;

        /// 0 for powder, 1 for a hard-packed track. Packed snow is faster.
        public NativeArray<float> Packed;

        public NativeHashSet<int2> Loaded;

        /// Tiles that no longer look like freshly fallen snow and have to be remembered.
        public NativeHashSet<int2> Touched;

        public NativeHashSet<int2> StaleMeshes;
        public NativeHashSet<int2> StaleColliders;

        public static SnowField Create() => new SnowField
        {
            Height = new NativeArray<float>(Size * Size, Allocator.Persistent),
            Base = new NativeArray<float>(Size * Size, Allocator.Persistent),
            Packed = new NativeArray<float>(Size * Size, Allocator.Persistent),
            Loaded = new NativeHashSet<int2>(1024, Allocator.Persistent),
            Touched = new NativeHashSet<int2>(256, Allocator.Persistent),
            StaleMeshes = new NativeHashSet<int2>(64, Allocator.Persistent),
            StaleColliders = new NativeHashSet<int2>(64, Allocator.Persistent)
        };

        public void Dispose()
        {
            Height.Dispose();
            Base.Dispose();
            Packed.Dispose();
            Loaded.Dispose();
            Touched.Dispose();
            StaleMeshes.Dispose();
            StaleColliders.Dispose();
        }

        public static int Index(int2 vertex) => ((vertex.y & Mask) << 10) | (vertex.x & Mask);
        public static int Index(int x, int z) => ((z & Mask) << 10) | (x & Mask);
        public static float2 World(int2 vertex) => (float2) vertex * Spacing;
        public static int2 Tile(float2 world) => (int2) math.floor(world / TileSize);
        public static int2 TileOfVertex(int2 vertex) => (int2) math.floor((float2) vertex / CellsPerTile);

        public bool IsLoaded(float2 world) => Loaded.Contains(Tile(world));

        public float HeightAt(float2 world) => Sample(Height, world);
        public float PackedAt(float2 world) => Sample(Packed, world);

        private static float Sample(NativeArray<float> values, float2 world)
        {
            var position = world / Spacing;
            var corner = (int2) math.floor(position);
            var t = position - corner;
            return math.lerp(
                math.lerp(values[Index(corner.x, corner.y)], values[Index(corner.x + 1, corner.y)], t.x),
                math.lerp(values[Index(corner.x, corner.y + 1)], values[Index(corner.x + 1, corner.y + 1)], t.x), t.y);
        }

        public float3 NormalAt(int2 vertex)
        {
            var slopeX = Height[Index(vertex.x + 1, vertex.y)] - Height[Index(vertex.x - 1, vertex.y)];
            var slopeZ = Height[Index(vertex.x, vertex.y + 1)] - Height[Index(vertex.x, vertex.y - 1)];
            return math.normalize(new float3(-slopeX, 2f * Spacing, -slopeZ));
        }

        /// The direction to shade a vertex with. Tracks, piles and craters look steeper than they are, so that they stand
        /// out from the hills also from far away.
        public float3 ReliefNormalAt(int2 vertex)
        {
            var slopeX = ReliefAt(vertex.x + 1, vertex.y) - ReliefAt(vertex.x - 1, vertex.y);
            var slopeZ = ReliefAt(vertex.x, vertex.y + 1) - ReliefAt(vertex.x, vertex.y - 1);
            return math.normalize(new float3(-slopeX, 2f * Spacing, -slopeZ));
        }

        private float ReliefAt(int x, int y)
        {
            var i = Index(x, y);
            return Base[i] + (Height[i] - Base[i]) * Relief;
        }

        /// The plane that fits the snow under a ball best. Single vertices hardly affect it, which keeps rolling smooth.
        public void Fit(float2 center, float radius, out float height, out float3 normal)
        {
            var min = (int2) math.ceil((center - radius) / Spacing);
            var max = (int2) math.floor((center + radius) / Spacing);

            float weight = 0f, h = 0f;
            float2 offset = 0f, heightOffset = 0f;
            float xx = 0f, zz = 0f, xz = 0f;
            for (var z = min.y; z <= max.y; z++)
            for (var x = min.x; x <= max.x; x++)
            {
                var d = new float2(x, z) * Spacing - center;
                var falloff = 1f - math.lengthsq(d) / (radius * radius);
                if (falloff <= 0f) continue;
                var w = falloff * falloff;
                var value = Height[Index(x, z)];
                weight += w;
                h += w * value;
                offset += w * d;
                heightOffset += w * value * d;
                xx += w * d.x * d.x;
                zz += w * d.y * d.y;
                xz += w * d.x * d.y;
            }

            var meanOffset = offset / weight;
            var mean = h / weight;
            xx -= weight * meanOffset.x * meanOffset.x;
            zz -= weight * meanOffset.y * meanOffset.y;
            xz -= weight * meanOffset.x * meanOffset.y;
            heightOffset -= weight * mean * meanOffset;

            var determinant = xx * zz - xz * xz;
            var slope = new float2(heightOffset.x * zz - heightOffset.y * xz, heightOffset.y * xx - heightOffset.x * xz) /
                        determinant;
            height = mean - math.dot(slope, meanOffset);
            normal = math.normalize(new float3(-slope.x, 1f, -slope.y));
        }

        /// Call after changing vertices, so the tiles they belong to are drawn, collided with and remembered.
        public void MarkChanged(int2 min, int2 max)
        {
            var first = TileOfVertex(min);
            var last = TileOfVertex(max);
            for (var z = first.y; z <= last.y; z++)
            for (var x = first.x; x <= last.x; x++)
                Touched.Add(new int2(x, z));

            // Neighbours show the shared edge, and their normals reach one vertex further.
            first = TileOfVertex(min - 1);
            last = TileOfVertex(max + 1);
            for (var z = first.y; z <= last.y; z++)
            for (var x = first.x; x <= last.x; x++)
            {
                StaleMeshes.Add(new int2(x, z));
                StaleColliders.Add(new int2(x, z));
            }
        }
    }

    /// Things that shape the snow. Each one moves snow around: what is taken from one place turns up somewhere else.
    /// Volumes are in cubic metres of loose snow.
    public static class SnowBrush
    {
        /// How deep the ball sinks into fresh snow, as part of its radius.
        public const float SinkFactor = .3f;

        /// Steepest slope the snow can hold, as height per metre.
        private const float Repose = 1.75f;

        public static float GrooveHalfWidth(float radius)
        {
            var sink = radius * SinkFactor;
            return math.sqrt(2f * radius * sink - sink * sink);
        }

        /// How far the snow gives way in one step below the ball. Limits how fast the ball sinks in.
        private const float Give = .06f;

        /// Presses the shape of the ball into the snow, from its centre and `lead` metres ahead. The groove ends up equally
        /// deep each time, so an old track is smooth to roll in. Returns the loosened volume.
        public static float Roll(ref SnowField field, float3 ball, float2 slope, float2 direction, float lead,
            float radius, float wear)
        {
            var center = ball.xz;
            var sink = radius * SinkFactor;
            var width = GrooveHalfWidth(radius);
            var end = center + direction * lead;
            var min = (int2) math.ceil((math.min(center, end) - width) / SnowField.Spacing);
            var max = (int2) math.floor((math.max(center, end) + width) / SnowField.Spacing);
            var removed = 0f;

            for (var z = min.y; z <= max.y; z++)
            for (var x = min.x; x <= max.x; x++)
            {
                var offset = new float2(x, z) * SnowField.Spacing - center;
                var ahead = direction * math.clamp(math.dot(offset, direction), 0f, lead);
                offset -= ahead;
                var distance = math.lengthsq(offset);
                if (distance >= width * width) continue;

                var i = SnowField.Index(x, z);
                var lift = math.sqrt(radius * radius - distance);
                var depth = sink - (radius - lift);
                var part = depth / sink;
                field.Base[i] -= wear * part;
                field.Packed[i] = math.max(field.Packed[i], math.saturate(part * 1.6f));

                var underBall = ball.y - lift + math.dot(ahead, slope) - Give;
                var target = math.max(SnowField.Floor, math.max(field.Base[i] - depth, underBall));
                if (field.Height[i] <= target) continue;
                removed += field.Height[i] - target;
                field.Height[i] = target;
            }

            if (removed > 0f) field.MarkChanged(min, max);
            return removed * SnowField.CellArea;
        }

        /// Pushes snow up along both sides of the ball.
        public static void Berm(ref SnowField field, float2 center, float2 direction, float radius, float volume)
        {
            var inner = GrooveHalfWidth(radius);
            var outer = inner + math.max(.6f, radius * .9f);
            var min = (int2) math.ceil((center - outer) / SnowField.Spacing);
            var max = (int2) math.floor((center + outer) / SnowField.Spacing);

            // Behind the ball only, so it never climbs its own bank.
            float Weight(int x, int z)
            {
                var offset = new float2(x, z) * SnowField.Spacing - center;
                var along = math.dot(offset, direction);
                var across = math.abs(offset.x * direction.y - offset.y * direction.x);
                if (along > 0f || along < -outer || across <= inner || across >= outer) return 0f;
                return math.sin((across - inner) / (outer - inner) * math.PI);
            }

            var total = 0f;
            for (var z = min.y; z <= max.y; z++)
            for (var x = min.x; x <= max.x; x++)
                total += Weight(x, z);
            if (total <= 0f) return;

            var perWeight = volume / (total * SnowField.CellArea);
            for (var z = min.y; z <= max.y; z++)
            for (var x = min.x; x <= max.x; x++)
                Raise(ref field, SnowField.Index(x, z), Weight(x, z) * perWeight);
            field.MarkChanged(min, max);
        }

        /// Lays a ramp that rises ahead of the ball. Uses at most `budget` and returns what was used. `share` tells how much
        /// of the ramp that was enough for.
        public static float Ramp(ref SnowField field, float2 center, float height, float2 direction, float radius,
            float slope, float budget, out float share)
        {
            const float sideSlope = 1.7f;
            var halfWidth = math.max(.45f, radius * .7f);
            var ahead = radius * 1.4f + .6f;
            var behind = radius * .5f;
            var reach = math.max(ahead, halfWidth) + 2f;
            var min = (int2) math.ceil((center - reach) / SnowField.Spacing);
            var max = (int2) math.floor((center + reach) / SnowField.Spacing);

            float Missing(in SnowField snow, int x, int z)
            {
                var offset = new float2(x, z) * SnowField.Spacing - center;
                var along = math.dot(offset, direction);
                if (along < -behind) return 0f;
                var across = math.abs(offset.x * direction.y - offset.y * direction.x);
                var target = height + slope * math.clamp(along, 0f, ahead) -
                             sideSlope * (math.max(0f, across - halfWidth) + math.max(0f, along - ahead));
                return math.max(0f, target - snow.Height[SnowField.Index(x, z)]);
            }

            var needed = 0f;
            for (var z = min.y; z <= max.y; z++)
            for (var x = min.x; x <= max.x; x++)
                needed += Missing(field, x, z);
            needed *= SnowField.CellArea;
            share = 1f;
            if (needed <= 1e-5f) return 0f;

            share = math.min(1f, budget / needed);
            for (var z = min.y; z <= max.y; z++)
            for (var x = min.x; x <= max.x; x++)
                Raise(ref field, SnowField.Index(x, z), Missing(field, x, z) * share);
            field.MarkChanged(min, max);
            return needed * share;
        }

        /// Adds snow under a resting ball, so it rises on top of its own tower.
        public static void Pile(ref SnowField field, float2 center, float radius, float volume)
        {
            var top = math.max(.75f, radius * .85f);
            var bottom = top * 2f;
            var min = (int2) math.ceil((center - bottom) / SnowField.Spacing);
            var max = (int2) math.floor((center + bottom) / SnowField.Spacing);

            float Weight(int x, int z) => math.saturate((bottom - math.distance(new float2(x, z) * SnowField.Spacing,
                center)) / (bottom - top));

            var total = 0f;
            for (var z = min.y; z <= max.y; z++)
            for (var x = min.x; x <= max.x; x++)
                total += Weight(x, z);

            var perWeight = volume / (total * SnowField.CellArea);
            for (var z = min.y; z <= max.y; z++)
            for (var x = min.x; x <= max.x; x++)
                Raise(ref field, SnowField.Index(x, z), Weight(x, z) * perWeight);
            field.MarkChanged(min, max);
            Settle(ref field, min - 4, max + 4);
        }

        /// Blows a hole in the snow with a rim around it. Returns the volume that didn't end up in the rim.
        public static float Crater(ref SnowField field, float2 center, float radius, float depth)
        {
            var outer = radius * 1.7f;
            var min = (int2) math.ceil((center - outer) / SnowField.Spacing);
            var max = (int2) math.floor((center + outer) / SnowField.Spacing);
            var removed = 0f;
            var rim = 0f;

            float RimWeight(float distance) =>
                distance <= radius || distance >= outer ? 0f : math.sin((distance - radius) / (outer - radius) * math.PI);

            for (var z = min.y; z <= max.y; z++)
            for (var x = min.x; x <= max.x; x++)
            {
                var distance = math.distance(new float2(x, z) * SnowField.Spacing, center);
                rim += RimWeight(distance);
                if (distance >= radius) continue;

                var i = SnowField.Index(x, z);
                var shape = 1f - distance * distance / (radius * radius);
                var target = math.max(SnowField.Floor, field.Height[i] - depth * shape * shape);
                if (field.Height[i] <= target) continue;
                removed += field.Height[i] - target;
                field.Height[i] = target;
                field.Base[i] = target;
                field.Packed[i] = math.max(field.Packed[i], shape);
            }

            const float rimShare = .55f;
            if (rim > 0f)
                for (var z = min.y; z <= max.y; z++)
                for (var x = min.x; x <= max.x; x++)
                    Raise(ref field, SnowField.Index(x, z), removed * rimShare / rim *
                                                            RimWeight(math.distance(
                                                                new float2(x, z) * SnowField.Spacing, center)));
            field.MarkChanged(min, max);
            Settle(ref field, min - 4, max + 4);
            return removed * (1f - rimShare) * SnowField.CellArea;
        }

        /// A heap with a natural slope.
        public static void Mound(ref SnowField field, float2 center, float volume)
        {
            const float slope = .8f;
            var radius = math.pow(3f * volume / (math.PI * slope), 1f / 3f);
            if (radius < SnowField.Spacing) return;
            var min = (int2) math.ceil((center - radius) / SnowField.Spacing);
            var max = (int2) math.floor((center + radius) / SnowField.Spacing);
            for (var z = min.y; z <= max.y; z++)
            for (var x = min.x; x <= max.x; x++)
                Raise(ref field, SnowField.Index(x, z), slope * math.max(0f,
                    radius - math.distance(new float2(x, z) * SnowField.Spacing, center)));
            field.MarkChanged(min, max);
            Settle(ref field, min - 4, max + 4);
        }

        private static void Raise(ref SnowField field, int i, float amount)
        {
            if (amount <= 0f) return;
            field.Height[i] += amount;
            field.Base[i] = field.Height[i];
            field.Packed[i] *= math.saturate(1f - amount * 4f);
        }

        /// Lets snow that is too steep slide down.
        public static void Settle(ref SnowField field, int2 min, int2 max)
        {
            var moved = false;
            for (var pass = 0; pass < 3; pass++)
            for (var z = min.y; z < max.y; z++)
            for (var x = min.x; x < max.x; x++)
            {
                moved |= Slide(ref field, SnowField.Index(x, z), SnowField.Index(x + 1, z), 1f);
                moved |= Slide(ref field, SnowField.Index(x, z), SnowField.Index(x, z + 1), 1f);
                moved |= Slide(ref field, SnowField.Index(x, z), SnowField.Index(x + 1, z + 1), 1.4142f);
                moved |= Slide(ref field, SnowField.Index(x + 1, z), SnowField.Index(x, z + 1), 1.4142f);
            }

            if (moved) field.MarkChanged(min, max);
        }

        private static bool Slide(ref SnowField field, int a, int b, float distance)
        {
            var limit = Repose * SnowField.Spacing * distance;
            var difference = field.Height[a] - field.Height[b];
            var excess = math.abs(difference) - limit;
            if (excess <= .001f) return false;

            var amount = math.sign(difference) * excess * .3f;
            field.Height[a] -= amount;
            field.Height[b] += amount;
            field.Base[a] = math.max(field.Base[a] - amount, field.Height[a]);
            field.Base[b] = math.max(field.Base[b] + amount, field.Height[b]);
            return true;
        }
    }
}
