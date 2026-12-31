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
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace NowPlaying;

/// <summary>
/// The windows of browsers and what they have open, asked for as a screen reader asks. Pages
/// themselves are never read, only their titles and addresses.
/// </summary>
internal static partial class WindowsPages
{
    private const uint Client = 0xFFFFFFFC;

    /// <summary>From a window of Firefox to the page in it.</summary>
    private const int Embeds = 0x1009;

    private const int Document = 15;
    private const int Tab = 37;
    private const int TextBox = 42;
    private const int Combo = 46;
    private const int TabList = 60;
    private const int Selected = 2;
    private const int Focused = 4;

    private static readonly string[] _firefoxes = ["firefox", "zen", "librewolf", "waterfox", "floorp"];
    private static readonly string[] _chromiums = ["chrome", "brave", "msedge", "vivaldi", "opera", "chromium", "thorium", "arc"];

    internal static bool IsFirefox(string program) => _firefoxes.Contains(program, StringComparer.OrdinalIgnoreCase);

    /// <summary>The windows of browsers, the one used last first, with the program of each.</summary>
    public static IReadOnlyList<(nint Window, string Title, string Program)> Windows(Func<string, bool>? isWanted = null)
    {
        var programs = new Dictionary<uint, string>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                var name = process.ProcessName;
                if ((IsFirefox(name) || _chromiums.Contains(name, StringComparer.OrdinalIgnoreCase)) && isWanted?.Invoke(name) != false)
                {
                    programs[(uint)process.Id] = name;
                }
            }
        }

        var found = new List<(nint, string, string)>();
        if (programs.Count > 0)
        {
            EnumWindows(
                (window, data) =>
                {
                    _ = GetWindowThreadProcessId(window, out var id);
                    if (programs.TryGetValue(id, out var program) && IsWindowVisible(window) && TitleOf(window) is { Length: > 0 } title)
                    {
                        found.Add((window, title, program));
                    }

                    return true;
                },
                0);
        }

        return found;
    }

    /// <summary>The address of the page that a window shows, or empty.</summary>
    public static string AddressOf(nint window, string program) => Either(OfPage(window, program), () => InAddressBar(window, unlessTyping: true));

    /// <summary>Chrome and its kin only tell about their pages while they work for a screen reader, and about their own window always.</summary>
    internal static string Either(string ofPage, Func<string?> inAddressBar) => ofPage.Length > 0 ? ofPage : Typed(inAddressBar() ?? "");

    private static string OfPage(nint window, string program)
    {
        try
        {
            return Shown(window, IsFirefox(program)) is { } page ? page.get_accValue(0) ?? "" : "";
        }
        catch (Exception e) when (IsUsual(e))
        {
            // It has no page, or closed just now.
            return "";
        }
    }

    /// <summary>Every tab of every browser, as far as they tell. A tab in the background often has no address.</summary>
    public static IReadOnlyList<Page> All(Func<string, string> nameOf, Func<string, bool>? isWanted = null, bool withIdentity = false)
    {
        var all = new List<Page>();
        var number = 0;
        foreach (var (window, title, program) in Windows(isWanted))
        {
            var browser = nameOf(program);
            var address = OfPage(window, program);
            var bare = WithoutBrowser(title);
            var isPrivate = IsPrivate(window, title);
            var tabs = new List<(string Name, bool IsSelected, string Id)>();
            if (Ask(window) is { } root)
            {
                var left = 4000;
                FindTabs(root, tabs, 0, ref left, withIdentity);
                address = Either(address, () => InAddressBar(window, unlessTyping: false));
            }

            if (tabs.Count == 0 && IsOnTop(window))
            {
                // A video in a small window of its own above the others, and not a page.
                continue;
            }

            var isFound = false;
            foreach (var (name, isSelected, id) in tabs)
            {
                var (its, isHeard) = Tidy(name);
                var isShown = isSelected && !isFound;
                isFound |= isShown;
                all.Add(new(its, isShown ? address : "", browser, number, isShown, isHeard, isPrivate) { Handle = window, TabId = id });
            }

            if (!isFound && (address.Length > 0 || tabs.Count == 0))
            {
                // An app made of a page has no tabs, and a browser can keep them to itself.
                all.Add(new(bare, address, browser, number, true, false, isPrivate) { Handle = window });
            }

            number++;
        }

        return all;
    }

    /// <summary>A tab's name has more than its title, such as how much memory it takes.</summary>
    internal static (string Title, bool IsHeard) Tidy(string name)
    {
        var isHeard = Heard().IsMatch(name);
        while (Added().Match(name) is { Success: true } more)
        {
            name = name[..more.Index];
        }

        return (name.Trim(), isHeard);
    }

    /// <summary>The title of a window without the name of the browser at its end.</summary>
    internal static string WithoutBrowser(string title)
    {
        var end = Math.Max(title.LastIndexOf(" - ", StringComparison.Ordinal), title.LastIndexOf(" \u2014 ", StringComparison.Ordinal));
        return end > 0 ? title[..end].Trim() : title.Trim();
    }

    /// <summary>
    /// Whether a window keeps no history. Each language has words of its own for it, so whatever
    /// a browser writes right after its name counts, apart from its editions.
    /// </summary>
    internal static bool IsPrivate(string title) => PrivateWindow().IsMatch(title) || AfterBrowser().IsMatch(title);

    /// <summary>The same, and also so when the browser doesn't tell.</summary>
    public static bool IsPrivate(nint window, string title) => IsPrivate(title) || NameOf(window) is not { Length: > 0 } name || IsPrivate(name);

    /// <summary>It stays above all others.</summary>
    private static bool IsOnTop(nint window) => (GetWindowLong(window, -20) & 8) != 0;

    // ---- Asking.

    private static void FindTabs(IAccessible from, List<(string, bool, string)> tabs, int depth, ref int left, bool withIdentity)
    {
        if (depth > 16 || left <= 0)
        {
            return;
        }

        foreach (var child in ChildrenOf(from))
        {
            left--;
            try
            {
                var role = child.get_accRole(0) as int? ?? 0;
                if (role == Tab)
                {
                    if (child.get_accName(0) is { Length: > 0 } name)
                    {
                        tabs.Add((name, ((child.get_accState(0) as int? ?? 0) & Selected) != 0, withIdentity ? TabId(child) : ""));
                    }
                }
                else if (role != Document)
                {
                    FindTabs(child, tabs, depth + 1, ref left, withIdentity);
                    if (role == TabList && tabs.Count > 0)
                    {
                        // Others are in panels, such as the settings of the browser.
                        left = 0;
                        return;
                    }
                }
            }
            catch (Exception e) when (IsUsual(e))
            {
                // This one is gone, and the others aren't.
            }
        }
    }

    /// <param name="unlessTyping">Nothing while the box has the focus, as another address can be half written in it.</param>
    private static string? InAddressBar(nint window, bool unlessTyping)
    {
        var left = 4000;
        return Ask(window) is { } root ? InAddressBar(root, 0, ref left, unlessTyping) : null;
    }

    /// <summary>What the box for addresses has in it, which is the first box to type in outside the page.</summary>
    private static string? InAddressBar(IAccessible from, int depth, ref int left, bool unlessTyping)
    {
        if (depth > 16)
        {
            return null;
        }

        foreach (var child in ChildrenOf(from))
        {
            if (--left <= 0)
            {
                return null;
            }

            try
            {
                var role = child.get_accRole(0) as int? ?? 0;
                if (role is TextBox or Combo && child.get_accValue(0) is { Length: > 0 } value)
                {
                    return unlessTyping && ((child.get_accState(0) as int? ?? 0) & Focused) != 0 ? "" : value;
                }

                if (role is not (Document or TabList) && InAddressBar(child, depth + 1, ref left, unlessTyping) is { } found)
                {
                    return found;
                }
            }
            catch (Exception e) when (IsUsual(e))
            {
                // This one is gone, and the others aren't.
            }
        }

        return null;
    }

    /// <summary>
    /// The box leaves out how an address begins, and can have words to search for in it. A name without
    /// a dot is on the user's own network, and has a port or a slash after it, which words don't.
    /// </summary>
    internal static string Typed(string value)
    {
        value = value.Trim();
        return value.Any(char.IsWhiteSpace) ? "" : value.Contains("://", StringComparison.Ordinal) ? value : Site().IsMatch(value) ? "https://" + value : "";
    }

    private static IEnumerable<IAccessible> ChildrenOf(IAccessible from)
    {
        int count;
        try
        {
            count = Math.Min(from.get_accChildCount(), 1000);
        }
        catch (Exception e) when (IsUsual(e))
        {
            yield break;
        }

        if (count <= 0)
        {
            yield break;
        }

        var children = new object?[count];
        if (AccessibleChildren(from, 0, count, children, out var got) < 0)
        {
            yield break;
        }

        foreach (var child in children.Take(got).OfType<IAccessible>())
        {
            yield return child;
        }
    }

    private static IAccessible? Shown(nint window, bool isFirefox)
    {
        if (isFirefox)
        {
            return Ask(window)?.accNavigate(Embeds, 0) as IAccessible;
        }

        // Each page of the others has a window of its own, and only that of the tab in front is shown.
        for (nint page = 0; (page = FindWindowEx(window, page, "Chrome_RenderWidgetHostHWND", null)) != 0;)
        {
            if (IsWindowVisible(page))
            {
                return Ask(page);
            }
        }

        return null;
    }

    private static string NameOf(nint window)
    {
        try
        {
            return Ask(window)?.get_accName(0) ?? "";
        }
        catch (Exception e) when (IsUsual(e))
        {
            return "";
        }
    }

    private static IAccessible? Ask(nint window)
    {
        var kind = typeof(IAccessible).GUID;
        return !IsHungAppWindow(window) && AccessibleObjectFromWindow(window, Client, ref kind, out var found) == 0 ? found as IAccessible : null;
    }

    private static bool IsUsual(Exception e) => e is COMException or InvalidCastException or NotImplementedException or ArgumentException or UnauthorizedAccessException;

    private static unsafe string TitleOf(nint window)
    {
        // This never waits for a program that hangs, since Windows keeps the titles itself.
        Span<char> text = stackalloc char[1024];
        fixed (char* at = text)
        {
            return new(text[..GetWindowText(window, at, text.Length)]);
        }
    }

    [GeneratedRegex(@"\s-\s(?:Audio playing|Audio muted|Memory usage\s-\s.*|High memory usage.*|Inactive tab.*|Part of group.*|Pinned|Unread.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Added();

    [GeneratedRegex(@"^(?:[\p{L}\p{N}_-]+(?:\.[\p{L}\p{N}_-]+)+(?::\d+)?(?:[/?#]|$)|(?:localhost|\[[0-9a-f:.]+\])(?:[:/?#]|$)|[\p{L}\p{N}_-]+(?::\d+(?:[/?#]|$)|/))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Site();

    [GeneratedRegex(@"\s-\sAudio playing\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Heard();

    [GeneratedRegex(@"\((?:Incognito|Private)\)|\[InPrivate\]|\bInPrivate\b|Private Browsing|\(Private Window|Private Window(?: with Tor)?\)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PrivateWindow();

    [GeneratedRegex(@"[-\u2014]\s(?:Mozilla Firefox|Firefox|Google Chrome|Chromium|Brave|Vivaldi|Opera(?: GX)?|LibreWolf|Waterfox|Floorp|Zen Browser)\s(?!-\s|Beta\b|Dev\b|Canary\b|Nightly\b|Developer Edition\b|Browser\b)\S[^-\u2014]*$", RegexOptions.CultureInvariant)]
    private static partial Regex AfterBrowser();

    private static string TabId(IAccessible child)
    {
        nint bytes = 0;
        try
        {
            if (child is IAccIdentity tab && tab.GetIdentityString(0, out bytes, out var size) == 0 && bytes != 0 && size is > 0 and <= 4096)
            {
                var id = new byte[size];
                Marshal.Copy(bytes, id, 0, size);
                return Convert.ToHexString(id);
            }
        }
        catch (Exception e) when (IsUsual(e))
        {
            // The browser doesn't give its tabs an identity.
        }
        finally
        {
            Marshal.FreeCoTaskMem(bytes);
        }

        return "";
    }

    [ComImport]
    [Guid("7852B78D-1CFD-41C1-A615-9C0C85960B5F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAccIdentity
    {
        [PreserveSig]
        int GetIdentityString(int child, out nint bytes, out int size);
    }

    /// <summary>The first members of it, in the order in which they are.</summary>
    [ComImport]
    [Guid("618736E0-3C3D-11CF-810C-00AA00389B71")]
    [InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IAccessible
    {
        [return: MarshalAs(UnmanagedType.IDispatch)]
        object? get_accParent();

        int get_accChildCount();

        [return: MarshalAs(UnmanagedType.IDispatch)]
        object? get_accChild(object child);

        [return: MarshalAs(UnmanagedType.BStr)]
        string? get_accName(object child);

        [return: MarshalAs(UnmanagedType.BStr)]
        string? get_accValue(object child);

        [return: MarshalAs(UnmanagedType.BStr)]
        string? get_accDescription(object child);

        object? get_accRole(object child);

        object? get_accState(object child);

        [return: MarshalAs(UnmanagedType.BStr)]
        string? get_accHelp(object child);

        int get_accHelpTopic([MarshalAs(UnmanagedType.BStr)] out string? file, object child);

        [return: MarshalAs(UnmanagedType.BStr)]
        string? get_accKeyboardShortcut(object child);

        object? get_accFocus();

        object? get_accSelection();

        [return: MarshalAs(UnmanagedType.BStr)]
        string? get_accDefaultAction(object child);

        void accSelect(int flags, object child);

        void accLocation(out int left, out int top, out int width, out int height, object child);

        object? accNavigate(int direction, object from);
    }

    private delegate bool OnWindow(nint window, nint data);

    [DllImport("user32", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(nint window, int what);

    [DllImport("oleacc")]
    private static extern int AccessibleObjectFromWindow(nint window, uint what, ref Guid kind, [MarshalAs(UnmanagedType.Interface)] out object? found);

    [DllImport("oleacc")]
    private static extern int AccessibleChildren(IAccessible from, int first, int count, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] object?[] children, out int got);

    [DllImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(OnWindow each, nint data);

    [LibraryImport("user32")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint process);

    [LibraryImport("user32", EntryPoint = "GetWindowTextW")]
    private static unsafe partial int GetWindowText(nint window, char* text, int length);

    [LibraryImport("user32", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowEx(nint parent, nint after, string kind, string? title);

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsHungAppWindow(nint window);
}
