using System.Numerics;
using System.Runtime.InteropServices;
using CDSE.Core.Binary;

namespace CDSE.Core.Characters;

// A movement (.paa): for some bones, turns and moves on top of the resting pose, at 30 frames a second.
public sealed class CharacterClip
{
    public const int FramesPerSecond = 30;
    private const int FarMoves = 3, NearMoves = 2;
    private readonly Dictionary<uint, Track> tracks;

    private sealed record Track(float[] TurnFrames, Quaternion[] Turns, float[] MoveFrames, Vector3[] Moves);

    public float Seconds { get; }
    private CharacterClip(float seconds, Dictionary<uint, Track> tracks) => (Seconds, this.tracks) = (seconds, tracks);

    public static CharacterClip Parse(ReadOnlySpan<byte> data)
    {
        if (!data.StartsWith("PAR \u0002"u8)) throw new InvalidDataException("Not a clip.");
        var reader = new ByteReader(data);
        reader.Take(16);
        uint flags = reader.U16();
        const int longTags = 0x8000;
        if (reader.U16() is not 0 and var tag) reader.Take(reader.U16() * (tag == longTags ? 2 : 1));
        // Parts that only the game's own playback needs, each with its flag.
        reader.Take(((flags & 0x10) != 0 ? 4 : 0) + ((flags & 1) != 0 ? 40 : 0) + ((flags & 4) != 0 ? 40 : 0) + ((flags & 2) != 0 ? 4 : 0));
        if ((flags & 0x40) != 0) reader.Take(reader.U8());
        float seconds = MemoryMarshal.Read<float>(reader.Take(4));
        if (!(seconds is > 0 and < 3600)) throw new InvalidDataException("Invalid clip length.");
        var kinds = new List<int>();
        if ((flags & 0x100) != 0)
        {
            int count = reader.U16();
            for (int kind = 0; kind < count; kind++) kinds.AddRange(Enumerable.Repeat(kind, reader.U16()));
        }
        else
        {
            int near = reader.U16(), far = reader.U16();
            kinds.AddRange([.. Enumerable.Repeat(NearMoves, near), .. Enumerable.Repeat(FarMoves, far)]);
        }
        reader.Take(4);
        var tracks = new Dictionary<uint, Track>();
        foreach (int kind in kinds)
        {
            if (kind is not (NearMoves or FarMoves)) throw new NotSupportedException("A clip for figures far away.");
            uint bone = reader.U32();
            Keys<NearMove>(ref reader);
            var turns = Keys<Turn>(ref reader);
            var (frames, moves) = kind == FarMoves
                ? Split(Keys<FarMove>(ref reader), k => (k.Frame, k.Value))
                : Split(Keys<NearMove>(ref reader), k => (k.Frame, new Vector3((float)k.X, (float)k.Y, (float)k.Z)));
            var (turnFrames, values) = Split(turns, k => (k.Frame, new Quaternion((float)k.X, (float)k.Y, (float)k.Z, (float)k.W)));
            tracks[bone] = new(turnFrames, Continuous(values), frames, moves);
        }
        if (reader.Remaining != 0) throw new InvalidDataException("Clip length mismatch.");
        return new(seconds, tracks);
    }

    // The same movement with less strength on some bones, by the checksums of their names.
    public CharacterClip Weakened(IReadOnlyDictionary<uint, float> strengths)
    {
        var result = new Dictionary<uint, Track>(tracks);
        foreach (var (bone, strength) in strengths)
            if (tracks.TryGetValue(bone, out var track))
                // The turns are small: a straight blend is close enough.
                result[bone] = track with
                {
                    Turns = Continuous([.. track.Turns.Select(t => Quaternion.Normalize(Quaternion.Lerp(Quaternion.Identity, Quaternion.Normalize(t), strength)))]),
                    Moves = [.. track.Moves.Select(m => m * strength)],
                };
        return new(Seconds, result);
    }

    // Where every bone is, for the whole clip. Bones that the shape of a character sets keep their own place and size, and children do not take over the size of a parent.
    public Matrix4x4[][] Bake(CharacterSkeleton skeleton, IReadOnlyDictionary<uint, Matrix4x4> shape, int framesPerSecond)
    {
        var stage = new Stage(this, skeleton, shape);
        int count = (int)Math.Ceiling(Math.Round((double)Seconds * framesPerSecond, 4));
        return [.. Enumerable.Range(0, count).AsParallel().AsOrdered().Select(i => stage.At(i * (float)FramesPerSecond / framesPerSecond))];
    }

    private sealed class Stage
    {
        private readonly CharacterSkeleton skeleton;
        private readonly Matrix4x4[] local;
        private readonly Vector3[] sizes;
        private readonly Track?[] tracks;

