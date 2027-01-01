using System.Diagnostics;
using System.Runtime.InteropServices;
using CDSE.Core.Characters;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace CDSE.App.Preview;

// Draws a figure into a window, on a thread of its own so that the rest of the editor never waits for it.
public sealed partial class FigureRenderer : IDisposable
{
    // While nobody turns the figure, half the pictures of a usual screen are enough.
    private static readonly TimeSpan IdleFrame = TimeSpan.FromMilliseconds(33), Lively = TimeSpan.FromMilliseconds(500), Rest = TimeSpan.FromMilliseconds(50);
    private const uint LongestWait = 100;

    private readonly nint window;
    private readonly PreviewDevice device = new();
    private readonly FigureMaker maker;
    private readonly FigureStage stage;
    private readonly IDXGISwapChain2 chain;
    private readonly Thread thread;
    private readonly CancellationTokenSource closing = new();
    private readonly Lock making = new();
    private DressedFigure? figure;
    private FigureShot? shot;
    private (uint Width, uint Height) size;
    private long touched;
    private volatile bool paused, untidy;

    [LibraryImport("user32")] private static partial nint GetAncestor(nint window, uint kind);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsIconic(nint window);
    [LibraryImport("kernel32")] private static partial uint WaitForSingleObject(nint handle, uint milliseconds);

    // The graphics card is gone: its driver was updated or it stopped answering. Not raised on the thread of the interface.
    public event Action<Exception>? Lost;
    public long Frames { get; private set; }
    public bool Paused { get => paused; set => paused = value; }

    public FigureRenderer(nint window, uint width, uint height, Color4 background)
    {
        this.window = window;
        size = (width, height);
        maker = new(device);
        stage = new(device) { Background = background };
        using var dxgi = device.Device.QueryInterface<IDXGIDevice>();
        using var adapter = dxgi.GetAdapter();
        using var factory = adapter.GetParent<IDXGIFactory2>();
        using var made = factory.CreateSwapChainForHwnd(device.Device, window, new SwapChainDescription1(width, height, Format.R8G8B8A8_UNorm, bufferCount: 2, swapEffect: SwapEffect.FlipDiscard, flags: SwapChainFlags.FrameLatencyWaitableObject));
        factory.MakeWindowAssociation(window, WindowAssociationFlags.IgnoreAll);
        chain = made.QueryInterface<IDXGISwapChain2>();
        chain.MaximumFrameLatency = 1;
        thread = new(Run) { IsBackground = true, Name = "Figure preview" };
        thread.Start();
    }

    // Can take a while. What is shown stays until the new one is ready.
    public void Show(Wardrobe wardrobe, FigureRequest request, FigureShot? shot, CancellationToken stop)
    {
        lock (making)
        {
            using var either = CancellationTokenSource.CreateLinkedTokenSource(stop, closing.Token);
            var next = maker.Make(wardrobe, request, either.Token);
            lock (device.Context)
            {
                figure?.Dispose();
                figure = next;
                device.Trim();
                this.shot = shot ?? this.shot;
                untidy = true;
            }
        }
        Touch();
    }

    public void Look(FigureShot shot) => Change(() => this.shot = shot);
    public void Resize(uint width, uint height) => Change(() => size = (width, height));
    public void Paint(Color4 background) => Change(() => stage.Background = background);
    public void Move(Action<FigureCamera> move) => Change(() => move(stage.Camera));

    private void Change(Action change)
    {
        lock (device.Context) change();
        Touch();
    }
    private void Touch() => Interlocked.Exchange(ref touched, Stopwatch.GetTimestamp());

    private void Run()
    {
        nint top = GetAncestor(window, 2), ready = chain.FrameLatencyWaitableObject;
        var clock = Stopwatch.StartNew();
        ID3D11Texture2D? picture = null;
        (uint, uint) drawn = default;
        try
        {
            while (!closing.IsCancellationRequested)
            {
                if (paused || figure is null || IsIconic(top)) { closing.Token.WaitHandle.WaitOne(Rest); continue; }
                var began = clock.Elapsed;
                _ = WaitForSingleObject(ready, LongestWait);
                lock (device.Context)
                {
                    if (figure is not { } current) continue;
                    if (drawn != size)
                    {
                        picture?.Dispose();
                        device.Context.ClearState();
                        device.Context.Flush();
                        chain.ResizeBuffers(0, size.Width, size.Height, Format.Unknown, SwapChainFlags.FrameLatencyWaitableObject).CheckError();
                        picture = chain.GetBuffer<ID3D11Texture2D>(0);
                        drawn = size;
                        stage.Camera.Aspect = (float)size.Width / size.Height;
                    }
                    if (shot is { } wanted)
                    {
                        stage.Camera.Look(wanted, current.Height);
                        shot = null;
                    }
                    stage.Draw(current, picture!, clock.Elapsed.TotalSeconds);
                    chain.Present(1, PresentFlags.None).CheckError();
                    Frames++;
                }
                var left = IdleFrame - (clock.Elapsed - began);
                if (Stopwatch.GetElapsedTime(Interlocked.Read(ref touched)) <= Lively) continue;
                if (untidy)
                {
                    untidy = false;
                    device.Trim();
                }
                if (left > TimeSpan.Zero) closing.Token.WaitHandle.WaitOne(left);
            }
        }
        catch (Exception e) { Lost?.Invoke(e); }
        finally { picture?.Dispose(); }
    }

    public void Dispose()
    {
        closing.Cancel();
        thread.Join();
        // Whoever is still making a figure stops first.
        lock (making)
        lock (device.Context)
        {
            figure?.Dispose();
            figure = null;
            stage.Dispose();
            maker.Dispose();
            chain.Dispose();
            device.Context.ClearState();
            device.Context.Flush();
        }
        device.Dispose();
    }
}
