using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using AfterTheFire;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;
using Items = AfterTheFire.Inventory;
using PlayerInput = AfterTheFire.PlayerInput;

/// Only in the copy of the project that film.sh makes. Saves every frame of the world as the game draws it, 320 x 180, and
/// writes down which sounds are played when.
[DefaultExecutionOrder(20000)]
public class Film : MonoBehaviour
{
    private const int Width = 320, Height = 180, Fps = 60;

    private static Film _film;
    public static Film Instance => _film;
    private static string Folder => Environment.GetEnvironmentVariable("ATF_FILM");

    private RenderTexture _world, _paper;
    private Texture2D _copy, _paperCopy;
    private Camera _ui;
    private FileStream _pictures, _papers;
    private StreamWriter _notes;
    private int _frames;

    public static Film Create()
    {
        Directory.CreateDirectory(Folder);
        _film = new GameObject("Film").AddComponent<Film>();
        _film._world = new RenderTexture(Width, Height, 24) {filterMode = FilterMode.Point};
        _film._copy = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        _film.gameObject.AddComponent<Pilot>();
        _film.gameObject.AddComponent<Eye>();
        return _film;
    }

    /// From the next frame on. With the interface too if asked for: it is saved as a picture of its own, 1920 x 1080.
    public static void Roll(string name, bool ui = false)
    {
        Cut();
        _film._pictures = File.Create(Path.Combine(Folder, name + ".rgb"));
        _film._notes = new StreamWriter(Path.Combine(Folder, name + ".txt"));
        _film._frames = 0;
        if (!ui) return;
        _film.ShowUi();
        _film._papers = File.Create(Path.Combine(Folder, name + ".rgba"));
    }

    public static void Cut()
    {
        if (!_film || _film._pictures == null) return;
        _film._pictures.Dispose();
        _film._notes.Dispose();
        _film._papers?.Dispose();
        (_film._pictures, _film._notes, _film._papers) = (null, null, null);
    }

    public static float Time0 => _film._frames / (float) Fps;

    /// Something was heard.
    public static void Note(string sound, float volume, float pitch)
    {
        if (_film && _film._notes != null)
            _film._notes.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0:0.000} {1} {2:0.000} {3:0.000}", Time0, sound, volume, pitch));
    }

    public static void OneShot(AudioSource voice, AudioClip clip, float volume) => Note("clip:" + clip.name.Replace(' ', '_'), volume, voice.pitch);

    /// The interface normally lies over the screen, which doesn't exist here. A camera of its own looks at it instead.
    public void ShowUi()
    {
        if (_ui) return;
        _paper = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
        _paperCopy = new Texture2D(1920, 1080, TextureFormat.RGBA32, false);
        _ui = new GameObject("Paper camera").AddComponent<Camera>();
        _ui.transform.position = Vector3.up * 5000f;
        _ui.orthographic = true;
        (_ui.nearClipPlane, _ui.farClipPlane, _ui.clearFlags, _ui.backgroundColor) = (.1f, 10f, CameraClearFlags.SolidColor, Color.clear);
        _ui.targetTexture = _paper;
        _ui.enabled = false;
        var world = GameObject.Find("CameraRenderTexture");
        world.GetComponent<UnityEngine.UI.RawImage>().enabled = false;
        foreach (var canvas in new[] {Ui.Canvas.GetComponent<Canvas>(), world.GetComponentInParent<Canvas>().rootCanvas})
        {
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _ui;
            canvas.planeDistance = 5f;
            foreach (var part in canvas.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                if (canvas.transform != Ui.Canvas && part.gameObject != world) part.enabled = false;
        }
    }

    private void LateUpdate()
    {
        if (!Camera.main) return;
        Draw(Camera.main, _world);
        if (_ui) Draw(_ui, _paper);
        if (_pictures == null) return;
        Save(_world, _copy, _pictures);
        if (_papers != null) Save(_paper, _paperCopy, _papers);
        _frames++;
    }

    private static void Draw(Camera camera, RenderTexture target) =>
        RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest {destination = target});

    private static void Save(RenderTexture from, Texture2D copy, Stream to)
    {
        var previous = RenderTexture.active;
        RenderTexture.active = from;
        copy.ReadPixels(new Rect(0, 0, from.width, from.height), 0, 0);
        RenderTexture.active = previous;
        to.Write(copy.GetRawTextureData());
    }

    private void OnDestroy() => Cut();
}

