using System.Collections;
using System.Linq;
using AfterTheFire;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using Items = AfterTheFire.Inventory;
using PlayerInput = AfterTheFire.PlayerInput;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;
using static PlayBot;

/// Plays with fingers on a screen that isn't there.
public class TouchTests
{
    private Touchscreen _screen;

    [UnitySetUp]
    public IEnumerator Play()
    {
        OpenGame(null);
        yield return new EnterPlayMode();
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        _screen = InputSystem.AddDevice<Touchscreen>();
        yield return WaitForStart();
        yield return Tap(new Vector2(Screen.width * .6f, Screen.height * .5f));
        Assert.IsTrue(TouchControls.IsUsed, "Touching the screen should bring out the controls");
        yield return WaitFor(() => TouchControls.IsShown, 5f, "the controls to show");
        yield return Seconds(.3f);
    }

    [UnityTearDown]
    public IEnumerator Stop()
    {
        if (_screen != null) InputSystem.RemoveDevice(_screen);
        CloseGame();
        yield return new ExitPlayMode();
    }

    [OneTimeTearDown]
    public void CleanUp() => ForgetSaveFolder();

    private void Touch(int finger, TouchPhase phase, Vector2 at) =>
        InputSystem.QueueStateEvent(_screen, new TouchState {touchId = finger, phase = phase, position = at});

    private IEnumerator Tap(Vector2 at)
    {
        Touch(9, TouchPhase.Began, at);
        yield return null;
        yield return null;
        Touch(9, TouchPhase.Ended, at);
        yield return null;
        yield return null;
    }

    private static Vector2 On(string part)
    {
        var box = Ui.Canvas.GetComponentsInChildren<RectTransform>().First(box => box.name == part);
        return RectTransformUtility.WorldToScreenPoint(null, box.TransformPoint(box.rect.center));
    }

    private static PlayerInput Input => GameWorld.GetPlayer<PlayerInput>();
    private static PlayerMode Mode => GameWorld.GetPlayer<Player>().Mode;

    [UnityTest]
    public IEnumerator ThumbsRollJumpDigAndLook()
    {
        var unit = Screen.width / Ui.Canvas.rect.width;
        var camera = Object.FindFirstObjectByType<SnowCamera>();
        yield return Tap(On("USE"));
        yield return WaitFor(() => Mode == PlayerMode.Ball, 1f, "the hedgehog to roll up");
        MoveBall(OnSnow() + math.up(), default, 1.5f);
        yield return Seconds(1.5f);

        // The left thumb steers, wherever it lands.
        var from = Position;
        var left = new Vector2(Screen.width * .2f, Screen.height * .3f);
        // It may push before the game has even noticed it, when a picture takes long.
        Touch(1, TouchPhase.Began, left);
        Touch(1, TouchPhase.Moved, left + Vector2.up * (23f * unit));
        yield return Seconds(1f);
        Assert.That(math.length(Input.Move), Is.InRange(.15f, .4f), "Halfway out should be slow");
        Touch(1, TouchPhase.Moved, left + Vector2.up * (60f * unit));
        yield return Seconds(1f);
        Assert.Greater(math.length(Input.Move), .95f, "The stick should steer");
        Assert.IsFalse(Input.Sprint, "A bit past the edge is not on purpose");
        Assert.Greater(math.distance(from.xz, Position.xz), 3f, "The ball should roll");
        var speed = math.length(GameWorld.GetPlayer<Unity.Physics.PhysicsVelocity>().Linear.xz);
        Debug.Log($"TEST rolling by touch: {speed:0.0} m/s");
        Assert.Less(speed, 11.5f, "A thumb should not have to steer at full speed");
        Touch(1, TouchPhase.Moved, left + Vector2.up * (80f * unit));
        yield return Seconds(.2f);
        Assert.IsTrue(Input.Sprint, "Far out should be faster");

        // The right one presses and looks around meanwhile.
        Touch(2, TouchPhase.Began, On("DIG"));
        yield return Seconds(.2f);
        Assert.IsTrue(Input.Dig);
        Assert.IsTrue(Input.Sprint, "The other thumb should not let go");
        Touch(2, TouchPhase.Ended, On("DIG"));
        yield return Seconds(.1f);
        Assert.IsFalse(Input.Dig);
        Touch(1, TouchPhase.Ended, left);
        yield return Seconds(.1f);
        Assert.AreEqual(0f, math.length(Input.Move), "Lifting the thumb should let go of the stick");
        Assert.IsFalse(Input.Sprint);

        yield return Seconds(1f);
        var yaw = camera.Yaw;
        var right = new Vector2(Screen.width * .6f, Screen.height * .55f);
        Touch(3, TouchPhase.Began, right);
        yield return null;
        Touch(3, TouchPhase.Moved, right + Vector2.right * (60f * unit));
        yield return null;
        yield return null;
        Touch(3, TouchPhase.Ended, right + Vector2.right * (60f * unit));
        yield return null;
        Assert.AreEqual(25f, Mathf.DeltaAngle(yaw, camera.Yaw), 6f, "A swipe should turn the camera");

        yield return Seconds(1.5f);
        var height = Position.y;
        Touch(4, TouchPhase.Began, On("JUMP"));
        yield return Seconds(.3f);
        Assert.Greater(Position.y, height + .5f, "The ball should jump");
        Touch(4, TouchPhase.Ended, On("JUMP"));
        yield return Seconds(2f);
        yield return Tap(On("USE"));
        yield return WaitFor(() => Mode == PlayerMode.Walking, 1f, "the ball to unroll");
        Assert.IsFalse(Ui.Canvas.GetComponentsInChildren<RectTransform>().Any(box => box.name == "JUMP"), "There is nothing to jump with on foot");
    }

