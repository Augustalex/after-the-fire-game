using AfterTheFire;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEngine;

/// The player's visible hedgehog and ball. PlayerModeSystem decides when to switch between them, and does it at once. Here it
/// takes a moment: curling up, and hopping out of the ball to land on top of its snow.
public class PlayerModeController : MonoBehaviour
{
    public const float IntroLength = 4f;

    private static readonly int IsWalking = Animator.StringToHash("IsWalking");

    private const float CurlTime = .16f;
    private const float UnfoldTime = .26f;

    /// The hop out of the ball: how long it takes, how high it goes, and when the body starts to unfold.
    private const float HopTime = .3f;
    private const float HopHeight = .3f;
    private const float UnfoldAt = .1f;

    /// How long it takes the ball to fall apart into a heap.
    private const float CrumbleTime = .14f;

    /// Further than anybody can move between two pictures.
    private const float Elsewhere = 6f;

    public GameObject ballRoot;
    public GameObject hogRoot;
    public bool intro = true;

    private Animator _animator;
    private HogBody _body;
    private PlayerFakeBall _ballView;

    // What is on screen right now.
    private bool _isBall = true;
    private bool _placed;
    private Vector3 _middle;
    private Vector3 _lift = Vector3.up;
    private Quaternion _heading = Quaternion.identity;
    private float _rolled;
    private float _snowRadius;

    // Where the hop began, and where the ball fell apart.
    private float _hop = 1f;
    private Vector3 _from;
    private Quaternion _fromHeading;
    private float _fromRolled;
    private float _toRolled;
    private Vector3 _heap;
    private float _heapRadius;

    private void Awake()
    {
        _animator = hogRoot.GetComponent<Animator>();
        _body = HogBody.Of(_animator);
        _body.curlTime = CurlTime;
        _body.unfoldTime = UnfoldTime;
        _body.Snap(true);
        _ballView = GetComponentInChildren<PlayerFakeBall>();
        ShowBall();
    }

    public Vector3 Velocity => GameWorld.IsAlive ? GameWorld.GetPlayer<PhysicsVelocity>().Linear : Vector3.zero;

    /// Moves the models to where the simulation has the player, smoothed between physics steps.
    public void SyncWithEntity()
    {
        var pose = GameWorld.GetPlayer<LocalToWorld>();
        var scale = GameWorld.GetPlayer<LocalTransform>().Scale;
        var isBall = GameWorld.GetPlayer<Player>().Mode == PlayerMode.Ball;

        ballRoot.transform.SetPositionAndRotation(pose.Position, pose.Rotation);
        ballRoot.transform.localScale = Vector3.one * scale;

        var isElsewhere = !_placed || (_middle - (Vector3) pose.Position).sqrMagnitude > Elsewhere * Elsewhere;
        if (isElsewhere) BeThere(isBall);
        else if (isBall != _isBall) Switch(isBall);
        _isBall = isBall;
        if (isBall) Roll(pose.Position, scale * .5f);
        else Stand(pose.Position);

        // On foot the hedgehog only moves while it falls. Then it kicks its legs.
        _animator.SetBool(IsWalking, !isBall && _hop >= 1f && !GameWorld.GetPlayer<Hog>().Grounded);
    }

    private void BeThere(bool isBall)
    {
        _placed = true;
        _hop = 1f;
        _rolled = 0f;
        _snowRadius = 0f;
        _body.Snap(isBall);
        _heading = Wanted(isBall, _heading);
    }

    private void Switch(bool isBall)
    {
        if (isBall)
        {
            _hop = 1f;
            _rolled = 0f;
            _body.Curled = true;
            return;
        }

        _hop = 0f;
        (_from, _fromHeading, _fromRolled) = (_middle, _heading, Mathf.Repeat(_rolled, 360f));

        // Rolls on until it is the right way up, unless it only just passed that.
        _toRolled = _fromRolled > 100f ? 360f : 0f;
        _heapRadius = _snowRadius;
        _heap = _middle + Vector3.down * _snowRadius;
    }

