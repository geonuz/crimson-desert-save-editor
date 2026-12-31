using System.IO;
using CDSE.Core.Characters;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace CDSE.App.Preview;

// The graphics card. Things can be made on any thread; whoever uses the context holds a lock on it and leaves it in its cleared state.
public sealed unsafe class PreviewDevice : IDisposable
{
    public ID3D11Device Device { get; }
    public ID3D11DeviceContext Context { get; }
    // The driver holds a copy of what it is sent, and what is thrown away, until the card has caught up; and it keeps that memory for later. See Sending and Trim.
    private const long MostSent = 8 << 20;
    private readonly Lock sending = new();
    private long sent;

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
        Sending(texture.Mips.Sum(m => (long)m.Length));
        var pins = texture.Mips.Select(m => m.Pin()).ToArray();
        try
        {
            var mips = pins.Select((pin, k) => new SubresourceData((nint)pin.Pointer, (uint)GameTexture.Size(texture.Format, Math.Max(1, texture.Width >> k), 1))).ToArray();
            using var made = Device.CreateTexture2D(new Texture2DDescription(format, (uint)texture.Width, (uint)texture.Height, 1, (uint)mips.Length, usage: ResourceUsage.Immutable), mips);
            return Device.CreateShaderResourceView(made);
        }
        finally { foreach (var pin in pins) pin.Dispose(); }
    }

    // Before memory of the card is filled: waits for it when there is a lot under way.
    public void Sending(long bytes)
    {
        lock (sending)
        {
            if (sent > 0 && sent + bytes > MostSent)
            {
                using var done = Device.CreateQuery(new QueryDescription(QueryType.Event));
                lock (Context) { Context.End(done); Context.Flush(); }
                while (!Done()) Thread.Sleep(0);
                sent = 0;
                bool Done() { lock (Context) { var result = Context.GetData(done, 0, 0, AsyncGetDataFlags.None); result.CheckError(); return result == SharpGen.Runtime.Result.Ok; } }
            }
            sent += bytes;
        }
    }

    // Gives back what the driver holds in reserve.
    public void Trim()
    {
        using var card = Device.QueryInterface<IDXGIDevice3>();
        lock (Context) { Context.ClearState(); Context.Flush(); card.Trim(); }
    }

    public ID3D11Buffer Constants<T>(in T values) where T : unmanaged => Constants(new ReadOnlySpan<T>(in values));
    public ID3D11Buffer Constants<T>(ReadOnlySpan<T> values) where T : unmanaged
    {
        fixed (T* data = values) return Device.CreateBuffer(new BufferDescription((uint)(values.Length * sizeof(T) + 15) & ~15u, BindFlags.ConstantBuffer, ResourceUsage.Immutable), new SubresourceData((nint)data));
    }

    // What a shader reads as an array.
    public ID3D11ShaderResourceView Array<T>(ReadOnlySpan<T> values) where T : unmanaged
    {
        fixed (T* data = values)
        {
            using var buffer = Device.CreateBuffer(new BufferDescription((uint)(values.Length * sizeof(T)), BindFlags.ShaderResource, ResourceUsage.Immutable, miscFlags: ResourceOptionFlags.BufferStructured, structureByteStride: (uint)sizeof(T)), new SubresourceData((nint)data));
            return Device.CreateShaderResourceView(buffer);
        }
    }

    // A build without the shaders, which are not in this repository, has no preview.
    public static bool HasShaders { get; } = typeof(PreviewDevice).Assembly.GetManifestResourceInfo("Whole.cso") is not null;
    public static byte[] Shader(string name) => Embedded(name + ".cso");
    public static byte[] Embedded(string name)
    {
        using var stream = typeof(PreviewDevice).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        return data;
    }

    public void Dispose() { Context.Dispose(); Device.Dispose(); }
}
