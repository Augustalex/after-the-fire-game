using System;
using System.Collections;
using System.Linq;
using AfterTheFire;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEngine;

// Things to do out in the wild, when everybody is home again.

/// Flags lead the way, each one in sight of the last. The marker only helps those who have lost the trail.
public class FollowFlags : Step
{
    private const float Reached = 9f;
    private const float LostAfter = 25f;

    public readonly Vector3[] Flags;
    private readonly GameObject[] _poles;
    private int _next;
    private float _searching;

    public FollowFlags(string title, params Vector2[] flags)
    {
        Title = title;
        Flags = flags.Select(flag => Story.NaturalGround(flag.x, flag.y)).ToArray();
        _poles = new GameObject[Flags.Length];
    }

    public override string Progress => $"{_next}/{Flags.Length}";
    public override Vector3? Target => _next == 0 || _searching > LostAfter ? Flags[Mathf.Min(_next, Flags.Length - 1)] + Vector3.up * 5f : null;

    public override void Begin()
    {
        for (var i = 0; i < Flags.Length; i++)
        {
            // The cloth flies towards the next one.
            var way = i + 1 < Flags.Length ? Flags[i + 1] - Flags[i] : Flags[i] - Flags[i - 1];
            _poles[i] = Own(Props.Add("TrailFlag", Flags[i], Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg - 90f, 1.25f, false));
        }
    }

    public override bool Update()
    {
        _searching += Time.deltaTime;
        for (var i = _next; i < Flags.Length; i++)
        {
            if (FlatDistance(Player, Flags[i]) > Reached) continue;
            _next = i + 1;
            _searching = 0f;
            Chime(.9f + .8f * _next / Flags.Length);
            Props.Bump(_poles[i]);
            Firework.Sparkle(Flags[i] + Vector3.up * 5f, 1, 14, 1.2f);
        }

        return _next == Flags.Length;
    }
}

/// A tree too big for anything but a really big ball. Three hard hits, and it falls away from the last one.
public class FellGiant : Step
{
    public const float Trunk = 1.3f;
    private const float Height = 24f;
    private const float EnoughSnow = .5f;
    private const float EnoughSpeed = 8f;
    private const int Hits = 3;
    private const int Logs = 5;

    public readonly Vector3 Foot;
    private readonly GameObject _tree;
    private int _hits;
    private float _nextHit;
    private bool _falls;
    private bool _done;

    /// Where the trunk came to lie, for whoever collects the logs. After a saved game it lies towards home.
    private static Vector3 _fell = Vector3.forward;

    public FellGiant(string title, GameObject tree)
    {
        Title = title;
        _tree = tree;
        Foot = tree.transform.position;
    }

    public bool Falls => _falls;
    public override string Progress => _falls ? "TIMBER!" : $"{_hits}/{Hits}";
    public override Vector3? Target => Foot + Vector3.up * 6f;

    public static Vector3[] LogsAlong(Vector3 foot) =>
        Enumerable.Range(0, Logs).Select(i => foot + _fell * (4.5f + i * 3.9f)).ToArray();

    public static float LogYaw => Mathf.Atan2(_fell.x, _fell.z) * Mathf.Rad2Deg - 90f;

    public static void LeaveStump(Vector3 foot) => Props.Solid(Props.Add("GiantStump", foot, 40f, 1f, false), Trunk, .1f);

    public override bool Update()
    {
        if (_done) return true;
        if (_falls || !IsBall || Time.time < _nextHit || FlatDistance(Player, Foot) > Trunk + Radius + .4f || Player.y > Foot.y + 12f)
            return false;
        var ball = Ball;
        var speed = math.length(ball.IncomingVelocity.xz);
        if (speed < 4f) return false;
        _nextHit = Time.time + .8f;
        var away = Vector3.ProjectOnPlane(Player - Foot, Vector3.up).normalized;
        var camera = UnityEngine.Object.FindFirstObjectByType<SnowCamera>();
        Sounds.Vary("knock", .8f, .5f, Player);
        if (ball.Growth < EnoughSnow || speed < EnoughSpeed)
        {
            Props.Bump(_tree);
            Story.Instance.Hud.Hint(ball.Growth < EnoughSnow ? "It hardly noticed. Roll up a much bigger ball!" : "Harder! Take a run-up");
            return false;
        }

        _hits++;
        camera.Shake(.5f + _hits * .12f);
        Sounds.Vary("creak", .9f, .8f - _hits * .08f);
        Smoke.Dust(Foot + away * Trunk + Vector3.up, .7f, 14);
        for (var i = 0; i < 6; i++) Smoke.Dust(Foot + Vector3.up * (8f + i * 2.4f) + UnityEngine.Random.insideUnitSphere * 2f, 2f, 5);
        ball.StunTime = .35f;
        GameWorld.SetPlayer(ball);
        GameWorld.SetPlayer(new PhysicsVelocity {Linear = away * 8f + Vector3.up * 4f});
        Story.Instance.StartCoroutine(_hits < Hits ? Shiver(-away) : Fall(-away));
        return false;
    }

