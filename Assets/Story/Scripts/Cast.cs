using System.Collections.Generic;
using System.Linq;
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

    /// What they say when there is nothing else to talk about. The story changes it along the way.
    public string[] SmallTalk;

    private int _next;

    public string NextSmallTalk() => SmallTalk is {Length: > 0} ? SmallTalk[_next++ % SmallTalk.Length] : null;

    public void Chat(params string[] lines)
    {
        SmallTalk = lines.Select(line => $"{Name}: {line}").ToArray();
        _next = 0;
    }
}

public static class Cast
{
    public static readonly Person Kotte = Create("Kotte", .95f, .45f, .5f, 1.5f);
    public static readonly Person Maj = Create("Maj", 1f, .75f, .4f, .85f);
    public static readonly Person Bo = Create("Bo", .95f, .6f, .3f, .65f);
    public static readonly Person Saga = Create("Saga", .75f, .65f, 1f, 1.1f);
    public static readonly Person Tuva = Create("Tuva", .55f, .9f, .6f, 1.75f);
    public static readonly Person Ture = Create("Ture", .5f, .8f, 1f, .75f);
    public static readonly Person Wanderer = Create("Wanderer", .8f, .8f, .8f, 1f);
    public static readonly Person Ember = Create("Ember", 1f, .55f, .2f, 2.2f);

    public static readonly Person Everyone = Create("Everyone", 1f, .85f, .5f, 1.2f);

    public static IEnumerable<Person> All => new[] {Kotte, Maj, Bo, Saga, Tuva, Ture, Wanderer, Ember, Everyone};

    public static Person Find(string name) => All.FirstOrDefault(person => person.Name == name);
    public static Person Find(Npc body) => All.FirstOrDefault(person => person.Body == body);

    private static Person Create(string name, float r, float g, float b, float pitch) =>
        new() {Name = name, Color = new Color(r, g, b), Pitch = pitch};
}
