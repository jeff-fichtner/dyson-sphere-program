namespace Dsp.Extract;

internal static class SavePartTypes
{
    /// <summary>
    /// A part read from its bytes, and refused unless writing it back gives those bytes exactly: what
    /// can't be written back unchanged can't be edited.
    /// </summary>
    public static ISaveRecord ReadProven(byte[] bytes, SavePartLocation location)
    {
        var part = Read(bytes, location);
        if (!SaveFields.Write(part, location).AsSpan().SequenceEqual(bytes))
        {
            throw new InvalidDataException($"{location.Name}: writing it back unchanged doesn't give the bytes the save holds, so it can't be edited");
        }
        return part;
    }

    private static ISaveRecord Read(byte[] bytes, SavePartLocation location)
    {
        return location.Kind switch
        {
            SavePartKind.History => SaveFields.Read<HistoryPart>(bytes, location),
            SavePartKind.PlayerPlace => SaveFields.Read<PlayerPlacePart>(bytes, location),
            SavePartKind.Mecha => SaveFields.Read<MechaPart>(bytes, location),
            SavePartKind.Inventory => SaveFields.Read<StoragePart>(bytes, location),
            SavePartKind.LogisticsPackage => SaveFields.Read<LogisticsPackagePart>(bytes, location),
            SavePartKind.Soil => SaveFields.Read<SoilPart>(bytes, location),
            SavePartKind.StaticHash => SaveFields.Read<StaticHashPart>(bytes, location),
            SavePartKind.Entities => SaveFields.Read<EntitiesPart>(bytes, location),
            SavePartKind.Veins => SaveFields.Read<VeinsPart>(bytes, location),
            SavePartKind.Splitters => SaveFields.Read<SplittersPart>(bytes, location),
            SavePartKind.Storages => SaveFields.Read<StoragesPart>(bytes, location),
            SavePartKind.Sorters => SaveFields.Read<SortersPart>(bytes, location),
            SavePartKind.Assemblers => SaveFields.Read<AssemblersPart>(bytes, location),
            SavePartKind.Labs => SaveFields.Read<LabsPart>(bytes, location),
            SavePartKind.Stations => SaveFields.Read<StationsPart>(bytes, location),
            _ => throw new ArgumentOutOfRangeException(nameof(location), location.Kind, "A part with no layout"),
        };
    }
}
