using System.Diagnostics;
using EdgeHud.Core;
using Microsoft.Extensions.Hosting;

namespace EdgeHud.Companion.Capture;

public sealed record CaptureDebug(string Detail, double CapturesPerSecond, double CaptureMilliseconds, PixelImage? Image);

/// <summary>Reads the strip ten times a second: more than twice for every frame the addon can paint.</summary>
public sealed class CaptureLoop(IStripSource source, HudEngine engine) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(100);

    public CaptureDebug Debug { get; private set; } = new("Starting", 0, 0, null);

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(Interval);
        var window = Stopwatch.StartNew();
        var count = 0;
        var busy = TimeSpan.Zero;
        try
        {
            while (await timer.WaitForNextTickAsync(stopping))
            {
                var started = Stopwatch.GetTimestamp();
                CaptureResult result;
                try
                {
                    result = source.Capture();
                }
                catch (Exception e)
                {
                    result = new CaptureResult(true, null, 0, 0, $"Capture failed: {e.Message}");
                }
                engine.SetGameRunning(result.GameRunning);
                if (result.Image is { } image)
                {
                    source.Decoded(engine.Process(image, result.X, result.Y));
                    count++;
                }
                busy += Stopwatch.GetElapsedTime(started);

                var debug = Debug with { Detail = result.Detail, Image = result.GameRunning ? result.Image ?? Debug.Image : null };
                if (window.Elapsed >= TimeSpan.FromSeconds(1))
                {
                    debug = debug with
                    {
                        CapturesPerSecond = count / window.Elapsed.TotalSeconds,
                        CaptureMilliseconds = count > 0 ? busy.TotalMilliseconds / count : 0,
                    };
                    window.Restart();
                    count = 0;
                    busy = TimeSpan.Zero;
                }
                Debug = debug;
            }
        }
        catch (OperationCanceledException) { }
    }
}
