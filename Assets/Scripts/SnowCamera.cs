using AfterTheFire;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;

/// Follows the player from behind and above, low enough to see the horizon. Turns with the mouse or the right stick, and
/// swings in behind the ball by itself when nobody is steering it.
[DefaultExecutionOrder(-40)]
public class SnowCamera : MonoBehaviour
{
    private const float MouseDegrees = .12f;
    private const float StickDegrees = 170f;
    private const float MinPitch = 8f;
    private const float MaxPitch = 68f;
    private const float AutoTurnDelay = 1.4f;

    /// Moves the camera without following the player, for cutscenes.
    public Transform Override { get; set; }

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

    /// How much the picture shakes, from 0 to 1. Dies out by itself.
    private float _shake;

    public void Shake(float strength) => _shake = Mathf.Max(_shake, Mathf.Clamp01(strength));

    public void Face(float yaw) => Yaw = yaw;

    public void Snap() => _placed = false;

    private void LateUpdate()
    {
        if (!GameWorld.IsAlive) return;
        if (Override)
        {
            transform.SetPositionAndRotation(Override.position, Override.rotation);
            return;
        }

        var delta = Time.deltaTime;
        Vector3 player = GameWorld.GetPlayer<LocalToWorld>().Position;
        Vector3 velocity = GameWorld.GetPlayer<PhysicsVelocity>().Linear;
        var scale = GameWorld.GetPlayer<LocalTransform>().Scale;
        var flat = new Vector3(velocity.x, 0f, velocity.z);

        Look(delta);
        TurnBehind(flat, delta);

        var target = player + Vector3.up * (.6f + scale * .5f) + Vector3.ClampMagnitude(flat * .22f, 3.5f);
        if (!_placed || (target - _focus).sqrMagnitude > 900f)
        {
            _placed = true;
            _focus = target;
            _focusSpeed = Vector3.zero;
        }

        // Sideways the camera keeps up, but it lets the ball jump without jumping along.
        var smooth = Vector3.SmoothDamp(_focus, target, ref _focusSpeed, .16f, Mathf.Infinity, delta);
        smooth.y = Mathf.Lerp(_focus.y, target.y, 1f - Mathf.Exp(-delta * 5f));
        _focus = smooth;

        var wanted = 7.5f + scale * 2.2f + flat.magnitude * .16f + Zoom;
        _distance = Mathf.SmoothDamp(_distance, wanted, ref _distanceSpeed, .5f, Mathf.Infinity, delta);

        var rotation = Quaternion.Euler(_pitch, Yaw, 0f);
        var position = _focus - rotation * Vector3.forward * KeepClear(_focus, rotation);
        position.y = Mathf.Max(position.y, GroundBelow(position) + .8f);
        transform.SetPositionAndRotation(position,
            Quaternion.LookRotation(_focus + Vector3.up * .8f - position) * Trembling(delta));
    }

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
        if (look.sqrMagnitude < .0004f) return;

        _lastLook = Time.time;
        Yaw = Mathf.Repeat(Yaw + look.x, 360f);
        _pitch = Mathf.Clamp(_pitch - look.y * .7f, MinPitch, MaxPitch);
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

    /// Distance at which no island stands between the camera and the player.
    private float KeepClear(Vector3 focus, Quaternion rotation)
    {
        using var query = GameWorld.Entities.CreateEntityQuery(typeof(PhysicsWorldSingleton));
        if (!query.TryGetSingleton<PhysicsWorldSingleton>(out var physics)) return _distance;
        GameWorld.Entities.CompleteAllTrackedJobs();
        float3 back = rotation * Vector3.back;
        return physics.SphereCast(focus, .35f, back, _distance, out var hit, Layers.Query(Layers.Island))
            ? Mathf.Max(2.5f, hit.Fraction * _distance)
            : _distance;
    }

    private static float GroundBelow(Vector3 position)
    {
        var world = new float2(position.x, position.z);
        var snow = GameWorld.Snow;
        return snow.IsLoaded(world) ? Mathf.Max(SnowField.Floor, snow.HeightAt(world)) : -100f;
    }
}
