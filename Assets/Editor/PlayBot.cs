using System;
using System.Collections;
using System.IO;
using System.Linq;
using AfterTheFire;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using IslandView = Island;
using Items = AfterTheFire.Inventory;
using PlayerInput = AfterTheFire.PlayerInput;

/// Plays the game for the tests. It uses the same keys as a player wherever the test is about whether something can be
/// done, and takes short cuts for getting around.
public static class PlayBot
{
    public static EntityManager Entities => GameWorld.Entities;
    public static float3 Position => GameWorld.GetPlayer<LocalTransform>().Position;
    public static float3 Velocity => GameWorld.GetPlayer<PhysicsVelocity>().Linear;
    private static bool IsBall => GameWorld.GetPlayer<Player>().Mode == PlayerMode.Ball;
    private static BallSettings Settings => Entities.CreateEntityQuery(typeof(BallSettings)).GetSingleton<BallSettings>();

    // ---- Starting -------------------------------------------------------------------------------

    /// Opens the scene with a saved game of our own, or a new game.
    public static void OpenGame(SaveGame start)
    {
        LogAssert.ignoreFailingMessages = true;
        SaveGame.Folder = Path.GetFullPath("Temp/TestSave");
        if (Directory.Exists(SaveGame.Folder)) Directory.Delete(SaveGame.Folder, true);
        Directory.CreateDirectory(SaveGame.Folder);
        if (start != null) File.WriteAllText(Path.Combine(SaveGame.Folder, "story.json"), JsonUtility.ToJson(start));
        EditorSceneManager.OpenScene("Assets/Scenes/_Main.unity");
        var landscape = UnityEngine.Object.FindFirstObjectByType<ProceduralLandscapeGenerator>();
        landscape.seed = 7;

        // Or else it is forgotten when the game starts, and every run gets a world of its own.
        UnityEditor.EditorUtility.SetDirty(landscape);
    }

    public static IEnumerator WaitForStart()
    {
        Time.captureFramerate = 60;
        Dialogue.AutoAdvance = true;
        yield return WaitFor(() => GameWorld.IsAlive && Story.Instance.IsReady, 12f, "the game to start");

        // A new game begins with a scene.
        yield return Seconds(.2f);
        yield return WaitFor(() => !Story.Instance.InScene, 12f, "the first scene to end");
    }

    public static void CloseGame()
    {
        Time.captureFramerate = 0;
        SaveGame.Finish();
    }

    /// The game saves when it closes, so only point back to the real saved game after that.
    public static void ForgetSaveFolder() => UnityEditor.SessionState.EraseString("After the Fire save folder");

    // ---- Waiting --------------------------------------------------------------------------------

    public static IEnumerator Seconds(float seconds)
    {
        var end = Time.time + seconds;
        while (Time.time < end) yield return null;
    }

    public static IEnumerator WaitFor(Func<bool> condition, float seconds, string what)
    {
        var end = Time.time + seconds;
        while (!condition())
        {
            if (Time.time > end) Assert.Fail($"Waited {seconds} s for {what}");
            yield return null;
        }
    }

    // ---- Keys and shortcuts ---------------------------------------------------------------------

    public delegate void Edit<T>(ref T value);

    public static T With<T>(T value, Edit<T> edit)
    {
        edit(ref value);
        return value;
    }

    public static void Press(Edit<PlayerInput> edit) => GameWorld.SetPlayer(With(GameWorld.GetPlayer<PlayerInput>(), edit));
    private static void LetGo() => GameWorld.SetPlayer(new PlayerInput());

    public static void Give(Edit<Items> edit) => GameWorld.SetPlayer(With(GameWorld.GetPlayer<Items>(), edit));

    public static int Count<T>() => Entities.CreateEntityQuery(typeof(T), typeof(LocalTransform)).CalculateEntityCount();

    public static Entity First<T>()
    {
        using var all = Entities.CreateEntityQuery(typeof(T), typeof(LocalTransform)).ToEntityArray(Allocator.Temp);
        return all[0];
    }

    /// Takes up what the game offers to do here.
    public static IEnumerator PressUse()
    {
        yield return WaitFor(() => !Story.Instance.InScene, 60f, "the scene to end");
        yield return Seconds(.6f);
        yield return WaitFor(() => !Story.Instance.InScene, 60f, "the conversation to end");
        Ui.BotPressesIn = Time.frameCount + 1;
        yield return Seconds(.1f);
    }

