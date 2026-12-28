// Plugins for AppleCat
// Copyright (C) 2026 Jeremiah Ticket
//
// This program is free software: you can redistribute it and/or modify it under
// the terms of the GNU General Public License as published by the Free Software
// Foundation, either version 3 of the License, or (at your option) any later
// version.
//
// This program is distributed in the hope that it will be useful, but WITHOUT ANY
// WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A
// PARTICULAR PURPOSE. See the GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License along with
// this program. If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.RegularExpressions;
using AppleCat.Core.Extensions;
using AppleCat.Core.Tests;

namespace AppleCat.Plugins.Tests;

/// <summary>What every plugin here has to have.</summary>
public sealed class RulesTests : IDisposable
{
    private static readonly string _root = Root();
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-test-").FullName;

    /// <summary>Variables that say what others say too, such as the artist, which is in the track.</summary>
    private static readonly Dictionary<string, string> _twice = new()
    {
        ["AiUsage"] = "hours week reset contexttokens",
        ["BrowserExtras"] = "pages browsers",
        ["NowPlaying"] = "artist title length position playedon",
        ["RoomTemps"] = "temps humidities names count rooms climate mode target",
        ["SystemInfo"] = "boardmaker boardname boardversion biosmaker biosversion biosdate screen download upload received sent",
    };

    public static TheoryData<string> Plugins => [.. Directory.EnumerateDirectories(Path.Combine(_root, "plugins")).Where(d => File.Exists(Path.Combine(d, "package.json"))).Select(d => Path.GetFileName(d)!)];

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static string Root()
    {
        var folder = AppContext.BaseDirectory;
        if (Environment.GetEnvironmentVariable("APPLECAT_PLUGINS") is { Length: > 0 } own)
        {
            return own;
        }

        folder = Path.GetDirectoryName(Here())!;
        while (!File.Exists(Path.Combine(folder, "applecat-plugins.slnx")))
        {
            folder = Path.GetDirectoryName(folder) ?? throw new DirectoryNotFoundException("The repository isn't there");
        }

        return folder;
    }

    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string file = "") => file;

    [Theory]
    [MemberData(nameof(Plugins))]
    public void Every_plugin_has_a_changelog_with_what_its_package_says(string name)
    {
        var folder = Path.Combine(_root, "plugins", name);
        using var package = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "package.json")));
        var log = File.ReadAllText(Path.Combine(folder, "CHANGELOG.md")).ReplaceLineEndings("\n");
        var newest = Regex.Match(log, "^## (.+)$", RegexOptions.Multiline).Groups[1].Value;
        Assert.Equal(package.RootElement.GetProperty("version").GetString(), newest);
        Assert.All(package.RootElement.GetProperty("changes").EnumerateArray(), change =>
        {
            var part = log[log.IndexOf($"## {change.GetProperty("version").GetString()}\n", StringComparison.Ordinal)..];
            Assert.All(change.GetProperty("what").EnumerateArray(), what => Assert.Contains($"- {what.GetString()}\n", part, StringComparison.Ordinal));
        });
        Assert.Contains($"(plugins/{name}/README.md)", File.ReadAllText(Path.Combine(_root, "README.md")), StringComparison.Ordinal);
    }

    /// <summary>Its commands, variables and settings, by the names that people see.</summary>
    [Theory]
    [MemberData(nameof(Plugins))]
    public void Every_plugin_has_a_README_with_all_that_it_adds(string name) => OneThread.Run(async () =>
    {
#if !WINDOWS
        using (var package = JsonDocument.Parse(File.ReadAllText(Path.Combine(_root, "plugins", name, "package.json"))))
        {
            Assert.SkipWhen(package.RootElement.TryGetProperty("systems", out var systems) && !systems.EnumerateArray().Any(s => s.GetString() != "windows"), "Only for Windows");
        }
#endif

        var type = AppDomain.CurrentDomain.GetAssemblies().Concat(Directory.EnumerateFiles(AppContext.BaseDirectory, name + ".dll").Select(System.Reflection.Assembly.LoadFrom))
            .First(a => a.GetName().Name == name).GetExportedTypes().Single(t => typeof(IPlugin).IsAssignableFrom(t));
        await using var t = new TestApp(folder: Path.Combine(_folder, "data"));
        var it = PluginTests.Install(t, type, _folder);
        var text = File.ReadAllText(Path.Combine(_root, "plugins", name, "README.md"));
        var missing = it.Commands.Select(c => "/" + c.Command.Name).Concat(it.Variables.Select(v => $"${it.VariableSpace}.{v.Name}")).Concat(it.OwnSettings.Select(s => s.Label.Split(" (")[0].Split(':')[0]))
            .Where(n => !text.Contains(n, StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.True(missing.Count == 0, $"{name}'s README doesn't have {string.Join(", ", missing)}");

        // A preset called Everything has every variable, apart from those that would tell the same twice.
        var everything = string.Join(' ', it.OwnSettings.SelectMany(s => s.Presets).Where(p => p.Name.StartsWith("Everything", StringComparison.Ordinal)).Select(p => p.Value));
        if (everything.Length > 0)
        {
            var twice = _twice.GetValueOrDefault(name, "").Split(' ');
            var left = it.Variables.Select(v => v.Name).Except(twice).Where(v => !Regex.IsMatch(everything, $@"\${v}(?![a-z])")).ToList();
            Assert.True(left.Count == 0, $"Everything in {name} leaves out {string.Join(", ", left)}");
        }

        // What people have saved goes on working after an update. The library of BrowserExtras that isn't for Windows is for the Mac.
        CheckNames(it, name, isMac: OperatingSystem.IsMacOS() || (name == "BrowserExtras" && !IsForWindows));
    });

#if WINDOWS
    private const bool IsForWindows = true;
#else
    private const bool IsForWindows = false;
#endif

    /// <summary>A Mac has a list of its own for the plugins that offer less or more there.</summary>
    private static void CheckNames(Extension it, string name, bool isMac)
    {
        var ofMac = Path.Combine(_root, "tests", "saved-names-mac.txt");
        SavedNames.Check(isMac && File.ReadLines(ofMac).Any(l => l.StartsWith(name + " ", StringComparison.Ordinal)) ? ofMac : Path.Combine(_root, "tests", "saved-names.txt"), name + " ",
        [
            .. it.Commands.Select(c => $"{name} /{c.Command.Name}"),
            .. it.Variables.Select(v => $"{name} ${it.VariableSpace}.{v.Name}"),
            .. it.Settings.Select(s => (Name: s.Name.Replace(it.Name + ".", name + ".", StringComparison.Ordinal), s.Choices, s.IsSwitch))
                .SelectMany(s => s.Choices.Where(_ => !s.IsSwitch).Select(c => $"{name} {s.Name} = {c}").Append($"{name} {s.Name}")),
        ]);
    }
}
