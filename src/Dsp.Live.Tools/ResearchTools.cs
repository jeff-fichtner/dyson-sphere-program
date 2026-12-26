using System;
using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;

namespace Dsp.Live.Tools
{
    public static class ResearchTools
    {
        [LiveTool("research", "The research queue, what can be researched next with its cost, and what one research needs and gives when named.")]
        public static object Research([Arg("One research, by name or id")] string? name = null)
        {
            var history = Here.Data.history;
            if (name != null)
            {
                var tech = Here.Tech(name);
                return new
                {
                    research = Progress(history, tech.ID),
                    needs = tech.PreTechs.Select(t => new { name = LDB.techs.Select(t).name, done = history.TechUnlocked(t) }),
                    cost = Cost(tech),
                    unlocks = tech.unlockRecipeArray.Select(r => r.name),
                    gives = tech.AddItems.Select((i, n) => new { item = Here.ItemName(i), count = tech.AddItemCounts[n] }),
                };
            }
            return new
            {
                queue = history.techQueue.Where(t => t > 0).Select(t => Progress(history, t)),
                next = LDB.techs.dataArray
                    .Where(t => t.Published && !history.TechUnlocked(t.ID) && history.CanEnqueueTechIgnoreFull(t.ID))
                    .Where(t => t.PreTechs.All(history.TechUnlocked))
                    .Select(t => new { id = t.ID, t.name, cost = Cost(t) }),
                done = LDB.techs.dataArray.Count(t => history.TechUnlocked(t.ID)),
            };
        }

        [LiveTool("queue_research", "Puts research in the queue, like clicking it in the tree; whatever it needs first must be done or queued.")]
        public static object QueueResearch([Arg("Names or ids, in order")] string[] names)
        {
            var history = Here.Data.history;
            foreach (var tech in names.Select(Here.Tech).ToList())
            {
                if (!history.CanEnqueueTech(tech.ID))
                {
                    throw new ToolException($"The game doesn't let {tech.name} into the queue: it is done, already there, needs other research first, or the queue is full");
                }
                history.EnqueueTech(tech.ID);
            }
            return new { queue = history.techQueue.Where(t => t > 0).Select(t => Progress(history, t)) };
        }

        [LiveTool("research_queue", "Changes the research queue: takes research out, puts it in another order, pauses it, or lets it go on.")]
        public static object ResearchQueue(
            [Arg("Names or ids to take out; what needs them goes too")] string[]? remove = null,
            [Arg("Names or ids that come first, in this order")] string[]? first = null,
            [Arg("True pauses all research, false lets it go on")] bool? pause = null)
        {
            var history = Here.Data.history;
            var gone = Queued(remove);
            var leading = Queued(first);
            var lost = new HashSet<int>(gone);
            var rest = new List<int>();
            foreach (var tech in history.techQueue.Where(t => t > 0))
            {
                // The queue has everything after what it needs.
                if (lost.Contains(tech) || Needs(tech).Any(lost.Contains))
                {
                    lost.Add(tech);
                }
                else
                {
                    rest.Add(tech);
                }
            }
            var planned = leading.Where(rest.Contains).Concat(rest).Distinct().ToList();
            for (var i = 0; i < planned.Count; i++)
            {
                var early = planned.Skip(i + 1).FirstOrDefault(Needs(planned[i]).Contains);
                if (early > 0)
                {
                    throw new ToolException($"{LDB.techs.Select(planned[i]).name} needs {LDB.techs.Select(early).name} first");
                }
            }
            foreach (var tech in gone)
            {
                // What needs research that goes has gone with it.
                if (Array.IndexOf(history.techQueue, tech) is var at && at >= 0)
                {
                    history.RemoveTechInQueue(at);
                }
            }
            if (first != null)
            {
                var order = leading
                    .Select(tech => Array.IndexOf(history.techQueue, tech))
                    .Where(at => at >= 0)
                    .Concat(Enumerable.Range(0, history.techQueue.Length))
                    .Distinct()
                    .ToArray();
                history.SortTechQueue(order);
            }
            if (pause == true)
            {
                history.PauseTechQueue();
            }
            else if (pause == false)
            {
                history.ResumeTechQueue();
            }
            return new { paused = history.currentTech == 0 && history.techQueue[0] > 0, queue = history.techQueue.Where(t => t > 0).Select(t => Progress(history, t)) };

            static List<int> Needs(int tech)
            {
                var proto = LDB.techs.Select(tech);
                return proto.PreTechs.Concat(proto.PreTechsImplicit).ToList();
            }

            // All names are looked up before anything changes.
            List<int> Queued(string[]? names)
            {
                return (names ?? Array.Empty<string>())
                    .Select(name => history.techQueue[Place(history, name)])
                    .ToList();
            }
        }

        /// <summary>Where research stands in the queue. Levels of one research share a name, so the queue is asked first.</summary>
        private static int Place(GameHistoryData history, string nameOrId)
        {
            var at = Array.FindIndex(history.techQueue, id => id > 0 && (id.ToString() == nameOrId || string.Equals(LDB.techs.Select(id).name, nameOrId, StringComparison.OrdinalIgnoreCase)));
            return at >= 0 ? at : throw new ToolException($"{Here.Tech(nameOrId).name} isn't in the queue");
        }

        [LiveTool("unlock_research", "Completes research at once, without its cost, and gives what it unlocks.")]
        public static object UnlockResearch(
            [Arg("Names or ids")] string[] names,
            [Arg("Also everything each one needs first")] bool withPrerequisites = false)
        {
            var history = Here.Data.history;
            var techs = names.Select(Here.Tech).ToList();
            foreach (var tech in techs)
            {
                if (withPrerequisites)
                {
                    history.UnlockTechUnlimitedWithAllPre(tech.ID);
                }
                else
                {
                    history.UnlockTech(tech.ID);
                }
            }
            return techs.Select(t => Progress(history, t.ID)).ToList();
        }

        internal static object Progress(GameHistoryData history, int techId)
        {
            var tech = LDB.techs.Select(techId);
            var state = history.TechState(techId);
            return new
            {
                id = techId,
                tech.name,
                done = state.unlocked,
                level = tech.MaxLevel > 1 ? state.curLevel : (int?)null,
                percent = state.unlocked ? 100 : 100.0 * state.hashUploaded / state.hashNeeded,
            };
        }

        private static object Cost(TechProto tech)
        {
            return Here.Count(tech.Items.Select((item, i) => (item, (int)(tech.ItemPoints[i] * tech.HashNeeded / 3600))));
        }
    }
}
