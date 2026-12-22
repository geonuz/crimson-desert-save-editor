using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace CDSE.Core.Binary;

public static class GameChaCha
{
    // ChaCha20 whose 16-byte counter/nonce starts where the game's does, and whose counter carries into the next word,
    // which is why System.Security.Cryptography's fixed layout does not fit.
    public static byte[] Transform(ReadOnlySpan<byte> input, ReadOnlySpan<byte> key, ReadOnlySpan<byte> counterNonce)
    {
        if (key.Length != 32 || counterNonce.Length != 16)
            throw new ArgumentException("ChaCha20 requires a 32-byte key and a 16-byte counter/nonce.");
        const int BlockSize = 64;
        var constants = Vector128.Create(0x61707865u, 0x3320646E, 0x79622D32, 0x6B206574);
        var keyLow = Row(key);
        var keyHigh = Row(key[16..]);
        var counter = Row(counterNonce);
        byte[] output = new byte[input.Length];
        Span<byte> stream = stackalloc byte[BlockSize];
        for (int position = 0; position < input.Length; position += BlockSize)
        {
            var (a, b, c, d) = (constants, keyLow, keyHigh, counter);
            for (int round = 0; round < 10; round++)
            {
                (a, b, c, d) = QuarterRounds(a, b, c, d);
                (b, c, d) = (RotateWords1(b), RotateWords2(c), RotateWords3(d));
                (a, b, c, d) = QuarterRounds(a, b, c, d);
                (b, c, d) = (RotateWords3(b), RotateWords2(c), RotateWords1(d));
            }
            (a + constants).AsByte().CopyTo(stream);
            (b + keyLow).AsByte().CopyTo(stream[16..]);
            (c + keyHigh).AsByte().CopyTo(stream[32..]);
            (d + counter).AsByte().CopyTo(stream[48..]);
            var source = input[position..Math.Min(position + BlockSize, input.Length)];
            var target = output.AsSpan(position, source.Length);
            if (source.Length == BlockSize)
                for (int i = 0; i < BlockSize; i += 16) (Vector128.Create(source.Slice(i, 16)) ^ Vector128.Create<byte>(stream.Slice(i, 16))).CopyTo(target[i..]);
            else
                for (int i = 0; i < source.Length; i++) target[i] = (byte)(source[i] ^ stream[i]);
            counter = Next(counter);
        }
        return output;
    }

    private static Vector128<uint> Row(ReadOnlySpan<byte> bytes) => Vector128.Create(bytes[..16]).AsUInt32();

    private static Vector128<uint> Next(Vector128<uint> counter)
    {
        uint low = counter[0] + 1;
        counter = counter.WithElement(0, low);
        return low == 0 ? counter.WithElement(1, counter[1] + 1) : counter;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (Vector128<uint>, Vector128<uint>, Vector128<uint>, Vector128<uint>) QuarterRounds(Vector128<uint> a, Vector128<uint> b, Vector128<uint> c, Vector128<uint> d)
    {
        a += b; d = RotateBits(d ^ a, 16);
        c += d; b = RotateBits(b ^ c, 12);
        a += b; d = RotateBits(d ^ a, 8);
        c += d; b = RotateBits(b ^ c, 7);
        return (a, b, c, d);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> RotateBits(Vector128<uint> value, int bits) => value << bits | value >>> (32 - bits);

    private static Vector128<uint> RotateWords1(Vector128<uint> row) => Vector128.Shuffle(row, Vector128.Create(1u, 2, 3, 0));
    private static Vector128<uint> RotateWords2(Vector128<uint> row) => Vector128.Shuffle(row, Vector128.Create(2u, 3, 0, 1));
    private static Vector128<uint> RotateWords3(Vector128<uint> row) => Vector128.Shuffle(row, Vector128.Create(3u, 0, 1, 2));
}
