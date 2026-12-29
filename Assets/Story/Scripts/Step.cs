using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AfterTheFire;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEngine;

/// One thing to do in a quest. Things that belong to the step go away with it. What should last is added by the chapter
/// after the step, so that a saved game can be restored by walking through the chapter again.
public abstract class Step
{
    /// What the player reads. Steps without a title wait in silence.
    public string Title;

    /// Which part of the quest's plan this belongs to.
    public string Part;

    /// For steps that wait: what the book says about it.
    public string Waiting;

    public virtual string Progress => null;

    /// Where the marker points.
    public virtual Vector3? Target => null;

    private readonly List<GameObject> _props = new();

    public virtual void Begin()
    {
    }

    /// Returns true when the step is done.
    public abstract bool Update();

    public virtual void End()
    {
        // One after the other.
        var i = 0;
        foreach (var prop in _props)
            if (prop) Props.Vanish(prop, i++ * .06f);
        _props.Clear();
    }

    protected GameObject Own(GameObject prop)
    {
        _props.Add(prop);
        return prop;
    }

    protected static Vector3 Player => GameWorld.GetPlayer<LocalTransform>().Position;
    protected static Vector3 Velocity => GameWorld.GetPlayer<PhysicsVelocity>().Linear;
    protected static Ball Ball => GameWorld.GetPlayer<Ball>();
    protected static bool IsBall => GameWorld.GetPlayer<Player>().Mode == PlayerMode.Ball;
    protected static float Radius => GameWorld.GetPlayer<LocalTransform>().Scale * .5f;

    protected static float FlatDistance(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    /// Height of the snow as it is now, or null where none is loaded.
    protected static float? SnowAt(Vector3 position)
    {
        var world = new float2(position.x, position.z);
        var snow = GameWorld.Snow;
        return snow.IsLoaded(world) ? snow.HeightAt(world) : null;
    }

    protected static void Chime(float pitch = 1f) => SfxManager.Instance.PlaySfxWithPitch("seedPickup", .8f, pitch);
}

public static class StepExtensions
{
    /// Says which part of the plan a step belongs to.
    public static T For<T>(this T step, string part) where T : Step
    {
        step.Part = part;
        return step;
    }

    /// What the book says while the step waits.
    public static Step Note(this Step step, string text)
    {
        step.Waiting = text;
        return step;
    }
}

/// Waits for something that happens elsewhere in the story.
public class Until : Step
{
    private readonly Func<bool> _condition;
    public Until(Func<bool> condition) => _condition = condition;
    public override bool Update() => _condition();
}

/// Go and talk to someone.
public class Talk : Step
{
    public readonly Person Who;
    public readonly string[] Lines;
    private bool _done;

    public Talk(Person who, string title, params string[] lines)
    {
        Who = who;
        Title = title;
        Lines = lines;
    }

    public override Vector3? Target => Who.Body ? Who.Body.transform.position + Vector3.up * 2.5f : null;
    public override bool Update() => _done;

    public IEnumerator Run()
    {
        yield return Story.Instance.Dialogue.Say(Lines);
        _done = true;
    }
}

/// Something that plays by itself: a conversation on the spot, a look around, or both.
public class Scene : Step
{
    private readonly Func<IEnumerator> _play;
    private bool _done;

    public Scene(Func<IEnumerator> play) => _play = play;
    public Scene(params string[] lines) => _play = () => Story.Instance.Dialogue.Say(lines);

    public override void Begin() => Story.Instance.StartCoroutine(Play());
    public override bool Update() => _done;

    private IEnumerator Play()
    {
        while (!Story.Instance.IsReady || Story.Instance.InScene || Story.Instance.HasShows || Story.Instance.Dialogue.IsOpen)
            yield return null;
        Story.Instance.InScene = true;
        yield return _play();
        Story.Instance.InScene = false;
        _done = true;
    }
}

public class PutOutFires : Step
{
    private readonly global::Island _island;
    public global::Island Island => _island;

    public PutOutFires(global::Island island, string title)
    {
        _island = island;
        Title = title;
    }

    private IEnumerable<global::DeadTree> Burning => _island.trees.Where(tree => tree &&
        GameWorld.Entities.Exists(tree.Entity) &&
        GameWorld.Entities.GetComponentData<AfterTheFire.DeadTree>(tree.Entity).State == DeadTreeState.Burning);

    public override string Progress => $"{_island.State.TreesExtinguished}/{_island.State.TreesTotal}";

    public override Vector3? Target => Burning.OrderBy(tree => (tree.transform.position - Player).sqrMagnitude)
        .Select(tree => (Vector3?) tree.transform.position + Vector3.up * 5f).FirstOrDefault();

