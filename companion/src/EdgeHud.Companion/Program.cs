using EdgeHud.Companion.Capture;
using EdgeHud.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EdgeHud.Companion;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var settings = new Settings();
        new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .AddCommandLine(args)
            .Build()
            .Bind(settings);

        using var single = new Mutex(true, $@"Local\EdgeHUD-{settings.Port}", out var first);
        if (!first)
        {
            MessageBox.Show("EdgeHUD is already running. Look for its icon next to the clock.", "EdgeHUD");
            return;
        }

        using IStripSource source = settings.Simulate
            ? new Simulator(TimeProvider.System)
            : new GameStripSource(settings.CaptureMethod, settings.GameProcess);
        using var server = HudServer.Build(settings, source);
        try
        {
            server.StartAsync().GetAwaiter().GetResult();
        }
        catch (IOException e)
        {
            MessageBox.Show($"EdgeHUD could not open port {settings.Port}. Change Port in appsettings.json.\n\n{e.Message}", "EdgeHUD");
            return;
        }
        using (var tray = new Tray(server.Services.GetRequiredService<HudEngine>(), settings)) Application.Run(tray);
        server.StopAsync().GetAwaiter().GetResult();
    }
}
