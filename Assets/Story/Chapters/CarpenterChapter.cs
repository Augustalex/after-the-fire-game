using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// Bo has lost his workshop, and doesn't want to say why the bridge to his twin is gone. The first island, so it takes
/// things one by one.
public partial class Story
{
    private const string FindTheToolbox = "Find the toolbox";
    private const string BuildAWorkbench = "Build a workbench";
    private const string MendTheTrack = "Mend the sled track";

    private const int LogsForWorkshop = 4;
    private static readonly Vector2 ToolboxSpot = new(-44f, 34f);
    private static readonly Vector2 WorkshopSpot = new(-90f, 47f);

    /// The top of the hill behind Bo, where nobody rolls by.
    private static readonly Vector2 WindmillSpot = new(-94.5f, 38.5f);

    /// The track from Home to the island, and the hole in the middle of it.
    private static readonly Vector2 TrackStart = new(-52f, 14f);
    private static readonly Vector2 TrackEnd = new(-73f, 44f);
    private static readonly Vector2 HoleSpot = (TrackStart + TrackEnd) * .5f;

    private IEnumerable<Step> CarpenterChapter()
    {
        var island = _islands["Island_1"];
        yield return When("sent out");

        yield return GoToIsland("Roll towards the smoke, to Carpenter's Island", island.name, 46f).For(SaveTheTrees);
        yield return new Scene(() => Arrive(island.name, 17f, 8f,
            "Bo: Over here! The trees are burning!",
            "Kotte: I'm coming, Bo!",
            "Bo: Roll right into them! As hard as you can!")).For(SaveTheTrees);

        yield return new PutOutFires(island, "Roll a big ball into the burning trees").For(SaveTheTrees);
        Cast.Bo.Chat("Mind the soot.", "I've built this place once. I can do it again.");
        yield return new Talk(Cast.Bo, "Talk to Bo",
            "Bo: That was the last one. Thank you.",
            "Kotte: Are you hurt?",
            "Bo: No. But the workshop is gone, and so is the mill.",
            "Bo: My toolbox flew off when the roof went. It landed out there, deep in the snow.",
            "Bo: You can dig for it. Or do it the quick way: jump, and at the top, press {use} and drop like a stone.").For(FindTheToolbox);
        Teach(Skill.Dive);

        yield return new DigUp("Dive onto the flag to reach the toolbox", "Toolbox", ToolboxSpot.x, ToolboxSpot.y, .85f).For(FindTheToolbox);

        yield return new Talk(Cast.Bo, "Take the toolbox to Bo",
            "Bo: Everything is still in it. Good.",
            "Bo: Now I need wood. The burnt trees are dead, but they're dry and straight. Knock them over at full speed.",
            "Bo: Four logs are enough for a workbench.").For(BuildAWorkbench);
        yield return new BringLogs("Fell burnt trees and bring Bo logs", "Press {use} to give Bo the logs", LogsForWorkshop, Cast.Bo.Body.transform.position).For(BuildAWorkbench);
        Construct("Workbench", WorkshopSpot, 200f, 1.3f, .7f, .6f);

        yield return new Talk(Cast.Bo, "See what Bo is making",
            "Bo: It wobbles a bit, but it'll do.",
            "Bo: The mill is next. The planks and the sails are on my sled, but it's stuck out on the track.",
            "Bo: A burning tree rolled across the track, and melted a hole right through it. The sled can't get over.",
            "Kotte: I can fill it. I've got plenty of snow.",
            "Bo: Fill it all the way up to the edge, then. The sled is heavy.").For(MendTheTrack);
        var way = TrackEnd - TrackStart;
        var sled = StandSled(-6.5f);
        yield return new FillHole("Fill the hole in the sled track with snow. Hold {build}", HoleSpot, way).For(MendTheTrack);
        yield return new Scene(() => SledCrosses(sled)).For(MendTheTrack);
        Destroy(sled);
        Construct("Windmill", WindmillSpot, 110f, 1.6f, 1.35f, 3.6f, AddSails);
        yield return new Talk(Cast.Bo, "Look at Bo's mill",
            "Bo: It's turning. I've missed that sound.",
            "Kotte: Bo, what happened to the bridge over to Saga's island?",
            "Bo: It's gone.",
            "Kotte: Did it burn?",
            "Bo: ...I'd rather talk about trees. We need new ones.",
            "Bo: See the green pines out on the snow? They're full of pine cones.",
            "Bo: But they don't let go for a tap. Roll up a BIG ball, take a run-up, and hit the trunk.").For(PlantAForest);
        yield return new ShakeCones("Run a big ball into a green tree to shake out a pine cone", 1).For(PlantAForest);
        yield return new PlantTrees(island, "Plant pine cones on Carpenter's Island").For(PlantAForest);
        Bloom(-88f, 60f, 34f, 56f, 45, 11);
        Mood.Set(Mood.Kind.Clear, 12f);
        WatchTheGreen(island);

        yield return new Talk(Cast.Bo, "Show Bo the saplings",
            "Bo: They're small. But they'll grow.",
            "Bo: Here's a beetle for Maj's stew.",
            "Bo: There's still smoke over the Gallery, north of here. That's where my sister lives. And Tuva on Tiny Hill has been shouting all day.",
            "Kotte: Is there anything I should tell Saga?",
            "Bo: ...You can tell her that the mill is turning.").For(PlantAForest);
        GiveBeetle(Cast.Bo);
        Learned("bo is done");
        Cast.Bo.Chat("How is Saga? Is she all right?", "I've got the wood for a new bridge. I just haven't started.",
            "I made Saga a chair when we were six. It had five legs. She painted it blue.");
    }