    public override bool Update() => _island.State.State != IslandState.OnFire;
}

public class PlantTrees : Step
{
    private readonly global::Island _island;
    public global::Island Island => _island;

    private readonly string _plant;

    public PlantTrees(global::Island island, string title)
    {
        _island = island;
        Title = _plant = title;
    }

    private static bool HasCones => GameWorld.GetPlayer<AfterTheFire.Inventory>().PineCones > 0;
    public override string Progress => $"{Mathf.Min(_island.State.TreesPlanted, _island.State.TreesNeeded)}/{_island.State.TreesNeeded}";
    public override Vector3? Target =>
        HasCones ? _island.npc.transform.position + Vector3.up * 2.5f : GreenTrees.NearestCone(Player);

    public override bool Update()
    {
        // Says how to get cones as long as there are none, and what to do with them once there are.
        Title = HasCones ? _plant + ". Stand up on the grass and press {throw}" : "Get pine cones: run a big ball into a green tree";
        return _island.State.State == IslandState.LushGreens;
    }
}

/// Collect logs, carry them somewhere, and hand them over.
public class BringLogs : Step
{
    private const float Near = 5f;
    private const float Thick = .4f;

    public readonly int Amount;
    public readonly Vector3 Place;
    private readonly string _offer;
    private bool _busy;
    private bool _done;

    public BringLogs(string title, string offer, int amount, Vector3 place)
    {
        Title = title;
        _offer = offer;
        Amount = amount;
        Place = place;
    }

    private static int Logs => GameWorld.GetPlayer<AfterTheFire.Inventory>().Logs;
    public override string Progress => $"{Mathf.Min(Logs, Amount)}/{Amount}";
    public override Vector3? Target => Logs >= Amount ? Place + Vector3.up * 2f : null;

    public override bool Update()
    {
        if (_busy) return _done;
        if (Logs < Amount || (Player - Place).magnitude > Near + Radius || !Story.Instance.Offer(_offer)) return false;
        _busy = true;
        Story.Instance.StartCoroutine(HandOver());
        return false;
    }

    /// They end up in a pile, three in the bottom row.
    private IEnumerator HandOver()
    {
        var away = Vector3.ProjectOnPlane(Player - Place, Vector3.up);
        var toPlayer = away.magnitude < .3f ? Vector3.forward : away.normalized;
        var along = Vector3.Cross(Vector3.up, toPlayer);
        var spot = Place + toPlayer * Mathf.Min(1.3f, away.magnitude * .5f) + along * 1.6f;
        var pile = Props.Ground(spot.x, spot.z);
        pile.y = Mathf.Max(pile.y, Place.y - 1f);
        (Vector3, Quaternion) InPile(int i)
        {
            var (row, before) = (0, 0);
            for (var width = 4; i - before >= width && width > 1; width--) (row, before) = (row + 1, before + width);
            var side = i - before - (4 - row - 1) * .5f;
            return (pile + toPlayer * (side * Thick) + Vector3.up * (Thick * (.5f + row * .87f)),
                Quaternion.LookRotation(Quaternion.Euler(0f, UnityEngine.Random.Range(-5f, 5f), 0f) * along));
        }

        yield return Story.Instance.HandOver(Amount, () =>
        {
            GameManager.Instance.playerInventory.ConsumeWoodUpToAmount(1);
            return Own(Props.Copy(ItemKind.Log));
        }, InPile, pile, (i, _) =>
        {
            Sounds.Vary("knock", .6f, .7f + i * .05f);
            Smoke.Dust(InPile(i).Item1, .2f, 3);
        });
        _done = true;
    }
}

public class GoTo : Step
{
    public readonly Vector3 Place;
    private readonly float _radius;

    /// The height doesn't matter.
    public bool Flat;

    /// What the player gets to do there. Without it, getting there is enough.
    public string Ask;

    public GoTo(string title, Vector3 place, float radius = 5f)
    {
        Title = title;
        Place = place;
        _radius = radius;
    }

    public override Vector3? Target => Place + Vector3.up * (Flat ? 12f : 2f);
    public override bool Update() => (Flat ? FlatDistance(Player, Place) : (Player - Place).magnitude) < _radius &&
                                     (Ask == null || Story.Instance.Offer(Ask));
}

/// Roll until the ball is big enough.
public class GrowBall : Step
{
    private readonly float _growth;

    public GrowBall(string title, float growth)
    {
        Title = title;
        _growth = growth;
    }

    public override string Progress => $"{Mathf.Min(100, (int) (Ball.Growth / _growth * 100f))}%";
    public override bool Update() => IsBall && Ball.Growth >= _growth;
}

/// Small fires that snow puts out. The ball has to be big enough.
public class Douse : Step
{
    private const float EnoughSnow = .2f;
    private const float Reach = 1.5f;

