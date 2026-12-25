using System;
using System.Collections;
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

    /// Comes rolling along the ground, and stands up when they get there.
    public IEnumerator RollTo(Vector3 from, Vector3 to, Vector3 facing, float seconds, Func<Vector3, float> ground = null)
    {
        MoveTo(to);
        _animator.SetBool(IsBall, true);
        for (var i = 0; i < 4; i++) _animator.Update(.5f);
        var (middle, radius) = Measure(transform);
        var way = Vector3.ProjectOnPlane(to - from, Vector3.up);
        var forward = Quaternion.LookRotation(way);
        var rolled = 0f;
        var last = from;
        for (var t = 0f; t < 1f && !Dialogue.AutoAdvance; t += Time.deltaTime / seconds)
        {
            // Brakes before they stand up.
            var spot = Vector3.Lerp(from, to, 1f - (1f - t) * (1f - t) * (1f + .6f * t));
            spot.y = Mathf.Lerp(ground?.Invoke(spot) ?? Props.Ground(spot.x, spot.z).y, to.y, Mathf.InverseLerp(.85f, 1f, t));
            rolled += Vector3.ProjectOnPlane(spot - last, Vector3.up).magnitude / radius * Mathf.Rad2Deg;
            last = spot;
            var turn = forward * Quaternion.Euler(rolled, 0f, 0f);
            transform.SetPositionAndRotation(spot + Vector3.up * radius - turn * middle, turn);
            yield return null;
        }

        transform.position = to;
        Face(facing);
        _animator.SetBool(IsBall, false);
        Smoke.Dust(to, .4f, 8);
        Sounds.Vary("pop", .5f, 1.1f, to);
    }

    /// The middle of the body as it is posed right now, seen from where it stands, and how far out it goes.
    public static (Vector3 middle, float radius) Measure(Transform body)
    {
        var posed = new Mesh();
        var box = new Bounds();
        var isFirst = true;
        foreach (var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            skin.BakeMesh(posed, true);
            foreach (var corner in posed.vertices)
            {
                var point = Quaternion.Inverse(body.rotation) * (skin.transform.TransformPoint(corner) - body.position);
                if (isFirst) box = new Bounds(point, Vector3.zero);
                else box.Encapsulate(point);
                isFirst = false;
            }
        }

        Destroy(posed);

        // The scarf sticks out at the sides, so only the round outline counts.
        return isFirst ? (Vector3.up * .55f, .55f) : (box.center, (box.extents.y + box.extents.z) * .5f);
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
