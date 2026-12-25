using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// The last fire goes out, and the warmth goes with it. Kotte has to save what they have been fighting all along.
public partial class Story
{
    private const string FindTheStar = "Find the star";
    private const string KeepItWarm = "Keep it warm";
    private const string CarryItHome = "Carry it home";
    private const string SendItBack = "Send it back to the sky";

    private static readonly Vector2 HollowSpot = new(196f, -30f);

    /// Hearths on the way home, one for every friend.
    private static readonly Vector2[] Hearths =
    {
        new(118f, -62f), new(118f, 52f), new(-72f, 128f), new(-54f, 60f)
    };

    private static readonly Vector2 HomeHearth = new(-2f, -42f);
    private static readonly Vector2 LaunchSpot = new(20f, -46f);

    private IEnumerable<Step> FrostChapter()
    {
        yield return When("stew is full", "twins are friends", "knows the truth", "bo is done", "tuva is done", "ture is done");

        // The twist: every fire is out.
        yield return new Scene(TheColdComes);
        Mood.Set(Mood.Kind.Frost);
        Pot.Instance.SetFire(false);
        yield return new Talk(Cast.Maj, "Talk to Maj",
            "Maj: Kotte. The fire under the pot just died. No wind. It simply gave up.",
            "Maj: My grandmother spoke of this. The Long Frost. When the last spark leaves the world, spring never comes.",
            "Kotte: I put them out. All of them. And Maj... I started them too.",
            "Kotte: It was my firework. It hit a star, and the star fell, and it was only cold and scared, and I...",
            "Maj: I know, little one.",
            "Kotte: You KNEW?",
            "Maj: There was soot on your scarf. And I gave you the matches, didn't I? So that makes two of us.",
            "Maj: You've spent all this time putting things out. Now go and keep something burning.",
            "Maj: Find that star, Kotte. Slowly, mind. You are rather large and round.").For(FindTheStar);

        Cast.Maj.Chat("Slowly. As if you were carrying soup.");
        Cast.Tuva.Chat("The red light went EAST! I saw it! I'd come along, but my nose froze shut.");
        Cast.Bo.Chat("Nothing will burn. I've tried everything but the bridge.");
        Cast.Saga.Chat("Blue. Everything is blue. I used to like blue.");
        Cast.Ture.Chat("A faint glow to the east, below the mountain. My ink has frozen, so I'll have to remember it.");

        var hollow = NaturalGround(HollowSpot.x, HollowSpot.y);
        yield return new GoTo("Look for the star, far to the east", hollow, 32f).For(FindTheStar);
        yield return new Scene("There! It's so small. It's hardly glowing.", "It's scared of me. Of course it is. I'd better go slowly.").For(FindTheStar);
        yield return new ApproachSlowly("Go up to the star, slowly",
            HollowSpot, HollowSpot + new Vector2(22f, 16f), HollowSpot + new Vector2(-4f, 27f)).For(FindTheStar);

        Ember.Appear(hollow + Vector3.up * .9f);
        yield return new Scene(
            "Ember: Don't! Don't put me out!",
            "Kotte: I won't. I promise. I'm Kotte. I'm the one who hit you. I'm so, so sorry.",
            "Ember: That was YOU? It was the prettiest thing I ever saw. I wanted to see it closer.",
            "Ember: Then I fell. I hugged a tree to get warm, and it screamed. They all did. I didn't mean to.",
            "Kotte: I know. I didn't mean to either.",
            "Ember: The wind goes right through me. I think... I'm going out.",
            "Kotte: No you're not! It only blows from one side. I'll put something in its way.").For(KeepItWarm);

        yield return new Shelter("Stop the wind with snow, before it blows Ember out", hollow, 1.3f).For(KeepItWarm);
        yield return new Scene(
            "Ember: Oh! It's quiet in here. It's almost warm. But it's SNOW.",
            "Kotte: Snow is whatever you build with it.",
            "Kotte: Come home with me. I'll roll, and you hide in the ball. There's a hearth waiting on every island.",
            "Ember: I'll melt you.",
            "Kotte: Then I'll just have to keep rolling.").For(KeepItWarm);
        Learned("ember is safe");

        // The way home: every hearth is a place to rest, and brings a friend along.
        var from = hollow;
        var friends = new[] {Cast.Ture, Cast.Tuva, Cast.Saga, Cast.Bo};
        var greetings = new[]
        {
            new[] {"Ture: Is that... it is. The nose of the Little Hedgehog! I have looked at you every night of my life.",
                "Ember: You're the one with the big eye! You always waved.", "Ture: You saw that? ...I'll come along. I'll bring the good hat."},
            new[] {"Tuva: THE RED LIGHT! I KNEW IT! Hi! Hi! I'm Tuva! Do you want to be in my gang?",
                "Ember: What does a gang do?", "Tuva: It holds together. Come on, I know a short cut. It's longer, but there are jumps."},
            new[] {"Saga: Hold still. That colour. I've been trying to mix that colour for twenty years.",
                "Ember: I burned your paintings.", "Saga: They were practice, darling. YOU are the sun."},
            new[] {"Bo: So you're the one who burned my workshop.", "Ember: I'm sorry...",
                "Bo: Hmph. Was a draughty old thing anyway. Sit by the hearth. I made it a bit bigger than I needed to."}
        };
        var names = new[] {"below Mt. Winter", "at Tiny Hill", "at the Gallery", "at Carpenter's Island"};
        for (var i = 0; i < Hearths.Length; i++)
        {
            var hearth = NaturalGround(Hearths[i].x, Hearths[i].y);
            Props.Add("Hearth", hearth, i * 70f, 1.2f);
            yield return new CarryEmber(i == 0 ? "Carry Ember to the hearth. Keep rolling!" : $"Carry Ember to the hearth {names[i]}",
                from, hearth).For(CarryItHome);
            AddFlame(hearth + Vector3.up * 1.6f, 1.2f);
            Ember.Appear(hearth + Vector3.up * 3f);
            var seat = hearth + new Vector3(2.6f, 0f, .5f);
            if (Restoring) Place(friends[i], seat, hearth);
            Sounds.Play("ignite", .8f);
            Firework.Sparkle(hearth + Vector3.up * 2f, 0, 26, 1.6f);
            var (friend, greeting) = (friends[i], greetings[i]);
            yield return new Scene(() => MeetAtTheHearth(friend, hearth, seat, greeting)).For(CarryItHome);
            from = hearth;
        }

        var home = NaturalGround(HomeHearth.x, HomeHearth.y);
        Props.Add("Hearth", home, 20f, 1.5f);
        yield return new CarryEmber("Carry Ember home", from, home).For(CarryItHome);
        Ember.Appear(home + Vector3.up * 3f);
        AddFlame(home + Vector3.up * 2f, 1.7f);
        Pot.Instance.SetFire(true);
        Sounds.Play("ignite", .8f);
        yield return new Scene(SpringComes);
        if (Restoring) GatherAtHome();
        Mood.Set(Mood.Kind.Spring, 8f);
        Bloom(4f, -15f, 32f, 31f, 80, 15, false);
        DecorateHome();
        Learned("spring");

        yield return new Talk(Cast.Maj, "Join the party",
            "Maj: Look at them all. Bo is laughing. I didn't know he had the teeth for it.",
            "Kotte: I told them, Maj. About the firework. Every one of them.",
            "Maj: And?",
            "Kotte: Tuva said it was the best shot in history. Bo gave me a hammer. I start on Monday.",
            "Maj: Ha! Then there's only one thing left. That little star has a sky to get back to.",
            "Maj: And I happen to have one rocket left. But THIS time we do it properly.",
            "Maj: From high up, clear of the trees and everything else that burns. Build me a hill, Kotte. A tall one.").For(SendItBack);
        yield return new BuildHill("Build a hill of snow for the rocket, as high as the flag", LaunchSpot, 3.5f).For(SendItBack);

        yield return new Scene(TheLastFirework);
        Ember.Leave();
        Learned("the end");
        Cast.Maj.Chat("The pot is never empty. That's the secret. You just keep adding.", "Spring suits you. Your spines are shining.");
        Cast.Bo.Chat("Monday. Eight o'clock. Bring your own nails.", "We're building a chair. Guess how many legs.");
        Cast.Saga.Chat("I'm painting the sun again. It has a nose now.");
        Cast.Tuva.Chat("Ember is still in the gang. Gang rule two: distance doesn't count.", "Race you to Mt. Winter and back!");
        Cast.Ture.Chat("The Little Hedgehog has its nose back. I have it noted. In red.");
    }

