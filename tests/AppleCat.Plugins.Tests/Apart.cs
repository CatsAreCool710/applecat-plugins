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

using System.Runtime.CompilerServices;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Core.Tests;

namespace AppleCat.Plugins.Tests;

/// <summary>
/// Keeps the tests away from what the user of this computer has. A plugin that is loaded looks at the
/// folders of the AI tools, so they are other ones here from before the first test until after the last.
/// </summary>
internal static class Apart
{
    /// <summary>Tests that change these folders, or look at them, go one after the other.</summary>
    public const string Folders = "Folders of the AI tools";

    public static string Folder { get; private set; } = "";

    [ModuleInitializer]
    internal static void Begin()
    {
        Folder = Directory.CreateTempSubdirectory("applecat-apart-").FullName;
        foreach (var name in new[] { "CLAUDE_CONFIG_DIR", "CODEX_HOME", "AIUSAGE_HOME" })
        {
            Environment.SetEnvironmentVariable(name, Path.Combine(Folder, name));
        }

        AppDomain.CurrentDomain.ProcessExit += static (_, _) =>
        {
            try
            {
                Directory.Delete(Folder, recursive: true);
            }
            catch (IOException)
            {
                // It is empty, or nearly.
            }
        };
    }

    /// <summary>
    /// Starts a plugin that was made here, in the place of a script. So it can ask what the test gives it
    /// instead of the players and browsers that are really open.
    /// </summary>
    public static Extension Start(TestApp t, IPlugin plugin, string name = "standin")
    {
        Assert.Null(t.App.Extensions.Save(name, "") ?? t.App.Extensions.Load(name, isPlugin: false));
        var it = t.App.Extensions.Find(name)!;
        plugin.Start(it);
        return it;
    }
}

[Collection(Apart.Folders)]
public sealed class ApartTests
{
    [Fact]
    public void No_plugin_here_can_find_what_the_AI_tools_of_the_user_wrote()
    {
        Assert.All(new[] { "CLAUDE_CONFIG_DIR", "CODEX_HOME", "AIUSAGE_HOME" }, name =>
        {
            var folder = Environment.GetEnvironmentVariable(name)!;
            Assert.StartsWith(Path.GetTempPath(), folder, StringComparison.OrdinalIgnoreCase);
            Assert.False(Directory.Exists(folder));
        });
        Assert.Null(AiUsage.Codex.OfUser().Read(DateTimeOffset.UtcNow));
        Assert.Null(AiUsage.ClaudeCode.OfUser().Read(DateTimeOffset.UtcNow));
    }
}
