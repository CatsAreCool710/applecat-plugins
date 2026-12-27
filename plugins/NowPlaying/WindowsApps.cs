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

using System.Runtime.InteropServices;

namespace NowPlaying;

/// <summary>The names in the Start menu, for those that only go by a number: browsers of the Firefox kind, and sites that were installed as an app.</summary>
internal static partial class WindowsApps
{
    private const string Installed = "._crx_";

    /// <summary>What a player calls itself is a site that a browser installed as an app.</summary>
    public static bool IsInstalledSite(string id) => id.Contains(Installed, StringComparison.OrdinalIgnoreCase);

    /// <summary>Firefox and its kin make a number from the folder that they are in.</summary>
    public static bool IsNumber(string id) => id.Length == 16 && id.All(char.IsAsciiHexDigit);

    /// <summary>The browser that plays it, when the player's name doesn't say that.</summary>
    public static string BrowserOf(string id) =>
        IsInstalledSite(id) ? WindowsNames.Of(id[..id.IndexOf(Installed, StringComparison.OrdinalIgnoreCase)]) : IsNumber(id) ? id : "";

    /// <summary>What it is called, or empty when it is known by its own name or Windows doesn't know it.</summary>
    public static string NameOf(string id)
    {
        if (!IsInstalledSite(id) && !IsNumber(id))
        {
            return "";
        }

        var kind = typeof(IShellItem).GUID;
        if (SHCreateItemFromParsingName(@"shell:AppsFolder\" + id, 0, ref kind, out var item) < 0 || item is null)
        {
            return "";
        }

        nint text = 0;
        try
        {
            return item.GetDisplayName(0, out text) < 0 ? "" : Marshal.PtrToStringUni(text)?.Trim() ?? "";
        }
        finally
        {
            Marshal.FreeCoTaskMem(text);
            _ = Marshal.ReleaseComObject(item);
        }
    }

    [ComImport]
    [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig]
        int BindToHandler(nint with, ref Guid what, ref Guid kind, out nint found);

        [PreserveSig]
        int GetParent(out nint parent);

        [PreserveSig]
        int GetDisplayName(int how, out nint name);
    }

    [DllImport("shell32", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string name, nint with, ref Guid kind, [MarshalAs(UnmanagedType.Interface)] out IShellItem? item);
}