    public readonly Vector3[] Fires;
    private readonly GameObject[] _flames;
    private int _out;
    private float _complained;

    public Douse(string title, params Vector3[] fires)
    {
        Title = title;
        Fires = fires;
        _flames = new GameObject[fires.Length];
    }

    public override string Progress => $"{_out}/{Fires.Length}";

    public override Vector3? Target => Fires.Where((_, i) => _flames[i]).OrderBy(fire => (fire - Player).sqrMagnitude)
        .Select(fire => (Vector3?) fire + Vector3.up * 3.5f).FirstOrDefault();

    public override void Begin()
    {
        for (var i = 0; i < Fires.Length; i++) _flames[i] = Own(Story.AddFlame(Fires[i] + Vector3.up * .8f, 2.4f));
    }

    public override bool Update()
    {
        for (var i = 0; i < Fires.Length; i++)
        {
            if (!_flames[i] || !IsBall || (Player - Fires[i]).magnitude > Reach + Radius) continue;
            if (Ball.Growth < EnoughSnow)
            {
                if (Time.time - _complained > 6f) Story.Instance.Hud.Hint("Too little snow! Roll up a bigger ball first");
                _complained = Time.time;
                continue;
            }

            Props.Vanish(_flames[i]);
            _flames[i] = null;
            _out++;
            for (var k = 0; k < 2; k++) Smoke.Hiss(Fires[i] + Vector3.up * k, k * .2f);
            Firework.Sparkle(Fires[i] + Vector3.up, 2, 12);
            SfxManager.Instance.PlaySfx("collideWithTreeFire", .6f, true);
        }

        return _out == Fires.Length;
    }
}

/// Something lies buried in the snow. Any way of getting down to it counts.
public class DigUp : Step
{
    private const float Reach = .3f;
    private const float Beside = .7f;

    public readonly Vector3 Spot;
    public readonly float Depth;
    private readonly string _model;
    private float _bottom;
    private GameObject _flag;
    private GameObject _thing;
    private float _found;

    public DigUp(string title, string model, float x, float z, float depth)
    {
        Title = title;
        _model = model;
        Depth = depth;
        Spot = Story.NaturalGround(x, z);
    }

    public override Vector3? Target => Spot + Vector3.up * 1.5f;

    public override void Begin()
    {
        _bottom = Mathf.Max(SnowField.Floor, Spot.y - Depth);
        _flag = Own(Props.Add("DigSpot", Spot + new Vector3(1.3f, 0f, 1.3f)));
        _thing = Own(Props.Add(_model, new Vector3(Spot.x, _bottom - .1f, Spot.z), 30f, 1.2f));
        _thing.transform.rotation = Quaternion.Euler(20f, 30f, 25f);
    }

    public override bool Update()
    {
        if (_found > 0f)
        {
            // Hold it up for a moment.
            _found += Time.deltaTime;
            _thing.transform.SetPositionAndRotation(
                Vector3.Lerp(_thing.transform.position, Player + Vector3.up * (Radius + 1.3f), Time.deltaTime * 6f),
                Quaternion.Euler(0f, Time.time * 200f, 0f));
            return _found > 1.6f;
        }

        if (FlatDistance(Player, Spot) > 6f || Lowest() > _bottom + Reach) return false;
        _found = .01f;
        Smoke.Dust(Spot, .7f, 12);
        Firework.Sparkle(_thing.transform.position + Vector3.up, 0, 22);
        Chime(1.2f);
        SfxManager.Instance.PlaySfx("success", .3f);
        return false;
    }

    /// A hole right next to it will do.
    private float Lowest()
    {
        var lowest = SnowAt(Spot) ?? float.MaxValue;
        for (var i = 0; i < 8; i++)
            lowest = Mathf.Min(lowest, SnowAt(Spot + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * Beside) ?? float.MaxValue);
        return lowest;
    }
}

/// Something hangs too high to jump for. Snow makes the ground higher.
public class Reach : Step
{
    private const float Near = .7f;

    public readonly Vector3 Place;
    private readonly string _model;
    private GameObject _thing;
    private float _got;

    public Reach(string title, string model, Vector3 place)
    {
        Title = title;
        _model = model;
        Place = place;
    }

    public override Vector3? Target => Place + Vector3.up * .8f;
    public override void Begin() => _thing = Own(Props.Add(_model, Place, 0f, 1.2f));