    public static IEnumerator BecomeBall()
    {
        yield return WaitFor(() => !GameWorld.GetPlayer<Player>().Busy, 60f, "the conversation to end");
        if (IsBall) yield break;
        Press((ref PlayerInput i) => i.SprintPressed = true);
        yield return WaitFor(() => IsBall, 1f, "the hedgehog to roll up");
    }

    public static void MoveBall(float3 position, float3 velocity, float scale)
    {
        GameWorld.SetPlayer(LocalTransform.FromPositionRotationScale(position, quaternion.identity, scale));
        GameWorld.SetPlayer(new PhysicsVelocity {Linear = velocity});
        GameWorld.SetPlayer(With(GameWorld.GetPlayer<Ball>(), (ref Ball b) =>
        {
            b.StunTime = 0f;
            b.Snow = BallSize.SnowForScale(scale, b.StartScale);
            b.Growth = BallSize.Progress(scale, b.StartScale, Settings.MaxScale);
        }));
    }

    /// Puts a ball on the snow and waits until the world around it has loaded.
    private static IEnumerator BallAt(Vector3 place, float scale, float above = 0f)
    {
        yield return BecomeBall();
        var ground = Props.Ground(place.x, place.z);
        MoveBall(ground + Vector3.up * (scale * .5f + 3f), default, scale);
        yield return WaitForSnow(place);
        ground = Props.Ground(place.x, place.z);
        MoveBall(ground + Vector3.up * (scale * .5f + .05f + above), default, scale);
        yield return null;
    }

    private static IEnumerator WaitForSnow(Vector3 place)
    {
        var landscape = UnityEngine.Object.FindFirstObjectByType<ProceduralLandscapeGenerator>();
        yield return null;
        yield return null;
        yield return WaitFor(() => landscape.IsReady() && GameWorld.Snow.IsLoaded(new float2(place.x, place.z)), 5f,
            "the snow to load");
    }

    public static IEnumerator HitWith(Entity target, float scale)
    {
        var position = Entities.GetComponentData<LocalTransform>(target).Position;
        MoveBall(position + new float3(2.5f, 1.5f, 0f), new float3(-15f, 0f, 0f), scale);
        yield return Seconds(.5f);
    }

    /// Moves the ball far away first, so that entering counts as a new visit.
    public static IEnumerator EnterZone(Entity entity, float scale)
    {
        yield return BecomeBall();
        MoveBall(new float3(0f, 60f, 0f), default, scale);
        yield return Seconds(.1f);
        MoveBall(Entities.GetComponentData<Zone>(entity).Center, default, scale);
        yield return Seconds(.1f);
    }

    public static IEnumerator StandAt(Vector3 position)
    {
        LetGo();
        if (IsBall)
        {
            GameWorld.SetPlayer(With(GameWorld.GetPlayer<Ground>(), (ref Ground g) => g.Touching = true));
            Press((ref PlayerInput i) => i.SwitchModePressed = true);
            yield return WaitFor(() => !IsBall, 1f, "the ball to unroll");
        }

        GameWorld.SetPlayer(With(GameWorld.GetPlayer<Hog>(), (ref Hog h) =>
        {
            h.Position = position;
            h.VerticalSpeed = 0f;
        }));
        yield return Seconds(.5f);
    }

    /// Just above the snow, away from the islands and in line with the start.
    public static float3 OnSnow()
    {
        var physics = Entities.CreateEntityQuery(typeof(PhysicsWorldSingleton)).GetSingleton<PhysicsWorldSingleton>();
        var above = new float3(Position.x, 60f, Position.z - 45f);
        Assert.IsTrue(physics.CastRay(new RaycastInput {Start = above, End = above - new float3(0f, 80f, 0f),
            Filter = Layers.Query(Layers.Terrain)}, out var hit), "There should be snow around the start");
        return hit.Position + new float3(0f, .6f, 0f);
    }

    /// A spot on the island itself. On top of the NPC doesn't count as standing on the island.
    public static Vector3 GroundBeside(Transform npc)
    {
        var physics = Entities.CreateEntityQuery(typeof(PhysicsWorldSingleton)).GetSingleton<PhysicsWorldSingleton>();
        for (var angle = 0; angle < 360; angle += 30)
        {
            var above = npc.position + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * 2f + Vector3.up * 2f;
            if (physics.CastRay(new RaycastInput {Start = above, End = above + Vector3.down * 4f,
                    Filter = Layers.Query(~Layers.Player)}, out var hit) && Entities.HasComponent<IslandPart>(hit.Entity))
                return (Vector3) hit.Position + Vector3.up * .2f;
        }

        Assert.Fail($"No free ground beside {npc.name}");
        return default;
    }

