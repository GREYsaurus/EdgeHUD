using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using EdgeHud.Core;

namespace EdgeHud.Companion.Capture;

/// <summary>Copies a small rectangle of the visible screen. Sees whatever is on top there.</summary>
internal sealed class ScreenReader : IDisposable
{
    private readonly nint _dc = Native.CreateCompatibleDC(0);
    private nint _bitmap, _bits;
    private Size _size;

    public PixelImage Read(Rectangle area)
    {
        if (_size != area.Size) Resize(area.Size);
        var screen = Native.GetDC(0);
        try
        {
            if (!Native.BitBlt(_dc, 0, 0, area.Width, area.Height, screen, area.X, area.Y, Native.SourceCopy))
                throw new Win32Exception("The screen could not be read");
        }
        finally
        {
            Native.ReleaseDC(0, screen);
        }
        var image = new PixelImage(area.Width, area.Height);
        Marshal.Copy(_bits, image.Bgra, 0, image.Bgra.Length);
        return image;
    }

    private void Resize(Size size)
    {
        var info = new Native.BitmapInfoHeader
        {
            Size = Marshal.SizeOf<Native.BitmapInfoHeader>(), Width = size.Width, Height = -size.Height, Planes = 1, BitCount = 32,
        };
        var bitmap = Native.CreateDIBSection(_dc, info, 0, out _bits, 0, 0);
        if (bitmap == 0) throw new Win32Exception("No memory for the screen copy");
        Native.SelectObject(_dc, bitmap);
        if (_bitmap != 0) Native.DeleteObject(_bitmap);
        (_bitmap, _size) = (bitmap, size);
    }

    public void Dispose()
    {
        Native.DeleteDC(_dc);
        if (_bitmap != 0) Native.DeleteObject(_bitmap);
    }
}
