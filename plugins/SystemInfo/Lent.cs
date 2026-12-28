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

namespace SystemInfo;

/// <summary>
/// Something from outside .NET that can be let go of while other threads still ask it things, such as
/// when the plugin is unloaded during a long list. Letting go waits for the question that is being
/// asked, and nothing is asked of it after that.
/// </summary>
internal sealed class Lent<T>(Func<T?> find, Action<T> letGo) : IDisposable
    where T : struct
{
    private readonly Lock _asking = new();
    private T? _its;
    private bool _isLookedFor;
    private bool _isOver;

    /// <summary>What it answers, or nothing when there is none, or not any more.</summary>
    public TAnswer? Ask<TAnswer>(Func<T, TAnswer?> question)
    {
        lock (_asking)
        {
            if (_isOver)
            {
                return default;
            }

            if (!_isLookedFor)
            {
                (_its, _isLookedFor) = (find(), true);
            }

            return _its is { } it ? question(it) : default;
        }
    }

    public void Dispose()
    {
        lock (_asking)
        {
            if (!_isOver && _its is { } it)
            {
                letGo(it);
            }

            (_its, _isOver) = (null, true);
        }
    }
}
