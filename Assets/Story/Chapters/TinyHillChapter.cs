using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// Tuva is the only one who saw what fell from the sky, and nobody believes them.
public partial class Story
{
    private const string WinTheRace = "Win the race";
    private const string HitTheTargets = "Hit the targets";
    private const string JumpTheHoop = "Jump through the hoop";
    private const string FindTheRedLight = "Find the red light";

    private static readonly Vector2 HillMiddle = new(101f, 93f);
    private static readonly Vector2 LandingSpot = new(152f, 60f);
    private static readonly Vector2 HoopSpot = new(66f, 50f);
    private static readonly Vector2 FortSpot = new(115.5f, 95.5f);

    private IEnumerable<Step> TinyHillChapter()
    {
        var island = _islands["Island_3"];
        yield return When("bo is done").Note("One island at a time.");

        yield return GoToIsland("Follow the smoke east, to Tiny Hill", island.name, 62f).For(SaveTheTrees);
        yield return new Scene(() => Arrive(island.name, 24f, 11f,
            "Tuva: HEY! YOU! ROUND ONE! My hill is on fire and I can't blow it out! I TRIED!",
            "Kotte: Hold on, I'm on my way up!",
            "Tuva: There are SIX of them! I counted! Get them ALL!")).For(SaveTheTrees);

        yield return new PutOutFires(island, "Put out the fires on Tiny Hill").For(SaveTheTrees);
        Cast.Tuva.Chat("I'm not little. I'm compact.", "Wanna race? You'd lose.");
        yield return new Talk(Cast.Tuva, "Talk to Tuva",
            "Tuva: THAT WAS AMAZING! You went WHOOSH and it went PSSSHH!",
            "Kotte: Are you here all alone?",
            "Tuva: I'm the boss of this hill. Listen. I know what did it. A red light. It fell out of the SKY.",
            "Tuva: It bounced! Boing, boing, and everything it touched caught fire. Nobody believes me.",
            "Kotte: A red light... I believe you.",
            "Tuva: Then you're in my gang. But first the test. Everyone in the gang has to be FAST.").For(WinTheRace);

        yield return new Race("Race through the gates around Tiny Hill", 19f, RaceTrack().ToArray()).For(WinTheRace);
        yield return new Talk(Cast.Tuva, "Report to Tuva",
            "Tuva: You didn't even fall over! OK. Test two. Aim!",
            "Tuva: You can throw bits of your ball, with {throw}. I hit Bo in the hat once. From HERE.",
            "Tuva: It works on fires too, by the way. I'd have done it myself, but I was, um, hiding.").For(HitTheTargets);
        Teach(Skill.Throw);

        yield return new HitTargets("Hit the targets with snowballs. Press {throw}", new Vector2(66f, 78f), new Vector2(60f, 90f),
            new Vector2(64f, 104f), new Vector2(72f, 118f)).For(HitTheTargets);
        yield return new Talk(Cast.Tuva, "Report to Tuva",
            "Tuva: Four out of four! Last test. The hoop. It's really high. I've never managed it.",
            "Tuva: You can't jump that high. NOBODY can. You'd have to build something first.",
            "Kotte: Like a ramp?",
            "Tuva: Like a REALLY BIG ramp.").For(JumpTheHoop);
        yield return new JumpThrough("Build a ramp and jump through the hoop", HoopSpot.x, HoopSpot.y, 8.2f, 0f).For(JumpTheHoop);
        if (!Restoring) Cheer(.4f);

        yield return new Talk(Cast.Tuva, "Join the gang",
            "Tuva: WE HAVE A GANG! I'm the chief. You're the other one.",
            "Tuva: Secret mission: I know where the red light hit the first time. It's DEEP. You have to dive to reach it.",
            "Tuva: Jump super high, then {use} in the air. Then you're a cannonball. Find out what it was!").For(FindTheRedLight);
        Teach(Skill.Dive);
        yield return new DigUp("Dive where the red light first landed", "BurntRocket", LandingSpot.x, LandingSpot.y, .95f).For(FindTheRedLight);
        yield return new Scene(
            "It's a burnt tube on a stick. It smells like midwinter night.",
            "There's a mark on it. A small pine cone.",
            "I know that mark. I painted it. This is my firework.").For(FindTheRedLight);
        Learned("found the rocket");

        yield return new Talk(Cast.Tuva, "Talk to Tuva about the find",
            "Tuva: What was it? Was it a star? Was it a DRAGON?",
            "Kotte: It's... a firework.",
            "Tuva: Huh. But fireworks go up. The red light came down. And it was ALIVE. It looked at me.",
            "Tuva: Whose is it? It's got a little cone on it.",
            "Kotte: ...",
            "Tuva: You look funny. Let's plant trees. Planting always cheers me up.").For(PlantAForest);
        yield return new PlantTrees(island, "Plant pine cones on Tiny Hill").For(PlantAForest);
        Bloom(101f, 93f, 56f, 50f, 60, 13);
        WatchTheGreen(island);
        Construct("House", FortSpot, 180f, .9f, 1.7f, 1.5f);

        yield return new Talk(Cast.Tuva, "Admire Tuva's new den",
            "Tuva: A gang needs a den! Bo sent the planks. He says it's a loan. He's so nice when he's angry.",
            "Tuva: Here's a beetle. His name is Lars. Tell Maj he likes warm places.",
            "Tuva: If you want to know about things in the sky, ask Ture on Mt. Winter. He looks up all day.").For(PlantAForest);
        GiveBeetle(Cast.Tuva);
        Learned("tuva is done");
        Cast.Tuva.Chat("Gang rule one: no secrets.", "Do you think the red light is cold? It looked cold.", "I told Lars a story. He's a good listener.");
    }

    private static IEnumerable<Vector2> RaceTrack()
    {
        const int gates = 9;
        for (var i = 0; i < gates; i++)
        {
            // An oval around the hill, a little further out now and then so that it isn't only a circle.
            var angle = (200f + i * 38f) * Mathf.Deg2Rad;
            var reach = 1f + .12f * (i % 2);
            yield return HillMiddle + new Vector2(Mathf.Sin(angle) * 44f, Mathf.Cos(angle) * 41f) * reach;
        }
    }
}
