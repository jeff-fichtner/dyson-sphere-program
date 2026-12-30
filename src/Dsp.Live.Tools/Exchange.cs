using System;
using Dsp.Live.Protocol;

namespace Dsp.Live.Tools
{
    /// <summary>Items that go between the player's inventory and a count that a building or the mecha keeps.</summary>
    internal static class Exchange
    {
        /// <summary>Brings a count to what is wanted: takes what lacks from the inventory, as far as it goes, and gives back what is over, as far as there is room.</summary>
        /// <param name="item">The item it counts.</param>
        /// <param name="have">How many are there now.</param>
        /// <param name="wanted">How many should be.</param>
        /// <param name="most">How many fit.</param>
        /// <param name="what">What it is, for the refusal.</param>
        /// <returns>How many are there then.</returns>
        public static int Level(int item, int have, int wanted, int most, string what)
        {
            Within(what, wanted, 0, most);
            if (wanted > have)
            {
                return have + Take(item, wanted - have, out _);
            }
            return have - Give(item, have - wanted, 0);
        }

        /// <summary>Takes from the inventory, and says how many it had and their proliferator points.</summary>
        public static int Take(int item, int count, out int inc)
        {
            inc = 0;
            if (count <= 0)
            {
                return 0;
            }
            var found = item;
            Here.Player.package.TakeTailItems(ref found, ref count, out inc);
            return found == item ? count : 0;
        }

        /// <summary>Puts into the inventory, and says how many there was room for.</summary>
        public static int Give(int item, int count, int inc)
        {
            return Give(item, count, inc, out _);
        }

        /// <summary>
        /// Puts into the inventory alone, and says how many there was room for and the points of those that didn't fit.
        /// The game's own way of giving puts the rest into the logistics slots or the hand and doesn't count them.
        /// </summary>
        public static int Give(int item, int count, int inc, out int incLeft)
        {
            const int Soil = 1099;
            incLeft = 0;
            var player = Here.Player;
            if (count <= 0)
            {
                return 0;
            }
            if (item == Soil)
            {
                player.SetSandCount(player.sandCount + count, ESandSource.Other);
                return count;
            }
            var given = player.package.AddItemStacked(item, count, inc, out incLeft);
            player.NotifyPackageAddItem(item, given, inc - incLeft);
            return given;
        }

        /// <summary>Refuses a value the game doesn't offer.</summary>
        public static void Within(string what, double value, double least, double most)
        {
            if (!(value >= least && value <= most))
            {
                throw new ToolException($"{what} goes from {least} to {most}, not {value}");
            }
        }

        /// <summary>The named value of one of the game's lists.</summary>
        public static T Named<T>(string what, string name)
            where T : struct
        {
            return Enum.TryParse<T>(name, true, out var value) && Enum.IsDefined(typeof(T), value)
                ? value
                : throw new ToolException($"{what} is one of {string.Join(", ", Enum.GetNames(typeof(T)))}, not {name}");
        }
    }
}