    public static IEnumerator CollectAll()
    {
        for (var tries = 0; tries < 20 && Count<Item>() > 0; tries++)
        {
            MoveBall(Entities.GetComponentData<LocalTransform>(First<Item>()).Position + new float3(0f, .8f, 0f),
                new float3(0f, -3f, 0f), .5f);
            yield return Seconds(.4f);
        }
    }

    // ---- Driving --------------------------------------------------------------------------------

    /// Steers towards a place at full speed. Jumps and swerves when something is in the way.
    private static IEnumerator DriveTo(Func<Vector3> place, Func<bool> arrived, float seconds, string what,
        bool sprint = true)
    {
        var end = Time.time + seconds;
        var stuck = 0f;
        var swerve = 0f;
        var retreat = 0f;
        var obstacle = new float3(0f, 1000f, 1000f);
        while (!arrived())
        {
            if (Time.time > end)
                Assert.Fail($"Couldn't drive to {what} in {seconds} s. Stopped at {Position}, {place()} is the goal");
            var way = place() - (Vector3) Position;
            stuck = math.length(Velocity.xz) < 1.5f && retreat <= 0f ? stuck + Time.deltaTime : 0f;
            if (stuck > .3f)
            {
                // Backs off for a run-up, a little further to the side every time.
                stuck = 0f;
                retreat = .7f;
                obstacle = Position;
                swerve = swerve > 0f ? -swerve - .3f : -swerve + .3f;
            }

            retreat -= Time.deltaTime;
            var toObstacle = Flat((Vector3) (Position - obstacle));
            var jump = retreat <= 0f && toObstacle < 4f && toObstacle > .3f ||
                       place().y - Position.y > 1.3f && Flat(way) < 6f && GameWorld.GetPlayer<Ground>().Touching;
            if (retreat <= 0f && toObstacle > 8f) swerve = 0f;
            var direction = Quaternion.Euler(0f, (retreat > 0f ? 180f : 0f) + (toObstacle < 8f ? swerve * 50f : 0f), 0f) *
                            new Vector3(way.x, 0f, way.z).normalized;
            Press((ref PlayerInput i) =>
            {
                i.Move = new float2(direction.x, direction.z);
                i.Sprint = sprint;
                i.JumpPressed |= jump;
                i.Jump = jump;
            });
            yield return null;
        }

        LetGo();
    }

    // ---- Finding the way ------------------------------------------------------------------------

