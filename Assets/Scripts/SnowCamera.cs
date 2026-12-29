using System.Collections.Generic;
using AfterTheFire;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;

/// Follows the player from behind and above, low enough to see the horizon. Turns with the mouse, the right stick or a swipe, and
/// swings in behind the ball by itself when nobody is steering it.
[DefaultExecutionOrder(-40)]
public class SnowCamera : MonoBehaviour
{
    private const float MouseDegrees = .12f;
    private const float StickDegrees = 170f;
    private const float SwipeDegrees = .42f;
    private const float MinPitch = 8f;
    private const float MaxPitch = 68f;
    private const float AutoTurnDelay = 1.4f;
    private const float HighestView = 74f;

    private const string SpeedSetting = "CameraSpeed";
    private const float GlideTime = .8f;

    /// How fast the camera turns. The player can choose.
    public static float Speed
    {
        get => PlayerPrefs.GetFloat(SpeedSetting, 1f);
        set => PlayerPrefs.SetFloat(SpeedSetting, value);
    }

    /// Moves the camera without following the player, for cutscenes.
    public Transform Override { get; set; }

    /// Goes back to the player without a cut, from wherever the camera is.
    public void GlideBack()
    {
        Override = null;
        (_oldPosition, _oldRotation) = (transform.position, transform.rotation);
        _glide = 1f;
    }

    private Vector3 _oldPosition;
    private Quaternion _oldRotation;
    private float _glide;

    public float Yaw { get; private set; }

    /// Extra distance, for showing something big.
    public float Zoom { get; set; }

    private float _pitch = 27f;
    private float _lastLook = -10f;
    private float _distance = 9f;
    private float _distanceSpeed;
    private Vector3 _focus;
    private Vector3 _focusSpeed;
    private bool _placed;

    /// How much further down the camera looks than the player has chosen, to see past what is behind it.
    private float _lift;

    /// How far away it is now. Moves in at once, but out slowly.
    private float _clear = 9f;

    /// How much the picture shakes, from 0 to 1. Dies out by itself.
    private float _shake;

    /// A mountain to look at while the player climbs it: its middle, how far out its paths go, and how high it is.
    public (Vector3 middle, float reach, float top)? Mountain { get; set; }

    public void Shake(float strength) => _shake = Mathf.Max(_shake, Mathf.Clamp01(strength));

    public void Face(float yaw) => Yaw = yaw;

    public void Snap() => _placed = false;

    private void LateUpdate()
    {
        if (!GameWorld.IsAlive) return;
        if (Override)
        {
            transform.SetPositionAndRotation(Override.position, Override.rotation);
            SeeThroughTrees();
            return;
        }

        var delta = Time.deltaTime;
        Vector3 player = GameWorld.GetPlayer<LocalToWorld>().Position;
        Vector3 velocity = GameWorld.GetPlayer<PhysicsVelocity>().Linear;
        var scale = GameWorld.GetPlayer<LocalTransform>().Scale;
        var flat = new Vector3(velocity.x, 0f, velocity.z);

        Look(delta);
        if (IsClimbing(player)) FaceTheMountain(player, flat, delta);
        else TurnBehind(flat, delta);

        var head = player + Vector3.up * (.6f + scale * .5f);
        var target = head + Vector3.ClampMagnitude(flat * .22f, 3.5f);
        if (!_placed || (target - _focus).sqrMagnitude > 900f)
        {
            _placed = true;
            _clear = _distance;
            _focus = target;
            _focusSpeed = Vector3.zero;
        }

        // Sideways the camera keeps up, but it lets the ball jump without jumping along.
        var smooth = Vector3.SmoothDamp(_focus, target, ref _focusSpeed, .1f, Mathf.Infinity, delta);
        smooth.y = Mathf.Lerp(_focus.y, target.y, 1f - Mathf.Exp(-delta * 5f));
        _focus = smooth;

        var wanted = 7.5f + scale * 2.2f + flat.magnitude * .16f + Zoom;
        _distance = Mathf.SmoothDamp(_distance, wanted, ref _distanceSpeed, .5f, Mathf.Infinity, delta);

        // The place it aims at is a bit ahead of the ball, but never inside a rock.
        var toFocus = _focus - head;
        var focus = head + toFocus.normalized * Clear(head, toFocus.normalized, toFocus.magnitude);

        // Looks over what is behind rather than being squeezed up against the ball.
        _lift = Mathf.Lerp(_lift, LiftNeeded(focus), 1f - Mathf.Exp(-delta * 5f));
        var rotation = Quaternion.Euler(Mathf.Min(_pitch + _lift, HighestView), Yaw, 0f);
        var clear = KeepClear(focus, rotation);
        _clear = Mathf.Min(clear, _clear + 12f * delta);
        var position = focus - rotation * Vector3.forward * _clear;
        position.y = Mathf.Max(position.y, GroundBelow(position) + .8f);
        var view = Quaternion.LookRotation(focus + Vector3.up * .8f - position) * Trembling(delta);
        if (_glide > 0f)
        {
            _glide = Mathf.Max(0f, _glide - delta / GlideTime);
            var back = Mathf.SmoothStep(0f, 1f, _glide);
            position = Vector3.Lerp(position, _oldPosition, back);
            view = Quaternion.Slerp(view, _oldRotation, back);
        }

        transform.SetPositionAndRotation(position, view);
        SeeThroughTrees();
    }