    private IEnumerator TheColdComes()
    {
        yield return Say("That was the last beetle. The stew is ready. Every fire is out.", "So why is it getting so cold?");
        Mood.Set(Mood.Kind.Frost, 5f);
        yield return Pause(3f);
    }

    /// The flame catches, and somebody who has seen it comes rolling out of the dark.
    private IEnumerator MeetAtTheHearth(Person friend, Vector3 hearth, Vector3 seat, string[] lines)
    {
        LookFromTheSide(PlayerPosition, seat, 1.5f);
        yield return Pause(.9f);

        // Not through the fire, and not through Kotte.
        var (toHearth, toPlayer) = (Flat(hearth - seat), Flat(PlayerPosition - seat));
        var way = Enumerable.Range(0, 12).Select(i => Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward)
            .OrderBy(side => Mathf.Max(Vector3.Dot(side, toHearth), Vector3.Dot(side, toPlayer))).First();
        Arrive(friend, seat, hearth, Props.Ground(seat.x + way.x * 11f, seat.z + way.z * 11f));
        yield return Pause(2.3f);
        SfxManager.Instance.PlaySfx("success", .35f);
        yield return Say(lines);
        EndLook();
    }

    private static Vector3 Flat(Vector3 way) => Vector3.ProjectOnPlane(way, Vector3.up).normalized;

