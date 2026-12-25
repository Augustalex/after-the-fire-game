using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace AfterTheFire
{
    /// All snow around the player in one grid. The grid wraps around, so it slides along with the player without moving
    /// any data, and neighbouring tiles share their edges. Vertices are addressed by world position / Spacing.
    public struct SnowField : IComponentData
    {
        public const int CellsPerTile = 80;
        public const float TileSize = 10f;
        public const float Spacing = TileSize / CellsPerTile;
        public const float CellArea = Spacing * Spacing;

        /// Vertices along one side of the grid. A power of two, wider than everything that is loaded at once.
        private const int SizeBits = 11;
        public const int Size = 1 << SizeBits;
        private const int Mask = Size - 1;

        /// Vertices along one side of a block. Snow that is too steep slides block by block.
        public const int BlockSize = 16;

        /// Top of the ice. Snow can't be dug away below it.
        public const float Floor = -4f;
        private const float Relief = 2.4f;
        private const float ReliefDepth = .5f;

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

        /// Blocks where snow may still be sliding.
        public NativeHashSet<int2> Restless;

        public static SnowField Create() => new SnowField
        {
            Height = new NativeArray<float>(Size * Size, Allocator.Persistent),
            Base = new NativeArray<float>(Size * Size, Allocator.Persistent),
            Packed = new NativeArray<float>(Size * Size, Allocator.Persistent),
            Loaded = new NativeHashSet<int2>(1024, Allocator.Persistent),
            Touched = new NativeHashSet<int2>(256, Allocator.Persistent),
            StaleMeshes = new NativeHashSet<int2>(64, Allocator.Persistent),
            StaleColliders = new NativeHashSet<int2>(64, Allocator.Persistent),
            Restless = new NativeHashSet<int2>(256, Allocator.Persistent)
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
            Restless.Dispose();
        }

        public static int Index(int2 vertex) => ((vertex.y & Mask) << SizeBits) | (vertex.x & Mask);
        public static int Index(int x, int z) => ((z & Mask) << SizeBits) | (x & Mask);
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
            var depth = Height[i] - Base[i];
            return Height[i] + math.clamp(depth, -ReliefDepth, ReliefDepth) * (Relief - 1f);
        }

        /// The plane that fits what carries a ball best. Fresh snow gives way by `sink`, and hard snow holds. Single vertices hardly affect it, which keeps rolling smooth.
        public void Fit(float2 center, float radius, float sink, out float height, out float3 normal)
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
                var i = Index(x, z);
                var value = math.min(Height[i], math.max(Floor, IsHard(i) ? Base[i] : Base[i] - sink));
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

        /// Snow that a ball has laid is hard all the way up. A track is only packed at the bottom.
        public bool IsHard(int i) => Packed[i] > .5f && Base[i] - Height[i] < .01f;

        /// Lets the snow between two vertices slide if it has become too steep.
        public void Disturb(int2 min, int2 max)
        {
            var first = (int2) math.floor((float2) (min - 1) / BlockSize);
            var last = (int2) math.floor((float2) (max + 1) / BlockSize);
            for (var z = first.y; z <= last.y; z++)
            for (var x = first.x; x <= last.x; x++)
                Restless.Add(new int2(x, z));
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
        public const float SinkFactor = .36f;

        /// Steepest slope that loose and packed snow can hold, as height per metre.
        private const float Repose = 1.5f;
        private const float PackedRepose = 2.8f;

        public static float Sink(float radius) => radius * SinkFactor;

        public static float GrooveHalfWidth(float radius)
        {
            var sink = Sink(radius);
            return math.sqrt(2f * radius * sink - sink * sink);
        }

        /// Presses the ball into the snow along the way it has just come. Only snow that the ball touches gives way, so
        /// the track always ends right under it. Returns the loosened volume.
        public static float Press(ref SnowField field, float3 from, float3 to, float radius, float wear)
        {
            var min = (int2) math.ceil((math.min(from.xz, to.xz) - radius) / SnowField.Spacing);
            var max = (int2) math.floor((math.max(from.xz, to.xz) + radius) / SnowField.Spacing);
            var way = to - from;
            var length = math.lengthsq(way.xz);
            var removed = 0f;

            for (var z = min.y; z <= max.y; z++)
            for (var x = min.x; x <= max.x; x++)
            {
                var offset = new float2(x, z) * SnowField.Spacing - from.xz;
                var t = length < 1e-6f ? 1f : math.saturate(math.dot(offset, way.xz) / length);
                var distance = math.lengthsq(offset - way.xz * t);
                if (distance >= radius * radius) continue;

                var i = SnowField.Index(x, z);
                var bottom = math.max(SnowField.Floor, from.y + way.y * t - math.sqrt(radius * radius - distance));
                if (field.Height[i] < bottom + .01f) continue;

                var near = 1f - distance / (radius * radius);
                var hard = field.IsHard(i);
                field.Packed[i] = math.max(field.Packed[i], math.saturate(near * 1.6f));
                field.Base[i] -= wear * near;
                var target = math.max(SnowField.Floor, bottom - wear * near);
                if (field.Height[i] <= target) continue;
                removed += field.Height[i] - target;
                field.Height[i] = target;
                if (hard) field.Base[i] = target;
            }

            if (removed <= 0f) return 0f;
            field.MarkChanged(min, max);
            field.Disturb(min, max);
            return removed * SnowField.CellArea;
        }

        /// The spines grind away the snow under the ball, up to `depth` metres of it. Returns the loosened volume.
        public static float Dig(ref SnowField field, float3 ball, float radius, float depth)
        {
            var reach = math.max(radius * .9f, .4f);
            var min = (int2) math.ceil((ball.xz - reach) / SnowField.Spacing);
            var max = (int2) math.floor((ball.xz + reach) / SnowField.Spacing);

            // The ball has to follow before it can go on.
            var lowest = math.max(SnowField.Floor, ball.y - radius - .3f);
            var removed = 0f;
            for (var z = min.y; z <= max.y; z++)
            for (var x = min.x; x <= max.x; x++)
            {
                var near = 1f - math.distancesq(new float2(x, z) * SnowField.Spacing, ball.xz) / (reach * reach);
                if (near <= 0f) continue;
                var i = SnowField.Index(x, z);
                var target = math.max(lowest, field.Height[i] - depth * math.sqrt(near));
                if (field.Height[i] <= target) continue;
                removed += field.Height[i] - target;
                field.Height[i] = target;
                field.Packed[i] = math.max(field.Packed[i], near);
            }

            if (removed <= 0f) return 0f;
            field.MarkChanged(min, max);
            field.Disturb(min, max);
            return removed * SnowField.CellArea;
        }

        /// Throws snow up beside and behind the ball, or all around it when it stands still.
        public static void Bank(ref SnowField field, float2 center, float2 direction, bool around, float radius,
            float volume)
        {
            var inner = around ? radius * 2.2f + .3f : GrooveHalfWidth(radius);
            var outer = inner + math.max(.6f, radius * (around ? 1.4f : .9f));
            var min = (int2) math.ceil((center - outer) / SnowField.Spacing);
            var max = (int2) math.floor((center + outer) / SnowField.Spacing);

            // Never ahead of the ball, so it doesn't have to climb its own bank.
            float Weight(int x, int z)
            {
                var offset = new float2(x, z) * SnowField.Spacing - center;
                var along = math.dot(offset, direction);
                var across = math.abs(offset.x * direction.y - offset.y * direction.x);
                if (around) across = math.length(offset);
                else if (along > 0f || along < -outer) return 0f;
                return across <= inner || across >= outer ? 0f : math.sin((across - inner) / (outer - inner) * math.PI);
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
            field.Disturb(min, max);
        }

        /// Lays a piece of ramp under and just ahead of the ball. `height` is how high it is in the middle of the ball. It is as
        /// wide for a small ball as for a big one, so there is always room to roll up it. Uses at most `budget` and returns
        /// what was used. `share` tells how much of the ramp that was enough for.
        public static float Ramp(ref SnowField field, float2 center, float height, float2 direction, float radius,
            float slope, float budget, out float share)
        {
            const float sideSlope = 2.4f;
            var halfWidth = math.max(.95f, radius);
            var ahead = radius + .5f;
            var behind = radius;
            var reach = math.max(ahead, halfWidth) + 2f;
            var min = (int2) math.ceil((center - reach) / SnowField.Spacing);
            var max = (int2) math.floor((center + reach) / SnowField.Spacing);

            float Missing(in SnowField snow, int x, int z)
            {
                var offset = new float2(x, z) * SnowField.Spacing - center;
                var along = math.dot(offset, direction);
                if (along < -behind) return 0f;
                var across = math.abs(offset.x * direction.y - offset.y * direction.x);
                var target = height + slope * math.min(along, ahead) -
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
                Raise(ref field, SnowField.Index(x, z), Missing(field, x, z) * share, true);
            field.MarkChanged(min, max);
            field.Disturb(min, max);
            return needed * share;
        }

        /// Is the snow nearly all around at least so much higher?
        public static bool IsInHole(in SnowField field, float2 center, float radius, float deep)
        {
            var ground = field.HeightAt(center) + deep;
            var walls = 0;
            for (var i = 0; i < 8; i++)
            {
                math.sincos(i * math.PI / 4f, out var sin, out var cos);
                if (field.HeightAt(center + new float2(cos, sin) * FillReach(radius)) > ground) walls++;
            }

            return walls >= 5;
        }

        private static float FillReach(float radius) => math.max(2.3f, radius * 2.2f);

        /// Snow that is poured into a hole runs out to a level floor, which rises until the hole is gone. Uses at most
        /// `budget` and returns what was used.
        public static float Fill(ref SnowField field, float2 center, float radius, float budget)
        {
            const float sideSlope = 1.2f;
            var reach = FillReach(radius);
            var min = (int2) math.ceil((center - reach) / SnowField.Spacing);
            var max = (int2) math.floor((center + reach) / SnowField.Spacing);
            var level = field.HeightAt(center) + .25f;

            float Missing(in SnowField snow, int x, int z)
            {
                var distance = math.distance(new float2(x, z) * SnowField.Spacing, center);
                if (distance >= reach) return 0f;
                return math.max(0f, level - sideSlope * math.max(0f, distance - reach * .85f) - snow.Height[SnowField.Index(x, z)]);
            }

            var needed = 0f;
            for (var z = min.y; z <= max.y; z++)
            for (var x = min.x; x <= max.x; x++)
                needed += Missing(field, x, z);
            needed *= SnowField.CellArea;
            if (needed <= 1e-5f) return 0f;

            var share = math.min(1f, budget / needed);
            for (var z = min.y; z <= max.y; z++)
            for (var x = min.x; x <= max.x; x++)
                Raise(ref field, SnowField.Index(x, z), Missing(field, x, z) * share, true);
            field.MarkChanged(min, max);
            field.Disturb(min, max);
            return needed * share;
        }

        /// Adds snow under a resting ball, so it rises on top of its own tower.
        public static void Pile(ref SnowField field, float2 center, float radius, float volume)
        {
            var top = math.max(.6f, radius * .8f);
            var bottom = top * 1.7f;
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
                Raise(ref field, SnowField.Index(x, z), Weight(x, z) * perWeight, true);
            field.MarkChanged(min, max);
            field.Disturb(min, max);
        }

        /// Blows a hole in the snow with a rim around it. Returns the volume that didn't end up in the rim.
        public static float Crater(ref SnowField field, float2 center, float radius, float depth, float rimShare = .55f)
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

            if (rim > 0f && rimShare > 0f)
                for (var z = min.y; z <= max.y; z++)
                for (var x = min.x; x <= max.x; x++)
                    Raise(ref field, SnowField.Index(x, z), removed * rimShare / rim *
                                                            RimWeight(math.distance(
                                                                new float2(x, z) * SnowField.Spacing, center)));
            field.MarkChanged(min, max);
            field.Disturb(min, max);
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
            field.Disturb(min, max);
        }

        /// Loose snow makes the surface soft again. What the ball lays is pressed together under its weight.
        private static void Raise(ref SnowField field, int i, float amount, bool pack = false)
        {
            if (amount <= 0f) return;
            field.Height[i] += amount;
            field.Base[i] = field.Height[i];
            field.Packed[i] = pack ? math.max(field.Packed[i], .9f) : field.Packed[i] * math.saturate(1f - amount * 4f);
        }

        /// Lets the snow of a block slide down where it is too steep. Returns false when it has come to rest.
        public static bool Settle(ref SnowField field, int2 block)
        {
            var min = block * SnowField.BlockSize;
            var max = min + SnowField.BlockSize;
            var moved = false;
            for (var pass = 0; pass < 2; pass++)
            for (var z = min.y; z < max.y; z++)
            for (var x = min.x; x < max.x; x++)
            {
                moved |= Slide(ref field, SnowField.Index(x, z), SnowField.Index(x + 1, z), 1f);
                moved |= Slide(ref field, SnowField.Index(x, z), SnowField.Index(x, z + 1), 1f);
                moved |= Slide(ref field, SnowField.Index(x, z), SnowField.Index(x + 1, z + 1), 1.4142f);
                moved |= Slide(ref field, SnowField.Index(x + 1, z), SnowField.Index(x, z + 1), 1.4142f);
            }

            if (moved) field.MarkChanged(min, max);
            return moved;
        }

        private static bool Slide(ref SnowField field, int a, int b, float distance)
        {
            var packed = math.min(field.Packed[a], field.Packed[b]);
            var limit = math.lerp(Repose, PackedRepose, packed) * SnowField.Spacing * distance;
            var difference = field.Height[a] - field.Height[b];
            var excess = math.abs(difference) - limit;
            if (excess <= .004f) return false;

            var amount = math.sign(difference) * excess * .3f;
            field.Height[a] -= amount;
            field.Height[b] += amount;
            field.Base[a] = math.max(field.Base[a] - amount, field.Height[a]);
            field.Base[b] = math.max(field.Base[b] + amount, field.Height[b]);
            return true;
        }
    }
}