    private IEnumerator Shiver(Vector3 way)
    {
        var axis = Vector3.Cross(Vector3.up, way);
        var rest = _tree.transform.rotation;
        for (var t = 0f; t < 1.4f && _tree && !_falls; t += Time.deltaTime)
        {
            var swing = Mathf.Sin(t * 13f) * Mathf.Exp(-t * 2.6f) * 3.2f * _hits;
            _tree.transform.rotation = Quaternion.AngleAxis(swing, axis) * rest;
            yield return null;
        }

        if (_tree && !_falls) _tree.transform.rotation = rest;
    }

    private IEnumerator Fall(Vector3 way)
    {
        _falls = true;
        _fell = way;
        var camera = UnityEngine.Object.FindFirstObjectByType<SnowCamera>();
        camera.Zoom = 13f;
        UnityEngine.Object.Destroy(_tree.GetComponent<SolidBody>());
        LeaveStump(Foot);
        var axis = Vector3.Cross(Vector3.up, way);
        var rest = _tree.transform.rotation;
        var (angle, speed) = (0f, 2.5f);
        Sounds.Play("creak", 1f, .5f);
        while (angle < 88f && _tree)
        {
            speed += Mathf.Sin((angle + 3f) * Mathf.Deg2Rad) * 72f * Time.deltaTime;
            angle += speed * Time.deltaTime;
            _tree.transform.rotation = Quaternion.AngleAxis(Mathf.Min(angle, 88f), axis) * rest;
            yield return null;
        }

        // Digs itself a bed, all the way along.
        Sounds.Play("crash", 1f, .6f);
        SfxManager.Instance.PlaySfx("collideWithTreeFire", .9f, true);
        camera.Shake(1f);
        for (var along = 2.5f; along < Height; along += 2f)
        {
            var spot = Foot + way * along;
            Smoke.Dust(new Vector3(spot.x, (SnowAt(spot) ?? spot.y) + .4f, spot.z), 1.8f, 12);
            GameWorld.Entities.GetBuffer<SnowStamp>(GameWorld.Player).Add(new SnowStamp
                {Kind = SnowStampKind.Crater, Position = new float2(spot.x, spot.z), Size = 1.9f, Depth = .55f});
        }

        yield return new WaitForSeconds(1.3f);
        Sounds.Play("crack", .8f, .7f);
        foreach (var spot in LogsAlong(Foot)) Smoke.Dust(spot + Vector3.up * .5f, 1.2f, 14);
        if (_tree) UnityEngine.Object.Destroy(_tree);
        camera.Zoom = 0f;
        _done = true;
    }
}

/// Things that lie around. Rolling into them picks them up.
public class Collect : Step
{
    public readonly Vector3[] Spots;
    private readonly string _model;
    private readonly float _yaw;
    private readonly GameObject[] _things;
    private int _found;

    public Collect(string title, string model, Vector3[] spots, float yaw = 0f)
    {
        Title = title;
        _model = model;
        Spots = spots;
        _yaw = yaw;
        _things = new GameObject[spots.Length];
    }

    public override string Progress => $"{_found}/{Spots.Length}";

    public override Vector3? Target => Enumerable.Range(0, Spots.Length).Where(i => _things[i])
        .OrderBy(i => (Spots[i] - Player).sqrMagnitude).Select(i => (Vector3?) Spots[i] + Vector3.up * 2f).FirstOrDefault();

    public override void Begin()
    {
        for (var i = 0; i < Spots.Length; i++)
            _things[i] = Own(Props.Add(_model, Spots[i], _yaw + (i * 37 % 11 - 5) * 2f, 1f, false));
    }

    public override bool Update()
    {
        for (var i = 0; i < Spots.Length; i++)
        {
            if (!_things[i]) continue;
            var place = new Vector3(Spots[i].x, (SnowAt(Spots[i]) ?? Spots[i].y) + .4f, Spots[i].z);
            _things[i].transform.position = place;
            if ((Player - place).magnitude > Radius + 1.5f) continue;
            var thing = _things[i];
            _things[i] = null;
            _found++;
            Props.Fly(thing.transform, Player + Velocity * .3f + Vector3.up * (Radius + .5f), UnityEngine.Random.rotation, .32f, 1.4f,
                () => UnityEngine.Object.Destroy(thing), thing.transform.localScale * .3f);
            Sounds.Vary("knock", .6f, 1f + _found * .08f);
            Chime(1f + _found * .1f);
            Smoke.Dust(place, .6f, 8);
        }

        return _found == Spots.Length;
    }
}

/// Something sings under the snow. The closer, the quicker and the brighter.
public class Listen : Step
{
    private const float Heard = 60f;
    private const float Here = 2.6f;

    public readonly Vector3 Spot;
    private readonly Vector3 _area;
    private float _next;
    private float _nearest = float.MaxValue;
    private float _lost;