    /// The gentlest way over the ground from the snow up to a place on an island.
    public static System.Collections.Generic.List<Vector3> WayUp(Vector3 goal, float reach, out float steepest)
    {
        const float cell = 1f;
        var side = Mathf.CeilToInt(reach / cell) * 2 + 1;
        var ground = new Vector3[side * side];
        var onIsland = new bool[side * side];
        var stands = new bool[side * side];
        for (var i = 0; i < ground.Length; i++)
        {
            var x = goal.x + (i % side - side / 2) * cell;
            var z = goal.z + (i / side - side / 2) * cell;
            var snow = Story.NaturalGround(x, z);
            onIsland[i] = SolidBelow(x, z, out var height, out var flatness) && height > snow.y + .3f;
            stands[i] = !onIsland[i] || flatness > Standable;
            ground[i] = onIsland[i] ? new Vector3(x, height, z) : snow;
        }

        // The middle of a path is safer than its edge.
        var isEdge = new bool[ground.Length];
        for (var i = side + 1; i < ground.Length - side - 1; i++)
            isEdge[i] = new[] {-side - 1, -side, -side + 1, -1, 1, side - 1, side, side + 1}.Any(near =>
                !stands[i + near] || ground[i + near].y < ground[i].y - 1.5f);

        // Whether a jump clears the rock on its way.
        bool FliesOver(int from, int to)
        {
            var steps = Mathf.CeilToInt(Flat(ground[to] - ground[from]) * 1.5f);
            for (var i = 1; i < steps; i++)
            {
                var t = i / (float) steps;
                var x = Mathf.RoundToInt(Mathf.Lerp(from % side, to % side, t));
                var z = Mathf.RoundToInt(Mathf.Lerp(from / side, to / side, t));
                if (ground[z * side + x].y > Mathf.Lerp(ground[from].y, ground[to].y, t) + .4f + 10.4f * t * (1f - t)) return false;
            }

            return true;
        }

        // Dijkstra from the goal down to the first snow. Steep steps cost a lot more than detours.
        var cost = Enumerable.Repeat(float.MaxValue, ground.Length).ToArray();
        var next = Enumerable.Repeat(-1, ground.Length).ToArray();
        var queue = new System.Collections.Generic.SortedSet<(float cost, int cell)>();
        var begin = side / 2 * side + side / 2;
        cost[begin] = 0f;
        queue.Add((0f, begin));
        var end = -1;
        while (queue.Count > 0)
        {
            var (so, at) = queue.Min;
            queue.Remove((so, at));
            if (!onIsland[at] && ground[at].y < -1.2f)
            {
                end = at;
                break;
            }

            for (var dz = -Leapable; dz <= Leapable; dz++)
            for (var dx = -Leapable; dx <= Leapable; dx++)
            {
                var (x, z) = (at % side + dx, at / side + dz);
                if (dx == 0 && dz == 0 || x < 0 || z < 0 || x >= side || z >= side) continue;
                var to = z * side + x;
                if (!stands[to]) continue;
                var slope = Slope(ground[to], ground[at]);
                var rolls = Mathf.Abs(dx) <= 1 && Mathf.Abs(dz) <= 1 && slope <= Rollable;
                var up = ground[at].y - ground[to].y;
                var far = Flat(ground[at] - ground[to]);
                if (!rolls && (!onIsland[at] || up < -4f || far > Leapable || up > Jumpable - 23f * Mathf.Pow(Mathf.Max(0f, far / 12.5f - .547f), 2f)))
                    continue;
                var total = so + far + (rolls ? Mathf.Pow(slope * 1.6f, 6f) : 30f + Mathf.Max(0f, up) * 6f + far) + (isEdge[to] ? 2f : 0f);
                if (total >= cost[to] || !rolls && !FliesOver(to, at)) continue;
                queue.Remove((cost[to], to));
                cost[to] = total;
                next[to] = at;
                queue.Add((total, to));
            }
        }

        var way = new System.Collections.Generic.List<Vector3>();
        steepest = 0f;
        for (var at = end; at >= 0; at = next[at])
        {
            if (way.Count > 0) steepest = Mathf.Max(steepest, ground[at].y - way[^1].y);
            way.Add(ground[at]);
        }

        return way;
    }

    /// How flat rock has to be, as the upward part of its normal, before a ball can roll up it and jump from it.
    private const float Standable = .73f;

    /// How steep a slope a ball can roll up, and how high it can jump, with a bit to spare.
    private const float Rollable = .8f;
    private const float Jumpable = 3.6f;

    /// How far it can jump, in metres.
    private const int Leapable = 10;

    /// Islands, and what has been built on them.
    private static bool SolidBelow(float x, float z, out float height, out float flatness)
    {
        (height, flatness) = (0f, 0f);
        var physics = Entities.CreateEntityQuery(typeof(PhysicsWorldSingleton)).GetSingleton<PhysicsWorldSingleton>();
        if (!physics.CastRay(new RaycastInput
            {
                Start = new float3(x, 120f, z), End = new float3(x, -4f, z),
                Filter = Layers.Query(Layers.Island | Layers.Building | Layers.Default)
            }, out var hit)) return false;
        (height, flatness) = (hit.Position.y, hit.SurfaceNormal.y);
        return true;
    }

    private static float Slope(Vector3 from, Vector3 to) => Mathf.Abs(to.y - from.y) / Flat(to - from);

    /// Rolls all the way from the snow, without any short cuts.
    public static IEnumerator ClimbTo(string who, Vector3 goal, float reach)
    {
        var way = WayUp(goal, reach, out var steepest);
        Assert.Greater(way.Count, 0, $"There should be a way up to {who}");
        Debug.Log($"TEST way to {who}: {way.Count} m, {goal.y - way[0].y:0} m up, highest step {steepest:0.0} m");
        var start = way[0] + new Vector3(way[0].x - way[2].x, 0f, way[0].z - way[2].z).normalized * 4f;
        yield return BallAt(start, 1f);
        var began = Time.time;
        var falls = 0;
        for (var i = 0; i < way.Count - 1; i++)
        {
            var to = way[i];
            bool HasFallen() => Position.y < to.y - 6f;
            if (i > 0 && (Flat(to - way[i - 1]) > 1.5f || Slope(way[i - 1], to) > Rollable))
            {
                Debug.Log($"TEST jumps from {way[i - 1]} to {to}");
                yield return JumpTo(way[i - 1], to);
            }

            yield return DriveTo(() => to, () => HasFallen() || Flat(to - (Vector3) Position) < 1.6f && to.y - Position.y < 1f, 12f,
                $"{who} (at {i} of {way.Count} m)", false);
            if (!HasFallen()) continue;

            // Tries again from a few steps before.
            Assert.Less(falls++, 4, $"Fell off the way to {who} too often, last at {to}");
            i = Mathf.Max(0, i - 4);
            yield return BallAt(way[i], 1f);
        }

        yield return DriveTo(() => goal, () => Vector3.Distance(Position, goal) < 3.5f, 8f, who, false);
        Debug.Log($"TEST climbed to {who} in {Time.time - began:0.0} s");
    }

