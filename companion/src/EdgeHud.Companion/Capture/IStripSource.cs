using EdgeHud.Core;

namespace EdgeHud.Companion.Capture;

// Image: Null when there is nothing new to read
// X: Where in the image the strip should start
public sealed record CaptureResult(bool GameRunning, PixelImage? Image, int X, int Y, string Detail);

public interface IStripSource : IDisposable
{
    CaptureResult Capture();

    // Tells the source how the last image decoded
    void Decoded(Reject result) { }
}
