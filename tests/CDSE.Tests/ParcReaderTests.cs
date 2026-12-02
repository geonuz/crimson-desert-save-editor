using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using CDSE.Core.Saves;

namespace CDSE.Tests;

[TestClass]
public sealed class ParcReaderTests
{
    // Writes a one-block stream with real addresses, so a test can state a layout byte by byte.
    internal sealed class BlobWriter
    {
        private readonly MemoryStream stream = new();
        private readonly BinaryWriter writer;
        private readonly int tableStart;
        private readonly int blockType;

        public BlobWriter(int blockType, params (string Name, (string Name, string Type, ushort Kind, ushort Size)[] Fields)[] types)
        {
            this.blockType = blockType;
            writer = new(stream);
            writer.Write(new byte[14]);
            writer.Write((ushort)0); writer.Write((ushort)0); writer.Write((ushort)types.Length);
            for (int i = 0; i < types.Length; i++)
            {
                Text(types[i].Name);
                writer.Write((ushort)types[i].Fields.Length);
                foreach (var (name, type, kind, size) in types[i].Fields)
                {
                    Text(name); Text(type);
                    writer.Write(kind); writer.Write(size); writer.Write(0u);
                }
            }
            SchemaEnd = (int)stream.Position;
            writer.Write(0u); writer.Write(1u);
            tableStart = (int)stream.Position;
            writer.Write(new byte[24]);
        }

        public int SchemaEnd { get; }
        public int Position => (int)stream.Position;
        private void Text(string value) { writer.Write(value.Length); writer.Write(Encoding.ASCII.GetBytes(value)); }
        public BlobWriter Bytes(params byte[] value) { writer.Write(value); return this; }
        public BlobWriter U32(uint value) { writer.Write(value); return this; }

        public BlobWriter Block(byte[] mask, Action fields)
        {
            writer.Write((ushort)mask.Length); writer.Write(mask); writer.Write(0u);
            fields();
            return this;
        }

        public BlobWriter Object(ushort type, byte[] mask, Action fields, ulong id = ulong.MaxValue)
        {
            writer.Write((ushort)mask.Length); writer.Write(mask); writer.Write(type); writer.Write((byte)0); writer.Write(id);
            uint payload = (uint)stream.Position + 4;
            writer.Write(payload); writer.Write(0u);
            fields();
            writer.Write((uint)stream.Position - payload);
            return this;
        }

        public BlobWriter List(int count, uint nextId = 0)
        {
            writer.Write((byte)0); writer.Write(count); writer.Write((byte)0); writer.Write(nextId); writer.Write(0ul);
            return this;
        }

        public byte[] Finish()
        {
            byte[] blob = stream.ToArray();
            int end = blob.Length;
            BinaryPrimitives.WriteInt32LittleEndian(blob.AsSpan(tableStart), end);
            BinaryPrimitives.WriteInt32LittleEndian(blob.AsSpan(tableStart + 4), blockType);
            BinaryPrimitives.WriteInt32LittleEndian(blob.AsSpan(tableStart + 16), tableStart + 24);
            BinaryPrimitives.WriteInt32LittleEndian(blob.AsSpan(tableStart + 20), end - tableStart - 24);
            return blob;
        }
    }

    private static readonly (string, (string, string, ushort, ushort)[]) RootType = ("Root", new (string, string, ushort, ushort)[]
    {
        ("_fixed", "uint32", 0, 4), ("_enum", "uint8", 2, 1), ("_text", "staticstringA", 1, 1), ("_array", "uint32", 3, 4),
        ("_object", "Child", 4, 0), ("_pointer", "Child", 5, 0), ("_list", "Child", 6, 0), ("_indexed", "Child", 7, 0),
        ("_noFixed", "uint32", 0, 4), ("_noText", "staticstringA", 1, 1), ("_noArray", "uint32", 3, 4), ("_noObject", "Child", 4, 0),
        ("_noPointer", "Child", 5, 0), ("_noList", "Child", 6, 0), ("_noIndexed", "Child", 7, 0), ("_after", "uint16", 0, 2)
    });

