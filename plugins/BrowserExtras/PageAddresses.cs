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

namespace BrowserExtras;

/// <summary>The address of a page, as it can be told to others.</summary>
internal static class PageAddresses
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

    private static readonly string[] _private = [".local", ".localhost", ".lan", ".home", ".internal", ".intranet", ".home.arpa", ".test"];

    /// <summary>The address without traces. Null with the reason when others can't use it or shouldn't have it.</summary>
    public static (string? Address, string WhyNot) Clean(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
        {
            return (null, address.Length == 0 ? "The browser doesn't tell its address" : "It isn't a page on the web");
        }

        if (uri.HostNameType != UriHostNameType.Dns || !uri.Host.Contains('.', StringComparison.Ordinal) || Array.Exists(_private, p => uri.Host.EndsWith(p, StringComparison.OrdinalIgnoreCase)))
        {
            return (null, "It is on your own network, where others can't open it");
        }

        var parts = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
        if (uri.UserInfo.Length > 0 || Array.Exists(parts, IsSecret) || uri.AbsolutePath.Split(';').Skip(1).Any(IsSecret) || uri.Fragment.TrimStart('#').Split('&').Any(p => p.Contains('=', StringComparison.Ordinal) && IsSecret(p)))
        {
            return (null, "Its address has something like a password in it");
        }

        var rest = string.Join('&', parts.Where(p => Name(p) is var name && !_traces.Contains(name) && !name.StartsWith("utm_", StringComparison.OrdinalIgnoreCase)));
        return ($"{uri.Scheme}://{uri.Authority}{uri.AbsolutePath}{(rest.Length > 0 ? "?" + rest : "")}{uri.Fragment}", "");
    }

    private static string Name(string part) => Uri.UnescapeDataString(part.Split('=')[0]);

    private static bool IsSecret(string part)
    {
        var name = Name(part);
        if (_traces.Contains(name))
        {
            // It is left out anyway.
            return false;
        }

        var words = name.Split(['-', '_', '.', '[', ']'], StringSplitOptions.RemoveEmptyEntries);
        var plain = string.Concat(words);
        return Array.Exists(_secrets, s => plain.Contains(s, StringComparison.OrdinalIgnoreCase)) || words.Any(w => _secretWords.Contains(w, StringComparer.OrdinalIgnoreCase))
            || IsRandom(Uri.UnescapeDataString(part[(part.IndexOf('=', StringComparison.Ordinal) + 1)..]));
    }

    /// <summary>Something long that nobody could have typed is likelier a key than the name of something.</summary>
    private static bool IsRandom(string value) => value.StartsWith("eyJ", StringComparison.Ordinal)
        || (value.Length >= 32 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '+' or '/' or '=') && value.Count(char.IsAsciiDigit) >= 4 && value.Any(char.IsAsciiLetter) && value.Count(c => c is '-' or '_') < 3);
}