    public override bool Update()
    {
        if (_got > 0f)
        {
            _got += Time.deltaTime;
            _thing.transform.SetPositionAndRotation(
                Vector3.Lerp(_thing.transform.position, Player + Vector3.up * (Radius + 1.3f), Time.deltaTime * 6f),
                Quaternion.Euler(0f, Time.time * 200f, 0f));
            return _got > 1.6f;
        }

        // Swings a little, so that it can be seen.
        _thing.transform.rotation = Quaternion.Euler(Mathf.Sin(Time.time * 1.7f) * 9f, 20f, Mathf.Cos(Time.time * 1.3f) * 9f);
        if (!IsBall || (Player - Place).magnitude > Radius + Near) return false;
        _got = .01f;
        Firework.Sparkle(Place, 0, 22);
        Chime(1.2f);
        SfxManager.Instance.PlaySfx("success", .3f);
        return false;
    }
}

/// A hole across a road has to be filled with snow, up to the edge and as wide as a sled.
public class FillHole : Step
{
    private const float Reach = 2.9f;
    private const float Depth = 1.9f;
    private const float HalfRoad = .8f;
    private const float Tolerance = .4f;

    /// A few bumps are fine for a sled.
    private const float Enough = .9f;

    public readonly Vector3 Middle;
    public readonly Vector3 Along;
    private readonly List<Vector3> _road = new();
    private float[] _before;
    private float _filled;

    /// `along` is the way the road goes.
    public FillHole(string title, Vector2 middle, Vector2 along)
    {
        Title = title;
        Middle = Story.NaturalGround(middle.x, middle.y);
        Along = new Vector3(along.x, 0f, along.y).normalized;
    }

    public override string Progress => $"{(int) (Mathf.Min(1f, _filled / Enough) * 100f)}%";
    public override Vector3? Target => Middle + Vector3.up * 1.5f;

    private Vector3 Across => Vector3.Cross(Vector3.up, Along);

    public override void Begin()
    {
        for (var along = -Reach; along <= Reach; along += .65f)
        for (var across = -HalfRoad; across <= HalfRoad; across += HalfRoad)
        {
            var spot = Middle + Along * along + Across * across;
            _road.Add(Story.NaturalGround(spot.x, spot.z));
        }

        foreach (var side in new[] {-1f, 1f})
            Own(Props.Add("DigSpot", Middle + Along * (Reach + .8f) + Across * side * (HalfRoad + .9f)));
    }

    private void Melt() => GameWorld.Entities.GetBuffer<SnowStamp>(GameWorld.Player).Add(new SnowStamp
        {Kind = SnowStampKind.Melt, Position = new float2(Middle.x, Middle.z), Size = Reach, Depth = Depth});

    private bool _melted;

    public override bool Update()
    {
        if (!_road.All(spot => SnowAt(spot) != null)) return false;
        if (!_melted)
        {
            // A saved game remembers the hole, and what has been filled in.
            _melted = true;
            if (SnowAt(Middle) > Middle.y - Tolerance) Melt();
            return false;
        }

        // Near the hole the ball fills it up before it builds anything.
        var ball = GameWorld.GetPlayer<Ball>();
        ball.Levelling = (Player - Middle).sqrMagnitude < 49f && _filled < Enough;
        GameWorld.SetPlayer(ball);

        // The hole is there after the next step of the simulation.
        if (_before == null && SnowAt(Middle) > Middle.y - Tolerance) return false;
        if (_before == null)
        {
            // Only what is missing counts.
            _road.RemoveAll(spot => SnowAt(spot) > spot.y - Tolerance);
            _before = _road.Select(spot => SnowAt(spot)!.Value).ToArray();
            if (_road.Count == 0) return true;
        }

        _filled = _road.Select((spot, i) => Mathf.InverseLerp(_before[i], spot.y - Tolerance, SnowAt(spot)!.Value)).Average();
        if (_filled < Enough) return false;
        ball.Levelling = false;
        GameWorld.SetPlayer(ball);
        return true;
    }
}

/// The wind blows from one side. Snow in its way stops it, wherever and however it is piled up.
public class Shelter : Step
{
    private const int Gusts = 9;
    private const float Spread = 50f;
    private const float Nearest = 1.6f;
    private const float Farthest = 11f;
    private const float Speed = 15f;
    private const float Pause = .04f;
    private const float Enough = .85f;

    public readonly Vector3 Spot;
    private readonly float _height;
    private readonly float?[] _stoppedAt = new float?[Gusts];
    private ParticleSystem _wind;
    private float _from;
    private float _next;

    /// `height` is how far above the snow the shelter has to reach.
    public Shelter(string title, Vector3 spot, float height)
    {
        Title = title;
        Spot = spot;
        _height = height;
    }

    public override string Progress => $"{(int) (Mathf.Min(1f, Stopped / Enough) * 100f)}%";
    private float Stopped => _stoppedAt.Count(gust => gust != null) / (float) Gusts;

    /// Towards where gust number `i` comes from.
    public Vector3 Way(int i) => Quaternion.Euler(0f, _from + Mathf.Lerp(-Spread, Spread, i / (Gusts - 1f)), 0f) * Vector3.forward;
    public bool IsStopped(int i) => _stoppedAt[i] != null;