    /// Stops at the edge, jumps with the key held, and steers down onto the spot.
    private static IEnumerator JumpTo(Vector3 from, Vector3 to)
    {
        for (var end = Time.time + 4f; Time.time < end && (Flat(from - (Vector3) Position) > .5f || math.length(Velocity.xz) > 1.5f);)
        {
            var step = Vector2.ClampMagnitude(new Vector2(from.x - Position.x, from.z - Position.z) * .4f - (Vector2) Velocity.xz * .12f, .7f);
            Press((ref PlayerInput i) => (i.Move, i.Sprint) = (step, false));
            yield return null;
            if (Position.y < from.y - 3f) yield break;
        }

        var start = Time.time;
        while (Time.time < start + 1.6f && (Time.time < start + .4f || !GameWorld.GetPlayer<Ground>().Touching))
        {
            var way = to - (Vector3) Position;
            var speed = Flat(way) / Mathf.Max(.15f, .95f - (Time.time - start));
            Press((ref PlayerInput i) =>
            {
                i.Move = math.normalizesafe(new float2(way.x, way.z)) * Mathf.Clamp01(speed / Settings.SprintSpeed);
                i.Sprint = true;
                i.JumpPressed |= Time.time < start + .1f;
                i.Jump = true;
            });
            yield return null;
        }

        LetGo();
    }

    /// Runs at a mountain at full speed and jumps all the time.
    public static IEnumerator ClimbStraightTo(Vector3 goal, Vector3 from, float seconds, Action<float> reached)
    {
        yield return BallAt(Props.Ground(from.x, from.z) + Vector3.up, 1f);
        for (var end = Time.time + seconds; Time.time < end;)
        {
            var way = new Vector3(goal.x - Position.x, 0f, goal.z - Position.z).normalized;
            var jump = GameWorld.GetPlayer<Ground>().Touching;
            Press((ref PlayerInput i) =>
            {
                i.Move = new float2(way.x, way.z);
                i.Sprint = true;
                i.JumpPressed |= jump;
                i.Jump = true;
            });
            reached(Position.y);
            yield return null;
        }

        LetGo();
    }

    // ---- Quests ---------------------------------------------------------------------------------

    public static Quest Quest(string id) => Story.Instance.Quests.First(q => q.Id == id);

    /// Does what the quest asks for until it is finished, or has got as far as it can by itself.
    public static IEnumerator Finish(string id, int until = int.MaxValue)
    {
        var quest = Quest(id);
        while (!quest.IsDone && quest.Finished < until)
        {
            var (step, number, start) = (quest.Current, quest.Finished, Time.time);
            if (step is Until)
            {
                // On a busy computer it takes a while until a saved game has found its place.
                for (var end = Time.time + 3f; quest.Current == step && Time.time < end;) yield return null;
                if (quest.Current == step) yield break;
                continue;
            }

            yield return Do(step);
            LetGo();
            yield return WaitFor(() => quest.Finished > number, 45f, $"{id} step {number} ({step.GetType().Name}: {step.Title})");
            Debug.Log($"TEST {id} {number} {step.GetType().Name} took {Time.time - start:0.0} s: {step.Title}");
        }
    }