    /// Hides the trees that the camera would be stuck inside.
    private void SeeThroughTrees()
    {
        var entities = GameWorld.Entities;
        using var query = new EntityQueryBuilder(Allocator.Temp).WithAll<AfterTheFire.WildTree, WorldRenderBounds>()
            .WithPresent<MaterialMeshInfo>().Build(entities);
        entities.CompleteAllTrackedJobs();
        using var trees = query.ToEntityArray(Allocator.Temp);
        using var bounds = query.ToComponentDataArray<WorldRenderBounds>(Allocator.Temp);
        float3 eye = transform.position;
        float3 ahead = eye + (float3) transform.forward * 2.5f;
        foreach (var tree in _hidden)
            if (entities.Exists(tree))
                entities.SetComponentEnabled<MaterialMeshInfo>(tree, true);
        _hidden.Clear();
        for (var i = 0; i < trees.Length; i++)
        {
            if (!IsInside(bounds[i].Value, eye) && !IsInside(bounds[i].Value, ahead)) continue;
            entities.SetComponentEnabled<MaterialMeshInfo>(trees[i], false);
            _hidden.Add(trees[i]);
        }
    }

    private readonly List<Entity> _hidden = new();

    private static bool IsInside(AABB tree, float3 point) =>
        math.abs(point.y - tree.Center.y) < tree.Extents.y &&
        math.distance(point.xz, tree.Center.xz) < math.cmax(tree.Extents.xz) * .8f;

    private Quaternion Trembling(float delta)
    {
        _shake = Mathf.MoveTowards(_shake, 0f, delta * 2.2f);
        var degrees = _shake * _shake * 3.5f;
        return Quaternion.Euler(Tremble(0f) * degrees, Tremble(20f) * degrees, Tremble(40f) * degrees);
    }

    private static float Tremble(float seed) => Mathf.PerlinNoise(Time.time * 22f, seed) * 2f - 1f;

    private void Look(float delta)
    {
        var look = Vector2.zero;
        if (Cursor.lockState == CursorLockMode.Locked && Mouse.current != null)
            look += Mouse.current.delta.ReadValue() * MouseDegrees;
        if (Gamepad.current != null) look += Gamepad.current.rightStick.ReadValue() * (StickDegrees * delta);
        look += TouchControls.Swipe * SwipeDegrees;
        look *= Speed;
        if (look.sqrMagnitude < .0004f) return;

        _lastLook = Time.time;
        Yaw = Mathf.Repeat(Yaw + look.x, 360f);
        _pitch = Mathf.Clamp(_pitch - look.y * .7f, MinPitch, MaxPitch);
    }

