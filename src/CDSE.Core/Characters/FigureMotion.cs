using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using CDSE.Core.Binary;

namespace CDSE.Core.Characters;

// How a figure stands: matrices that take a vertex from the resting pose to where it is, for row vectors.
public sealed partial class FigureMotion
{
    internal const string Shapes = "character/binary/skeletonvariation/";
    private const string SocketFolder = "character/descriptors/socketbonedata/";
    private const string Head = "Bip01 Head", Neck = "Bip01 Neck", Back = "Bip_Weapon_Attach_In_02", LeftEye = "B_Eyeball_L", RightEye = "B_Eyeball_R";
    // A blink takes a fifth of a second.
    private const int BodyRate = 6, FaceRate = 15;
    private const float EyeShare = 0.8f;
    private static readonly Vector3 Ahead = -Vector3.UnitZ;
    private readonly Matrix4x4[][] body, face;
    private readonly int head;
    private readonly int[] faceBones;
    private readonly Vector3 headPlace;

    // The bones come first, then the sockets.
    public int Bones { get; }
    public IReadOnlyList<string> Sockets { get; }
    // What hangs on the back lies on top of the cloak: the bone it is pushed out from, where that rests, and which way is out.
    public (int Bone, Vector3 Place, Vector3 Out) BackCarrier { get; }

    [GeneratedRegex(">Player_Common<.*?</LookAtConfig>", RegexOptions.Singleline)] private static partial Regex LookRule();

    internal FigureMotion(CharacterFiles files, CharacterSkeleton skeleton, CharacterClip stand, CharacterClip calm, IReadOnlyDictionary<uint, Matrix4x4> shape,
        IReadOnlyDictionary<string, (string Bone, Matrix4x4 Place)> sockets, float headScale)
    {
        int Bone(string name) => Enumerable.Range(0, skeleton.Names.Count).FirstOrDefault(i => skeleton.Names[i] == name, -1) is >= 0 and var i ? i : throw new InvalidDataException($"The skeleton has no {name}.");
        head = Bone(Head);
        Bones = skeleton.Names.Count;
        int[] ofHead = Below(skeleton, head);
        faceBones = ofHead[1..];
        Matrix4x4[] inverse = [.. skeleton.Rest.Select(CharacterClip.Inverse)];
        headPlace = skeleton.Rest[head].Translation;

        var world = stand.Bake(skeleton, shape, BodyRate);
        string rule = LookRule().Match(GameXml.Text(files.Extract("character/descriptors/ikdesciption/lookatikdescription.xml"))).Value;
        LookAhead(world, Bone(Neck), Below(skeleton, Bone(Neck)), Front(rule, Neck), Numbers(rule, Neck + "<.*?_weight[^>]*>([^<]+)")[0]);
        LookAhead(world, head, ofHead, Front(rule, Head), 1);
        foreach (var frame in world) Resize(frame, ofHead, head, headScale);

        // Sockets keep the place of their bone but not its size.
        var hung = sockets.Select(s => (s.Key, Bone: Enumerable.Range(0, Bones).FirstOrDefault(i => skeleton.Names[i] == s.Value.Bone, -1), s.Value.Place)).Where(s => s.Bone >= 0).ToArray();
        Sockets = [.. hung.Select(s => s.Key)];
        body = [.. world.Select(frame => (Matrix4x4[])[.. frame.Select((m, i) => inverse[i] * m), .. hung.Select(s => s.Place * CharacterClip.Unsized(frame[s.Bone]).Place)])];

        // The face plays a clip of its own, relative to the head. The eyes look ahead too while the chin is low.
        var turned = Mean(world.Select(frame => inverse[head] * frame[head]));
        var gaze = Turn(Ahead, Vector3.TransformNormal(Ahead, Matrix4x4.Transpose(turned)), EyeShare);
        int[] eyes = [Bone(LeftEye), Bone(RightEye)];
        face = [.. calm.Bake(skeleton, shape, FaceRate).Select(frame =>
        {
            Resize(frame, ofHead, head, headScale);
            foreach (int eye in eyes) frame[eye] = InPlace(frame[eye], gaze, frame[eye].Translation);
            var still = CharacterClip.Inverse(inverse[head] * frame[head]);
            return faceBones.Select(i => inverse[i] * frame[i] * still).ToArray();
        })];
        var back = skeleton.Rest[Bone(Back)];
        BackCarrier = (Bone(Back), back.Translation, new(back.M31, back.M32, back.M33));
    }