    private static IEnumerator Do(Step step)
    {
        switch (step)
        {
            case Talk talk:
                yield return WaitFor(() => !Story.Instance.InScene, 60f, "the scene to end");
                yield return StandAt(new Vector3(0f, 80f, 0f));
                yield return StandAt(talk.Who.Body.transform.position + Vector3.up);
                break;
            case PutOutFires:
                yield return PutOut(IslandOf(step));
                break;
            case PlantTrees:
                yield return Plant(IslandOf(step));
                break;
            case BringLogs logs:
                Give((ref Items i) => i.Logs = logs.Amount);
                yield return StandAt(logs.Place + Vector3.up);
                yield return PressUse();
                break;
            case GoTo go:
                if (go.Flat) yield return BallAt(go.Place + Vector3.back * 30f, 1f);
                else yield return StandAt(go.Place + Vector3.up);
                if (go.Ask != null) yield return PressUse();
                break;
            case GrowBall:
                yield return BallAt(OnSnow(), .5f);
                var away = (Vector3) Position + Vector3.back * 300f;
                yield return DriveTo(() => away, () => !step.Equals(null) && GameWorld.GetPlayer<Ball>().Growth > .7f, 15f, "grow");
                break;
            case Douse douse:
                foreach (var fire in douse.Fires) yield return BallAt(fire + Vector3.right * .5f, 1.8f);
                break;
            case DigUp dig:
                yield return Dig(dig);
                break;
            case Reach reach:
                for (var loads = 0; loads < 5 && Quest("home").Current == reach; loads++)
                {
                    yield return PileUp(reach.Place);
                    Press((ref PlayerInput i) => i.JumpPressed = i.Jump = true);
                    yield return Seconds(1f);
                    LetGo();
                    if (Quest("home").Current != reach) break;
                    if (((Vector3) Position - reach.Place).magnitude < 1.8f) break;
                }

                break;
            case FillHole hole:
                yield return Fill(hole);
                break;
            case Shelter shelter:
                for (var loads = 0; loads < 3; loads++)
                for (var i = 0; i < 9; i++)
                    if (!shelter.IsStopped(i))
                        yield return PileUp(shelter.Spot + shelter.Way(i) * 4.5f, .5f);
                break;
            case BuildHill hill:
                for (var loads = 0; loads < 6 && BuildHill.Top(hill.Spot).y < hill.Spot.y + hill.Height; loads++)
                    yield return PileUp(hill.Spot);
                break;
            case ShakeCones:
                yield return BecomeBall();
                Assert.IsTrue(GreenTrees.Nearest(Position) != null, "There should be a green tree with a pine cone around");
                yield return HitWith(RipeTree(), Settings.MaxScale);
                yield return WaitFor(() => Count<Item>() > 0, 4f, "a pine cone to drop");
                yield return Seconds(2f);
                yield return CollectAll();
                break;
            case Draw draw:
                // Really draws, stroke by stroke. A long way to the next dot means that a new stroke begins.
                for (var i = 0; i < draw.Dots.Length; i++)
                {
                    var dot = draw.Dots[i];
                    if (i == 0 || Vector3.Distance(dot, draw.Dots[i - 1]) > 5f) yield return BallAt(dot, 1.2f);
                    yield return DriveTo(() => dot, () => Flat(dot - (Vector3) Position) < 1.8f, 6f, $"dot {i}", false);
                }

                break;
            case LeaveBall leave:
                yield return BallAt(leave.Place, Settings.MaxScale);
                yield return PressUse();
                break;
            case Race race:
                yield return BallAt(race.Gates[0] - (race.Gates[1] - race.Gates[0]).normalized * 12f, 1.5f);
                yield return DriveTo(() => race.Gates[Mathf.Min(race.Next, race.Gates.Length - 1)],
                    () => race.Next == race.Gates.Length, 60f, "the last gate");
                Debug.Log("TEST race: " + race.Progress);
                break;
            case HitTargets hit:
                foreach (var target in hit.Targets) yield return Throw(target);
                break;
            case JumpThrough jump:
                yield return Leap(jump.Hoop, () => Story.Instance.Quests.All(q => q.Current != step));
                break;
            case ApproachSlowly approach:
                yield return BallAt(approach.Current + Vector3.back * 2f, 1f);
                break;
            case CarryEmber carry:
                yield return BallAt(carry.From + (carry.To - carry.From).normalized * 2f, Settings.MaxScale);
                yield return WaitFor(() => carry.Carrying, 6f, "Ember to get in");
                var finished = false;
                yield return DriveTo(() => carry.To, () => finished |= Vector3.Distance(Position, carry.To) < 4.2f, 45f, "the hearth");
                break;
            case FollowFlags trail:
                foreach (var flag in trail.Flags)
                {
                    yield return BallAt(flag, 1f);
                    yield return Seconds(.1f);
                }

                break;
            case FellGiant giant:
                for (var tries = 0; tries < 8 && !giant.Falls; tries++)
                {
                    var side = Quaternion.Euler(0f, tries * 100f, 0f) * Vector3.forward;
                    yield return BallAt(giant.Foot + side * 14f, Settings.MaxScale);
                    yield return DriveTo(() => giant.Foot, () => giant.Falls || Flat(giant.Foot - (Vector3) Position) < 3.2f, 6f, "the giant pine");
                    yield return Seconds(1f);
                }

                break;
            case Collect collect:
                foreach (var spot in collect.Spots)
                {
                    yield return BallAt(spot, 1f);
                    yield return Seconds(.1f);
                }

                break;
            case Listen listen:
                yield return BallAt(listen.Spot + Vector3.right * 20f, 1f);
                yield return DriveTo(() => listen.Spot, () => listen.IsFound, 8f, "what sings", false);
                break;
            case BigRace race:
                for (var tries = 0; tries < 3 && Quest("race").Current == race; tries++)
                {
                    yield return BallAt(race.Start + Vector3.left * 4f, Settings.MaxScale);
                    yield return PressUse();
                    yield return WaitFor(() => race.IsOn, 8f, "the race to start");
                    yield return DriveTo(() => race.Ahead, () => !race.IsOn, 140f, "the end of the race");
                    yield return WaitFor(() => race.IsWaiting, 10f, "the race to be over");
                    Debug.Log($"TEST race {tries}: {race.Result}");
                    yield return Seconds(.2f);
                }

                break;
            case StayUp:
                yield return BecomeBall();
                MoveBall(Position + new float3(0f, 24f, 0f), default, 1f);
                yield return Glide(() => Position, () => Story.Instance.Quests.All(q => q.Current != step), 8f, "stay in the air");
                break;
            case RideWarmAir ride:
                yield return BallAt(ride.Hearth, 1f, 7f);
                yield return Glide(() => ride.Hearth + Vector3.up * 60f, () => Story.Instance.Quests.All(q => q.Current != step), 20f,
                    "ride the warm air");
                break;
            case FlyThrough fly:
                // From the top of the mountain and all the way, without touching the ground.
                yield return BecomeBall();
                MoveBall(new float3(150f, 75.5f, -128f), new float3(-8f, 3f, 5f), 1f);
                for (var i = 0; i < fly.Hoops.Length; i++)
                {
                    var number = i;
                    yield return Glide(() => fly.Hoops[number], () => !fly.IsLeft(number), 12f, $"hoop {i}");
                    Debug.Log($"TEST hoop {i} at {Position}");
                }

                break;
            case FillPot:
                yield return StandAt(Pot.Instance.transform.position + Vector3.up * 1.5f);
                yield return PressUse();
                break;
        }
    }

