namespace Dsp.Guide;

/// <summary>One thing to do now, in the words the panel shows.</summary>
public sealed class Step
{
    /// <summary>What it is, whatever its numbers are: the same step at the next look has the same key.</summary>
    public string Key { get; set; } = "";

    /// <summary>What it is for: one of the kinds the playbook puts in order.</summary>
    public string Kind { get; set; } = "";

    /// <summary>The bigger goal.</summary>
    public string Goal { get; set; } = "";

    public string Title { get; set; } = "";

    public string? Detail { get; set; }

    public List<Need> Needs { get; set; } = [];

    /// <summary>Where, and what is there.</summary>
    public Place? At { get; set; }

    public string? AtName { get; set; }

    /// <summary>Another planet to go to, when the step has no spot yet.</summary>
    public int Planet { get; set; }

    public string? Why { get; set; }
}

/// <summary>What a step takes along.</summary>
public sealed class Need
{
    public Need(int item, int count)
    {
        Item = item;
        Count = count;
    }

    public int Item { get; }

    public int Count { get; }
}
