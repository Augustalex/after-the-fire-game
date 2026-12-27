using System;
using System.Collections;
using System.Linq;
using AfterTheFire;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using PlayerInput = AfterTheFire.PlayerInput;
using WildTreeData = AfterTheFire.WildTree;
using Items = AfterTheFire.Inventory;
using static PlayBot;

/// Plays the main scene and checks how the ball, the snow and the trees behave.
public class GameplayTests
{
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
    public IEnumerator BodyStaysOnTheGroundWhileItCurlsUpAndUnfolds()
    {
        var body = UnityEngine.Object.FindFirstObjectByType<PlayerModeController>().hogRoot.GetComponent<HogBody>();
        yield return BecomeBall();
        yield return WaitFor(() => body.Amount == 1f, .5f, "the body to curl up");
        MoveBall(OnSnow() + math.up(), default, 1.5f);
        yield return Seconds(1.5f);

        Press((ref PlayerInput i) => i.SwitchModePressed = true);
        yield return WaitFor(() => GameWorld.GetPlayer<Player>().Mode == PlayerMode.Walking, 1f, "the ball to unroll");
        yield return WaitFor(() => body.Amount == 0f, 1f, "the body to unfold");
        yield return Seconds(.5f);
        var feet = (Vector3) Position;
        Assert.Less((body.transform.position - feet).magnitude, .1f, "The body should stand where the hedgehog is");
        Assert.Greater(body.transform.up.y, .999f, "The body should stand upright");
        Assert.Greater(feet.y, GameWorld.Snow.HeightAt(Position.xz) - .1f, "The heap should be below the feet");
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

    /// The logs used to fly far away, and the tree was gone in an instant.
    [UnityTest]
    public IEnumerator FelledTreeFallsOverAndItsLogsStayThere()
    {
        yield return BecomeBall();

        // Island 4 is the mountain, where logs would roll down the furthest.
        var trees = UnityEngine.Object.FindObjectsByType<global::Island>().Where(i => i.name is "Island_1" or "Island_4")
            .SelectMany(i => i.trees.Take(3)).Select(t => t.Entity).ToArray();
        foreach (var tree in trees)
        {
            Entities.SetComponentData(tree, With(Entities.GetComponentData<AfterTheFire.DeadTree>(tree),
                (ref AfterTheFire.DeadTree t) => t.State = DeadTreeState.Dead));
            Vector3 foot = Entities.GetComponentData<LocalTransform>(tree).Position;
            yield return HitWith(tree, 2f);
            Assert.IsTrue(Entities.Exists(tree), "The tree should take its time to fall");
            MoveBall(new float3(0f, 60f, 0f), default, 1f);
            yield return WaitFor(() => Count<Item>() > 0, 5f, "the tree to break into logs");
            yield return Seconds(3f);
            var logs = Entities.CreateEntityQuery(typeof(Item), typeof(LocalTransform))
                .ToComponentDataArray<LocalTransform>(Allocator.Temp).ToArray();
            Assert.AreEqual(3, logs.Length);
            foreach (var log in logs)
                Assert.Less(Vector3.Distance(foot, log.Position), 8f, "The logs should lie where the tree fell");
            yield return CollectAll();
        }
    }

    [UnityTest]
    public IEnumerator SnowKeepsTheTrailOfTheBall()
    {
        yield return BecomeBall();
        Press((ref PlayerInput i) => i.Move = new float2(0f, -1f));
        yield return Seconds(4f);
        var deepest = 0f;
        var field = GameWorld.Snow;
        foreach (var tile in field.Touched)
            for (var z = 0; z < SnowField.CellsPerTile; z++)
            for (var x = 0; x < SnowField.CellsPerTile; x++)
            {
                var i = SnowField.Index(tile * SnowField.CellsPerTile + new int2(x, z));
                deepest = math.max(deepest, field.Base[i] - field.Height[i]);
            }

        Assert.Greater(deepest, .1f, "The ball should have pressed a trail into the snow");
        Assert.AreEqual(17 * 17, World.DefaultGameObjectInjectionWorld
            .GetExistingSystemManaged<WorldStreamingSystem>().LoadedTiles, 60, "Tiles far away should be unloaded");
    }

    /// Out on the ice there is nobody, only a storm that gets worse the farther out one goes.
    [UnityTest, Timeout(300000)]
    public IEnumerator IcelandsAreEmptyAndTheStormSendsKotteHome()
    {
        yield return Finish("home", 2);
        yield return WaitFor(() => !Story.Instance.InScene, 60f, "the scene to end");
        yield return BecomeBall();
        var storm = Story.Instance.Storm;
        MoveBall(new float3(0f, 4f, -(SnowMath.SnowEnds - 20f)), default, 1f);
        yield return Seconds(1f);
        Assert.AreEqual(0f, storm.Strength, "There should be no storm where there is snow");

        void Go(float z) => Press((ref PlayerInput i) => (i.Move, i.Sprint) = (new float2(0f, z), true));
        Go(-1f);
        yield return WaitFor(() => storm.Strength > .5f, 25f, "the storm to grow");
        Assert.IsFalse(Story.Instance.InScene, "There should be time to turn around");
        foreach (var type in new ComponentType[] {typeof(IslandContent), typeof(WildNpcBody), typeof(WildTreeData)})
        {
            using var places = Entities.CreateEntityQuery(type, typeof(LocalTransform)).ToComponentDataArray<LocalTransform>(Allocator.Temp);
            foreach (var place in places)
                Assert.Less(math.length(place.Position.xz), SnowMath.SnowEnds + 10f, $"No {type} should be out on the ice");
        }

        Go(1f);
        yield return WaitFor(() => storm.Strength < .1f, 25f, "the storm to die down on the way back");

        Go(-1f);
        yield return WaitFor(() => Story.Instance.InScene, 40f, "the storm to hide everything");
        Assert.Greater(math.length(Position.xz), SnowMath.SnowEnds + 100f, "It should take a while to get lost");
        Press((ref PlayerInput i) => i = default);
        yield return WaitFor(() => !Story.Instance.InScene, 20f, "Kotte to wake up");
        yield return Seconds(.5f);
        Assert.Less(Vector3.Distance(Position, Cast.Maj.Body.transform.position), 5f, "Kotte should wake up beside Maj");
        Assert.AreEqual(PlayerMode.Walking, GameWorld.GetPlayer<Player>().Mode);
        Assert.IsFalse(GameWorld.GetPlayer<Player>().Busy, "Kotte should be free to go");
        Assert.AreEqual(0f, storm.Strength);
        Assert.AreEqual(0f, Ui.Curtain);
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
}