    /// Below the kite. Lets go of the key for a moment whenever they are too high.
    private static IEnumerator Glide(Func<Vector3> place, Func<bool> arrived, float seconds, string what)
    {
        for (var end = Time.time + seconds; !arrived();)
        {
            if (Time.time > end) Assert.Fail($"Couldn't fly to {what} in {seconds} s. Stopped at {Position}, {place()} is the goal");
            var way = place() - (Vector3) Position;
            var time = Flat(way) / 12f;
            Press((ref PlayerInput i) =>
            {
                i.Move = (Vector2) Vector2.ClampMagnitude(new Vector2(way.x, way.z), 1f);
                i.Jump = way.y > -1.9f * time - 1f;
            });
            yield return null;
        }

        LetGo();
    }

    private static float Flat(Vector3 way) => new Vector2(way.x, way.z).magnitude;

    private static IslandView IslandOf(Step step) => step switch
    {
        PutOutFires fires => fires.Island,
        PlantTrees trees => trees.Island,
        _ => null
    };

    private static IEnumerator PutOut(IslandView island)
    {
        foreach (var tree in island.trees.ToArray())
        {
            yield return EnterZone(tree.Entity, 2f);
            yield return WaitFor(() => Entities.GetComponentData<AfterTheFire.DeadTree>(tree.Entity).State ==
                                       DeadTreeState.Dead, 1f, $"{tree.name} on {island.name} to go out");
            yield return Seconds(.4f);
        }
    }

    private static IEnumerator Plant(IslandView island)
    {
        var cones = island.State.TreesNeeded - island.State.TreesPlanted;
        Give((ref Items i) => i.PineCones = cones);
        yield return StandAt(GroundBeside(island.npc.transform));
        for (var i = 0; i < cones; i++)
        {
            Press((ref PlayerInput input) => input.UsePressed = true);
            yield return Seconds(.1f);
        }

        Assert.AreEqual(0, GameWorld.GetPlayer<Items>().PineCones, $"All cones should be planted on {island.name}");
        yield return WaitFor(() => island.successObjects.activeSelf, 3f, $"{island.name} to turn green");
    }

