namespace Dsp.Extract;

/// <summary>
/// A factory's systems after its machines: the Dark Fog on the ground, combat, defense, the planetary
/// shield, construction drones, logistics stations and dispensers, foundations, and the digital
/// system (speakers, notes, markers). Read past, laid out as the game's readers lay them out.
/// </summary>
public sealed partial class SaveProgressReader
{
    private const int DarkFogConnectorProto = 8127;

    private static void SkipCombat(BinaryReader r, string where)
    {
        Skip(r, 4 * 4);
        SkipPool(r, where, "Dark Fog builders", SkipDarkFogBuilder, anim: false);
        SkipObjectPool(r, where, "Dark Fog bases", x => SkipDarkFogBase(x, where));
        SkipPool(r, where, "Dark Fog connectors", x => SkipShortIdRecord(x, 24), anim: false);
        SkipPool(r, where, "Dark Fog replicators", x => SkipShortIdRecord(x, 68), anim: false);
        SkipPool(r, where, "Dark Fog turrets", x => SkipShortIdRecord(x, 67), anim: false);
        SkipPool(r, where, "Dark Fog shields", x => SkipShortIdRecord(x, 12), anim: false);
        SkipPool(r, where, "Dark Fog units", SkipDarkFogUnit, anim: false);

        r.ReadInt32();
        SkipPool(r, where, "combat units", x => Skip(x, 4 + 8 + 2 + 2 + 8 + 2 + 2 + 8 + 1 + 1 + HatredBytes), anim: false);
        SkipPool(r, where, "fleets", x => Skip(x, (4 * 4) + HatredBytes + (3 * 4) + (3 * 8) + 1 + (2 * 2)), anim: false);
        SkipObjectPool(r, where, "combat modules", x => SkipCombatModule(x, where));

        var defense = r.ReadInt32();
        var turrets = SkipPool(r, where, "turrets", SkipTurret, anim: false);
        SkipPool(r, where, "beacons", x =>
        {
            var v = x.ReadInt32();
            Skip(x, 3 * 4);
            if (v < 1)
            {
                x.ReadSingle();
            }
            x.ReadInt32();
        }, anim: false);
        SkipPool(r, where, "field generators", x => Skip(x, (4 * 4) + (4 * 4) + (4 * 8)), anim: false);
        SkipObjectPool(r, where, "battlefield analysis bases", x =>
        {
            var v = x.ReadInt32();
            Skip(x, (6 * 4) + (3 * 8) + 1 + 4);
            if (v >= 1)
            {
                x.ReadSingle();
            }
        });
        int targets;
        if (defense >= 1)
        {
            r.ReadInt32();
            targets = Count(r, where, "defense targets", 1 << 20);
        }
        else
        {
            targets = Count(r, where, "defense targets", 1 << 20);
        }
        for (var i = 0; i < targets; i++)
        {
            var v = r.ReadInt32();
            r.ReadInt32();
            if (v > 0)
            {
                r.ReadInt32();
            }
            Skip(r, 2 * 4);
        }
        if (turrets > 0)
        {
            Skip(r, 5 * 4);
            if (defense >= 2)
            {
                r.ReadInt32();
            }
            r.ReadInt32();
            r.ReadBoolean();
        }

        Skip(r, 4 + (3 * 8) + (2 * 4));

        var construction = r.ReadInt32();
        SkipObjectPool(r, where, "construction modules", x => SkipConstructionModule(x, where));
        SkipPool(r, where, "drones", x =>
        {
            var v = x.ReadInt32();
            Skip(x, (5 * 4) + 4 + (2 * 4));
            if (v >= 1)
            {
                Skip(x, 3 * 4);
            }
            Skip(x, 6 * 4);
        }, anim: false);
        if (construction >= 1)
        {
            SkipPool(r, where, "construction statistics", x => Skip(x, 1 + (2 * 4) + (2 * 4) + (2 * 4) + 4), anim: false);
        }
    }

    private const int HatredBytes = 1 + (16 * 4);

    /// <summary>
    /// A pool of objects the game writes as capacity, cursor, recycled count, then for each slot its
    /// id (0 for an empty slot) before the object, then the recycled ids.
    /// </summary>
    private static void SkipObjectPool(BinaryReader r, string where, string what, Action<BinaryReader> record)
    {
        Count(r, where, $"{what} slots", 16 << 20);
        var cursor = Count(r, where, what, 16 << 20);
        var recycled = Count(r, where, $"recycled {what}", 16 << 20);
        for (var i = 1; i < cursor; i++)
        {
            var id = r.ReadInt32();
            if (id == 0)
            {
                continue;
            }
            if (id != i)
            {
                throw new InvalidDataException($"{where}: {what} {i} is stored as {id}; the save's layout isn't what this reader expects");
            }
            record(r);
        }
        Skip(r, recycled * 4L);
    }

    private static void SkipShortIdRecord(BinaryReader r, int body)
    {
        r.ReadByte();
        if (r.ReadUInt16() > 0)
        {
            Skip(r, body);
        }
    }

