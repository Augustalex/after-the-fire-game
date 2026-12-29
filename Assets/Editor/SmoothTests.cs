using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AfterTheFire;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.TestTools;
using PlayerInput = AfterTheFire.PlayerInput;
using static PlayBot;

/// Rolls over snow and rock and measures how much the ball jolts.
public class SmoothTests
{
    /// Metres per second that the ball is thrown up or down from one physics step to the next, on average. Snow is around .1,
    /// and the bare triangles of the islands were around .6.
    private const float SmoothEnough = .25f;

    [UnitySetUp]
    public IEnumerator Play()
    {
        OpenGame(null);
        yield return new EnterPlayMode();
        yield return WaitForStart();
    }

    [UnityTearDown]
    public IEnumerator Stop()
    {
        CloseGame();
        yield return new ExitPlayMode();
    }

    [OneTimeTearDown]
    public void CleanUp() => ForgetSaveFolder();

    [UnityTest]
    public IEnumerator SmallBallRollsAsSmoothlyOnIslandsAsOnSnow() => RollEverywhere(.6f);

    [UnityTest]
    public IEnumerator BigBallRollsAsSmoothlyOnIslandsAsOnSnow() => RollEverywhere(1.6f);

    private static IEnumerator RollEverywhere(float scale)
    {
        yield return BecomeBall();
        var places = Object.FindObjectsByType<global::Island>().OrderBy(i => i.name)
            .Select(i => (i.name, place: (float3) i.trees[0].transform.position)).ToList();
        places.Insert(0, ("Home", new float3(4f, 0f, -20f)));
        var tiny = Entities.CreateEntityQuery(typeof(IslandContent), typeof(LocalTransform)).ToComponentDataArray<LocalTransform>(Allocator.Temp)
            .OrderBy(island => math.length(island.Position.xz)).ToArray();
        for (var i = 0; i < math.min(3, tiny.Length); i++) places.Add(($"Tiny island {i}", tiny[i].Position));

        var log = new StringBuilder();
        var rough = new List<string>();
        foreach (var (name, place) in places)
        foreach (var shore in new[] {false, true})
        {
            // So that the snow around it is there.
            MoveBall(place + math.up() * 40f, default, scale);
            yield return Seconds(.15f);
            var rides = new Ride();
            var ways = Ways(place.xz, 30f, 8f, 5, shore);
            foreach (var (from, way) in ways) yield return Roll(from, way, scale, rides, log);
            var result = $"{name}{(shore ? ", from snow to rock" : "")}, ball of {scale} m: {ways.Count} ways, jolt {rides.Jolt:0.00}, worst {rides.Worst:0.0}, in the air {rides.InAir:0%}";
            log.AppendLine("== " + result);
            if (rides.Jolt > SmoothEnough * (shore ? 2f : 1f)) rough.Add(result);
        }

        File.WriteAllText($"Logs/smooth {scale}.txt", log.ToString());
        Assert.IsEmpty(rough, "The ball should roll smoothly everywhere");
    }

    private class Ride
    {
        private float _sum;
        private int _steps, _inAir;
        public float Worst { get; private set; }
        public float Jolt => _steps == 0 ? 0f : math.sqrt(_sum / _steps);
        public float InAir => _steps == 0 ? 0f : _inAir / (float) _steps;

        public void Add(float jolt, bool touching)
        {
            _steps++;
            _sum += jolt * jolt;
            Worst = math.max(Worst, math.abs(jolt));
            if (!touching) _inAir++;
        }
    }

    /// Rolls until the time is up or something is in the way, like a tree.
    private static IEnumerator Roll(float3 from, float2 way, float scale, Ride ride, StringBuilder log)
    {
        MoveBall(from + math.up() * (scale * .5f + .05f), new float3(way.x, 0f, way.y) * 7f, scale);
        Press((ref PlayerInput i) => (i.Move, i.Sprint) = (way * .7f, false));
        yield return Seconds(.25f);
        var (speed, height, pace) = (float.NaN, Position.y, math.length(Velocity.xz));
        for (var end = Time.time + .6f; Time.time < end;)
        {
            yield return null;
            var rise = (Position.y - height) * 60f;
            height = Position.y;
            var now = math.length(Velocity.xz);
            if (now < pace - 1.5f) break;
            if (!float.IsNaN(speed))
            {
                var ground = GameWorld.GetPlayer<Ground>();
                ride.Add(rise - speed, ground.Touching);
                if (math.abs(rise - speed) > 1f)
                    log.AppendLine($"  {rise - speed:0.0} at {Position} normal {ground.Normal} gap {ground.Gap:0.00} {ground.Type} {(ground.IsSmooth ? "smooth" : "bare")}");
            }

            (speed, pace) = (rise, now);
        }

        Press((ref PlayerInput i) => i = default);
    }

    /// Straight ways with nothing in the way and no cliffs: over the rock of an island, or from the snow up onto it.
    private static List<(float3 from, float2 way)> Ways(float2 middle, float reach, float length, int most, bool shore)
    {
        var found = new List<(float3 from, float2 way)>();
        var random = new Unity.Mathematics.Random(3);
        var physics = Entities.CreateEntityQuery(typeof(PhysicsWorldSingleton)).GetSingleton<PhysicsWorldSingleton>();
        var snow = GameWorld.Snow;
        for (var tries = 0; tries < 6000 && found.Count < most; tries++)
        {
            var start = middle + random.NextFloat2(-reach, reach);
            var way = random.NextFloat2Direction();
            if (found.Any(other => math.distance(other.from.xz, start) < 3f) || !IsClear(physics, snow, start, way, length, shore, out var first)) continue;
            found.Add((first, way));
        }

        return found;
    }

    private static bool IsClear(in PhysicsWorldSingleton physics, in SnowField snow, float2 start, float2 way, float length, bool shore, out float3 first)
    {
        const float step = .4f;
        first = default;
        var last = 0f;
        for (var t = 0f; t <= length; t += step)
        for (var side = -1; side <= 1; side++)
        {
            var spot = start + way * t + new float2(-way.y, way.x) * side * .8f;
            if (!GroundAt(physics, snow, spot, out var height, out var isRock)) return false;
            if (!shore && !isRock || shore && side == 0 && (t == 0f && isRock || t > length - step && !isRock)) return false;
            if (side != 0) continue;
            if (t == 0f) first = new float3(spot.x, height, spot.y);
            else if (math.abs(height - last) > .24f) return false;
            last = height;
        }

        return true;
    }

    private static bool GroundAt(in PhysicsWorldSingleton physics, in SnowField snow, float2 spot, out float height, out bool isRock)
    {
        (height, isRock) = (0f, false);
        if (!snow.IsLoaded(spot)) return false;
        height = snow.HeightAt(spot);
        if (!physics.CastRay(new RaycastInput
            {
                Start = new float3(spot.x, 100f, spot.y), End = new float3(spot.x, -4f, spot.y),
                Filter = Layers.Query(~(Layers.Player | Layers.Terrain))
            }, out var hit) || hit.Position.y < height) return true;
        (height, isRock) = (hit.Position.y, true);
        return hit.SurfaceNormal.y > .85f && Entities.HasComponent<Surface>(hit.Entity) &&
               Entities.GetComponentData<Surface>(hit.Entity).Kind == SurfaceKind.Island;
    }
}
