using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using EdgeHud.Companion.Capture;
using EdgeHud.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace EdgeHud.Companion;

/// <summary>Serves the HUD page, its WebSocket and the debug page, on 127.0.0.1 only.</summary>
public static class HudServer
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private static volatile string? _lastRefusedOrigin;
    private static int _clients;

    public static int Clients => _clients;

    public static WebApplication Build(Settings settings, IStripSource source)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, settings.Port));
        builder.Services.AddSingleton(new HudEngine(TimeProvider.System));
        builder.Services.AddSingleton(source);
        builder.Services.AddSingleton<CaptureLoop>();
        // Before the capture, so what is on screen wins over the file. Made-up characters stay out of it.
        if (source is not Simulator)
            builder.Services.AddHostedService(s => new RosterFile(s.GetRequiredService<HudEngine>(), Path.Combine(AppContext.BaseDirectory, "characters.json")));
        builder.Services.AddHostedService(s => s.GetRequiredService<CaptureLoop>());
        builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(2));

        var keyFile = Path.Combine(AppContext.BaseDirectory, "widget-key.txt");
        var widgetKey = File.Exists(keyFile) ? File.ReadAllText(keyFile).Trim() : "";

        var guides = GuideBook<ClassGuide>.Load(Path.Combine(AppContext.BaseDirectory, "guides.json"));
        var professions = GuideBook<ProfessionGuide>.Load(Path.Combine(AppContext.BaseDirectory, "professions.json"));
        var dungeons = GuideBook<DungeonGuide>.Load(Path.Combine(AppContext.BaseDirectory, "dungeons.json"));

        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            if (IsOurs(context.Request, settings.Port, widgetKey)) await next();
            else context.Response.StatusCode = StatusCodes.Status403Forbidden;
        });
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });
        var files = new PhysicalFileProvider(Path.Combine(AppContext.BaseDirectory, "wwwroot"));
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = files,
            OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache",
        });

        var engine = app.Services.GetRequiredService<HudEngine>();
        var loop = app.Services.GetRequiredService<CaptureLoop>();
        var simulator = source as Simulator;
        if (simulator is not null) engine.LoadCharacters(Simulator.Others(DateTimeOffset.UtcNow));

        app.Map("/ws", async (HttpContext context) =>
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            Interlocked.Increment(ref _clients);
            try
            {
                await Talk(socket, engine, guides, professions, dungeons, simulator is not null, app.Lifetime.ApplicationStopping, context.RequestAborted);
            }
            finally
            {
                Interlocked.Decrement(ref _clients);
            }
        });

        app.MapGet("/api/debug", () =>
        {
            var debug = loop.Debug;
            var view = engine.View();
            return Results.Json(new
            {
                view,
                advice = Advice(view, guides),
                dungeon = Dungeon(view, dungeons),
                characters = engine.OtherCharacters(),
                stats = engine.Stats(),
                capture = new { debug.Detail, debug.CapturesPerSecond, debug.CaptureMilliseconds },
                image = debug.Image is { } i ? new { i.Width, i.Height, i.Bgra } : null,
                clients = Clients,
                lastRefusedOrigin = _lastRefusedOrigin,
                guides = $"{guides.Problem ?? $"{guides.Count} classes"}, {professions.Problem ?? $"{professions.Count} professions"}, {dungeons.Problem ?? $"{dungeons.Count} dungeons"}",
                simulatorActions = simulator is null ? null : Simulator.Actions,
            }, Json);
        });
        app.MapPost("/api/simulate/{action}", (string action) =>
        {
            if (simulator is null || !Simulator.Actions.Contains(action)) return Results.NotFound();
            simulator.Do(action);
            return Results.NoContent();
        });
        return app;
    }

    private static TrainerAdvice? Advice(HudView view, GuideBook<ClassGuide> guides) =>
        TrainerAdvice.For(guides.For(view.Character?.Class), view.Character?.Level, view.Trainer);

    private static DungeonRun? Dungeon(HudView view, GuideBook<DungeonGuide> dungeons) =>
        DungeonRun.For(dungeons.All, view.Run, view.Kills, view.Recipes?.Side);

    /// <summary>The map as a data address, because a packaged widget has no way to ask for a file with its key. Null without one.</summary>
    private static async Task<string?> Picture(string key)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "maps", $"{Path.GetFileName(key)}.webp");
        try
        {
            return File.Exists(path) ? $"data:image/webp;base64,{Convert.ToBase64String(await File.ReadAllBytesAsync(path))}" : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Any website can try to reach a local port. The Host check stops DNS rebinding and the Origin
    /// check stops pages other than ours. A packaged widget runs from local files, whose origin is "null",
    /// and a website can produce that too, so the widget also has to show the key it was built with.
    /// </summary>
    private static bool IsOurs(HttpRequest request, int port, string widgetKey)
    {
        string[] hosts = [$"127.0.0.1:{port}", $"localhost:{port}"];
        if (!hosts.Contains(request.Host.Value, StringComparer.OrdinalIgnoreCase)) return false;
        var origin = request.Headers.Origin.ToString();
        if (origin is "" || hosts.Any(h => origin.Equals($"http://{h}", StringComparison.OrdinalIgnoreCase)))
            return true;
        if (origin is ("null" or "file://") && request.Path == "/ws" && widgetKey.Length > 0
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(request.Query["key"].ToString()), Encoding.UTF8.GetBytes(widgetKey)))
            return true;
        _lastRefusedOrigin = origin;
        return false;
    }

    private static async Task Talk(WebSocket socket, HudEngine engine, GuideBook<ClassGuide> guides, GuideBook<ProfessionGuide> professions, GuideBook<DungeonGuide> dungeons, bool simulated, CancellationToken stopping, CancellationToken aborted)
    {
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(stopping, aborted);
        var listening = Listen(socket, engine, ended);
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
            byte[] last = [];
            var ticksSinceSend = 0;
            string? guideClass = null;
            HashSet<string> pictures = [];
            await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(new { professionGuides = professions.All }, Json), WebSocketMessageType.Text, true, ended.Token);
            do
            {
                var view = engine.View();
                // The guide is the biggest part and only changes with the class, so it travels on its own.
                if (view.Character?.Class is { } now && now != guideClass)
                {
                    guideClass = now;
                    var guide = JsonSerializer.SerializeToUtf8Bytes(new { guideClass, guide = guides.For(now) }, Json);
                    await socket.SendAsync(guide, WebSocketMessageType.Text, true, ended.Token);
                }
                var dungeon = Dungeon(view, dungeons);
                foreach (var wing in dungeon?.Wings ?? [])
                    if (wing.Map is not null && pictures.Add(wing.Key))
                        await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(new { mapOf = wing.Key, picture = await Picture(wing.Key) }, Json), WebSocketMessageType.Text, true, ended.Token);
                // The age only matters once data is stale; leaving it out keeps unchanged messages identical.
                if (view.Status != HudStatus.Stale) view = view with { AgeSeconds = null };
                var message = JsonSerializer.SerializeToUtf8Bytes(new { simulated, view.Status, view.AgeSeconds, view.Character, view.Rates, view.Vitals, view.Quests, view.Professions, view.Materials, view.Recipes, view.Step, view.Cooldowns, characters = engine.OtherCharacters(), dungeon, advice = Advice(view, guides) }, Json);
                // At least once a second, so the page can tell a quiet moment from a dead connection.
                if (++ticksSinceSend < 4 && message.AsSpan().SequenceEqual(last)) continue;
                await socket.SendAsync(message, WebSocketMessageType.Text, true, ended.Token);
                last = message;
                ticksSinceSend = 0;
            } while (await timer.WaitForNextTickAsync(ended.Token));
        }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
        ended.Cancel();
        await listening;
    }

    private static async Task Listen(WebSocket socket, HudEngine engine, CancellationTokenSource ended)
    {
        var buffer = new byte[256];
        try
        {
            while (true)
            {
                var received = await socket.ReceiveAsync(buffer, ended.Token);
                if (received.MessageType == WebSocketMessageType.Close) break;
                if (!received.EndOfMessage) continue;
                var command = Encoding.UTF8.GetString(buffer, 0, received.Count);
                if (command == "resetSession") engine.ResetSession();
                else if (command.StartsWith("forget:", StringComparison.Ordinal)) engine.ForgetCharacter(command["forget:".Length..]);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
        ended.Cancel();
    }
}
