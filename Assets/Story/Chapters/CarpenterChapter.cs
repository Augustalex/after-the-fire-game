using System.Collections.Generic;
using UnityEngine;

/// Bo has lost his workshop, and hides why the bridge to his twin is gone.
public partial class Story
{
    private const int LogsForWorkshop = 4;
    private const int LogsForBridge = 9;
    private static readonly Vector2 ToolboxSpot = new(-44f, 34f);
    private static readonly Vector2 WorkshopSpot = new(-93f, 40f);
    private static readonly Vector2 WindmillSpot = new(-92f, 53f);
    private static readonly Vector2 SnowbreakSpot = new(-122f, 66f);

    private IEnumerable<Step> CarpenterChapter()
    {
        var island = _islands["Island_1"];
        var bridge = FindFirstObjectByType<Bridge>();
        var sign = FindFirstObjectByType<BridgeSign>();
        sign.SetLogsNeeded(LogsForBridge);
        yield return When("sent out");

        yield return new PutOutFires(island, "Put out the fires on Carpenter's Island");
        Cast.Bo.Chat("Mind the soot.", "I measure twice and get cold once.");
        yield return new Talk(Cast.Bo, "Talk to Bo",
            "Bo: Hmph. You put it out.",
            "Kotte: Are you hurt?",
            "Bo: The workshop is gone. The mill is gone. I am fine.",
            "Bo: My toolbox flew off when the roof went. It fell from high up, so it went deep. Rolling won't reach it.",
            "Bo: You'll have to dive onto it. Jump, and at the top, curl up tight and drop like a stone. E or B, in the air.");
        Teach(Skill.Dive);

        yield return new DigUp("Dive onto the flag to reach the toolbox", "Toolbox", ToolboxSpot.x, ToolboxSpot.y, .85f);

        yield return new Talk(Cast.Bo, "Take the toolbox to Bo",
            "Bo: Every chisel in its place. That's something.",
            "Bo: Now wood. The burnt trees are dead, but they're dry and straight. Knock them over at full speed.",
            "Bo: Fire takes, a carpenter gives back. Four logs and I'll have a workbench by supper.");
        yield return new BringLogs("Fell burnt trees and bring Bo logs", LogsForWorkshop, Cast.Bo.Body.transform.position);
        Props.Stand("Workbench", WorkshopSpot.x, WorkshopSpot.y, 200f, 1.3f);

        yield return new Talk(Cast.Bo, "See what Bo is making",
            "Bo: There. It wobbles. Everything wobbles today.",
            "Bo: Before I build higher, I need shelter from the west wind. The trees used to do that.",
            "Bo: Can you raise a snowbank on that side? A long one. You are the only shovel I've got.");
        yield return new BuildUp("Raise a snowbank west of the island", 1.4f,
            new Vector2(SnowbreakSpot.x, SnowbreakSpot.y - 8f), SnowbreakSpot, new Vector2(SnowbreakSpot.x, SnowbreakSpot.y + 8f));

        AddWindmill(WindmillSpot);
        yield return new Talk(Cast.Bo, "Look at Bo's mill",
            "Bo: She turns! Listen to that. That's the sound of this island breathing.",
            "Kotte: Bo, what happened to the bridge over to Saga?",
            "Bo: ...It broke.",
            "Bo: Trees. We need new trees. Hit a green one with a really big ball and it'll drop a pine cone.");
        yield return new PlantTrees(island, "Plant pine cones on Carpenter's Island");
        Bloom(-88f, 60f, 34f, 56f, 45, 11);
        Mood.Set(Mood.Kind.Clear);

        yield return new Talk(Cast.Bo, "Show Bo the saplings",
            "Bo: Look at them. No bigger than thumbs. I won't see them full grown.",
            "Bo: ...Plant them anyway. That's the whole trick, isn't it.",
            "Bo: Here. A beetle for Maj. And if you go to Saga... say the mill turns. Nothing else.");
        GiveBeetle(Cast.Bo);
        Learned("bo is done");
        Cast.Bo.Chat("The bridge? It broke. Bridges do.", "Is Saga eating? She forgets, when she paints.",
            "I made a chair for Saga when we were six. It had five legs. She painted it blue.");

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
            "Bo: I'm no good with words. You tell her. Show her this. It's my sleeve. What's left of it.");
        Learned("bo confessed");

        yield return When("saga knows");
        yield return new BringLogs("Bring logs to the broken bridge", LogsForBridge, sign.transform.position);
        bridge.Toggle();
        sign.gameObject.SetActive(false);
        if (!Restoring) SfxManager.Instance.PlaySfx("success", .5f);
        Learned("bridge is built");
        Cast.Bo.Chat("She painted the mill. Blue. I said I hated it. I don't.", "Best bridge I've made. Five legs.");
    }

    private static void AddWindmill(Vector2 spot)
    {
        const float scale = 1.6f;
        const float yaw = 130f;
        var mill = Props.Stand("Windmill", spot.x, spot.y, yaw, scale);
        var rotor = Instantiate(Instance.assets.Find("WindmillRotor"), mill.transform);
        rotor.transform.localPosition = new Vector3(0f, 3.3f, 1.6f);
        rotor.AddComponent<Spinning>();
    }
}
