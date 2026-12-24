using AfterTheFire;
using Unity.Physics;
using Unity.Transforms;
using UnityEngine;

/// The player's visible hedgehog and ball. PlayerModeSystem decides when to switch between them.
public class PlayerModeController : MonoBehaviour
{
    public const float IntroLength = 4f;

    private static readonly int IsWalking = Animator.StringToHash("IsWalking");
    private static readonly int IsBall = Animator.StringToHash("IsBall");

    public GameObject ballRoot;
    public GameObject hogRoot;
    public bool intro = true;

    private Animator _animator;
    private PlayerFakeBall _ballView;

    private void Awake()
    {
        _animator = hogRoot.GetComponent<Animator>();
        _ballView = GetComponentInChildren<PlayerFakeBall>();
        ShowBall();
    }

    public Vector3 Velocity => GameWorld.IsAlive ? GameWorld.GetPlayer<PhysicsVelocity>().Linear : Vector3.zero;

    /// Moves the models to where the simulation has the player, smoothed between physics steps.
    public void SyncWithEntity()
    {
        var pose = GameWorld.GetPlayer<LocalToWorld>();
        var scale = GameWorld.GetPlayer<LocalTransform>().Scale;
        var ball = GameWorld.GetPlayer<Ball>();

        ballRoot.transform.SetPositionAndRotation(pose.Position, pose.Rotation);
        ballRoot.transform.localScale = Vector3.one * scale;
        hogRoot.transform.SetPositionAndRotation(pose.Position, pose.Rotation);
        _ballView.Show(pose.Position, pose.Rotation, scale, ball.Visible);

        // On foot the hedgehog only moves while it falls. Then it kicks its legs.
        var walking = GameWorld.GetPlayer<Player>().Mode == PlayerMode.Walking;
        _animator.SetBool(IsWalking, walking && !GameWorld.GetPlayer<Hog>().Grounded);
    }

    public void ShowBall()
    {
        _animator.SetBool(IsWalking, false);
        _animator.SetBool(IsBall, true);
        ballRoot.SetActive(true);
    }

    public void ShowWalking()
    {
        _animator.SetBool(IsBall, false);
        ballRoot.SetActive(false);
    }
}
