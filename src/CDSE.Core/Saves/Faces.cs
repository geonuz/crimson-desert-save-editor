namespace CDSE.Core.Saves;

// What the barbershop did to a character, as the save has it: the models chosen and the settings.
public sealed record FaceSettings(byte[] Models, byte[] Values)
{
    public const byte Untouched = 255;
}

public sealed partial class SaveDocument
{
    private const string FaceType = "CustomizationSaveData";

    // By character; one who never was at the barbershop may be missing.
    public Dictionary<uint, FaceSettings> ReadFaces()
    {
        var result = new Dictionary<uint, FaceSettings>();
        void Add(uint character, SaveField[] fields) => result[character] = new(Bytes(fields.Named("_meshData")), Bytes(fields.Named("_decorationData")));
        if (Layout.Has(FaceType)) Add(Playable.Kliff, SaveRecords.Read(blob, Layout, FaceType).Fields);
        if (Layout.Has("MercenaryClanSaveData"))
            foreach (var row in MercenaryList(blob, Layout).Elements("MercenarySaveData"))
                if (row.ChildFields.FirstOrDefault(f => f.Name == "_customizationSaveData") is { Present: true, ChildTypeName: FaceType } face)
                    Add((uint)row.ChildFields.Named("_characterKey").ScalarOrZero(blob, "CharacterKey", 4), face.ChildFields);
        return result;
    }

    // [marker][u32 count][bytes]
    private byte[] Bytes(SaveField field) => !field.Present ? []
        : field is { TypeName: "uint8", MetaKind: 3, MetaSize: 1 } ? blob[(field.StartOffset + 5)..field.EndOffset] : throw new InvalidDataException($"Unsupported face layout: {field.Name}");
}
