using System.ComponentModel;
using System.Diagnostics;
using EdgeHud.Core;

namespace EdgeHud.Tests;

/// <summary>Runs the real addon code in LuaJIT and decodes what it paints. Skipped without luajit on the PATH.</summary>
public class AddonTests
{
    private static readonly string Root = FindRoot();

    private static string FindRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !Directory.Exists(Path.Combine(folder.FullName, "addon", "EdgeHUD"))) folder = folder.Parent;
        return folder?.FullName ?? throw new DirectoryNotFoundException("The repository root was not found.");
    }

    private static (int ExitCode, string Output)? RunLua(string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("luajit", $"addon/tests/run.lua {arguments}")
            {
                WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            })!;
            var errors = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, output + errors.Result);
        }
        catch (Win32Exception)
        {
            return null;
        }
    }

    [Fact]
    public void The_addons_own_tests_pass()
    {
        if (RunLua("") is not { } result) return;
        Assert.True(result.ExitCode == 0, result.Output);
    }

    [Fact]
    public void The_companion_reads_what_the_addon_paints()
    {
        if (RunLua("export") is not { } result) return;
        Assert.True(result.ExitCode == 0, result.Output);

        var messages = new Dictionary<string, CharacterSnapshot>();
        var assembler = new MessageAssembler();
        foreach (var line in result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var (name, cells) = (line.Split(' ')[0], line.Split(' ')[1]);
            Assert.Equal(Protocol.Columns * Protocol.Rows, cells.Length);
            var image = new PixelImage(460, 30);
            for (var i = 0; i < cells.Length; i++)
                for (var pixel = 0; pixel < 9; pixel++)
                {
                    var x = 30 + i % Protocol.Columns * 3 + pixel % 3;
                    var o = ((8 + i / Protocol.Columns * 3 + pixel / 3) * image.Width + x) * 4;
                    var color = cells[i] - '0';
                    image.Bgra[o] = (byte)((color & 1) * 255);
                    image.Bgra[o + 1] = (byte)((color >> 1 & 1) * 255);
                    image.Bgra[o + 2] = (byte)((color >> 2 & 1) * 255);
                }
            Assert.Equal(Reject.None, new StripDecoder().Decode(image, 30, 8, out var frame));
            if (assembler.Add(frame!) is { } payload) messages[name] = Protocol.DecodeCharacter(payload)!;
        }

        Assert.Equal(ProtocolTests.Sample, messages["sample"]);
        Assert.Equal(new CharacterSnapshot { Realm = "Testrealm", Level = 23, XpMax = 27_400, Subzone = "Raven Hill", LevelCap = 60 }, messages["hidden"]);
        var text = new string('é', 24);
        Assert.Equal(ProtocolTests.Sample with { Name = text, Realm = text, Zone = text, Subzone = text, Rested = 0 }, messages["long"]);
    }
}
