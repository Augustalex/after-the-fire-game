using System;
using System.Collections.Generic;
using System.Linq;
using AfterTheFire;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.UI;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

/// Plays the game with the thumbs: a stick wherever the left one lands, buttons for the right one, and a swipe anywhere
/// else to look around. Everything is drawn like the rest of the interface, and is only there for those who touch.
[DefaultExecutionOrder(-60)]
public class TouchControls : MonoBehaviour
{
    // The stick is about a centimetre from the middle to the edge on a phone. Pushing it well past the edge makes the ball go
    // faster, and that has to be on purpose.
    private const float Reach = 46f;
    private const float FarOut = 1.6f;
    private const float NoLongerFarOut = 1.3f;
    private const float Leash = 1.9f;
    private const float DeadZone = .1f;

    /// Small pushes are for steering with care.
    private const float Gentle = 1.5f;

    /// A thumb is less exact than a keyboard or a gamepad, so the ball rolls slower for those who touch.
    private const float Calm = .72f;
    private const float CalmSprint = .84f;
    private const float StickZone = .42f;

    /// A thumb on a button only looks around once it has moved this far.
    private const float Slack = 12f;

    /// Fingers land a bit beside what they aim at.
    private const float Sloppy = 7f;

    /// Whoever was still pressing a button when the picture changed didn't mean to turn the page.
    private const float SettleTime = .25f;

    private static readonly Color Resting = new(1f, 1f, 1f, .82f);

    /// The player holds a screen in their hands, and not a keyboard or a gamepad.
    public static bool IsUsed { get; private set; }

    /// How fast the ball rolls and sprints, compared to other ways of playing. Races go by it too.
    public static float2 Pace => IsUsed ? new float2(Calm, CalmSprint) : 1f;

    /// Looking through the telescope: only the stick and the hand are needed.
    public static bool Telescope { get; set; }

    /// Up is away from the camera. Its length is at most 1.
    public static Vector2 Stick { get; private set; }

    /// How far the fingers that look around have moved in this frame, on the canvas.
    public static Vector2 Swipe { get; private set; }

    public static bool UsePressed { get; private set; }
    public static bool NotePressed { get; private set; }

    /// Goes on: with the hand while playing, and anywhere on the screen when there is nothing else to touch.
    public static bool Confirmed { get; private set; }

    /// Where a finger has just landed, on the screen.
    public static Vector2? Landed { get; private set; }
    public static bool IsTouching { get; private set; }

    public static bool IsShown
    {
        get
        {
            var story = Story.Instance;
            return IsUsed && story && story.IsReady && GameWorld.IsAlive && !story.Dialogue.IsOpen && !story.Journal.IsOpen &&
                   (Telescope || !story.InScene && !story.HasShows);
        }
    }

    /// Room at the lower corners that the thumbs need, without what the shape of the screen takes.
    public const float LeftRoom = 122f;
    public const float RightRoom = 176f;
    public const float RoomAbove = 138f;

    private enum Role
    {
        Steer,
        Look,
        Press,
        Nothing
    }

    private class Finger
    {
        public Role Role;
        public Button Button;
        public Vector2 From;
        public Vector2 At;
        public bool Swipes;
    }

    private class Button
    {
        public RectTransform Box;
        public RawImage Face;
        public Vector2 Spot;
        public float Size;
        public Action<bool> Act;
        public Func<bool> Fits;
        public int Fingers;
    }

    private readonly Dictionary<int, Finger> _fingers = new();
    private readonly List<Button> _buttons = new();
    private PlayerInputMediator _player;
    private GameObject _root;
    private RectTransform _ring;
    private RectTransform _knob;
    private RawImage _ringPicture;
    private RectTransform _book;
    private Vector2 _middle;
    private bool _fast;
    private float _hiddenAt;

    // ---- Setup ----------------------------------------------------------------------------------