        public Stage(CharacterClip clip, CharacterSkeleton skeleton, IReadOnlyDictionary<uint, Matrix4x4> shape)
        {
            this.skeleton = skeleton;
            int count = skeleton.Names.Count;
            Matrix4x4[] rest = [.. skeleton.Rest];
            sizes = new Vector3[count];
            Array.Fill(sizes, Vector3.One);
            foreach (var (bone, place) in shape)
                if (skeleton.Find(bone) is { } i) (rest[i], sizes[i]) = Unsized(place);
            local = [.. rest.Select((m, i) => skeleton.Parents[i] < 0 ? m : m * Inverse(rest[skeleton.Parents[i]]))];
            tracks = [.. skeleton.Checksums.Select(c => (Place: skeleton.Find(c)!.Value, Track: clip.tracks.GetValueOrDefault(c))).OrderBy(t => t.Place).Select(t => t.Track)];
            if (tracks.Length != count) throw new InvalidDataException("Two bones have the same name.");
        }

        public Matrix4x4[] At(float frame)
        {
            var world = new Matrix4x4[local.Length];
            for (int i = 0; i < world.Length; i++)
            {
                var place = local[i];
                if (tracks[i] is { } track)
                {
                    var key = Matrix4x4.CreateFromQuaternion(track.Turns.Length == 0 ? Quaternion.Identity : Quaternion.Normalize(Between(track.TurnFrames, track.Turns, frame, LerpTurn)));
                    if (track.Moves.Length > 0) key.Translation = Between(track.MoveFrames, track.Moves, frame, Vector3.Lerp);
                    place = key * place;
                }
                world[i] = skeleton.Parents[i] < 0 ? place : place * world[skeleton.Parents[i]];
            }
            for (int i = 0; i < world.Length; i++) world[i] = Matrix4x4.CreateScale(sizes[i]) * world[i];
            return world;
        }

        // The keys are dense, so a straight blend is close enough.
        private static Quaternion LerpTurn(Quaternion a, Quaternion b, float share) => a * (1 - share) + b * share;
        private static T Between<T>(float[] frames, T[] values, float frame, Func<T, T, float, T> blend)
        {
            int after = Array.BinarySearch(frames, frame);
            if (after >= 0) return values[after];
            after = ~after;
            return after == 0 ? values[0] : after == values.Length ? values[^1] : blend(values[after - 1], values[after], (frame - frames[after - 1]) / (frames[after] - frames[after - 1]));
        }
    }

    internal static Matrix4x4 Inverse(Matrix4x4 matrix) => Matrix4x4.Invert(matrix, out var inverse) ? inverse : throw new InvalidDataException("A bone without a size.");
    internal static (Matrix4x4 Place, Vector3 Size) Unsized(Matrix4x4 m)
    {
        var size = new Vector3(new Vector3(m.M11, m.M12, m.M13).Length(), new Vector3(m.M21, m.M22, m.M23).Length(), new Vector3(m.M31, m.M32, m.M33).Length());
        return (Matrix4x4.CreateScale(Vector3.One / size) * m, size);
    }

    // A turn and its opposite are the same; blending needs neighbours on the same side.
    private static Quaternion[] Continuous(Quaternion[] turns)
    {
        if (turns.Length < 2) return turns;
        for (int i = 0; i < turns.Length; i++)
        {
            turns[i] = Quaternion.Normalize(turns[i]);
            if (i > 0 && Quaternion.Dot(turns[i], turns[i - 1]) < 0) turns[i] = -turns[i];
        }
        return turns;
    }

    private static T[] Keys<T>(ref ByteReader reader) where T : struct => MemoryMarshal.Cast<byte, T>(reader.Take(reader.U16() * Marshal.SizeOf<T>())).ToArray();
    private static (float[] Frames, TValue[] Values) Split<T, TValue>(T[] keys, Func<T, (ushort Frame, TValue Value)> read)
    {
        var frames = new float[keys.Length];
        var values = new TValue[keys.Length];
        for (int i = 0; i < keys.Length; i++) (frames[i], values[i]) = read(keys[i]);
        for (int i = 1; i < frames.Length; i++)
            if (frames[i] <= frames[i - 1]) throw new InvalidDataException("Clip keys out of order.");
        return (frames, values);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private readonly record struct NearMove(ushort Frame, Half X, Half Y, Half Z);
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private readonly record struct Turn(ushort Frame, Half X, Half Y, Half Z, Half W);
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private readonly record struct FarMove(ushort Frame, ushort Unknown, Vector3 Value);
}
