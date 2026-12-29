using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AfterTheFire;
using UnityEngine;

/// Things that the player gets to do and then to watch: handing over what they bring, houses that go up, and green that
/// comes back.
public partial class Story
{
    private const float StrokeTime = .15f;

    /// Something that waits to be watched. Nothing else happens until all of it has been shown.
    private readonly Queue<Func<IEnumerator>> _shows = new();
    public bool HasShows => _shows.Count > 0;

    private void Show(Func<IEnumerator> show)
    {
        if (!Restoring) _shows.Enqueue(show);
    }

    private IEnumerator RunShows()
    {
        InScene = true;
        while (_shows.Count > 0) yield return _shows.Dequeue()();
        yield return CutBack();
        InScene = false;
    }

    // ---- Offers ---------------------------------------------------------------------------------

    /// Things that can be done here, whatever the quests say.
    public readonly List<(Func<string> what, Action act)> Offers = new();
    private int _offeredIn = -1;

    /// Asks the player to press {use}. Call it every frame for as long as it can be done. True when they do.
    public bool Offer(string text)
    {
        if (InScene || HasShows || Dialogue.IsOpen || Journal.IsOpen || _offeredIn == Time.frameCount) return false;
        _offeredIn = Time.frameCount;
        Hud.Hint(text, .15f);
        if (!Ui.TalkPressed || Time.time - _spokeAt < .3f) return false;

        // The same key rolls the hedgehog up.
        if (GameWorld.GetPlayer<Player>().Mode == PlayerMode.Walking) HoldPlayer(false);
        Hud.HideHint();
        return true;
    }

    private void ShowOffers()
    {
        foreach (var (what, act) in Offers)
            if (what() is { } text && Offer(text))
                act();
    }

    /// Out of the ball and onto the feet, to have the hands free.
    public IEnumerator StandUp()
    {
        for (var t = 0f; t < .8f && GameWorld.GetPlayer<Player>().Mode == PlayerMode.Ball; t += Time.deltaTime)
        {
            var input = GameWorld.GetPlayer<AfterTheFire.PlayerInput>();
            input.SwitchModePressed = GameWorld.GetPlayer<Ground>().Touching;
            input.Move = default;
            GameWorld.SetPlayer(input);
            yield return null;
        }

        HoldPlayer(true);
    }

    /// The hedgehog throws things over, one by one.
    public IEnumerator HandOver(int count, Func<GameObject> make, Func<int, (Vector3 place, Quaternion turn)> to, Vector3 at,
        Action<int, GameObject> landed)
    {
        InScene = true;
        yield return StandUp();
        var way = Vector3.ProjectOnPlane(at - PlayerPosition, Vector3.up);
        if (way.magnitude > .2f) TurnPlayer(way);
        LookFromTheSide(PlayerPosition, at);
        yield return Pause(.5f);
        var left = count;
        for (var i = 0; i < count; i++)
        {
            var number = i;
            var (place, turn) = to(i);
            var thing = make();
            thing.transform.position = PlayerPosition + Vector3.up * .8f;
            Sounds.Vary("whoosh", .35f, 1.2f);
            Props.Fly(thing.transform, place, turn, .5f, 1.6f, () =>
            {
                left--;
                landed(number, thing);
            });
            yield return Pause(.17f);
        }

        while (left > 0) yield return null;
        yield return Pause(.5f);
        InScene = false;
        _lookedAway = true;
    }

    /// Something has just been handed over. The camera goes back, unless there is more to see.
    private bool _lookedAway;

    /// Both ends of something that is going on, from where nothing is in the way.
    private void LookFromTheSide(Vector3 a, Vector3 b, float more = 0f)
    {
        var middle = (a + b) * .5f + Vector3.up * .8f;
        var reach = 5f + (a - b).magnitude * .7f + more;
        var along = Vector3.ProjectOnPlane(b - a, Vector3.up).normalized;
        Look(BestView(middle, reach, .42f, Vector3.Cross(Vector3.up, along)), middle, Vector3.zero, .8f);
    }

    /// Tries all the way around. The side in front is a bit better, and so is the one where the camera is already.
    private static Vector3 BestView(Vector3 middle, float reach, float rise, Vector3 front, float inside = 0f)
    {
        var things = ThingsAround(middle, Instance.transform);
        var best = middle + (front + Vector3.up * rise).normalized * reach;
        var bestScore = float.NegativeInfinity;
        for (var angle = 0f; angle < 360f; angle += 22.5f)
        {
            var way = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            var direction = (way + Vector3.up * rise).normalized;
            var start = middle + direction * inside;
            var clear = Clear(start, direction, reach - inside) + inside;
            var spot = middle + direction * clear;
            var score = clear * 3f + Mathf.Abs(Vector3.Dot(way, front)) * 1.5f + Vector3.Dot(way, front) -
                        (spot - Camera.main.transform.position).magnitude * .05f - 5f * Hidden(things, spot, middle - Vector3.up * .5f);
            if (score <= bestScore) continue;
            (best, bestScore) = (spot, score);
        }

        return best;
    }

