using EdgeHud.Core;

namespace EdgeHud.Companion.Capture;

/// <param name="Image">Null when there is nothing new to read.</param>
/// <param name="X">Where in the image the strip should start.</param>
public sealed record CaptureResult(bool GameRunning, PixelImage? Image, int X, int Y, string Detail);

public interface IStripSource : IDisposable
{
    CaptureResult Capture();

    /// <summary>Tells the source how the last image decoded.</summary>
    void Decoded(Reject result) { }
}
