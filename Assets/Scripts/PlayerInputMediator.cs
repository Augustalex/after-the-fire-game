using UnityEngine;
using UnityEngine.InputSystem;
using PlayerInput = AfterTheFire.PlayerInput;

/// Passes the messages from the Input System on to the player entity.
public class PlayerInputMediator : MonoBehaviour
{
    private const float ReleaseDeadZone = .1f;

    private SnowCamera _camera;
    private Vector2 _move;

    private void Start() => _camera = FindFirstObjectByType<SnowCamera>();

    /// Up on the stick always means away from the camera, also while the camera turns.
    private void Update()
    {
        if (!_camera || _move == Vector2.zero) return;
        Vector2 direction = Quaternion.Euler(0f, 0f, -_camera.Yaw) * _move;
        Change((ref PlayerInput input) => input.Move = direction);
    }

    public void OnMove(InputValue value)
    {
        _move = value.Get<Vector2>();
        if (_move == Vector2.zero) Change((ref PlayerInput input) => input.Move = default);
    }

    public void OnJump(InputValue value) => Change((ref PlayerInput input) =>
    {
        input.Jump = value.Get<float>() > 0f;
        input.JumpPressed |= input.Jump;
    });

    public void OnSprint(InputValue value) => Change((ref PlayerInput input) =>
    {
        input.Sprint = value.isPressed;
        input.SprintPressed |= input.Sprint;
    });

    public void OnRelease(InputValue value) => Change((ref PlayerInput input) =>
    {
        var force = value.Get<float>();
        input.Release = force > ReleaseDeadZone ? force : 0f;
    });

    public void OnDig(InputValue value) => Change((ref PlayerInput input) => input.Dig = value.isPressed);

    public void OnSwitchMode(InputValue value) =>
        Change((ref PlayerInput input) => input.SwitchModePressed |= value.isPressed);

    public void OnUse(InputValue value) => Change((ref PlayerInput input) => input.UsePressed |= value.isPressed);

    public void OnGameMenu(InputValue value) => Story.Instance.Journal.Toggle();

    private delegate void Edit(ref PlayerInput input);

    private static void Change(Edit edit)
    {
        if (!GameWorld.IsAlive) return;
        var input = GameWorld.GetPlayer<PlayerInput>();
        edit(ref input);
        GameWorld.SetPlayer(input);
    }
}
