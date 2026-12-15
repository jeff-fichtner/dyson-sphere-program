using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Threading;
using Dsp.Live.Protocol;
using UnityEngine;

namespace Dsp.Live.Host
{
    /// <summary>
    /// Runs work on the game's main thread, the only one its objects may be touched from, and hands the
    /// answer back to the thread that asked.
    /// </summary>
    internal sealed class MainThread
    {
        private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(90);
        private static readonly TimeSpan FinishLimit = TimeSpan.FromMinutes(10);

        private readonly ConcurrentQueue<Job> _waiting = new ConcurrentQueue<Job>();
        private readonly MonoBehaviour _owner;

        public MainThread(MonoBehaviour owner)
        {
            _owner = owner;
        }

        /// <summary>Waits for the work's answer. Work that returns an IEnumerator goes on over several frames, until it yields an Answer.</summary>
        public Answer Run(Func<object?> work)
        {
            var job = new Job(work);
            _waiting.Enqueue(job);
            if (!job.Started.Wait(StartLimit) && job.Abandon())
            {
                throw new ToolException($"The game hasn't taken the request in {StartLimit.TotalSeconds:0} seconds: it is loading, saving or stuck. Nothing was done.");
            }
            if (!job.Finished.Wait(FinishLimit))
            {
                throw new ToolException($"The tool is still running after {FinishLimit.TotalMinutes:0} minutes; its answer is lost");
            }
            return job.Problem == null ? job.Answer! : throw job.Problem;
        }

        /// <summary>Called by the game once a frame.</summary>
        public void Drain()
        {
            while (_waiting.TryDequeue(out var job))
            {
                if (!job.Start())
                {
                    continue;
                }
                try
                {
                    var result = job.Work();
                    // A query is both; only a tool written over several frames is an IEnumerator alone.
                    if (result is IEnumerator steps && !(result is IEnumerable))
                    {
                        _owner.StartCoroutine(Follow(steps, job));
                        continue;
                    }
                    job.Finish(result as Answer ?? new Answer(result));
                }
                catch (Exception e)
                {
                    // Whatever went wrong belongs to the caller, not to the game's frame loop.
                    job.Fail(e);
                }
            }
        }

        /// <summary>
        /// Takes a tool through its frames. Steps can wait for steps of their own; those are followed here
        /// rather than by the engine, so that an answer or an error from any depth reaches the caller.
        /// </summary>
        private static IEnumerator Follow(IEnumerator steps, Job job)
        {
            var open = new Stack<IEnumerator>();
            open.Push(steps);
            while (open.Count > 0)
            {
                object? current;
                try
                {
                    if (!open.Peek().MoveNext())
                    {
                        open.Pop();
                        continue;
                    }
                    current = open.Peek().Current;
                    if (current is Answer answer)
                    {
                        job.Finish(answer);
                        yield break;
                    }
                }
                catch (Exception e)
                {
                    job.Fail(e);
                    yield break;
                }
                // The engine's own waits are CustomYieldInstructions, which are IEnumerators too.
                if (current is IEnumerator inner && !(current is CustomYieldInstruction))
                {
                    open.Push(inner);
                    continue;
                }
                yield return current;
            }
            job.Finish(new Answer("Done"));
        }

        private sealed class Job
        {
            private const int New = 0;
            private const int Running = 1;
            private const int Abandoned = 2;

            private int _state = New;

            public Job(Func<object?> work)
            {
                Work = work;
            }

            public Func<object?> Work { get; }

            public ManualResetEventSlim Started { get; } = new ManualResetEventSlim();

            public ManualResetEventSlim Finished { get; } = new ManualResetEventSlim();

            public Answer? Answer { get; private set; }

            public Exception? Problem { get; private set; }

            public bool Start()
            {
                if (Interlocked.CompareExchange(ref _state, Running, New) != New)
                {
                    return false;
                }
                Started.Set();
                return true;
            }

            public bool Abandon()
            {
                return Interlocked.CompareExchange(ref _state, Abandoned, New) == New;
            }

            /// <summary>Writes the answer out here, on the game's thread: its data may still point into the game.</summary>
            public void Finish(Answer answer)
            {
                var text = answer.Data == null ? null : McpEndpoint.Write(answer.Data);
                Answer = new Answer(text, answer.Picture, answer.PictureType);
                Finished.Set();
            }

            public void Fail(Exception problem)
            {
                Problem = problem;
                Finished.Set();
            }
        }
    }
}
