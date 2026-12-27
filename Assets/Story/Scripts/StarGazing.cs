using System.Collections;
using AfterTheFire;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// Looking for shooting stars through Ture's telescope: turn it, and press the key when one is in the ring.
public partial class Story
{
    private const string BestNight = "BestNight";

    /// Half the ring, in degrees.
    private const float RingSize = 6.5f;

    /// Looks until so many are caught, or for so long. Returns what was caught through `caught`.
    private IEnumerator WatchTheSky(int wanted, float seconds, System.Action<int> caught)
    {
        var before = Mood.Current;
        TouchControls.Telescope = true;
        Cue("stars");
        yield return Fade(1f, .6f);
        Mood.Set(Mood.Kind.Night, 0f);
        Mood.Haze = .15f;
        var eye = Telescope + Vector3.up * 5f;
        var (yaw, pitch) = (215f, 34f);
        Look(eye, eye + Vector3.forward, Vector3.zero);

        var tube = Tube();
        var ring = Ui.Picture("Ring", Ui.Canvas, Vector2.one * .5f, Vector2.zero, Vector2.one * 74f, Circle(37, 34.5f, 37f, true));
        ring.color = Ui.Snow;
        ring.rectTransform.pivot = Vector2.one * .5f;
        var score = OutlinedText.Add("Score", Ui.Canvas, new Vector2(.5f, .9f), Vector2.zero, new Vector2(200f, 26f), Ui.Sun, 2);
        Hud.Hint("Turn with {move} or {look}. Press {use} when a star is in the ring", 9f);
        yield return Fade(0f, .8f);

        var count = 0;
        var next = .8f;
        var flash = 0f;
        for (var t = 0f; count < wanted && t < seconds; t += Time.deltaTime)
        {
            var turn = TelescopeTurn();
            yaw += turn.x;
            pitch = Mathf.Clamp(pitch - turn.y, 12f, 64f);
            var view = Quaternion.Euler(-pitch, yaw, 0f);
            _view.LookAt(eye + view * Vector3.forward * 10f);

            next -= Time.deltaTime;
            if (next <= 0f)
            {
                next = Random.Range(1.1f, 2.6f);
                ShootingStar.Launch(eye, yaw, pitch);
            }

            flash = Mathf.Max(0f, flash - Time.deltaTime * 3f);
            var target = ShootingStar.Closest(eye, view * Vector3.forward, out var off);
            var inside = target && (off < RingSize || Dialogue.AutoAdvance);
            ring.color = Color.Lerp(inside ? Ui.Sun : Ui.Snow, Color.white, flash);
            ring.rectTransform.sizeDelta = Vector2.one * (inside ? 70f : 74f);
            score.Value = seconds < 1000f ? $"{count}   {seconds - t:0} s" : $"{count}/{wanted}";
            if (inside && (Ui.ConfirmPressed || Dialogue.AutoAdvance))
            {
                count++;
                flash = 1f;
                target.Catch(count);
                SfxManager.Instance.PlaySfxWithPitch("seedPickup", .8f, .9f + count * .1f);
                Sounds.Play("harp", .35f, 1f + count * .06f);
            }
            else if (Ui.ConfirmPressed)
            {
                Sounds.Play("tick", .5f, .7f);
            }

            yield return null;
        }

        score.Value = seconds < 1000f ? $"{count} stars!" : $"{count}/{wanted}";
        TouchControls.Telescope = false;
        yield return Pause(1f);
        caught?.Invoke(count);
        if (count >= wanted) yield return OneFallsDown(eye);
        yield return Fade(1f, .7f);
        ShootingStar.RemoveAll();
        foreach (var part in new[] {tube, ring.gameObject, score.gameObject}) Destroy(part);
        Hud.HideHint();
        Mood.Haze = 1f;
        Mood.Set(before, 0f);
        yield return CutBack();
        EndCue(8f);
    }

