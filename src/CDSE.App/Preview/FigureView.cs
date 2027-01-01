using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using CDSE.Core.Characters;
using Vortice.Mathematics;

namespace CDSE.App.Preview;

// The place in a page where a figure is shown. Dragging turns it, dragging with the right button moves it up and down, the wheel goes nearer.
public sealed partial class FigureView : HwndHost
{
    private const string ClassName = "CDSE.Figure";
    private const uint Child = 0x40000000, Visible = 0x10000000;
    private static class Message { public const int Size = 0x05, EraseBackground = 0x14, MouseMove = 0x200, LeftDown = 0x201, LeftUp = 0x202, RightDown = 0x204, RightUp = 0x205, Wheel = 0x20A, CaptureLost = 0x215; }
    private const int MoveCursor = 32646;
    private const float TurnSpeed = 5, WheelStep = 120;

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowClass { public uint Style; public nint Procedure; public int ClassExtra, WindowExtra; public nint Instance, Icon, Cursor, Background, Menu, Name; }
    [LibraryImport("user32")] private static partial ushort RegisterClassW(in WindowClass description);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] private static partial nint CreateWindowExW(uint extended, string className, string? title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint data);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool DestroyWindow(nint window);
    [LibraryImport("user32")] private static partial nint LoadCursorW(nint instance, nint name);
    [LibraryImport("user32")] private static partial nint SetCapture(nint window);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool ReleaseCapture();

    public static readonly DependencyProperty BackgroundProperty = DependencyProperty.Register(nameof(Background), typeof(Brush), typeof(FigureView), new PropertyMetadata(null, (d, _) => ((FigureView)d).renderer?.Paint(((FigureView)d).BackgroundColour)));
    public Brush? Background { get => (Brush?)GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }
    private Color4 BackgroundColour => Background is SolidColorBrush { Color: var c } ? new(c.R / 255f, c.G / 255f, c.B / 255f, 1) : new(0, 0, 0, 1);

    private readonly SemaphoreSlim turn = new(1, 1);
    private FigureRenderer? renderer;
    private CancellationTokenSource? latest;
    private (Wardrobe Wardrobe, FigureRequest Request)? shown;
    private (uint Width, uint Height) size = (1, 1);
    private (int X, int Y) last;
    private bool turning, moving, retried, closed;

    // The graphics card failed, also after another try.
    public event Action<Exception>? Failed;
    // By hand.
    public event Action? Moved;
    public long Frames => renderer?.Frames ?? 0;

    public FigureView()
    {
        SetResourceReference(BackgroundProperty, "input_bg");
        IsVisibleChanged += (_, _) => { renderer?.Paused = !IsVisible; };
    }

    // The last call wins: false for one that another overtook. shot: null to keep looking from where one does.
    public async Task<bool> ShowAsync(Wardrobe wardrobe, FigureRequest request, FigureShot? shot)
    {
        latest?.Cancel();
        using var mine = new CancellationTokenSource();
        latest = mine;
        try
        {
            await turn.WaitAsync(mine.Token);
            try
            {
                var (window, area, background) = (Handle, size, BackgroundColour);
                if (renderer is null)
                {
                    var made = await Task.Run(() => new FigureRenderer(window, area.Width, area.Height, background));
                    if (closed) { made.Dispose(); return false; }
                    renderer = made;
                    renderer.Lost += e => Dispatcher.InvokeAsync(() => Recover(e));
                    renderer.Resize(size.Width, size.Height);
                    renderer.Paused = !IsVisible;
                }
                var card = renderer;
                await Task.Run(() => card.Show(wardrobe, request, shot, mine.Token));
                shown = (wardrobe, request);
                return true;
            }
            finally { turn.Release(); }
        }
        catch (OperationCanceledException) { return false; }
        catch (Exception) when (closed) { return false; }
        finally { if (latest == mine) latest = null; }
    }

    public void Look(FigureShot shot) => renderer?.Look(shot);

    // A driver update takes the card away for a moment, so it is worth one more try.
    private async void Recover(Exception error)
    {
        try
        {
            Release();
            if (closed) return;
            if (retried || shown is not var (wardrobe, request)) { Failed?.Invoke(error); return; }
            retried = true;
            await ShowAsync(wardrobe, request, FigureShot.Whole);
        }
        catch (Exception again) when (again is not OutOfMemoryException) { Failed?.Invoke(again); }
    }

    private void Release()
    {
        renderer?.Dispose();
        renderer = null;
    }

    protected override unsafe HandleRef BuildWindowCore(HandleRef parent)
    {
        fixed (char* name = ClassName)
            // Fails for the second view, which can use the class of the first.
            _ = RegisterClassW(new WindowClass { Procedure = NativeLibrary.GetExport(NativeLibrary.Load("user32.dll"), "DefWindowProcW"), Cursor = LoadCursorW(0, MoveCursor), Name = (nint)name });
        nint window = CreateWindowExW(0, ClassName, null, Child | Visible, 0, 0, 1, 1, parent.Handle, 0, 0, 0);
        return window != 0 ? new(this, window) : throw new System.ComponentModel.Win32Exception();
    }

    protected override void DestroyWindowCore(HandleRef window)
    {
        closed = true;
        latest?.Cancel();
        Release();
        DestroyWindow(window.Handle);
    }

    protected override nint WndProc(nint window, int message, nint w, nint l, ref bool handled)
    {
        int x = (short)(l & 0xFFFF), y = (short)(l >> 16 & 0xFFFF);
        switch (message)
        {
            case Message.Size:
                size = ((uint)Math.Max(1, l & 0xFFFF), (uint)Math.Max(1, l >> 16 & 0xFFFF));
                renderer?.Resize(size.Width, size.Height);
                break;
            case Message.EraseBackground:
                handled = true;
                return 1;
            case Message.LeftDown or Message.RightDown:
                (turning, moving, last) = (message == Message.LeftDown, message == Message.RightDown, (x, y));
                SetCapture(window);
                break;
            case Message.LeftUp or Message.RightUp:
                ReleaseCapture();
                break;
            case Message.CaptureLost:
                turning = moving = false;
                break;
            case Message.MouseMove when turning || moving:
                float across = (x - last.X) / (float)size.Height, down = (y - last.Y) / (float)size.Height;
                if (last == (x, y)) break;
                last = (x, y);
                if (turning) renderer?.Move(camera => camera.Turn(-across * TurnSpeed, -down * TurnSpeed));
                else renderer?.Move(camera => camera.Raise(down));
                Moved?.Invoke();
                break;
            case Message.Wheel:
                float steps = (short)(w >> 16) / WheelStep;
                renderer?.Move(camera => camera.Approach(steps));
                Moved?.Invoke();
                handled = true;
                break;
        }
        return base.WndProc(window, message, w, l, ref handled);
    }
}
