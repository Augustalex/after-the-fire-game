using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// Saga paints with whatever there is, and there is snow. She believes that her twin left her to the fire.
public partial class Story
{
    private const string DrawASun = "Draw a sun in the snow";
    private const string MakeASnowman = "Make a snowman";

    private static readonly Vector2 SunSpot = new(-150f, 146f);
    private static readonly Vector2 SnowmanSpot = new(-66f, 140f);
    private static readonly Vector2 EaselSpot = new(-92f, 150f);
    private static readonly Vector2 SculptureSpot = new(-97f, 154f);

    private IEnumerable<Step> GalleryChapter()
    {
        var island = _islands["Island_2"];
        yield return When("bo is done").Note("One island at a time.");

        yield return GoToIsland("Follow the smoke north, to the Gallery", island.name, 48f).For(SaveTheTrees);
        yield return new Scene(() => Arrive(island.name, 19f, 10f,
            "Saga: Who's that? If you're another fire, I've got nothing left to burn!",
            "Kotte: I'm Kotte! How do I get up to you?",
            "Saga: There used to be a bridge. Now there's only the big snowdrift in the west. It goes all the way up!")).For(SaveTheTrees);

        yield return new PutOutFires(island, "Roll up the drift in the west, and put out the fires").For(SaveTheTrees);
        Cast.Saga.Chat("Grey. Everything is grey. Do you know how many greys there are? Eleven.", "Don't step in the... never mind.");
        yield return new Talk(Cast.Saga, "Talk to Saga",
            "Saga: Forty paintings. Forty! I had just got the light right in the last one.",
            "Kotte: I'm sorry. What was it of?",
            "Saga: The sun. I always paint the sun. Somebody has to, in winter.",
            "Saga: No canvas, no paint... Wait. Look down there. It's white. It's flat. It's ENORMOUS.",
            "Saga: Kotte, you leave a line wherever you roll. Go and draw me a sun!").For(DrawASun);

        yield return new Draw("Roll through the lights to draw a sun", Sun(SunSpot)).For(DrawASun);
        yield return new Scene(LookAtTheSun).For(DrawASun);

        yield return new Talk(Cast.Saga, "Ask Saga what she thinks",
            "Saga: It's crooked. It's wonderful. You can see it from the clouds!",
            "Saga: Paint burns. Snow melts. So you make the next one. That's all art is.",
            "Saga: Now something with a face. I miss having company. Bring me snow, a lot of it. Big one first!").For(MakeASnowman);

        var spot = NaturalGround(SnowmanSpot.x, SnowmanSpot.y);
        yield return new LeaveBall("Leave a big ball for the snowman's belly", spot, .8f).For(MakeASnowman);
        Props.Snowball(spot + Vector3.up * .8f, 2.3f);
        yield return new LeaveBall("Leave a medium ball for the chest", spot, .5f).For(MakeASnowman);
        Props.Snowball(spot + Vector3.up * 2.4f, 1.6f);
        yield return new LeaveBall("Leave a small ball for the head", spot, .25f).For(MakeASnowman);
        Props.Snowball(spot + Vector3.up * 3.5f, 1.05f);
        Props.Add("SnowmanFace", spot + Vector3.up * 3.5f, 100f, 1.05f);
        if (!Restoring) SfxManager.Instance.PlaySfx("success", .5f);
        Teach(Skill.BigBall);

        yield return new Talk(Cast.Saga, "Show Saga the snowman",
            "Saga: Ha! He looks like Bo. Same nose. Same terrible hat.",
            "Kotte: Bo says the mill turns again.",
            "Saga: Bo. Do you know what I found at the end of my cliff? Ropes. Cut ropes. With an axe.",
            "Saga: The fire was coming and my own twin cut the bridge. He left me here, Kotte.",
            "Saga: ...Plant something green for me, please. I can't look at all this grey.").For(PlantAForest);
        yield return new PlantTrees(island, "Plant pine cones at the Gallery").For(PlantAForest);
        Bloom(-95f, 138f, 30f, 52f, 45, 12);
        Props.Stand("Easel", EaselSpot.x, EaselSpot.y, 200f, 1.2f);
        Props.Stand("Sculpture", SculptureSpot.x, SculptureSpot.y, 120f, 1.1f);

        yield return new Talk(Cast.Saga, "Show Saga the green",
            "Saga: Green number one. Thank you. I'd forgotten it.",
            "Saga: Here's my fattest beetle for Maj. And here is a letter for Bo.",
            "Saga: He can read it himself. I am not going to shout across a gap.").For(PlantAForest);
        GiveBeetle(Cast.Saga);
        Learned("letter written");
        Cast.Saga.Chat("Did he read it? Did he say anything? I don't care. What did he say?", "I'm painting. I'm not sulking. It's a blue painting.");
    }

    /// A circle with rays, about 30 m wide.
    private static IEnumerable<Vector2> Sun(Vector2 center)
    {
        const float radius = 7f;
        Vector2 At(float angle, float distance) =>
            center + new Vector2(Mathf.Sin(angle * Mathf.Deg2Rad), Mathf.Cos(angle * Mathf.Deg2Rad)) * distance;

        var circle = Enumerable.Range(0, 19).Select(i => At(i * 20f, radius));
        var rays = Enumerable.Range(0, 6).SelectMany(i => new[] {At(i * 60f, 11f), At(i * 60f, 14f), At(i * 60f, 17f)});
        return circle.Take(18).Concat(rays);
    }

    private IEnumerator LookAtTheSun()
    {
        var center = NaturalGround(SunSpot.x, SunSpot.y);
        yield return CutTo(center + new Vector3(3f, 25f, -17f), center, Vector3.up);
        yield return Pause(4.5f);
        yield return CutBack();
    }
}