    public override Vector3? Target
    {
        get
        {
            var open = Enumerable.Range(0, Gusts).Where(i => !IsStopped(i)).ToArray();
            return open.Length == 0 ? null : Spot + Way(open[open.Length / 2]) * 4f + Vector3.up * 2f;
        }
    }

    public override void Begin()
    {
        // From the side that lies most open.
        var best = float.MaxValue;
        for (var from = 0f; from < 360f; from += 30f)
        {
            var sheltered = 0f;
            for (var i = 0; i < Gusts; i++)
            for (var distance = Nearest; distance < Farthest; distance += 1f)
            {
                var spot = Spot + Quaternion.Euler(0f, from + Mathf.Lerp(-Spread, Spread, i / (Gusts - 1f)), 0f) * Vector3.forward * distance;
                sheltered += Mathf.Max(0f, Story.NaturalGround(spot.x, spot.z).y - Spot.y);
            }

            if (sheltered >= best) continue;
            best = sheltered;
            _from = from;
        }
    }

    public override bool Update()
    {
        for (var i = 0; i < Gusts; i++) _stoppedAt[i] = Stop(i);
        Blow();
        return Stopped >= Enough;
    }

    /// How far from the spot the snow stops a gust, coming from outside.
    private float? Stop(int gust)
    {
        for (var distance = Farthest; distance > Nearest; distance -= .25f)
            if (SnowAt(Spot + Way(gust) * distance) > Spot.y + _height)
                return distance;
        return null;
    }

    /// Every streak flies until it hits snow, so it shows where the wind still gets through.
    private void Blow()
    {
        _wind ??= CreateWind();
        for (_next -= Time.deltaTime; _next < 0f; _next += Pause)
        {
            var gust = UnityEngine.Random.Range(0, Gusts);
            var start = Farthest + 5f;
            var spot = Spot + Way(gust) * start + Vector3.up * UnityEngine.Random.Range(.3f, _height + .3f);
            spot.y = Mathf.Max(spot.y, (SnowAt(spot) ?? 0f) + .3f);
            _wind.Emit(new ParticleSystem.EmitParams
            {
                position = spot, velocity = -Way(gust) * Speed, startLifetime = (start - (_stoppedAt[gust] ?? -3f)) / Speed
            }, 1);
        }
    }

    private ParticleSystem CreateWind()
    {
        var wind = Own(new GameObject("Wind")).AddComponent<ParticleSystem>();
        var emission = wind.emission;
        emission.enabled = false;
        var main = wind.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startSize = .13f;
        main.startColor = new Color(1f, 1f, 1f, .7f);
        var look = wind.GetComponent<ParticleSystemRenderer>();
        look.sharedMaterial = Story.Instance.assets.smoke;
        look.renderMode = ParticleSystemRenderMode.Stretch;
        look.velocityScale = .16f;
        look.lengthScale = 1f;
        return wind;
    }
}

/// Pile up a hill somewhere around a spot. Only the height of the top counts.
public class BuildHill : Step
{
    private const float Radius = 7f;

    public readonly Vector3 Spot;
    public readonly float Height;
    private float _top;

    public BuildHill(string title, Vector2 spot, float height)
    {
        Title = title;
        Spot = Story.NaturalGround(spot.x, spot.y);
        Height = height;
    }

    public override string Progress => $"{Mathf.Clamp(_top, 0f, Height):0.0}/{Height:0.0} m";
    public override Vector3? Target => Spot + Vector3.up * (Height + 1f);

    public override void Begin()
    {
        // The flag shows how high it has to be.
        Own(Props.Add("DigSpot", Spot + Vector3.up * (Height - 1.1f)));
    }

    public override bool Update()
    {
        if (FlatDistance(Player, Spot) > 30f) return false;
        _top = Top(Spot).y - Spot.y;
        return _top >= Height;
    }

    /// The highest snow around.
    public static Vector3 Top(Vector3 spot)
    {
        var top = spot;
        for (var x = -Radius; x <= Radius; x += .5f)
        for (var z = -Radius; z <= Radius; z += .5f)
        {
            var place = spot + new Vector3(x, 0f, z);
            if (x * x + z * z <= Radius * Radius && SnowAt(place) is { } height && height > top.y)
                top = new Vector3(place.x, height, place.z);
        }

        return top;
    }
}

/// Pine cones only fall when a big ball runs into a green tree.
public class ShakeCones : Step
{
    private readonly int _amount;

    public ShakeCones(string title, int amount)
    {
        Title = title;
        _amount = amount;
    }

