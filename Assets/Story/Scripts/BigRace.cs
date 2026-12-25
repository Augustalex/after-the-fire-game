using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AfterTheFire;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEngine;

/// A race against the others, three times around Home. They roll over the same snow, leave tracks in it and jump where it is high.
public class BigRace : Step
{
    private const int Laps = 3;
    private const float Sample = 2f;
    private const float Bounds = 22f;
    private const float Near = 60f;

    /// The others get this much slower for every race the player has lost.
    private const float Kindness = .045f;

    private static readonly Vector2[] Corners =
    {
        new(44f, 34f), new(8f, 32f), new(-30f, 22f), new(-52f, -8f), new(-50f, -46f), new(-24f, -78f), new(14f, -88f), new(50f, -76f),
        new(66f, -44f), new(62f, -4f)
    };

    /// Heaps of snow to jump from, as shares of a lap.
    private static readonly float[] Jumps = {.17f, .43f, .66f, .87f};

    private enum Phase
    {
        Waiting,
        Counting,
        Racing
    }

    private readonly bool _again;
    private readonly string _title;
    private readonly List<Vector3> _course = new();
    private readonly List<Racer> _racers = new();
    private readonly List<GameObject> _signs = new();
    private readonly HashSet<int> _piled = new();
    private Phase _phase;
    private OutlinedText _text;
    private float _at;
    private float _time;
    private float _outside;
    private int _lost;
    private bool _won;

