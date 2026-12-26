using System;
using System.Collections;
using AfterTheFire;
using UnityEngine;

/// The body of a character. Story decides what they say.
public class Npc : MonoBehaviour, IPlayerZone
{
    /// How long they take to turn to somebody after they came rolling.
    private const float TurnTime = .3f;

    /// How much of the way they have come, in time, when they begin to unfold.
    private const float UnfoldAt = .82f;

    [Tooltip("Trees this character wants on their island.")]
    public int numberOfConesToFetch = 5;

    [Tooltip("Lives on an island that burns, and hides until the fires are out.")]
    public bool islandNpc = true;

    /// Shown on the welcome sign of the island.
    public bool HasGivenBeetle { get; set; }

    private bool IsHiding => _body && _body.Curled;
    private HogBody _body;

    private void Awake()
    {
        _body = HogBody.Of(GetComponent<Animator>());
        _body.Snap(islandNpc);
    }

    public void ComeOut() => _body.Curled = false;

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
        if (islandNpc) _body.Snap(false);
    }

    /// Comes rolling along the ground, and stands up when they get there.
    public IEnumerator RollTo(Vector3 from, Vector3 to, Vector3 facing, float seconds, Func<Vector3, float> ground = null)
    {
        MoveTo(to);
        _body.Snap(true);
        var way = Vector3.ProjectOnPlane(to - from, Vector3.up);
        var forward = Quaternion.LookRotation(way);

        // Whole turns, so that they arrive the right way up.
        var turns = Mathf.Max(1f, Mathf.Round(way.magnitude / (2f * Mathf.PI * HogBody.Radius)));
        for (var t = 0f; t < 1f && !Dialogue.AutoAdvance; t += Time.deltaTime / seconds)
        {
            // Brakes before they stand up.
            _body.Curled = t < UnfoldAt;
            var come = 1f - (1f - t) * (1f - t) * (1f + .6f * t);
            var spot = Vector3.Lerp(from, to, come);
            spot.y = Mathf.Lerp(ground?.Invoke(spot) ?? Props.Ground(spot.x, spot.z).y, to.y, Mathf.InverseLerp(.85f, 1f, t));
            _body.Place(spot + Vector3.up * _body.Height, forward, come * turns * 360f);
            yield return null;
        }

        // Turns to whoever they came for while they unfold.
        transform.SetPositionAndRotation(to, forward);
        Smoke.Dust(to, .4f, 8);
        Sounds.Vary("pop", .5f, 1.1f, to);
        _body.Curled = false;
        Face(facing);
        var toThem = transform.rotation;
        for (var t = 0f; t < 1f && !Dialogue.AutoAdvance; t += Time.deltaTime / TurnTime)
        {
            transform.rotation = Quaternion.Slerp(forward, toThem, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }

        transform.rotation = toThem;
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
