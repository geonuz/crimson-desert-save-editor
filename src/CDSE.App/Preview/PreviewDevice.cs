using System.IO;
using CDSE.Core.Characters;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace CDSE.App.Preview;

// The graphics card. Textures can be made on any thread, everything else on one at a time.
public sealed unsafe class PreviewDevice : IDisposable
{
    public ID3D11Device Device { get; }
    public ID3D11DeviceContext Context { get; }

    // software: without a graphics card, as slowly as that goes.
    public PreviewDevice(bool software = false)
    {
        D3D11.D3D11CreateDevice(null, software ? DriverType.Warp : DriverType.Hardware, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0], out ID3D11Device? device, out ID3D11DeviceContext? context).CheckError();
        (Device, Context) = (device!, context!);
    }

    // srgb: for colours, so that they are read as light.
    public ID3D11ShaderResourceView Load(GameTexture texture, bool srgb)
    {
        var format = (texture.Format, srgb) switch
        {
            (TextureFormat.Rgba8, false) => Format.R8G8B8A8_UNorm,
            (TextureFormat.Rgba8, true) => Format.R8G8B8A8_UNorm_SRgb,
            (TextureFormat.Bgra8, false) => Format.B8G8R8A8_UNorm,
            (TextureFormat.Bgra8, true) => Format.B8G8R8A8_UNorm_SRgb,
            (TextureFormat.Bc1, false) => Format.BC1_UNorm,
            (TextureFormat.Bc1, true) => Format.BC1_UNorm_SRgb,
            (TextureFormat.Bc2, false) => Format.BC2_UNorm,
            (TextureFormat.Bc2, true) => Format.BC2_UNorm_SRgb,
            (TextureFormat.Bc3, false) => Format.BC3_UNorm,
            (TextureFormat.Bc3, true) => Format.BC3_UNorm_SRgb,
            (TextureFormat.Bc4, _) => Format.BC4_UNorm,
            (TextureFormat.Bc5, _) => Format.BC5_UNorm,
            (TextureFormat.Bc7, false) => Format.BC7_UNorm,
            (TextureFormat.Bc7, true) => Format.BC7_UNorm_SRgb,
            _ => throw new NotSupportedException($"{texture.Format} is unsupported."),
        };
        // A row is one of pixels, or of blocks.
        int unit = texture.Format is TextureFormat.Rgba8 or TextureFormat.Bgra8 ? 1 : 4;
        if (texture.Width % unit != 0 || texture.Height % unit != 0) throw new InvalidDataException("Invalid texture size.");
        var pins = texture.Mips.Select(m => m.Pin()).ToArray();
        try
        {
            var mips = pins.Select((pin, k) => new SubresourceData((nint)pin.Pointer, (uint)GameTexture.Size(texture.Format, Math.Max(1, texture.Width >> k), 1))).ToArray();
            using var made = Device.CreateTexture2D(new Texture2DDescription(format, (uint)texture.Width, (uint)texture.Height, 1, (uint)mips.Length, usage: ResourceUsage.Immutable), mips);
            return Device.CreateShaderResourceView(made);
        }
        finally { foreach (var pin in pins) pin.Dispose(); }
    }

    public ID3D11Buffer Constants<T>(in T values) where T : unmanaged
    {
        fixed (T* data = &values) return Device.CreateBuffer(new BufferDescription((uint)(sizeof(T) + 15) & ~15u, BindFlags.ConstantBuffer, ResourceUsage.Immutable), new SubresourceData((nint)data));
    }

    // A build without the shaders, which are not in this repository, has no preview.
    public static bool HasShaders { get; } = typeof(PreviewDevice).Assembly.GetManifestResourceInfo(ShaderName("Whole")) is not null;
    public static byte[] Shader(string name)
    {
        using var stream = typeof(PreviewDevice).Assembly.GetManifestResourceStream(ShaderName(name)) ?? throw new FileNotFoundException(ShaderName(name));
        var code = new byte[stream.Length];
        stream.ReadExactly(code);
        return code;
    }
    private static string ShaderName(string name) => name + ".cso";

    public void Dispose() { Context.Dispose(); Device.Dispose(); }
}
