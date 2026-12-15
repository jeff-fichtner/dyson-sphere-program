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