    [UnityTest]
    public IEnumerator ThumbsWalkUpToMajAndTalk()
    {
        var unit = Screen.width / Ui.Canvas.rect.width;
        var camera = Object.FindFirstObjectByType<SnowCamera>();
        var left = new Vector2(Screen.width * .2f, Screen.height * .3f);
        Vector3 Way() => Cast.Maj.Body.transform.position - (Vector3) Position;
        Touch(1, TouchPhase.Began, left);
        yield return null;
        for (var end = Time.time + 6f; new Vector2(Way().x, Way().z).magnitude > 1.9f;)
        {
            Assert.Less(Time.time, end, "The thumb should get Kotte to Maj");
            var way = Quaternion.Euler(0f, -camera.Yaw, 0f) * Way();
            Touch(1, TouchPhase.Moved, left + new Vector2(way.x, way.z).normalized * (36f * unit));
            yield return null;
        }

        Touch(1, TouchPhase.Ended, left);
        yield return Seconds(1f);
        if (Mode == PlayerMode.Ball) yield return Tap(On("USE"));
        yield return WaitFor(() => Story.Instance.Dialogue.IsOpen || Cast.Maj.HasMet, 2f, "the talk with Maj");
    }

    /// The camera often brings Kotte to somebody's side.
    [UnityTest]
    public IEnumerator PeopleTalkToWhoeverStandsBesideThem()
    {
        var maj = Cast.Maj.Body.transform;
        Assert.IsFalse(Cast.Maj.HasMet, "Maj should wait until Kotte comes");
        yield return BecomeBall();
        MoveBall(maj.position + maj.right * 1.6f - maj.forward * .3f + Vector3.up * .6f, default, Entities.GetComponentData<Ball>(GameWorld.Player).StartScale);
        yield return Seconds(1f);
        yield return Tap(On("USE"));
        yield return WaitFor(() => Story.Instance.Dialogue.IsOpen || Cast.Maj.HasMet, 2f, "the talk with Maj");
    }

