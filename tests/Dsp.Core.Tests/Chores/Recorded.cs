using System.Text.Json;
using System.Text.Json.Serialization;
using Dsp.Chores;

namespace Dsp.Core.Tests.Chores;

/// <summary>What the mod read at one place of a save, as the tests keep it.</summary>
public sealed class Recorded
{
    private static readonly JsonSerializerOptions Format = new()
    {
        Converters = { new VecFormat(), new TurnFormat(), new RoomFormat() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
    };

    public Vec Pointed { get; set; }

    public double Radius { get; set; }

    public double Reach { get; set; }

    public List<Room> Standing { get; set; } = [];

    public List<Node> Grid { get; set; } = [];

    public List<Vein> Veins { get; set; } = [];

    public Drill? Drill { get; set; }

    public Kind? Tower { get; set; }

    public List<House> Houses { get; set; } = [];

    public List<Guard> Guards { get; set; } = [];

    public List<Gun> Guns { get; set; } = [];

    public Threat? Threat { get; set; }

    public Sky? Sky { get; set; }

    public Dish? Launcher { get; set; }

    public Dish? Receiver { get; set; }

    /// <summary>What the game's own machines did at that sky.</summary>
    public List<Did> Machines { get; set; } = [];

    /// <summary>The land as it was, with the player beside what they point at.</summary>
    public Ground Ground()
    {
        return new Ground
        {
            Radius = Radius,
            Player = Pointed,
            Reach = Reach,
            Standing = Standing,
            Grid = Grid,
        };
    }

    public static Recorded Read(string file)
    {
        return JsonSerializer.Deserialize<Recorded>(File.ReadAllText(file), Format)!;
    }

    public void Write(string file)
    {
        File.WriteAllText(file, JsonSerializer.Serialize(this, Format));
    }

    /// <summary>One machine at one moment: an ejector with its orbit, or a ray receiver without one.</summary>
    public sealed class Did
    {
        public Vec At { get; set; }

        public int Orbit { get; set; }

        public double Time { get; set; }

        /// <summary>1 for an ejector that can shoot; the strength of a receiver.</summary>
        public double Works { get; set; }
    }

    private static double[] Numbers(ref Utf8JsonReader reader)
    {
        return JsonSerializer.Deserialize<double[]>(ref reader)!;
    }

    private static void Numbers(Utf8JsonWriter writer, int digits, params double[] values)
    {
        JsonSerializer.Serialize(writer, values.Select(v => Math.Round(v, digits)).ToArray());
    }

    private sealed class VecFormat : JsonConverter<Vec>
    {
        public override Vec Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var n = Numbers(ref reader);
            return new Vec(n[0], n[1], n[2]);
        }

        public override void Write(Utf8JsonWriter writer, Vec value, JsonSerializerOptions options)
        {
            Numbers(writer, 5, value.X, value.Y, value.Z);
        }
    }

    private sealed class TurnFormat : JsonConverter<Turn>
    {
        public override Turn Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var n = Numbers(ref reader);
            return new Turn(n[0], n[1], n[2], n[3]);
        }

        public override void Write(Utf8JsonWriter writer, Turn value, JsonSerializerOptions options)
        {
            Numbers(writer, 8, value.X, value.Y, value.Z, value.W);
        }
    }

    private sealed class RoomFormat : JsonConverter<Room>
    {
        public override Room Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var n = Numbers(ref reader);
            return new Room(new Vec(n[0], n[1], n[2]), new Vec(n[3], n[4], n[5]), new Turn(n[6], n[7], n[8], n[9]), n[10]);
        }

        public override void Write(Utf8JsonWriter writer, Room value, JsonSerializerOptions options)
        {
            var (at, half, turn) = (value.Centre, value.Half, value.Turn);
            Numbers(writer, 4, at.X, at.Y, at.Z, half.X, half.Y, half.Z, turn.X, turn.Y, turn.Z, turn.W, value.Radius);
        }
    }
}