    public override string Progress => $"{Mathf.Min(Cones, _amount)}/{_amount}";
    public override Vector3? Target => GreenTrees.NearestCone(Player);
    public override bool Update() => Cones >= _amount;
    private static int Cones => GameWorld.GetPlayer<AfterTheFire.Inventory>().PineCones;
}

/// Draw something by rolling through the snow.
public class Draw : Step
{
    private const float Reach = 2f;

    public readonly Vector3[] Dots;
    private readonly GameObject[] _marks;
    private int _left;

    public Draw(string title, IEnumerable<Vector2> dots)
    {
        Title = title;
        Dots = dots.Select(dot => Story.NaturalGround(dot.x, dot.y)).ToArray();
        _marks = new GameObject[Dots.Length];
        _left = Dots.Length;
    }

    public override string Progress => $"{Dots.Length - _left}/{Dots.Length}";

    public override Vector3? Target => Enumerable.Range(0, Dots.Length).Where(i => _marks[i])
        .OrderBy(i => (Dots[i] - Player).sqrMagnitude).Select(i => (Vector3?) Dots[i] + Vector3.up).FirstOrDefault();

    /// Points along a line through the corners, evenly spread.
    public static IEnumerable<Vector2> Outline(float spacing, params Vector2[] corners)
    {
        for (var i = 0; i + 1 < corners.Length; i++)
        {
            var steps = Mathf.Max(1, Mathf.RoundToInt((corners[i + 1] - corners[i]).magnitude / spacing));
            for (var s = 0; s < steps; s++) yield return Vector2.Lerp(corners[i], corners[i + 1], (float) s / steps);
        }

        yield return corners[^1];
    }

    public override void Begin()
    {
        for (var i = 0; i < Dots.Length; i++) _marks[i] = Own(Props.Add("Dot", Dots[i], 0f, .8f));
    }

    public override bool Update()
    {
        if (!IsBall) return false;
        for (var i = 0; i < Dots.Length; i++)
        {
            if (!_marks[i]) continue;
            if (SnowAt(Dots[i]) is { } height) _marks[i].transform.position = new Vector3(Dots[i].x, height + .1f, Dots[i].z);
            if (FlatDistance(Player, Dots[i]) > Reach || Mathf.Abs(Player.y - _marks[i].transform.position.y) > 2f) continue;
            Firework.Sparkle(_marks[i].transform.position, 0, 7);
            Props.Vanish(_marks[i]);
            _marks[i] = null;
            _left--;
            Chime(.8f + .8f * (Dots.Length - _left) / Dots.Length);
        }

        return _left == 0;
    }
}

/// Bring a snowball of a certain size and leave it there.
public class LeaveBall : Step
{
    /// The ball that was left last, for whatever is made of it.
    public static (Vector3 place, float size) Left { get; private set; }

    public readonly Vector3 Place;
    public readonly float Growth;

    public LeaveBall(string title, Vector3 place, float growth)
    {
        Title = title;
        Place = place;
        Growth = growth;
    }

    public override string Progress => $"{Mathf.Min(100, (int) (Ball.Growth / Growth * 100f))}%";
    public override Vector3? Target => Place + Vector3.up * 2f;
    public override void Begin() => Own(Props.Add("Dot", Place + Vector3.up * .3f, 0f, 1.6f));

    public override bool Update()
    {
        if (!IsBall || FlatDistance(Player, Place) > 3.4f || Ball.Growth < Growth ||
            !Story.Instance.Offer("Press {use} to put your snow here")) return false;
        Left = (Player, Radius * 2f);

        // The hedgehog hops out, but stays rolled up.
        var input = GameWorld.GetPlayer<AfterTheFire.PlayerInput>();
        input.SwitchModePressed = false;
        GameWorld.SetPlayer(input);
        var ball = Ball;
        ball.Snow = 0f;
        GameWorld.SetPlayer(ball);
        var velocity = GameWorld.GetPlayer<PhysicsVelocity>();
        var away = Player - Place;
        away.y = 0f;
        velocity.Linear = (away.sqrMagnitude > .01f ? away.normalized : Vector3.back) * 6f + Vector3.up * 5f;
        GameWorld.SetPlayer(velocity);
        SfxManager.Instance.PlaySfx("collideWithTreeFire", .5f);
        Sounds.Play("whoosh", .5f, .8f);
        return true;
    }
}

/// Roll through the gates in order before the time runs out.
public class Race : Step
{
    private const float GateWidth = 3.2f;

    public readonly Vector3[] Gates;
    private readonly float _seconds;
    private readonly GameObject[] _posts;
    private int _next;
    private float _left;

    public Race(string title, float seconds, params Vector2[] gates)
    {
        Title = title;
        _seconds = seconds / TouchControls.Pace.y;
        Gates = gates.Select(gate => Story.NaturalGround(gate.x, gate.y)).ToArray();
        _posts = new GameObject[Gates.Length];
    }

