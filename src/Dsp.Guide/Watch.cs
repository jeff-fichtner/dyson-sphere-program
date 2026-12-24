using System.Diagnostics;

namespace Dsp.Guide;

/// <summary>
/// Looks at the game again and again without holding it up: a little of the reading at each call, for no longer than the
/// playbook allows, and the judging on a thread of its own. Whatever goes wrong is told once and leaves the last
/// advice standing.
/// </summary>
public sealed class Watch
{
    private readonly LookRules _rules;
    private readonly Func<IEnumerable<int>> _look;
    private readonly Func<Facts> _seen;
    private readonly Func<Facts, Advice> _judge;
    private readonly Action<Exception> _complain;
    private readonly HashSet<string> _told = [];

    private IEnumerator<int>? _steps;
    private (Facts Facts, Task<Advice> Work)? _judging;
    private double _next;

    /// <param name="rules">How often to look, and for how long at a time.</param>
    /// <param name="look">Starts a look: each step of it reads a little.</param>
    /// <param name="seen">What the look that just ended found.</param>
    /// <param name="judge">Chooses what to do; it runs beside the game, on facts nothing else touches meanwhile.</param>
    /// <param name="complain">Takes an error, each kind of it once.</param>
    public Watch(LookRules rules, Func<IEnumerable<int>> look, Func<Facts> seen, Func<Facts, Advice> judge, Action<Exception> complain)
    {
        _rules = rules;
        _look = look;
        _seen = seen;
        _judge = judge;
        _complain = complain;
    }

    /// <summary>The last advice, and the facts it came from; null before the first.</summary>
    public (Facts Facts, Advice Advice)? Latest { get; private set; }

    /// <summary>Goes on for a moment. True when there is new advice.</summary>
    /// <param name="now">The time in seconds, from any start.</param>
    public bool GoOn(double now)
    {
        try
        {
            return Work(now);
        }
        catch (Exception e)
        {
            // The guide must never stop the game: this look is given up, and the next one starts afresh.
            var cause = e is AggregateException { InnerException: { } inner } ? inner : e;
            Drop();
            _next = now + _rules.Every;
            if (_told.Add($"{cause.GetType().Name} {cause.Message}"))
            {
                _complain(cause);
            }
            return false;
        }
    }

    /// <summary>Starts over, for another game.</summary>
    public void Forget()
    {
        Drop();
        Latest = null;
        _next = 0;
    }

    private bool Work(double now)
    {
        if (_judging is { } judging)
        {
            if (!judging.Work.IsCompleted)
            {
                return false;
            }
            _judging = null;
            Latest = (judging.Facts, judging.Work.Result);
            return true;
        }
        if (_steps == null)
        {
            if (now < _next)
            {
                return false;
            }
            _next = now + _rules.Every;
            _steps = _look().GetEnumerator();
        }
        var spent = Stopwatch.StartNew();
        while (_steps.MoveNext())
        {
            if (spent.Elapsed.TotalMilliseconds >= _rules.Slice)
            {
                return false;
            }
        }
        _steps.Dispose();
        _steps = null;
        var facts = _seen();
        _judging = (facts, Task.Run(() => _judge(facts)));
        return false;
    }

    private void Drop()
    {
        _steps = null;
        _judging = null;
    }
}
