using System.Buffers.Binary;
using System.Text;

namespace CDSE.Core.Binary;

internal ref struct ByteReader(ReadOnlySpan<byte> data)
{
    private readonly ReadOnlySpan<byte> data = data;
    public int Position { get; private set; }
    public int Remaining => data.Length - Position;
    public ReadOnlySpan<byte> Take(int count)
    {
        if (count < 0 || count > Remaining) throw new InvalidDataException("Truncated binary record.");
        var value = data.Slice(Position, count);
        Position += count;
        return value;
    }
    public byte U8() => Take(1)[0];
    public ushort U16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
    public uint U32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
    public int Count() => ToInt(U32());
    public string String() => Utf8(Take(Count())).TrimEnd('\0');

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    /// <summary>A length or offset read from a file, which must fit an int.</summary>
    public static int ToInt(uint value) => value <= int.MaxValue ? (int)value : throw new InvalidDataException("Binary length out of range.");
    /// <summary>Text read from a file, which must be valid UTF-8.</summary>
    public static string Utf8(ReadOnlySpan<byte> bytes)
    {
        try { return StrictUtf8.GetString(bytes); }
        catch (DecoderFallbackException e) { throw new InvalidDataException("Invalid UTF-8 text.", e); }
    }
}