    /// Dives from an ordinary jump, or digs when that has not been learned yet.
    private static IEnumerator Dig(DigUp dig)
    {
        if (!Story.Instance.CanDive)
        {
            yield return BallAt(dig.Spot, 1f);
            Press((ref PlayerInput i) => i.Dig = true);
            yield return Seconds(2.5f);
            LetGo();
            yield break;
        }

        yield return BallAt(dig.Spot, Settings.MaxScale);
        Press((ref PlayerInput i) => i.JumpPressed = i.Jump = true);
        yield return Seconds(.45f);
        Press((ref PlayerInput i) => i.SwitchModePressed = true);
        yield return Seconds(.8f);
    }

    /// Leaves a full ball of snow somewhere.
    private static IEnumerator PileUp(Vector3 place, float seconds = 1.6f)
    {
        yield return BallAt(place, Settings.MaxScale);
        Press((ref PlayerInput i) => i.Release = 1f);
        yield return Seconds(seconds);
        LetGo();
        yield return Seconds(.3f);
    }

    /// Goes back and forth over the hole while laying snow, like a player.
    private static IEnumerator Fill(FillHole hole)
    {
        var loads = 0;
        while (Quest("carpenter").Current == hole)
        {
            Assert.Less(loads++, 9, $"Nine full balls should be enough for the hole. Filled {hole.Progress}");
            yield return PileUp(hole.Middle, .8f);
            for (var way = 0; way < 2 && Quest("carpenter").Current == hole; way++)
            {
                var to = hole.Middle + hole.Along * (way % 2 == 0 ? 4f : -4f);
                var end = Time.time + 3f;
                while (Flat(to - (Vector3) Position) > 1f && Time.time < end && Quest("carpenter").Current == hole)
                {
                    var direction = (to - (Vector3) Position).normalized;
                    Press((ref PlayerInput i) =>
                    {
                        i.Move = new float2(direction.x, direction.z);
                        i.Release = Flat(hole.Middle - (Vector3) Position) < 3.2f ? 1f : 0f;
                    });
                    yield return null;
                }
            }

            LetGo();
        }

        Debug.Log($"TEST the hole took {loads} loads");
    }

    private static Entity RipeTree()
    {
        var goal = GreenTrees.Nearest(Position)!.Value;
        using var all = Entities.CreateEntityQuery(typeof(AfterTheFire.WildTree), typeof(LocalTransform)).ToEntityArray(Allocator.Temp);
        return all.OrderBy(tree => Flat((Vector3) Entities.GetComponentData<LocalTransform>(tree).Position - goal)).First();
    }

    /// Piles up snow in front of the hoop, rolls up the pile and jumps from the top.
    private static IEnumerator Leap(Vector3 hoop, Func<bool> done)
    {
        for (var loads = 1; loads <= 8 && !done(); loads++)
        {
            var pile = hoop + Vector3.back * 7f;
            yield return BallAt(pile + Vector3.back * (loads % 3) * 1.5f, Settings.MaxScale);
            Press((ref PlayerInput i) => i.Release = 1f);
            yield return Seconds(2.6f);
            LetGo();
            for (var early = 0f; early <= 3f && !done(); early += 1.5f)
            {
                yield return BallAt(pile + Vector3.back * 20f, 1.6f);
                Press((ref PlayerInput i) =>
                {
                    i.Move = new float2(0f, 1f);
                    i.Sprint = true;
                });
                var end = Time.time + 4f;
                while (Position.z < pile.z - early && Time.time < end) yield return null;
                Press((ref PlayerInput i) => i.JumpPressed = i.Jump = true);
                var best = Position.y;
                for (var t = 0f; t < 1.4f && !done(); t += Time.deltaTime)
                {
                    best = Mathf.Max(best, Position.y);
                    yield return null;
                }

                Debug.Log($"TEST leap with {loads} loads, {early} m early reached {best:0.0} of {hoop.y:0.0}");
                LetGo();
            }
        }
    }

    private static IEnumerator Throw(Vector3 target)
    {
        var from = target + new Vector3(0f, 0f, -11f);
        yield return BallAt(from, 1.8f);
        for (var tries = 0; tries < 3; tries++)
        {
            var aim = target - (Vector3) Position;
            Press((ref PlayerInput i) =>
            {
                i.Move = math.normalize(new float2(aim.x, aim.z)) * .2f;
                i.UsePressed = true;
            });
            yield return Seconds(.3f);
        }

        LetGo();
        yield return Seconds(.8f);
    }
}
