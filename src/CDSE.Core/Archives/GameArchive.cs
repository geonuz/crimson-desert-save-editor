using System.Buffers.Binary;
using System.Text;
using CDSE.Core.Binary;

namespace CDSE.Core.Archives;

public sealed class GameArchive
{
    private readonly string directory;
    public string Root => directory;
    public PamtIndex Index { get; }
    // keep: which files to index, by folder and extension; a character group lists hundreds of thousands.
    // keepPath: the same by path, for what is left; slower, as it needs the names.
    public GameArchive(string groupDirectory, Func<string, string, bool>? keep = null, Func<string, bool>? keepPath = null)
    {
        directory = Path.GetFullPath(groupDirectory);
        Index = PamtIndex.Parse(File.ReadAllBytes(Path.Combine(directory, "0.pamt")), keep, keepPath);
    }

    public byte[] Extract(string virtualPath)
    {
        var (entry, data) = ReadStored(virtualPath);
        if (entry.Compression == 0)
        {
            if (data.Length != entry.UncompressedSize) throw new InvalidDataException("Uncompressed length mismatch.");
            return data;
        }
        if (entry.Compression == 1)
        {
            if (entry.Crypto != 0) throw new NotSupportedException("Encrypted partial textures are unsupported.");
            return RestorePartialDds(data, ByteReader.ToInt(entry.UncompressedSize));
        }
        return Compression.Decode(data, entry.Compression, ByteReader.ToInt(entry.UncompressedSize));
    }

    // Decrypted, but as compressed as the archive has it: textures and models are compressed in parts of their own.
    public (ArchiveEntry Entry, byte[] Data) ReadStored(string virtualPath)
    {
        if (!Index.Entries.TryGetValue(virtualPath, out var entry))
            throw new FileNotFoundException("Archive entry not found.", virtualPath);
        using var stream = File.OpenRead(Path.Combine(directory, $"{entry.ChunkId}.paz"));
        if ((ulong)entry.Offset + entry.CompressedSize > (ulong)stream.Length)
            throw new InvalidDataException("Archive entry exceeds physical chunk size.");
        stream.Position = entry.Offset;
        byte[] data = new byte[ByteReader.ToInt(entry.CompressedSize)];
        stream.ReadExactly(data);
        if (entry.Crypto == 3) data = Decrypt(data, Index.EncryptionInfo, virtualPath);
        else if (entry.Crypto != 0) throw new NotSupportedException($"Archive crypto {entry.Crypto} is unsupported.");
        return (entry, data);
    }

    public static byte[] Decrypt(ReadOnlySpan<byte> data, ReadOnlySpan<byte> encryptionInfo, string path)
    {
        if (encryptionInfo.Length != 3) throw new ArgumentException("Archive encryption info must have three bytes.");
        string name = path[(path.LastIndexOf('/') + 1)..];
        uint checksum = GameChecksum.Calculate(Encoding.UTF8.GetBytes(name));
        Span<byte> nonce = stackalloc byte[16];
        for (int i = 0; i < 4; i++) BinaryPrimitives.WriteUInt32LittleEndian(nonce[(i * 4)..], checksum);
        byte[] key = Convert.FromHexString("0E0F0C0D040506070203000108090A0B000102030405060708090A0B0C0D0E0F");
        byte salt = (byte)(encryptionInfo[0] ^ encryptionInfo[1] ^ encryptionInfo[2]);
        for (int i = 0; i < key.Length; i++) key[i] ^= (byte)(nonce[i % 16] ^ salt);
        return GameChaCha.Transform(data, key, nonce);
    }

    public static byte[] RestorePartialDds(ReadOnlySpan<byte> data, int expanded)
    {
        if (data.Length < 128 || !data[..4].SequenceEqual("DDS "u8))
            throw new InvalidDataException("Partial texture is not a complete DDS header.");
        int headerSize = data.Slice(84, 4).SequenceEqual("DX10"u8) ? 148 : 128;
        if (data.Length < headerSize) throw new InvalidDataException("Truncated DX10 header.");
        if (expanded < headerSize) throw new InvalidDataException("Partial DDS length mismatch.");
        if (data.Length == expanded) return data.ToArray();
        int packed = ByteReader.ToInt(BinaryPrimitives.ReadUInt32LittleEndian(data[32..]));
        int unpacked = ByteReader.ToInt(BinaryPrimitives.ReadUInt32LittleEndian(data[36..]));
        if (packed != data.Length - headerSize || unpacked != expanded - headerSize)
            throw new InvalidDataException("Partial DDS length mismatch.");
        byte[] output = new byte[expanded];
        data[..headerSize].CopyTo(output);
        Compression.Decode(data[headerSize..], packed == unpacked ? 0 : 2, output.AsSpan(headerSize));
        return output;
    }
}
