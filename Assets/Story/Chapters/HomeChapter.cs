using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// A night with fireworks and the morning after it. Then learning to roll, dig, put out fires and build.
public partial class Story
{
    private const string FindTheLadle = "Find Maj's ladle";
    private const string SaveTheWood = "Save the firewood";
    private const string FetchTheLid = "Fetch the pot lid";
    private const string GoOutAndHelp = "Go out and help";
    private const string SaveTheTrees = "Put out the fires";
    private const string PlantAForest = "Plant a new forest";

    private const int BeetlesForStew = 4;
    private static readonly Vector2 LadleSpot = new(22f, -52f);
    private static readonly Vector2 LidSpot = new(4f, -46f);
    private const float LidHeight = 7.6f;
    private static readonly Vector2 WoodSpot = new(-10f, -48f);

    /// Where the rocket stood that night.
    private static readonly Vector2 RocketSpot = new(8f, -24f);

    private IEnumerable<Step> HomeChapter()
    {
        Pot.Instance.SetFire(false);
        Cast.Maj.Chat("Shoulders down, chin in, and roll.", "I am old. I supervise.");
        yield return new Scene(MidwinterNight);
        Mood.Set(Mood.Kind.Smoke, 0f);

        yield return new Talk(Cast.Maj, "Walk up to Maj with {move}",
            "Maj: There you are. I let you sleep. I almost wish I hadn't woken up myself.",
            "Kotte: It smells funny. Is it the pot?",
            "Maj: The pot is cold. It isn't us, little one. Come. You had better see it for yourself.");
        yield return new Scene(SeeTheFires).For(FindTheLadle);
        yield return new GrowBall("Set off with {move} to roll up, and roll in the snow to grow", .6f).For(FindTheLadle);
        yield return new DigUp("Roll to the flag and hold {dig} to dig up the ladle", "Ladle", LadleSpot.x, LadleSpot.y, .9f).For(FindTheLadle);

        yield return new Talk(Cast.Maj, "Take the ladle to Maj",
            "Maj: My ladle! Forty winters, and not a scratch. You dig like your grandfather.",
            "Kotte: Maj? Is the firewood supposed to be burning?",
            "Maj: Is the fire... NO. A spark! It came over in the wind! Roll, Kotte! Snow puts out fire. Go right at it!")
            .For(SaveTheWood);
        var wood = NaturalGround(WoodSpot.x, WoodSpot.y);
        var piles = new[] {wood, wood + new Vector3(4.5f, 0f, 1.5f), wood + new Vector3(1.5f, 0f, -4.5f)}
            .Select(spot => NaturalGround(spot.x, spot.z)).ToArray();
        for (var i = 0; i < piles.Length; i++) Props.Add("Woodpile", piles[i], i * 65f, 1.2f);
        yield return new Douse("Roll a big ball into the burning firewood", piles).For(SaveTheWood);

        var pine = NaturalGround(LidSpot.x, LidSpot.y);
        Props.Solid(Props.Add("LidTree", pine), .4f, 9f);
        var hook = pine + new Vector3(0f, LidHeight, 2.1f);
        yield return new Talk(Cast.Maj, "Go back to Maj",
            "Kotte: Did you see that? It went PSSSH!",
            "Maj: I saw. That's how it's done, and it's just the same with a tree. Only bigger, and hotter, and more of them.",
            "Maj: One last thing. The ladle went down, but the lid went UP. It's hanging in the old dead pine by the shore.",
            "Kotte: I can't jump that high!",
            "Maj: Then make the ground higher. Hold {build}, and the snow in your ball piles up right under you.").For(FetchTheLid);
        yield return new Reach("Hold {build} to pile up snow under the lid, then jump with {jump}", "PotLid", hook).For(FetchTheLid);

        Pot.Instance.SetFire(true);
        yield return new Talk(Cast.Maj, "Take the lid to Maj",
            "Maj: There! Now it can boil. You see? Up or down, there is always a way.",
            "Maj: That's the thing about snow. It isn't only cold. It is whatever you build with it.",
            "Kotte: Now I'm ready. What goes in the stew?",
            "Maj: Beetles. Four fat ones. Our neighbours keep the finest there are. If they have anything left to keep.",
            "Maj: Start with Bo, the carpenter. He's closest. Roll towards the smoke in the north-west.",
            "Maj: The others will have to hold on a little longer. One island at a time, Kotte. And be kind. They've had a bad night.")
            .For(GoOutAndHelp);
        Learned("sent out");
        Cast.Maj.Chat("One island at a time.", "Bo and Saga are twins, you know. Bo is half an hour older.",
            "Lost? Look in your book. I taught you to read for a reason.", "I found soot on your scarf. Funny, that. It wasn't there yesterday.");
    }

