namespace Dsp.Extract;

/// <summary>A pool the game writes as capacity, cursor, free count, the records from id 1, then the free ids.</summary>
internal abstract class PoolPart<T> : ISaveRecord where T : new()
{
    private int _capacity;

    /// <summary>The records from id 1 on: the one with id n is at index n - 1.</summary>
    public List<T> Records = [];
    public int[] FreeIds = [];

    public virtual void Layout(SaveFields f)
    {
        f.Int(ref _capacity);
        var cursor = f.Count(Records.Count + 1);
        var free = f.Count(FreeIds.Length);
        f.Records(ref Records, Math.Max(cursor - 1, 0), record => LayoutRecord(f, record));
        f.Ints(ref FreeIds, free);
    }

    protected abstract void LayoutRecord(SaveFields f, T record);
}

internal sealed class VeinsPart : PoolPart<VeinRecord>
{
    private byte[] _animations = [];

    public override void Layout(SaveFields f)
    {
        base.Layout(f);
        f.Raw(ref _animations, Records.Count * 20L);
    }

    protected override void LayoutRecord(SaveFields f, VeinRecord record)
    {
        record.Layout(f);
    }
}

internal sealed class VeinRecord
{
    private byte _version;
    public int Id;
    public short Type;
    public short Model;
    public short Group;
    public int Amount;
    public int Product;
    public Vector3f Position;
    private byte[] _miners = [];

    public void Layout(SaveFields f)
    {
        f.Byte(ref _version);
        f.Int(ref Id);
        f.Short(ref Type);
        f.Short(ref Model);
        f.Short(ref Group);
        f.Int(ref Amount);
        f.Int(ref Product);
        f.Vector(ref Position);
        f.Raw(ref _miners, (_version >= 1 ? 7 : 5) * 4);
    }
}

internal sealed class SortersPart : PoolPart<SorterRecord>
{
    protected override void LayoutRecord(SaveFields f, SorterRecord record)
    {
        record.Layout(f);
    }
}

internal sealed class SorterRecord
{
    private int _version;
    public int Id;
    public int Entity;
    private byte[] _progress = [];
    public int Delay;
    private byte[] _targets = [];
    public byte Grade;
    public byte StackInput;
    public byte StackOutput;
    public bool Bidirectional;
    private byte[] _offsets = [];
    public short Filter;
    private byte[] _held = [];

    public void Layout(SaveFields f)
    {
        f.Int(ref _version);
        if (_version is not (3 or 4))
        {
            throw new InvalidDataException($"A sorter is written in version {_version} of its layout, which can't be edited; load the save in the game and save it again first");
        }
        f.Int(ref Id);
        f.Int(ref Entity);
        // Its power consumer, its stage (with a spare byte before version 4) and two timers.
        f.Raw(ref _progress, 4 + (_version < 4 ? 2 : 1) + (2 * 4));
        f.Int(ref Delay);
        f.Raw(ref _targets, (2 * 4) + 2);
        f.Byte(ref Grade);
        f.Byte(ref StackInput);
        f.Byte(ref StackOutput);
        f.Bool(ref Bidirectional);
        f.Raw(ref _offsets, 2 * 2);
        f.Short(ref Filter);
        // The item held, its stack, where the far end stands before version 4, and the counts; then,
        // from the factory system's version 1, the far end in a record of its own.
        f.Raw(ref _held, 2 + 1 + (_version < 4 ? (7 * 4) + 2 : 0) + (2 * 2) + (f.Detail >= 1 ? 1 + (7 * 4) + 2 : 0));
    }
}

/// <summary>The splitters alone: their pool's counts lie with the belts', so their number comes from outside the part.</summary>
internal sealed class SplittersPart : ISaveRecord
{
    /// <summary>The splitters from id 1 on: the one with id n is at index n - 1.</summary>
    public List<SplitterRecord> Records = [];

    public void Layout(SaveFields f)
    {
        f.Records(ref Records, Math.Max(f.Detail - 1, 0));
    }
}

internal sealed class SplitterRecord : ISaveRecord
{
    public int Version;
    public int Id;
    public int Entity;
    public int[] Belts = [];

    /// <summary>The input belts, then the output belts, four each, the first of each the one with priority.</summary>
    public int[] Ends = [];
    public bool InputPriority;
    public bool OutputPriority;
    public int Filter;
    public byte PrioritySlots;
    public short FilterPreset;
    private int[] _stack = [];

    public void Layout(SaveFields f)
    {
        f.Int(ref Version);
        f.Int(ref Id);
        f.Int(ref Entity);
        f.Ints(ref Belts, 4);
        f.Ints(ref Ends, 8);
        f.Bool(ref InputPriority);
        f.Bool(ref OutputPriority);
        f.Int(ref Filter);
        if (Version >= 1)
        {
            f.Byte(ref PrioritySlots);
            f.Short(ref FilterPreset);
        }
        if (Version >= 2)
        {
            f.Ints(ref _stack, 2);
        }
    }
}

