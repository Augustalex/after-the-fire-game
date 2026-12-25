using System;
using System.Collections.Generic;

/// A line of steps, written as an iterator. Whatever the iterator does between two steps is what the finished step
/// changed in the world, so going through it again without waiting restores a saved game.
public class Quest
{
    public readonly string Id;
    public readonly string Name;

    /// What it is all for, in a few words.
    public string Goal;

    /// Told by the hedgehog, for the book.
    public string Why;

    /// Who asked for it.
    public Person Friend;

    /// Everything there is to do, so that the player sees where it is going. Steps say which part they belong to.
    public string[] Plan = Array.Empty<string>();

    /// Runs next to the other quests, and only gets the marker when there is nothing else to do.
    public bool InBackground;

    /// Comes after the end of the story.
    public bool IsLate;

    private readonly IEnumerator<Step> _steps;

    public Quest(string id, string name, IEnumerable<Step> steps)
    {
        Id = id;
        Name = name;
        _steps = steps.GetEnumerator();
    }

    public Step Current { get; private set; }

    /// How many steps are finished.
    public int Finished { get; private set; } = -1;

    /// How many parts of the plan are finished.
    public int PlanDone { get; private set; }
    public bool IsDone { get; private set; }

    /// Quests that wait for something else aren't shown.
    public bool IsVisible => !IsDone && Current is {Title: not null};

    /// The player has heard of it.
    public bool HasBegun => IsDone || Finished > 0 || IsVisible;

    public void Start(int finished)
    {
        for (var i = 0; i <= finished && !IsDone; i++) MoveOn();
        Current?.Begin();
    }

    /// Returns true when a step was finished.
    public bool Update()
    {
        if (IsDone || !Current.Update()) return false;
        Current.End();
        MoveOn();
        Current?.Begin();
        return true;
    }

    private void MoveOn()
    {
        Finished++;
        var part = Current?.Part;
        if (Current is Talk talk) talk.Who.HasMet = true;
        IsDone = !_steps.MoveNext();
        Current = IsDone ? null : _steps.Current;
        if (IsDone) PlanDone = Plan.Length;
        else if (part != null && part != Current?.Part) PlanDone = Math.Max(PlanDone, Array.IndexOf(Plan, part) + 1);
    }
}