    private static void SkipDarkFogBuilder(BinaryReader r)
    {
        r.ReadByte();
        if (r.ReadInt32() > 0)
        {
            Skip(r, (13 * 4) + 2 + (2 * 4) + (4 * 2));
        }
    }

    private static void SkipDarkFogBase(BinaryReader r, string where)
    {
        var version = r.ReadByte();
        if (r.ReadUInt16() <= 0)
        {
            return;
        }
        Skip(r, 7 * 4);
        if (version >= 1)
        {
            r.ReadInt32();
        }
        Skip(r, 2 * 4);
        for (var i = 0; i < 3; i++)
        {
            r.ReadByte();
            var ports = r.ReadUInt16();
            var vacancies = r.ReadUInt16();
            Skip(r, ports);
            Skip(r, vacancies * (ports <= 255 ? 1 : 2));
        }
        var evolve = r.ReadByte();
        Skip(r, 10 * 4);
        if (evolve >= 1)
        {
            r.ReadInt32();
        }
        r.ReadInt32();
        Skip(r, HatredBytes);
        if (version >= 1)
        {
            var skills = Count(r, where, "incoming skills");
            Skip(r, skills * 8L);
        }
        var builders = Count(r, where, "Dark Fog growth builders");
        for (var i = 0; i < builders; i++)
        {
            r.ReadByte();
            var proto = r.ReadInt16();
            if (ReadFlexibleInt(r) > 0)
            {
                r.ReadInt16();
            }
            Skip(r, 7 * 4);
            if (proto == DarkFogConnectorProto)
            {
                r.ReadSingle();
            }
            r.ReadInt32();
            r.ReadInt16();
            var connections = r.ReadInt16();
            Skip(r, Math.Max((int)connections, 0) * 2);
            r.ReadByte();
        }
        if (version >= 2)
        {
            r.ReadInt32();
        }
    }

    private static void SkipDarkFogUnit(BinaryReader r)
    {
        var version = r.ReadByte();
        ReadFlexibleInt(r);
        ReadFlexibleInt(r);
        ReadFlexibleInt(r);
        Skip(r, 4 * 2);
        r.ReadByte();
        ReadFlexibleInt(r);
        Skip(r, (4 * 2) + (3 * 4));
        r.ReadByte();
        var targets = r.ReadByte();
        if (targets > 0)
        {
            Skip(r, 3 * 4);
        }
        if (targets > 1)
        {
            Skip(r, 3 * 4);
        }
        Skip(r, 3 * 4);
        Skip(r, HatredBytes);
        if (version >= 1)
        {
            Skip(r, 2 * 4);
        }
        if (version >= 2)
        {
            r.ReadSingle();
        }
    }

    private static void SkipTurret(BinaryReader r)
    {
        var version = r.ReadInt32();
        Skip(r, (5 * 4) + (3 * 4) + (3 * 4));
        if (version >= 1)
        {
            Skip(r, 3 * 4);
        }
        r.ReadInt32();
        Skip(r, 4 + 3 + 2);
        if (version >= 2)
        {
            r.ReadByte();
        }
        Skip(r, 2 + (2 * 4) + 4);
        if (version == 3)
        {
            r.ReadByte();
        }
        else if (version >= 4)
        {
            r.ReadInt16();
        }
        Skip(r, (2 * 4) + (5 * 2) + (3 * 4) + 8 + (2 * 4));
    }

    /// <summary>Logistics stations (each with its drones, ships and stores) and logistics distributors; returns what the stations hold, by item.</summary>
    private static Dictionary<int, long> ReadTransport(BinaryReader r, string where)
    {
        var held = new Dictionary<int, long>();
        var version = r.ReadInt32();
        var stations = Count(r, where, "stations", 1 << 20);
        r.ReadInt32();
        var stationsRecycled = Count(r, where, "recycled stations", 1 << 20);
        for (var i = 1; i < stations; i++)
        {
            var id = r.ReadInt32();
            if (id == 0)
            {
                continue;
            }
            if (id != i)
            {
                throw new InvalidDataException($"{where}: station {i} is stored as {id}; the save's layout isn't what this reader expects");
            }
            SkipStation(r, where, held);
        }
        Skip(r, stationsRecycled * 4L);
        if (version >= 1)
        {
            SkipObjectPool(r, where, "logistics distributors", x => SkipDispenser(x, where));
        }
        return held;
    }

