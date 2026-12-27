using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace AfterTheFire
{
    /// Burst-compatible port of the maths in ProceduralSnow.cs. SnowMathTests checks it against the originals.
    public static class SnowMath
    {
        public static float OutSine(float t) => math.sin(t * math.PI / 2f);

        /// Same result as Mathf.PerlinNoise, which Burst can't call.
        public static float Perlin(float x, float y)
        {
            x = math.abs(x);
            y = math.abs(y);
            var cellX = (int) x & 255;
            var cellY = (int) y & 255;
            x -= math.floor(x);
            y -= math.floor(y);
            var u = Fade(x);
            var v = Fade(y);

            var a = Permute(cellX) + cellY;
            var b = Permute(cellX + 1) + cellY;
            var low = math.lerp(Gradient(Permute(Permute(a)), x, y), Gradient(Permute(Permute(b)), x - 1f, y), u);
            var high = math.lerp(Gradient(Permute(Permute(a + 1)), x, y - 1f),
                Gradient(Permute(Permute(b + 1)), x - 1f, y - 1f), u);

            return (math.lerp(low, high, v) + .69f) / 1.483f;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int Permute(int i) => NoiseTables.Permutation[i & 255];

        private static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        private static float Gradient(int hash, float x, float y)
        {
            var h = hash & 15;
            var u = h < 8 ? x : y;
            var v = h < 4 ? y : h == 12 || h == 14 ? x : 0f;
            return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
        }

        /// FastNoiseLite's cellular noise with its default settings (seed 1337, frequency .01, squared distance).
        public static float Cellular(float x, float y)
        {
            const int primeX = 501125321;
            const int primeY = 1136930381;
            const int seed = 1337;
            const float jitter = .43701595f;

            x *= .01f;
            y *= .01f;
            var cellX = Round(x);
            var cellY = Round(y);
            var closest = float.MaxValue;

            unchecked
            {
                for (var xi = cellX - 1; xi <= cellX + 1; xi++)
                for (var yi = cellY - 1; yi <= cellY + 1; yi++)
                {
                    var hash = (seed ^ (xi * primeX) ^ (yi * primeY)) * 0x27d4eb2d;
                    var index = hash & (255 << 1);
                    var dx = xi - x + NoiseTables.CellVectors[index] * jitter;
                    var dy = yi - y + NoiseTables.CellVectors[index | 1] * jitter;
                    closest = math.min(closest, dx * dx + dy * dy);
                }
            }

            return closest - 1f;
        }

        private static int Round(float f) => f >= 0 ? (int) (f + .5f) : (int) (f - .5f);

        /// Metres from the middle of the world to where the snow thins out and the ice begins.
        public const float SnowEnds = 500f;

        /// Undisturbed snow height at a world position.
        public static float GroundHeight(float2 world, in SnowSettings settings)
        {
            var cell = Cellular(world.x * settings.CellNoiseScale, world.y * settings.CellNoiseScale);
            var perlin = Perlin(world.x * settings.PerlinNoiseScale, world.y * settings.PerlinNoiseScale);
            var noise = settings.HeightOffset -
                        ((1f - cell) * perlin * settings.PerlinNoiseAmplitude + settings.PerlinNoiseOffset);

            // The world slopes down into the sea far from the centre.
            const float slope = .15f;
            var height = math.max(-10f, math.min(noise, SnowEnds * slope - math.length(world) * slope));
            for (var i = 0; i < settings.Drifts.Length; i++)
                height = settings.Drifts[i].IsDune
                    ? height + DuneHeight(world, settings.Drifts[i])
                    : math.max(height, DriftHeight(world, settings.Drifts[i]));
            return height;
        }

        /// Round all over, with a long side towards the wind and a short one behind the crest.
        private static float DuneHeight(float2 world, in SnowDrift dune)
        {
            const float lee = 15f;
            var way = dune.Top - dune.Foot;
            var length = math.length(way);
            var direction = way / length;
            var offset = world - dune.Foot;
            var along = math.dot(offset, direction);
            var across = (offset.x * direction.y - offset.y * direction.x) / dune.Width;
            if (math.abs(across) >= 1f) return 0f;

            // The crest bends back at the ends, like a moon.
            along += across * across * 9f;
            if (along <= 0f || along >= length + lee) return 0f;
            var side = 1f - math.smoothstep(0f, 1f, math.abs(across));
            return dune.Height * side * math.smoothstep(0f, length, along) * (1f - math.smoothstep(length, length + lee, along));
        }

        /// A long, even slope with sides that fall off more steeply.
        private static float DriftHeight(float2 world, in SnowDrift drift)
        {
            const float low = -4.5f;
            const float side = .8f;
            var way = drift.Top - drift.Foot;
            var length = math.length(way);
            var direction = way / length;
            var offset = world - drift.Foot;
            var along = math.dot(offset, direction);
            var across = math.abs(offset.x * direction.y - offset.y * direction.x) + math.sin(along * .45f) * .5f;
            var height = math.lerp(low, drift.Height, math.min(1f, along / length));
            return height - math.max(0f, across - drift.Width * .5f) * side - math.max(0f, along - length - 3f) * side;
        }
    }
}
