using UnityEngine;
using UnityEngine.InputSystem;
using PlayerInput = AfterTheFire.PlayerInput;

/// Passes the messages from the Input System on to the player entity.
public class PlayerInputMediator : MonoBehaviour
{
    private const float ReleaseDeadZone = .1f;

    private FollowSphere _followSphere;
    private PlayerCameraLookController _lookController;

    private void Start()
    {
        _followSphere = FindFirstObjectByType<FollowSphere>();
        _lookController = FindFirstObjectByType<PlayerCameraLookController>();
    }

    public void OnMove(InputValue value) => Change((ref PlayerInput input) => input.Move = value.Get<Vector2>());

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

    public void OnSwitchMode(InputValue value) =>
        Change((ref PlayerInput input) => input.SwitchModePressed |= value.isPressed);

    public void OnUse(InputValue value) => Change((ref PlayerInput input) => input.UsePressed |= value.isPressed);

    public void OnLook(InputValue value)
    {
        var look = value.Get<Vector2>();
        _followSphere.SetLook(look);
        _lookController.SetLook(look);
    }

    public void OnMenu(InputValue value) => UIManager.Instance.ToggleMenu();

    public void OnGameMenu(InputValue value) => GameMenuController.Instance.ToggleGameMenu();

    private delegate void Edit(ref PlayerInput input);

    private static void Change(Edit edit)
    {
        if (!GameWorld.IsAlive) return;
        var input = GameWorld.GetPlayer<PlayerInput>();
        edit(ref input);
        GameWorld.SetPlayer(input);
    }
}
