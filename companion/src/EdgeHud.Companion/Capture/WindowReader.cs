using System.Drawing;
using System.Runtime.InteropServices;
using EdgeHud.Core;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace EdgeHud.Companion.Capture;

/// <summary>
/// Windows Graphics Capture of one window. Windows hands over the whole window as a texture that stays
/// on the graphics card; only the strip's rectangle is copied to memory.
/// </summary>
internal sealed unsafe class WindowReader : IDisposable
{
    private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(100);
    private static readonly Guid ItemInterop = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
    private static readonly Guid CaptureItem = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    private static readonly Guid SurfaceAccess = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");

    private static bool _askedForNoBorder;

    private readonly ID3D11Device _device;
    private readonly IDirect3DDevice _graphicsDevice;
    private readonly Direct3D11CaptureFramePool _pool;
    private readonly GraphicsCaptureSession _session;
    private SizeInt32 _size;
    private ID3D11Texture2D? _staging;

    public nint Window { get; }

    public WindowReader(nint window)
    {
        Window = window;
        var item = CreateItem(window);
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, null!, out _device!).CheckError();
        using (var dxgi = _device.QueryInterface<IDXGIDevice>())
        {
            Marshal.ThrowExceptionForHR(Native.CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out var graphics));
            _graphicsDevice = MarshalInterface<IDirect3DDevice>.FromAbi(graphics);
            Marshal.Release(graphics);
        }
        _size = item.Size;
        _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_graphicsDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, _size);
        _session = _pool.CreateCaptureSession(item);
        _session.IsCursorCaptureEnabled = false;
        HideBorder();
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100)) _session.MinUpdateInterval = FrameInterval;
        _session.StartCapture();
    }

    private void HideBorder()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348)) return;
        try
        {
            if (!_askedForNoBorder)
            {
                _askedForNoBorder = true;
                GraphicsCaptureAccess.RequestAccessAsync(GraphicsCaptureAccessKind.Borderless).AsTask().Wait(TimeSpan.FromSeconds(5));
            }
            _session.IsBorderRequired = false;
        }
        catch (Exception e) when (e is AggregateException or UnauthorizedAccessException or COMException) { }
    }

    /// <summary>
    /// The newest picture of an area given in screen pixels, or null when the window hasn't drawn since.
    /// The area is clipped to the window; <paramref name="read"/> is what was actually read.
    /// </summary>
    public PixelImage? Read(Rectangle area, out Rectangle read)
    {
        read = Rectangle.Empty;
        Direct3D11CaptureFrame? newest = null;
        while (_pool.TryGetNextFrame() is { } next)
        {
            newest?.Dispose();
            newest = next;
        }
        if (newest is null) return null;
        using var frame = newest;

        var content = frame.ContentSize;
        if (content != _size)
        {
            _size = content;
            if (content is { Width: > 0, Height: > 0 })
                _pool.Recreate(_graphicsDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, content);
            return null;
        }

        // The texture covers the window as it looks on screen, without the invisible resize border.
        if (Native.DwmGetWindowAttribute(Window, Native.ExtendedFrameBounds, out var bounds, sizeof(Native.Rect)) != 0) return null;
        read = Rectangle.Intersect(area, new Rectangle(bounds.Left, bounds.Top, content.Width, content.Height));
        if (read.IsEmpty) return null;

        using var texture = Texture(frame.Surface);
        if (_staging?.Description is not { } d || d.Width != read.Width || d.Height != read.Height)
        {
            _staging?.Dispose();
            _staging = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)read.Width, (uint)read.Height, 1, 1,
                BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        }
        var (x, y) = (read.X - bounds.Left, read.Y - bounds.Top);
        var context = _device.ImmediateContext;
        context.CopySubresourceRegion(_staging, 0, 0, 0, 0, texture, 0, new Box(x, y, 0, x + read.Width, y + read.Height, 1));
        var mapped = context.Map(_staging, 0, MapMode.Read);
        var image = new PixelImage(read.Width, read.Height);
        for (var row = 0; row < read.Height; row++)
            Marshal.Copy(mapped.DataPointer + (nint)(row * mapped.RowPitch), image.Bgra, row * read.Width * 4, read.Width * 4);
        context.Unmap(_staging, 0);
        return image;
    }

    private static GraphicsCaptureItem CreateItem(nint window)
    {
        using var factory = ActivationFactory.Get("Windows.Graphics.Capture.GraphicsCaptureItem");
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(factory.ThisPtr, in ItemInterop, out var interop));
        try
        {
            var iid = CaptureItem;
            nint item;
            var createForWindow = (delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)(*(void***)interop)[3];
            Marshal.ThrowExceptionForHR(createForWindow(interop, window, &iid, &item));
            var result = GraphicsCaptureItem.FromAbi(item);
            Marshal.Release(item);
            return result;
        }
        finally
        {
            Marshal.Release(interop);
        }
    }

    private static ID3D11Texture2D Texture(IDirect3DSurface surface)
    {
        var pointer = MarshalInterface<IDirect3DSurface>.FromManaged(surface);
        try
        {
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(pointer, in SurfaceAccess, out var access));
            try
            {
                var iid = typeof(ID3D11Texture2D).GUID;
                nint texture;
                var getInterface = (delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)(*(void***)access)[3];
                Marshal.ThrowExceptionForHR(getInterface(access, &iid, &texture));
                return new ID3D11Texture2D(texture);
            }
            finally
            {
                Marshal.Release(access);
            }
        }
        finally
        {
            Marshal.Release(pointer);
        }
    }

    public void Dispose()
    {
        _session.Dispose();
        _pool.Dispose();
        _staging?.Dispose();
        _graphicsDevice.Dispose();
        _device.Dispose();
    }
}
