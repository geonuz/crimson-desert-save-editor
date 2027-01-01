using System.Numerics;
using CDSE.Core.Characters;
using Vortice.Direct3D11;

namespace CDSE.App.Preview;

// In the order they are drawn. From Lid on they let what lies behind them through.
internal enum Pass { Solid, Cut, Lid, Fine, Fringe }

// Extras: how much the surface bends and how far in front it counts, for every vertex.
internal sealed record DrawnMesh(ID3D11Buffer Vertices, ID3D11Buffer Extras, ID3D11Buffer Indices);

// One part of a model. More: textures of its own kind, from the place MoreAt on. Back: for a surface that is drawn twice.
internal sealed record Drawing(Pass Pass, string Shader, DrawnMesh Mesh, int Start, int Count, ID3D11ShaderResourceView[] Textures, uint MoreAt, ID3D11ShaderResourceView[] More,
    ID3D11Buffer Front, ID3D11Buffer? Back, ID3D11Buffer? Cloth, bool TwoSided, bool Casts);

// Something that is carried at a socket instead of following the bones.
internal sealed record CarriedPiece(int Socket, Matrix4x4 Child, bool OnBack);

// One character in their clothes, on the graphics card.
public sealed class DressedFigure : IDisposable
{
    private readonly List<IDisposable> own = [];
    private readonly Shelf.Hold hold;
    private FigureMotion motion = null!;
    private float headSize, lift;
    private IReadOnlyList<CarriedPiece> carried = [];
    private Matrix4x4[] posed = [];
    private ID3D11Buffer bones = null!;

    internal DressedFigure(Shelf.Hold hold) => this.hold = hold;

    // In metres.
    public float Height { get; internal set; }
    internal IReadOnlyList<Drawing> Drawings { get; set; } = [];
    internal ID3D11ShaderResourceView Bones { get; private set; } = null!;

    internal T Own<T>(T thing) where T : IDisposable
    {
        lock (own) own.Add(thing);
        return thing;
    }

    // lift: how far clothes push out what is carried on the back.
    internal void Pose(PreviewDevice device, FigureMotion motion, float headSize, float lift, IReadOnlyList<CarriedPiece> carried)
    {
        (this.motion, this.headSize, this.lift, this.carried) = (motion, headSize, lift, carried);
        posed = new Matrix4x4[motion.Bones + Math.Max(motion.Sockets.Count, carried.Count)];
        bones = Own(device.Device.CreateBuffer(new BufferDescription((uint)(posed.Length * MatrixSize), BindFlags.ShaderResource, ResourceUsage.Dynamic, CpuAccessFlags.Write, ResourceOptionFlags.BufferStructured, MatrixSize)));
        Bones = Own(device.Device.CreateShaderResourceView(bones));
    }
    private const int MatrixSize = 64;

    internal unsafe void Move(ID3D11DeviceContext context, double seconds)
    {
        motion.At(seconds, headSize, posed.AsSpan(0, motion.Bones + motion.Sockets.Count));
        var push = Vector3.Normalize(Vector3.TransformNormal(motion.BackCarrier.Out, posed[motion.BackCarrier.Bone])) * lift;
        var placed = carried.Select(piece =>
        {
            var place = piece.Child * posed[motion.Bones + piece.Socket];
            if (piece.OnBack) place.Translation += push;
            return place;
        }).ToArray();
        placed.CopyTo(posed, motion.Bones);
        var data = context.Map(bones, 0, MapMode.WriteDiscard);
        posed.CopyTo(new Span<Matrix4x4>((void*)data.DataPointer, posed.Length));
        context.Unmap(bones, 0);
    }

    public void Dispose()
    {
        lock (own)
        {
            foreach (var thing in own) thing.Dispose();
            own.Clear();
        }
        hold.Dispose();
    }
}