    private IEnumerable<Step> StewChapter()
    {
        yield return When("sent out");
        yield return new FillPot("Bring beetles to the cauldron", BeetlesForStew);
        Learned("stew is full");
    }

    // ---- The night before -----------------------------------------------------------------------

    /// The player lights the firework. What it hit is a secret for later.
    private IEnumerator MidwinterNight()
    {
        Mood.Set(Mood.Kind.Midnight, 0f);
        var start = Props.Ground(RocketSpot.x, RocketSpot.y);
        var rocket = Props.Add("Rocket", start, 0f, 1.1f);
        var maj = Cast.Maj.Body.transform;
        TurnPlayer(start - PlayerPosition);
        FrameTalk(maj);
        yield return Pause(1f);
        yield return Say(
            "Maj: Midwinter night! The longest one of the year. Did you bring it?",
            "Kotte: I made it all by myself. Look, I painted a pine cone on it!",
            "Maj: So you did. Then here are the matches. One firework from every island, and one wish each. Mind your scarf.");

        var middle = (start + PlayerPosition) * .5f;
        Look(middle + new Vector3(-4.5f, 1.6f, -6.5f), middle + new Vector3(.4f, 2.4f, 0f), Vector3.zero, 1.2f);
        yield return Pause(.8f);
        Hud.Hint("Press {use} to light the fuse", 60f);
        while (!Ui.ConfirmPressed && !Dialogue.AutoAdvance) yield return null;
        Hud.HideHint();

        yield return Launch(rocket, start);
        var others = StartCoroutine(AnswerFrom(start));
        yield return Pause(4.5f);
        FrameTalk(Cast.Maj.Body.transform);
        yield return Pause(.6f);
        yield return Say("Kotte: Did you see it? Did you SEE it?",
            "Maj: I did, little one. I think that everybody did. What did you wish for?",
            "Kotte: That something exciting would happen.");
        yield return Fade(1f, 1.6f);
        StopCoroutine(others);
        EndLook();
        yield return Pause(1f);

        // The morning after.
        yield return Say("In the morning, there was smoke in the air.");
        Mood.Set(Mood.Kind.Smoke, 0f);
        yield return Fade(0f, 2f);
    }

    private IEnumerator Launch(GameObject rocket, Vector3 start)
    {
        SfxManager.Instance.PlaySfxWithPitch("collideWithTreeFire", .4f, 1.6f);
        Firework.Trail(rocket.transform);
        yield return Pause(.9f);
        SfxManager.Instance.audioSource.PlayOneShot(assets.fireworks, .6f);
        var high = start + new Vector3(2f, 24f, 14f);
        var eye = start + new Vector3(-5f, 1.4f, -10f);
        Look(eye, start + Vector3.up * 2f, Vector3.zero, .5f);
        for (var t = 0f; t < 1f && !Dialogue.AutoAdvance; t += Time.deltaTime / 1.9f)
        {
            rocket.transform.position = Vector3.Lerp(start, high, t * t);
            _view.LookAt(Vector3.Lerp(start + Vector3.up * 2f, high - Vector3.up * 3f, Mathf.SmoothStep(0f, 1f, t)));
            yield return null;
        }

        Destroy(rocket);
        Firework.Burst(high, 0, 2.1f);
        yield return Pause(.35f);
        Firework.Burst(high + new Vector3(1f, 2f, 0f), 1, 1.2f);
        yield return Pause(1.1f);
    }

