using Dsp.Live.Protocol;

namespace Dsp.Core.Tests.Live;

public class EventLogTests
{
    private static readonly string[] Any = [];

    private readonly EventLog _log = new(3);

    [Fact]
    public void After_GivesWhatTheCallerHasNotSeen()
    {
        _log.Add(1, "built", "Depot");
        var first = _log.After(0, Any, 10);
        _log.Add(2, "research", "Steel");

        var second = _log.After(first.Next, Any, 10);

        Assert.Equal("Depot", Assert.Single(first.Events).What);
        Assert.Equal("Steel", Assert.Single(second.Events).What);
        Assert.Empty(_log.After(second.Next, Any, 10).Events);
    }

    [Fact]
    public void WhatRepeatsUnread_IsOneEventWithACount()
    {
        _log.Add(1, "built", "Belt");
        _log.Add(1, "built", "Sorter");
        _log.Add(2, "built", "Belt");

        var page = _log.After(0, Any, 10);

        Assert.Equal([("Sorter", 1, 1), ("Belt", 2, 2)], page.Events.Select(e => (e.What, e.Times, e.Hour)));
        Assert.Equal((2, 0), (page.Next, page.Lost));
    }

    [Fact]
    public void TheLastWordOnSomething_IsHowItIsNow()
    {
        _log.Add(1, "built", "Belt");
        var next = _log.After(0, Any, 10).Next;
        _log.Add(1, "power", "short");
        _log.Add(2, "power", "enough");
        _log.Add(3, "power", "short");

        var first = _log.After(next, Any, 1);
        var second = _log.After(first.Next, Any, 1);

        Assert.Equal("enough", Assert.Single(first.Events).What);
        Assert.Equal("short", Assert.Single(second.Events).What);
        Assert.False(second.More);
    }

    [Fact]
    public void WhatHappensInAnotherGame_IsNotCountedWithWhatCameBefore()
    {
        _log.Add(5, "built", "Belt");
        _log.Begin();
        _log.Add(1, "built", "Belt");

        Assert.Equal([5, 1], _log.After(0, Any, 10).Events.Select(e => e.Hour));
    }

    [Fact]
    public void WhatRepeatsAfterItWasRead_IsNew()
    {
        _log.Add(1, "power", "short");
        var first = _log.After(0, Any, 10);
        _log.Add(5, "power", "short");

        Assert.Equal(5, Assert.Single(_log.After(first.Next, Any, 10).Events).Hour);
    }

    [Fact]
    public void AFullLog_SaysHowManyItDropped()
    {
        foreach (var what in new[] { "a", "b", "c", "d", "e" })
        {
            _log.Add(1, "built", what);
        }

        var page = _log.After(1, Any, 10);

        Assert.Equal(["c", "d", "e"], page.Events.Select(e => e.What));
        Assert.Equal(1, page.Lost);
    }

    [Fact]
    public void ALimit_LeavesTheRestForTheNextCall()
    {
        _log.Add(1, "built", "a");
        _log.Add(1, "built", "b");

        var page = _log.After(0, Any, 1);

        Assert.True(page.More);
        Assert.Equal("b", Assert.Single(_log.After(page.Next, Any, 1).Events).What);
    }

    [Fact]
    public void OnlyTheKindsAskedFor_AreGivenAndWaitedFor()
    {
        _log.Add(1, "built", "a");
        Assert.False(_log.HasAfter(0, ["attack"]));
        _log.Add(1, "attack", "b");

        Assert.True(_log.HasAfter(0, ["attack"]));
        var page = _log.After(0, ["attack"], 10);
        Assert.Equal("b", Assert.Single(page.Events).What);
        Assert.Equal(1, page.PassedOver);
    }

    /// <summary>New tools in a running game start a new log.</summary>
    [Fact]
    public void ANumberFromAnEarlierLog_GivesEverything()
    {
        _log.Add(1, "built", "a");

        Assert.Single(_log.After(500, Any, 10).Events);
        Assert.True(_log.HasAfter(500, Any));
    }
}