    public int Next => _next;
    public bool IsOn => _next > 0;
    public override string Progress => _next == 0 ? $"{_seconds:0}s" : $"{_next}/{Gates.Length} {_left:0.0}s";
    public override Vector3? Target => Gates[_next] + Vector3.up * 2.5f;

    public override void Begin()
    {
        for (var i = 0; i < Gates.Length; i++)
        {
            var from = Gates[Mathf.Max(0, i - 1)];
            var to = Gates[Mathf.Min(Gates.Length - 1, i + 1)];
            _posts[i] = Own(Props.Add("Gate", Gates[i], Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg));
        }

        _left = _seconds;
    }

    public override bool Update()
    {
        if (_next > 0)
        {
            _left -= Time.deltaTime;
            if (_left <= 0f)
            {
                _next = 0;
                _left = _seconds;
                SfxManager.Instance.PlaySfxWithPitch("collideWithTree", .5f, .7f);
                UIManager.Instance.ShowTemporarySubtitle("Too slow! Back to the first gate");
                return false;
            }
        }

        if (FlatDistance(Player, Gates[_next]) > GateWidth) return false;
        Chime(1f + _next * .06f);
        Props.Bump(_posts[_next]);
        Firework.Sparkle(Player + Vector3.up, _next, 14, 1.4f);
        return ++_next == Gates.Length;
    }
}

/// Hit every target with a thrown snowball.
public class HitTargets : Step
{
    private const float Size = 1.7f;

    public readonly Vector3[] Targets;
    private readonly GameObject[] _boards;

    public HitTargets(string title, params Vector2[] spots)
    {
        Title = title;
        Targets = spots.Select(spot => Story.NaturalGround(spot.x, spot.y) + Vector3.up * 2.2f).ToArray();
        _boards = new GameObject[Targets.Length];
    }

    public override string Progress => $"{_boards.Count(board => !board)}/{Targets.Length}";

    public override Vector3? Target => Enumerable.Range(0, Targets.Length).Where(i => _boards[i])
        .OrderBy(i => (Targets[i] - Player).sqrMagnitude).Select(i => (Vector3?) Targets[i] + Vector3.up).FirstOrDefault();

    public override void Begin()
    {
        for (var i = 0; i < Targets.Length; i++) _boards[i] = Own(Props.Add("Target", Targets[i] + Vector3.down * 2.2f));
    }

    public override bool Update()
    {
        using var query = GameWorld.Entities.CreateEntityQuery(typeof(Snowball), typeof(LocalTransform));
        using var balls = query.ToComponentDataArray<LocalTransform>(Unity.Collections.Allocator.Temp);
        for (var i = 0; i < Targets.Length; i++)
        {
            if (!_boards[i]) continue;
            var toPlayer = Player - Targets[i];
            _boards[i].transform.rotation = Quaternion.Euler(0f, Mathf.Atan2(toPlayer.x, toPlayer.z) * Mathf.Rad2Deg, 0f);
            foreach (var ball in balls)
            {
                if (((Vector3) ball.Position - Targets[i]).sqrMagnitude > Size * Size) continue;
                Firework.Sparkle(Targets[i], i, 18, 1.3f);
                Props.KnockOver(_boards[i]);
                _boards[i] = null;
                Chime(1f + .1f * i);
                SfxManager.Instance.PlaySfx("collideWithTreeFire", .5f, true);
                break;
            }
        }

        return _boards.All(board => !board);
    }
}

/// Fly through a hoop high above the snow.
public class JumpThrough : Step
{
    public readonly Vector3 Hoop;
    private readonly float _yaw;
    private Vector3 _last;

    public JumpThrough(string title, float x, float z, float height, float yaw)
    {
        Title = title;
        Hoop = Story.NaturalGround(x, z) + Vector3.up * height;
        _yaw = yaw;
    }

    public override Vector3? Target => Hoop + Vector3.up * 2.4f;

    public override void Begin()
    {
        Own(Props.Add("Ring", Hoop, _yaw));
        _last = Player;
    }

    public override bool Update()
    {
        // The ball moves fast, so check the line it travelled instead of only the end.
        var from = _last;
        _last = Player;
        var path = _last - from;
        var t = path.sqrMagnitude < .0001f ? 0f : Mathf.Clamp01(Vector3.Dot(Hoop - from, path) / path.sqrMagnitude);
        if ((from + path * t - Hoop).sqrMagnitude > 1.9f * 1.9f) return false;
        for (var i = 0; i < 3; i++) Firework.Sparkle(Hoop, i, 16, 1.8f);
        Sounds.Play("whoosh", .7f, 1.2f);
        Chime(1.5f);
        return true;
    }
}

/// Someone shy. Runs off when the player comes too fast, and stays for those who come slowly.
public class ApproachSlowly : Step
{
    private const float Notices = 13f;
    private const float Reached = 3.2f;
    private const float Calm = 6.5f;

