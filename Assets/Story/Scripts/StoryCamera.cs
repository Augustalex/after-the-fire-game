using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AfterTheFire;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEngine;

/// How the story is filmed: the title, conversations, and looking at things far away.
public partial class Story
{
    /// Snow this far from the player is always there.
    private const float NearEnough = 60f;

    private Viewpoint _view;

    private static WorldStreamingSystem Streaming =>
        World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<WorldStreamingSystem>();

    /// The middle of the snow that is loaded.
    public static float3 LoadedAround => Streaming.Focus ?? GameWorld.GetPlayer<LocalToWorld>().Position;

    private static Vector3 PlayerPosition => GameWorld.GetPlayer<LocalToWorld>().Position;

    // ---- Views ----------------------------------------------------------------------------------

    /// Looks from somewhere else until EndLook. The camera drifts a little every second.
    private void Look(Vector3 from, Vector3 at, Vector3 drift, float glide = 0f)
    {
        if (!_view) _view = new GameObject("View").AddComponent<Viewpoint>();
        CameraModeController.Instance.SetToPlayerCamera();
        _view.Set(from, at, drift, glide);
        FindFirstObjectByType<SnowCamera>().Override = _view.transform;
        HoldPlayer(true);
    }

    private void Look(Vector3 from, Vector3 at, float rise = .4f) => Look(from, at, Vector3.up * rise);

    /// Cuts to a place that may be too far away to have loaded yet.
    private IEnumerator CutTo(Vector3 from, Vector3 at, Vector3 drift)
    {
        if ((from - PlayerPosition).magnitude > NearEnough || Streaming.Focus != null)
        {
            yield return Fade(1f, .25f);
            Streaming.Focus = from;
            Look(from, at, drift);
            yield return WaitForWorld();
        }

        Look(from, at, drift);
        yield return Fade(0f, .3f);
    }

    private static IEnumerator WaitForWorld()
    {
        yield return null;
        yield return null;
        while (!Streaming.IsReady) yield return null;
        yield return null;
    }

    /// Back to the player. From nearby the camera glides, and else it cuts.
    private void EndLook()
    {
        if (!_view) return;
        var camera = FindFirstObjectByType<SnowCamera>();
        if ((_view.transform.position - PlayerPosition).magnitude < 25f) camera.GlideBack();
        else camera.Override = null;
        camera.Snap();
        DestroyImmediate(_view.gameObject);
        _view = null;
        HoldPlayer(false);
    }

    /// Back to the player from a place far away.
    private IEnumerator CutBack()
    {
        if (Streaming.Focus != null)
        {
            yield return Fade(1f, .25f);
            Streaming.Focus = null;
            yield return WaitForWorld();
        }

        EndLook();
        yield return Fade(0f, .4f);
    }

    private static IEnumerator Fade(float to, float seconds)
    {
        var from = Ui.Curtain;
        for (var t = 0f; t < 1f && !Dialogue.AutoAdvance && from != to; t += Time.unscaledDeltaTime / seconds)
        {
            Ui.Curtain = Mathf.Lerp(from, to, t);
            yield return null;
        }

        Ui.Curtain = to;
    }

    /// Time to look at something. Tests don't need it.
    private static IEnumerator Pause(float seconds)
    {
        for (var t = 0f; t < seconds && !Dialogue.AutoAdvance; t += Time.deltaTime) yield return null;
    }

    // ---- Conversations --------------------------------------------------------------------------

    /// Shows both who talk from the side, where nothing is in the way.
    private void FrameTalk(Transform who)
    {
        Vector3 player = PlayerPosition;
        var way = Vector3.ProjectOnPlane(who.position - player, Vector3.up);
        if (way.magnitude < .3f) way = who.forward;
        TurnPlayer(way);

        var middle = (player + who.position) * .5f + Vector3.up * 1.1f;
        var along = way.normalized;
        var across = Vector3.Cross(Vector3.up, along);
        var reach = 4.6f + way.magnitude * .55f;
        var things = ThingsAround(middle, who);
        var best = Vector3.zero;
        var bestScore = float.NegativeInfinity;
        foreach (var side in new[] {1f, -1f})
        foreach (var turn in new[] {-.3f, .3f, .8f, -.8f, 1.4f, -1.4f})
        {
            var direction = (across * side + along * turn + Vector3.up * .3f).normalized;
            var clear = Clear(middle, direction, reach);
            var spot = middle + direction * clear;

            // Room matters most, and then that the camera doesn't have to go far.
            var score = clear * 3f - Mathf.Abs(turn) - (spot - Camera.main.transform.position).magnitude * .12f -
                        6f * Hidden(things, spot, player) - 6f * Hidden(things, spot, who.position);
            if (score <= bestScore) continue;
            (best, bestScore) = (spot, score);
        }

        Look(best, middle + Vector3.up * .55f, Vector3.zero, .7f);
    }

    private void EndTalk() => EndLook();

    /// Puts the player somewhere else during a cut, out of the way of what is about to happen.
    private static void StepAside(float x, float z)
    {
        var spot = Props.Ground(x, z);
        var place = GameWorld.GetPlayer<LocalTransform>();
        place.Position = spot + Vector3.up * (place.Scale * .5f + .1f);
        GameWorld.SetPlayer(place);
        GameWorld.SetPlayer(new PhysicsVelocity());
        var hog = GameWorld.GetPlayer<Hog>();
        hog.Position = spot + Vector3.up * .1f;
        GameWorld.SetPlayer(hog);
    }

