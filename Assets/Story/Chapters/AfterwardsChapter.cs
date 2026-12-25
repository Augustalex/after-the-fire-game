using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AfterTheFire;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

/// Spring. Everybody goes home, and everybody wants something odd that they won't explain: light wood, a violet cone, a
/// race, a map of the winds. Together it is a present for the one who carried them all through the winter.
public partial class Story
{
    private const string FollowTheTrail = "Follow the flags into the desert";
    private const string FellThePine = "Fell the giant pine";
    private const string BringTheWood = "Bring the wood home";
    private const string HearTheSong = "Find what sings";
    private const string PlantTheCone = "Plant the violet cone";
    private const string WinTheBigRace = "Beat all four";
    private const string FetchThePrize = "Fetch the prize";
    private const string CatchFiveStars = "Catch five shooting stars";
    private const string FindTheFallenStar = "Find the one that fell";
    private const string LearnToFly = "Learn to fly";
    private const string FlyHome = "Fly home from Mt. Winter";

    private static readonly Vector2 PineSpot = new(-58f, -262f);
    private static readonly Vector2 DesertMiddle = new(-62f, -246f);
    private const float DesertSize = 82f;

    private static readonly Vector2[] Trail =
    {
        new(-62f, -94f), new(-86f, -114f), new(-84f, -144f), new(-56f, -162f), new(-62f, -190f), new(-79f, -214f), new(-66f, -240f)
    };

    private static readonly Vector2 SongSpot = new(-191f, 23f);
    private static readonly Vector2 SongArea = new(-174f, 4f);
    private static readonly Vector2 VioletSpot = new(-99.5f, 133.5f);
    private static readonly Vector2 StarSpot = new(42f, -188f);
    private static readonly Vector2 FrameSpot = new(-84f, 47f);
    private static readonly Vector2 TrophySpot = new(110f, 97f);

    private static IEnumerable<(Vector2 place, float radius)> PlacesForLater =>
        new[] {(DesertMiddle, 88f), (SongArea, 40f), (StarSpot, 20f)}
            .Concat(Trail.Select(flag => (flag, 14f))).Concat(BigRace.Reserved.Select(corner => (corner, 15f)));

    // ---- Homes ----------------------------------------------------------------------------------

    private readonly Dictionary<Person, (Vector3 place, Quaternion turn)> _homes = new();

    private void RememberHomes()
    {
        foreach (var friend in Cast.Friends) _homes[friend] = (friend.Body.transform.position, friend.Body.transform.rotation);
    }

    private void GoHome(Person who)
    {
        var (place, turn) = _homes[who];
        Place(who, place, place + turn * Vector3.forward);
    }

    private IEnumerable<Quest> LaterQuests()
    {
        yield return new Quest("afterwards", "Afterwards", AfterwardsChapter()) {Goal = "Say goodbye", IsLate = true};
        yield return new Quest("pine", "The Snow Desert", PineChapter())
        {
            Goal = "Find the giant pine", Friend = Cast.Bo, IsLate = true,
            Why = "Bo needs wood that is as light as a feather. What for? He started to whistle instead of answering.",
            Plan = new[] {FollowTheTrail, FellThePine, BringTheWood}
        };
        yield return new Quest("violet", "The Violet Cone", VioletChapter())
        {
            Goal = "Find a colour that sings", Friend = Cast.Saga, IsLate = true,
            Why = "Saga has every colour but one, and says that it can only be found by ear.",
            Plan = new[] {HearTheSong, PlantTheCone}
        };
        yield return new Quest("race", "The Great Race", RaceChapter())
        {
            Goal = "Win the race around Home", Friend = Cast.Tuva, IsLate = true,
            Why = "Three laps around Home, against everybody. Tuva wrote the rules. The first rule is that Tuva wins.",
            Plan = new[] {WinTheBigRace, FetchThePrize}
        };
        yield return new Quest("stars", "Falling Stars", StarsChapter())
        {
            Goal = "Count shooting stars", Friend = Cast.Ture, IsLate = true,
            Why = "Ture has counted the stars that fall for thirty years. This spring somebody up there seems to be throwing them.",
            Plan = new[] {CatchFiveStars, FindTheFallenStar}
        };
        yield return new Quest("kite", "The Present", KiteChapter())
        {
            Goal = "Find out what they were up to", Friend = Cast.Bo, IsLate = true,
            Why = "Light wood, violet cloth, a very long string and a map of the winds. I think I know. I don't dare to think it.",
            Plan = new[] {LearnToFly, FlyHome}
        };

        // Can be raced as often as one likes. It is only a quest while the race is on.
        yield return new Quest("again", "The Great Race", RaceAgain()) {Goal = "Win again", IsLate = true};
    }

