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

/// <summary>One player as it is now.</summary>
internal sealed record MacPlayer(MacProgram Program, Playing Its)
{
    public bool IsMuted { get; init; }
}

/// <summary>
/// Asks the players that take questions, each in its own words, and goes by what Music and Spotify
/// announce where they don't answer.
/// </summary>
internal sealed class MacPlayers(IMacPrograms programs, Func<MacProgram, Announced?> news)
{
    /// <summary>The players that can be asked, and how each is called here.</summary>
    private static readonly Dictionary<string, string> _names = new(StringComparer.Ordinal)
    {
        ["Music"] = "Apple Music",
        ["Spotify"] = "Spotify",
        ["TV"] = "Apple TV",
        ["VLC"] = "VLC",
        ["QuickTime Player"] = "QuickTime Player",
    };

    public const string Playing = "kPSP";
    private const string Stopped = "kPSS";

    /// <summary>VLC goes to twice as loud as usual, which is 512.</summary>
    public const double VlcFull = 256;

    private readonly MacAsking _asking = new(programs);

    public static string NameOf(string program) => _names.GetValueOrDefault(program, program);

    /// <summary>What Spotify calls spotify:track:ID, as an address that others can open.</summary>
    public static string SpotifyAddress(string id) => id.Split(':') is ["spotify", "track" or "episode", { Length: > 0 } its] parts && its.All(char.IsAsciiLetterOrDigit)
        ? $"https://open.spotify.com/{parts[1]}/{its}" : "";

    /// <summary>Has macOS ask the user about the players that are open, where it hasn't yet.</summary>
    public Task AllowAsync() => _asking.AskAsync(programs.Running(_names.Keys));

    /// <summary>Why the players that are open can't be asked, or empty. With a name, only for players of that name.</summary>
    public string WhyNot(string name = "") =>
        _asking.WhyNot([.. programs.Running(_names.Keys).Where(p => NameOf(p.Name).Contains(name, StringComparison.OrdinalIgnoreCase))], NameOf);

    /// <summary>What every player has open. One that takes longer than <paramref name="patience"/> tells less.</summary>
    public async Task<IReadOnlyList<MacPlayer>> FindAsync(bool takesStopped, TimeSpan patience)
    {
        var all = await Task.WhenAll(programs.Running(_names.Keys).Select(p => Task.Run(() => Read(p, takesStopped, patience)))).ConfigureAwait(false);
        return [.. all.OfType<MacPlayer>().OrderBy(p => p.Program.Name, StringComparer.Ordinal)];
    }

    private MacPlayer? Read(MacProgram program, bool takesStopped, TimeSpan patience)
    {
        if (programs.ConsentOf(program, asks: false) != MacConsent.Given)
        {
            return Told(program);
        }

        var its = new Questions(programs, program, patience);
        var player = program.Name switch
        {
            "VLC" => Vlc(its),
            "QuickTime Player" => QuickTime(its),
            _ => Usual(its),
        };
        return player is null ? Told(program) : player.Its.Title.Length > 0 || takesStopped ? player : null;
    }

    /// <summary>What it announced, when that is all there is to go by.</summary>
    private MacPlayer? Told(MacProgram program) => news(program) is { IsOver: false, Its: { Title.Length: > 0 } its } ? new(program, its) : null;

