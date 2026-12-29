using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// Why Bo cut down the bridge: to keep the fire away from Saga. It got there anyway, and then she couldn't get away.
public partial class Story
{
    private const string TakeTheLetter = "Take the letter to Bo";
    private const string TellSaga = "Tell Saga why";
    private const string MendTheBridge = "Build a new bridge";

    private const int LogsForBridge = 9;

    private IEnumerable<Step> LetterChapter()
    {
        var bridge = FindFirstObjectByType<Bridge>();
        var sign = FindFirstObjectByType<BridgeSign>();
        sign.SetLogsNeeded(LogsForBridge);

        yield return When("letter written");
        yield return new Talk(Cast.Bo, "Take Saga's letter to Bo",
            "Kotte: I've got a letter for you. It's from Saga.",
            "Bo: 'Dear Bo. Why did you cut down the bridge? Saga.'",
            "Bo: ...",
            "Bo: The fire was on it. It was on its way over to her. I thought that if there was no bridge, it couldn't get there.",
            "Kotte: But the Gallery burned too.",
            "Bo: I know. It jumped across anyway. And then she couldn't get away from it, because I had cut down the bridge.",
            "Kotte: You were trying to help her. You should tell her that.",
            "Bo: I don't know how. Could you do it?").For(TakeTheLetter);

        yield return new Talk(Cast.Saga, "Tell Saga what Bo said",
            "Kotte: The fire was on its way over the bridge. Bo cut it down to keep it away from you.",
            "Saga: ...Oh.",
            "Saga: I only saw the axe. I thought he didn't want me over there.",
            "Kotte: He thinks it's his fault that you got stuck here.",
            "Saga: It isn't. I want to tell him that myself. Will you help us build a new bridge?",
            "Saga: It takes nine logs. There are burnt trees on this island too.").For(TellSaga);
        Cast.Saga.Chat("Nine logs, down where the old bridge was.");

        yield return new BringLogs("Bring logs to the broken bridge", "Press {use} to put down the logs", LogsForBridge, sign.transform.position).For(MendTheBridge);
        bridge.Toggle();
        if (Restoring) sign.gameObject.SetActive(false);
        else Show(() => BuildTheBridge(bridge, sign));

        yield return new Scene(TwinsMeet);
        if (Restoring) PlaceTwinsTogether();
        Learned("twins are friends");
        Cast.Bo.Chat("This bridge is staying where it is.", "We have breakfast together now. Saga burns the toast.");
        Cast.Saga.Chat("Bo comes over for breakfast. He brings his own spoon.", "I'm going to paint the bridge. I just haven't picked a colour.");
    }

    private static readonly Vector3 BridgeEnd = new(-92f, 0f, 116f);

    private IEnumerator TwinsMeet()
    {
        var (bo, saga) = MeetingPlaces;
        var middle = (bo + saga) * .5f;

        // One comes over the new bridge, and the other from the cliff.
        var planks = FindFirstObjectByType<Bridge>().bridgeToggle.GetComponentsInChildren<Renderer>().Select(plank => plank.bounds.max)
            .OrderBy(top => top.z).ToArray();
        float OnBridge(Vector3 spot)
        {
            var ground = Props.Ground(spot.x, spot.z).y;
            if (spot.z < planks[0].z - 2.5f || spot.z > planks[^1].z + .5f) return ground;
            return Mathf.Max(ground, planks.OrderBy(top => Mathf.Abs(top.z - spot.z)).First().y - .1f);
        }

        if (!Dialogue.AutoAdvance)
            StartCoroutine(Cast.Bo.Body.RollTo(new Vector3(planks[0].x, 0f, planks[0].z - 4f), bo, saga, 4f, OnBridge));
        yield return TravelTo(middle + new Vector3(7.5f, 2.6f, -1f), middle + Vector3.up * .9f, new Vector3(-.1f, -.02f, .02f));
        if (Dialogue.AutoAdvance)
        {
            PlaceTwinsTogether();
        }
        else
        {
            StartCoroutine(Cast.Saga.Body.RollTo(Props.Ground(saga.x + 3f, saga.z + 11f), saga, bo, 2.6f));
            yield return Pause(3.4f);
        }

        Cue("ember");
        yield return Say(
            "Bo: Hello, Saga.",
            "Saga: Hello. Kotte told me what happened.",
            "Bo: I should have come and told you myself.",
            "Saga: There wasn't a bridge.",
            "Bo: ...No. That's true.",
            "Saga: I was so scared, Bo.",
            "Bo: So was I.",
            "Saga: Come on. I want to show you my new trees.");
        Cheer(.3f);
        yield return Pause(1.5f);
        EndCue(20f);
        yield return CutBack();
    }

    /// Log by log, from the carpenter's side to the painter's.
    private IEnumerator BuildTheBridge(Bridge bridge, BridgeSign sign)
    {
        // The long ones on the sides hold the others down, so they come last.
        var logs = bridge.bridgeToggle.GetComponentsInChildren<Renderer>()
            .OrderBy(log => log.bounds.size.z > 3f).ThenBy(log => log.bounds.center.z).ToArray();
        foreach (var log in logs) log.enabled = false;
        var (first, last) = (logs[0].bounds.center, logs.Last(log => log.bounds.size.z <= 3f).bounds.center);
        var middle = (first + last) * .5f;
        yield return TravelTo(middle + new Vector3(15f, 7f, -9f), middle, new Vector3(-.5f, .1f, .9f), 1.3f);
        Props.Vanish(sign.gameObject);
        yield return Pause(.5f);
        for (var i = 0; i < logs.Length; i++)
        {
            var log = logs[i].transform;
            var (place, turn) = (log.position, log.rotation);
            var note = .7f + .55f * i / logs.Length;
            logs[i].enabled = true;
            log.position = place + new Vector3(0f, 3.2f, 0f);
            Props.Fly(log, place, turn, .3f, .5f, () =>
            {
                Sounds.Vary("knock", .7f, note);
                Smoke.Dust(place, .8f, 4);
            });
            yield return Pause(Mathf.Lerp(.32f, .12f, i / (logs.Length * .6f)));
        }

        yield return Pause(.6f);
        SfxManager.Instance.PlaySfx("success", .5f);
        for (var i = 0; i < 5; i++) Firework.Sparkle(Vector3.Lerp(first, last, i / 4f) + Vector3.up, i, 14, 1.4f);
        yield return Pause(1.5f);
    }

    private static (Vector3 bo, Vector3 saga) MeetingPlaces =>
        (Props.Ground(BridgeEnd.x, BridgeEnd.z - 1.1f), Props.Ground(BridgeEnd.x, BridgeEnd.z + 1.1f));

    private void PlaceTwinsTogether()
    {
        var (bo, saga) = MeetingPlaces;
        Place(Cast.Bo, bo, saga);
        Place(Cast.Saga, saga, bo);
    }
}
