using System.Text.Json;
using EdgeHud.Core;
using Microsoft.Extensions.Hosting;

namespace EdgeHud.Companion;

/// <summary>Keeps your characters in a file next to the exe, so they are still there after a restart.</summary>
public sealed class RosterFile(HudEngine engine, string path) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, IgnoreReadOnlyProperties = true };

    private string? _saved;

    public override Task StartAsync(CancellationToken cancel)
    {
        try
        {
            if (File.Exists(path)) engine.LoadCharacters(JsonSerializer.Deserialize<KnownCharacter[]>(File.ReadAllText(path), Json) ?? []);
        }
        catch (JsonException)
        {
            // Out of the way, so the next save doesn't destroy it.
            try { File.Move(path, path + ".broken", overwrite: true); } catch (Exception e) when (IsFileProblem(e)) { }
        }
        catch (Exception e) when (IsFileProblem(e)) { }
        return base.StartAsync(cancel);
    }

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(Interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stopping)) Save();
        }
        catch (OperationCanceledException) { }
    }

    public override async Task StopAsync(CancellationToken cancel)
    {
        await base.StopAsync(cancel);
        Save();
    }

    public void Save()
    {
        var text = JsonSerializer.Serialize(engine.Characters(), Json);
        if (text == _saved) return;
        try
        {
            // In one go, so a crash halfway can't leave half a file.
            File.WriteAllText(path + ".new", text);
            File.Move(path + ".new", path, overwrite: true);
            _saved = text;
        }
        catch (Exception e) when (IsFileProblem(e)) { } // tried again in a minute
    }

    private static bool IsFileProblem(Exception e) => e is IOException or UnauthorizedAccessException;
}
