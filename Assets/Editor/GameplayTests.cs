using System;
using System.Collections;
using System.Linq;
using AfterTheFire;
using NUnit.Framework;
using quests;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using BridgeQuestComponent = quests.BridgeQuestComponent;
using DeadTreeView = DeadTree;
using IslandView = Island;
using PlayerInput = AfterTheFire.PlayerInput;
using WildTreeData = AfterTheFire.WildTree;
using Items = AfterTheFire.Inventory;

/// Plays the main scene and checks each step of the game, from the first pine cone to the finished stew.
public class GameplayTests
{
    private static EntityManager Entities => GameWorld.Entities;

    [UnitySetUp]
    public IEnumerator Play()
    {
        LogAssert.ignoreFailingMessages = true;
        EditorSceneManager.OpenScene("Assets/Scenes/_Main.unity");
        UnityEngine.Object.FindFirstObjectByType<ProceduralLandscapeGenerator>().seed = 7;
        yield return new EnterPlayMode();
        Time.captureFramerate = 60;
        yield return WaitFor(() => GameWorld.IsAlive && !GameWorld.GetPlayer<Player>().InIntro, 8f, "the intro to end");
    }

    [UnityTearDown]
    public IEnumerator Stop()
    {
        Time.captureFramerate = 0;
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator HedgehogStandsOnTheIslandThenRollsAway()
    {
        Assert.AreEqual(PlayerMode.Walking, GameWorld.GetPlayer<Player>().Mode);
        yield return Seconds(1f);
        var standing = GameWorld.GetPlayer<Hog>();
        Assert.IsTrue(standing.Grounded, "The hedgehog should stand on the ground");

        Press((ref PlayerInput i) => i.Move = new float2(0f, -1f));
        yield return WaitFor(() => GameWorld.GetPlayer<Player>().Mode == PlayerMode.Ball, 1f, "the hedgehog to roll up");
        yield return Seconds(3f);
        Assert.Greater(math.distance(standing.Position, Position), 10f, "The ball should have rolled away");

        Press((ref PlayerInput i) => i.Move = default);
        yield return Seconds(1.5f);
        Press((ref PlayerInput i) => i.SwitchModePressed = true);
        yield return WaitFor(() => GameWorld.GetPlayer<Player>().Mode == PlayerMode.Walking, 1f, "the ball to unroll");
        yield return Seconds(1f);
        Assert.Greater(Position.y, -5f, "The hedgehog should not fall through the snow");
    }

    [UnityTest]
    public IEnumerator BigSnowballShakesAPineConeOutOfATree()
    {
        yield return BecomeBall();
        yield return WaitFor(() => Count<WildTreeData>() > 3, 5f, "trees to be planted");
        var tree = First<WildTreeData>();
        yield return HitWith(tree, 2f);
        yield return WaitFor(() => Count<Item>() > 0, 4f, "a pine cone to drop");
        yield return Seconds(2f);

        yield return CollectAll();
        Assert.AreEqual(1, GameWorld.GetPlayer<Items>().PineCones);
    }

    [UnityTest]
    public IEnumerator SmallSnowballDoesNotShakeTheTree()
    {
        yield return BecomeBall();
        yield return WaitFor(() => Count<WildTreeData>() > 3, 5f, "trees to be planted");
        yield return HitWith(First<WildTreeData>(), .5f);
        yield return Seconds(2f);
        Assert.AreEqual(0, Count<Item>());
    }

    [UnityTest]
    public IEnumerator SnowKeepsTheTrailOfTheBall()
    {
        yield return BecomeBall();
        Press((ref PlayerInput i) => i.Move = new float2(0f, -1f));
        yield return Seconds(4f);
        var deepest = 0f;
        using var query = Entities.CreateEntityQuery(typeof(SnowHeight), typeof(SnowOriginalHeight));
        using var tiles = query.ToEntityArray(Allocator.Temp);
        foreach (var tile in tiles)
        {
            var now = Entities.GetBuffer<SnowHeight>(tile, true).Reinterpret<float>();
            var before = Entities.GetBuffer<SnowOriginalHeight>(tile, true).Reinterpret<float>();
            for (var i = 0; i < now.Length; i++) deepest = math.max(deepest, before[i] - now[i]);
        }

        Assert.Greater(deepest, .1f, "The ball should have pressed a trail into the snow");
        Assert.AreEqual(17 * 17, World.DefaultGameObjectInjectionWorld
            .GetExistingSystemManaged<WorldStreamingSystem>().LoadedTiles, 60, "Tiles far away should be unloaded");
    }

    [UnityTest]
    public IEnumerator OnlyAFastBallSpraysSnow()
    {
        yield return BecomeBall();
        var spray = UnityEngine.Object.FindFirstObjectByType<PlayerBallEffects>().snowParticles;
        MoveBall(OnSnow(), default, 1f);
        yield return Seconds(1f);
        spray.Clear();
        yield return Seconds(.3f);
        Assert.AreEqual(0, spray.particleCount, "A slow ball should not spray snow");

        GameWorld.SetPlayer(new PhysicsVelocity {Linear = new float3(15f, 0f, 0f)});
        yield return Seconds(.4f);
        Assert.Greater(spray.particleCount, 0, "A fast ball should spray snow");
    }

    [UnityTest, Timeout(170000)]
    public IEnumerator WholeQuestChainCanBeFinished()
    {
        var game = GameManager.Instance;
        yield return BecomeBall();
        foreach (var island in UnityEngine.Object.FindObjectsByType<IslandView>().OrderBy(i => i.name))
        {
            yield return PutOutFires(island);
            yield return Regrow(island);
            yield return TalkTo(island.npc.transform);
            yield return WaitFor(() => island.npc.GetNumberOfCompletedQuests() == 1, 2f, $"the reward from {island.name}");
            // The beetle arrives when its animation ends. Without a Game view the animation can't be relied on.
            GameWorld.SetPlayer(With(GameWorld.GetPlayer<Items>(), (ref Items i) => i.Beetles = 0));
            Debug.Log($"TEST {island.name} finished");
        }

        Assert.IsTrue(game.Quest1AllBeetlesCollected, "All four islands should count as completed");
        Assert.IsTrue(game.partyMode.activeSelf, "The party should have started");

        yield return BuildBridge();

        GameWorld.SetPlayer(With(GameWorld.GetPlayer<Items>(), (ref Items i) => i.Beetles = 4));
        yield return TalkTo(UnityEngine.Object.FindFirstObjectByType<Pot>().transform);
        yield return WaitFor(() => game.Quest1Completed, 8f, "the stew to be finished");
    }

    private static IEnumerator PutOutFires(IslandView island)
    {
        foreach (var tree in island.trees.ToArray())
        {
            yield return EnterZone(tree.Entity, 2f);
            yield return WaitFor(() => Entities.GetComponentData<AfterTheFire.DeadTree>(tree.Entity).State ==
                                       DeadTreeState.Dead, 1f, $"{tree.name} on {island.name} to go out");
            yield return Seconds(1f);
        }

        Assert.AreEqual(IslandState.FertileSoil, State(island), $"{island.name} should be fertile");
    }

    private static IEnumerator Regrow(IslandView island)
    {
        var cones = island.npc.numberOfConesToFetch;
        GameWorld.SetPlayer(With(GameWorld.GetPlayer<Items>(), (ref Items i) => i.PineCones = cones));
        yield return StandAt(GroundBeside(island.npc.transform));
        for (var i = 0; i < cones; i++)
        {
            Press((ref PlayerInput input) => input.UsePressed = true);
            yield return Seconds(.1f);
        }

        Assert.AreEqual(0, GameWorld.GetPlayer<Items>().PineCones, $"All cones should be planted on {island.name}");
        yield return WaitFor(() => island.successObjects.activeSelf, 3f, $"{island.name} to turn green");
    }

    private static IEnumerator BuildBridge()
    {
        yield return BecomeBall();
        var tree = UnityEngine.Object.FindObjectsByType<DeadTreeView>().First();
        yield return EnterZone(tree.Entity, .5f);
        yield return WaitFor(() => Count<Item>() >= 3, 4f, "a felled tree to drop three logs");
        yield return Seconds(2f);
        yield return CollectAll();
        Assert.AreEqual(3, GameWorld.GetPlayer<Items>().Logs, "The logs should be collected");
        yield return WaitFor(() => !tree, 2f, "the felled tree to disappear");

        var quest = UnityEngine.Object.FindFirstObjectByType<BridgeQuestComponent>();
        GameWorld.SetPlayer(With(GameWorld.GetPlayer<Items>(), (ref Items i) => i.Logs = quest.woodNeeded));
        yield return TalkTo(quest.transform);
        yield return WaitFor(quest.Completed, 2f, "the bridge quest to accept the logs");

        yield return TalkTo(UnityEngine.Object.FindFirstObjectByType<BridgeSign>().transform);
        var bridge = UnityEngine.Object.FindFirstObjectByType<Bridge>();
        yield return WaitFor(() => bridge.bridgeToggle.activeSelf, 2f, "the bridge to be built");
    }

    // ---- Helpers --------------------------------------------------------------------------------

    private delegate void Edit<T>(ref T value);

    private static float3 Position => GameWorld.GetPlayer<LocalTransform>().Position;
    private static IslandState State(IslandView island) =>
        Entities.GetComponentData<AfterTheFire.Island>(island.Entity).State;

    private static T With<T>(T value, Edit<T> edit)
    {
        edit(ref value);
        return value;
    }

    private static void Press(Edit<PlayerInput> edit) => GameWorld.SetPlayer(With(GameWorld.GetPlayer<PlayerInput>(), edit));

    private static int Count<T>() => Entities.CreateEntityQuery(typeof(T), typeof(LocalTransform)).CalculateEntityCount();

    private static Entity First<T>()
    {
        using var all = Entities.CreateEntityQuery(typeof(T), typeof(LocalTransform)).ToEntityArray(Allocator.Temp);
        return all[0];
    }

    private static IEnumerator Seconds(float seconds)
    {
        var end = Time.time + seconds;
        while (Time.time < end) yield return null;
    }

    private static IEnumerator WaitFor(Func<bool> condition, float seconds, string what)
    {
        var end = Time.time + seconds;
        while (!condition())
        {
            if (Time.time > end) Assert.Fail($"Waited {seconds} s for {what}");
            yield return null;
        }
    }

    private static IEnumerator BecomeBall()
    {
        if (GameWorld.GetPlayer<Player>().Mode == PlayerMode.Ball) yield break;
        Press((ref PlayerInput i) => i.SprintPressed = true);
        yield return WaitFor(() => GameWorld.GetPlayer<Player>().Mode == PlayerMode.Ball, 1f, "the hedgehog to roll up");
    }

    private static void MoveBall(float3 position, float3 velocity, float scale)
    {
        GameWorld.SetPlayer(LocalTransform.FromPositionRotationScale(position, quaternion.identity, scale));
        GameWorld.SetPlayer(new PhysicsVelocity {Linear = velocity});
        GameWorld.SetPlayer(With(GameWorld.GetPlayer<Ball>(), (ref Ball b) =>
        {
            b.StunTime = 0f;
            b.Growth = BallGrowSystem.Progress(scale, b.StartScale);
        }));
    }

    private static IEnumerator HitWith(Entity target, float scale)
    {
        var position = Entities.GetComponentData<LocalTransform>(target).Position;
        MoveBall(position + new float3(2.5f, 1.5f, 0f), new float3(-15f, 0f, 0f), scale);
        yield return Seconds(.5f);
    }

    /// Moves the ball far away first, so that entering counts as a new visit.
    private static IEnumerator EnterZone(Entity entity, float scale)
    {
        yield return BecomeBall();
        MoveBall(new float3(0f, 60f, 0f), default, scale);
        yield return Seconds(.1f);
        MoveBall(Entities.GetComponentData<Zone>(entity).Center, default, scale);
        yield return Seconds(.1f);
    }

    private static IEnumerator StandAt(Vector3 position)
    {
        if (GameWorld.GetPlayer<Player>().Mode == PlayerMode.Ball)
        {
            Press((ref PlayerInput i) => i.Move = default);
            GameWorld.SetPlayer(With(GameWorld.GetPlayer<Ground>(), (ref Ground g) => g.Touching = true));
            Press((ref PlayerInput i) => i.SwitchModePressed = true);
            yield return WaitFor(() => GameWorld.GetPlayer<Player>().Mode == PlayerMode.Walking, 1f, "the ball to unroll");
        }

        GameWorld.SetPlayer(With(GameWorld.GetPlayer<Hog>(), (ref Hog h) =>
        {
            h.Position = position;
            h.VerticalSpeed = 0f;
        }));
        yield return Seconds(1f);
    }

    /// Just above the snow, away from the islands and in line with the start.
    private static float3 OnSnow()
    {
        var physics = Entities.CreateEntityQuery(typeof(PhysicsWorldSingleton)).GetSingleton<PhysicsWorldSingleton>();
        var above = new float3(Position.x, 60f, Position.z - 45f);
        Assert.IsTrue(physics.CastRay(new RaycastInput {Start = above, End = above - new float3(0f, 80f, 0f),
            Filter = Layers.Query(Layers.Terrain)}, out var hit), "There should be snow around the start");
        return hit.Position + new float3(0f, .6f, 0f);
    }

    /// A spot on the island itself. On top of the NPC doesn't count as standing on the island.
    private static Vector3 GroundBeside(Transform npc)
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

    private static IEnumerator TalkTo(Transform someone)
    {
        yield return StandAt(new Vector3(0f, 80f, 0f));
        yield return StandAt(someone.position + Vector3.up);
    }

    private static IEnumerator CollectAll()
    {
        for (var tries = 0; tries < 20 && Count<Item>() > 0; tries++)
        {
            MoveBall(Entities.GetComponentData<LocalTransform>(First<Item>()).Position + new float3(0f, .8f, 0f),
                new float3(0f, -3f, 0f), .5f);
            yield return Seconds(.4f);
        }
    }
}
