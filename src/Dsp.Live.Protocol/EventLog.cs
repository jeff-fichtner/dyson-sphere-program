using System;
using System.Collections.Generic;
using System.Linq;

namespace Dsp.Live.Protocol
{
    /// <summary>Something that happened in the game, and how often before anyone read it.</summary>
    public sealed class GameEvent
    {
        internal GameEvent(long number, double hour, string kind, string what)
        {
            Number = number;
            Hour = hour;
            Kind = kind;
            What = what;
            Times = 1;
        }

        public long Number { get; internal set; }

        /// <summary>The game's own time in hours, when it happened last.</summary>
        public double Hour { get; internal set; }

        public string Kind { get; }

        public string What { get; }

        public int Times { get; internal set; }
    }

    /// <summary>What a caller hasn't seen yet.</summary>
    public sealed class EventPage
    {
        internal EventPage(IReadOnlyList<GameEvent> events, long next, long lost, long passedOver, bool more)
        {
            Events = events;
            Next = next;
            Lost = lost;
            PassedOver = passedOver;
            More = more;
        }

        public IReadOnlyList<GameEvent> Events { get; }

        /// <summary>The number to ask after the next time.</summary>
        public long Next { get; }

        /// <summary>How many the log dropped before the caller asked for them, of any kind.</summary>
        public long Lost { get; }

        /// <summary>How many of kinds the caller didn't ask for came before <see cref="Next"/>, so it won't be given them later.</summary>
        public long PassedOver { get; }

        /// <summary>Whether there are more than the page holds.</summary>
        public bool More { get; }
    }

    /// <summary>
    /// What happened in the game, numbered in order, so that a caller asks for what came after the last
    /// number it saw. It holds the newest ones. What repeats before anyone has read it is one event with a
    /// count, so that a blueprint going up doesn't push everything else out; it stands where it happened
    /// last, so that the last word on something is how it is. Any thread may add to it.
    /// </summary>
    public sealed class EventLog
    {
        private readonly object _gate = new object();
        private readonly int _most;
        private readonly List<GameEvent> _events = new List<GameEvent>();
        private long _last;
        private long _read;
        private long _begun;

        public EventLog(int most)
        {
            _most = most > 0 ? most : throw new ArgumentOutOfRangeException(nameof(most), "A log holds at least one event");
        }

        /// <summary>From here on another game is played: what happens in it isn't counted with what came before.</summary>
        public void Begin()
        {
            lock (_gate)
            {
                _begun = _last;
            }
        }

        public void Add(double hour, string kind, string what)
        {
            lock (_gate)
            {
                for (var i = _events.Count - 1; i >= 0 && _events[i].Number > Math.Max(_read, _begun); i--)
                {
                    if (_events[i].Kind == kind && _events[i].What == what)
                    {
                        MoveToTheEnd(i, hour);
                        return;
                    }
                }
                _last++;
                _events.Add(new GameEvent(_last, hour, kind, what));
                if (_events.Count > _most)
                {
                    _events.RemoveAt(0);
                }
            }
        }

        /// <summary>Nobody has been given a number after it, so those can change and stay without a gap.</summary>
        private void MoveToTheEnd(int index, double hour)
        {
            var repeated = _events[index];
            _events.RemoveAt(index);
            for (var i = index; i < _events.Count; i++)
            {
                _events[i].Number--;
            }
            repeated.Number = _last;
            repeated.Hour = hour;
            repeated.Times++;
            _events.Add(repeated);
        }

        /// <summary>Whether something of these kinds came after a number; no kinds means any.</summary>
        public bool HasAfter(long number, IReadOnlyCollection<string> kinds)
        {
            lock (_gate)
            {
                return _events.Any(e => e.Number > From(number) && IsWanted(e, kinds));
            }
        }

        /// <summary>The oldest events after a number, up to a limit.</summary>
        public EventPage After(long number, IReadOnlyCollection<string> kinds, int limit)
        {
            if (limit < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(limit), "Ask for at least one event");
            }
            lock (_gate)
            {
                var from = From(number);
                var wanted = _events.Where(e => e.Number > from && IsWanted(e, kinds)).ToList();
                var shown = wanted.Take(limit).ToList();
                var more = wanted.Count > shown.Count;
                var next = more ? shown[shown.Count - 1].Number : _last;
                var oldest = _events.Count == 0 ? _last + 1 : _events[0].Number;
                _read = Math.Max(_read, next);
                var passedOver = _events.Count(e => e.Number > from && e.Number <= next && !IsWanted(e, kinds));
                return new EventPage(shown, next, Math.Max(oldest - 1 - from, 0), passedOver, more);
            }
        }

        /// <summary>A number this log never gave out is from one before it, so everything here is new to that caller.</summary>
        private long From(long number)
        {
            return number > _last ? 0 : number;
        }

        private static bool IsWanted(GameEvent happened, IReadOnlyCollection<string> kinds)
        {
            return kinds.Count == 0 || kinds.Contains(happened.Kind);
        }
    }
}