    private static void SkipStation(BinaryReader r, string where, Dictionary<int, long> held)
    {
        var v = r.ReadInt32();
        Skip(r, 5 * 4);
        if (v >= 3)
        {
            r.ReadInt32();
        }
        r.ReadInt32();
        Skip(r, 10 * 4);
        r.ReadBoolean();
        if (v < 6 && r.ReadInt32() > 0)
        {
            r.ReadString();
        }
        Skip(r, 3 * 8);
        Skip(r, 3 * 4);
        var workDrones = Count(r, where, "working drones");
        r.ReadInt32();
        for (var i = 0; i < workDrones; i++)
        {
            var dv = r.ReadInt32();
            Skip(r, (6 * 4) + 4 + (3 * 4) + (2 * 4));
            if (dv >= 1)
            {
                r.ReadInt32();
            }
            r.ReadInt32();
        }
        Skip(r, workDrones * 7L * 4);
        r.ReadInt32();
        var workShips = Count(r, where, "working ships");
        Skip(r, 2 * 8);
        r.ReadInt32();
        for (var i = 0; i < workShips; i++)
        {
            var sv = r.ReadInt32();
            Skip(r, (3 * 4) + (3 * 8) + (5 * 4) + (4 * 4) + (4 * 4) + (3 * 8) + (4 * 4) + (2 * 4) + 4 + (2 * 4));
            if (sv >= 1)
            {
                r.ReadInt32();
            }
            Skip(r, 3 * 4);
        }
        Skip(r, workShips * 7L * 4);
        var stores = Count(r, where, "station stores");
        for (var i = 0; i < stores; i++)
        {
            var store = r.ReadInt32();
            var item = r.ReadInt32();
            AddItem(held, item, r.ReadInt32());
            if (store >= 1)
            {
                r.ReadInt32();
            }
            Skip(r, 3 * 4);
            if (store >= 2)
            {
                r.ReadSingle();
            }
            Skip(r, 2 * 4);
        }
        if (v >= 7)
        {
            var locks = Count(r, where, "station priority locks");
            Skip(r, locks * 6L);
        }
        if (v >= 1)
        {
            var slots = Count(r, where, "station slots");
            Skip(r, slots * 16L);
        }
        r.ReadInt32();
        if (v >= 7)
        {
            SkipInts(r, where, "station pair processes");
        }
        else
        {
            r.ReadInt32();
        }
        r.ReadInt32();
        r.ReadBoolean();
        if (v >= 3)
        {
            r.ReadBoolean();
        }
        for (var k = 0; k < 3; k++)
        {
            SkipInts(r, where, "station collection values");
        }
        r.ReadInt32();
        if (v >= 8)
        {
            var status = r.ReadByte();
            Skip(r, status + 2);
        }
        if (v >= 2)
        {
            Skip(r, (2 * 8) + 1 + 8 + 1 + (2 * 4));
            if (v >= 4)
            {
                r.ReadInt32();
            }
            if (v >= 5)
            {
                Skip(r, 2);
            }
            if (v >= 7)
            {
                Skip(r, 8 + 4);
            }
        }
    }

    private static void SkipDispenser(BinaryReader r, string where)
    {
        r.ReadInt32();
        Skip(r, 5 * 4);
        Skip(r, 3 * 8);
        Skip(r, 4 * 4);
        var couriers = Count(r, where, "working couriers");
        r.ReadBoolean();
        r.ReadInt32();
        Skip(r, couriers * (60L + 20));
        var held = Count(r, where, "held items");
        r.ReadInt32();
        Skip(r, held * 16L);
        Skip(r, 4 * 4);
    }

    /// <summary>The foundation colours laid on the planet.</summary>
    private static void SkipPlatform(BinaryReader r, string where)
    {
        var version = r.ReadInt32();
        var reform = Count(r, where, "foundation bytes", 64 << 20);
        Skip(r, reform);
        var offsets = Count(r, where, "foundation offsets", 1 << 20);
        Skip(r, offsets * 4L);
        if (version >= 1)
        {
            var colors = Count(r, where, "foundation colours", 1 << 20);
            Skip(r, Math.Min(colors, 64) * 16L);
        }
    }

    /// <summary>Speakers, notes on buildings and markers.</summary>
    private static void SkipDigital(BinaryReader r, string where)
    {
        var version = r.ReadInt32();
        SkipPool(r, where, "speakers", x =>
        {
            var v = x.ReadInt32();
            Skip(x, (2 * 4) + 3 + 1 + (2 * 4) + (3 * 4) + 2 + 4 + (4 * 4));
            if (v >= 1)
            {
                Skip(x, 2 * 4);
            }
        }, anim: false);
        if (version >= 1)
        {
            SkipObjectPool(r, where, "notes", x =>
            {
                Skip(x, 2 * 4);
                x.ReadByte();
                x.ReadInt32();
                if (x.ReadInt32() > 0)
                {
                    x.ReadString();
                }
            });
        }
        if (version >= 2)
        {
            SkipObjectPool(r, where, "markers", x =>
            {
                var v = x.ReadInt32();
                Skip(x, 5 * 4);
                if (v >= 1)
                {
                    x.ReadInt32();
                }
                if (v >= 2)
                {
                    x.ReadInt32();
                }
                x.ReadInt32();
                if (x.ReadInt32() > 0)
                {
                    x.ReadString();
                }
                Skip(x, (2 * 4) + 1 + 1 + (3 * 4) + (7 * 4));
                x.ReadInt32();
                if (x.ReadInt32() > 0)
                {
                    x.ReadString();
                }
                if (x.ReadInt32() > 0)
                {
                    x.ReadString();
                }
            });
        }
        if (version >= 3)
        {
            r.ReadInt32();
        }
    }
}
