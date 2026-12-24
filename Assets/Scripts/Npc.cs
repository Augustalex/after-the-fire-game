using AfterTheFire;
using UnityEngine;

/// The body of a character. Story decides what they say.
public class Npc : MonoBehaviour, IPlayerZone
{
    private static readonly int IsBall = Animator.StringToHash("IsBall");

    [Tooltip("Trees this character wants on their island.")]
    public int numberOfConesToFetch = 5;

    [Tooltip("Lives on an island that burns, and hides until the fires are out.")]
    public bool islandNpc = true;

    /// Shown on the welcome sign of the island.
    public bool HasGivenBeetle { get; set; }

    private bool IsHiding => _animator && _animator.GetBool(IsBall);
    private Animator _animator;

    private void Awake()
    {
        _animator = GetComponent<Animator>();
        if (islandNpc) _animator.SetBool(IsBall, true);
    }

    public void ComeOut() => _animator.SetBool(IsBall, false);

    public void Face(Vector3 point)
    {
        var direction = Vector3.ProjectOnPlane(point - transform.position, Vector3.up);
        if (direction.sqrMagnitude > .01f) transform.rotation = Quaternion.LookRotation(direction);
    }

    /// The area in which they talk, and what the ball bumps into, move along.
    public void MoveTo(Vector3 position)
    {
        // Both are created anew when the object comes back.
        gameObject.SetActive(false);
        transform.position = position;
        gameObject.SetActive(true);
        if (islandNpc) _animator.SetBool(IsBall, false);
    }

    public void OnPlayerEnter(PlayerMode mode)
    {
        if (!Story.Instance) return;
        if (IsHiding)
        {
            if (mode == PlayerMode.Ball) UIManager.Instance.ShowTemporarySubtitle("(Somebody is whimpering) Fire! Fire! We need snow!");
            return;
        }

        Story.Instance.PlayerCame(this, mode);
    }

    public void OnPlayerExit(PlayerMode mode)
    {
        if (Story.Instance) Story.Instance.PlayerLeft(this);
    }
}
