using System.Buffers.Binary;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using CDSE.Core.Saves;

namespace CDSE.Tests;

[TestClass]
public sealed class SaveContainerTests
{
    private static byte[] Header(ushort version = 2)
    {
        byte[] header = new byte[128];
        "SAVE"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), version);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(6), 0x80);
        return header;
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

        byte[] zeroExpanded = SaveContainer.Encode(Header(), blob);
        BinaryPrimitives.WriteUInt32LittleEndian(zeroExpanded.AsSpan(0x12), 0);
        Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.Decode(zeroExpanded));

        byte[] zeroPacked = SaveContainer.Encode(Header(), blob);
        BinaryPrimitives.WriteUInt32LittleEndian(zeroPacked.AsSpan(0x16), 0);
        Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.Decode(zeroPacked));

        byte[] hugePacked = SaveContainer.Encode(Header(), blob);
        BinaryPrimitives.WriteUInt32LittleEndian(hugePacked.AsSpan(0x16), (uint)(hugePacked.Length - 127));
        Assert.ThrowsExactly<InvalidDataException>(() => SaveContainer.Decode(hugePacked));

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
        var different = new ParcReaderTests.BlobWriter(0, ("Other", [("_v", "uint32", 0, 4)]));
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
