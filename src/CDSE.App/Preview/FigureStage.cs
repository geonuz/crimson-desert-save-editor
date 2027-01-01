using System.Numerics;
using System.Runtime.InteropServices;
using CDSE.Core.Characters;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace CDSE.App.Preview;

// The camera, the light and the order things are drawn in.
public sealed unsafe class FigureStage : IDisposable
{
    private const uint ShadowSide = 2048, Samples = 4, StrandSide = 64, StrandDepth = 16, SpreadWidth = 128, SpreadHeight = 48;
    private const uint SunAt = 5, SpreadAt = 6, StrandsAt = 7, SkyAt = 32;
    private const int SkyPlaces = 4;

    // The game's own numbers for the light are not known. These were matched by eye with pictures of it around noon: a high sun, and little light where the figure hides the sky.
    // The light goes around with the camera. Colours as a screen shows them, with their strength.
    private static readonly (Vector3 From, Vector3 To, Vector3 Colour) Key = (new(-2, 5, 2.8f), new(0, 0.9f, 0), Light(0xFFFBF0, 2.6f)), Rim = (new(1.6f, 4.8f, -2.8f), new(0, 1, 0), Light(0xFFFBF0, 7));
    private static readonly Vector3 Sky = Light(0xD5E2FF, 2.2f), Ground = Light(0x7B7772, 2.2f), Glow = new(0.925f), GlowFrom = new(0.05f, 0.65f, 0.75f);
    private const float Exposure = 0.45f, GlowNarrow = 9, SkyHeight = 0.8f;
    private static readonly Vector3 Middle = new(0, 0.95f, 0);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private record struct Scene(Matrix4x4 View, Matrix4x4 Projection, Matrix4x4 Sun, Vector4 KeyDirection, Vector4 KeyColour, Vector4 RimDirection, Vector4 RimColour, Vector4 Up, Vector4 SkyColour, Vector4 GroundColour,
        Vector4 GlowDirection, Vector4 GlowColour, float Exposure, float ShadowSide, float ShadowBias, float ShadowOffset, Four<Matrix4x4> Skies, Four<Vector4> SkyDirections);
    [System.Runtime.CompilerServices.InlineArray(SkyPlaces)] private struct Four<T> { private T first; }

    private readonly PreviewDevice device;
    private readonly List<IDisposable> own = [];
    private readonly Dictionary<string, ID3D11PixelShader> looks = [];
    private readonly ID3D11VertexShader body, cast, floor;
    private readonly ID3D11InputLayout layout;
    private readonly ID3D11SamplerState repeating, smooth, exact;
    private readonly ID3D11RasterizerState front, back, both;
    private readonly ID3D11DepthStencilState written, tested;
    private readonly ID3D11BlendState opaque, covering, over;
    private readonly ID3D11Buffer scene;
    private readonly ID3D11Buffer[] skies = new ID3D11Buffer[SkyPlaces];
    private readonly ID3D11DepthStencilView sunDepth, skyDepth;
    private readonly ID3D11ShaderResourceView sunMap, skyMap, spread, strands;
    private ID3D11Texture2D? picture;
    private ID3D11RenderTargetView? pictureTarget;
    private ID3D11DepthStencilView? pictureDepth;
    private (uint Width, uint Height) size;

    public FigureCamera Camera { get; } = new();
    public Color4 Background { get; set; }