/// Holds the camera when the game's own one doesn't.
[DefaultExecutionOrder(-45)]
public class Eye : MonoBehaviour
{
    private static Eye _eye;
    private static Transform _spot;
    private static Func<float, (Vector3 from, Vector3 at)> _path;
    private static float _since;

    private void Awake()
    {
        _eye = this;
        _spot = new GameObject("Eye").transform;
        _path = null;
    }

    public static void Follow(Func<float, (Vector3 from, Vector3 at)> path)
    {
        (_path, _since) = (path, Time.time);
        _eye.LateUpdate();
        FindFirstObjectByType<SnowCamera>().Override = _spot;
    }

    public static void Still(Vector3 from, Vector3 at, Vector3 drift = default) => Follow(t => (from + drift * t, at));

    /// Back to the camera of the game.
    public static void Release()
    {
        _path = null;
        var camera = FindFirstObjectByType<SnowCamera>();
        camera.Override = null;
        camera.Snap();
    }

    private void LateUpdate()
    {
        if (_path == null) return;
        var (from, at) = _path(Time.time - _since);
        _spot.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
    }
}

/// Plays like somebody who knows the way: follows a soft line at full speed, and turns the camera along with it.
[DefaultExecutionOrder(-100)]
public class Pilot : MonoBehaviour
{
    private static List<Vector2> _line;
    private static float _at;
    private static readonly List<(float at, Action what)> Marks = new();
    private static float _yaw, _yawSpeed;
    private static readonly System.Reflection.FieldInfo PitchField =
        typeof(SnowCamera).GetField("_pitch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

    public static bool Sprint = true;

    /// How far to the side of the way ahead the camera looks, in degrees, how far down, and how long it takes to turn.
    public static float Side, Pitch = 22f, Lag = .7f;

    /// Turns the camera too. Off while something else holds it.
    public static bool Steers = true;
    public static float Release, JumpUntil;

    /// How far the stick is pushed.
    public static float Push = 1f;

    private static Func<Vector3> _toward;
    public static bool Dig;

    public static float Along => _at;
    public static float Length => _line.Count * .5f;
    public static Vector3 Position => GameWorld.GetPlayer<LocalTransform>().Position;
    public static float Scale => GameWorld.GetPlayer<LocalTransform>().Scale;
    public static Vector3 Velocity => GameWorld.GetPlayer<PhysicsVelocity>().Linear;

    private void Awake()
    {
        (_line, Sprint, Side, Pitch, Lag, Steers, Release, JumpUntil, Dig) = (null, true, 0f, 22f, .7f, true, 0f, 0f, false);
        (Push, _toward) = (1f, null);
        Marks.Clear();
    }

    /// Goes through these places, from the first one.
    public static void Go(params Vector2[] through)
    {
        _line = new List<Vector2>();
        for (var i = 0; i < through.Length - 1; i++)
        {
            var (b, c) = (through[i], through[i + 1]);
            var a = i > 0 ? through[i - 1] : 2f * b - c;
            var d = i + 2 < through.Length ? through[i + 2] : 2f * c - b;
            var steps = Mathf.Max(1, Mathf.RoundToInt((c - b).magnitude / .5f));
            for (var k = 0; k < steps; k++)
            {
                var t = k / (float) steps;
                _line.Add(.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (3f * b - a - 3f * c + d) * t * t * t));
            }
        }

        _line.Add(through[^1]);
        _at = 0f;
        Marks.Clear();
        _yaw = Heading(6f) + Side;
        _yawSpeed = 0f;
    }

    public static void Stop() => (_line, _toward) = (null, null);

    /// Towards something that moves.
    public static void Toward(Func<Vector3> place) => (_line, _toward) = (null, place);

    /// Something to do after so many metres.
    public static void At(float metres, Action what) => Marks.Add((metres, what));
    public static void JumpAt(float metres, float hold = .5f) => At(metres, () => Jump(hold));

    public static void Jump(float hold = .5f)
    {
        JumpUntil = Time.time + hold;
        Change((ref PlayerInput input) => input.JumpPressed = true);
    }

    public static void Change(Edit edit)
    {
        var input = GameWorld.GetPlayer<PlayerInput>();
        edit(ref input);
        GameWorld.SetPlayer(input);
    }

