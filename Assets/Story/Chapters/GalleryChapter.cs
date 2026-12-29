using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// Saga paints with whatever there is, and there is snow. She saw her twin cut down the bridge, and doesn't know why.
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
            "Saga: Hello? Is somebody there? Everything up here is burning!",
            "Kotte: It's me, Kotte! How do I get up to you?",
            "Saga: The bridge is gone! Go around to the west. There's a big snowdrift that goes all the way up!")).For(SaveTheTrees);

        yield return new PutOutFires(island, "Roll up the drift in the west, and put out the fires").For(SaveTheTrees);
        Cast.Saga.Chat("You don't have any paint on you, do you? No, of course not.", "Careful. The ground is still warm.");
        yield return new Talk(Cast.Saga, "Talk to Saga",
            "Saga: Thank you. I didn't think anybody would come.",
            "Kotte: What about your paintings?",
            "Saga: All forty burned, and the paint too. I was in the middle of one of the sun.",
            "Saga: You leave a line in the snow when you roll, don't you? Could you draw me a sun, down there? A really big one.").For(DrawASun);

        yield return new Draw("Roll through the lights to draw a sun", Sun(SunSpot)).For(DrawASun);
        yield return new Scene(LookAtTheSun).For(DrawASun);

        yield return new Talk(Cast.Saga, "Ask Saga what she thinks",
            "Saga: It's a bit crooked. I like it.",
            "Saga: And I can see all of it from up here.",
            "Saga: It's lonely here without the bridge. Could you make me a snowman, for company? Start with the biggest ball.").For(MakeASnowman);

        var spot = NaturalGround(SnowmanSpot.x, SnowmanSpot.y);
        yield return new LeaveBall("Leave a big ball for the snowman's belly", spot, .8f).For(MakeASnowman);
        RollIntoPlace(Props.Snowball(spot + Vector3.up * .8f, 2.3f));
        yield return new LeaveBall("Leave a medium ball for the chest", spot, .5f).For(MakeASnowman);
        RollIntoPlace(Props.Snowball(spot + Vector3.up * 2.4f, 1.6f));
        yield return new LeaveBall("Leave a small ball for the head", spot, .25f).For(MakeASnowman);
        RollIntoPlace(Props.Snowball(spot + Vector3.up * 3.5f, 1.05f));
        Show(() => LookAtTheSnowman(spot));
        if (Restoring) Props.Add("SnowmanFace", spot + Vector3.up * 3.5f, 100f, 1.05f);
        Teach(Skill.BigBall);

        yield return new Talk(Cast.Saga, "Show Saga the snowman",
            "Saga: He looks like my brother. It's the nose.",
            "Kotte: I've just been to see Bo. He says that the mill is turning again.",
            "Saga: Good. ...Did he tell you that he cut down our bridge?",
            "Kotte: Bo did? Why?",
            "Saga: I don't know. His island caught fire first, and I ran to help him. And there he was on the bridge, with his axe. Then it fell.",
            "Saga: I don't want to think about it. Could you plant some trees here? It's so grey.").For(PlantAForest);
        yield return new PlantTrees(island, "Plant pine cones at the Gallery").For(PlantAForest);
        Bloom(-95f, 138f, 30f, 52f, 45, 12);
        WatchTheGreen(island);
        Construct("Easel", EaselSpot, 200f, 1.2f, .4f, .8f);
        Construct("Sculpture", SculptureSpot, 120f, 1.1f, .5f, 1.6f);

        yield return new Talk(Cast.Saga, "Show Saga the green",
            "Saga: That's so much better. Thank you, Kotte.",
            "Saga: Here's a beetle for Maj's stew.",
            "Saga: And I've written a letter to Bo. I want to know why he cut down the bridge. Could you take it to him?").For(PlantAForest);
        GiveBeetle(Cast.Saga);
        Learned("letter written");
        Cast.Saga.Chat("Has Bo read the letter? What did he say?", "I've started on a new painting. It's mostly blue so far.");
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

    /// The ball that the player left turns into a part of the snowman.
    private void RollIntoPlace(GameObject part)
    {
        if (Restoring) return;
        var (place, size) = (part.transform.position, part.transform.localScale);
        part.transform.position = LeaveBall.Left.place;
        part.transform.localScale = Vector3.one * LeaveBall.Left.size;
        Props.Fly(part.transform, place, Random.rotation, .75f, .8f, () =>
        {
            Smoke.Dust(place - Vector3.up * size.y * .4f, size.x * .4f, 12);
            Sounds.Play("crash", .35f, 1.5f);
        }, size);
    }

    /// He gets his face last.
    private IEnumerator LookAtTheSnowman(Vector3 spot)
    {
        HoldPlayer(true);
        var head = spot + Vector3.up * 3.5f;
        var front = Quaternion.Euler(0f, 100f, 0f) * Vector3.forward;
        yield return TravelTo(spot + front * 7.5f + Vector3.up * 3f + Vector3.Cross(Vector3.up, front) * 1.5f, spot + Vector3.up * 2.2f,
            Vector3.up * .1f, 1f);
        yield return Pause(.5f);
        Props.Add("SnowmanFace", head, 100f, 1.05f);
        Firework.Sparkle(head, 0, 24, 1.5f);
        Sounds.Play("pop", .8f, .8f);
        SfxManager.Instance.PlaySfx("success", .5f);
        yield return Pause(2.2f);
    }

    private IEnumerator LookAtTheSun()
    {
        var center = NaturalGround(SunSpot.x, SunSpot.y);
        yield return CutTo(center + new Vector3(3f, 25f, -17f), center, Vector3.up);
        yield return Pause(4.5f);
        yield return CutBack();
    }
}
