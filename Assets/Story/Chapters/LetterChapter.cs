using System.Collections;
using System.Collections.Generic;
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

        yield return new BringLogs("Bring logs to the broken bridge", LogsForBridge, sign.transform.position).For(MendTheBridge);
        bridge.Toggle();
        sign.gameObject.SetActive(false);
        if (!Restoring) SfxManager.Instance.PlaySfx("success", .5f);

        yield return new Scene(TwinsMeet);
        PlaceTwinsTogether();
        Learned("twins are friends");
        Cast.Bo.Chat("She painted the mill. Blue. I said I hated it. I don't.", "Best bridge I've made. Five legs.");
        Cast.Saga.Chat("He cried. He says it was sawdust.", "I'm painting the bridge. Every plank a new colour. Bo hasn't noticed yet.");
    }

        private static readonly Vector3 BridgeEnd = new(-92f, 0f, 116f);

    private IEnumerator TwinsMeet()
    {
        PlaceTwinsTogether();
        var middle = (Cast.Bo.Body.transform.position + Cast.Saga.Body.transform.position) * .5f;
        yield return CutTo(middle + new Vector3(7f, 3f, -5f), middle + Vector3.up, Vector3.up * .03f);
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
        yield return CutBack();
    }

    private void PlaceTwinsTogether()
    {
        var bo = Props.Ground(BridgeEnd.x - 1.1f, BridgeEnd.z);
        var saga = Props.Ground(BridgeEnd.x + 1.1f, BridgeEnd.z);
        Place(Cast.Bo, bo, saga);
        Place(Cast.Saga, saga, bo);
    }
}
