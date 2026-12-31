namespace EdgeHud.Companion;

// appsettings.json, overridable on the command line, for example --Simulate true
public sealed class Settings
{
    public int Port { get; set; } = 48710;
    public CaptureMethod CaptureMethod { get; set; } = CaptureMethod.Auto;
    // The game's process name without .exe
    public string GameProcess { get; set; } = "Wow";
    public bool Simulate { get; set; }
}

public enum CaptureMethod
{
    // Window capture, falling back to the screen when it isn't available
    Auto,
    Window,
    Screen,
}
