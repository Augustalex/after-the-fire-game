using AfterTheFire;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

/// The Burst port of the snow maths must give the same world as the original scripts.
public class SnowMathTests
{
    [Test]
    public void PerlinMatchesUnity()
    {
        var worst = 0f;
        for (var i = 0; i < 20000; i++)
        {
            var p = Point(i, 60f);
            worst = Mathf.Max(worst, Mathf.Abs(Mathf.PerlinNoise(p.x, p.y) - SnowMath.Perlin(p.x, p.y)));
        }

        Assert.Less(worst, 1e-3f);
    }

    [Test]
    public void CellularMatchesFastNoiseLite()
    {
        var noise = new FastNoiseLite();
        noise.SetNoiseType(FastNoiseLite.NoiseType.Cellular);
        var worst = 0f;
        for (var i = 0; i < 20000; i++)
        {
            var p = Point(i, 6000f);
            worst = Mathf.Max(worst, Mathf.Abs(noise.GetNoise(p.x, p.y) - SnowMath.Cellular(p.x, p.y)));
        }

        Assert.Less(worst, 1e-3f);
    }

    private static float2 Point(int i, float range)
    {
        var random = Unity.Mathematics.Random.CreateFromIndex((uint) i);
        return random.NextFloat2(-range, range);
    }
}