    /// `area` is where the marker sends whoever goes too far away.
    public Listen(string title, Vector2 spot, Vector2 area)
    {
        Title = title;
        Spot = Story.NaturalGround(spot.x, spot.y);
        _area = Story.NaturalGround(area.x, area.y);
    }

    public bool IsFound { get; private set; }
    private float Distance => FlatDistance(Player, Spot);
    public override string Progress => Distance switch {< 7f => "HOT!", < 14f => "warm", < 24f => "lukewarm", < 38f => "cold", _ => "freezing"};
    public override Vector3? Target => Distance > Heard ? _area + Vector3.up * 6f : null;

    public override bool Update()
    {
        var distance = Distance;
        if (distance > Heard) return false;
        if (distance < _nearest - 1f) (_nearest, _lost) = (distance, 0f);
        _lost += Time.deltaTime;
        _next -= Time.deltaTime;
        if (_next <= 0f)
        {
            var near = 1f - Mathf.InverseLerp(Here, 46f, distance);
            _next = Mathf.Lerp(1.5f, .16f, near * near);
            SfxManager.Instance.PlaySfxWithPitch("seedPickup", Mathf.Lerp(.12f, .7f, near), Mathf.Lerp(.7f, 1.9f, near));

            // Those who can't hear it can see it, once they are close or have looked for a long time.
            if (distance < 9f || _lost > 30f)
                Firework.Sparkle(new Vector3(Spot.x, (SnowAt(Spot) ?? Spot.y) + .3f, Spot.z), 3, _lost > 30f ? 12 : 3, _lost > 30f ? 2f : .7f);
        }

        if (distance > Here) return false;
        IsFound = true;
        Sounds.Play("harp", .5f, 1.2f);
        return true;
    }
}

/// Stay in the air below the kite.
public class StayUp : Step
{
    private readonly float _seconds;
    private float _best;
    private float _flown;

    public StayUp(string title, float seconds)
    {
        Title = title;
        _seconds = seconds;
    }

    public override string Progress => $"{Mathf.Min(_seconds, Mathf.Max(_best, _flown)):0.0}/{_seconds:0} s";

    public override bool Update()
    {
        _flown = Ball.Gliding ? _flown + Time.deltaTime : 0f;
        _best = Mathf.Max(_best, _flown);
        return _best >= _seconds;
    }
}

/// Warm air rises over the hearths.
public class RideWarmAir : Step
{
    public readonly Vector3 Hearth;
    public readonly float Height;

    public RideWarmAir(string title, Vector3 hearth, float height)
    {
        Title = title;
        Hearth = hearth;
        Height = height;
    }

    public override string Progress => $"{Mathf.Clamp(Player.y - Hearth.y, 0f, Height):0}/{Height:0} m";
    public override Vector3? Target => Hearth + Vector3.up * 5f;
    public override bool Update() => Ball.Gliding && Player.y - Hearth.y > Height;
}

/// Hoops in the sky, in any order.
public class FlyThrough : Step
{
    private const float Size = 1.9f;
    private const float Open = 3.9f;

    public readonly Vector3[] Hoops;
    private readonly GameObject[] _rings;
    private int _done;
    private Vector3 _last;

    public FlyThrough(string title, params Vector3[] hoops)
    {
        Title = title;
        Hoops = hoops;
        _rings = new GameObject[hoops.Length];
    }

    public bool IsLeft(int i) => _rings[i];
    public override string Progress => $"{_done}/{Hoops.Length}";

    public override Vector3? Target => Enumerable.Range(0, Hoops.Length).Where(IsLeft).Select(i => (Vector3?) Hoops[i]).FirstOrDefault();

    public override void Begin()
    {
        for (var i = 0; i < Hoops.Length; i++)
        {
            var way = Hoops[Mathf.Min(i + 1, Hoops.Length - 1)] - Hoops[Mathf.Max(0, i - 1)];
            _rings[i] = Own(Props.Add("Ring", Hoops[i], Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, Size));
        }

        _last = Player;
    }

    public override bool Update()
    {
        var from = _last;
        _last = Player;
        var path = _last - from;
        if (path.sqrMagnitude > 100f) return false;
        for (var i = 0; i < Hoops.Length; i++)
        {
            if (!IsLeft(i)) continue;
            var t = path.sqrMagnitude < .0001f ? 0f : Mathf.Clamp01(Vector3.Dot(Hoops[i] - from, path) / path.sqrMagnitude);
            if ((from + path * t - Hoops[i]).magnitude > Open) continue;
            Props.Vanish(_rings[i]);
            _rings[i] = null;
            _done++;
            for (var k = 0; k < 2; k++) Firework.Sparkle(Hoops[i], i + k, 16, 2f);
            Chime(.9f + _done * .09f);
            Sounds.Play("whoosh", .4f, 1.3f);
        }

        return _done == Hoops.Length;
    }
}
