namespace EdgeHud.Core;

/// <summary>A small top-down BGRA image, 4 bytes per pixel, no row padding.</summary>
public sealed record PixelImage(int Width, int Height, byte[] Bgra)
{
    public PixelImage(int width, int height) : this(width, height, new byte[width * height * 4]) { }
}

/// <summary>Turns captured pixels into frame bytes.</summary>
public sealed class StripDecoder
{
    /// <summary>How far, in pixels, the strip may sit from where it is expected.</summary>
    public const int SearchRadius = 4;

    /// <summary>The smallest black-to-white difference that still counts as readable.</summary>
    private const int MinimumContrast = 48;

    private (int X, int Y) _lastOffset;

    /// <summary>Reads the strip whose top-left corner is expected at (x, y).</summary>
    public Reject Decode(PixelImage image, int x, int y, out Frame? frame)
    {
        frame = null;
        if (TryAt(image, x + _lastOffset.X, y + _lastOffset.Y, out var result, out frame)) return result;
        var failure = Reject.NoStrip;
        for (var dy = -SearchRadius; dy <= SearchRadius; dy++)
            for (var dx = -SearchRadius; dx <= SearchRadius; dx++)
            {
                if (!TryAt(image, x + dx, y + dy, out result, out frame)) continue;
                // Off-centre positions can match the references yet misread data, so only a clean frame counts.
                if (result != Reject.None)
                {
                    failure = result;
                    continue;
                }
                _lastOffset = (dx, dy);
                return result;
            }
        frame = null;
        return failure;
    }

    /// <summary>False when the reference cells aren't there.</summary>
    private static bool TryAt(PixelImage image, int x, int y, out Reject result, out Frame? frame)
    {
        result = Reject.NoStrip;
        frame = null;
        if (x < 0 || y < 0 || x + Protocol.StripWidth > image.Width || y + Protocol.StripHeight > image.Height)
            return false;

        var pixels = image.Bgra;
        int Offset(int cell) =>
            ((y + cell / Protocol.Columns * Protocol.CellPixels + Protocol.CellPixels / 2) * image.Width
             + x + cell % Protocol.Columns * Protocol.CellPixels + Protocol.CellPixels / 2) * 4;

        int black = Offset(0), white = Offset(1);
        Span<int> threshold = stackalloc int[3];
        for (var channel = 0; channel < 3; channel++)
        {
            if (pixels[white + channel] - pixels[black + channel] < MinimumContrast) return false;
            threshold[channel] = (pixels[white + channel] + pixels[black + channel]) / 2;
        }

        int Bits(int cell, ReadOnlySpan<int> t)
        {
            var o = Offset(cell);
            return (pixels[o + 2] > t[2] ? 4 : 0) | (pixels[o + 1] > t[1] ? 2 : 0) | (pixels[o] > t[0] ? 1 : 0);
        }

        for (var i = 0; i < Protocol.ReferenceCells; i++)
            if (Bits(i, threshold) != Protocol.References[i]) return false;

        Span<byte> bytes = stackalloc byte[Protocol.FrameBytes];
        bytes.Clear();
        for (var bit = 0; bit < Protocol.FrameBytes * 8; bit++)
        {
            var cell = Bits(Protocol.ReferenceCells + bit / 3, threshold);
            if ((cell >> (2 - bit % 3) & 1) != 0) bytes[bit >> 3] |= (byte)(0x80 >> (bit & 7));
        }
        result = Protocol.DecodeFrame(bytes, out frame);
        return true;
    }
}

/// <summary>Draws a strip into pixels, for the simulator and the tests.</summary>
public static class StripRenderer
{
    public static void Draw(PixelImage image, int x, int y, byte[] frameBytes)
    {
        for (var cell = 0; cell < Protocol.Columns * Protocol.Rows; cell++)
        {
            var bits = CellBits(frameBytes, cell);
            for (var py = 0; py < Protocol.CellPixels; py++)
                for (var px = 0; px < Protocol.CellPixels; px++)
                {
                    var o = ((y + cell / Protocol.Columns * Protocol.CellPixels + py) * image.Width
                             + x + cell % Protocol.Columns * Protocol.CellPixels + px) * 4;
                    image.Bgra[o] = (bits & 1) != 0 ? (byte)255 : (byte)0;
                    image.Bgra[o + 1] = (bits & 2) != 0 ? (byte)255 : (byte)0;
                    image.Bgra[o + 2] = (bits & 4) != 0 ? (byte)255 : (byte)0;
                    image.Bgra[o + 3] = 255;
                }
        }
    }

    private static int CellBits(byte[] frameBytes, int cell)
    {
        if (cell < Protocol.ReferenceCells) return Protocol.References[cell];
        var bits = 0;
        for (var i = 0; i < 3; i++)
        {
            var bit = (cell - Protocol.ReferenceCells) * 3 + i;
            var on = bit < frameBytes.Length * 8 && (frameBytes[bit >> 3] & (0x80 >> (bit & 7))) != 0;
            bits = bits << 1 | (on ? 1 : 0);
        }
        return bits;
    }
}

/// <summary>Joins pages back into whole messages.</summary>
public sealed class MessageAssembler
{
    // One per message type: XP can cut in between two pages of a long quest.
    private readonly Dictionary<byte, (byte Id, byte[]?[] Pages)> _partial = [];

    /// <summary>The finished message, or null while pages are missing.</summary>
    public byte[]? Add(Frame frame)
    {
        if (frame.PageCount == 1) return frame.Payload;
        if (!_partial.TryGetValue(frame.Type, out var partial) || partial.Id != frame.MessageId || partial.Pages.Length != frame.PageCount)
            _partial[frame.Type] = partial = (frame.MessageId, new byte[]?[frame.PageCount]);
        partial.Pages[frame.Page] = frame.Payload;
        if (partial.Pages.Any(p => p is null)) return null;
        _partial.Remove(frame.Type);
        return [.. partial.Pages.SelectMany(p => p!)];
    }
}