    public delegate void Edit(ref PlayerInput input);

    private static Vector2 Point(float at) => _line[Mathf.Clamp((int) (at * 2f), 0, _line.Count - 1)];

    private static float Heading(float ahead)
    {
        var way = Point(_at + ahead + 3f) - Point(_at + ahead - 3f);
        return Mathf.Atan2(way.x, way.y) * Mathf.Rad2Deg;
    }

    private void Update()
    {
        if (!GameWorld.IsAlive || _line == null && _toward == null) return;
        var here = new Vector2(Position.x, Position.z);
        if (_toward != null)
        {
            var goal = _toward();
            Roll(new Vector2(goal.x, goal.z) - here, true);
            return;
        }

        while (_at < Length && (Point(_at + .5f) - here).sqrMagnitude <= (Point(_at) - here).sqrMagnitude) _at += .5f;
        for (var i = Marks.Count - 1; i >= 0; i--)
        {
            if (_at < Marks[i].at) continue;
            var what = Marks[i].what;
            Marks.RemoveAt(i);
            what();
        }

        if (_line == null) return;
        var way = Point(_at + 3f + Velocity.magnitude * .22f) - here;
        Roll(way, _at < Length - 1f);
    }

    private static void Roll(Vector2 way, bool on)
    {
        Change((ref PlayerInput input) =>
        {
            input.Move = on ? (float2) (way.normalized * Push) : default;
            input.Sprint = Sprint;
            input.Jump = Time.time < JumpUntil;
            input.Release = Release;
            input.Dig = Dig;
        });

        if (!Steers) return;
        var heading = _line == null ? Mathf.Atan2(way.x, way.y) * Mathf.Rad2Deg : Heading(7f);
        _yaw = Mathf.SmoothDampAngle(_yaw, heading + Side, ref _yawSpeed, Lag);
        var camera = FindFirstObjectByType<SnowCamera>();
        camera.Face(_yaw);
        PitchField.SetValue(camera, Mathf.Lerp((float) PitchField.GetValue(camera), Pitch, Time.deltaTime * 2f));
    }

    public static void Aim(float yaw, float pitch)
    {
        var camera = FindFirstObjectByType<SnowCamera>();
        camera.Face(yaw);
        _yaw = yaw;
        PitchField.SetValue(camera, pitch);
        Pitch = pitch;
        camera.Snap();
    }

}

/// What the film needs from inside the story.
public partial class Story
{
    public IEnumerator FilmLoad(Vector3 around)
    {
        Streaming.Focus = around;
        yield return WaitForWorld();
    }

    public void FilmFocus(Vector3? around) => Streaming.Focus = around;
    public IEnumerator FilmLaunch(GameObject rocket, Vector3 start) => Launch(rocket, start);
    public IEnumerator FilmAnswers(Vector3 start) => AnswerFrom(start);
    public Dictionary<string, global::Island> FilmIslands => _islands;
    public void FilmTeach(int skill) => Teach((Skill) skill);
    public void FilmBloom(float x, float z, float width, float length, int count, uint seed, bool wait) => Bloom(x, z, width, length, count, seed, wait);
    public GameObject FilmConstruct(string model, Vector2 spot, float yaw, float scale) => Props.Add(model, Props.Ground(spot.x, spot.y), yaw, scale, false);
    public IEnumerator FilmBuildBridge() => BuildTheBridge(FindFirstObjectByType<Bridge>(), FindFirstObjectByType<BridgeSign>(FindObjectsInactive.Include));
    public void FilmTwins() => PlaceTwinsTogether();
    public static void FilmPlace(Person who, Vector3 position, Vector3 facing) => Place(who, position, facing);
    public static void FilmAside(float x, float z) => StepAside(x, z);
    public static void FilmTurn(Vector3 way) => TurnPlayer(way);
    public IEnumerator FilmViolet(Vector3 spot) => TheVioletTree(spot);
    public void FilmPetals(Vector3 spot) => GrowViolets(spot);
    public static void FilmSails(GameObject mill) => AddSails(mill);
    public IEnumerator FilmRise(GameObject thing, float radius, float height, Action<GameObject> finish)
    {
        var size = thing.transform.localScale;
        thing.transform.localScale = Vector3.zero;
        return WatchItRise(thing.transform, size, radius, height, finish);
    }
}