    private void GatherAtHome(bool rolling = false)
    {
        var pot = Pot.Instance.transform.position;
        var spots = new[] {new Vector3(-4f, 0f, 1.8f), new Vector3(-4.7f, 0f, .5f), new Vector3(-2.8f, 0f, -2.6f), new Vector3(-.6f, 0f, -2.4f)};
        var friends = new[] {Cast.Bo, Cast.Saga, Cast.Tuva, Cast.Ture};
        for (var i = 0; i < friends.Length; i++)
        {
            var seat = Props.Ground(pot.x + spots[i].x, pot.z + spots[i].z);
            var from = pot + spots[i].normalized * 11f;
            if (rolling) Arrive(friends[i], seat, pot, Props.Ground(from.x, from.z), 2.4f + i * .45f);
            else Place(friends[i], seat, pot);
        }
    }

    private static void DecorateHome()
    {
        Props.Stand("Garland", 2f, -17f, 20f);
        Props.Stand("Garland", 11f, -13f, 100f);
    }

    private IEnumerator SpringComes()
    {
        Cue("spring");
        yield return Say("Ember: Is this it? Is this home?", "Kotte: This is it.", "Ember: It smells of beetles. I love it.");
        yield return Fade(1f, .5f);
        var home = new Vector3(4f, 3f, -18f);
        Look(home + new Vector3(-17f, 10f, -23f), home, .3f);
        Mood.Haze = .4f;
        GatherAtHome(true);
        yield return Fade(0f, .6f);
        Mood.Set(Mood.Kind.Spring, 7f);
        Cheer(.5f);
        yield return Pause(5f);
        yield return Say("Five hearths, all burning. And then, far away, something started to drip.", "Spring had been waiting for us to come home.");
        Mood.Haze = 1f;
        yield return CutBack();
        EndCue(50f);
    }

    private IEnumerator TheLastFirework()
    {
        // From the top of whatever the player has built.
        var pad = BuildHill.Top(NaturalGround(LaunchSpot.x, LaunchSpot.y));
        Cue("finale");
        yield return Fade(1f, .5f);
        StepAside(pad.x + 6.6f, pad.z - 2.3f);
        var rocket = Props.Add("Rocket", pad + Vector3.up * .5f, 0f, 1.5f);
        Ember.Appear(pad + Vector3.up * 4f);
        Look(pad + new Vector3(-9f, 2.5f, -11f), pad + Vector3.up * 3f, .05f);
        yield return Fade(0f, .7f);
        Mood.Set(Mood.Kind.Night, 4f);
        yield return Say(
            "Ember: Will it hurt?",
            "Kotte: Not this time. This time you're not in the way. You're riding it.",
            "Ember: Can I come back? When it's winter? I want to see the snow again. From close up.",
            "Kotte: We'll leave a hearth burning. On every island.",
            "Ember: Kotte? It was still the prettiest thing I ever saw.",
            "Everyone: Three! Two! One!");

        var high = pad + new Vector3(4f, 34f, 12f);
        Firework.Trail(rocket.transform);
        Look(pad + new Vector3(-10f, 4f, -22f), pad + new Vector3(3f, 19f, 6f), new Vector3(0f, .15f, 0f), 1.5f);
        SfxManager.Instance.audioSource.PlayOneShot(assets.fireworks, .8f);
        for (var t = 0f; t < 1f; t += Time.deltaTime / 3.2f)
        {
            var position = Vector3.Lerp(pad + Vector3.up * .5f, high, t * t);
            rocket.transform.position = position;
            Ember.Appear(position + Vector3.up * 3.2f);
            Ember.transform.position = position + Vector3.up * 3.2f;
            yield return null;
        }

        Destroy(rocket);
        Pot.Instance.LaunchFireworks();
        SfxManager.Instance.audioSource.PlayOneShot(assets.fireworks, 1f);
        Cheer(.7f);
        StartCoroutine(FillTheSky(high));
        Ember.RunTo(high + new Vector3(20f, 60f, 60f));
        yield return Pause(3f);
        if (!Dialogue.AutoAdvance)
        {
            Sounds.Play("harp", .7f);
            yield return Logo.Show().Shine(6.5f);
        }

        Hud.Celebrate("Made by\nArt: Johan\nCode and design: August\nMusic, sound and effects: Jonas", 6f, true);
        yield return Pause(6.5f);
        Hud.Celebrate("More music and sounds by\nPeriTune, Kevin MacLeod, HorrorPen, Otto Halm\u00e9n,\nSoundKit, InspectorJ and Angel Perez Grandi", 6f, true);
        yield return Pause(6.5f);
        Hud.Celebrate("Thank you for playing!", 4f, true);
        yield return Pause(4f);
        yield return CutBack();
        EndCue(12f);
        Mood.Set(Mood.Kind.Spring, 6f);
    }

    private static IEnumerator FillTheSky(Vector3 middle)
    {
        Firework.Burst(middle, 0, 1.6f);
        for (var i = 1; i < 26; i++)
        {
            yield return Pause(Random.Range(.35f, .9f));
            Firework.Burst(middle + new Vector3(Random.Range(-22f, 22f), Random.Range(-10f, 6f), Random.Range(0f, 14f)), i,
                Random.Range(.7f, 1.3f));
        }
    }
}
