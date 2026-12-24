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
