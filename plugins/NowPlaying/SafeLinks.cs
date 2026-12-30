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

using System.Text.RegularExpressions;
using AppleCat.Core;

namespace NowPlaying;

/// <summary>
/// The address of a page, as it can be told to others: without what sites add to follow someone, and
/// not at all when it can let others in as the user, or leads to something that was only meant for who
/// has the link. Nobody can know every site, so what looks like a key counts as one.
/// </summary>
internal static partial class SafeLinks
{
    /// <summary>What sites add to know where someone came from. The page is the same without them.</summary>
    private static readonly HashSet<string> _traces = new(StringComparer.OrdinalIgnoreCase)
    {
        "fbclid", "gclid", "dclid", "gbraid", "wbraid", "msclkid", "yclid", "twclid", "ttclid", "igsh", "igshid", "mc_cid", "mc_eid", "_ga", "_gl", "_hsenc", "_hsmi",
        "mkt_tok", "vero_id", "wickedid", "oly_enc_id", "oly_anon_id", "ref_src", "ref_url", "si", "feature", "pp", "cvid", "ocid", "spm", "scm",
        "ved", "ei", "gs_lp", "gs_lcrp", "sca_esv", "sclient", "aqs", "oq", "sourceid", "sxsrf", "usg", "iflsig", "uact", "form", "ghc", "_trksid", "_trkparms", "pf_rd_r", "pf_rd_p", "pd_rd_r", "pd_rd_w", "pd_rd_wg", "crid", "sprefix", "qid",
    };

    /// <summary>These can let someone else in as the user, so an address with one is told to nobody.</summary>
    private static readonly string[] _secrets = ["token", "session", "sessid", "password", "passwd", "secret", "apikey", "accesskey", "signature", "jwt", "credential", "authkey", "authorization", "ticket", "nonce", "saml"];

    /// <summary>These only by themselves, since they are parts of harmless words too.</summary>
    private static readonly string[] _secretWords = ["sid", "pwd", "pw", "pass", "auth", "oauth", "key", "sig", "otp", "code", "sess", "hmac", "policy", "expires", "invite"];

    /// <summary>A part of a path that is followed by something that isn't for others, whatever that looks like.</summary>
    private static readonly HashSet<string> _doors = new(StringComparer.OrdinalIgnoreCase)
    {
        "token", "session", "sessionid", "sessid", "reset", "resetpassword", "passwordreset", "password", "passwd", "secret", "jwt", "invite", "invitation", "magiclink", "apikey", "accesstoken",
    };

    /// <summary>The same when what follows looks like a key. Without one these are pages like any other.</summary>
    private static readonly HashSet<string> _maybeDoors = new(StringComparer.OrdinalIgnoreCase)
    {
        "token", "tokens", "session", "sessions", "reset", "password", "secret", "secrets", "invite", "invites", "invitation", "invitations", "magic", "auth", "oauth", "sso", "login", "signin", "signup", "register",
        "verify", "verification", "confirm", "confirmation", "activate", "activation", "unsubscribe", "account", "share", "shared", "private", "unlisted", "download", "downloads", "key", "keys",
    };

    /// <summary>The address without traces. Null with the reason when others can't use it or shouldn't have it.</summary>
    public static (string? Address, string WhyNot) Clean(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
        {
            return (null, address.Length == 0 ? "The browser doesn't tell its address" : "It isn't a page on the web");
        }

        // A name with a dot at its end is the same name.
        var host = uri.Host.TrimEnd('.');
        if (uri.HostNameType != UriHostNameType.Dns || !LinkPreviews.IsPublicName(host) || host.EndsWith(".onion", StringComparison.OrdinalIgnoreCase))
        {
            return (null, "It is on your own network, where others can't open it");
        }

        var parts = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
        var fragment = uri.Fragment;
        if (IsVideo(host, uri.AbsolutePath))
        {
            // Only the video itself. The list that it is in can be someone's own, and the rest says where they are in it.
            parts = [.. parts.Where(p => Name(p) == "v")];
            fragment = "";
        }

        if (uri.UserInfo.Length > 0 || Array.Exists(parts, IsSecret) || IsSecretPath(uri.AbsolutePath) || IsSecretFragment(fragment.TrimStart('#')) || IsUnlistedVideo(host, uri.AbsolutePath, parts))
        {
            return (null, "Its address has something like a password or a key in it");
        }

        var rest = string.Join('&', parts.Where(p => !IsTraceOn(host, Name(p))));
        return ($"{uri.Scheme}://{uri.Authority}{uri.AbsolutePath}{(rest.Length > 0 ? "?" + rest : "")}{fragment}", "");
    }

    /// <summary>Whether it is a video on YouTube, in any of the ways to write that.</summary>
    private static bool IsVideo(string host, string path) =>
        host.Equals("youtu.be", StringComparison.OrdinalIgnoreCase)
        || ((host.Equals("youtube.com", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase))
            && (path == "/watch" || path.StartsWith("/shorts/", StringComparison.Ordinal) || path.StartsWith("/live/", StringComparison.Ordinal)));

