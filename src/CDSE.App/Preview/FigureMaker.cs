using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using CDSE.Core.Characters;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace CDSE.App.Preview;

// Dresses figures: reads what they wear, lays it over each other and gives every part its textures.
public sealed partial class FigureMaker : IDisposable
{
    private const string Head = "Head", Nude = "Nude", Quiver = "MainWeapon_Quiver", BackSocket = "Spine2_B";
    private const string CutHair = "HairCut";
    // Of hair and of everything else: what is less opaque is a hole.
    private const float HairHoles = 0.35f, Holes = 0.5f;
    // Finer clothes look the same from as near as the camera goes; skin and hair do not.
    private const int FinestCloth = 1024;
    private const float FarthestPress = 0.5f;
    private const uint GroupSize = 64;

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private record struct PartValues(float Scale, float Test, float Side, float Opacity, Vector4 Dye, Vector4 Roots, Vector4 Tips, Vector2 Reach, float Roughness, float Brightness,
        Vector3 Lengths, float Thickness, float Fur, float PoreSize, float PoreStrength, float Lid);
    private const float FrontOnly = 0, Back = 1, BothSides = 2;

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private record struct WearWork(uint Count, uint Shapes, uint Trees, float Reach);
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private record struct Presser(Vector3 Least, uint First, Vector3 Most, uint Unused);

    private sealed record Worn(PlacedPiece Placed, WornModel Model)
    {
        public string Place => Placed.Place;
        public Piece Piece => Placed.Piece;
    }
    private sealed record Wearer(Wardrobe Wardrobe, FigureRequest Request, float Scale, IReadOnlyDictionary<string, FaceValues> Shop, (string? Face, string? Head)? Shadows);

    private readonly PreviewDevice device;
    private readonly Shelf shelf = new();
    private readonly FacePainter painter;
    private readonly ID3D11ComputeShader cutAway, pressIn;
    private readonly ID3D11ShaderResourceView nothing, flat, rough, white;

    // Single hairs, so fine that they are laid over what is behind them.
    [GeneratedRegex("eyelash|eyeline|eyebrow|eyeborw|baby")] private static partial Regex FineHair();
    [GeneratedRegex("^(Item_)?(Hood_)?Hair")] private static partial Regex HairPlace();

    public FigureMaker(PreviewDevice device)
    {
        this.device = device;
        painter = new(device);
        ID3D11ComputeShader Compute(string name) => device.Device.CreateComputeShader(PreviewDevice.Shader(name));
        (cutAway, pressIn) = (Compute("CutAway"), Compute("PressIn"));
        ID3D11ShaderResourceView Pixel(byte r, byte g, byte b, byte a) => device.Load(new(TextureFormat.Rgba8, 1, 1, [new byte[] { r, g, b, a }]), false);
        (nothing, flat, rough, white) = (Pixel(0, 0, 0, 0), Pixel(127, 127, 0, 255), Pixel(0, 255, 0, 0), Pixel(255, 255, 255, 255));
    }

    // How many textures and painted faces are in use.
    public int Shared => shelf.Count;

    public DressedFigure Make(Wardrobe wardrobe, FigureRequest request, CancellationToken stop = default)
    {
        var hold = new Shelf.Hold(shelf);
        var figure = new DressedFigure(hold);
        try
        {
            Dress(figure, hold, wardrobe, request, stop);
            return figure;
        }
        catch (Exception e)
        {
            figure.Dispose();
            if (e is AggregateException { InnerExceptions: [var first, ..] }) ExceptionDispatchInfo.Throw(first);
            throw;
        }
    }

