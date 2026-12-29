using System.Diagnostics;
using System.Drawing;
using EdgeHud.Core;

namespace EdgeHud.Companion.Capture;

/// <summary>Reads the strip's corner of the game window, wherever the window is.</summary>
internal sealed class GameStripSource(CaptureMethod method, string processName) : IStripSource
{
    private const int Margin = 8;
    private static readonly TimeSpan GiveUpOnWindow = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan RetryWindowCapture = TimeSpan.FromSeconds(5);

    private readonly GameWindow _window = new(processName);
    private readonly ScreenReader _screen = new();
    private WindowReader? _reader;
    private string? _windowError;
    private long _windowFailedAt, _lastGood = Stopwatch.GetTimestamp();

    public CaptureResult Capture()
    {
        if (!_window.Find())
        {
            Release();
            return new CaptureResult(false, null, 0, 0, $"No {processName}.exe window");
        }
        if (Native.IsIconic(_window.Handle)) return new CaptureResult(true, null, 0, 0, "The game is minimized");

        var client = _window.ClientArea();
        var strip = new Rectangle(client.Left + Protocol.MarginLeft, client.Bottom - Protocol.StripHeight, Protocol.StripWidth, Protocol.StripHeight);
        var area = Rectangle.Intersect(Rectangle.Inflate(strip, Margin, Margin), client);
        if (area.Width < strip.Width || area.Height < strip.Height)
            return new CaptureResult(true, null, 0, 0, "The game window is too small");

        if (method != CaptureMethod.Screen && WindowReady())
        {
            try
            {
                var image = _reader!.Read(area, out var read);
                return new CaptureResult(true, image, strip.X - read.X, strip.Y - read.Y, $"Window capture, {client.Width} x {client.Height}");
            }
            catch (Exception e)
            {
                WindowFailed(e);
            }
        }
        if (method == CaptureMethod.Window) return new CaptureResult(true, null, 0, 0, $"Window capture failed: {_windowError}");

        var reason = _windowError is null ? "" : $" (window capture failed: {_windowError})";
        return new CaptureResult(true, _screen.Read(area), strip.X - area.X, strip.Y - area.Y, $"Screen capture, {client.Width} x {client.Height}{reason}");
    }

    public void Decoded(Reject result)
    {
        if (result == Reject.None) _lastGood = Stopwatch.GetTimestamp();
        else if (Stopwatch.GetElapsedTime(_lastGood) > GiveUpOnWindow)
        {
            _lastGood = Stopwatch.GetTimestamp();
            _window.TryNext();
        }
    }

    private bool WindowReady()
    {
        if (_reader?.Window == _window.Handle) return true;
        if (_windowError is not null && Stopwatch.GetElapsedTime(_windowFailedAt) < RetryWindowCapture) return false;
        Release();
        try
        {
            _reader = new WindowReader(_window.Handle);
            _windowError = null;
            return true;
        }
        catch (Exception e)
        {
            WindowFailed(e);
            return false;
        }
    }

    private void WindowFailed(Exception e)
    {
        Release();
        _windowError = e.Message;
        _windowFailedAt = Stopwatch.GetTimestamp();
    }

    private void Release()
    {
        _reader?.Dispose();
        _reader = null;
    }

    public void Dispose()
    {
        Release();
        _screen.Dispose();
    }
}