    /// The sled on its track, so many metres past the hole.
    private static GameObject StandSled(float along)
    {
        var way = (TrackEnd - TrackStart).normalized;
        var spot = HoleSpot + way * along;
        return Props.Stand("Sled", spot.x, spot.y, Mathf.Atan2(way.x, way.y) * Mathf.Rad2Deg);
    }

    /// Bo's sled comes over the snow that the player has put there.
    private IEnumerator SledCrosses(GameObject sled)
    {
        var way = new Vector3((TrackEnd - TrackStart).normalized.x, 0f, (TrackEnd - TrackStart).normalized.y);
        var middle = Props.Ground(HoleSpot.x, HoleSpot.y);
        var across = Vector3.Cross(Vector3.up, way);
        yield return Fade(1f, .3f);
        StepAside(middle.x - across.x * 4.5f, middle.z - across.z * 4.5f);
        Look(middle + across * 11f + way * 4f + Vector3.up * 5f, middle + way * 2f, way * .5f);
        yield return Pause(.2f);
        yield return Fade(0f, .4f);
        yield return Pause(.4f);
        yield return Say("Kotte: It's flat now, Bo! Let it come!", "Bo: Let's see if it holds.");
        Sounds.Play("creak", .4f, .7f);
        var speed = 0f;
        var puffed = -7f;
        for (var along = -6.5f; along < 15f && !Dialogue.AutoAdvance; along += Time.deltaTime * speed)
        {
            // Heavy, so it takes a while to get going.
            speed = Mathf.MoveTowards(speed, 5.5f, Time.deltaTime * 3f);
            Slide(sled.transform, middle + way * along, way);
            if (along > puffed)
            {
                puffed = along + .7f;
                Smoke.Dust(sled.transform.position - way * 1.2f, .5f, 4);
                Sounds.Vary("whoosh", .12f, .6f);
            }
            yield return null;
        }

        Cheer(.25f);
        yield return Say("Bo: It held. Come up, and I'll show you what the planks are for.");

        // The mill comes next.
        yield return Fade(1f, .3f);
    }

    /// Lies on the snow as it is, front and back.
    private static void Slide(Transform sled, Vector3 spot, Vector3 way)
    {
        var front = Props.Ground(spot.x + way.x * 1.2f, spot.z + way.z * 1.2f);
        var back = Props.Ground(spot.x - way.x * 1.2f, spot.z - way.z * 1.2f);
        sled.SetPositionAndRotation((front + back) * .5f, Quaternion.LookRotation(front - back));
    }

    private static void AddSails(GameObject mill)
    {
        var rotor = Instantiate(Instance.assets.Find("WindmillRotor"), mill.transform);
        rotor.transform.localPosition = new Vector3(0f, 3.3f, 1.6f);
        Props.Pop(rotor);
        rotor.AddComponent<Spinning>().easeIn = Instance.Restoring ? 0f : 4f;
    }
}