    public void Build(Transform canvas)
    {
        _player = FindFirstObjectByType<PlayerInputMediator>();
        _root = Ui.Box("Touch", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject;
        _ringPicture = AddDisc("Ring", (int) (Reach * 2f), Color.clear, Ui.Snow, out _ring);
        AddDisc("Knob", 30, Ui.Cream, Ui.Ink, out _knob);

        Add("USE", 48, new Vector2(40f, 104f), () => true, down =>
        {
            if (!down) return;
            UsePressed = true;
            _player.SwitchMode();
        }, "....oo......", "..o.oo.oo...", "..oooo.oo.o.", "..ooooooooo.", "..ooooooooo.", "o.ooooooooo.", "ooooooooooo.", ".ooooooooo..", "..oooooooo..", "...oooooo...");
        Add("JUMP", 58, new Vector2(42f, 42f), IsBall, down => _player.Jump(down),
            ".....oo.....", "....oooo....", "...oooooo...", "..oooooooo..", ".....oo.....", ".....oo.....", ".....oo.....", ".....oo.....");
        Add("DIG", 46, new Vector2(100f, 30f), IsBall, down => _player.Dig(down),
            ".....oo.....", ".....oo.....", "...oooooo...", "....oooo....", ".....oo.....", "oo........oo", ".ooo....ooo.", "...oooooo...");
        Add("BUILD", 46, new Vector2(94f, 82f), IsBall, down => _player.Release(down ? 1f : 0f),
            ".....oo.....", "....oooo....", "....oooo....", "...oooooo...", "..oooooooo..", ".oooooooooo.", "oooooooooooo");
        Add("THROW", 44, new Vector2(150f, 56f), CanThrow, down =>
        {
            if (down) _player.Use();
        }, "........ooo.", "ooo....ooooo", ".......ooooo", "..oooo.ooooo", "........ooo.");
        _book = Ui.Box("Book", _root.transform, Vector2.one, Vector2.one, Vector2.zero, new Vector2(34f, 30f));
        Paper.Add(_book, Ui.Cream, 77);
        var pages = Ui.Picture("Pages", _book, Vector2.one * .5f, Vector2.zero, new Vector2(17f, 12f), Ui.Draw(
            ".oooooo...oooooo.", "o......o.o......o", "o......ooo......o", "o.oooo..o..oooo.o", "o.......o.......o", "o.oooo..o..oooo.o",
            "o.......o.......o", "o.oooo..o..oooo.o", "o.......o.......o", "oooooo..o..oooooo", "......oo.oo......", "........o........"));
        pages.rectTransform.pivot = Vector2.one * .5f;
        _root.SetActive(false);
        EnhancedTouchSupport.Enable();
        (IsUsed, Telescope) = (Application.isMobilePlatform, false);
        Forget();
    }

    private void OnDestroy()
    {
        EnhancedTouchSupport.Disable();
        (IsUsed, Telescope) = (false, false);
        Forget();
    }

    private static void Forget()
    {
        (Stick, Swipe, Landed) = (Vector2.zero, Vector2.zero, null);
        UsePressed = NotePressed = Confirmed = IsTouching = false;
    }

    private static bool IsBall() => !Telescope && GameWorld.GetPlayer<Player>().Mode == PlayerMode.Ball;

    private static bool CanThrow() => !Telescope &&
        (GameWorld.GetPlayer<AfterTheFire.Inventory>().PineCones > 0 || IsBall() && Story.Instance.CanThrow);

    private void Add(string name, int size, Vector2 spot, Func<bool> fits, Action<bool> act, params string[] icon)
    {
        var face = AddDisc(name, size, Ui.Cream, Ui.Ink, out var box);
        var picture = Ui.Picture("Icon", box, Vector2.one * .5f, new Vector2(0f, 6f), new Vector2(icon[0].Length, icon.Length), Ui.Draw(icon));
        picture.rectTransform.pivot = Vector2.one * .5f;
        var text = Ui.Text("Name", box, Vector2.zero, Vector2.one, new Vector2(0f, -9f), Vector2.zero, Ui.Red, TMPro.TextAlignmentOptions.Center);
        text.text = name;
        _buttons.Add(new Button {Box = box, Face = face, Spot = spot, Size = size, Act = act, Fits = fits});
    }

    private RawImage AddDisc(string name, int size, Color fill, Color edge, out RectTransform box)
    {
        var picture = Ui.Picture(name, _root.transform, Vector2.zero, Vector2.zero, Vector2.one * size, Disc(size, fill, edge));
        picture.color = Resting;
        box = picture.rectTransform;
        box.pivot = Vector2.one * .5f;
        return picture;
    }

    private static Texture2D Disc(int size, Color fill, Color edge)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) {filterMode = FilterMode.Point};
        var pixels = new Color[size * size];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var far = new Vector2(x + .5f - size * .5f, y + .5f - size * .5f).magnitude;
            pixels[y * size + x] = far > size * .5f ? Color.clear : far > size * .5f - 1.5f ? edge : fill;
        }

        texture.SetPixels(pixels);
        texture.Apply();
        return texture;
    }

    // ---- Every frame ----------------------------------------------------------------------------

    private void Update()
    {
        Forget();
        var touches = Touch.activeTouches;
        NoticeWhatIsUsed(touches.Count > 0);
        if (GameWorld.IsAlive) SetPace();
        var shown = IsShown;
        if (shown != _root.activeSelf)
        {
            _root.SetActive(shown);
            _hiddenAt = Time.unscaledTime;
            if (!shown) LetGo();
        }

        if (shown) Arrange();
        foreach (var touch in touches)
        {
            IsTouching |= touch.inProgress;
            if (touch.began) Landed = touch.startScreenPosition;
            if (shown) Follow(touch);
        }

        if (!shown)
        {
            Confirmed = Landed != null && Time.unscaledTime - _hiddenAt > SettleTime;
            return;
        }

        // Whatever happened to a finger, it is gone.
        foreach (var lost in _fingers.Keys.Where(id => touches.All(touch => touch.touchId != id)).ToArray()) Lift(lost);
        Confirmed = UsePressed;
        Steer();
        foreach (var button in _buttons) button.Face.color = button.Fingers > 0 ? Ui.Sun : Resting;
    }

    private static void SetPace()
    {
        using var query = GameWorld.Entities.CreateEntityQuery(typeof(BallSettings));
        if (math.all(query.GetSingleton<BallSettings>().Pace == Pace)) return;
        query.GetSingletonRW<BallSettings>().ValueRW.Pace = Pace;
    }

    private static void NoticeWhatIsUsed(bool touches)
    {
        if (touches) IsUsed = true;
        else if (IsUsed && (Keyboard.current is { } keys && keys.anyKey.wasPressedThisFrame || Gamepad.current is { } pad &&
                     (pad.leftStick.ReadValue().sqrMagnitude > .2f || pad.allControls.Any(c => c is ButtonControl {isPressed: true})))) IsUsed = false;
    }

    private void Arrange()
    {
        var edge = Ui.Edge;
        var size = Ui.Canvas.rect.size;
        foreach (var button in _buttons)
        {
            var fits = button.Fits();
            if (fits != button.Box.gameObject.activeSelf) button.Box.gameObject.SetActive(fits);
            button.Box.anchoredPosition = new Vector2(Mathf.Round(size.x - edge.right - button.Spot.x), Mathf.Round(edge.bottom + button.Spot.y));
        }

        _book.gameObject.SetActive(!Telescope);
        _book.anchoredPosition = new Vector2(-edge.right - 80f, -edge.top - 12f);
        if (_fingers.Values.All(finger => finger.Role != Role.Steer)) _middle = new Vector2(edge.left + 58f, edge.bottom + 56f);
    }

    private void Follow(Touch touch)
    {
        var at = Ui.OnCanvas(touch.screenPosition);
        if (!_fingers.TryGetValue(touch.touchId, out var finger))
        {
            // A thumb that waits on the stick for a race to begin counts, but nothing else that was there before.
            if (!touch.began && !(touch.inProgress && IsOnStick(at))) return;

            // In a slow frame the finger may have moved already. What counts is where it landed.
            var landed = touch.began ? touch.startScreenPosition : touch.screenPosition;
            _fingers[touch.touchId] = finger = Land(Ui.OnCanvas(landed), landed, touch.began);
        }

        var moved = at - finger.At;
        finger.At = at;
        if (finger.Role == Role.Press && !finger.Swipes && (at - finger.From).magnitude > Slack) finger.Swipes = true;
        else if (finger.Role == Role.Look || finger.Role == Role.Press && finger.Swipes) Swipe += moved;
        if (touch.ended) Lift(touch.touchId);
    }

    private Finger Land(Vector2 at, Vector2 onScreen, bool began)
    {
        var finger = new Finger {From = at, At = at, Role = Role.Look};
        if (began)
        {
            finger.Role = Role.Nothing;
            if (!Telescope && Ui.IsOver(_book, onScreen, Sloppy))
            {
                Story.Instance.Journal.Toggle();
                return finger;
            }

            if (!Telescope && Story.Instance.Hud.IsOnNote(onScreen))
            {
                NotePressed = true;
                return finger;
            }

            var hit = _buttons.Where(button => button.Box.gameObject.activeSelf)
                .Select(button => (button, gap: (button.Box.anchoredPosition - at).magnitude - button.Size * .5f))
                .Where(hit => hit.gap < Sloppy).OrderBy(hit => hit.gap).FirstOrDefault().button;
            if (hit != null)
            {
                (finger.Role, finger.Button) = (Role.Press, hit);
                if (hit.Fingers++ == 0) hit.Act(true);
                return finger;
            }
        }

        finger.Role = Role.Look;
        if (!IsOnStick(at) || _fingers.Values.Any(other => other.Role == Role.Steer)) return finger;
        finger.Role = Role.Steer;
        _middle = at;
        return finger;
    }

    private static bool IsOnStick(Vector2 at) => at.x < Ui.Canvas.rect.width * StickZone;

    private void Lift(int id)
    {
        if (!_fingers.Remove(id, out var finger)) return;
        if (finger.Button is { } button && --button.Fingers == 0) button.Act(false);
        if (finger.Role == Role.Steer) GoFast(false);
    }

    private void LetGo()
    {
        foreach (var id in _fingers.Keys.ToArray()) Lift(id);
        Stick = Swipe = Vector2.zero;
    }

    private void Steer()
    {
        var thumb = _fingers.Values.FirstOrDefault(finger => finger.Role == Role.Steer);
        var push = Vector2.zero;
        if (thumb != null)
        {
            push = (thumb.At - _middle) / Reach;

            // The stick comes along when the thumb wanders off, so that turning back works at once.
            if (push.magnitude > Leash)
            {
                _middle = thumb.At - push.normalized * (Leash * Reach);
                push = push.normalized * Leash;
            }

            var strength = Mathf.Pow(Mathf.InverseLerp(DeadZone, 1f, push.magnitude), Gentle);
            Stick = push.normalized * strength;
            GoFast(push.magnitude > (_fast ? NoLongerFarOut : FarOut));
        }

        _ring.anchoredPosition = Round(_middle);
        _ringPicture.color = _fast ? Ui.Sun : new Color(1f, 1f, 1f, thumb != null ? .8f : .45f);
        _knob.anchoredPosition = Round(_middle + push * Reach);
    }

    private void GoFast(bool fast)
    {
        if (_fast == fast) return;
        _fast = fast;
        if (!Telescope) _player.Sprint(fast);
    }

    private static Vector2 Round(Vector2 spot) => new(Mathf.Round(spot.x), Mathf.Round(spot.y));
}
