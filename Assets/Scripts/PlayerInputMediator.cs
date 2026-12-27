using UnityEngine;
using UnityEngine.InputSystem;
using PlayerInput = AfterTheFire.PlayerInput;

/// Passes the messages from the Input System, and from the buttons on a touch screen, on to the player entity.
public class PlayerInputMediator : MonoBehaviour
{
    private const float ReleaseDeadZone = .1f;

    private SnowCamera _camera;
    private Vector2 _move;
    private bool _steersByTouch;

    private void Start() => _camera = FindFirstObjectByType<SnowCamera>();

    /// Up on the stick always means away from the camera, also while the camera turns.
    private void Update()
    {
        if (!_camera) return;
        var move = TouchControls.Stick != Vector2.zero ? TouchControls.Stick : _move;
        var letGo = _steersByTouch && move == Vector2.zero;
        _steersByTouch = TouchControls.Stick != Vector2.zero;
        if (move == Vector2.zero && !letGo) return;
        Vector2 direction = Quaternion.Euler(0f, 0f, -_camera.Yaw) * move;
        Change((ref PlayerInput input) => input.Move = direction);
    }

    public void OnMove(InputValue value)
    {
        _move = value.Get<Vector2>();
        if (_move == Vector2.zero) Change((ref PlayerInput input) => input.Move = default);
    }

    public void OnJump(InputValue value) => Jump(value.Get<float>() > 0f);
    public void OnSprint(InputValue value) => Sprint(value.isPressed);
    public void OnRelease(InputValue value) => Release(value.Get<float>());
    public void OnDig(InputValue value) => Dig(value.isPressed);

    public void OnSwitchMode(InputValue value)
    {
        if (value.isPressed) SwitchMode();
    }

    public void OnUse(InputValue value)
    {
        if (value.isPressed) Use();
    }

    public void OnGameMenu(InputValue value) => Story.Instance.Journal.Toggle();

    public void Jump(bool down) => Change((ref PlayerInput input) =>
    {
        input.Jump = down;
        input.JumpPressed |= input.Jump;
    });

    public void Sprint(bool down) => Change((ref PlayerInput input) =>
    {
        input.Sprint = down;
        input.SprintPressed |= input.Sprint;
    });

    public void Release(float force) =>
        Change((ref PlayerInput input) => input.Release = force > ReleaseDeadZone ? force : 0f);

    public void Dig(bool down) => Change((ref PlayerInput input) => input.Dig = down);
    public void SwitchMode() => Change((ref PlayerInput input) => input.SwitchModePressed = true);
    public void Use() => Change((ref PlayerInput input) => input.UsePressed = true);

    private delegate void Edit(ref PlayerInput input);

    private static void Change(Edit edit)
    {
        if (!GameWorld.IsAlive) return;
        var input = GameWorld.GetPlayer<PlayerInput>();
        edit(ref input);
        GameWorld.SetPlayer(input);
    }
}