    [UnityTest]
    public IEnumerator BookOpensTurnsAndClosesByTouch()
    {
        var journal = Story.Instance.Journal;
        var size = Ui.TextSize;
        yield return Tap(On("Pages"));
        Assert.IsTrue(journal.IsOpen, "The book should open");
        Assert.IsFalse(TouchControls.IsShown);
        yield return Tap(On("Cover"));
        Assert.IsTrue(journal.IsOpen);
        var tabs = Ui.Canvas.GetComponentsInChildren<RectTransform>().Where(box => box.name == "Tab").ToArray();
        yield return Tap(RectTransformUtility.WorldToScreenPoint(null, tabs[3].TransformPoint(new Vector3(tabs[3].rect.center.x, tabs[3].rect.yMax - 3f))));

        var text = journal.GetComponentsInChildren<TMPro.TMP_Text>(true).Concat(Ui.Canvas.GetComponentsInChildren<TMPro.TMP_Text>())
            .First(t => t.text.Contains("Camera speed"));
        var link = text.textInfo.linkInfo[2];
        var letter = text.textInfo.characterInfo[link.linkTextfirstCharacterIndex + 5];
        yield return Tap(RectTransformUtility.WorldToScreenPoint(null, text.transform.TransformPoint((letter.bottomLeft + letter.topRight) * .5f)));
        Assert.AreEqual((size + 1) % 3, Ui.TextSize, "A tap should change the size of the text");
        Ui.TextSize = size;
        yield return null;

        yield return Tap(new Vector2(3f, Screen.height * .5f));
        Assert.IsFalse(journal.IsOpen, "Touching beside the book should close it");
        yield return Seconds(.2f);
        Assert.IsTrue(TouchControls.IsShown);
    }

    [UnityTest]
    public IEnumerator ThrowPlantsAPineCone()
    {
        Assert.IsFalse(Object.FindObjectsByType<RectTransform>().Any(box => box.name == "THROW"), "There is nothing to throw yet");
        var island = Object.FindObjectsByType<global::Island>().First(i => i.name == "Island_1");
        var state = Entities.GetComponentData<AfterTheFire.Island>(island.Entity);
        state.State = IslandState.FertileSoil;
        Entities.SetComponentData(island.Entity, state);
        yield return StandAt(GroundBeside(island.npc.transform));
        Give((ref Items i) => i.PineCones = 2);
        yield return WaitFor(() => TouchControls.IsShown, 5f, "the controls to show");
        yield return Seconds(.3f);
        yield return Tap(On("THROW"));
        yield return WaitFor(() => GameWorld.GetPlayer<Items>().PineCones == 1, 2f, "a pine cone in the ground");
    }

    /// Curled up in the ball there would be nothing to see.
    [UnityTest]
    public IEnumerator PhotoOfKotteShowsKotteStanding()
    {
        yield return BecomeBall();
        yield return Seconds(1f);
        yield return Tap(On("Pages"));
        var tabs = Ui.Canvas.GetComponentsInChildren<RectTransform>().Where(box => box.name == "Tab").ToArray();
        yield return Tap(RectTransformUtility.WorldToScreenPoint(null, tabs[2].TransformPoint(new Vector3(tabs[2].rect.center.x, tabs[2].rect.yMax - 3f))));
        var film = (RenderTexture) Ui.Canvas.GetComponentsInChildren<UnityEngine.UI.RawImage>().First(picture => picture.name == "Film").texture;
        var photo = new Texture2D(film.width, film.height, TextureFormat.RGBA32, false);
        RenderTexture.active = film;
        photo.ReadPixels(new Rect(0f, 0f, film.width, film.height), 0, 0);
        RenderTexture.active = null;
        var spines = photo.GetPixels().Count(c => c.r > .2f && c.r > c.g * 1.8f);
        Object.DestroyImmediate(photo);
        Assert.Greater(spines, film.width * film.height / 60, "Kotte should be in the photo");
    }
}
