namespace Dsp.Extract;

/// <summary>
/// One end of a connection between two buildings, as the game packs it in a number: the other
/// building's id, the slot it is on there, and whether things come in here; below zero when the other
/// building is planned.
/// </summary>
internal readonly record struct Connection(int Other, bool OtherIsPlan, int OtherSlot, bool Incoming)
{
    private const int IdMask = 0xFFFFFF;
    private const int SlotShift = 24;
    private const int SlotMask = 0x1F;
    private const int IncomingFlag = 1 << 29;

    public static Connection Read(int value)
    {
        var packed = Math.Abs(value);
        return new Connection(packed & IdMask, value < 0, (packed >> SlotShift) & SlotMask, (packed & IncomingFlag) != 0);
    }

    public int Pack()
    {
        var packed = Other | (OtherSlot << SlotShift) | (Incoming ? IncomingFlag : 0);
        return OtherIsPlan ? -packed : packed;
    }
}