    private static IEnumerable<Step> RaceAgain()
    {
        while (true) yield return new BigRace("Three laps around Home!", true);
    }

    private IEnumerable<Step> AfterwardsChapter()
    {
        yield return When("the end");
        yield return new Scene(EverybodyGoesHome);
        foreach (var friend in Cast.Friends) GoHome(friend);
        Learned("everybody is home");
        Cast.Maj.Chat("Quiet, isn't it? You can hear the snow melt. Go and see them. They miss you already.",
            "The pot is never empty. That's the secret. You just keep adding.");
    }

    /// One after the other they roll off, each to their own island.
    private IEnumerator EverybodyGoesHome()
    {
        var pot = Pot.Instance.transform.position;
        Cue("ember");
        yield return CutTo(pot + new Vector3(-3.5f, 3.2f, -9.5f), pot + new Vector3(-2f, .7f, 0f), new Vector3(-.05f, .03f, -.03f));
        yield return Say(
            "Maj: Well, that was the winter, that was. And now there's no stew left. Off with you all!",
            "Bo: There's a door at my place that has waited since autumn. It's not a door until it's hung.");
        yield return RollOff(Cast.Bo, new Vector2(-14f, 8f));
        yield return Say("Saga: And I have forty paintings to paint again. Better ones. Wait for me, you plank!");
        yield return RollOff(Cast.Saga, new Vector2(-14f, 11f));
        yield return Say("Tuva: LAST ONE HOME IS A ROTTEN CONE!");
        yield return RollOff(Cast.Tuva, new Vector2(13f, 12f), 1.5f);
        yield return Say("Ture: That would be me, then. I have farthest to go. I have it noted.");
        yield return RollOff(Cast.Ture, new Vector2(14f, -8f), 2.6f);
        yield return Pause(2.8f);
        yield return Say("Kotte: It got so quiet.",
            "Maj: That's not quiet. That's four chimneys, smoking. Go and visit, when you feel like it. I hear they need help with things.");
        EndCue(14f);
        yield return CutBack();
    }

    private IEnumerator RollOff(Person who, Vector2 way, float seconds = 2f)
    {
        if (Dialogue.AutoAdvance) yield break;
        var from = who.Body.transform.position;
        var to = Props.Ground(from.x + way.x * 2f, from.z + way.y * 2f);
        StartCoroutine(Leave());
        yield return Pause(seconds * .9f);

        IEnumerator Leave()
        {
            yield return who.Body.RollTo(from, to, to + (to - from), seconds * 2f);
            who.Body.gameObject.SetActive(false);
        }
    }

    // ---- The snow desert ------------------------------------------------------------------------

