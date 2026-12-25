using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// The truth about the bridge between the twins.
public partial class Story
{
    private const string TakeTheLetter = "Take the letter to Bo";
    private const string TellSaga = "Tell Saga the truth";
    private const string MendTheBridge = "Mend the bridge";

    private const int LogsForBridge = 9;

    private IEnumerable<Step> LetterChapter()
    {
        var bridge = FindFirstObjectByType<Bridge>();
        var sign = FindFirstObjectByType<BridgeSign>();
        sign.SetLogsNeeded(LogsForBridge);

        yield return When("letter written");
        yield return new Talk(Cast.Bo, "Take Saga's letter to Bo",
            "Kotte: This is from Saga.",
            "Bo: 'Dear Bo. I found the ropes. They didn't burn. They were cut. I saw your axe marks.'",
            "Bo: 'You left me on the other side with the fire. Don't come here. Saga.'",
            "Kotte: ...Is it true? Did you cut the bridge?",
            "Bo: Yes.",
            "Bo: The fire was running along it, Kotte. Straight at her. The planks were burning under my feet.",
            "Bo: She would have come over to help me. She'd have run right into it. You know how she is.",
            "Bo: So I cut it. Better she hates me over there than... than the other thing.",
            "Kotte: You have to tell her!",
            "Bo: I'm no good with words. You tell her. Show her this. It's my sleeve. What's left of it.").For(TakeTheLetter);

        yield return new Talk(Cast.Saga, "Tell Saga what Bo said",
            "Kotte: He did cut the bridge. The fire was on it. It was coming for you.",
            "Kotte: He stood on the burning planks and chopped. This is what's left of his sleeve.",
            "Saga: ...",
            "Saga: He knew I'd come running. Of course I would have. The great wooden idiot.",
            "Saga: He let me think... He was going to let me hate him. For ever. Rather than say it.",
            "Saga: Kotte. We're building that bridge. Nine logs. There are dead trees here too. GO!").For(TellSaga);
        Cast.Saga.Chat("Nine logs! Roll, Kotte, roll!");

        yield return new BringLogs("Bring logs to the broken bridge", "Press {use} to put down the logs", LogsForBridge, sign.transform.position).For(MendTheBridge);
        bridge.Toggle();
        if (Restoring) sign.gameObject.SetActive(false);
        else Show(() => BuildTheBridge(bridge, sign));

        yield return new Scene(TwinsMeet);
        if (Restoring) PlaceTwinsTogether();
        Learned("twins are friends");
        Cast.Bo.Chat("She painted the mill. Blue. I said I hated it. I don't.", "Best bridge I've made. Five legs.");
        Cast.Saga.Chat("He cried. He says it was sawdust.", "I'm painting the bridge. Every plank a new colour. Bo hasn't noticed yet.");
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
            "Saga: You cut my bridge.",
            "Bo: I did.",
            "Saga: You could have said why.",
            "Bo: Would you have listened?",
            "Saga: No. I'd have run across it to argue.",
            "Bo: Well then.",
            "Saga: Come here, you stupid plank.",
            "Bo: Mind the paint. ...Sis. I missed you.");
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
