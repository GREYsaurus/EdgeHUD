using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using EdgeHud.Core;

namespace EdgeHud.Companion;

/// <summary>The icon next to the clock: status at a glance, links to the pages, and exit.</summary>
internal sealed partial class Tray : ApplicationContext
{
    private readonly HudEngine _engine;
    private readonly bool _simulated;
    private readonly NotifyIcon _icon;
    private readonly ToolStripMenuItem _statusItem = new() { Enabled = false };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private HudStatus? _shown;

    public Tray(HudEngine engine, Settings settings)
    {
        _engine = engine;
        _simulated = settings.Simulate;
        var address = $"http://127.0.0.1:{settings.Port}/";
        var menu = new ContextMenuStrip();
        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Open HUD", null, (_, _) => Open(address));
        menu.Items.Add("Open debug view", null, (_, _) => Open(address + "debug.html"));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());
        _icon = new NotifyIcon { ContextMenuStrip = menu };
        _icon.DoubleClick += (_, _) => Open(address + "debug.html");
        _timer.Tick += (_, _) => Update();
        Update();
        _icon.Visible = true;
        _timer.Start();
    }

    private static void Open(string address) => Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();

    private void Update()
    {
        var status = _engine.View().Status;
        if (status == _shown) return;
        _shown = status;
        var (text, color) = status switch
        {
            HudStatus.Live => ("Live", Color.FromArgb(162, 75, 224)),
            HudStatus.Stale => ("Data is stale", Color.FromArgb(255, 182, 72)),
            HudStatus.Waiting => ("Waiting for the addon", Color.FromArgb(47, 102, 196)),
            _ => ("WoW isn't running", Color.Gray),
        };
        _statusItem.Text = _simulated ? $"Simulator: {text}" : text;
        _icon.Text = $"EdgeHUD: {text}";
        var old = _icon.Icon;
        _icon.Icon = Draw(color);
        if (old is not null)
        {
            DestroyIcon(old.Handle);
            old.Dispose();
        }
    }

    private static Icon Draw(Color color)
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        using (var back = new SolidBrush(Color.FromArgb(18, 20, 27)))
        using (var rest = new SolidBrush(Color.FromArgb(58, 65, 86)))
        using (var fill = new SolidBrush(color))
        {
            g.SmoothingMode = SmoothingMode.None;
            g.FillRectangle(back, 0, 0, 32, 32);
            g.FillRectangle(rest, 3, 10, 26, 12);
            g.FillRectangle(fill, 3, 10, 18, 12);
        }
        return Icon.FromHandle(bitmap.GetHicon());
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint icon);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _icon.Visible = false;
            _icon.ContextMenuStrip?.Dispose();
            _icon.Dispose();
        }
        base.Dispose(disposing);
    }
}