    public FigureStage(PreviewDevice device)
    {
        this.device = device;
        var card = device.Device;
        T Keep<T>(T thing) where T : IDisposable { own.Add(thing); return thing; }
        foreach (string name in (string[])["Garment", "ClothCut", "Skin", "Hair", "HairCut", "Eyes", "LidShade", "CastCut", "FloorShade"]) looks[name] = Keep(card.CreatePixelShader(PreviewDevice.Shader(name)));
        byte[] entry = PreviewDevice.Shader("Body");
        (body, cast, floor) = (Keep(card.CreateVertexShader(entry)), Keep(card.CreateVertexShader(PreviewDevice.Shader("Cast"))), Keep(card.CreateVertexShader(PreviewDevice.Shader("Floor"))));
        uint At(string field) => (uint)Marshal.OffsetOf<WornVertex>(field);
        layout = Keep(card.CreateInputLayout(
        [
            new("POSITION", 0, Format.R32G32B32_Float, At(nameof(WornVertex.Position)), 0), new("NORMAL", 0, Format.R8G8B8A8_SNorm, At(nameof(WornVertex.NormalX)), 0),
            new("TEXCOORD", 0, Format.R32G32_Float, At(nameof(WornVertex.Uv)), 0), new("BLENDINDICES", 0, Format.R16G16B16A16_UInt, At(nameof(WornVertex.Bone0)), 0),
            new("BLENDWEIGHT", 0, Format.R8G8B8A8_UNorm, At(nameof(WornVertex.Weight0)), 0), new("TEXCOORD", 1, Format.R32_Float, 0, 1), new("TEXCOORD", 2, Format.R32_Float, sizeof(float), 1),
        ], entry));
        ID3D11SamplerState Sampler(Filter filter, TextureAddressMode edge) => Keep(card.CreateSamplerState(new SamplerDescription(filter, edge)));
        (repeating, smooth, exact) = (Sampler(Filter.Anisotropic, TextureAddressMode.Wrap), Sampler(Filter.MinMagMipLinear, TextureAddressMode.Clamp), Sampler(Filter.MinMagMipPoint, TextureAddressMode.Clamp));
        ID3D11RasterizerState Raster(CullMode hidden) => Keep(card.CreateRasterizerState(new RasterizerDescription(hidden, FillMode.Solid) { MultisampleEnable = true }));
        (front, back, both) = (Raster(CullMode.Back), Raster(CullMode.Front), Raster(CullMode.None));
        ID3D11DepthStencilState Depth(DepthWriteMask write) => Keep(card.CreateDepthStencilState(new DepthStencilDescription(true, write, ComparisonFunction.LessEqual)));
        (written, tested) = (Depth(DepthWriteMask.All), Depth(DepthWriteMask.Zero));
        opaque = Keep(card.CreateBlendState(new BlendDescription(Blend.One, Blend.Zero)));
        covering = Keep(card.CreateBlendState(new BlendDescription(Blend.One, Blend.Zero) { AlphaToCoverageEnable = true }));
        over = Keep(card.CreateBlendState(new BlendDescription(Blend.SourceAlpha, Blend.InverseSourceAlpha, Blend.One, Blend.InverseSourceAlpha)));
        scene = Keep(card.CreateBuffer(new BufferDescription((uint)sizeof(Scene), BindFlags.ConstantBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write)));

        (ID3D11DepthStencilView, ID3D11ShaderResourceView) Depths()
        {
            using var map = card.CreateTexture2D(new Texture2DDescription(Format.R16_Typeless, ShadowSide, ShadowSide, 1, 1, BindFlags.DepthStencil | BindFlags.ShaderResource));
            return (Keep(card.CreateDepthStencilView(map, new DepthStencilViewDescription(DepthStencilViewDimension.Texture2D, Format.D16_UNorm))),
                Keep(card.CreateShaderResourceView(map, new ShaderResourceViewDescription(map, ShaderResourceViewDimension.Texture2D, Format.R16_UNorm))));
        }
        (sunDepth, sunMap) = Depths();
        (skyDepth, skyMap) = Depths();
        for (int i = 0; i < SkyPlaces; i++) skies[i] = Keep(card.CreateBuffer(new BufferDescription((uint)sizeof(Scene), BindFlags.ConstantBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write)));
        fixed (byte* data = PreviewDevice.Embedded("Strands.table"))
        {
            const uint texel = 4;
            using var table = card.CreateTexture3D(new Texture3DDescription(Format.R16G16_Float, StrandSide, StrandSide, StrandDepth, 1), [new SubresourceData((nint)data, StrandSide * texel, StrandSide * StrandSide * texel)]);
            strands = Keep(card.CreateShaderResourceView(table));
        }
        spread = Keep(Spread());
    }

    private static Vector3 Light(uint screen, float strength)
    {
        static float Linear(uint part) { float s = (part & byte.MaxValue) / (float)byte.MaxValue; return s <= 0.04045f ? s / 12.92f : MathF.Pow((s + 0.055f) / 1.055f, 2.4f); }
        return new Vector3(Linear(screen >> 16), Linear(screen >> 8), Linear(screen)) * strength;
    }