    /// <summary>Music, TV and Spotify, which have most words in common.</summary>
    private MacPlayer? Usual(Questions its)
    {
        var program = its.Program;
        var state = its.Code("pPlS");
        if (state.Length == 0)
        {
            return null;
        }

        var name = NameOf(program.Name);
        var volume = its.Has("pVol") is long loud ? (int?)loud : null;
        var isMuted = program.Name == "Spotify" ? volume == 0 : its.Is("pMut");
        if (state == Stopped)
        {
            return new(program, new("", name) { IsPlaying = false, Volume = volume }) { IsMuted = isMuted };
        }

        var isSpotify = program.Name == "Spotify";
        var isTv = program.Name == "TV";
        var title = its.Text("pnam/pTrk");
        var about = new Playing(title, name);
        if (title.Length == 0 && news(program) is { } told)
        {
            // Music doesn't answer about a song that isn't in the library, but it does announce it.
            about = told.Its;
        }
        else if (title.Length > 0)
        {
            var length = its.Number("pDur/pTrk");
            about = about with
            {
                Artist = its.Text(isTv ? "pShw/pTrk" : "pArt/pTrk"),
                Album = isTv ? "" : its.Text("pAlb/pTrk"),
                Length = TimeSpan.FromSeconds(isSpotify ? length / 1000 : length),
            };
        }

        // The most important first, since a busy player doesn't get to answer all of it.
        var at = TimeSpan.FromSeconds(Math.Max(0, its.Number("pPos")));
        about = about with
        {
            IsPlaying = state != "kPSp",
            Position = about.Length > TimeSpan.Zero && at > about.Length ? about.Length : at,
            Volume = volume,
            Type = isTv || (!isSpotify && its.Code("pMdK/pTrk") == "kVdV") ? "video" : "music",
            IsShuffled = !isTv && its.Is(isSpotify ? "pShu" : "pShE"),
            Repeat = isSpotify ? its.Is("pRep") ? "repeat all" : "" : isTv ? "" : its.Code("pRpt") switch { "kRp1" => "repeat track", "kAll" => "repeat all", _ => "" },
        };
        if (title.Length > 0)
        {
            about = about with
            {
                Number = (int)its.Number(isTv ? "pEpN/pTrk" : "pTrN/pTrk"),
                Disc = (int)its.Number(isTv ? "pSeN/pTrk" : "pDsN/pTrk"),
                AlbumArtist = isTv ? "" : its.Text("pAlA/pTrk"),
            };
            about = isSpotify ? about with { Address = SpotifyAddress(its.Text("spur/pTrk")) } : about with
            {
                Year = (int)its.Number("pYr /pTrk"),
                Genre = its.Text("pGen/pTrk"),
                Composer = isTv ? "" : its.Text("pCmp/pTrk"),
                Count = (int)its.Number("pTrC/pTrk"),
                Bitrate = (int)its.Number("pBRt/pTrk"),
                SampleRate = (int)its.Number("pSRt/pTrk"),
                Beats = isTv ? 0 : (int)its.Number("pBPM/pTrk"),
                Comment = its.Text("pCmt/pTrk"),
            };
        }

        return new(program, about) { IsMuted = isMuted };
    }

    private static MacPlayer? Vlc(Questions its)
    {
        if (its.Has("AAPL") is not bool isPlaying)
        {
            return null;
        }

        var length = TimeSpan.FromSeconds(Math.Max(0, its.Number("AADU")));
        var at = TimeSpan.FromSeconds(Math.Max(0, its.Number("AACT")));
        return new(its.Program, FileNames.Track(its.Text("AANA"), NameOf(its.Program.Name)) with
        {
            IsPlaying = isPlaying,
            Length = length,
            Position = length > TimeSpan.Zero && at > length ? length : at,
            Volume = its.Has("AAAV") is long volume ? (int)Math.Round(volume * 100 / VlcFull) : null,
        })
        { IsMuted = its.Is("AAMU") };
    }

    private static MacPlayer? QuickTime(Questions its)
    {
        // It is the document in front, and there can be none.
        const string It = "/docu:1";
        var name = its.Text("pnam" + It);
        var file = FileNames.Read(name);
        var rate = its.Number("rate" + It);
        return new(its.Program, new(file.Name, NameOf(its.Program.Name))
        {
            Type = file.Type,

            // The document is called what its file is.
            IsFileName = file.Name.Length > 0,
            IsPlaying = name.Length > 0 && its.Is("play" + It),
            Length = TimeSpan.FromSeconds(Math.Max(0, its.Number("durn" + It))),
            Position = TimeSpan.FromSeconds(Math.Max(0, its.Number("time" + It))),
            Volume = its.Has("volu" + It) is double volume ? (int)Math.Round(volume * 100) : null,
            Speed = rate > 0 ? rate : 1,
            Repeat = its.Is("loop" + It) ? "repeat track" : "",
        })
        { IsMuted = its.Is("mute" + It) };
    }

    /// <summary>Asks one program, until its time is up.</summary>
    private sealed class Questions(IMacPrograms programs, MacProgram program, TimeSpan patience)
    {
        private readonly long _from = TimeProvider.System.GetTimestamp();

        public MacProgram Program => program;

        public object? Has(string what) => TimeProvider.System.GetElapsedTime(_from) < patience ? programs.Ask(program, what) : null;

        public string Text(string what) => Has(what) is string text ? text.Trim() : "";

        public string Code(string what) => Has(what) is MacCode code ? code.Text : "";

        public bool Is(string what) => Has(what) is true;

        public double Number(string what) => Has(what) switch { long number => number, double number when double.IsFinite(number) && Math.Abs(number) < 1e9 => number, _ => 0 };
    }
}
