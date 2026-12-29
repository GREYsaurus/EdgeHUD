namespace EdgeHud.Companion;

/// <summary>appsettings.json, overridable on the command line, for example <c>--Simulate true</c>.</summary>
public sealed class Settings
{
    public int Port { get; set; } = 48710;
    public CaptureMethod CaptureMethod { get; set; } = CaptureMethod.Auto;
    /// <summary>The game's process name without .exe.</summary>
    public string GameProcess { get; set; } = "Wow";
    public bool Simulate { get; set; }
}

public enum CaptureMethod
{
    /// <summary>Window capture, falling back to the screen when it isn't available.</summary>
    Auto,
    Window,
    Screen,
}