    private IEnumerable<Step> PineChapter()
    {
        yield return When("everybody is home");
        Cast.Bo.Chat("Fourteen nails in one board. That's not a board any more. That's a hedgehog.");
        yield return new Talk(Cast.Bo, "Visit Bo at the workshop",
            "Bo: Kotte. Good. I need wood.",
            "Kotte: You have a whole forest now!",
            "Bo: Too heavy. I need the LIGHT kind. There's one giant pine, deep in the snow desert. South, where nobody lives.",
            "Bo: The wood weighs nothing. You could put it on a cloud. My father put up flags, so that he'd find it again.",
            "Kotte: What are you building?",
            "Bo: ...Hm? What? Look at the time. Bring five logs. And a BIG ball. It doesn't fall for a small one.").For(FollowTheTrail);
        Cast.Bo.Chat("South of Home, and then along the flags. If you see no flag, you've gone wrong. That's how flags work.");

        yield return new FollowFlags("Follow the flags into the snow desert", Trail).For(FollowTheTrail);
        var foot = NaturalGround(PineSpot.x, PineSpot.y);
        var tree = Props.Solid(Props.Add("GiantPine", foot, 40f, 1f, false), FellGiant.Trunk, 17f);
        yield return new Scene(() => LookAtTheGiant(foot)).For(FellThePine);
        yield return new FellGiant("Roll a really big ball into the giant pine, at full speed", tree).For(FellThePine);
        if (Restoring)
        {
            DestroyImmediate(tree);
            FellGiant.LeaveStump(foot);
        }

        yield return new Collect("Pick up the light logs", "LightLog", FellGiant.LogsAlong(foot), FellGiant.LogYaw).For(BringTheWood);
        var seedling = NaturalGround(PineSpot.x + 5f, PineSpot.y + 4f);
        yield return new Scene("They weigh nothing! I could carry a hundred.",
            "I pushed one of its cones into the snow. Somebody will need a giant again, in three hundred years.").For(BringTheWood);
        Props.Add("GiantPine", seedling, 0f, .045f);

        yield return new Talk(Cast.Bo, "Bring the light wood to Bo",
            "Bo: There. Hold it. Feels like holding nothing, doesn't it?",
            "Kotte: It's lovely. What is it going to be?",
            "Bo: Crooked, if you keep talking. Off you go. And don't tell Saga I asked for cloth. ...I mean, I didn't. Ask.").For(BringTheWood);
        Construct("KiteFrame", FrameSpot, 200f, 1.1f, .3f, 1.6f);
        Cast.Bo.Chat("That? That's a... coat hanger. For a very wide coat.", "Don't touch it. It's drying.");
        Learned("kite frame");
    }

    private IEnumerator LookAtTheGiant(Vector3 foot)
    {
        var way = Flat(PlayerPosition - foot);
        var side = Vector3.Cross(Vector3.up, way);
        Mood.Haze = .5f;
        Cue("truth");
        yield return TravelTo(foot + way * 21f + side * 9f + Vector3.up * 2.5f, foot + Vector3.up * 13f, Vector3.up * .5f, 1.6f);
        yield return Pause(1.6f);
        yield return Say("Whoa.", "It's as high as a mountain. And it's been standing here, all alone, the whole time.");
        Mood.Haze = 1f;
        EndLook();
        EndCue(3f);
    }

    /// The wind never rests out there, and the light is another one.
    private void FeelTheWeather()
    {
        if (InScene || Mood.Current is not (Mood.Kind.Spring or Mood.Kind.Desert)) return;
        var player = PlayerPosition;
        var distance = (new Vector2(player.x, player.z) - DesertMiddle).magnitude;
        if (Mood.Current == Mood.Kind.Spring && distance < DesertSize) Mood.Set(Mood.Kind.Desert, 5f);
        else if (Mood.Current == Mood.Kind.Desert && distance > DesertSize + 12f) Mood.Set(Mood.Kind.Spring, 5f);
    }

    // ---- The violet cone ------------------------------------------------------------------------

