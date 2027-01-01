using System.Buffers.Binary;
using CDSE.Core.Binary;

namespace CDSE.Core.Characters;

public enum TextureFormat { Rgba8, Bgra8, Bc1, Bc2, Bc3, Bc4, Bc5, Bc7 }

// A texture as the graphics card takes it: every mip in the format of the file, the largest first.
public sealed record GameTexture(TextureFormat Format, int Width, int Height, IReadOnlyList<ReadOnlyMemory<byte>> Mips)
{
    private const int HeaderSize = 128, ExtendedHeaderSize = 148, StoredSizes = 32, PackedMips = 4, BlockSide = 4, MaxSide = 16384;

    // largest: mips with a longer side are left out, without unpacking them.
    // Bytes 32 to 47 of the header hold the stored sizes of the first four mips. One smaller than the mip is an LZ4 block of its own;
    // everything after those four is never compressed.
    public static GameTexture Parse(ReadOnlyMemory<byte> file, int largest = MaxSide)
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
        int first = 0;
        while (first < count - 1 && Math.Max(width, height) >> first > largest && (width >> first + 1) % BlockSide == 0 && (height >> first + 1) % BlockSide == 0) first++;
        var mips = new ReadOnlyMemory<byte>[count - first];
        for (int k = 0; k < count; k++)
        {
            uint stored = packed && k < PackedMips ? U32(data, StoredSizes + k * 4) : 0;
            bool compressed = stored > 0 && stored < sizes[k];
            int length = compressed ? (int)stored : sizes[k];
            if (length > data.Length - at) throw new InvalidDataException("Truncated texture.");
            if (k >= first) mips[k - first] = compressed ? Compression.Decode(data.Slice(at, length), 2, sizes[k]) : file.Slice(at, length);
            at += length;
        }
        if (at != data.Length) throw new InvalidDataException("Texture length mismatch.");
        return new(format, width >> first, height >> first, mips);
    }

    public static int Size(TextureFormat format, int width, int height) => format switch
    {
        TextureFormat.Rgba8 or TextureFormat.Bgra8 => width * height * 4,
        TextureFormat.Bc1 or TextureFormat.Bc4 => (width + 3) / 4 * ((height + 3) / 4) * 8,
        _ => (width + 3) / 4 * ((height + 3) / 4) * 16,
    };

    public const int EnoughForHoles = 512;
    // Whether part of the picture is cut out: clear in places, but neither nearly everywhere nor nearly nowhere.
    public bool HasHoles()
    {
        const double clear = 0.3, fewest = 0.01, most = 0.996;
        if (Format is TextureFormat.Bc4 or TextureFormat.Bc5) return false;
        int mip = 0;
        while (mip < Mips.Count - 1 && Math.Max(Width, Height) >> mip > EnoughForHoles) mip++;
        var (least, mean) = Alpha(Mips[mip].Span, Math.Max(1, Width >> mip), Math.Max(1, Height >> mip));
        return least < clear && mean is > fewest and < most;
    }

    private (double Least, double Mean) Alpha(ReadOnlySpan<byte> data, int width, int height)
    {
        int least = byte.MaxValue;
        long sum = 0;
        void Count(int alpha) { least = Math.Min(least, alpha); sum += alpha; }
        if (Format is TextureFormat.Rgba8 or TextureFormat.Bgra8)
            for (int i = 3; i < data.Length; i += 4) Count(data[i]);
        else
        {
            if (Format is not (TextureFormat.Bc1 or TextureFormat.Bc3)) throw new NotSupportedException($"Transparency of {Format} is unsupported.");
            int block = Format == TextureFormat.Bc1 ? 8 : 16;
            Span<int> alphas = stackalloc int[16];
            for (int y = 0; y < height; y += 4)
                for (int x = 0; x < width; x += 4)
                {
                    BlockAlpha(data[((y / 4 * ((width + 3) / 4) + x / 4) * block)..], alphas);
                    for (int i = 0; i < 16; i++)
                        if (x + i % 4 < width && y + i / 4 < height) Count(alphas[i]);
                }
        }
        return (least / 255.0, sum / 255.0 / ((long)width * height));
    }

    private void BlockAlpha(ReadOnlySpan<byte> block, Span<int> alphas)
    {
        if (Format == TextureFormat.Bc1)
        {
            // With the first colour not above the second, the fourth choice is clear.
            bool clear = BinaryPrimitives.ReadUInt16LittleEndian(block) <= BinaryPrimitives.ReadUInt16LittleEndian(block[2..]);
            uint choices = U32(block, 4);
            for (int i = 0; i < 16; i++) alphas[i] = clear && (choices >> 2 * i & 3) == 3 ? 0 : 255;
            return;
        }
        int a = block[0], b = block[1];
        ulong picks = BinaryPrimitives.ReadUInt64LittleEndian(block) >> 16;
        for (int i = 0; i < 16; i++)
        {
            int pick = (int)(picks >> 3 * i) & 7;
            alphas[i] = pick switch
            {
                0 => a,
                1 => b,
                _ when a > b => ((8 - pick) * a + (pick - 1) * b) / 7,
                6 => 0,
                7 => 255,
                _ => ((6 - pick) * a + (pick - 1) * b) / 5,
            };
        }
    }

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