internal sealed class AssemblersPart : PoolPart<AssemblerRecord>
{
    protected override void LayoutRecord(SaveFields f, AssemblerRecord record)
    {
        record.Layout(f);
    }
}

/// <summary>A machine that runs a recipe: a smelter, assembler, chemical plant, refinery or collider.</summary>
internal sealed class AssemblerRecord
{
    public int Version;
    public int Id;
    public int Entity;
    private int _power;
    public bool Working;
    private bool _wasWorking;
    public int Speed;
    public int Time;
    public int SpeedNow;
    public int ExtraTime;
    public int ExtraSpeed;
    public int ExtraPower;
    private bool _productive;
    public bool SpeedUp;
    public bool PointsUsed;
    public int Cycles;
    public int ExtraCycles;
    public short Recipe;
    public byte RecipeType;
    private int _cycleTime;
    private int _extraCycleTime;
    public int[] Inputs = [];
    private int[] _inputCounts = [];
    public int[] Served = [];
    public int[] ServedPoints = [];
    public int[] Needs = [];
    public int[] Outputs = [];
    private int[] _outputCounts = [];
    public int[] Produced = [];

    public void Layout(SaveFields f)
    {
        f.Int(ref Version);
        if (Version is < 3 or > 6)
        {
            throw new InvalidDataException($"A machine is written in version {Version} of its layout, which can't be edited; load the save in the game and save it again first");
        }
        // Up to version 5 a machine also holds what the game reads past now: numbers its recipe gives.
        var withRecipeNumbers = Version < 6;
        f.Int(ref Id);
        f.Int(ref Entity);
        f.Int(ref _power);
        f.Bool(ref Working);
        if (withRecipeNumbers)
        {
            f.Bool(ref _wasWorking);
        }
        f.Int(ref Speed);
        f.Int(ref Time);
        f.Int(ref SpeedNow);
        f.Int(ref ExtraTime);
        f.Int(ref ExtraSpeed);
        f.Int(ref ExtraPower);
        if (withRecipeNumbers)
        {
            f.Bool(ref _productive);
        }
        f.Bool(ref SpeedUp);
        if (Version >= 4)
        {
            f.Bool(ref PointsUsed);
        }
        if (Version >= 5)
        {
            f.Int(ref Cycles);
            f.Int(ref ExtraCycles);
        }
        f.Short(ref Recipe);
        if (Recipe <= 0)
        {
            return;
        }
        f.Byte(ref RecipeType);
        if (withRecipeNumbers)
        {
            f.Int(ref _cycleTime);
            f.Int(ref _extraCycleTime);
        }
        f.ByteCountedShorts(ref Inputs);
        if (withRecipeNumbers)
        {
            f.ByteCountedShorts(ref _inputCounts);
        }
        f.ByteCountedInts(ref Served);
        f.ByteCountedInts(ref ServedPoints);
        f.ByteCountedShorts(ref Needs);
        f.ByteCountedShorts(ref Outputs);
        if (withRecipeNumbers)
        {
            f.ByteCountedShorts(ref _outputCounts);
        }
        f.ByteCountedInts(ref Produced);
    }

    /// <summary>
    /// Sets the recipe as the game does: empty, not started, taking what the recipe needs. Null for none.
    /// </summary>
    public void SetRecipe(Dsp.Core.Game.Recipe? recipe)
    {
        Working = false;
        _wasWorking = false;
        Time = 0;
        ExtraTime = 0;
        ExtraSpeed = 0;
        Cycles = 0;
        ExtraCycles = 0;
        SpeedUp = false;
        PointsUsed = false;
        SpeedNow = Speed;
        Recipe = checked((short)(recipe?.Id ?? 0));
        if (recipe is null)
        {
            return;
        }
        RecipeType = (byte)recipe.Type;
        _productive = recipe.ExtraProducts;
        _cycleTime = recipe.TimeSpend * 10000;
        _extraCycleTime = recipe.TimeSpend * 100000;
        Inputs = [.. recipe.Inputs.Select(i => i.Item)];
        _inputCounts = [.. recipe.Inputs.Select(i => i.Count)];
        Served = new int[Inputs.Length];
        ServedPoints = new int[Inputs.Length];
        Needs = new int[6];
        Outputs = [.. recipe.Outputs.Select(o => o.Item)];
        _outputCounts = [.. recipe.Outputs.Select(o => o.Count)];
        Produced = new int[Outputs.Length];
    }
}

internal sealed class LabsPart : PoolPart<LabRecord>
{
    protected override void LayoutRecord(SaveFields f, LabRecord record)
    {
        record.Layout(f);
    }
}

/// <summary>A lab: it makes a matrix (a recipe), researches, or does nothing.</summary>
internal sealed class LabRecord
{
    /// <summary>The six matrices, from the electromagnetic one to the universe one, which research takes.</summary>
    public static readonly int[] Matrices = [6001, 6002, 6003, 6004, 6005, 6006];

    /// <summary>What one matrix is worth in a researching lab, which counts them in points.</summary>
    public const int PointsPerMatrix = 3600;

