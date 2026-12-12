using System.Buffers.Binary;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using CDSE.Core.Saves;

namespace CDSE.Tests;

[TestClass]
public sealed class SaveContainerTests
{
    private static byte[] Header(ushort version = 2) => SyntheticSave.Header(version);

    [TestMethod]
    [TestCategory("Unit")]
    public void InvalidHeadersAreRejectedBeforeAllocatingTheFile()
    {
        using var temp = new TempFolder();
        string path = temp.Named("bad.save");
        byte[] file = SyntheticSave.Encoded();
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x12), uint.MaxValue);
        File.WriteAllBytes(path, file);
        using (var stream = File.OpenWrite(path)) stream.SetLength(8 << 20);

        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.Open(path));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsLessThan(1L << 20, allocated, $"Opening a bad header allocated {allocated} bytes.");
        Assert.IsNull(SaveDocument.ReadGameVersion(path));
        Assert.AreEqual(CheckStatus.Error, SaveCheckup.Run(path, "2.07.01").Single(c => c.Id == "container").Status);
        Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.Repair(path, new HashSet<SaveFix> { SaveFix.Integrity }));
        Assert.AreEqual(1, Directory.GetFiles(temp.Root).Length);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SaveFilesRespectThePackedLimitAndKeepTrailingBytes()
    {
        using var temp = new TempFolder();
        string path = temp.Named("slot.save");
        byte[] file = SyntheticSave.Encoded();
        int max = SaveContainer.MaxFileSize;
        Assert.IsGreaterThan(SaveContainer.MaxExpanded + 128, max);
        foreach (ushort version in new ushort[] { 1, 2 })
        {
            BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(4), version);
            var header = SaveContainer.CheckHeader(file, max);
            Assert.AreEqual(version, header.Version);
            Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.CheckHeader(file, max + 1L));
            File.WriteAllBytes(path, [.. file, 1, 2, 3]);
            CollectionAssert.AreEqual(File.ReadAllBytes(path), SaveContainer.ReadFile(path));
        }
        SaveContainer.Check(path);
        using (var stream = File.OpenWrite(path)) stream.SetLength(max + 1L);
        Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.Check(path));
        foreach (int length in new[] { 0, 127, 143, file.Length - 1 })
        {
            File.WriteAllBytes(path, file[..length]);
            Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.ReadFile(path));
        }
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void EncodeDecodeAndCheckRoundTripV2Save()
    {
        byte[] blob = ParcReaderTests.Sample();
        byte[] first = SaveContainer.Encode(Header(), blob);
        byte[] second = SaveContainer.Encode(Header(), blob);
        Assert.IsFalse(first.AsSpan(0x1a, 16).SequenceEqual(second.AsSpan(0x1a, 16)), "Each encode uses a fresh nonce.");

        var decoded = SaveContainer.Decode(first);
        Assert.AreEqual((ushort)2, decoded.Version);
        CollectionAssert.AreEqual(blob, decoded.Blob);
        CollectionAssert.AreEqual(blob, SaveContainer.Decode(second).Blob);

        using var temp = new TempFolder();
        string path = temp.Named("valid.save");
        File.WriteAllBytes(path, first);
        CollectionAssert.AreEqual(blob, SaveContainer.Check(path).Blob);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void TamperedContainerIsRefusedAndResealRestoresSignature()
    {
        byte[] blob = ParcReaderTests.Sample();
        byte[] encoded = SaveContainer.Encode(Header(), blob);

        // Flipping a byte in the HMAC fails verification, but the inner PARC payload is still readable for Reseal.
        byte[] badMac = (byte[])encoded.Clone();
        badMac[0x2a] ^= 0xFF;
        Assert.IsFalse(SaveContainer.Open(badMac).SignedBy(badMac));
        Assert.AreEqual(SaveContainer.BadSignature, Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.Decode(badMac)).Message);

        // Flipping a byte in the encrypted payload also fails HMAC verification.
        byte[] badPayload = (byte[])encoded.Clone();
        badPayload[128] ^= 0x01;
        Assert.AreEqual(SaveContainer.BadSignature, Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.Decode(badPayload)).Message);

        using var temp = new TempFolder();
        string resealed = temp.Named("resealed.save");
        SaveContainer.Reseal(badMac, resealed);
        CollectionAssert.AreEqual(blob, SaveContainer.Check(resealed).Blob);

        // Reseal refuses a container whose inner bytes are not a valid PARC stream.
        byte[] garbage = SaveContainer.Encode(Header(), Enumerable.Range(0, 64).Select(i => (byte)(i * 37 + 1)).ToArray());
        garbage[0x2a] ^= 0xFF;
        string rejected = temp.Named("rejected.save");
        Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.Reseal(garbage, rejected));
        Assert.IsFalse(File.Exists(rejected));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void UnsupportedVersionsAndMalformedContainersAreRefused()
    {
        byte[] blob = ParcReaderTests.Sample();
        Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.Decode(new byte[143]));

        byte[] badMagic = SaveContainer.Encode(Header(), blob);
        badMagic[0] = (byte)'X';
        Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.Decode(badMagic));

        // All lengths must be rejected before checking the now stale signature.
        var header = SaveContainer.Encode(Header(), blob);
        foreach (var (offset, value) in new (int, uint)[]
        {
            (0x12, 0), (0x12, SaveContainer.MaxExpanded + 1u), (0x12, uint.MaxValue),
            (0x16, 0), (0x16, (uint)header.Length - 127), (0x16, uint.MaxValue)
        })
        {
            byte[] file = header.ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(offset), value);
            Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.Open(file), $"{offset:X}: {value}");
        }
        Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.Encode(new byte[0x10], blob));
        Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.Encode(Header(), new byte[SaveContainer.MaxExpanded + 1]));

        // Version 1 key exists for decoding old saves, but Encode only writes version 2; version 3 is unknown.
        Assert.AreEqual(32, SaveContainer.DeriveKey(1).Length);
        Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.Encode(Header(1), blob));
        Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.DeriveKey(3));
        byte[] v3 = SaveContainer.Encode(Header(), blob);
        BinaryPrimitives.WriteUInt16LittleEndian(v3.AsSpan(4), 3);
        Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.Decode(v3));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void WriteVerifiesOutputEnforcesSchemaExtensionAndRefusesOverwrite()
    {
        byte[] blob = ParcReaderTests.Sample();
        byte[] source = SaveContainer.Encode(Header(), blob);
        using var temp = new TempFolder();

        string same = temp.Named("same.save");
        byte[] written = SaveContainer.Write(source, blob, same);
        CollectionAssert.AreEqual(blob, SaveContainer.Decode(written).Blob);
        CollectionAssert.AreEqual(blob, SaveContainer.Check(same).Blob);
        Assert.ThrowsExactly<IOException>(() => SaveContainer.Write(source, blob, same), "Write never overwrites an existing file.");

        // Appending new types (as house import does) is allowed by Write's schema guard.
        byte[] grown = RecordLists.AddTypes(blob, [new ParcType("AppendedType", [new("_k", "uint32", 0, 4, 0, 0)])]);
        string extended = temp.Named("extended.save");
        SaveContainer.Write(source, grown, extended);
        CollectionAssert.AreEqual(grown, SaveContainer.Check(extended).Blob);

        // A save with a different schema is refused and leaves no output file behind.
        var different = new BlobWriter(0, ("Other", [("_v", "uint32", 0, 4)]));
        byte[] otherBlob = different.Block([1], () => different.U32(1)).Finish();
        string refused = temp.Named("refused.save");
        Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.Write(source, otherBlob, refused));
        Assert.IsFalse(File.Exists(refused));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SaveCheckupCascadesFailuresAndFlagsResealableIntegrity()
    {
        using var temp = new TempFolder();
        static Dictionary<string, SaveCheck> ById(SaveCheck[] checks) => checks.ToDictionary(c => c.Id);

        // Non-SAVE file fails container and marks every subsequent check NotRun.
        string badFile = temp.Named("not_a_save.save");
        File.WriteAllBytes(badFile, new byte[64]);
        var bad = ById(SaveCheckup.Run(badFile, "2.06.01"));
        Assert.AreEqual(CheckStatus.Error, bad["container"].Status);
        Assert.IsTrue(bad.Where(p => p.Key != "container").All(p => p.Value.Status == CheckStatus.NotRun));

        // Tampered HMAC over a valid PARC stream reports Integrity error with SaveFix.Integrity.
        byte[] valid = SaveContainer.Encode(Header(), ParcReaderTests.Sample());
        byte[] badMac = (byte[])valid.Clone();
        badMac[0x2a] ^= 0xFF;
        string resealable = temp.Named("resealable.save");
        File.WriteAllBytes(resealable, badMac);
        var resealChecks = ById(SaveCheckup.Run(resealable, "2.06.01"));
        Assert.AreEqual((CheckStatus.Error, SaveFix.Integrity), (resealChecks["integrity"].Status, resealChecks["integrity"].Fix));
        Assert.AreEqual((CheckStatus.Ok, CheckStatus.Ok, CheckStatus.Ok, CheckStatus.Ok),
            (resealChecks["schema"].Status, resealChecks["blocks"].Status, resealChecks["pointers"].Status, resealChecks["mission_rows"].Status));

        // Tampered HMAC over unreadable inner bytes refuses SaveFix.Integrity so damage is never sealed in.
        byte[] garbage = SaveContainer.Encode(Header(), Enumerable.Range(0, 64).Select(i => (byte)(i * 37 + 1)).ToArray());
        garbage[0x2a] ^= 0xFF;
        string unresealable = temp.Named("unresealable.save");
        File.WriteAllBytes(unresealable, garbage);
        var garbageChecks = ById(SaveCheckup.Run(unresealable, "2.06.01"));
        Assert.AreEqual((CheckStatus.Error, SaveFix.None), (garbageChecks["integrity"].Status, garbageChecks["integrity"].Fix));
        Assert.AreEqual(CheckStatus.Error, garbageChecks["schema"].Status);
        Assert.AreEqual(CheckStatus.NotRun, garbageChecks["blocks"].Status);
    }
}