    private void Dress(DressedFigure figure, Shelf.Hold hold, Wardrobe wardrobe, FigureRequest request, CancellationToken stop)
    {
        var character = wardrobe.Figure(request.Character);
        var placed = Dressing.Put(character, request, wardrobe.Items, wardrobe.Rules);
        var motion = Task.Run(() => wardrobe.Motion(request.Character, request.Face), stop);
        Worn[] pieces = [.. placed.AsParallel().AsOrdered().WithCancellation(stop).Select(p => new Worn(p, WornModel.Load(wardrobe.Files, wardrobe.Dyes, p.Piece, character.Build)))];
        var sockets = motion.GetAwaiter().GetResult().Sockets.ToList();
        var carried = new List<CarriedPiece>();
        var seen = new List<(Worn Worn, int Bone)>();
        foreach (var piece in pieces)
        {
            if (!piece.Model.Rigid) seen.Add((piece, -1));
            else if (Dressing.Carried(piece.Placed, character.Carried, OwnSockets(piece, pieces)) is { } place && sockets.IndexOf(place.Socket) is >= 0 and var socket)
            {
                seen.Add((piece, motion.Result.Bones + carried.Count));
                carried.Add(new(socket, place.Child, place.Socket.StartsWith(BackSocket, StringComparison.Ordinal)));
            }
        }
        Worn[] clothes = [.. pieces.Where(p => !p.Model.Rigid)];
        float lift = 0;
        if (carried.Exists(c => c.OnBack) && Array.Find(pieces, p => p.Place == Nude) is { } body)
            lift = Dressing.BackLift(motion.Result.BackCarrier.Place, motion.Result.BackCarrier.Out, body.Model, clothes.Where(OnTheBack).Select(p => p.Model));
        float headSize = MathF.Min(1, pieces.Min(p => character.HeadSizes.GetValueOrDefault((p.Piece.Model, p.Piece.Variant), 1)));
        figure.Pose(device, motion.Result, headSize, lift, carried);
        figure.Height = (Array.Find(clothes, p => p.Place == Head)?.Model ?? clothes[0].Model).Vertices.Max(v => v.Position.Y) * character.Scale;

        var skeleton = wardrobe.Files.Skeleton(character.Build);
        var leads = Dressing.Leads(clothes.Select(p => p.Piece.Tag), wardrobe.Rules);
        float[] shares = wardrobe.Rules.LeadShares(skeleton);
        Vector4[] joints = [.. skeleton.Rest.Select(m => new Vector4(m.Translation, 0))];
        var wearer = new Wearer(wardrobe, request, character.Scale, character.Shop.Values(request.Face), pieces.Where(p => HairPlace().IsMatch(p.Place)).Select(p => wardrobe.Shadows.Of(p.Piece)).FirstOrDefault(s => s is not null));
        var drawings = new ConcurrentBag<Drawing>();
        Parallel.ForEach(seen, new() { CancellationToken = stop }, entry =>
        {
            var (piece, bone) = entry;
            var mesh = bone >= 0 ? Carry(figure, piece.Model, bone) : Lay(figure, piece, clothes, wardrobe.Rules.Presses, leads[piece.Piece.Tag] * character.Scale, shares, joints);
            Parallel.ForEach(piece.Model.Parts, new() { CancellationToken = stop }, part =>
            {
                var drawing = Draw(figure, hold, wearer, piece, part, mesh);
                drawings.Add(drawing);
                // The soft ends of the hair go over what is left once its picture is cut out.
                if (drawing.Shader == CutHair) drawings.Add(drawing with { Pass = Pass.Fringe, Shader = "Hair", Casts = false });
            });
        });
        figure.Drawings = [.. drawings.OrderBy(d => d.Pass)];
    }
    private static bool OnTheBack(Worn piece) => piece.Place.StartsWith("Cloak", StringComparison.Ordinal) || piece.Place.StartsWith("Upperbody", StringComparison.Ordinal);
    // Arrows hang on the quiver.
    private static IReadOnlyDictionary<string, Matrix4x4> OwnSockets(Worn piece, Worn[] pieces)
        => ((piece.Place.StartsWith(Quiver, StringComparison.Ordinal) ? Array.Find(pieces, p => p.Place == Quiver) : null) ?? piece).Model.Sockets;