    /// Trees, pots and the like that could stand in the way.
    private static List<Bounds> ThingsAround(Vector3 middle, Transform who, float reach = 9f, float largest = 12f)
    {
        var hog = FindFirstObjectByType<PlayerModeController>().transform;
        return FindObjectsByType<Renderer>()
            .Where(thing => thing is MeshRenderer or SkinnedMeshRenderer &&
                            (thing.transform.position - middle).magnitude < reach && thing.bounds.size.magnitude > .8f && thing.bounds.size.magnitude < largest &&
                            !thing.transform.IsChildOf(who) && !thing.transform.IsChildOf(hog))
            .Select(thing => thing.bounds).ToList();
    }

    /// How many things are between the camera and the one who stands there.
    private static int Hidden(List<Bounds> things, Vector3 eye, Vector3 who)
    {
        var way = who + Vector3.up - eye;
        var ray = new UnityEngine.Ray(eye, way);
        return things.Count(thing => thing.SqrDistance(eye) < 1.7f || thing.IntersectRay(ray, out var distance) && distance < way.magnitude - .7f);
    }

    /// How far one can go from a point before an island or the snow is in the way.
    private static float Clear(Vector3 from, Vector3 direction, float distance)
    {
        using var query = GameWorld.Entities.CreateEntityQuery(typeof(PhysicsWorldSingleton));
        GameWorld.Entities.CompleteAllTrackedJobs();
        var physics = query.GetSingleton<PhysicsWorldSingleton>();
        return physics.SphereCast(from, .4f, direction, distance, out var hit, Layers.Query(Layers.Island | Layers.Terrain | Layers.Building))
            ? Mathf.Max(1.5f, hit.Fraction * distance)
            : distance;
    }

    private static void TurnPlayer(Vector3 way)
    {
        var hog = GameWorld.GetPlayer<Hog>();
        hog.Rotation = quaternion.LookRotationSafe(new float3(way.x, 0f, way.z), math.up());
        GameWorld.SetPlayer(hog);
    }

    // ---- The title ------------------------------------------------------------------------------

    /// The name of the game over the world, until the player is there.
    private IEnumerator ShowTitle()
    {
        // SnowCamera does all the gliding from here on.
        FindFirstObjectByType<Unity.Cinemachine.CinemachineBrain>().DefaultBlend =
            new Unity.Cinemachine.CinemachineBlendDefinition(Unity.Cinemachine.CinemachineBlendDefinition.Styles.Cut, 0f);
        var isNew = SaveGame.Loaded == null;
        var home = PlayerPosition;
        if (isNew)
        {
            Mood.Set(Mood.Kind.Midnight, 0f);
            Look(home + new Vector3(-7f, 1.2f, -11f), home + new Vector3(2f, 9f, 8f), new Vector3(.12f, .03f, .05f));
        }
        else
        {
            Look(home + new Vector3(-13f, 9f, -15f), home + new Vector3(0f, 4f, 0f), new Vector3(.5f, .05f, -.3f));
        }

        var canvas = Ui.Canvas;
        var logo = Ui.Picture("Logo", canvas, new Vector2(.5f, .7f), Vector2.zero, new Vector2(256f, 256f), assets.logo);
        logo.rectTransform.pivot = Vector2.one * .5f;
        var shadow = Ui.Picture("Shadow", logo.transform, Vector2.one * .5f, new Vector2(2f, -2f), new Vector2(256f, 256f), assets.logo);
        shadow.rectTransform.pivot = Vector2.one * .5f;
        shadow.color = Ui.Ink;

        // Children are drawn on top, so the letters have to come last.
        var letters = Ui.Picture("Letters", logo.transform, Vector2.one * .5f, Vector2.zero, new Vector2(256f, 256f), assets.logo);
        letters.rectTransform.pivot = Vector2.one * .5f;
        var press = OutlinedText.Add("Press", canvas, new Vector2(.5f, .06f), Vector2.zero, new Vector2(300f, 14f), Ui.Snow);
        press.Value = "";
        for (var t = 0f; t < 4f && !Dialogue.AutoAdvance; t += Time.deltaTime)
        {
            // Until the camera has left the player's intro behind.
            yield return null;
            if ((Camera.main.transform.position - _view.transform.position).magnitude < .5f) break;
        }

        yield return Fade(0f, 1.6f);
        var since = Time.time;
        while (!Ui.ConfirmPressed && !Dialogue.AutoAdvance)
        {
            press.Value = Mathf.Repeat(Time.time - since, 1.4f) < 1f
                ? Ui.Keys(isNew ? "Press {use} to begin" : "Press {use} to go on")
                    .Replace(ColorUtility.ToHtmlStringRGB(Ui.Red), ColorUtility.ToHtmlStringRGB(Ui.Sun))
                : "";
            yield return null;
        }

        SfxManager.Instance.PlaySfxWithPitch("seedPickup", .6f, 1.2f);
        for (var t = 1f; t > 0f && !Dialogue.AutoAdvance; t -= Time.deltaTime / .6f)
        {
            foreach (var layer in new[] {logo, letters}) layer.color = new Color(1f, 1f, 1f, t);
            shadow.color = new Color(Ui.Ink.r, Ui.Ink.g, Ui.Ink.b, t);
            press.Alpha = t;
            yield return null;
        }

        Destroy(logo.gameObject);
        Destroy(press.gameObject);
        if (!isNew) EndLook();

        // Whoever is close by when the game starts shouldn't begin to talk by themselves.
        _wantsToTalk = false;
    }
}