    /// The last one doesn't burn out.
    private IEnumerator OneFallsDown(Vector3 eye)
    {
        var land = NaturalGround(StarSpot.x, StarSpot.y);
        var from = eye + (land - eye).normalized * 40f + new Vector3(20f, 46f, 0f);
        var star = Props.Add("StarPiece", from, 0f, 3f, false);
        Firework.Trail(star.transform);
        Look(eye, from, Vector3.zero, .7f);
        Sounds.Play("shimmer", .7f);
        for (var t = 0f; t < 1f; t += Time.deltaTime / (Dialogue.AutoAdvance ? .3f : 2.6f))
        {
            star.transform.position = Vector3.Lerp(from, land, t * t);
            star.transform.Rotate(0f, 400f * Time.deltaTime, 0f);
            _view.LookAt(star.transform.position);
            yield return null;
        }

        Destroy(star);
        Firework.Burst(land + Vector3.up * 2f, 0, 1.2f);
        SfxManager.Instance.PlaySfxWithPitch("collideWithTreeFire", .5f, .8f);
        yield return Pause(1.6f);
    }

    /// Not the keys of the hedgehog, who stands still meanwhile.
    private static Vector2 TelescopeTurn()
    {
        const float degrees = 46f;
        var turn = Vector2.zero;
        if (Keyboard.current is { } keys)
            turn += new Vector2((keys.dKey.isPressed || keys.rightArrowKey.isPressed ? 1f : 0f) - (keys.aKey.isPressed || keys.leftArrowKey.isPressed ? 1f : 0f),
                (keys.sKey.isPressed || keys.downArrowKey.isPressed ? 1f : 0f) - (keys.wKey.isPressed || keys.upArrowKey.isPressed ? 1f : 0f));
        if (Gamepad.current is { } pad)
        {
            var stick = pad.leftStick.ReadValue() + pad.rightStick.ReadValue();
            turn += new Vector2(stick.x, -stick.y);
        }

        turn += new Vector2(TouchControls.Stick.x, -TouchControls.Stick.y);
        turn = Vector2.ClampMagnitude(turn, 1f) * (degrees * Time.deltaTime);
        turn += new Vector2(TouchControls.Swipe.x, -TouchControls.Swipe.y) * .2f;
        if (Mouse.current is { } mouse && Cursor.lockState == CursorLockMode.Locked)
        {
            var moved = mouse.delta.ReadValue() * .07f;
            turn += new Vector2(moved.x, -moved.y);
        }

        return turn * SnowCamera.Speed;
    }