    /// Glides to a place nearby and cuts to one far away.
    private IEnumerator TravelTo(Vector3 from, Vector3 at, Vector3 drift, float glide = 1.1f)
    {
        var isNear = (from - PlayerPosition).magnitude < NearEnough * .8f && Streaming.Focus == null && Ui.Curtain < .5f &&
                     (from - Camera.main.transform.position).magnitude < 34f;
        if (!isNear)
        {
            yield return CutTo(from, at, drift);
            yield break;
        }

        Look(from, at, drift, glide);
        yield return Pause(glide * .8f);
    }

    // ---- Building -------------------------------------------------------------------------------

    /// Somebody builds this while the player watches. In a saved game it already stands there.
    private GameObject Construct(string model, Vector2 spot, float yaw, float scale, float radius, float height,
        Action<GameObject> finish = null)
    {
        var thing = Props.Add(model, Props.Ground(spot.x, spot.y), yaw, scale, false);
        if (radius > .5f) Props.Solid(thing, radius, height);
        if (Restoring)
        {
            finish?.Invoke(thing);
            return thing;
        }

        var size = thing.transform.localScale;
        thing.transform.localScale = Vector3.zero;
        Show(() => WatchItRise(thing.transform, size, Mathf.Max(.8f, radius) * scale, Mathf.Max(1.6f, height + radius) * scale, finish));
        return thing;
    }

    private IEnumerator WatchItRise(Transform thing, Vector3 size, float radius, float height, Action<GameObject> finish)
    {
        const int strokes = 6;
        var foot = thing.position;
        var middle = foot + Vector3.up * height * .5f;
        var view = BestView(middle, 4.5f + height * 1.5f + radius, .3f, thing.forward, radius + .6f);
        yield return TravelTo(view, middle, Vector3.Cross(Vector3.up, view - middle).normalized * .35f);
        yield return Pause(.35f);
        for (var i = 0; i < strokes; i++)
        {
            Sounds.Vary("knock", .8f, .75f + i * .09f);
            Smoke.Dust(foot, radius, 7);
            var (from, to) = (i / (float) strokes, (i + 1f) / strokes);
            for (var t = 0f; t < 1f && !Dialogue.AutoAdvance; t += Time.deltaTime / StrokeTime)
            {
                // Every stroke goes a little too far, and settles.
                var up = Mathf.LerpUnclamped(from, to, 1f + (t - 1f) * (t - 1f) * (2.7f * (t - 1f) + 1.7f));
                thing.localScale = new Vector3(size.x * (1.12f - up * .12f), size.y * up, size.z * (1.12f - up * .12f));
                yield return null;
            }

            yield return Pause(.13f + (i % 2) * .1f);
        }

        thing.localScale = size;
        SfxManager.Instance.PlaySfx("success", .35f);
        Firework.Sparkle(foot + Vector3.up * height, 0, 26, 1.6f);
        finish?.Invoke(thing.gameObject);
        yield return Pause(1.6f);
    }

    // ---- Green ----------------------------------------------------------------------------------

    /// The whole island turns green, starting from the trees that the player has planted.
    private void WatchTheGreen(global::Island island) => Show(() => GreenComesBack(island));

    private IEnumerator GreenComesBack(global::Island island)
    {
        // First the last cone. The green waits until the camera is there, see Island.
        HoldPlayer(true);
        yield return Pause(.9f);
        var bounds = island.islandMesh.bounds;
        var size = Mathf.Max(bounds.extents.x, bounds.extents.z);
        var middle = bounds.center;
        middle.y = Mathf.Lerp(bounds.min.y, bounds.max.y, .55f);
        var way = Vector3.ProjectOnPlane(Camera.main.transform.position - middle, Vector3.up);
        way = way.magnitude < 3f ? Vector3.back : way.normalized;

        // Not with a tree or the back of a mill in the picture.
        var things = ThingsAround(middle, _view ? _view.transform : transform, size * 1.5f, size);
        var from = Enumerable.Range(0, 16).Select(i =>
        {
            var side = Quaternion.Euler(0f, i * 22.5f, 0f) * way;
            var spot = middle + side * (size * .85f + 3f) + Vector3.up * (size * .5f + bounds.extents.y + 2f);
            var crowd = things.Sum(thing => Mathf.Clamp01(1f - Mathf.Sqrt(thing.SqrDistance(spot)) / 20f));
            return (spot, score: crowd * 4f - Vector3.Dot(side, way));
        }).OrderBy(view => view.score).First().spot;
        way = Vector3.ProjectOnPlane(from - middle, Vector3.up).normalized;

        // Big islands are seen from further away, through more of the haze.
        Mood.Haze = Mathf.Max(.25f, .4f * Mathf.Min(1f, 22f / size));
        yield return TravelTo(from, middle, Vector3.Cross(Vector3.up, way) * 1.1f + Vector3.up * .25f, 1.8f);
        for (var t = 0f; t < 3f && !island.IsGreen && !Dialogue.AutoAdvance; t += Time.deltaTime) yield return null;
        for (var t = 0f; t < 11f && Growth.IsBusy && !Dialogue.AutoAdvance; t += Time.deltaTime) yield return null;

        // The big chord: the whole island is green.
        foreach (Transform sapling in island.successObjects.transform)
            Firework.Sparkle(sapling.position + Vector3.up * 1.2f, 4, 14, 1.5f);
        yield return Pause(3.6f);
        Mood.Haze = 1f;
    }
}