    private bool IsClimbing(Vector3 player) => Mountain is { } m && player.y > 4f && player.y < m.top &&
                                               new Vector2(player.x - m.middle.x, player.z - m.middle.z).magnitude < m.reach;

    /// Stays on the outside and looks in at the mountain, a bit towards where the player is going, so that the path ahead can
    /// be seen and no rock comes in between.
    private void FaceTheMountain(Vector3 player, Vector3 flat, float delta)
    {
        const float lean = 48f;
        if (Time.time - _lastLook < AutoTurnDelay) return;
        var inwards = Mountain!.Value.middle - player;
        var wanted = Mathf.Atan2(inwards.x, inwards.z) * Mathf.Rad2Deg;
        if (flat.magnitude > 2f)
        {
            var ahead = Mathf.DeltaAngle(wanted, Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg);

            // Straight out from the mountain there is nothing to see. Look along it instead.
            if (Mathf.Abs(ahead) > 90f) ahead = Mathf.Sign(ahead) * (180f - Mathf.Abs(ahead));
            wanted += Mathf.Clamp(ahead, -lean, lean) * Mathf.InverseLerp(2f, 9f, flat.magnitude);
        }

        var turn = Mathf.DeltaAngle(Yaw, wanted);
        Yaw = Mathf.Repeat(Yaw + Mathf.Clamp(turn * 1.8f, -100f, 100f) * delta, 360f);
        _pitch = Mathf.Lerp(_pitch, 24f, delta * .8f);
    }

    private void TurnBehind(Vector3 flat, float delta)
    {
        if (Time.time - _lastLook < AutoTurnDelay || flat.magnitude < 4f) return;
        var angle = Mathf.DeltaAngle(Yaw, Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg);

        // Rolling towards the camera is fine. It only swings around for turns.
        var pull = Mathf.Sin(angle * Mathf.Deg2Rad) * Mathf.InverseLerp(4f, 12f, flat.magnitude);
        Yaw = Mathf.Repeat(Yaw + pull * 55f * delta, 360f);
        _pitch = Mathf.Lerp(_pitch, 27f, delta * .3f);
    }

    /// The smallest lift that gives the camera most of the distance it wants, or the one that gives it the most.
    private float LiftNeeded(Vector3 focus)
    {
        var (best, most) = (0f, 0f);
        for (var lift = 0f; lift <= 45f && _pitch + lift <= HighestView; lift += 9f)
        {
            var clear = KeepClear(focus, Quaternion.Euler(_pitch + lift, Yaw, 0f));
            if (clear > _distance * .8f) return lift;
            if (clear > most + .3f) (best, most) = (lift, clear);
        }

        return best;
    }

    /// Distance at which no island or house stands between the camera and the player.
    private float KeepClear(Vector3 focus, Quaternion rotation) => Mathf.Max(2.5f, Clear(focus, rotation * Vector3.back, _distance));

    /// How far the camera could move that way before it hits an island or a house.
    private static float Clear(Vector3 from, Vector3 way, float distance)
    {
        if (distance < .01f) return distance;
        using var query = GameWorld.Entities.CreateEntityQuery(typeof(PhysicsWorldSingleton));
        if (!query.TryGetSingleton<PhysicsWorldSingleton>(out var physics)) return distance;
        GameWorld.Entities.CompleteAllTrackedJobs();
        return physics.SphereCast(from, .35f, way, distance, out var hit, Layers.Query(Layers.Island | Layers.Building))
            ? hit.Fraction * distance
            : distance;
    }

    private static float GroundBelow(Vector3 position)
    {
        var world = new float2(position.x, position.z);
        var snow = GameWorld.Snow;
        return snow.IsLoaded(world) ? Mathf.Max(SnowField.Floor, snow.HeightAt(world)) : -100f;
    }
}