    public int Version;
    public int Id;
    public int Entity;
    private int _power;
    public int Above;
    public bool Working;
    private bool _wasWorking;
    public int Time;
    public int HashBytes;
    public int ExtraHashBytes;
    public int ExtraTime;
    public int ExtraSpeed;
    public int ExtraPower;
    private bool _productive;
    public bool SpeedUp;
    public bool PointsUsed;
    public int Speed;
    public int SpeedNow;
    public bool Researching;
    public int Recipe;
    public int Research;
    private int _cycleTime;
    private int _extraCycleTime;
    public int Cycles;
    public int ExtraCycles;
    public int[] Inputs = [];
    private int[] _inputCounts = [];
    public int[] Served = [];
    public int[] ServedPoints = [];
    public int[] Needs = [];
    public int[] Outputs = [];
    private int[] _outputCounts = [];
    public int[] Produced = [];
    private int[] _matrixPoints = [];
    public int[] Matrix = [];
    public int[] MatrixPoints = [];

    /// <summary>Whether it makes a matrix.</summary>
    public bool Makes => !Researching && Recipe > 0;

    public void Layout(SaveFields f)
    {
        f.Int(ref Version);
        if (Version is < 2 or > 5)
        {
            throw new InvalidDataException($"A lab is written in version {Version} of its layout, which can't be edited; load the save in the game and save it again first");
        }
        var withRecipeNumbers = Version < 5;
        f.Int(ref Id);
        f.Int(ref Entity);
        f.Int(ref _power);
        f.Int(ref Above);
        f.Bool(ref Working);
        if (withRecipeNumbers)
        {
            f.Bool(ref _wasWorking);
        }
        f.Int(ref Time);
        f.Int(ref HashBytes);
        f.Int(ref ExtraHashBytes);
        f.Int(ref ExtraTime);
        f.Int(ref ExtraSpeed);
        f.Int(ref ExtraPower);
        if (withRecipeNumbers)
        {
            f.Bool(ref _productive);
        }
        f.Bool(ref SpeedUp);
        if (Version >= 3)
        {
            f.Bool(ref PointsUsed);
        }
        f.Int(ref Speed);
        f.Int(ref SpeedNow);
        f.Bool(ref Researching);
        f.Int(ref Recipe);
        f.Int(ref Research);
        if (Makes)
        {
            if (withRecipeNumbers)
            {
                f.Int(ref _cycleTime);
                f.Int(ref _extraCycleTime);
            }
            if (Version >= 4)
            {
                f.Int(ref Cycles);
                f.Int(ref ExtraCycles);
            }
            f.CountedInts(ref Inputs);
            if (withRecipeNumbers)
            {
                f.CountedInts(ref _inputCounts);
            }
            f.CountedInts(ref Served);
            f.CountedInts(ref ServedPoints);
            f.CountedInts(ref Needs);
            f.CountedInts(ref Outputs);
            if (withRecipeNumbers)
            {
                f.CountedInts(ref _outputCounts);
            }
            f.CountedInts(ref Produced);
        }
        if (Researching)
        {
            if (withRecipeNumbers)
            {
                f.CountedInts(ref _matrixPoints);
            }
            f.CountedInts(ref Matrix);
            f.CountedInts(ref Needs);
            f.CountedInts(ref MatrixPoints);
        }
    }

    /// <summary>Sets what the lab does, as the game does: empty and not started. A null recipe without research is nothing.</summary>
    public void SetFunction(Dsp.Core.Game.Recipe? recipe, bool research, int currentResearch)
    {
        Working = false;
        _wasWorking = false;
        Time = 0;
        HashBytes = 0;
        ExtraHashBytes = 0;
        ExtraTime = 0;
        ExtraSpeed = 0;
        ExtraPower = 0;
        Cycles = 0;
        ExtraCycles = 0;
        SpeedUp &= recipe is { ExtraProducts: true };
        PointsUsed = false;
        Researching = research;
        Recipe = recipe?.Id ?? 0;
        Research = research ? currentResearch : 0;
        if (research)
        {
            Needs = [.. Matrices];
            Matrix = new int[Matrices.Length];
            MatrixPoints = new int[Matrices.Length];
            _matrixPoints = new int[Matrices.Length];
            return;
        }
        SpeedNow = recipe is null ? 0 : Speed;
        if (recipe is null)
        {
            return;
        }
        _productive = recipe.ExtraProducts;
        _cycleTime = recipe.TimeSpend * 10000;
        _extraCycleTime = recipe.TimeSpend * 100000;
        Inputs = [.. recipe.Inputs.Select(i => i.Item)];
        _inputCounts = [.. recipe.Inputs.Select(i => i.Count)];
        Served = new int[Inputs.Length];
        ServedPoints = new int[Inputs.Length];
        Needs = new int[6];
        Outputs = [.. recipe.Outputs.Select(o => o.Item)];
        _outputCounts = [.. recipe.Outputs.Select(o => o.Count)];
        Produced = new int[Outputs.Length];
    }
}