    private IEnumerable<Step> VioletChapter()
    {
        yield return When("everybody is home");
        Cast.Saga.Chat("I'm painting the sun again. It has a nose now.");
        yield return new Talk(Cast.Saga, "Visit Saga at the Gallery",
            "Saga: Darling! Shut your eyes. What colour is missing?",
            "Kotte: I can't see anything. My eyes are shut.",
            "Saga: VIOLET! There was one violet tree in the whole world. The last cone from it blew away to the west, years ago.",
            "Saga: But it sings. All violet things do, very softly. Go west and listen. The closer you get, the faster it sings.",
            "Kotte: And then I plant it here?",
            "Saga: And then I'll have violet. For a... for no reason. Is that the time? Shoo!").For(HearTheSong);
        Cast.Saga.Chat("Don't look for it. LISTEN. Looking is for paintings.");

        yield return new Listen("Listen for the singing cone, far to the west", SongSpot, SongArea).For(HearTheSong);
        yield return new DigUp("Dig up what sings", "VioletCone", SongSpot.x, SongSpot.y, 1.2f).For(HearTheSong);
        var spot = Props.Ground(VioletSpot.x, VioletSpot.y);
        yield return new GoTo("Bring the violet cone to the Gallery", spot, 4.5f)
            {Ask = "Press {use} to plant the violet cone"}.For(PlantTheCone);
        yield return new Scene(() => TheVioletTree(spot)).For(PlantTheCone);
        if (Restoring) GrowViolets(spot);

        yield return new Talk(Cast.Saga, "Talk to Saga",
            "Saga: Look at it. LOOK at it! I've waited all my life for that colour, and it was just lying there, singing.",
            "Kotte: Are you crying?",
            "Saga: It's turpentine. Now leave me. I have a very large piece of cloth to dye. For no reason whatsoever.").For(PlantTheCone);
        Cast.Saga.Chat("The cloth is wet. No, you can't see it. No, it's nothing. Yes, it's violet.",
            "If you stand below it when the wind blows, you'll be violet too.");
        Learned("kite cloth");
    }

    private void GrowViolets(Vector3 spot)
    {
        Props.Solid(Props.Add("VioletTree", spot, 25f, 1f, false), .45f, 4f);
        var random = new Unity.Mathematics.Random(77);
        for (var i = 0; i < 34; i++)
        {
            var place = (Vector2) (new float2(spot.x, spot.z) + random.NextFloat2Direction() * random.NextFloat(1.6f, 9f));
            if (!Props.IslandBelow(place.x, place.y, out var height)) continue;
            var flower = Props.Add("VioletBlossom", new Vector3(place.x, height, place.y), random.NextFloat(360f), random.NextFloat(.9f, 1.6f), false);
            if (!Restoring) Props.Pop(flower, random.NextFloat(.4f, 2.4f));
        }

        PetalsBelow(spot);
    }