    // ---- shapes ----
    // Something stiff follows one bone, that of its socket.
    private DrawnMesh Carry(DressedFigure figure, WornModel model, int bone)
    {
        WornVertex[] vertices = [.. model.Vertices];
        foreach (ref var vertex in vertices.AsSpan())
        {
            (vertex.Bone0, vertex.Bone1, vertex.Bone2, vertex.Bone3) = ((ushort)bone, 0, 0, 0);
            (vertex.Weight0, vertex.Weight1, vertex.Weight2, vertex.Weight3) = (byte.MaxValue, 0, 0, 0);
        }
        return Upload(figure, vertices, model.Indices, new Vector2[vertices.Length]);
    }

    private DrawnMesh Lay(DressedFigure figure, Worn piece, Worn[] clothes, IReadOnlyDictionary<string, IReadOnlySet<string>> presses, float lead, float[] shares, Vector4[] joints)
    {
        var model = piece.Model;
        float[]? bends = model.Parts.Any(p => p.Material.Kind == MaterialKind.Skin) ? model.Bends() : null;
        var extras = new Vector2[model.Vertices.Length];
        for (int i = 0; i < extras.Length; i++)
        {
            ref readonly var v = ref model.Vertices[i];
            float share = (shares[v.Bone0] * v.Weight0 + shares[v.Bone1] * v.Weight1 + shares[v.Bone2] * v.Weight2 + shares[v.Bone3] * v.Weight3) / byte.MaxValue;
            extras[i] = new(bends?[i] ?? 0, lead * share);
        }
        var mesh = Upload(figure, model.Vertices, model.Indices, extras);
        Worn[] above = [.. clothes.Where(p => p.Piece.Model != piece.Piece.Model && presses.TryGetValue(p.Piece.Tag, out var pressed) && pressed.Contains(piece.Piece.Tag))];
        Cut(mesh, model, above);
        Press(mesh, piece, above, clothes, joints);
        return mesh;
    }

    // The buffers can be written to by compute shaders.
    private unsafe DrawnMesh Upload(DressedFigure figure, WornVertex[] vertices, uint[] indices, Vector2[] extras)
    {
        ID3D11Buffer Raw<T>(T[] values, BindFlags use) where T : unmanaged
        {
            fixed (T* data = values)
                return figure.Own(device.Device.CreateBuffer(new BufferDescription((uint)(values.Length * sizeof(T)), use | BindFlags.UnorderedAccess, miscFlags: ResourceOptionFlags.BufferAllowRawViews), new SubresourceData((nint)data)));
        }
        return new(Raw(vertices, BindFlags.VertexBuffer), Raw(extras, BindFlags.VertexBuffer), Raw(indices, BindFlags.IndexBuffer));
    }

    // What lies inside the shapes of the clothes above goes.
    private void Cut(DrawnMesh mesh, WornModel model, Worn[] above)
    {
        Vector4[][] shapes = [.. above.SelectMany(p => p.Model.Mesh.Cuts)];
        if (shapes.Length == 0) return;
        var runs = new (uint First, uint Count)[shapes.Length];
        uint first = 0;
        for (int i = 0; i < shapes.Length; first += runs[i++].Count) runs[i] = (first, (uint)shapes[i].Length);
        using ID3D11ShaderResourceView planes = device.Array<Vector4>(shapes.SelectMany(s => s).ToArray()), shapeRuns = device.Array<(uint, uint)>(runs);
        Work(cutAway, mesh, new((uint)model.Indices.Length / 3, (uint)shapes.Length, 0, 0), 0, planes, shapeRuns);
    }