    private static readonly (string, (string, string, ushort, ushort)[]) ChildType = ("Child", new (string, string, ushort, ushort)[]
    {
        ("_value", "uint16", 0, 2), ("_tags", "uint32", 3, 4)
    });

    // Bit per field: present 0-7 and 15, absent 8-14.
    private static readonly byte[] RootMask = [0xFF, 0x80];

    internal static byte[] Sample()
    {
        var blob = new BlobWriter(0, RootType, ChildType);
        void Child(ushort value) => blob.Object(1, [1], () => blob.Bytes((byte)value, 0).Bytes(1));
        blob.Block(RootMask, () =>
        {
            blob.U32(7).Bytes(9);
            blob.U32(2).Bytes(0x41, 0x42);
            blob.Bytes(0).U32(1).U32(5);
            Child(1);
            blob.Bytes(1); Child(2);
            blob.List(2); Child(3); Child(4);
            blob.List(1, 9); blob.Object(1, [1], () => blob.Bytes(5, 0).Bytes(1), 0);
            blob.Bytes(1, 1, 1);
            blob.Bytes(6, 0);
        });
        return blob.Finish();
    }

    private static SaveField[] Read(byte[] raw)
    {
        var layout = ParcLayout.Parse(raw);
        return ParcReader.Read(raw, layout, layout.Blocks.Single()).Fields;
    }

    private static void Refused(byte[] raw) => Assert.ThrowsExactly<InvalidDataException>(() => ParcReader.Validate(raw, ParcLayout.Parse(raw)));

