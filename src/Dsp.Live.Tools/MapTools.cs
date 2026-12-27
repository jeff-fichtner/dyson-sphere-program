using System;
using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;

namespace Dsp.Live.Tools
{
    /// <summary>What a player writes onto the star map and into the world: names, pins, notes, markers, and the way to something.</summary>
    public static class MapTools
    {
        private const int AstrosPerStar = 100;
        private const int HiveAstros = 1000000;

        [LiveTool("rename", "Names a planet or a star. An empty name brings its own back.")]
        public static object Rename(
            [Arg("The name")] string name,
            [Arg("The planet's id")] int planet = 0,
            [Arg("Or the star's id")] int star = 0)
        {
            var galaxy = Here.Data.galaxy;
            if ((planet == 0) == (star == 0))
            {
                throw new ToolException("Say one of: planet or star");
            }
            var given = name.Trim();
            if (star != 0)
            {
                var one = galaxy.StarById(star) ?? throw new ToolException($"There is no star {star}");
                one.overrideName = given == one.name ? "" : given;
                galaxy.NotifyAstroNameChange(one.astroId);
                return new { star, name = one.displayName };
            }
            var world = Here.Planet(planet);
            world.overrideName = given == world.name ? "" : given;
            if (world.overrideName.Length > 0)
            {
                GameMain.gameScenario?.NotifyOnPlanetNameChange();
            }
            galaxy.NotifyAstroNameChange(world.astroId);
            return new { planet, name = world.displayName };
        }

        [LiveTool("name_building", "Gives a building a name, as stations and many others can have; empty takes it away.")]
        public static object NameBuilding(
            [Arg("Its id, from buildings")] int id,
            [Arg("The name")] string name,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            BuildingTools.CheckEntity(factory, id);
            factory.WriteExtraInfoOnEntity(id, name.Trim());
            return new { id, name = factory.ReadExtraInfoOnEntity(id) };
        }

        [LiveTool("pin", "Whether a planet, a star or a hive of the Dark Fog is always shown on the screen, never, or as the game decides.")]
        public static object Pin(
            [Arg("Show, Hide or Auto")] string pin,
            [Arg("The planet's id")] int planet = 0,
            [Arg("Or the star's id")] int star = 0,
            [Arg("Or the hive's id, from dark_fog")] int hive = 0)
        {
            var history = Here.Data.history;
            var wanted = Exchange.Named<EPin>("pin", pin);
            if (new[] { planet, star, hive }.Count(i => i != 0) != 1)
            {
                throw new ToolException("Say one of: planet, star or hive");
            }
            if (planet != 0)
            {
                history.SetPlanetPin(Here.Planet(planet).id, wanted);
            }
            else if (star != 0)
            {
                history.SetStarPin((Here.Data.galaxy.StarById(star) ?? throw new ToolException($"There is no star {star}")).id, wanted);
            }
            else
            {
                history.SetHivePin(StateTools.Hive(hive).hiveAstroId - HiveAstros, wanted);
            }
            return new { pin = wanted.ToString(), planet, star, hive };
        }

        [LiveTool("point_to", "Shows the player the way to a planet, a star, a hive, or the Dark Fog's communicator, with the game's own arrow. Without one it takes the arrow away.")]
        public static object PointTo(
            [Arg("The planet's id")] int planet = 0,
            [Arg("Or the star's id")] int star = 0,
            [Arg("Or the hive's id, from dark_fog")] int hive = 0,
            [Arg("Or true for the communicator, where truces are bought")] bool communicator = false)
        {
            var navigation = Here.Player.navigation;
            if (communicator)
            {
                navigation.indicatorDoodadObjId = Communicator().objId;
            }
            else
            {
                navigation.indicatorAstroId = planet != 0 ? Here.Planet(planet).astroId
                    : star != 0 ? (Here.Data.galaxy.StarById(star) ?? throw new ToolException($"There is no star {star}")).astroId
                    : hive != 0 ? StateTools.Hive(hive).hiveAstroId
                    : 0;
            }
            return new { pointsTo = navigation.indicatorAstroId > 0 ? navigation.indicatorAstroId : (int?)null, communicator = navigation.indicatorDoodadObjId > 0 };
        }

        /// <summary>What the Dark Fog talks to the player through; it circles the first star.</summary>
        internal static DoodadData Communicator()
        {
            var there = GameMain.gameScenario?.doodadManager?.dfCommunicator;
            return there == null || there.protoId == 0 ? throw new ToolException("This game has no communicator") : there;
        }

        [LiveTool("note", "Reads or writes the note on a planet or a star, as in the star map. Without a text it shows all notes; an empty text removes the note.")]
        public static object Note(
            [Arg("The planet's id")] int planet = 0,
            [Arg("Or the star's id")] int star = 0,
            [Arg("What the note says")] string? text = null,
            [Arg("True shows it as a reminder on the screen")] bool? reminder = null)
        {
            var digital = Here.Data.galacticDigital;
            if (planet != 0 || star != 0)
            {
                if (planet != 0 && star != 0)
                {
                    throw new ToolException("Say one of: planet or star");
                }
                var astro = planet != 0 ? Here.Planet(planet).astroId : (Here.Data.galaxy.StarById(star) ?? throw new ToolException($"There is no star {star}")).astroId;
                var note = Notes().FirstOrDefault(t => t.ownerId == astro);
                if (text?.Length == 0)
                {
                    if (note != null)
                    {
                        digital.RemoveTodoModule(note.id);
                    }
                }
                else if (text != null || reminder != null)
                {
                    if (note == null && text == null)
                    {
                        throw new ToolException("There is no note yet; give it a text");
                    }
                    note ??= digital.AddTodoModule(ETodoModuleOwnerType.Astro, astro);
                    note.content = text ?? note.content;
                    note.contentColorIndex = text == null ? note.contentColorIndex : Enumerable.Repeat((short)-1, text.Length).ToArray();
                    note.hasReminder = reminder ?? note.hasReminder;
                }
            }
            return Notes().Select(t => new
            {
                planet = t.ownerId % AstrosPerStar != 0 ? t.ownerId : (int?)null,
                star = t.ownerId % AstrosPerStar == 0 ? t.ownerId / AstrosPerStar : (int?)null,
                text = t.content,
                reminder = t.hasReminder,
            });

            IEnumerable<TodoModule> Notes()
            {
                return digital.todos.buffer
                    .Take(digital.todos.cursor)
                    .Where(t => t != null && t.id > 0 && t.ownerType == ETodoModuleOwnerType.Astro);
            }
        }

