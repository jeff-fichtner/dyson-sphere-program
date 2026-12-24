namespace Dsp.Extract;

/// <summary>
/// The planet's lookup of what stands where: a bucket for each patch of ground, each a run of the
/// pool holding the things on it (their kind and id). Everything in it remembers its address here.
/// </summary>
internal sealed class StaticHashPart : ISaveRecord
{
    /// <summary>The value and the free-list entry of each slot, in turn.</summary>
    private int[] _slots = [];

    /// <summary>Each bucket's offset, how much of it is used and how many of those are free again; then the end.</summary>
    private int[] _buckets = [];

    public int Buckets => (_buckets.Length - 1) / 3;

    public void Layout(SaveFields f)
    {
        f.Ints(ref _slots, f.Count(_slots.Length / 2) * 2);
        f.Ints(ref _buckets, (f.Detail * 3) + 1);
    }

    /// <summary>A planned building as the lookup holds it; a building standing there is its id alone.</summary>
    public static int PlanMark(int id)
    {
        return (3 << 28) | id;
    }

    /// <summary>What is stored at an address, or 0.</summary>
    public int At(int address)
    {
        var bucket = address >> 22;
        var slot = address & 0x3FFFFF;
        if (address < 0 || bucket >= Buckets || slot >= _buckets[(bucket * 3) + 1])
        {
            return 0;
        }
        return _slots[(_buckets[bucket * 3] + slot) * 2];
    }
}
