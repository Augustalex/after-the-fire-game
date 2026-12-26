using UnityEngine;

/// Curls a hedgehog up and unfolds it again. The body rests on the ground all the way: this object is where it touches the
/// ground, unless Place rolls it along.
public class HogBody : MonoBehaviour
{
    /// How far out the curled-up body goes, in metres.
    public const float Radius = .54f;

    private static readonly int CurlAmount = Animator.StringToHash("Curl");
    private static readonly int IsBall = Animator.StringToHash("IsBall");
    private static readonly int CurledState = Animator.StringToHash("Curled");
    private static readonly int IdleState = Animator.StringToHash("Idle");

    // Measured on the body in the animation hog_curl_01, in equal steps from standing to curled up: how far it goes below the
    // place it stands on, and where its middle is.
    private static readonly float[] Low =
        {-.01f, -.04f, -.13f, -.26f, -.42f, -.61f, -.81f, -.98f, -1.12f, -1.23f, -1.40f, -1.59f, -1.64f};
    private static readonly float[] MiddleUp =
        {2.92f, 2.87f, 2.73f, 2.48f, 2.12f, 1.69f, 1.29f, .97f, .73f, .54f, .34f, .16f, .10f};
    private static readonly float[] MiddleForward =
        {.19f, .21f, .23f, .22f, .15f, .26f, .42f, .35f, .20f, .03f, -.09f, -.17f, -.20f};

    /// Seconds it takes to curl up, and to unfold.
    public float curlTime = .2f;
    public float unfoldTime = .45f;

    /// Whether it is curled up, or about to be.
    public bool Curled { get; set; }

    /// 0 is standing and 1 is curled up.
    public float Amount { get; private set; }

    private float Size => transform.lossyScale.y;

    private Animator _animator;
    private Transform _root;
    private Vector3 _rootAt;
    private float _time;

    public static HogBody Of(Animator animator) =>
        animator.TryGetComponent<HogBody>(out var body) ? body : animator.gameObject.AddComponent<HogBody>();

    private void OnEnable() => Snap(Curled);

    /// At once, without showing how.
    public void Snap(bool curled)
    {
        Curled = curled;
        _time = Amount = curled ? 1f : 0f;
        if (!isActiveAndEnabled) return;
        Find();
        Tell();
        _animator.Play(curled ? CurledState : IdleState, 0, 0f);
        _animator.Update(0f);
        Rest();
    }

    private void Find()
    {
        if (_root) return;
        _animator = GetComponent<Animator>();
        _root = transform.Find("root_jnt");
        _rootAt = _root.localPosition;
    }

    private void Update()
    {
        var goal = Curled ? 1f : 0f;
        if (_time == goal) return;
        _time = Mathf.MoveTowards(_time, goal, Time.deltaTime / (Curled ? curlTime : unfoldTime));
        Amount = Mathf.SmoothStep(0f, 1f, _time);
        Tell();
    }

    private void Tell()
    {
        _animator.SetFloat(CurlAmount, Amount);
        _animator.SetBool(IsBall, Amount > 0f);
    }

    private void LateUpdate() => Rest();

    /// The animation pulls the legs up. The body sinks as much, so that it stays on the ground.
    private void Rest() => _root.localPosition = _rootAt + Vector3.up * -Sample(Low);

    /// How high above the ground the middle of the body is.
    public float Height => (Sample(MiddleUp) - Sample(Low)) * Size;

    /// Puts the middle of the body somewhere, turned that far head over heels.
    public void Place(Vector3 middle, Quaternion heading, float rolled)
    {
        // Leaning over is for balls. A body that stands is a bit in front of its feet.
        var ahead = Vector3.forward * (Sample(MiddleForward) * Size);
        var turn = heading * Quaternion.Euler(rolled, 0f, 0f);
        transform.SetPositionAndRotation(
            middle + heading * ahead * (1f - Amount) - turn * (Vector3.up * Height + ahead), turn);
    }

    private float Sample(float[] steps)
    {
        var at = Amount * (steps.Length - 1);
        var i = Mathf.Min((int) at, steps.Length - 2);
        return Mathf.Lerp(steps[i], steps[i + 1], at - i);
    }
}