    // How light spreads in skin, worked out once.
    private ID3D11ShaderResourceView Spread()
    {
        using var table = device.Device.CreateTexture2D(new Texture2DDescription(Format.R16G16B16A16_Float, SpreadWidth, SpreadHeight, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget));
        using var target = device.Device.CreateRenderTargetView(table);
        using var whole = device.Device.CreateVertexShader(PreviewDevice.Shader("Whole"));
        using var shader = device.Device.CreatePixelShader(PreviewDevice.Shader("Spread"));
        var context = device.Context;
        lock (context)
        {
            context.OMSetRenderTargets(target);
            context.RSSetViewport(0, 0, SpreadWidth, SpreadHeight);
            context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
            context.VSSetShader(whole);
            context.PSSetShader(shader);
            context.Draw(3, 0);
            context.ClearState();
        }
        return device.Device.CreateShaderResourceView(table);
    }

    // The one who calls holds the lock on the context.
    public void Draw(DressedFigure figure, ID3D11Texture2D into, double seconds)
    {
        var target = into.Description;
        Resize(target.Width, target.Height);
        var context = device.Context;
        context.ClearState();
        figure.Move(context, seconds);
        Light();
        context.VSSetConstantBuffer(0, scene);
        context.PSSetConstantBuffer(0, scene);
        context.VSSetShaderResource(0, figure.Bones);
        context.PSSetSamplers(0, [repeating, smooth, exact]);
        DrawnMesh? mesh = null;
        Bodies(cast);

        context.OMSetDepthStencilState(written);
        Shadows(sunDepth, scene, 0, 0, ShadowSide);
        for (uint i = 0; i < SkyPlaces; i++) Shadows(i == 0 ? skyDepth : null, skies[i], i % 2, i / 2, ShadowSide / 2);
        context.VSSetConstantBuffer(0, scene);

        context.OMSetRenderTargets(pictureTarget!, pictureDepth);
        context.ClearRenderTargetView(pictureTarget!, Background);
        context.ClearDepthStencilView(pictureDepth!, DepthStencilClearFlags.Depth, 1, 0);
        context.RSSetViewport(0, 0, size.Width, size.Height);
        context.PSSetShaderResources(SunAt, [sunMap, spread, strands]);
        context.PSSetShaderResource(SkyAt, skyMap);
        Bodies(body);
        bool stands = false;
        foreach (var drawing in figure.Drawings)
        {
            bool veil = drawing.Pass >= Pass.Lid;
            if (veil && !stands) { Floor(); stands = true; }
            context.PSSetShader(looks[drawing.Shader]);
            context.PSSetShaderResources(1, drawing.Textures);
            if (drawing.More.Length > 0) context.PSSetShaderResources(drawing.MoreAt, drawing.More);
            if (drawing.Cloth is not null) context.PSSetConstantBuffer(2, drawing.Cloth);
            context.OMSetBlendState(veil ? over : drawing.Pass == Pass.Cut ? covering : opaque);
            context.OMSetDepthStencilState(veil ? tested : written);
            if (drawing.Back is not null)
            {
                context.RSSetState(back);
                Draw(drawing, drawing.Back);
            }
            context.RSSetState(drawing.TwoSided && drawing.Back is null ? both : front);
            Draw(drawing, drawing.Front);
        }
        if (!stands) Floor();
        context.ClearState();
        context.ResolveSubresource(into, 0, picture!, 0, target.Format);

        // What the light from one side reaches first. fresh: a map that is begun with it.
        void Shadows(ID3D11DepthStencilView? fresh, ID3D11Buffer from, uint column, uint row, uint side)
        {
            if (fresh is not null)
            {
                context.ClearDepthStencilView(fresh, DepthStencilClearFlags.Depth, 1, 0);
                context.OMSetRenderTargets((ID3D11RenderTargetView)null!, fresh);
            }
            context.RSSetViewport(column * side, row * side, side, side);
            context.VSSetConstantBuffer(0, from);
            foreach (var drawing in figure.Drawings.Where(d => d.Casts))
            {
                // With the back alone a surface does not throw a shadow on itself.
                context.RSSetState(drawing.TwoSided ? both : back);
                bool holes = drawing.Pass == Pass.Cut;
                context.PSSetShader(holes ? looks["CastCut"] : null);
                if (holes) context.PSSetShaderResource(1, drawing.Textures[0]);
                Draw(drawing, drawing.Front);
            }
        }
        void Bodies(ID3D11VertexShader shader)
        {
            context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
            context.IASetInputLayout(layout);
            context.VSSetShader(shader);
        }
        void Draw(Drawing drawing, ID3D11Buffer values)
        {
            if (mesh != drawing.Mesh)
            {
                mesh = drawing.Mesh;
                context.IASetVertexBuffers(0, [mesh.Vertices, mesh.Extras], [(uint)sizeof(WornVertex), (uint)sizeof(Vector2)], [0u, 0u]);
                context.IASetIndexBuffer(mesh.Indices, Format.R32_UInt, 0);
            }
            context.VSSetConstantBuffer(1, values);
            context.PSSetConstantBuffer(1, values);
            context.DrawIndexed((uint)drawing.Count, (uint)drawing.Start, 0);
        }
        // Only the shadow on it can be seen.
        void Floor()
        {
            context.IASetInputLayout(null);
            context.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip);
            context.VSSetShader(floor);
            context.PSSetShader(looks["FloorShade"]);
            context.OMSetBlendState(over);
            context.OMSetDepthStencilState(tested);
            context.RSSetState(both);
            context.Draw(4, 0);
            Bodies(body);
        }
    }

    private void Light()
    {
        var view = Camera.View;
        var around = Matrix4x4.CreateRotationY(Camera.Around);
        Vector4 Towards(Vector3 direction, float w = 0) => new(Vector3.TransformNormal(Vector3.Normalize(direction), view), w);
        // What the sun has to reach: a figure with everything that sticks out of it.
        var sun = Matrix4x4.CreateLookAt(Vector3.Transform(Key.From, around), Key.To, Vector3.UnitY) * Matrix4x4.CreateOrthographicOffCenter(-2.4f, 2.4f, -1.2f, 2.8f, 1, 14);
        Vector4 Lit((Vector3 From, Vector3 To, Vector3 Colour) lamp) => Towards(Vector3.Transform(lamp.From, around) - lamp.To);
        Four<Matrix4x4> places = default;
        Four<Vector4> directions = default;
        for (int i = 0; i < SkyPlaces; i++)
        {
            // The sky stays where it is when the camera turns.
            var place = Vector3.Transform(new(0, MathF.Sin(SkyHeight), MathF.Cos(SkyHeight)), Matrix4x4.CreateRotationY(MathF.Tau * (i + 0.5f) / SkyPlaces));
            places[i] = Matrix4x4.CreateLookAt(Middle + place * 7, Middle, Vector3.UnitY) * Matrix4x4.CreateOrthographic(4.4f, 4.4f, 1, 13);
            directions[i] = Towards(place);
        }
        var values = new Scene(view, Camera.Projection, sun, Lit(Key), new(Key.Colour, 0), Lit(Rim), new(Rim.Colour, 0), Towards(Vector3.UnitY), new(Sky, 0), new(Ground, 0),
            Towards(Vector3.TransformNormal(GlowFrom, around), GlowNarrow), new(Glow, 0), Exposure, ShadowSide, -0.0004f, 0.012f, places, directions);
        Write(scene, values);
        for (int i = 0; i < SkyPlaces; i++) Write(skies[i], values with { Sun = places[i] });

        void Write(ID3D11Buffer into, in Scene what)
        {
            var data = device.Context.Map(into, 0, MapMode.WriteDiscard);
            *(Scene*)data.DataPointer = what;
            device.Context.Unmap(into, 0);
        }
    }

    private void Resize(uint width, uint height)
    {
        if (size == (width, height)) return;
        Free();
        var card = device.Device;
        picture = card.CreateTexture2D(new Texture2DDescription(Format.R8G8B8A8_UNorm, width, height, 1, 1, BindFlags.RenderTarget, sampleCount: Samples));
        pictureTarget = card.CreateRenderTargetView(picture);
        using var depth = card.CreateTexture2D(new Texture2DDescription(Format.D32_Float, width, height, 1, 1, BindFlags.DepthStencil, sampleCount: Samples));
        pictureDepth = card.CreateDepthStencilView(depth);
        size = (width, height);
        Camera.Aspect = (float)width / height;
    }

    private void Free()
    {
        pictureTarget?.Dispose();
        pictureDepth?.Dispose();
        picture?.Dispose();
        (picture, pictureTarget, pictureDepth, size) = (null, null, null, default);
    }

    public void Dispose()
    {
        Free();
        foreach (var thing in own) thing.Dispose();
    }
}
