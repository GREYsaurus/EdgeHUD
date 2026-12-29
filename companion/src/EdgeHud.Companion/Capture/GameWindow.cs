using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

namespace EdgeHud.Companion.Capture;

/// <summary>Finds the game window by process name and keeps track of it.</summary>
internal sealed class GameWindow(string processName)
{
    private static readonly TimeSpan SearchInterval = TimeSpan.FromSeconds(1);

    private long _lastSearch;

    public nint Handle { get; private set; }

    /// <summary>Looks for the window again when it is gone. False when there is none.</summary>
    public bool Find()
    {
        if (Handle != 0 && Native.IsWindow(Handle)) return true;
        Handle = 0;
        if (_lastSearch != 0 && Stopwatch.GetElapsedTime(_lastSearch) < SearchInterval) return false;
        _lastSearch = Stopwatch.GetTimestamp();
        Handle = Candidates().FirstOrDefault();
        return Handle != 0;
    }

    /// <summary>Moves on to the next game window, for when several versions of the game are open.</summary>
    public void TryNext()
    {
        var all = Candidates();
        if (all.Count > 1) Handle = all[(all.IndexOf(Handle) + 1) % all.Count];
    }

    /// <summary>The part of the window the game draws in, in screen pixels.</summary>
    public Rectangle ClientArea()
    {
        if (!Native.GetClientRect(Handle, out var r)) return Rectangle.Empty;
        var origin = new Native.Point();
        Native.ClientToScreen(Handle, ref origin);
        return new Rectangle(origin.X, origin.Y, r.Right, r.Bottom);
    }

    private unsafe List<nint> Candidates()
    {
        var processes = Process.GetProcessesByName(processName);
        var ids = processes.Select(p => (uint)p.Id).ToHashSet();
        foreach (var p in processes) p.Dispose();
        if (ids.Count == 0) return [];

        var windows = new List<nint>();
        var state = GCHandle.Alloc(windows);
        Native.EnumWindows(&Collect, GCHandle.ToIntPtr(state));
        state.Free();
        return [.. windows.Where(w =>
            Native.IsWindowVisible(w)
            && Native.GetWindowThreadProcessId(w, out var id) != 0 && ids.Contains(id)
            && (Native.IsIconic(w) || Native.GetClientRect(w, out var r) && r is { Right: >= 640, Bottom: >= 400 })).Order()];
    }

    [UnmanagedCallersOnly]
    private static int Collect(nint window, nint state)
    {
        ((List<nint>)GCHandle.FromIntPtr(state).Target!).Add(window);
        return 1;
    }
}
