using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.InteropServices;
using CDSE.Core.Characters;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace CDSE.App.Preview;

// Normal: null when nothing on the skin has bumps of its own.
public sealed record PaintedSkin(ID3D11ShaderResourceView Colour, ID3D11ShaderResourceView Surface, ID3D11ShaderResourceView? Normal) : IDisposable
{
    public void Dispose() { Colour.Dispose(); Surface.Dispose(); Normal?.Dispose(); }
}

// Paints what the barbershop did onto the textures of the game, once: a sheet of skin takes many layers, too many for every frame.
public sealed class FacePainter : IDisposable
{
    private const uint EyeSide = 512, LargestFace = 2048, LargestOther = 1024;

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private record struct Layer(Vector4 Colour, Vector2 Size, Vector2 Shift, float Turn, float Opacity, float Roughness, float Brightness, float Softness);

    private readonly PreviewDevice device;
    private readonly ID3D11VertexShader cover;
    private readonly Dictionary<string, ID3D11PixelShader> shaders;
    private readonly ID3D11SamplerState smooth, bordered;
    private readonly ID3D11RasterizerState flat;
    private readonly ID3D11ShaderResourceView white, grey, black, level;

    public FacePainter(PreviewDevice device)
    {
        this.device = device;
        cover = device.Device.CreateVertexShader(PreviewDevice.Shader("Whole"));
        shaders = ((string[])["Start", "Base", "Drawing", "Ink", "Makeup", "Lips", "Finish", "Relief", "Bumps", "Eye"]).ToDictionary(n => n, n => device.Device.CreatePixelShader(PreviewDevice.Shader(n)));
        ID3D11SamplerState Sampler(TextureAddressMode edge) => device.Device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, edge) { BorderColor = default });
        (smooth, bordered) = (Sampler(TextureAddressMode.Clamp), Sampler(TextureAddressMode.Border));
        flat = device.Device.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid));
        ID3D11ShaderResourceView Pixel(byte r, byte g, byte b) => device.Load(new(TextureFormat.Rgba8, 1, 1, [new byte[] { r, g, b, 255 }]), false);
        (white, grey, black, level) = (Pixel(255, 255, 255), Pixel(128, 128, 128), Pixel(0, 0, 0), Pixel(128, 128, 255));
    }

    // textures: by path and whether it is a colour; null when the game has no such texture. The caller owns them.
    public PaintedSkin Paint(SkinLook look, Func<string, bool, ID3D11ShaderResourceView?> textures)
    {
        var skin = Texture(textures, look.Colour, true, grey);
        uint side = Math.Min(look.Place == SkinPlace.Face ? LargestFace : LargestOther, Side(skin));
        using var sheet = new Canvas(device, side, Format.R8G8B8A8_UNorm_SRgb, Format.R8G8B8A8_UNorm);
        Canvas? normal = null;
        try
        {
            Draw("Start", sheet, default, skin, Texture(textures, look.Surface, false, black));
            foreach (var layer in look.Layers.Where(l => l.InSkin)) Lay(layer);
            Draw("Base", sheet, new Layer { Colour = look.Tint, Roughness = look.Roughness, Softness = look.Softness });
            foreach (var layer in look.Layers.Where(l => !l.InSkin)) Lay(layer);
            Draw("Finish", sheet, new Layer { Brightness = look.Brightness }, Texture(textures, look.Shadow, false, white));
            var painted = sheet.Finish(device.Context);
            return new(painted[0], painted[1], normal?.Finish(device.Context)[0]);
        }
        finally { normal?.Dispose(); }

        void Lay(SkinLayer layer)
        {
            var values = new Layer(layer.Colour, layer.Size, layer.Shift, layer.Turn, layer.Opacity, layer.Roughness, 0, 0);
            var picture = Texture(textures, layer.Picture.Colour, !layer.Makeup, null);
            if (picture is null) return;
            Draw(layer switch { { Wet: true } => "Lips", { Makeup: true } => "Makeup", { Ink: true } => "Ink", _ => "Drawing" }, sheet, values, picture);
            if (layer.Makeup || layer.Picture.Normal is null || Texture(textures, layer.Picture.Normal, false, null) is not { } bumps) return;
            if (normal is null)
            {
                normal = new(device, side, Format.R8G8_UNorm);
                Draw("Relief", normal, default, Texture(textures, look.Normal, false, level));
            }
            Draw("Bumps", normal, values, bumps, picture);
        }
    }

    public ID3D11ShaderResourceView Paint(EyeLook look, Func<string, bool, ID3D11ShaderResourceView?> textures)
    {
        using var canvas = new Canvas(device, EyeSide, Format.R8G8B8A8_UNorm_SRgb);
        Draw("Eye", canvas, new Layer { Colour = look.PupilColour, Size = new(look.IrisSize, look.PupilSize), Opacity = look.Contrast, Brightness = look.Brightness },
            Texture(textures, look.Iris, true, null), Texture(textures, look.Pupil, false, null), Texture(textures, look.Ball, true, white));
        return canvas.Finish(device.Context)[0];
    }

    [return: NotNullIfNotNull(nameof(otherwise))]
    private static ID3D11ShaderResourceView? Texture(Func<string, bool, ID3D11ShaderResourceView?> textures, string? path, bool colour, ID3D11ShaderResourceView? otherwise) => path is null ? otherwise : textures(path, colour) ?? otherwise;
    private static uint Side(ID3D11ShaderResourceView view)
    {
        using var resource = view.Resource;
        using var texture = resource.QueryInterface<ID3D11Texture2D>();
        return Math.Max(texture.Description.Width, texture.Description.Height);
    }

    // before: what is there already; null for what the canvas has.
    private void Draw(string shader, Canvas canvas, in Layer layer, ID3D11ShaderResourceView? picture = null, ID3D11ShaderResourceView? other = null, ID3D11ShaderResourceView? before = null)
    {
        var context = device.Context;
        using var constants = device.Constants(layer);
        canvas.Turn();
        lock (context)
        {
            context.OMSetRenderTargets(canvas.Targets);
            context.RSSetViewport(0, 0, canvas.Side, canvas.Side);
            context.RSSetState(flat);
            context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
            context.VSSetShader(cover);
            context.PSSetShader(shaders[shader]);
            context.PSSetConstantBuffer(0, constants);
            context.PSSetSamplers(0, [smooth, bordered]);
            context.PSSetShaderResources(0, [before ?? canvas.Before[0], canvas.Before.ElementAtOrDefault(1)!, picture!, other!]);
            context.Draw(3, 0);
            context.ClearState();
        }
    }

    // Two sets of sheets that take turns, since a shader cannot read what it writes on.
    private sealed class Canvas : IDisposable
    {
        private readonly ID3D11Texture2D[][] sheets;
        private readonly ID3D11RenderTargetView[][] targets;
        private readonly ID3D11ShaderResourceView[][] views;
        private int current;
        private bool finished;

        public Canvas(PreviewDevice on, uint side, params Format[] formats)
        {
            const long mostOfPixel = 4;
            var device = on.Device;
            Side = side;
            on.Sending(2 * formats.Length * side * side * mostOfPixel);
            sheets = [Set(), Set()];
            targets = [.. sheets.Select(set => set.Select(s => device.CreateRenderTargetView(s, new RenderTargetViewDescription(s, RenderTargetViewDimension.Texture2D, mipSlice: 0))).ToArray())];
            views = [.. sheets.Select(set => set.Select(s => device.CreateShaderResourceView(s)).ToArray())];
            ID3D11Texture2D[] Set() => [.. formats.Select(f => device.CreateTexture2D(new Texture2DDescription(f, side, side, 1, 0, BindFlags.ShaderResource | BindFlags.RenderTarget, miscFlags: ResourceOptionFlags.GenerateMips)))];
        }

        public uint Side { get; }
        public ID3D11RenderTargetView[] Targets => targets[current];
        public ID3D11ShaderResourceView[] Before => views[1 - current];
        public void Turn() => current = 1 - current;

        // What was painted, for the caller to keep.
        public ID3D11ShaderResourceView[] Finish(ID3D11DeviceContext context)
        {
            finished = true;
            lock (context) foreach (var view in views[current]) context.GenerateMips(view);
            return views[current];
        }

        public void Dispose()
        {
            foreach (var view in views.Where((_, i) => !finished || i != current).SelectMany(v => v)) view.Dispose();
            foreach (var target in targets.SelectMany(t => t)) target.Dispose();
            foreach (var sheet in sheets.SelectMany(s => s)) sheet.Dispose();
        }
    }

    public void Dispose()
    {
        foreach (var shader in shaders.Values) shader.Dispose();
        foreach (IDisposable own in (IDisposable[])[cover, smooth, bordered, flat, white, grey, black, level]) own.Dispose();
    }
}
