using System;
using System.Collections.Generic;
using System.Linq;

namespace Dsp.Live.Protocol
{
    /// <summary>Something that happened in the game, and how often in a row before anyone read it.</summary>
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

        public long Number { get; }

        /// <summary>The game's own time in hours, when it happened first.</summary>
        public double Hour { get; }

        public string Kind { get; }

        public string What { get; }

        public int Times { get; internal set; }
    }

    /// <summary>What a caller hasn't seen yet.</summary>
    public sealed class EventPage
    {
        internal EventPage(IReadOnlyList<GameEvent> events, long next, long lost, bool more)
        {
            Events = events;
            Next = next;
            Lost = lost;
            More = more;
        }

        public IReadOnlyList<GameEvent> Events { get; }

        /// <summary>The number to ask after the next time.</summary>
        public long Next { get; }

        /// <summary>How many the log dropped before the caller asked for them, of any kind.</summary>
        public long Lost { get; }

        /// <summary>Whether there are more than the page holds.</summary>
        public bool More { get; }
    }

    /// <summary>
    /// What happened in the game, numbered in order, so that a caller asks for what came after the last
    /// number it saw. It holds the newest ones. What repeats before anyone has read it is one event with a
    /// count, so that a blueprint going up doesn't push everything else out. Any thread may add to it.
    /// </summary>
    public sealed class EventLog
    {
        private readonly object _gate = new object();
        private readonly int _most;
        private readonly List<GameEvent> _events = new List<GameEvent>();
        private long _last;
        private long _read;

        public EventLog(int most)
        {
            _most = most > 0 ? most : throw new ArgumentOutOfRangeException(nameof(most), "A log holds at least one event");
        }

        public void Add(double hour, string kind, string what)
        {
            lock (_gate)
            {
                for (var i = _events.Count - 1; i >= 0 && _events[i].Number > _read; i--)
                {
                    if (_events[i].Kind == kind && _events[i].What == what)
                    {
                        _events[i].Times++;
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
                return new EventPage(shown, next, Math.Max(oldest - 1 - from, 0), more);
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