    public BigRace(string title, bool again = false)
    {
        _title = title;
        _again = again;
        Title = again ? null : title;
        var count = Corners.Length;
        for (var i = 0; i < count; i++)
        {
            var (a, b, c, d) = (Corners[(i + count - 1) % count], Corners[i], Corners[(i + 1) % count], Corners[(i + 2) % count]);
            var steps = Mathf.RoundToInt((c - b).magnitude / Sample);
            for (var k = 0; k < steps; k++)
            {
                var t = k / (float) steps;
                var spot = .5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (3f * b - a - 3f * c + d) * t * t * t);
                _course.Add(Story.NaturalGround(spot.x, spot.y));
            }
        }
    }

    /// Where nothing may stand in the way.
    public static IEnumerable<Vector2> Reserved =>
        Corners.SelectMany((corner, i) => new[] {corner, (corner + Corners[(i + 1) % Corners.Length]) * .5f});

    public bool IsOn => _phase == Phase.Racing;
    public Vector3 Start => _course[0];

    /// For the tests: where to go from here.
    public Vector3 Ahead => Point(_at + 14f);
    public bool IsWaiting => _phase == Phase.Waiting;
    public string Result { get; private set; }

    private float Lap => _course.Count * Sample;
    private int Place => 1 + _racers.Count(racer => racer.At > _at);

    public override string Progress => _phase == Phase.Racing ? $"lap {Mathf.Min(Laps, (int) (Mathf.Max(0f, _at) / Lap) + 1)}/{Laps}" : null;

    public override Vector3? Target => _phase switch
    {
        Phase.Waiting => _again ? null : Start + Vector3.up * 6f,
        Phase.Racing => Point(_at + (_outside > .5f ? 4f : 34f)) + Vector3.up * 3f,
        _ => null
    };

    private Vector3 Point(float at)
    {
        var i = Mathf.Repeat(at / Sample, _course.Count);
        var k = (int) i % _course.Count;
        return Vector3.Lerp(_course[k], _course[(k + 1) % _course.Count], i - Mathf.Floor(i));
    }

    private Vector3 Way(float at) => Vector3.ProjectOnPlane(Point(at + 2f) - Point(at - 1f), Vector3.up).normalized;

    // ---- Getting ready --------------------------------------------------------------------------

    public override void Begin()
    {
        if (!_again) PutUpSigns();
    }

    private void PutUpSigns()
    {
        var way = Way(0f);
        _signs.Add(Own(Props.Add("Finish", Start, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 1.35f)));
        for (var at = 36f; at < Lap - 20f; at += 36f)
        {
            way = Way(at);
            _signs.Add(Own(Props.Add("Gate", Point(at) + Vector3.up * 1.4f, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 2.3f)));
        }
    }

    private void LineUp()
    {
        SendThemHome();
        var lanes = new[] {-5.2f, -2.6f, 2.6f, 5.2f};
        var who = new[] {Cast.Bo, Cast.Tuva, Cast.Saga, Cast.Ture};
        for (var i = 0; i < who.Length; i++)
        {
            var racer = new Racer(who[i], lanes[i], i switch {0 => 19f, 1 => 21.1f, 2 => 20f, _ => 20.5f} * (1f - Kindness * _lost), i);
            racer.Stand(this);
            _racers.Add(racer);
        }
    }

    private void SendThemHome()
    {
        foreach (var racer in _racers) racer.Leave();
        _racers.Clear();
    }

    public override void End()
    {
        SendThemHome();
        if (_text) Object.Destroy(_text.gameObject);
        base.End();
    }

    // ---- The race -------------------------------------------------------------------------------

    public override bool Update()
    {
        if (_phase == Phase.Waiting)
        {
            if (_won && !_again) return true;
            if (_again && !Story.Instance.Knows("won the race")) return false;

            // They come when the player does. Until then they are at home, where they may be needed for something else.
            var distance = FlatDistance(Player, Start);
            if (!_again && _racers.Count == 0 && distance < Near) LineUp();
            else if (_racers.Count > 0 && distance > Near + 12f) SendThemHome();
            foreach (var racer in _racers) racer.Wait();
            if (FlatDistance(Player, Start) < 13f && Story.Instance.Offer(_again ? "Press {use} to race the others again" : "Press {use} when you are ready"))
                Story.Instance.StartCoroutine(Count());
            return false;
        }

        if (_phase == Phase.Racing) Go();
        return false;
    }

    private IEnumerator Count()
    {
        var story = Story.Instance;
        _phase = Phase.Counting;
        story.InScene = true;
        if (_again)
        {
            PutUpSigns();
            LineUp();
        }

        // Everybody behind the line, and rolled up.
        var input = GameWorld.GetPlayer<AfterTheFire.PlayerInput>();
        input.SprintPressed = !IsBall;
        GameWorld.SetPlayer(input);
        for (var i = 0; i < 30 && !IsBall; i++) yield return null;
        var way = Way(0f);
        var start = Point(-3.5f);
        var place = GameWorld.GetPlayer<LocalTransform>();
        place.Position = start + Vector3.up * ((SnowAt(start) ?? start.y) - start.y + place.Scale * .5f + .1f);
        GameWorld.SetPlayer(place);
        GameWorld.SetPlayer(new PhysicsVelocity());
        story.HoldPlayer(true);
        var camera = Object.FindFirstObjectByType<SnowCamera>();
        camera.Face(Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg);
        camera.Snap();
        foreach (var racer in _racers) racer.RollUp(this);
        if (!_text) _text = OutlinedText.Add("Race", Ui.Canvas, new Vector2(.5f, .8f), Vector2.zero, new Vector2(300f, 40f), Ui.Sun, 3);
        for (var i = 3; i > 0; i--)
        {
            _text.Value = i.ToString();
            Sounds.Play("tick", .9f, .8f);
            SfxManager.Instance.PlaySfxWithPitch("seedPickup", .7f, .8f);
            for (var t = 0f; t < .85f; t += Time.deltaTime) yield return null;
        }

        _text.Value = "GO!";
        SfxManager.Instance.PlaySfxWithPitch("seedPickup", .9f, 1.6f);
        Sounds.Play("whoosh", .6f);
        _at = -3.5f;
        _time = 0f;
        _piled.Clear();
        _phase = Phase.Racing;
        Title = _title;
        story.HoldPlayer(false);
        story.InScene = false;
    }

    private void Go()
    {
        _time += Time.deltaTime;
        Follow();
        PileUpJumps();
        foreach (var racer in _racers) racer.Roll(this, _at, _time);
        _text.Value = _time < 1.2f ? "GO!" : _outside > 1.5f ? "Back to the track!" : Rank(Place);
        if (_at < Laps * Lap && _outside < 14f) return;

        _phase = Phase.Counting;
        Story.Instance.StartCoroutine(Finish(_outside >= 14f ? _racers.Count + 1 : Place));
    }

    /// How far along the course the player is. Only what lies just ahead counts, so there are no short cuts.
    private void Follow()
    {
        var (best, bestAt) = (float.MaxValue, _at);
        for (var at = _at - 8f; at < _at + 26f; at += Sample * .5f)
        {
            var distance = FlatDistance(Player, Point(at));
            if (distance < best) (best, bestAt) = (distance, at);
        }

        _outside = best > Bounds ? _outside + Time.deltaTime : 0f;
        if (best <= Bounds) _at = bestAt;
    }

    /// The snow has to be there before anything can be piled up on it.
    private void PileUpJumps()
    {
        for (var i = 0; i < Jumps.Length; i++)
        {
            var at = Jumps[i] * Lap;
            var spot = Point(at);
            if (_piled.Contains(i) || FlatDistance(spot, Player) > 62f || SnowAt(spot) is not { } height) continue;
            _piled.Add(i);
            if (height > spot.y + .8f) continue;
            var side = Vector3.Cross(Vector3.up, Way(at));
            var stamps = GameWorld.Entities.GetBuffer<SnowStamp>(GameWorld.Player);
            foreach (var lane in new[] {-4.4f, -1.5f, 1.5f, 4.4f})
                stamps.Add(new SnowStamp
                    {Kind = SnowStampKind.Mound, Position = new float2(spot.x + side.x * lane, spot.z + side.z * lane), Size = 13f});
        }
    }

    private static string Rank(int place) => place switch {1 => "1st", 2 => "2nd", 3 => "3rd", _ => $"{place}th"};

    private IEnumerator Finish(int place)
    {
        _won |= place == 1;
        Result = $"{Rank(place)} after {_time:0.0} s, others {string.Join(", ", _racers.Select(racer => $"{racer.At - _at:0}"))} m";
        _text.Value = place > _racers.Count ? "Last!" : Rank(place) + "!";
        if (place == 1)
        {
            Sounds.Play("fanfare", .8f);
            SfxManager.Instance.audioSource.PlayOneShot(Story.Instance.assets.cheer, .6f);
            for (var i = 0; i < 5; i++) Firework.Sparkle(Player + Vector3.up * (2f + i), i, 22, 2f);
        }
        else
        {
            _lost++;
            SfxManager.Instance.PlaySfxWithPitch("collideWithTree", .5f, .7f);
        }

        // The others roll on over the line.
        for (var t = 0f; t < 3.2f; t += Time.deltaTime)
        {
            foreach (var racer in _racers) racer.Roll(this, _at, _time, Mathf.Clamp01(1.4f - t * .5f));
            yield return null;
        }

        _text.Value = "";
        if (_again)
        {
            SendThemHome();
            foreach (var sign in _signs) Props.Vanish(sign);
            _signs.Clear();
        }
        else if (!_won)
        {
            Story.Instance.Hud.Hint(place == 2 ? "So close! Hold {fast}, and roll in the tracks: packed snow is faster"
                : "Hold {fast} all the way, and roll in the tracks: packed snow is faster", 9f);
            LineUp();
        }

        Title = _again ? null : _title;
        _at = -10f;
        _phase = Phase.Waiting;
    }

    // ---- The others -----------------------------------------------------------------------------

    /// One of the friends. A copy does the rolling, while the real one is away from home.
    private class Racer
    {
        private readonly Person _who;
        private readonly GameObject _body;
        private readonly Animator _animator;
        private readonly float _pace;
        private readonly int _style;
        private readonly float _startLane;
        private float _lane;
        private float _speed;
        private float _height;
        private float _rise;
        private float _slowed;
        private float _rolled;
        private float _tracked;
        private float _ground;
        private Vector3 _middle = Vector3.up * .5f;
        private float _radius = .5f;

        public float At { get; private set; }

        public Racer(Person who, float lane, float pace, int style)
        {
            (_who, _lane, _startLane, _pace, _style) = (who, lane, lane, pace, style);
            var original = who.Body.gameObject;
            original.SetActive(false);
            _body = Object.Instantiate(original, Story.Instance.transform);
            _body.name = who.Name + " (racing)";

            // Only the looks. The rest would talk, and stand in the way.
            foreach (var part in _body.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(part);
            foreach (var shape in _body.GetComponentsInChildren<UnityEngine.Collider>(true)) Object.DestroyImmediate(shape);
            _animator = _body.GetComponentInChildren<Animator>(true);
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        public void Leave()
        {
            if (_body) Object.Destroy(_body);
            _who.Body.gameObject.SetActive(true);
            _who.Body.ComeOut();
        }

        private Vector3 Spot(BigRace race) => race.Point(At) + Vector3.Cross(Vector3.up, race.Way(At)) * _lane;

        public void Stand(BigRace race)
        {
            At = -3.5f;
            _lane = _startLane;
            _body.SetActive(true);
            _animator.SetBool("IsBall", false);
            var spot = Spot(race);
            _body.transform.SetPositionAndRotation(Props.Ground(spot.x, spot.z), Quaternion.LookRotation(race.Way(At)));
        }

        /// They look at whoever comes.
        public void Wait()
        {
            var spot = _body.transform.position;
            _body.transform.position = new Vector3(spot.x, Props.Ground(spot.x, spot.z).y, spot.z);
            var way = Vector3.ProjectOnPlane(Player - spot, Vector3.up);
            if (way.magnitude is < 16f and > .5f)
                _body.transform.rotation = Quaternion.Slerp(_body.transform.rotation, Quaternion.LookRotation(way), Time.deltaTime * 4f);
        }

        public void RollUp(BigRace race)
        {
            _body.transform.rotation = Quaternion.LookRotation(race.Way(At));
            _animator.SetBool("IsBall", true);
            for (var i = 0; i < 4; i++) _animator.Update(.5f);
            (_middle, _radius) = Npc.Measure(_body.transform);
            _height = _ground = _body.transform.position.y;
            _speed = 0f;
            Show(race.Way(At), _body.transform.position);
        }

        private void Show(Vector3 way, Vector3 foot)
        {
            var turn = Quaternion.LookRotation(way) * Quaternion.Euler(_rolled, 0f, 0f);
            _body.transform.SetPositionAndRotation(new Vector3(foot.x, _height + _radius, foot.z) - turn * _middle, turn);
        }

        public void Roll(BigRace race, float player, float time, float effort = 1f)
        {
            var delta = Time.deltaTime;

            // Nobody gets hopelessly far ahead, or behind. That is no fun for anybody.
            var chase = Mathf.Clamp((player - At) / 150f, -.17f, .13f);
            _slowed = Mathf.Max(0f, _slowed - delta);
            var packed = 1f + .12f * Mathf.Clamp01((At / race.Lap - .7f) / .3f);
            var wanted = _pace * packed * (1f + chase) * effort * (_slowed > 0f ? .45f : 1f);
            _speed = Mathf.MoveTowards(_speed, wanted, (_slowed > 0f ? 40f : 13f) * delta);
            At += _speed * delta;

            // Everybody in their own way: Bo straight on, Tuva here and there, Saga in waves, and Ture on the shortest line.
            var wish = _style switch
            {
                0 => -2.2f,
                1 => Mathf.Round(Mathf.PerlinNoise(time * .7f, 3f) * 4f - 2f) * 2.6f,
                2 => Mathf.Sin(time * 1.3f) * 3.8f,
                _ => Mathf.Clamp(Vector3.SignedAngle(race.Way(At), race.Way(At + 12f), Vector3.up) * .3f, -4.5f, 4.5f)
            };
            _lane = Mathf.MoveTowards(_lane, wish, 3.4f * delta);

            var spot = Spot(race);
            var ground = Props.Ground(spot.x, spot.z).y - .12f;
            var climb = delta > 0f ? (ground - _ground) / delta : 0f;
            _ground = ground;
            _rise -= 32f * delta;
            _height += _rise * delta;
            var lands = _height <= ground;
            if (lands)
            {
                if (_rise < -9f) Smoke.Dust(new Vector3(spot.x, ground, spot.z), .5f, 7);
                _height = ground;
                _rise = Mathf.Clamp(climb * .85f, 0f, 10f);
            }

            _rolled += _speed * delta / _radius * Mathf.Rad2Deg;
            Show(race.Way(At), spot);
            Bump(spot);

            // They dig real tracks too.
            _tracked += _speed * delta;
            if (!lands || _tracked < .75f || SnowAt(spot) == null) return;
            _tracked = 0f;
            GameWorld.Entities.GetBuffer<SnowStamp>(GameWorld.Player).Add(new SnowStamp
                {Kind = SnowStampKind.Crater, Position = new float2(spot.x, spot.z), Size = .75f, Depth = .16f});
        }

        /// The bigger ball wins.
        private void Bump(Vector3 spot)
        {
            var middle = new Vector3(spot.x, _height + _radius, spot.z);
            if (_slowed > 0f || (Player - middle).magnitude > _radius + Radius + .15f) return;
            var isBigger = Radius > _radius * 1.15f;
            _slowed = isBigger ? .9f : .35f;
            _rise = isBigger ? 7f : 3f;
            Sounds.Vary("pop", .6f, isBigger ? .8f : 1.2f);
            Smoke.Dust(middle, .5f, 9);
            if (isBigger) return;
            var velocity = GameWorld.GetPlayer<PhysicsVelocity>();
            var away = Vector3.ProjectOnPlane(Player - middle, Vector3.up).normalized;
            velocity.Linear = velocity.Linear * .8f + (float3) (away * 4f);
            GameWorld.SetPlayer(velocity);
        }
    }
}
