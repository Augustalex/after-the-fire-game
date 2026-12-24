using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// Ture's telescope saw it all, and shows Kotte what really happened that night.
public partial class Story
{
    private const string FindTheLens = "Find the lens";
    private const string BuildABeacon = "Build a tower to aim at";
    private const string SeeTheTruth = "Look at midwinter night";

    private static readonly Vector2 LensSpot = new(84f, -78f);
    private static readonly Vector2 SignalSpot = new(70f, -120f);
    private static readonly Vector3 Telescope = new(155.9f, 73f, -133f);
    private static readonly Vector2 ObservatorySpot = new(163f, -135f);

    private IEnumerable<Step> MountainChapter()
    {
        var island = _islands["Island_4"];
        yield return When("tuva is done", "twins are friends").Note("It is a long way up. The others need me first.");

        yield return GoToIsland("Follow the smoke south-east, to Mt. Winter", island.name, 82f).For(SaveTheTrees);
        yield return new Scene(() => Arrive(island.name, 34f, 16f,
            "Kotte: It's so high. And it's burning all the way up.",
            "Ture: Hello down there! I estimate nine fires! A tenth would have been a rounder number, but do come up!",
            "Kotte: I've put out three islands. I can do a mountain. The air is thin up there, so I'll jump higher.")).For(SaveTheTrees);

        yield return new PutOutFires(island, "Climb Mt. Winter, and put out the fires").For(SaveTheTrees);
        Cast.Ture.Chat("Mind the edge. There is rather a lot of it.", "Up here you are closer to everything except the shop.");
        yield return new Talk(Cast.Ture, "Talk to Ture at the top",
            "Ture: Remarkable. Nine fires, one hedgehog, and a mountain. I calculated that it couldn't be done.",
            "Kotte: Ture, did you see what started it? Through the telescope?",
            "Ture: I see everything. I write it all down. But the telescope is blind now. The lens rolled off the mountain.",
            "Ture: Down the west side. It was round, you see. A design flaw.",
            "Kotte: I'll get it.",
            "Ture: It fell deep. Jump, and dive onto it with {use} in the air. Down is the quick part. I'd use my belly.").For(FindTheLens);
        Teach(Skill.Dive);

        yield return new DigUp("Find the lens in the snow below the mountain", "Lens", LensSpot.x, LensSpot.y, .8f).For(FindTheLens);
        yield return new Scene("Not a scratch! But the way up is long, and the clouds are coming in.",
            "If I raise a tower down here, Ture can point the telescope at it and aim it right.").For(BuildABeacon);

        yield return new BuildUp("Raise a tall tower for Ture to aim at", 2.6f, SignalSpot).For(BuildABeacon);
        var beacon = NaturalGround(SignalSpot.x, SignalSpot.y) + Vector3.up * 2.6f;
        AddFlame(beacon, .8f);
        Teach(Skill.GiantBall);

        yield return new Talk(Cast.Ture, "Bring the lens to Ture",
            "Ture: Splendid. In with the lens... aim at your tower... ah! Sharp as a spine.",
            "Ture: Now then. Midwinter night. I have it noted here, minute by minute.",
            "Ture: The telescope remembers where it pointed. Come and look for yourself.").For(SeeTheTruth);
        yield return new GoTo("Look through the telescope", Telescope, 3.5f).For(SeeTheTruth);
        yield return new Scene(TheNightOfTheFire).For(SeeTheTruth);
        Learned("knows the truth");

        yield return new Talk(Cast.Ture, "Talk to Ture",
            "Kotte: It was me.",
            "Ture: Yes. I recognised the angle. From Home, five minutes to midnight. A lovely shot, by the way.",
            "Kotte: I burned everyone's islands. I just wanted it to be pretty.",
            "Ture: You sent up a light, and it met another light. Nobody could have calculated that.",
            "Ture: Stars don't belong down here. It must be so cold. It ran from tree to tree, hugging them.",
            "Kotte: It was trying to get warm...",
            "Ture: And you have been putting it out, one fire at a time. As you should. But I do wonder where it is now.",
            "Ture: Help me with the trees. Then go home and tell them. The truth is lighter when you carry it together.").For(PlantAForest);
        yield return new PlantTrees(island, "Plant pine cones on Mt. Winter").For(PlantAForest);
        Bloom(147f, -129f, 120f, 120f, 110, 14);
        Props.Stand("Observatory", ObservatorySpot.x, ObservatorySpot.y, 300f, 1.1f);

        yield return new Talk(Cast.Ture, "Say goodbye to Ture",
            "Ture: A proper roof over the telescope! Bo sent a drawing. It has five walls. I'm rather fond of it.",
            "Ture: One beetle for Maj. I have named it Beetlejuice, after the star. Nobody laughs. It's a very good joke.").For(PlantAForest);
        GiveBeetle(Cast.Ture);
        Learned("ture is done");
        Cast.Ture.Chat("There is a gap in the Little Hedgehog. One star is missing.", "It's getting colder. I have it noted. Every night, two degrees.");
    }

    /// The same night as in the beginning, but now with the telescope.
    private IEnumerator TheNightOfTheFire()
    {
        var before = Mood.Current;
        var start = Props.Ground(RocketSpot.x, RocketSpot.y);
        var high = start + new Vector3(2f, 24f, 14f);
        yield return Fade(1f, .6f);
        Mood.Set(Mood.Kind.Night, 0f);
        yield return CutTo(start + new Vector3(-13f, 9f, -20f), start + new Vector3(1f, 9f, 4f), new Vector3(.2f, .3f, 0f));

        var rocket = Props.Add("Rocket", start, 0f, 1.6f);
        Firework.Trail(rocket.transform);
        yield return Say("Midwinter night. That's Home. That's my firework, with the pine cone on it.");
        SfxManager.Instance.audioSource.PlayOneShot(assets.fireworks, .5f);
        for (var t = 0f; t < 1f && !Dialogue.AutoAdvance; t += Time.deltaTime / 1.8f)
        {
            rocket.transform.position = Vector3.Lerp(start, high, t * t);
            yield return null;
        }

        Ember.Appear(high + Vector3.up * 2f);
        Destroy(rocket);
        Firework.Burst(high, 0, 1.3f);
        yield return Say("There. Look, right above it. A star. A tiny one. It had come close to see.",
            "And my firework hit it.");
        Ember.RunTo(start + new Vector3(30f, -2f, 30f));
        yield return Pause(2.2f);
        Ember.Leave();
        yield return Say("It fell. It's the red light. It was never a monster.",
            "Everybody's islands. The paintings. The bridge. It was my wish, and my firework. All of it was me.");
        yield return Fade(1f, .8f);
        Mood.Set(before, 0f);
        yield return CutBack();
    }
}