    // The clothes above push in what is below them, as far as the skin lets them.
    private void Press(DrawnMesh mesh, Worn piece, Worn[] above, Worn[] clothes, Vector4[] joints)
    {
        float reach = MathF.Min(piece.Piece.Reach, FarthestPress);
        above = [.. above.Where(p => p.Piece.Reach != 0 && p.Model.Mesh.Press.Length > 0)];
        MeshNode[][] skins = [.. clothes.Where(p => p != piece && p.Place is Head or Nude).SelectMany(p => p.Model.Mesh.Points)];
        if (reach <= 0 || piece.Model.Mesh.Firm || above.Length == 0 || skins.Length == 0) return;
        var trees = new uint[skins.Length + 1];
        trees[0] = (uint)skins.Length;
        for (int i = 1; i < skins.Length; i++) trees[i + 1] = trees[i] + (uint)skins[i - 1].Length;
        var pressers = new Presser[above.Length];
        uint first = 0;
        for (int i = 0; i < above.Length; first += (uint)above[i++].Model.Mesh.Press.Length)
            pressers[i] = new(above[i].Model.Mesh.PressBox.Least, first, above[i].Model.Mesh.PressBox.Most, 0);
        using ID3D11ShaderResourceView points = device.Array<MeshNode>(skins.SelectMany(s => s).ToArray()), starts = device.Array<uint>(trees),
            nodes = device.Array<MeshNode>(above.SelectMany(p => p.Model.Mesh.Press).ToArray()), boxes = device.Array<Presser>(pressers), bones = device.Array<Vector4>(joints);
        Work(pressIn, mesh, new((uint)piece.Model.Vertices.Length, 0, (uint)above.Length, reach), 2, points, starts, nodes, boxes, bones);
    }

    private void Work(ID3D11ComputeShader shader, DrawnMesh mesh, in WearWork work, uint at, params ID3D11ShaderResourceView[] from)
    {
        ID3D11UnorderedAccessView Written(ID3D11Buffer buffer) => device.Device.CreateUnorderedAccessView(buffer, new UnorderedAccessViewDescription(buffer, Format.R32_Typeless, 0, buffer.Description.ByteWidth / sizeof(uint), BufferUnorderedAccessViewFlags.Raw));
        using ID3D11UnorderedAccessView vertices = Written(mesh.Vertices), indices = Written(mesh.Indices);
        using var constants = device.Constants(work);
        lock (device.Context)
        {
            device.Context.CSSetShader(shader);
            device.Context.CSSetConstantBuffer(0, constants);
            device.Context.CSSetShaderResources(at, from);
            device.Context.CSSetUnorderedAccessViews(0, [vertices, indices]);
            device.Context.Dispatch((work.Count + GroupSize - 1) / GroupSize, 1, 1);
            device.Context.ClearState();
        }
    }

