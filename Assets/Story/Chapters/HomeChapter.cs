using System.Collections.Generic;
using UnityEngine;

/// Learning to roll, dig and build, and a stew that needs four beetles.
public partial class Story
{
    private const int BeetlesForStew = 4;
    private static readonly Vector2 LadleSpot = new(22f, -52f);
    private static readonly Vector2 WindWall = new(6f, -44f);

    private IEnumerable<Step> HomeChapter()
    {
        Pot.Instance.SetFire(false);
        Cast.Maj.Chat("Shoulders down, chin in, and roll.", "I am old. I supervise.");
        yield return new Scene("It is the morning after midwinter night.", "The sky was full of sparks. Now it smells of smoke.");

        yield return new Talk(Cast.Maj, "Talk to Maj",
            "Maj: Kotte! You are awake. Good. Are your spines still on?",
            "Kotte: I think so. Maj, what happened?",
            "Maj: Fire, little one. It jumped from island to island all night. Everybody's island but ours.",
            "Maj: We can't sit here. But nobody saves anybody on an empty stomach, so first: stew.",
            "Maj: My ladle blew off into the snow. Roll yourself a proper snowball, and we'll get it back.");

        yield return new GrowBall("Roll in the snow to grow", .6f);

        yield return new DigUp("Roll over the flag to dig up the ladle", "Ladle", LadleSpot.x, LadleSpot.y, .2f);

        yield return new Talk(Cast.Maj, "Take the ladle to Maj",
            "Maj: My ladle! Forty winters, and not a scratch. You dig like your grandfather.",
            "Maj: Now the wind keeps blowing my fire out. I need a wall of snow, out there by the posts.",
            "Maj: Get big, stop at a post, and lay your snow down with CTRL or LT. It piles up right under you.");

        yield return new BuildUp("Pile snow up to the red bands (CTRL/LT)", 1.1f,
            BuildUp.Ring(WindWall.x, WindWall.y, 5f, 3, 120f, 240f));

        Pot.Instance.SetFire(true);
        yield return new Talk(Cast.Maj, "Tell Maj about the wall",
            "Maj: Feel that? No wind. Look how it burns!",
            "Maj: That's the thing about snow. It isn't only cold. It is whatever you build with it.",
            "Kotte: What goes in the stew?",
            "Maj: Beetles. Four fat ones. I have none, but our neighbours keep the finest beetles there are.",
            "Maj: If they still have islands to keep them on. Go and help them, Kotte. A big snowball puts out a fire.",
            "Maj: Bo the carpenter is closest. Follow the marker. And Kotte... be kind. They've had a bad night.");

        Learned("sent out");
        Cast.Maj.Chat("Four beetles. Not three. Three is a snack.", "Is Bo still grumpy? He was born grumpy. Half an hour before Saga.",
            "You look troubled. Eat something.", "I found soot on your scarf. Funny, that. It wasn't there yesterday.");

        yield return new FillPot("Bring beetles to the cauldron", BeetlesForStew);
        Learned("stew is full");
    }
}
