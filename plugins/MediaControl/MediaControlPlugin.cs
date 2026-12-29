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

using System.Globalization;
using AppleCat.Core;
using AppleCat.Core.Extensions;

namespace MediaControl;

/// <summary>Controls the player that is open on this computer. Nobody else hears of it.</summary>
public sealed class MediaControlPlugin : IPlugin, IDisposable
{
    private readonly MediaCommands _commands;
    private readonly ExtensionSetting _player = new("player", "Player to control, such as Spotify (blank for whichever plays)");
    private Func<string> _ignored = static () => "";
    private Func<string> _step = static () => "10";
    private Func<string> _volumeStep = static () => "10";
    private Func<string> _says = static () => "track";
    private Func<string> _which = static () => "";
    private IReadOnlyList<string> _known = [];

    /// <summary>The browsers of a Mac can't be controlled, so none is named there.</summary>
    internal bool IsMac { get; init; } = OperatingSystem.IsMacOS();

    /// <summary>Finds the players of this computer. Tests have others.</summary>
    internal Func<Task<IReadOnlyList<IPlayer>>> Find { get; init; } = Players.FindAsync;

    public MediaControlPlugin() => _commands = new(() => Task.Run(() => Find()), TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(200), Players.WhyNot);

    public void Start(Extension applecat)
    {
        ArgumentNullException.ThrowIfNull(applecat);
        applecat.Title = "Media control";
        applecat.Help = HelpText.All;
        Players.Start();
        _which = applecat.AddSetting(_player);
        _ignored = applecat.AddSetting(new ExtensionSetting("ignored_players", IsMac ? "Players to leave alone, such as VLC, Spotify" : "Players to leave alone, such as Brave, Edge"));
        _step = applecat.AddSetting(new ExtensionSetting("step", "Forward and back go by (seconds)", "10") { Kind = ExtensionSettingKind.Number, Least = 1, Most = 3600 });
        _volumeStep = applecat.AddSetting(new ExtensionSetting("volume_step", "Volume up and down change it by (percent)", "10") { Kind = ExtensionSettingKind.Number, Least = 1, Most = 100 });
        _says = applecat.AddSetting(new ExtensionSetting("says", "What you hear after a command", "track")
        {
            Kind = ExtensionSettingKind.Choice,
            Choices = ["track", "brief", "nothing"],
            ChoiceLabels = ["What was done, and the new track", "What was done", "Only problems, and what you asked for"],
        });
        applecat.AddCommand(
            "media", "[play, pause, toggle, stop, next, prev, forward, back, seek TIME, volume 0-100, mute, shuffle, repeat, speed, list, use NAME or settings] [-player NAME]",
            "Controls the music or video that plays on this computer. Alone, it tells you what plays. Only you hear it",
            c => RunAsync(applecat, c.Rest, c.Show),
            (_, words) => words.Count == 1 ? MediaCommands.Words : words[^1].Equals("-player", StringComparison.OrdinalIgnoreCase) ? _known : words[1].ToUpperInvariant() switch
            {
                "REPEAT" => ["off", "track", "all", "-player"],
                "SHUFFLE" => ["on", "off", "-player"],
                "VOLUME" => ["up", "down", "-player"],
                "SPEED" => ["normal", "-player"],
                "USE" => ["auto", .. _known],
                "LIST" or "SETTINGS" => null,
                _ => ["-player"],
            });
        foreach (var (name, title, what) in new[]
        {
            ("media_toggle", "Play or pause", "toggle"), ("media_next", "Next track", "next"), ("media_previous", "Previous track", "prev"),
            ("media_stop", "Stop", "stop"), ("media_louder", "Louder", "volume up"), ("media_quieter", "Quieter", "volume down"),
        })
        {
            applecat.AddAction(new ExtensionAction(name, title, target => _ = RunAsync(applecat, what)) { Place = ActionPlace.Extras, Group = "Media" });
        }
    }

    public void Dispose() => Players.Stop();

    private async Task<bool> RunAsync(Extension applecat, string text, Action<string>? show = null)
    {
        var what = text.TrimStart().Split(' ')[0].ToUpperInvariant();
        if (what == "SETTINGS")
        {
            applecat.OpenSettings();
            return true;
        }

        MediaAnswer answer;
        try
        {
            answer = await _commands.RunAsync(text, new MediaChoices
            {
                Player = _which().Trim(),
                Ignored = _ignored().Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
                Step = int.Parse(_step(), CultureInfo.InvariantCulture),
                VolumeStep = int.Parse(_volumeStep(), CultureInfo.InvariantCulture),
                TellsTrack = _says() == "track",
            });
        }
        catch (Exception e)
        {
            // The system's own part of this failed. The user shouldn't be left without an answer.
            answer = new(false, "The players can't be controlled now: " + e.Message);
        }

        if (answer.Player is { } chosen)
        {
            applecat.Change(_player, chosen);
        }

        foreach (var line in answer.Lines)
        {
            show?.Invoke(line);
        }

        if (answer.Lines.Count > 0)
        {
            _known = [.. answer.Lines.Select(l => l.Split(',')[0])];
        }

        // What was asked for is always told.
        if (!answer.IsDone || answer.IsAsked || _says() != "nothing")
        {
            applecat.App.Announcer.Answer(answer.Text);
        }

        return answer.IsDone;
    }
}