    private static Quaternion Wanted(bool isBall, Quaternion heading)
    {
        if (!isBall) return GameWorld.GetPlayer<Hog>().Rotation;
        var way = GameWorld.GetPlayer<Ball>().Heading;
        return math.lengthsq(way) > .01f ? Quaternion.LookRotation(new Vector3(way.x, 0f, way.y)) : heading;
    }

    /// Rolls head over heels in the direction it goes.
    private void Roll(Vector3 ball, float radius)
    {
        var delta = Time.deltaTime;
        _heading = Quaternion.Slerp(_heading, Wanted(true, _heading), 1f - Mathf.Exp(-14f * delta));

        // The body needs more room than a small ball has. It fills up with snow around it.
        var shown = Mathf.Pow(Mathf.Pow(radius, 4f) + Mathf.Pow(HogBody.Radius, 4f), .25f);
        var ground = GameWorld.GetPlayer<Ground>();
        var normal = ground.Touching ? (Vector3) ground.Normal : Vector3.up;
        _lift = Vector3.Slerp(_lift, normal, 1f - Mathf.Exp(-12f * delta));
        _middle = ball + _lift * (Mathf.Lerp(_body.Height, shown, _body.Amount) - radius);

        var spin = math.rotate(GameWorld.GetPlayer<LocalTransform>().Rotation, GameWorld.GetPlayer<PhysicsVelocity>().Angular);
        _rolled += Vector3.Dot(spin, _heading * Vector3.right) * Mathf.Rad2Deg * delta * radius / shown *
                   Mathf.SmoothStep(0f, 1f, _body.Amount);
        _body.Place(_middle, _heading, _rolled);

        var hasSnow = GameWorld.GetPlayer<Ball>().Visible;
        _snowRadius = hasSnow ? shown * Mathf.InverseLerp(.6f, 1f, _body.Amount) : 0f;
        _ballView.Show(_middle, _heading * Quaternion.Euler(_rolled, 0f, 0f), Vector3.one * (_snowRadius * 2f), _snowRadius > 0f);
    }

    private void Stand(Vector3 feet)
    {
        if (_hop >= 1f)
        {
            _body.Curled = false;
            _heading = Wanted(false, _heading);
            _middle = feet + Vector3.up * _body.Height;
            _body.Place(_middle, _heading, 0f);
            _ballView.Show(feet, Quaternion.identity, Vector3.one, false);
            return;
        }

        _hop = Mathf.Min(1f, _hop + Time.deltaTime / HopTime);
        _body.Curled = _hop * HopTime < UnfoldAt;
        var turned = 1f - (1f - _hop) * (1f - _hop);
        _heading = Quaternion.Slerp(_fromHeading, Wanted(false, _heading), turned);
        _rolled = Mathf.Lerp(_fromRolled, _toRolled, Mathf.Clamp01(turned * 1.3f));
        var to = feet + Vector3.up * _body.Height;
        _middle = Vector3.Lerp(_from, to, Mathf.SmoothStep(0f, 1f, _hop));

        // Up at once, so that the heap doesn't bury them.
        var up = 1f - Mathf.Pow(1f - _hop, 4f);
        _middle.y = Mathf.Lerp(_from.y, to.y, up) + 4f * _hop * (1f - _hop) * HopHeight;
        _body.Place(_middle, _heading, _rolled);

        // The ball falls apart below.
        var gone = _hop * HopTime / CrumbleTime;
        _snowRadius = gone < 1f ? _heapRadius * (1f - gone) : 0f;
        _ballView.Show(_snowRadius > 0f ? _heap + Vector3.up * _snowRadius : feet, _fromHeading,
            new Vector3(1f + gone * .3f, 1f - gone, 1f + gone * .3f) * (_heapRadius * 2f), _snowRadius > 0f);
    }

    /// Stands up for a photo, also out of the ball, until the next picture on the screen.
    public void Pose()
    {
        if (!_isBall) return;
        _body.Snap(false);
        var feet = ballRoot.transform.position + Vector3.down * (ballRoot.transform.localScale.y * .5f);
        _body.Place(feet + Vector3.up * _body.Height, _heading, 0f);
    }

    public void PutBack()
    {
        if (_isBall) _body.Snap(true);
    }

    public void ShowBall() => ballRoot.SetActive(true);

    public void ShowWalking() => ballRoot.SetActive(false);
}