    /// The tree lets go of a petal now and then, forever.
    private void PetalsBelow(Vector3 spot)
    {
        var petals = new GameObject("Petals").AddComponent<ParticleSystem>();
        petals.transform.SetParent(transform);
        petals.transform.SetPositionAndRotation(spot + Vector3.up * 7.5f, Quaternion.Euler(90f, 0f, 0f));
        var main = petals.main;
        main.startLifetime = 6f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(.7f, 1.3f);
        main.startSize = new ParticleSystem.MinMaxCurve(.09f, .18f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(.62f, .36f, .86f), new Color(.84f, .66f, .98f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var shape = petals.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 3.6f;
        var sway = petals.noise;
        sway.enabled = true;
        sway.strength = .7f;
        sway.frequency = .35f;
        var emission = petals.emission;
        emission.rateOverTime = 5f;
        petals.GetComponent<ParticleSystemRenderer>().sharedMaterial = assets.smoke;
    }

    private IEnumerator TheVioletTree(Vector3 spot)
    {
        Cue("spring");
        yield return StandUp();
        var way = Flat(PlayerPosition - spot);
        var cone = Props.Add("VioletCone", PlayerPosition + Vector3.up * .8f, 0f, 1f, false);
        var landed = false;
        Sounds.Vary("whoosh", .35f, 1.2f);
        Props.Fly(cone.transform, spot, Quaternion.identity, .6f, 1.6f, () => landed = true);
        while (!landed) yield return null;
        Smoke.Dirt(spot);
        Sounds.Play("harp", .6f, .8f);
        StepAside(spot.x + way.x * 4.5f, spot.z + way.z * 4.5f);
        var middle = spot + Vector3.up * 4.8f;
        var view = BestView(middle, 15f, .12f, way, 5f);
        yield return TravelTo(view, middle, Vector3.Cross(Vector3.up, Flat(view - middle)) * .5f, 1.4f);
        yield return Pause(.6f);
        Destroy(cone);
        GrowViolets(spot);
        var tree = transform.Cast<Transform>().Last(thing => thing.name == "VioletTree");
        Sounds.Play("grow", .8f, .8f);
        Sounds.Play("shimmer", .4f);

        // Slowly, with a little wobble at every stage, like something that is stretching after a long sleep.
        for (var t = 0f; t < 1f && !Dialogue.AutoAdvance; t += Time.deltaTime / 5f)
        {
            var up = Mathf.SmoothStep(0f, 1f, t) + Mathf.Sin(t * Mathf.PI * 6f) * .035f * (1f - t);
            var wide = Mathf.Pow(Mathf.Clamp01(up), 1.35f);
            tree.localScale = new Vector3(wide, up, wide);
            yield return null;
        }

        tree.localScale = Vector3.one;
        for (var i = 0; i < 5; i++) Firework.Sparkle(middle + UnityEngine.Random.insideUnitSphere * 3f, 4, 18, 1.6f);
        SfxManager.Instance.PlaySfx("success", .4f);
        yield return Pause(3f);
        yield return CutBack();
        EndCue(20f);
    }

    // ---- The great race -------------------------------------------------------------------------

    private IEnumerable<Step> RaceChapter()
    {
        yield return When("everybody is home");
        Cast.Tuva.Chat("Ember is still in the gang. Gang rule two: distance doesn't count.");
        yield return new Talk(Cast.Tuva, "Visit Tuva on Tiny Hill",
            "Tuva: KOTTE! Finally! I've arranged THE GREAT RACE. Three laps around Home. Everybody's in!",
            "Kotte: Everybody? Ture too?",
            "Tuva: He says that he has calculated the perfect line. Bo says he'll just go straight. Saga wants it to be BEAUTIFUL.",
            "Tuva: There are jumps! And checkers! And the prize is... secret. Bo and Saga picked it, so it's probably boring.").For(WinTheBigRace);
        Cast.Tuva.Chat("Roll in the tracks. Packed snow is FAST. I shouldn't have told you that.");
        yield return new BigRace("Win the great race around Home").For(WinTheBigRace);
        Learned("won the race");
        Cast.Tuva.Chat("REMATCH! At the start, whenever you want. Bring a bigger ball.");

        yield return new Talk(Cast.Tuva, "Get the prize from Tuva",
            "Tuva: FIRST?! You beat ME? On MY track? ...That was the best race EVER.",
            "Tuva: Here's the cup. And the secret prize. It's a string. A really, really long string.",
            "Kotte: A string? What for?",
            "Tuva: I'm not allowed to say! I'm going to burst! Go away before I say it's a k-- GO AWAY!").For(FetchThePrize);
        Construct("Trophy", TrophySpot, 180f, 1.4f, .3f, 1f);
        Learned("kite string");
    }

    // ---- Falling stars --------------------------------------------------------------------------

    private IEnumerable<Step> StarsChapter()
    {
        yield return When("everybody is home");
        Cast.Ture.Chat("The Little Hedgehog has its nose back. I have it noted. In red.");
        yield return new Talk(Cast.Ture, "Visit Ture on Mt. Winter",
            "Ture: Ah, Kotte. Most irregular. Eleven shooting stars last night, and all of them from the same spot.",
            "Kotte: Which spot?",
            "Ture: The nose of the Little Hedgehog. I believe that somebody is... throwing them. In our direction.",
            "Ture: My paw shakes too much to catch them in the ring. Yours doesn't. Would you mind?").For(CatchFiveStars);
        yield return new GoTo("Look through the telescope", Telescope, 3.5f)
            {Ask = "Press {use} to look for shooting stars"}.For(CatchFiveStars);
        yield return new Scene(() => WatchTheSky(5, float.PositiveInfinity, null)).For(CatchFiveStars);
        Learned("counts stars");
        yield return new Scene("Ture: One of them landed! South-west of here. It did not burn out. They ALWAYS burn out.").For(FindTheFallenStar);
        Cast.Ture.Chat("South-west, below the mountain. It is probably still warm. Do blow on it.");
        yield return new DigUp("Dig up the star that fell", "StarPiece", StarSpot.x, StarSpot.y, 1f).For(FindTheFallenStar);
        yield return new Scene("There is something scratched into it. It's a drawing. A hedgehog, on top of a snowball.",
            "It's from Ember.").For(FindTheFallenStar);

        yield return new Talk(Cast.Ture, "Show the star to Ture",
            "Ture: A letter! By shooting star! The postage must be enormous.",
            "Kotte: What are the lines around the hedgehog?",
            "Ture: Winds. It has drawn the winds, as seen from above. Look, the air rises over every hearth we lit together.",
            "Ture: That is exactly what we were miss... what NOBODY was missing. I shall copy this. Hang the star up at Home!").For(FindTheFallenStar);
        HangTheStar();
        Cast.Ture.Chat("Come up on a clear night, and count with me. I keep a list of records. It has one name on it.");
        Learned("warm air");
    }

    /// A lamp over the pot, for as long as the game lasts.
    private void HangTheStar()
    {
        var place = Pot.Instance.transform.position + new Vector3(1.5f, 4.2f, 1f);
        var star = Props.Add("StarPiece", place, 0f, 1.6f);
        star.AddComponent<Floating>();
        var light = new GameObject("Glow").AddComponent<Light>();
        light.transform.SetParent(star.transform, false);
        (light.color, light.range, light.intensity) = (new Color(1f, .86f, .5f), 14f, 7f);
    }

    public void LookForStars() => StartCoroutine(CountTheStars());

    // ---- The present ----------------------------------------------------------------------------

    private IEnumerable<Step> KiteChapter()
    {
        yield return When("kite frame", "kite cloth", "kite string", "warm air");
        yield return new Talk(Cast.Bo, "Bo wants to show you something",
            "Bo: There you are. Stand there. Eyes shut.", "Bo: Not like that. SHUT.", "Bo: ...SAGA! They're here!").For(LearnToFly);
        yield return new Scene(ThePresent).For(LearnToFly);
        if (Restoring) TakeDownTheFrame();
        Teach(Skill.Kite);
        Cast.Bo.Chat("Fourteen knots. It'll hold. I tested it with an anvil.");
        Cast.Saga.Chat("Violet against the blue. I KNEW it. I'm going to need a bigger canvas.");
        Cast.Tuva.Chat("I DIDN'T TELL! I almost told! It was the hardest thing I've EVER done!");
        yield return new StayUp("Jump off something high, and hold {jump}", 2.5f).For(LearnToFly);

        var hearth = NaturalGround(Hearths[3].x, Hearths[3].y);
        yield return new RideWarmAir("Fly over the hearth, and let the warm air lift you", hearth, 20f).For(LearnToFly);
        GoHome(Cast.Saga);
        yield return new GoTo("Go to the top of Mt. Winter", Telescope, 9f).For(FlyHome);
        yield return new Scene("Kotte: There's Home. I can see the smoke from the pot.",
            "Ture: Hoops! I have hung them along the best wind. Off you go. Do NOT look down. Actually, do. It's lovely.").For(FlyHome);
        yield return new FlyThrough("Fly home through the hoops. Hold {dig} to sink",
            new(133f, 70f, -116f), new(107f, 64f, -103f), new(85f, 58f, -82f), new(70f, 51.5f, -54f), new(46f, 45f, -36f),
            new(18f, 38.5f, -34f)).For(FlyHome);

        yield return new Talk(Cast.Maj, "Land at Home, and talk to Maj",
            "Maj: I saw you. Such a tiny dot. And I thought: there goes the one who once burned my curtains.",
            "Kotte: Maj, I saw all of it! The violet tree, and the mill, and Tuva waving. It's so green. It's all so GREEN.",
            "Maj: Yes. And under every bit of it there's a hedgehog who planted it.",
            "Kotte: ...Can I go again?",
            "Maj: The wind isn't going anywhere, little one. But supper is at six.").For(FlyHome);
        Cast.Maj.Chat("Supper is at six. The wind can wait. The stew can't.", "Up there you look exactly like a beetle. A happy one.");
    }

    /// Returns where it stood.
    private Vector3 TakeDownTheFrame()
    {
        var frame = transform.Cast<Transform>().LastOrDefault(thing => thing.name == "KiteFrame");
        if (!frame) return Props.Ground(FrameSpot.x, FrameSpot.y);
        var place = frame.position;
        Destroy(frame.gameObject);
        return place;
    }

    private IEnumerator ThePresent()
    {
        Cue("kite");
        var bo = Cast.Bo.Body.transform.position;
        StepAside(bo.x + 2.3f, bo.z - .3f);
        var player = Props.Ground(bo.x + 2.3f, bo.z - .3f);

        // From the south there's room for all three of them, and for something in the sky.
        var middle = bo + new Vector3(1.6f, 1.9f, .8f);
        yield return CutTo(middle + new Vector3(.4f, .7f, -7.8f), middle, new Vector3(-.06f, .02f, .05f));

        // Saga comes from the bridge.
        var from = Props.Ground(bo.x + 2f, bo.z + 13f);
        Arrive(Cast.Saga, Props.Ground(bo.x + 1.1f, bo.z + 2.3f), player, from, 2f);
        yield return Pause(2.3f);
        yield return Say("Saga: Is it time? Tell me it's time. I haven't slept.",
            "Kotte: Light wood. Violet cloth. A very long string. And the winds... Is it...");

        // The side with the sun on it faces the camera.
        var frame = TakeDownTheFrame();
        var kite = Props.Add("Kite", frame + Vector3.up * 1.7f, 180f, .3f);
        var above = bo + new Vector3(4.2f, 4.1f, 2.6f);
        var isThere = false;
        Sounds.Play("cloth", .9f);
        Sounds.Vary("whoosh", .4f, .8f);
        Props.Fly(kite.transform, above, Quaternion.Euler(-12f, 172f, 14f), 1.5f, 3f, () => isThere = true, Vector3.one * 1.2f);
        while (!isThere) yield return null;
        Sounds.Play("harp", .6f);
        Cheer(.3f);
        for (var i = 0; i < 4; i++) Firework.Sparkle(above + UnityEngine.Random.insideUnitSphere, i, 18, 1.5f);
        var hovering = StartCoroutine(Hover());
        yield return Pause(1.4f);
        yield return Say("Kotte: It's a kite.", "Saga: It's a KITE! It's violet! I painted it nine times!",
            "Bo: You gave us our islands back, Kotte. One tree at a time. All of us thought that you should get to see them.",
            "Bo: All at once. From above.");
        StopCoroutine(hovering);
        Sounds.Vary("whoosh", .4f);
        var landed = false;
        Props.Fly(kite.transform, PlayerPosition + Vector3.up, kite.transform.rotation, .8f, 1f, () => landed = true, Vector3.one * .3f);
        while (!landed) yield return null;
        Destroy(kite);
        yield return Say("Bo: Hold on tight. And drop your snow if you sink. Snow is heavy.");

        // Past the windmill, not into its wall.
        FindFirstObjectByType<SnowCamera>().Face(40f);
        EndLook();
        EndCue(12f);

        // It can't wait to get going.
        IEnumerator Hover()
        {
            var turned = kite.transform.rotation;
            for (var t = 0f;; t += Time.deltaTime)
            {
                kite.transform.SetPositionAndRotation(above + new Vector3(Mathf.Sin(t * 1.1f) * .25f, Mathf.Sin(t * 1.9f) * .2f, 0f),
                    turned * Quaternion.Euler(Mathf.Sin(t * 1.7f) * 4f, 0f, Mathf.Sin(t * 1.3f) * 7f));
                yield return null;
            }
        }
    }

    private void GetTheKite(ref BallSettings settings)
    {
        var hearths = Hearths.Append(HomeHearth).Select(spot => NaturalGround(spot.x, spot.y)).ToArray();
        settings.CanGlide = true;
        settings.WarmAir = new FixedList128Bytes<float3>();
        foreach (var hearth in hearths) settings.WarmAir.Add(hearth);
        Kite.Create(hearths);
    }
}
