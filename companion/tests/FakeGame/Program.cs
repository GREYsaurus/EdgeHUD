// A window that paints the simulator's strip where the addon would, to test capture without the game.
// Start the companion with: --GameProcess FakeGame
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using EdgeHud.Companion.Capture;
using EdgeHud.Core;

ApplicationConfiguration.Initialize();
var borderless = args.Contains("borderless");
var simulator = new Simulator(TimeProvider.System);
var form = new GameForm
{
    Text = "Fake game", BackColor = Color.DarkOliveGreen, StartPosition = FormStartPosition.Manual,
    Location = new Point(200, 200), ClientSize = new Size(1000, 600),
    FormBorderStyle = borderless ? FormBorderStyle.None : FormBorderStyle.Sizable,
};
form.Paint += (_, e) =>
{
    var shot = simulator.Capture();
    if (shot.Image is not { } image) return;
    using var bitmap = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppRgb);
    var data = bitmap.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.WriteOnly, bitmap.PixelFormat);
    Marshal.Copy(image.Bgra, 0, data.Scan0, image.Bgra.Length);
    bitmap.UnlockBits(data);
    e.Graphics.DrawImageUnscaled(bitmap, Protocol.MarginLeft - shot.X, form.ClientSize.Height - Protocol.StripHeight - shot.Y);
};
var timer = new System.Windows.Forms.Timer { Interval = 50 };
timer.Tick += (_, _) => form.Invalidate();
timer.Start();
Application.Run(form);

internal sealed class GameForm : Form
{
    public GameForm()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    protected override bool ShowWithoutActivation => true;
}