    private static byte[] Changed(byte[] raw, int offset, byte value)
    {
        byte[] copy = (byte[])raw.Clone();
        copy[offset] = value;
        return copy;
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ReadsEveryKindPresentAndAbsent()
    {
        byte[] raw = Sample();
        ParcReader.Validate(raw, ParcLayout.Parse(raw));
        var fields = Read(raw);
        Assert.AreEqual(16, fields.Length);
        Assert.AreEqual(7ul, fields.Named("_fixed").Scalar(raw, "uint32", 4));
        Assert.AreEqual(9ul, fields.Named("_enum").Scalar(raw, "uint8", 1));
        Assert.AreEqual("AB", fields.Named("_text").Text(raw));
        var array = fields.Named("_array");
        Assert.AreEqual(9, array.EndOffset - array.StartOffset);
        Assert.AreEqual(0, raw[array.StartOffset]);

        var inner = fields.Named("_object");
        Assert.AreEqual("Child", inner.ChildTypeName);
        Assert.AreEqual(1ul, inner.ChildFields.Named("_value").Scalar(raw, "uint16", 2));
        Assert.AreEqual((uint)inner.ChildPayloadOffset, BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(inner.ChildPayloadOffset - 4)));

        var pointer = fields.Named("_pointer");
        Assert.AreEqual(1, raw[pointer.StartOffset]);
        Assert.AreEqual(2ul, pointer.ChildFields.Named("_value").Scalar(raw, "uint16", 2));

        var list = fields.Named("_list").Elements("Child");
        CollectionAssert.AreEqual(new ulong[] { 3, 4 }, list.Select(e => e.ChildFields.Named("_value").Scalar(raw, "uint16", 2)).ToArray());
        Assert.AreEqual(fields.Named("_list").StartOffset + 18, list[0].StartOffset);
        Assert.AreEqual(list[0].EndOffset, list[1].StartOffset);
        Assert.AreEqual(5ul, fields.Named("_indexed").Elements("Child").Single().ChildFields.Named("_value").Scalar(raw, "uint16", 2));

        // Absent arrays and lists take their one marker byte; other absent fields take no bytes.
        foreach (string name in new[] { "_noArray", "_noList", "_noIndexed" })
        {
            var absent = fields.Named(name);
            Assert.IsFalse(absent.Present);
            Assert.AreEqual(1, absent.EndOffset - absent.StartOffset, name);
            Assert.AreEqual(1, raw[absent.StartOffset], name);
        }
        foreach (string name in new[] { "_noFixed", "_noText", "_noObject", "_noPointer" })
            Assert.AreEqual(fields.Named(name).StartOffset, fields.Named(name).EndOffset, name);

        // The scalar after the markers is where the old parser went wrong.
        Assert.AreEqual(6ul, fields.Named("_after").Scalar(raw, "uint16", 2));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void RefusesEveryBrokenRule()
    {
        byte[] raw = Sample();
        var fields = Read(raw);
        int Start(string name) => fields.Named(name).StartOffset;
        var inner = fields.Named("_object");
        var element = fields.Named("_list").ListElements[0];
        var indexed = fields.Named("_indexed");
        int blockStart = ParcLayout.Parse(raw).Blocks.Single().Offset;

        Refused(Changed(raw, blockStart, 3)); // block mask size
        Refused(Changed(raw, blockStart + 2 + RootMask.Length, 1)); // block reserved value
        Refused(Changed(raw, Start("_noArray"), 0)); // absent array marker
        Refused(Changed(raw, Start("_noList"), 0)); // absent list marker
        Refused(Changed(raw, Start("_array"), 1)); // present array marker
        Refused(Changed(raw, Start("_pointer"), 0)); // kind 5 prefix
        Refused(Changed(raw, Start("_list"), 1)); // present list marker
        Refused(Changed(raw, Start("_list") + 10, 1)); // list header padding
        Refused(Changed(raw, indexed.StartOffset + 5, 1)); // indexed list header
        Refused(Changed(raw, indexed.StartOffset + 12, 1)); // indexed list padding
        Refused(Changed(raw, inner.StartOffset, 2)); // object mask size
        Refused(Changed(raw, inner.StartOffset + 3, 200)); // object type
        Refused(Changed(raw, inner.StartOffset + 5, 1)); // object reserved byte
        Refused(Changed(raw, inner.StartOffset + 6, 0)); // object id outside an indexed list
        Refused(Changed(raw, inner.ChildPayloadOffset - 4, 0)); // payload address
        Refused(Changed(raw, inner.ChildPayloadOffset, 1)); // payload prefix
        Refused(Changed(raw, inner.EndOffset - 4, 0)); // payload size
        Refused(Changed(raw, element.ChildFields.Named("_tags").StartOffset, 0)); // absent array inside a list element

        // One byte short, with the table kept consistent, so the reader is what notices.
        byte[] cut = raw[..^1];
        int table = ParcLayout.Parse(raw).SchemaEnd + 8;
        BinaryPrimitives.WriteInt32LittleEndian(cut.AsSpan(table), cut.Length);
        BinaryPrimitives.WriteInt32LittleEndian(cut.AsSpan(table + 20), cut.Length - blockStart);
        var layout = ParcLayout.Parse(cut);
        Assert.AreEqual(cut.Length, layout.Blocks.Single().Offset + layout.Blocks.Single().Size);
        Refused(cut);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void RefusesAPointerNoRecordAccountsFor()
    {
        var blob = new BlobWriter(0, ("Root", new (string, string, ushort, ushort)[] { ("_value", "uint12", 0, 12) }));
        int value = blob.SchemaEnd + 32 + 2 + 1 + 4;
        byte[] raw = blob.Block([1], () => blob.Bytes(255, 255, 255, 255, 255, 255, 255, 255).U32((uint)(value + 12))).Finish();
        Refused(raw);
        raw[value] = 0;
        ParcReader.Validate(raw, ParcLayout.Parse(raw));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void RefusesOversizedCountsAndDeepNesting()
    {
        var huge = new BlobWriter(0, ("Root", new (string, string, ushort, ushort)[] { ("_list", "Root", 6, 0) }));
        Refused(huge.Block([1], () => huge.List(int.MaxValue)).Finish());
        var array = new BlobWriter(0, ("Root", new (string, string, ushort, ushort)[] { ("_array", "uint32", 3, 4) }));
        Refused(array.Block([1], () => array.Bytes(0).U32(uint.MaxValue)).Finish());
        var text = new BlobWriter(0, ("Root", new (string, string, ushort, ushort)[] { ("_text", "uint32", 1, 4) }));
        Refused(text.Block([1], () => text.U32(uint.MaxValue)).Finish());

        var deep = new BlobWriter(0, ("Root", new (string, string, ushort, ushort)[] { ("_child", "Root", 4, 0) }));
        void Nest(int depth) { if (depth > 0) deep.Object(0, [1], () => Nest(depth - 1)); else deep.Object(0, [0], () => { }); }
        Refused(deep.Block([1], () => Nest(200)).Finish());
    }

    // A save is untrusted input: damage must end in a refusal, never in another exception or a read outside the buffer.
    [TestMethod]
    [TestCategory("Unit")]
    public void DamagedRecordsOnlyEverRaiseARefusal()
    {
        byte[] raw = Sample();
        var layout = ParcLayout.Parse(raw);
        var random = new Random(20261106);
        int start = layout.Blocks.Single().Offset;
        for (int i = 0; i < 20000; i++)
        {
            byte[] copy = (byte[])raw.Clone();
            for (int change = random.Next(1, 4); change > 0; change--)
                copy[random.Next(start, copy.Length)] = (byte)(random.Next(4) switch { 0 => 0, 1 => 1, 2 => 255, _ => random.Next(256) });
            try
            {
                ParcReader.Validate(copy, layout);
                ParcReader.Read(copy, layout, layout.Blocks.Single());
            }
            catch (InvalidDataException) { }
        }
    }

    private static byte[] MissionRows()
    {
        var blob = new BlobWriter(0, ("Root", [("_list", "MissionStateData", 6, 0)]),
            ("MissionStateData", [("_key", "MissionKey", 0, 4), ("_state", "QuestStateType", 2, 1), ("_tags", "StringInfoKey", 3, 4), ("_alarm", "bool", 0, 1)]));
        blob.Block([1], () =>
        {
            blob.List(3);
            blob.Object(1, [0b0011], () => blob.U32(77).Bytes(5));
            blob.Object(1, [0b1011], () => blob.U32(78).Bytes(5, 1, 0));
            blob.Object(1, [0b1011], () => blob.U32(79).Bytes(5));
        });
        return blob.Finish();
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ReadKeepsMarkerlessMissionRowsAndValidateCountsThem()
    {
        byte[] raw = MissionRows();
        Assert.AreEqual(2, ParcReader.Validate(raw, ParcLayout.Parse(raw)).DamagedRows);
        var rows = Read(raw).Named("_list").ListElements;
        Assert.AreEqual(3, rows.Length);
        Assert.AreEqual(77ul, rows[0].ChildFields.Named("_key").Scalar(raw, "MissionKey", 4));
        Assert.AreEqual(5ul, rows[0].ChildFields.Named("_state").Scalar(raw, "QuestStateType", 1));
        Assert.IsFalse(rows[0].ChildFields.Named("_tags").Present);
        Assert.AreEqual(1, rows[1].ChildFields.Named("_tags").EndOffset - rows[1].ChildFields.Named("_tags").StartOffset);
        Assert.AreEqual(0ul, rows[1].ChildFields.Named("_alarm").Scalar(raw, "bool", 1));
        // Its flag says _alarm is there, but the row ends first.
        Assert.AreEqual(79ul, rows[2].ChildFields.Named("_key").Scalar(raw, "MissionKey", 4));
        Assert.ThrowsExactly<InvalidDataException>(() => rows[2].ChildFields.Named("_alarm").Scalar(raw, "bool", 1));

        var layout = ParcLayout.Parse(raw);
        int start = layout.Blocks.Single().Offset;
        var random = new Random(20261106);
        for (int i = 0; i < 5000; i++)
        {
            byte[] copy = (byte[])raw.Clone();
            copy[random.Next(start, copy.Length)] = (byte)random.Next(256);
            try
            {
                ParcReader.Validate(copy, layout);
                ParcReader.Read(copy, layout, layout.Blocks.Single());
            }
            catch (InvalidDataException) { }
        }
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void RelocationMovesAddressesSizesAndBoundsAndRefusesBrokenRanges()
    {
        byte[] raw = Sample();
        var array = Read(raw).Named("_array");
        int before = Read(raw).Named("_after").StartOffset;
        byte[] longer = [0, 3, 0, 0, 0, 5, 0, 0, 0, 6, 0, 0, 0, 7, 0, 0, 0];
        byte[] Relocated(params (int, int, byte[])[] regions) => RecordLists.Relocate(raw, regions, size => new byte[size]);

        byte[] moved = Relocated((array.StartOffset, array.EndOffset, longer));
        int shift = longer.Length - (array.EndOffset - array.StartOffset);
        var layout = ParcLayout.Parse(moved);
        ParcReader.Validate(moved, layout);
        Assert.AreEqual(raw.Length + shift, moved.Length);
        Assert.AreEqual(ParcLayout.Parse(raw).Blocks.Single().Size + shift, layout.Blocks.Single().Size);
        var fields = Read(moved);
        Assert.AreEqual(before + shift, fields.Named("_after").StartOffset);
        Assert.AreEqual(longer.Length, fields.Named("_array").EndOffset - fields.Named("_array").StartOffset);
        Assert.AreEqual(6ul, fields.Named("_after").Scalar(moved, "uint16", 2));

        var list = Read(raw).Named("_list");
        Assert.ThrowsExactly<InvalidDataException>(() => Relocated((list.ListElements[0].ChildPayloadOffset, list.EndOffset, [])));
        Assert.ThrowsExactly<InvalidDataException>(() => Relocated((array.StartOffset, array.EndOffset, longer), (array.StartOffset, array.EndOffset, longer)));
        Assert.ThrowsExactly<InvalidDataException>(() => Relocated((0, 1, [])));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SchemaExtendsAddTypesAndReparseFollowRules()
    {
        byte[] original = Sample();
        var originalLayout = ParcLayout.Parse(original);
        Assert.IsTrue(ParcLayout.Extends(original, originalLayout, original, originalLayout));
        Assert.AreSame(original, RecordLists.AddTypes(original, []));

        // Unchanged schema bytes let Reparse reuse the parsed type definitions.
        var reparsedSame = originalLayout.Reparse(original, original);
        Assert.AreSame(originalLayout.Types, reparsedSame.Types);

        // Appending a brand-new type shifts pointers/blocks cleanly and satisfies Extends.
        var extra = new ParcType("ExtraPart", [new("_id", "uint32", 0, 4, 0, 0), new("_pos", "float3", 0, 12, 0, 1)]);
        byte[] grown = RecordLists.AddTypes(original, [extra]);
        var grownLayout = ParcLayout.Parse(grown);
        ParcReader.Validate(grown, grownLayout);
        Assert.AreEqual(originalLayout.Types.Count + 1, grownLayout.Types.Count);
        Assert.AreEqual("ExtraPart", grownLayout.Types[^1].Name);
        Assert.IsTrue(ParcLayout.Extends(grown, grownLayout, original, originalLayout));
        Assert.IsFalse(ParcLayout.Extends(original, originalLayout, grown, grownLayout), "Shrinking a schema is not an extension.");

        // Reparse detects the changed schema bytes and parses the new types instead of reusing the old list.
        var reparsedGrown = originalLayout.Reparse(grown, original);
        Assert.AreNotSame(originalLayout.Types, reparsedGrown.Types);
        Assert.AreEqual(grownLayout.Types.Count, reparsedGrown.Types.Count);
        Assert.AreEqual(7ul, ParcReader.Read(grown, grownLayout, grownLayout.Blocks.Single()).Fields.Named("_fixed").Scalar(grown, "uint32", 4));

        // Duplicate appended type name is refused by Extends.
        byte[] duplicate = RecordLists.AddTypes(original, [new("Child", [new("_x", "uint32", 0, 4, 0, 0)])]);
        Assert.IsFalse(ParcLayout.Extends(duplicate, ParcLayout.Parse(duplicate), original, originalLayout));

        // Mutating an existing type's schema bytes is refused by Extends.
        byte[] mutated = (byte[])grown.Clone();
        mutated[0] ^= 1;
        Assert.IsFalse(ParcLayout.Extends(mutated, ParcLayout.Parse(mutated), original, originalLayout));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void RecordListsRewriteSalvageAndAddBlockPreserveLayout()
    {
        var blob = new BlobWriter(0,
            ("Root", [("_list", "Row", 6, 0), ("_tail", "uint16", 0, 2)]),
            ("Row", [("_key", "uint32", 0, 4), ("_level", "uint32", 0, 4), ("_flag", "uint8", 0, 1), ("_tags", "uint32", 3, 4)]),
            ("AddedBlock", [("_value", "uint32", 0, 4)]));
        blob.Block([0b11], () =>
        {
            blob.List(2);
            blob.Object(1, [0b0111], () => blob.U32(10).U32(1).Bytes(9).Bytes(1)); // _tags absent (0x01 marker)
            blob.Object(1, [0b1011], () => blob.U32(20).U32(2).Bytes(0).U32(1).U32(99)); // _flag absent, _tags = [99]
            blob.Bytes(0x34, 0x12);
        });
        byte[] raw = blob.Finish();
        var layout = ParcLayout.Parse(raw);
        var list = ParcReader.Read(raw, layout, layout.Blocks.Single()).Fields.Named("_list");

        // Update row 10 (change _level, remove _flag, add _tags), delete row 20, insert row 30 (with absent _tags).
        var changes = new Dictionary<uint, Dictionary<string, ScalarValue>>
        {
            [10] = new() { ["_level"] = new("uint32", 4, 5), ["_flag"] = ScalarValue.Remove, ["_tags"] = new("uint32", 4, 0, [7, 8]) },
            [20] = ListRow.Delete,
            [30] = new() { ["_key"] = new("uint32", 4, 30), ["_level"] = new("uint32", 4, 3) },
        };
        byte[] edited = RecordLists.Rewrite(raw, layout, size => new byte[size], new ListEdit(list, "Row", "_key", changes));
        var editedLayout = ParcLayout.Parse(edited);
        ParcReader.Validate(edited, editedLayout);
        var editedFields = ParcReader.Read(edited, editedLayout, editedLayout.Blocks.Single()).Fields;
        var rows = editedFields.Named("_list").Elements("Row");
        Assert.AreEqual(2, rows.Length);
        Assert.AreEqual((10ul, 5ul, false), (rows[0].ChildFields.Named("_key").Scalar(edited, "uint32", 4), rows[0].ChildFields.Named("_level").Scalar(edited, "uint32", 4), rows[0].ChildFields.Named("_flag").Present));
        Assert.AreEqual(5 + 8, rows[0].ChildFields.Named("_tags").EndOffset - rows[0].ChildFields.Named("_tags").StartOffset);
        Assert.AreEqual((30ul, 3ul, false), (rows[1].ChildFields.Named("_key").Scalar(edited, "uint32", 4), rows[1].ChildFields.Named("_level").Scalar(edited, "uint32", 4), rows[1].ChildFields.Named("_tags").Present));
        Assert.AreEqual(1, edited[rows[1].ChildFields.Named("_tags").StartOffset], "Inserted row writes the 0x01 marker for its absent array.");
        Assert.AreEqual(0x1234ul, editedFields.Named("_tail").Scalar(edited, "uint16", 2));

        // Salvaging markerless MissionStateData rows fixes DamagedRows to zero while keeping their scalars.
        byte[] damaged = MissionRows();
        var damagedLayout = ParcLayout.Parse(damaged);
        Assert.AreEqual(2, ParcReader.Validate(damaged, damagedLayout).DamagedRows);
        var missionList = ParcReader.Read(damaged, damagedLayout, damagedLayout.Blocks.Single()).Fields.Named("_list");
        byte[] repaired = RecordLists.Rewrite(damaged, damagedLayout, size => new byte[size], new ListEdit(missionList, "MissionStateData", "_key", [],
            (r, _, row) => new()
            {
                ["_key"] = r.AsMemory(row.ChildFields.Named("_key").StartOffset, 4),
                ["_state"] = r.AsMemory(row.ChildFields.Named("_state").StartOffset, 1),
            }));
        var repairedLayout = ParcLayout.Parse(repaired);
        Assert.AreEqual(0, ParcReader.Validate(repaired, repairedLayout).DamagedRows);
        var repairedRows = ParcReader.Read(repaired, repairedLayout, repairedLayout.Blocks.Single()).Fields.Named("_list").Elements("MissionStateData");
        CollectionAssert.AreEqual(new ulong[] { 77, 78, 79 }, repairedRows.Select(r => r.ChildFields.Named("_key").Scalar(repaired, "MissionKey", 4)).ToArray());

        // AddBlock inserts a new block before Root and keeps existing block data intact.
        byte[] withBlock = RecordLists.AddBlock(edited, "AddedBlock", "Root", _ => [1, 0, 1, 0, 0, 0, 0, 42, 0, 0, 0]);
        var withBlockLayout = ParcLayout.Parse(withBlock);
        ParcReader.Validate(withBlock, withBlockLayout);
        CollectionAssert.AreEqual(new[] { "AddedBlock", "Root" }, withBlockLayout.Blocks.Select(b => b.Name).ToArray());
        Assert.AreEqual(42ul, SaveRecords.Read(withBlock, withBlockLayout, "AddedBlock").Fields.Named("_value").Scalar(withBlock, "uint32", 4));
        Assert.AreEqual(0x1234ul, SaveRecords.Read(withBlock, withBlockLayout, "Root").Fields.Named("_tail").Scalar(withBlock, "uint16", 2));
        Assert.ThrowsExactly<InvalidDataException>(() => RecordLists.AddBlock(withBlock, "AddedBlock", "Root", _ => [1, 0, 0, 0, 0, 0, 0]));
        Assert.ThrowsExactly<InvalidDataException>(() => RecordLists.AddBlock(edited, "AddedBlock", "Missing", _ => [1, 0, 0, 0, 0, 0, 0]));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void RecordJsonRoundTripsAllFieldKindsAndRefusesInvalidValues()
    {
        var blob = new BlobWriter(0,
            ("Root", [("_rec", "Record", 4, 0)]),
            ("Record",
            [
                ("_i8", "int8", 0, 1), ("_u16", "uint16", 0, 2), ("_i32", "int32", 0, 4), ("_u64", "uint64", 0, 8),
                ("_f", "float", 0, 4), ("_b", "bool", 0, 1), ("_v", "int2", 0, 8), ("_t", "Transform", 0, 40),
                ("_raw", "Custom12", 0, 12), ("_ascii", "staticstringA", 1, 1), ("_hexPrefix", "staticstringA", 1, 1),
                ("_nonAscii", "staticstringA", 1, 1), ("_arr", "uint32", 3, 4), ("_nested", "Sub", 4, 0),
                ("_ptr", "Sub", 5, 0), ("_list", "Sub", 6, 0), ("_absentArr", "uint32", 3, 4),
            ]),
            ("Sub", [("_n", "uint16", 0, 2)]));
        // Bits 0..15 present, bit 16 (_absentArr) absent.
        byte[] mask = [0xFF, 0xFF, 0x00];
        byte[] raw12 = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
        byte[] hexPrefix = "hex:41"u8.ToArray();
        byte[] nonAscii = [0xEA, 0xB0, 0x80];
        float[] transform = [1f, 1f, 1f, 0f, 0f, 0f, 1f, 2.5f, -3.25f, 4f];
        blob.Block([1], () => blob.Object(1, mask, () =>
        {
            blob.Bytes(unchecked((byte)(sbyte)-5));
            blob.Bytes(0x34, 0x12);
            blob.Bytes(BitConverter.GetBytes(-123456));
            blob.Bytes(BitConverter.GetBytes(0x0102030405060708UL));
            blob.Bytes(BitConverter.GetBytes(1.5f));
            blob.Bytes(1);
            blob.Bytes(BitConverter.GetBytes(-7)).Bytes(BitConverter.GetBytes(9));
            foreach (float f in transform) blob.Bytes(BitConverter.GetBytes(f));
            blob.Bytes(raw12);
            blob.U32(5).Bytes("hello"u8.ToArray());
            blob.U32((uint)hexPrefix.Length).Bytes(hexPrefix);
            blob.U32((uint)nonAscii.Length).Bytes(nonAscii);
            blob.Bytes(0).U32(2).U32(11).U32(22);
            blob.Object(2, [1], () => blob.Bytes(10, 0));
            blob.Bytes(1); blob.Object(2, [1], () => blob.Bytes(20, 0));
            blob.List(1); blob.Object(2, [1], () => blob.Bytes(30, 0));
            blob.Bytes(1); // _absentArr marker
        }));
        byte[] raw = blob.Finish();
        var layout = ParcLayout.Parse(raw);
        ParcReader.Validate(raw, layout);
        var rec = ParcReader.Read(raw, layout, layout.Blocks.Single()).Fields.Named("_rec");

        var json = SaveDocument.ObjectJson(raw, rec, "shop", texts: true);
        var reparsed = (JsonObject)JsonNode.Parse(json.ToJsonString())!;
        Assert.AreEqual("Record", reparsed["$type"]!.GetValue<string>());
        Assert.AreEqual((sbyte)-5, reparsed["_i8"]!.GetValue<sbyte>());
        Assert.AreEqual(true, reparsed["_b"]!.GetValue<bool>());
        Assert.AreEqual("hello", reparsed["_ascii"]!.GetValue<string>());
        Assert.AreEqual("hex:" + Convert.ToHexString(hexPrefix), reparsed["_hexPrefix"]!.GetValue<string>());
        Assert.AreEqual("hex:EAB080", reparsed["_nonAscii"]!.GetValue<string>());
        Assert.AreEqual("hex:" + Convert.ToHexString(raw12), reparsed["_raw"]!.GetValue<string>());
        Assert.AreEqual(10, ((JsonArray)reparsed["_t"]!).Count);
        Assert.IsFalse(reparsed.ContainsKey("_absentArr"));

        // Exact byte-for-byte round-trip after JSON serialization.
        byte[] encoded = SaveDocument.ObjectBytes(layout, reparsed, rec.StartOffset, "shop", texts: true);
        CollectionAssert.AreEqual(raw[rec.StartOffset..rec.EndOffset], encoded);

        // Refusals: texts=false on text/pointer fields, unknown field, overflow, wrong vector length, bad hex.
        Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.ObjectJson(raw, rec, "house", texts: false));
        Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.ObjectBytes(layout, reparsed, rec.StartOffset, "house", texts: false));
        var bad = (JsonObject)reparsed.DeepClone(); bad["_unknown"] = 1;
        Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.ObjectBytes(layout, bad, rec.StartOffset, "shop", texts: true));
        bad = (JsonObject)reparsed.DeepClone(); bad["_i8"] = 500;
        Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.ObjectBytes(layout, bad, rec.StartOffset, "shop", texts: true));
        bad = (JsonObject)reparsed.DeepClone(); bad["_v"] = new JsonArray(1);
        Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.ObjectBytes(layout, bad, rec.StartOffset, "shop", texts: true));
        bad = (JsonObject)reparsed.DeepClone(); bad["_raw"] = "hex:0102";
        Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.ObjectBytes(layout, bad, rec.StartOffset, "shop", texts: true));
        bad = (JsonObject)reparsed.DeepClone(); bad["_ascii"] = "가";
        Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.ObjectBytes(layout, bad, rec.StartOffset, "shop", texts: true));
    }
}
