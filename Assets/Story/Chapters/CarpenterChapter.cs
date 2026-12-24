using System.Collections.Generic;
using UnityEngine;

/// Bo has lost his workshop, and hides why the bridge to his twin is gone. The first island, so it takes things one by one.
public partial class Story
{
    private const string FindTheToolbox = "Find the toolbox";
    private const string BuildAWorkbench = "Build a workbench";
    private const string StopTheWind = "Stop the west wind";

    private const int LogsForWorkshop = 4;
    private static readonly Vector2 ToolboxSpot = new(-44f, 34f);
    private static readonly Vector2 WorkshopSpot = new(-93f, 40f);
    private static readonly Vector2 WindmillSpot = new(-92f, 53f);
    private static readonly Vector2 SnowbreakSpot = new(-122f, 66f);

    private IEnumerable<Step> CarpenterChapter()
    {
        var island = _islands["Island_1"];
        yield return When("sent out");

        yield return GoToIsland("Roll towards the smoke, to Carpenter's Island", island.name, 46f).For(SaveTheTrees);
        yield return new Scene(() => Arrive(island.name, 17f, 8f,
            "Bo: Not the big pine! I planted that one! Get away from it, you... you flickering thing!",
            "Kotte: Bo! I'm coming! I'm a snowball!",
            "Bo: Then don't just stand there! Hit them hard! The trees, not me!")).For(SaveTheTrees);

        yield return new PutOutFires(island, "Roll a big ball into the burning trees").For(SaveTheTrees);
        Cast.Bo.Chat("Mind the soot.", "I measure twice and get cold once.");
        yield return new Talk(Cast.Bo, "Talk to Bo",
            "Bo: Hmph. You put it out.",
            "Kotte: Are you hurt?",
            "Bo: The workshop is gone. The mill is gone. I am fine.",
            "Bo: My toolbox flew off when the roof went. It fell from high up, so it went deep. Rolling won't reach it.",
            "Bo: You'll have to dive onto it. Jump, and at the top, press {use} and drop like a stone.").For(FindTheToolbox);
        Teach(Skill.Dive);

        yield return new DigUp("Dive onto the flag to reach the toolbox", "Toolbox", ToolboxSpot.x, ToolboxSpot.y, .85f).For(FindTheToolbox);

        yield return new Talk(Cast.Bo, "Take the toolbox to Bo",
            "Bo: Every chisel in its place. That's something.",
            "Bo: Now wood. The burnt trees are dead, but they're dry and straight. Knock them over at full speed.",
            "Bo: Fire takes, a carpenter gives back. Four logs and I'll have a workbench by supper.").For(BuildAWorkbench);
        yield return new BringLogs("Fell burnt trees and bring Bo logs", LogsForWorkshop, Cast.Bo.Body.transform.position).For(BuildAWorkbench);
        Props.Stand("Workbench", WorkshopSpot.x, WorkshopSpot.y, 200f, 1.3f);

        yield return new Talk(Cast.Bo, "See what Bo is making",
            "Bo: There. It wobbles. Everything wobbles today.",
            "Bo: Before I build higher, I need shelter from the west wind. The trees used to do that.",
            "Bo: Can you raise a snowbank on that side? A long one. You are the only shovel I've got.").For(StopTheWind);
        yield return new BuildUp("Raise a snowbank west of the island", 1.4f,
            new Vector2(SnowbreakSpot.x, SnowbreakSpot.y - 8f), SnowbreakSpot, new Vector2(SnowbreakSpot.x, SnowbreakSpot.y + 8f)).For(StopTheWind);

        AddWindmill(WindmillSpot);
        yield return new Talk(Cast.Bo, "Look at Bo's mill",
            "Bo: She turns! Listen to that. That's the sound of this island breathing.",
            "Kotte: Bo, what happened to the bridge over to Saga?",
            "Bo: ...It broke.",
            "Bo: Trees. We need new trees. Hit a green one with a really big ball and it'll drop a pine cone.").For(PlantAForest);
        yield return new PlantTrees(island, "Plant pine cones on Carpenter's Island").For(PlantAForest);
        Bloom(-88f, 60f, 34f, 56f, 45, 11);
        Mood.Set(Mood.Kind.Clear);

        yield return new Talk(Cast.Bo, "Show Bo the saplings",
            "Bo: Look at them. No bigger than thumbs. I won't see them full grown.",
            "Bo: ...Plant them anyway. That's the whole trick, isn't it.",
            "Bo: Here. A beetle for Maj. The fattest one I had left.",
            "Bo: There's still smoke over the Gallery, north of here. And the little one on Tiny Hill has been shouting all day.",
            "Kotte: The Gallery... isn't that where Saga lives? Your sister?",
            "Bo: ...Tell her the mill turns. Nothing else.").For(PlantAForest);
        GiveBeetle(Cast.Bo);
        Learned("bo is done");
        Cast.Bo.Chat("The bridge? It broke. Bridges do.", "Is Saga eating? She forgets, when she paints.",
            "I made a chair for Saga when we were six. It had five legs. She painted it blue.");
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