    /// Dark all around, with a round hole in the middle.
    private static GameObject Tube()
    {
        const int size = 360;
        var hole = Circle(size / 2, 0f, 168f, false);
        var tube = Ui.Box("Tube", Ui.Canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        tube.SetAsFirstSibling();
        var picture = Ui.Picture("Hole", tube, Vector2.one * .5f, Vector2.zero, Vector2.one * size, hole);
        picture.rectTransform.pivot = Vector2.one * .5f;
        var dark = new Color(.05f, .03f, .07f);
        for (var side = 0; side < 2; side++)
        {
            var wall = Ui.Box("Wall", tube, new Vector2(side * .5f, 0f), new Vector2(.5f + side * .5f, 1f), Vector2.zero, Vector2.zero, dark);
            wall.offsetMin = side == 0 ? new Vector2(-20f, 0f) : new Vector2(size / 2, 0f);
            wall.offsetMax = side == 0 ? new Vector2(-size / 2, 0f) : new Vector2(20f, 0f);
        }

        // Wide screens are lower than the picture, and others are higher.
        for (var end = 0; end < 2; end++)
        {
            var wall = Ui.Box("Wall", tube, new Vector2(0f, end), new Vector2(1f, end), Vector2.zero, Vector2.zero, dark);
            var gap = (((RectTransform) Ui.Canvas).rect.height - size) * .5f + 1f;
            wall.offsetMin = new Vector2(-20f, end == 0 ? -20f : -Mathf.Max(0f, gap));
            wall.offsetMax = new Vector2(20f, end == 0 ? Mathf.Max(0f, gap) : 20f);
        }

        return tube.gameObject;
    }

    /// A white ring, or a dark square with a hole in it.
    private static Texture2D Circle(int half, float from, float to, bool isRing)
    {
        var texture = new Texture2D(half * 2, half * 2, TextureFormat.RGBA32, false) {filterMode = FilterMode.Point};
        var pixels = new Color32[half * half * 4];
        for (var y = 0; y < half * 2; y++)
        for (var x = 0; x < half * 2; x++)
        {
            // In steps of two, like everything else on the screen.
            var (dx, dy) = (x / 2 * 2 + 1 - half, y / 2 * 2 + 1 - half);
            var far = Mathf.Sqrt(dx * dx + dy * dy);
            var gap = isRing && (Mathf.Abs(dx) < half * .18f || Mathf.Abs(dy) < half * .18f);
            pixels[y * half * 2 + x] = isRing ? far >= from && far <= to && !gap ? Color.white : Color.clear
                : far > to ? new Color(.05f, .03f, .07f) : Color.clear;
        }

        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }

    /// Whenever there is nothing better to do.
    private IEnumerator CountTheStars()
    {
        InScene = true;
        var found = 0;
        yield return WatchTheSky(int.MaxValue, 45f, count => found = count);
        var best = PlayerPrefs.GetInt(BestNight, 0);
        if (found > best) PlayerPrefs.SetInt(BestNight, found);
        yield return Say(found > best && best > 0 ? $"Ture: {found}! That is a new record. I have it noted. Twice."
            : $"Ture: {found} in one night. The record is {Mathf.Max(best, found)}. I keep a list.");
        InScene = false;
    }
}

/// A streak of light that is gone in a moment.
public class ShootingStar : MonoBehaviour
{
    private static readonly System.Collections.Generic.List<ShootingStar> All = new();
    private Vector3 _middle;
    private Vector3 _axis;
    private float _speed;
    private float _age;
    private float _life;

    /// Somewhere in view, or just outside, and then across.
    public static void Launch(Vector3 eye, float yaw, float pitch)
    {
        var side = Random.value < .5f ? -1f : 1f;
        var from = Quaternion.Euler(-Mathf.Clamp(pitch + Random.Range(4f, 20f), 16f, 74f), yaw + side * Random.Range(6f, 30f), 0f) * Vector3.forward;
        var to = Quaternion.Euler(-Mathf.Max(6f, pitch - Random.Range(2f, 18f)), yaw - side * Random.Range(4f, 26f), 0f) * Vector3.forward;
        var star = Props.Add("StarPiece", eye + from * 60f, 0f, 1.5f, false).AddComponent<ShootingStar>();
        (star._middle, star._axis) = (eye, Vector3.Cross(from, to).normalized);
        star._speed = Random.Range(11f, 19f);
        star._life = Mathf.Min(4f, Vector3.Angle(from, to) / star._speed);
        Firework.Trail(star.transform);
        All.Add(star);
        Sounds.Play("shimmer", .16f, Random.Range(1.1f, 1.5f));
    }

    /// The one that is the closest to where one looks, and how many degrees it is off.
    public static ShootingStar Closest(Vector3 eye, Vector3 way, out float off)
    {
        ShootingStar closest = null;
        off = float.MaxValue;
        foreach (var star in All)
        {
            var angle = Vector3.Angle(way, star.transform.position - eye);
            if (angle < off) (closest, off) = (star, angle);
        }

        return closest;
    }

    public void Catch(int colour)
    {
        Firework.Burst(transform.position, colour, .55f);
        Destroy(gameObject);
        All.Remove(this);
    }

    public static void RemoveAll()
    {
        foreach (var star in All) Destroy(star.gameObject);
        All.Clear();
    }

    private void OnDestroy() => All.Remove(this);

    private void Update()
    {
        _age += Time.deltaTime;
        transform.RotateAround(_middle, _axis, _speed * Time.deltaTime);
        transform.LookAt(_middle);
        transform.localScale = Vector3.one * (1.5f * Mathf.Clamp01(Mathf.Min(_age * 4f, (_life - _age) * 3f)));
        if (_age >= _life) Destroy(gameObject);
    }
}
