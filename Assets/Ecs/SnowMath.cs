using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace AfterTheFire
{
    /// Burst-compatible port of the maths in ProceduralSnow.cs. SnowMathTests checks it against the originals.
    public static class SnowMath
    {
        /// Vertices along one side of a snow tile.
        public const int Side = 42;
        public const int VertexCount = Side * Side;
        public const int IndexCount = (Side - 1) * (Side - 1) * 6;

        public const float TileSize = 10f;
        public const float VertexSpacing = TileSize / (Side - 1);

        /// The original mesh runs from -5.5 to +4.5 around its pivot, so the pivot isn't the tile's centre.
        public const float PivotOffset = (TileSize + 1f) / 2f;

        /// Only vertices this close to the ball can move.
        public const float InfluenceRadius = 5f;

        public static float InExpo(float t) => math.pow(2f, 10f * (t - 1f));
        public static float OutExpo(float t) => 1f - InExpo(1f - t);
        public static float OutCirc(float t) => math.sqrt(math.max(0f, 1f - (1f - t) * (1f - t)));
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

        /// Undisturbed snow height at a world position.
        public static float GroundHeight(float2 world, in SnowSettings settings)
        {
            var cell = Cellular(world.x * settings.CellNoiseScale, world.y * settings.CellNoiseScale);
            var perlin = Perlin(world.x * settings.PerlinNoiseScale, world.y * settings.PerlinNoiseScale);
            var noise = settings.HeightOffset -
                        ((1f - cell) * perlin * settings.PerlinNoiseAmplitude + settings.PerlinNoiseOffset);

            // The world slopes down into the sea far from the centre.
            const float slope = .15f;
            return math.max(-10f, math.min(noise, 500f * slope - math.length(world) * slope));
        }

        /// Position of a vertex relative to the tile's pivot.
        public static float2 VertexOffset(int index) =>
            new float2(index % Side, index / Side) * VertexSpacing - PivotOffset;

        /// Height after the ball has pressed on a vertex for one step.
        public static float Dig(float height, float original, float distance, in BallImprint ball,
            float snowDepth, float deltaTime)
        {
            var holeSize = ball.Diameter * (ball.Boosting ? .5f + ball.BoostFactor * .05f : .5f);
            var falloff = math.saturate(OutCirc(1f - math.saturate(distance / holeSize)));
            var progress = (original - height) / snowDepth;
            var speed = math.max(0f, ball.DigSpeed * InExpo(1f - progress)) * falloff;

            return math.clamp(height - speed * deltaTime, original - snowDepth, original);
        }

        /// Height after the ball has let go of snow above a vertex for one step.
        public static float Deposit(float height, float distance, in BallImprint ball, float deltaTime)
        {
            var fromCentre = math.saturate(distance / (ball.Diameter * 1.5f));
            var speed = OutExpo(fromCentre < .35f ? 1f : 1f - fromCentre) * ball.Release * 1.5f;
            return height + speed * deltaTime;
        }
    }

    /// Everything about the ball that shapes the snow under it during one step.
    public struct BallImprint
    {
        public float3 Position;
        public float Diameter;
        public float DigSpeed;
        public float BoostFactor;
        public float Release;
        public bool Boosting;
        public bool Depositing;
    }
}
