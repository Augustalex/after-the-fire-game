using System.Collections;
using System.Linq;
using AfterTheFire;
using UnityEngine;

/// Decides what is heard.
public partial class Story
{
    /// Closer than this to a burning tree it gets tense, and it stays that way until the player is farther off.
    private const float DangerNear = 24f;
    private const float DangerOver = 40f;

    /// A scene has a tune of its own.
    private string _cue;
    private bool _inDanger;
    private float _nextLook;

    /// Seconds below the kite. Short hops don't change the music, and neither does a short stop.
    private float _gliding;
    private bool _windy;

    public Music Music { get; private set; }

    private void Cue(string tune)
    {
        if (!Restoring) _cue = tune;
    }

    /// The tune of a scene goes on for a while after it.
    private void EndCue(float after = 0f)
    {
        var tune = _cue;
        StartCoroutine(End());

        IEnumerator End()
        {
            yield return Pause(after);
            if (_cue == tune) _cue = null;
        }
    }

    private void ChooseMusic()
    {
        if (Time.time > _nextLook)
        {
            _nextLook = Time.time + .5f;
            _inDanger = NearestFire() < (_inDanger ? DangerOver : DangerNear);
        }

        _gliding = Kite.IsFlying ? Mathf.Min(_gliding + Time.deltaTime, 4f) : Mathf.Max(0f, _gliding - Time.deltaTime);
        _windy = _gliding > 1.6f || _windy && _gliding > 0f;
        Music.Tune = _cue ?? (_quests.Any(quest => quest.Current is Race {IsOn: true} or BigRace {IsOn: true}) ? "race"
            : Storm.Strength > .3f ? ""
            : _windy ? "kite"
            : _inDanger ? "danger"
            : Mood.Current == Mood.Kind.Frost ? Knows("ember is safe") ? "ember" : "frost"
            : null);
    }

    private float NearestFire()
    {
        var player = PlayerPosition;
        var nearest = float.PositiveInfinity;
        foreach (var island in _islands.Values)
        {
            if (island.State.State != IslandState.OnFire) continue;
            foreach (var tree in island.trees)
            {
                if (!tree) continue;
                var distance = (tree.transform.position - player).magnitude;
                if (distance < nearest && GameWorld.Entities.Exists(tree.Entity) &&
                    GameWorld.Entities.GetComponentData<AfterTheFire.DeadTree>(tree.Entity).State == DeadTreeState.Burning)
                    nearest = distance;
            }
        }

        return nearest;
    }
}
