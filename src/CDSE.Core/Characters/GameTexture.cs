using System.Buffers.Binary;
using CDSE.Core.Binary;

namespace CDSE.Core.Characters;

public enum TextureFormat { Rgba8, Bgra8, Bc1, Bc2, Bc3, Bc4, Bc5, Bc7 }

// A texture as the graphics card takes it: every mip in the format of the file, the largest first.
public sealed record GameTexture(TextureFormat Format, int Width, int Height, IReadOnlyList<ReadOnlyMemory<byte>> Mips)
{
    private const int HeaderSize = 128, ExtendedHeaderSize = 148, StoredSizes = 32, PackedMips = 4, MaxSide = 16384;

    // Bytes 32 to 47 of the header hold the stored sizes of the first four mips. One smaller than the mip is an LZ4 block of its own;
    // everything after those four is never compressed.
    public static GameTexture Parse(ReadOnlyMemory<byte> file)
    {
        var data = file.Span;
        if (data.Length < HeaderSize || !data[..4].SequenceEqual("DDS "u8)) throw new InvalidDataException("Not a DDS texture.");
        int height = Side(data, 12), width = Side(data, 16), count = Math.Max(1, ByteReader.ToInt(U32(data, 28)));
        if (count > 1 + int.Log2(Math.Max(width, height))) throw new InvalidDataException("Too many mips.");
        bool extended = data.Slice(84, 4).SequenceEqual("DX10"u8);
        int at = extended ? ExtendedHeaderSize : HeaderSize;
        if (data.Length < at) throw new InvalidDataException("Truncated DX10 header.");
        var format = extended ? Dxgi(U32(data, 128)) : Legacy(data);

        int[] sizes = [.. Enumerable.Range(0, count).Select(k => Size(format, Math.Max(1, width >> k), Math.Max(1, height >> k)))];
        bool packed = data.Length - at < sizes.Sum(s => (long)s);
        var mips = new ReadOnlyMemory<byte>[count];
        for (int k = 0; k < count; k++)
        {
            uint stored = packed && k < PackedMips ? U32(data, StoredSizes + k * 4) : 0;
            bool compressed = stored > 0 && stored < sizes[k];
            int length = compressed ? (int)stored : sizes[k];
            if (length > data.Length - at) throw new InvalidDataException("Truncated texture.");
            mips[k] = compressed ? Compression.Decode(data.Slice(at, length), 2, sizes[k]) : file.Slice(at, length);
            at += length;
        }
        if (at != data.Length) throw new InvalidDataException("Texture length mismatch.");
        return new(format, width, height, mips);
    }

    public static int Size(TextureFormat format, int width, int height) => format switch
    {
        TextureFormat.Rgba8 or TextureFormat.Bgra8 => width * height * 4,
        TextureFormat.Bc1 or TextureFormat.Bc4 => (width + 3) / 4 * ((height + 3) / 4) * 8,
        _ => (width + 3) / 4 * ((height + 3) / 4) * 16,
    };

    private static uint U32(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadUInt32LittleEndian(data[at..]);
    private static int Side(ReadOnlySpan<byte> data, int at) => U32(data, at) is > 0 and <= MaxSide and var side ? (int)side : throw new InvalidDataException("Invalid texture size.");
    private static TextureFormat Dxgi(uint code) => code switch
    {
        28 or 29 => TextureFormat.Rgba8,
        87 or 91 => TextureFormat.Bgra8,
        71 or 72 => TextureFormat.Bc1,
        74 or 75 => TextureFormat.Bc2,
        77 or 78 => TextureFormat.Bc3,
        80 or 81 => TextureFormat.Bc4,
        83 or 84 => TextureFormat.Bc5,
        98 or 99 => TextureFormat.Bc7,
        _ => throw new NotSupportedException($"Texture format {code} is unsupported."),
    };
    private static TextureFormat Legacy(ReadOnlySpan<byte> data)
    {
        var name = data.Slice(84, 4);
        if (name.SequenceEqual("DXT1"u8)) return TextureFormat.Bc1;
        if (name.SequenceEqual("DXT3"u8)) return TextureFormat.Bc2;
        if (name.SequenceEqual("DXT5"u8)) return TextureFormat.Bc3;
        if (name.SequenceEqual("ATI1"u8) || name.SequenceEqual("BC4U"u8)) return TextureFormat.Bc4;
        if (name.SequenceEqual("ATI2"u8) || name.SequenceEqual("BC5U"u8)) return TextureFormat.Bc5;
        // Without a name the channel masks tell the order of 32-bit colours.
        if (U32(data, 84) == 0 && U32(data, 88) == 32) return U32(data, 92) == 0xFF0000 ? TextureFormat.Bgra8 : TextureFormat.Rgba8;
        throw new NotSupportedException($"Texture format {U32(data, 84):X8}, {U32(data, 88)} bits is unsupported.");
    }
}
