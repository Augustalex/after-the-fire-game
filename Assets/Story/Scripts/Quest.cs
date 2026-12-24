using System.Collections.Generic;

/// A line of steps, written as an iterator. Whatever the iterator does between two steps is what the finished step
/// changed in the world, so going through it again without waiting restores a saved game.
public class Quest
{
    public readonly string Id;
    public readonly string Name;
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
    public bool IsDone { get; private set; }

    /// Quests that wait for something else aren't shown.
    public bool IsVisible => !IsDone && Current is {Title: not null};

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
        IsDone = !_steps.MoveNext();
        Current = IsDone ? null : _steps.Current;
    }
}