    /// <summary>
    /// Whether it is a video on Vimeo that only opens with its link, which has a key after the number of the
    /// video: vimeo.com/123456789/0a1b2c3d4e, or ?h=0a1b2c3d4e in a player.
    /// </summary>
    private static bool IsUnlistedVideo(string host, string path, string[] parts)
    {
        if (!host.Equals("vimeo.com", StringComparison.OrdinalIgnoreCase) && !host.EndsWith(".vimeo.com", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var all = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToList();
        return Array.Exists(parts, p => Name(p).Equals("h", StringComparison.OrdinalIgnoreCase))
            || all.Zip(all.Skip(1)).Any(p => p.First.All(char.IsAsciiDigit) && p.Second.All(char.IsAsciiHexDigit));
    }

    private static string Name(string part) => Uri.UnescapeDataString(part.Split('=')[0]);

    private static bool IsTraceOn(string host, string name)
    {
        bool On(string site) => host.Equals(site, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + site, StringComparison.OrdinalIgnoreCase);
        bool Regional(string site)
        {
            if (On(site + ".com"))
            {
                return true;
            }

            var dot = host.LastIndexOf('.');
            if (dot < 0 || host.Length - dot != 3 || !char.IsAsciiLetter(host[dot + 1]) || !char.IsAsciiLetter(host[dot + 2]))
            {
                return false;
            }

            var country = host[dot..];
            return On(site + country) || On(site + ".co" + country) || On(site + ".com" + country);
        }

        return name.ToLowerInvariant() switch
        {
            "si" or "feature" or "pp" => On("youtube.com") || On("youtu.be") || On("spotify.com"),
            "form" or "cvid" => On("bing.com"),
            "ei" => Regional("google"),
            "qid" => Regional("amazon"),
            _ => IsTrace(name),
        };
    }

    private static bool IsTrace(string name) => _traces.Contains(name) || name.StartsWith("utm_", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether one of a=b is a secret, by its name or by what it looks like.</summary>
    private static bool IsSecret(string part)
    {
        var name = Name(part);
        if (IsTrace(name))
        {
            // It is left out anyway.
            return false;
        }

        var words = name.Split(['-', '_', '.', '[', ']'], StringSplitOptions.RemoveEmptyEntries);
        var plain = string.Concat(words);
        return Array.Exists(_secrets, s => plain.Contains(s, StringComparison.OrdinalIgnoreCase)) || words.Any(w => _secretWords.Contains(w, StringComparer.OrdinalIgnoreCase))
            || IsLongKey(Uri.UnescapeDataString(part[(part.IndexOf('=', StringComparison.Ordinal) + 1)..]));
    }

    private static bool IsSecretPath(string path)
    {
        // Such as /cats;jsessionid=5
        if (path.Split('/').Any(p => p.Split(';').Skip(1).Any(IsSecret)))
        {
            return true;
        }

        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(p => Uri.UnescapeDataString(p.Split(';')[0])).ToList();
        for (var i = 0; i < parts.Count; i++)
        {
            var before = i > 0 ? parts[i - 1] : "";
            var words = before.Split(['-', '_', '.'], StringSplitOptions.RemoveEmptyEntries);

            // The name of a version of some code is long too, and there for everyone who sees the code.
            var isCode = before is "commit" or "commits" or "blob" or "tree" or "blame" or "raw" or "src" && parts[i].Length is 40 or 64 && parts[i].All(char.IsAsciiHexDigitLower);
            if (_doors.Contains(string.Concat(words)) || (words.Length is > 0 and <= 3 && words.Any(_maybeDoors.Contains) && IsKey(parts[i])) || (!isCode && IsLongKey(parts[i])))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// What follows # is never sent to the site, so some keep a key there that only the ones with the link
    /// have. The name of a heading is made of words. Others have a path of their own there.
    /// </summary>
    private static bool IsSecretFragment(string fragment)
    {
        var (path, query) = fragment.Split('?', 2) is [var first, var second] ? (first, second) : (fragment, "");
        return $"{path}&{query}".Split('&').Any(p => p.Contains('=', StringComparison.Ordinal) && IsSecret(p)) || IsSecretPath(path) || Uri.UnescapeDataString(fragment).Split(['/', '&', '=', '?', ',', '!', '|', ':'], StringSplitOptions.RemoveEmptyEntries).Any(IsKey);
    }

    /// <summary>Something long that nobody could have typed is likelier a key than the name of something. The numbers of videos, tracks and channels are shorter.</summary>
    private static bool IsLongKey(string text) => text.StartsWith("eyJ", StringComparison.Ordinal) || Uuid().IsMatch(text)
        || (text.Count(c => c is '-' or '_') < 3 && IsMixed(string.Concat(text.Where(c => c is not ('-' or '_' or '+' or '/' or '='))), 25))
        || Pieces(text).Any(p => IsMixed(p, 25));

    /// <summary>The same for something shorter, where a key is likely.</summary>
    private static bool IsKey(string text) => IsLongKey(text) || Pieces(text).Any(p => IsMixed(p, 12));

    private static string[] Pieces(string text) => NoLetter().Split(text);

    /// <summary>Whether it goes back and forth between small letters, capitals and digits, as no word or number does.</summary>
    private static bool IsMixed(string text, int least)
    {
        if (text.Length < least || !text.All(char.IsAsciiLetterOrDigit) || !text.Any(char.IsAsciiLetter))
        {
            return false;
        }

        static int Kind(char c) => char.IsAsciiDigit(c) ? 0 : char.IsAsciiLetterUpper(c) ? 1 : 2;
        var changes = text.Zip(text.Skip(1)).Count(p => Kind(p.First) != Kind(p.Second));

        // Without digits it has to be more, since names can have a capital at each word.
        return changes >= text.Length * (text.Any(char.IsAsciiDigit) ? 0.3 : 0.5) || (text.Length >= 16 && text.Count(char.IsAsciiDigit) >= 4 && text.All(char.IsAsciiHexDigit));
    }

    [GeneratedRegex("[^A-Za-z0-9]+")]
    private static partial Regex NoLetter();

    [GeneratedRegex("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", RegexOptions.IgnoreCase)]
    private static partial Regex Uuid();
}