    // At a moment, for every bone and then every socket. headSize: some helmets make the head smaller.
    public void At(double seconds, float headSize, Span<Matrix4x4> matrices)
    {
        Blend(body, seconds * BodyRate, matrices);
        if (headSize != 1) matrices[head] = Matrix4x4.CreateScale(headSize, headPlace) * matrices[head];
        Span<Matrix4x4> own = new Matrix4x4[faceBones.Length];
        Blend(face, seconds * FaceRate, own);
        for (int i = 0; i < own.Length; i++) matrices[faceBones[i]] = own[i] * matrices[head];
    }

    private static void Blend(Matrix4x4[][] frames, double at, Span<Matrix4x4> to)
    {
        at %= frames.Length;
        int before = (int)at, after = (before + 1) % frames.Length;
        for (int i = 0; i < to.Length; i++) to[i] = Matrix4x4.Lerp(frames[before][i], frames[after][i], (float)(at - before));
    }

    // The proportions of a character (.pabc): bones with their places, sizes included.
    internal static Dictionary<uint, Matrix4x4> Shape(byte[] data)
    {
        const int start = 0x10, matrixSize = 64, otherMatrices = 128;
        var reader = new ByteReader(data);
        reader.Take(start);
        var result = new Dictionary<uint, Matrix4x4>();
        for (int left = reader.Count(); left > 0; left--)
        {
            uint bone = reader.U32();
            result[bone] = MemoryMarshal.Read<Matrix4x4>(reader.Take(matrixSize));
            reader.Take(otherMatrices);
        }
        return result;
    }

    // own: a character may carry things in places of their own.
    internal static Dictionary<string, (string Bone, Matrix4x4 Place)> SocketsOf(CharacterFiles files, string common, string? own)
    {
        var result = new Dictionary<string, (string, Matrix4x4)>(StringComparer.Ordinal);
        foreach (string? file in (string?[])[common, own])
            if (file is not null && files.Contains(SocketFolder + file))
                foreach (var (name, place) in CharacterSockets.Parse(files.Extract(SocketFolder + file))) result[name] = place;
        return result;
    }

    private static int[] Below(CharacterSkeleton skeleton, int bone)
    {
        var found = new HashSet<int> { bone };
        for (int i = bone + 1; i < skeleton.Names.Count; i++)
            if (found.Contains(skeleton.Parents[i])) found.Add(i);
        return [.. found.Order()];
    }

    // The clips hold the head down; the game then turns neck and head to what the character looks at, each as far as its weight and with
    // a front of its own. Here they look straight ahead, and the head keeps its small movements around that.
    private static void LookAhead(Matrix4x4[][] world, int bone, int[] below, Vector3 front, float share)
    {
        var turn = Turn(Vector3.TransformNormal(front, Mean(world.Select(frame => frame[bone]))), Ahead, share);
        foreach (var frame in world)
        {
            var around = frame[bone].Translation;
            foreach (int i in below) frame[i] = frame[i] * Matrix4x4.CreateTranslation(-around) * turn * Matrix4x4.CreateTranslation(around);
        }
    }

    private static void Resize(Matrix4x4[] frame, int[] below, int bone, float size)
    {
        var scale = Matrix4x4.CreateScale(size, frame[bone].Translation);
        foreach (int i in below) frame[i] *= scale;
    }

    private static Matrix4x4 InPlace(Matrix4x4 matrix, Matrix4x4 turn, Vector3 place)
    {
        matrix.Translation = Vector3.Zero;
        matrix *= turn;
        matrix.Translation = place;
        return matrix;
    }

    private static Matrix4x4 Mean(IEnumerable<Matrix4x4> matrices)
    {
        var sum = default(Matrix4x4);
        int count = 0;
        foreach (var matrix in matrices) { sum += matrix; count++; }
        return sum * (1f / count);
    }

    // The rotation that takes one direction that share of the way to another.
    private static Matrix4x4 Turn(Vector3 from, Vector3 to, float share)
    {
        var axis = Vector3.Cross(Vector3.Normalize(from), Vector3.Normalize(to));
        float sine = axis.Length();
        return sine < 1e-6f ? Matrix4x4.Identity : Matrix4x4.CreateFromAxisAngle(axis / sine, MathF.Atan2(sine, Vector3.Dot(Vector3.Normalize(from), Vector3.Normalize(to))) * share);
    }

    private static Vector3 Front(string rule, string bone) => Numbers(rule, bone + "<.*?_lookatForward[^>]*>([^<]+)") is [var x, var y, var z] ? new(x, y, z) : throw new InvalidDataException("Invalid look rule.");
    private static float[] Numbers(string rule, string pattern) => Regex.Match(rule, pattern, RegexOptions.Singleline) is { Success: true } m
        ? [.. m.Groups[1].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(w => float.Parse(w, CultureInfo.InvariantCulture))] : throw new InvalidDataException("The look rule is missing.");
}
