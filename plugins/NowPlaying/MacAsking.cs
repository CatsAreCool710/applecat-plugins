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

namespace NowPlaying;

/// <summary>
/// Asks macOS to let this program ask others, which it does once for each, and says what came of it.
/// It is only for when the user wants something that needs it.
/// </summary>
internal sealed class MacAsking(IMacPrograms programs)
{
    /// <summary>Long enough to read the question and answer it.</summary>
    private static readonly TimeSpan _patience = TimeSpan.FromMinutes(1);

    private readonly Lock _one = new();
    private Task _asking = Task.CompletedTask;

    /// <summary>Has the user answer for each of these that macOS hasn't asked about yet, one after the other.</summary>
    public async Task AskAsync(IReadOnlyList<MacProgram> of)
    {
        Task asking;
        lock (_one)
        {
            if (_asking.IsCompleted)
            {
                _asking = Task.Run(() =>
                {
                    foreach (var program in of.Where(p => programs.ConsentOf(p, asks: false) == MacConsent.Unknown))
                    {
                        programs.ConsentOf(program, asks: true);
                    }
                });
            }

            asking = _asking;
        }

        try
        {
            await asking.WaitAsync(_patience).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // The question stays open, and the next command goes by the answer.
        }
    }

    /// <summary>Why some of these can't be asked, or empty when all can.</summary>
    public string WhyNot(IReadOnlyList<MacProgram> of, Func<string, string> name)
    {
        string Those(MacConsent consent) => string.Join(" and ", of.Where(p => programs.ConsentOf(p, asks: false) == consent).Select(p => name(p.Name)));
        return Those(MacConsent.Refused) is { Length: > 0 } refused
            ? $"macOS doesn't let AppleCat ask {refused}. You can change that in System Settings, Privacy & Security, Automation"
            : Those(MacConsent.Unknown) is { Length: > 0 } open ? $"macOS wants to know first whether AppleCat may ask {open}. Answer it, then try again" : "";
    }
}