        [LiveTool("marker", "Sets a holographic beacon: its name, sign, words, note, tags, how it looks and from where it is seen, and whether it draws the Dark Fog's relays. What is left out stays; without any, only shows it.")]
        public static object Marker(
            [Arg("The beacon's id, from buildings")] int id,
            [Arg("Its name")] string? name = null,
            [Arg("The one or two characters it shows")] string? word = null,
            [Arg("Its note")] string? note = null,
            [Arg("Its tags")] string[]? tags = null,
            [Arg("Its sign: an item's name or a sign's number; empty for none")] string? icon = null,
            [Arg("Its colour, by its number in the game's palette, 0 to 255")] int? colour = null,
            [Arg("From where it is seen: None, InSight, LocalPlanet, LocalStar or EntireCluster")] string? visibility = null,
            [Arg("How much it shows from afar, as the game names it")] string? detail = null,
            [Arg("Its height in metres, 5 to 37.5")] double? height = null,
            [Arg("The radius of its ring in metres, 0 to 5")] double? radius = null,
            [Arg("True draws the Dark Fog's relays to it")] bool? drawsDarkFog = null,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            const double Lowest = 5;
            const double Highest = 37.5;
            const double Widest = 5;
            // The game draws them from a list of two.
            const int MostLetters = 2;
            var factory = Here.Factory(planet);
            var number = MachineTools.Part(factory, id, e => e.markerId, "a beacon");
            var marker = factory.digitalSystem.markers.buffer[number];
            var sign = icon == null ? marker.icon : MachineTools.Sign(icon);
            var seen = visibility == null ? marker.visibility : Exchange.Named<EMarkerVisibility>("visibility", visibility);
            var level = detail == null ? marker.detailLevel : Exchange.Named<EMarkerDetailLevel>("detail", detail);
            if (colour is int c)
            {
                Exchange.Within("colour", c, byte.MinValue, byte.MaxValue);
            }
            if (word?.Length > MostLetters)
            {
                throw new ToolException($"A beacon shows at most {MostLetters} characters, and \"{word}\" has {word.Length}");
            }
            if (height is double h)
            {
                Exchange.Within("height", h, Lowest, Highest);
            }
            if (radius is double r)
            {
                Exchange.Within("radius", r, 0, Widest);
            }
            if (name != null)
            {
                factory.WriteMarkerName(number, name.Trim());
            }
            if (word != null)
            {
                factory.WriteMarkerWord(number, word);
            }
            if (note != null)
            {
                factory.WriteMarkerComment(number, note);
                if (marker.todo != null)
                {
                    // One colour for each letter, as the window writes them; copying a beacon reads as many.
                    marker.todo.contentColorIndex = Enumerable.Repeat((short)-1, note.Length).ToArray();
                }
            }
            if (tags != null)
            {
                factory.WriteMarkerTags(number, string.Join(";", tags.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct()));
            }
            marker.icon = sign;
            marker.color = (byte)(colour ?? marker.color);
            marker.detailLevel = level;
            if (visibility != null)
            {
                marker.visibility = seen;
                marker.offline = seen == EMarkerVisibility.None;
                if (factory.planet.factoryLoaded && factory.planet.factoryModel != null)
                {
                    factory.planet.factoryModel.RefreshPowerConsumers();
                }
            }
            if (height is double metres)
            {
                marker.SetHeight(factory.entityPool, (float)metres);
            }
            if (radius is double ring)
            {
                marker.SetRadius((float)ring);
            }
            if (drawsDarkFog is bool draws)
            {
                marker.SetDFAttractionFlags(draws ? 1 : 0);
            }
            return new
            {
                id,
                marker.name,
                marker.word,
                note = marker.todo?.content,
                marker.tags,
                icon = marker.icon,
                colour = (int)marker.color,
                visibility = marker.visibility.ToString(),
                detail = marker.detailLevel.ToString(),
                marker.height,
                marker.radius,
                drawsDarkFog = marker.dfAttractionFlags != 0,
            };
        }

        [LiveTool("highlight_ore", "Shows or hides the coloured outline of an ore on a planet, for the player to find it.")]
        public static object HighlightOre(
            [Arg("The ore, as planet names it: Iron, Copper, Coal, Oil…")] string ore,
            [Arg("True shows it")] bool show = true,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var kind = Exchange.Named<EVeinType>("ore", ore);
            var world = Here.Planet(planet);
            GameMain.preferences.SetVeinHighlightEnabled(world.id, kind, show);
            return new { planet = world.id, ore = kind.ToString(), shown = show };
        }
    }
}