    /// The others answer from their islands.
    private static IEnumerator AnswerFrom(Vector3 start)
    {
        for (var i = 1; i < 30; i++)
        {
            // Wherever the camera looks.
            var way = Quaternion.Euler(0f, Camera.main.transform.eulerAngles.y + i * 137f % 64f - 32f, 0f) * Vector3.forward;
            Firework.Burst(start + way * 44f + Vector3.up * (15f + i * 7 % 13), i, 1.7f);
            yield return Pause(i % 3 == 0 ? 1.1f : .5f);
        }
    }

    /// Goes on talking without having to walk up to them.
    private IEnumerator TalkOnTheSpot(Person who, params string[] lines)
    {
        who.Body.Face(PlayerPosition);
        FrameTalk(who.Body.transform);
        yield return Pause(.6f);
        yield return Say(lines);
        EndTalk();
    }

    // ---- What the fire did ----------------------------------------------------------------------

    private IEnumerator SeeTheFires()
    {
        Cue("danger");
        var home = PlayerPosition;
        Look(home + new Vector3(3f, 7f, -6f), home + new Vector3(-40f, 12f, 40f), new Vector3(-.2f, .5f, .2f), 1.6f);
        yield return Pause(2f);
        yield return Say("Maj: Look. Over there. And there.", "Kotte: Is that... smoke?",
            "Maj: Something fell in the night. And then it jumped, from island to island, until the morning.");

        yield return SeeIsland("Island_1", 24f, 11f);
        yield return Say("Maj: Carpenter's Island. Bo has all his wood there. Had.");
        yield return SeeIsland("Island_2", 24f, 12f);
        yield return Say("Maj: The Gallery. That's where Saga lives, Bo's twin sister. All her paintings are there.");
        yield return SeeIsland("Island_3", 28f, 12f);
        yield return Say("Maj: Tiny Hill. And Tuva all alone there. Even Mt. Winter is burning, right up to the top.",
            "Maj: Every island. Every one but ours.");
        EndCue();
        yield return CutBack();
        yield return TalkOnTheSpot(Cast.Maj,
            "Kotte: We have to help them! Right now!",
            "Maj: We will. But look at you, no bigger than a turnip. A fire that size would eat you.",
            "Maj: You need to roll yourself some snow. And you'll need stew afterwards, and I can't stir with a stick.",
            "Maj: My ladle blew away in the night. There's a flag where it went down. Roll up a ball, and dig it out.");
    }

    /// The burning trees of an island, seen from the side of Home.
    private IEnumerator SeeIsland(string name, float away, float above)
    {
        var trees = _islands[name].trees;
        var middle = trees.Aggregate(Vector3.zero, (sum, tree) => sum + tree.transform.position) / trees.Count;
        var way = Vector3.ProjectOnPlane(new Vector3(4f, 0f, -20f) - middle, Vector3.up).normalized;
        var across = Vector3.Cross(Vector3.up, way);
        yield return CutTo(middle + way * away + across * 6f + Vector3.up * above, middle + Vector3.up * 3f, across * -.8f);
        yield return Pause(1.2f);
    }

    /// The first look at an island when the player gets there.
    private IEnumerator Arrive(string name, float away, float above, params string[] lines)
    {
        yield return SeeIsland(name, away, above);
        yield return Say(lines);
        yield return CutBack();
    }

    /// Where the ball first sees what is going on. Outside the island, in the direction of Home.
    private Step GoToIsland(string title, string name, float radius)
    {
        var trees = _islands[name].trees;
        var middle = trees.Aggregate(Vector3.zero, (sum, tree) => sum + tree.transform.position) / trees.Count;
        return new GoTo(title, new Vector3(middle.x, 0f, middle.z), radius) {Flat = true};
    }
}