    public readonly Vector3[] Places;
    private int _place;
    private float _scared;

    public ApproachSlowly(string title, params Vector2[] places)
    {
        Title = title;
        Places = places.Select(place => Story.NaturalGround(place.x, place.y) + Vector3.up * .9f).ToArray();
    }

    public Vector3 Current => Places[_place];
    public override Vector3? Target => Current + Vector3.up * 1.5f;
    public override void Begin() => Story.Instance.Ember.Appear(Places[0]);

    public override bool Update()
    {
        var distance = FlatDistance(Player, Current);
        if (Story.Instance.Ember.IsMoving) return false;
        _scared = distance < Notices && Velocity.magnitude > Calm ? _scared + Time.deltaTime : 0f;
        if (_scared > .25f)
        {
            _scared = 0f;
            _place = (_place + 1) % Places.Length;
            Story.Instance.Ember.RunTo(Current);
            SfxManager.Instance.PlaySfxWithPitch("gettingBug", .4f, 1.6f);
            UIManager.Instance.ShowTemporarySubtitle("Too fast. It got scared");
            return false;
        }

        return distance < Reached;
    }
}

/// Carry Ember inside the ball. The warmth melts the snow, so the ball has to keep rolling through fresh snow.
public class CarryEmber : Step
{
    /// Cubic metres of snow that melt per second, and the part of the ball that comes on top. Rolling through fresh snow
    /// gives more than this, whatever the size of the ball.
    private const float Melting = .15f;
    private const float MeltingShare = .13f;

    private const float Patience = 6f;
    private const float PickUpDistance = 2.5f;

    public readonly Vector3 From;
    public readonly Vector3 To;
    private float _cold;
    private bool _carrying;

    public CarryEmber(string title, Vector3 from, Vector3 to)
    {
        Title = title;
        From = from;
        To = to;
    }

    public bool Carrying => _carrying;
    public override string Progress => !_carrying ? null : _cold > 0f ? $"COLD! {Patience - _cold:0}" : null;
    public override Vector3? Target => (_carrying ? To : From) + Vector3.up * 2.5f;
    public override void Begin() => Story.Instance.Ember.Appear(From + Vector3.up * 1.2f);

    public override bool Update()
    {
        var ember = Story.Instance.Ember;
        if (!_carrying)
        {
            if (ember.IsMoving || FlatDistance(Player, From) > PickUpDistance + Radius || !IsBall) return false;
            _carrying = true;
            _cold = 0f;
            Chime(1.4f);
            ember.Ride();
            return false;
        }

        var ball = Ball;
        ball.Snow = Mathf.Max(0f, ball.Snow - (Melting + MeltingShare * ball.Snow) * Time.deltaTime);
        GameWorld.SetPlayer(ball);
        if (ball.Snow > .15f && IsBall)
        {
            _cold = 0f;
        }
        else
        {
            if (_cold == 0f) UIManager.Instance.ShowTemporarySubtitle("The snow has melted! Roll in fresh snow");
            _cold += Time.deltaTime;
        }

        if (_cold > Patience)
        {
            Drop();
            return false;
        }

        return FlatDistance(Player, To) < 3f + Radius && Mathf.Abs(Player.y - To.y) < 5f;
    }

    /// Ember can't stay any longer, and waits at the last fire.
    public void Drop()
    {
        if (!_carrying) return;
        _carrying = false;
        Story.Instance.Ember.RunTo(From + Vector3.up * 1.2f);
        UIManager.Instance.ShowTemporarySubtitle("Ember flew back to the last fire to get warm");
    }
}

/// Put beetles in the stew.
public class FillPot : Step
{
    private readonly int _amount;

    public FillPot(string title, int amount)
    {
        Title = title;
        _amount = amount;
    }

    public override string Progress => $"{Pot.Instance.Beetles}/{_amount}";
    public override Vector3? Target => GameWorld.GetPlayer<AfterTheFire.Inventory>().Beetles > 0
        ? Pot.Instance.transform.position + Vector3.up * 2.5f
        : null;

    public override bool Update()
    {
        var pot = Pot.Instance;
        var beetles = GameWorld.GetPlayer<AfterTheFire.Inventory>().Beetles;
        if (pot.IsNear && !pot.IsBusy && beetles > 0 &&
            Story.Instance.Offer($"Press {{use}} to put the {(beetles > 1 ? "beetles" : "beetle")} in the pot")) pot.TakeBeetles();
        return pot.Beetles >= _amount && !pot.IsBusy;
    }
}