    // ---- looks ----
    private Drawing Draw(DressedFigure figure, Shelf.Hold hold, Wearer wearer, Worn piece, WornPart part, DrawnMesh mesh)
    {
        var files = wearer.Wardrobe.Files;
        ID3D11ShaderResourceView? Texture(string? path, bool colour = false) => path is null ? null : hold.Take((path, colour), () => device.Load(files.Texture(path), colour));
        ID3D11ShaderResourceView? Fabric(string? path) => path is null ? null : hold.Take((path, FinestCloth), () => device.Load(files.Texture(path, FinestCloth), false));
        var material = part.Dye is { } layers && piece.Placed.Dyes.Count > 0 ? part.Material.Dyed(layers, piece.Placed.Dyes, wearer.Wardrobe.Dyes.Fabrics) : part.Material;
        var shop = wearer.Shop.GetValueOrDefault(piece.Place);
        var values = new PartValues { Scale = wearer.Scale };
        Drawing Made(Pass pass, string shader, ID3D11ShaderResourceView[] textures, bool twoSided, bool casts = true, uint moreAt = 0, ID3D11ShaderResourceView[]? more = null, ID3D11Buffer? cloth = null)
            => new(pass, shader, mesh, part.Start, part.Count, textures, moreAt, more ?? [], figure.Own(device.Constants(values with { Side = twoSided && pass != Pass.Fine ? BothSides : FrontOnly })),
                pass == Pass.Fine ? figure.Own(device.Constants(values with { Side = Back })) : null, cloth, twoSided, casts);

        switch (material.Kind)
        {
            case MaterialKind.Skin:
                var skin = SkinLook.From(material, piece.Piece.Model, part.Name, shop, wearer.Shadows, files.Contains);
                var painted = skin.Painted ? hold.Take((MaterialKind.Skin, piece.Piece.Model, piece.Piece.Variant, part.Name, wearer.Request.Character, wearer.Request.Face, wearer.Shadows), () => Paint(files, load => painter.Paint(skin, load))) : null;
                (values.PoreSize, values.PoreStrength) = (skin.PoreSize, skin.PoreMask is null ? 0 : skin.PoreStrength);
                return Made(Pass.Solid, "Skin", [painted?.Colour ?? Texture(skin.Colour, true) ?? white, painted?.Normal ?? Texture(skin.Normal) ?? flat, painted?.Surface ?? Texture(skin.Surface) ?? nothing, Texture(skin.PoreMask) ?? nothing],
                    false, moreAt: PoresAt, more: [Texture(skin.PoreNormal) ?? flat, Texture(skin.PoreSurface) ?? rough]);
            case MaterialKind.Eye:
                var eye = EyeLook.From(material, shop, files.Contains);
                var ball = hold.Take((MaterialKind.Eye, piece.Piece.Model, piece.Piece.Variant, part.Name, wearer.Request.Character, wearer.Request.Face), () => Paint(files, load => painter.Paint(eye, load)))!;
                return Made(Pass.Solid, "Eyes", [ball, flat, Texture(eye.Depth) ?? white, nothing], false);
            case MaterialKind.EyeCover:
                var lid = LidLook.From(material, files.Contains);
                values.Lid = lid.Strength;
                return Made(Pass.Lid, "LidShade", [nothing, flat, Texture(lid.Shade) ?? white, nothing], false, casts: false);
            case MaterialKind.Hair:
                var hair = HairLook.From(material, shop, files.Contains);
                bool fine = FineHair().IsMatch(part.Name);
                values = values with
                {
                    Test = fine ? 0 : HairHoles, Opacity = hair.Opacity, Dye = hair.Dye, Roots = hair.Inner, Tips = hair.Tail, Reach = new(hair.InnerReach, hair.TailReach), Roughness = hair.Roughness,
                    Brightness = hair.Brightness, Lengths = hair.Lengths, Thickness = hair.Thickness, Fur = hair.Fur ? 1 : 0,
                };
                return Made(fine ? Pass.Fine : Pass.Cut, fine ? "Hair" : CutHair, [Texture(hair.Colour, true) ?? white, Texture(hair.Flow) ?? flat, Texture(hair.Surface) ?? rough, Texture(hair.Mask) ?? nothing], true, casts: !fine);
            default:
                var cloth = ReferenceEquals(material, part.Material) ? part.Cloth! : ClothMaterial.From(material, files.Contains);
                (values.Test, values.Opacity) = (part.Cut ? Holes : 0, 1);
                return Made(part.Cut ? Pass.Cut : Pass.Solid, part.Cut ? "ClothCut" : "Garment",
                    [Fabric(cloth.Own[0]) ?? nothing, Fabric(cloth.Own[1]) ?? flat, Fabric(cloth.Own[2]) ?? (material.Layered ? nothing : rough), Fabric(cloth.Own[3]) ?? nothing],
                    true, moreAt: TilesAt, more: [.. cloth.Tiles.Select((path, i) => Fabric(path) ?? (i is >= 3 and < 6 or 19 ? flat : nothing))], cloth: figure.Own(device.Constants<float>(cloth.Constants)));
        }
    }
    private const uint PoresAt = 8, TilesAt = 10;

    // The textures that go into a painting are not needed afterwards.
    private T Paint<T>(CharacterFiles files, Func<Func<string, bool, ID3D11ShaderResourceView?>, T> paint)
    {
        using var used = new Shelf.Hold(shelf);
        return paint((path, colour) => used.Take((path, colour), () => files.Contains(path) ? device.Load(files.Texture(path), colour) : null));
    }

    public void Dispose()
    {
        painter.Dispose();
        foreach (IDisposable own in (IDisposable[])[cutAway, pressIn, nothing, flat, rough, white]) own.Dispose();
    }
}
