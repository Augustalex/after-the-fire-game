using System.Collections.Generic;
using System.Linq;
using AfterTheFire;
using Unity.Transforms;
using UnityEngine;

/// Someone who can talk.
public class Person
{
    public string Name;
    public Color Color;

    /// How high the voice is.
    public float Pitch;

    /// The hedgehog in the scene, for those who have one.
    public Npc Body;

    /// Where someone without a body of their own is right now.
    public Transform Spot;

    /// For the book. The clue is for before they have met.
    public string About;
    public string Clue;
    public bool HasMet;

    /// The latest thing they said that is worth writing down.
    public string LastWords;

    /// What they say when there is nothing else to talk about. The story changes it along the way.
    public string[] SmallTalk;

    private int _next;

    /// Where they stand, or null if they aren't around.
    public Vector3? Place
    {
        get
        {
            if (Body) return Body.transform.position;
            if (this == Cast.Kotte) return GameWorld.IsAlive ? (Vector3) GameWorld.GetPlayer<LocalToWorld>().Position : null;
            return Spot && Spot.gameObject.activeInHierarchy ? Spot.position : null;
        }
    }

    public string NextSmallTalk() => SmallTalk is {Length: > 0} ? SmallTalk[_next++ % SmallTalk.Length] : null;

    public void Chat(params string[] lines)
    {
        SmallTalk = lines.Select(line => $"{Name}: {line}").ToArray();
        LastWords = lines[0];
        _next = 0;
    }
}

public static class Cast
{
    public static readonly Person Kotte = Create("Kotte", .95f, .45f, .5f, 1.5f);

    public static readonly Person Maj = Create("Maj", 1f, .65f, .3f, .85f,
        "Looks after me, and the pot. Has seen forty winters and says that none of them was as cold as people claim.");

    public static readonly Person Bo = Create("Bo", .9f, .5f, .2f, .65f,
        "The carpenter. Says little and builds a lot. Saga's twin brother, half an hour older.",
        "Smoke is coming from Carpenter's Island.");

    public static readonly Person Saga = Create("Saga", .65f, .45f, 1f, 1.1f,
        "The painter. Paints the sun all winter. Bo's twin sister. They haven't talked since the night of the fire.",
        "The cliff north of Carpenter's Island is burning. That's where Bo's twin sister lives.");

    public static readonly Person Tuva = Create("Tuva", .35f, .8f, .45f, 1.75f,
        "Boss of Tiny Hill, and chief of the gang. Saw something fall from the sky. Nobody else believes it.",
        "I hear shouting from Tiny Hill in the east.");

    public static readonly Person Ture = Create("Ture", .3f, .65f, .95f, .75f,
        "Lives on Mt. Winter with his telescope. Writes everything down, and forgets where he put it.",
        "There is a light at the top of Mt. Winter. It is a long way up.");

    public static readonly Person Wanderer = Create("Wanderer", .7f, .7f, .7f, 1f);
    public static readonly Person Ember = Create("Ember", 1f, .5f, .15f, 2.2f);

    public static readonly Person Everyone = Create("Everyone", 1f, .75f, .4f, 1.2f);

    public static IEnumerable<Person> All => new[] {Kotte, Maj, Bo, Saga, Tuva, Ture, Wanderer, Ember, Everyone};

    /// Those with a photo in the book.
    public static readonly Person[] Friends = {Maj, Bo, Saga, Tuva, Ture};

    public static Person Find(string name) => All.FirstOrDefault(person => person.Name == name);
    public static Person Find(Npc body) => All.FirstOrDefault(person => person.Body == body);

    private static Person Create(string name, float r, float g, float b, float pitch, string about = null, string clue = null) =>
        new() {Name = name, Color = new Color(r, g, b), Pitch = pitch, About = about, Clue = clue};
}
