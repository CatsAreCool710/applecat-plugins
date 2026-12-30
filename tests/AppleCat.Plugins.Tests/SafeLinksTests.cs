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

using NowPlaying;

namespace AppleCat.Plugins.Tests;

/// <summary>Which links others get. All of them are made up.</summary>
public sealed class SafeLinksTests
{
    [Theory]
    [InlineData("https://example.org/a?id=5&utm_source=x&fbclid=1#part", "https://example.org/a?id=5#part")]
    [InlineData("https://www.youtube.com/watch?v=abc&si=me&t=5", "https://www.youtube.com/watch?v=abc")]
    [InlineData("https://example.org/reset?token=abc", null)]
    [InlineData("https://example.org/a?session_id=abc", null)]
    [InlineData("https://example.org/a?sessionid=abc", null)]
    [InlineData("https://example.org/a;jsessionid=abc?b=1", null)]
    [InlineData("https://example.org/a?x-auth-key=abc", null)]
    [InlineData("https://example.org/a?s=0123456789abcdef0123456789abcdef", null)]
    [InlineData("https://example.org/a?author=ann&title=some-long-name-of-a-page-from-2026", "https://example.org/a?author=ann&title=some-long-name-of-a-page-from-2026")]
    [InlineData("https://www.google.com/search?q=cats&ei=0123456789abcdef0123456789abcdef", "https://www.google.com/search?q=cats")]
    [InlineData("https://example.org/in#access_token=abc", null)]
    [InlineData("https://ann:pw@example.org/", null)]
    [InlineData("http://192.168.1.1/admin", null)]
    [InlineData("https://nas.local/", null)]
    [InlineData("https://localhost:3000", null)]
    [InlineData("https://router/", null)]
    [InlineData("https://my_nas:5000/admin", null)]
    [InlineData("https://[::1]:8080/a", null)]
    [InlineData("about:config", null)]
    [InlineData("file:///C:/a.html", null)]
    [InlineData("", null)]
    public void Addresses_are_fit_to_tell_others(string address, string? told) => Assert.Equal(told, SafeLinks.Clean(address).Address);

    /// <summary>A video that isn't listed only opens with the key in its link, so whoever gets that can see it.</summary>
    [Theory]
    [InlineData("https://vimeo.com/123456789", true)]
    [InlineData("https://vimeo.com/123456789#t=30s", true)]
    [InlineData("https://vimeo.com/channels/staffpicks/123456789", true)]
    [InlineData("https://vimeo.com/groups/12345/videos/123456789", true)]
    [InlineData("https://player.vimeo.com/video/123456789", true)]
    [InlineData("https://example.org/123456789/0a1b2c3d4e", true)]
    [InlineData("https://example.org/a?h=0a1b2c3d4e", true)]
    [InlineData("https://notvimeo.com/123456789/0a1b2c3d4e", true)]
    [InlineData("https://vimeo.com/123456789/0a1b2c3d4e", false)]
    [InlineData("https://www.vimeo.com/123456789/0A1B2C3D4E/", false)]
    [InlineData("https://vimeo.com./123456789/0a1b2c3d4e?share=copy", false)]
    [InlineData("https://vimeo.com/123456789/%30a1b2c3d4e", false)]
    [InlineData("https://vimeo.com//123456789//0a1b2c3d4e", false)]
    [InlineData("https://vimeo.com/manage/videos/123456789/0a1b2c3d4e", false)]
    [InlineData("https://vimeo.com/123456789?h=0a1b2c3d4e", false)]
    [InlineData("https://player.vimeo.com/video/123456789?h=0a1b2c3d4e", false)]
    [InlineData("https://player.vimeo.com/video/123456789?badge=0&%68=0a1b2c3d4e", false)]
    public void A_video_that_is_not_listed_is_not_told(string address, bool isTold)
    {
        var (told, why) = SafeLinks.Clean(address);
        Assert.Equal(isTold ? address : null, told);
        Assert.Equal(isTold ? "" : "Its address has something like a password or a key in it", why);
    }

    [Theory]
    [InlineData("http://fritz.box/")]
    [InlineData("https://wiki.corp./")]
    [InlineData("http://EXAMPLE.ONION/cats")]
    [InlineData("http://example.onion./cats")]
    public void Sites_that_not_everyone_can_open_are_not_told(string address) => Assert.Equal((null, "It is on your own network, where others can't open it"), SafeLinks.Clean(address));

    /// <summary>Links that people send each other every day.</summary>
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/channel/UCuAXFkgsw1L7xaCfnd5JJOw")]
    [InlineData("https://open.spotify.com/track/4uLU6hMCjMI75M1A2tKUQC")]
    [InlineData("https://en.wikipedia.org/wiki/List_of_cat_breeds#Breeds_of_2026")]
    [InlineData("https://en.wikipedia.org/wiki/Session_(computer_science)#cite_note-Smith2026-5")]
    [InlineData("https://github.com/ann/cats/issues/1234#issuecomment-1234567890")]
    [InlineData("https://github.com/ann/cats/pull/12#discussion_r1234567890")]
    [InlineData("https://github.com/ann/cats/blob/main/src/Token.cs#L120-L140")]
    [InlineData("https://github.com/ann/cats/commit/0123456789abcdef0123456789abcdef01234567")]
    [InlineData("https://github.com/ann/cats/releases/tag/v1.2.3")]
    [InlineData("https://example.org/2026/12/how-to-reset-your-password-and-stay-safe")]
    [InlineData("https://example.org/docs/tokens/overview#key-features")]
    [InlineData("https://example.org/HowToInstallAppleCatOnWindows#installation-on-windows-11")]
    [InlineData("https://example.org/auth/login")]
    [InlineData("https://example.org/share/cats")]
    [InlineData("https://example.org/conference/sessions/cats-at-home")]
    [InlineData("https://docs.example.org/library/token.html#method.from_utf8_lossy")]
    [InlineData("https://example.org/news/articles/c5y4p2k8d9xo")]
    [InlineData("https://example.org/katze?seite=2#%C3%9Cber-uns")]
    [InlineData("https://example.org/book#page=12")]
    [InlineData("https://example.org/#/guide/start")]
    public void Ordinary_links_stay_as_they_are(string address) => Assert.Equal(address, SafeLinks.Clean(address).Address);

    [Theory]
    [InlineData("https://example.org/share#0123456789abcdef0123456789abcdef")]
    [InlineData("https://example.org/reset/token/EXAMPLE")]
    [InlineData("https://example.org/Reset-Password/EXAMPLE")]
    [InlineData("https://example.org/session/EXAMPLE")]
    [InlineData("https://example.org/invite/EXAMPLE")]
    [InlineData("https://example.org/listen;jsessionid=EXAMPLE")]
    [InlineData("https://example.org/verify-email/x7Kd92LmQpZ4sT1v")]
    [InlineData("https://example.org/share/x7Kd92LmQpZ4sT1v")]
    [InlineData("https://example.org/d/1aB2cD3eF4gH5iJ6kL7mN8oP9qR0sT1uV2wX3yZ4/edit")]
    [InlineData("https://example.org/d/1aB2cD3e_F4gH5iJ6kL7m-N8oP9qR0sT1uV2wX3yZ4")]
    [InlineData("https://example.org/chat/0b1c2d3e-4f50-6172-8394-a5b6c7d8e9f0")]
    [InlineData("https://example.org/files/0123456789abcdef0123456789abcdef.pdf")]
    [InlineData("https://example.org/a/eyJhbGciOiJub25lIn0.e30.")]
    [InlineData("https://example.org/#/reset/EXAMPLE")]
    [InlineData("https://example.org/#/in?token=EXAMPLE")]
    [InlineData("https://example.org/#x7Kd92LmQpZ4sT1v")]
    [InlineData("https://example.org/file/cats#room=ab,x7Kd92LmQpZ4sT1v")]
    [InlineData("https://example.org/?page#x7Kd92LmQpZ4sT1vx7Kd92LmQpZ4sT1v")]
    [InlineData("https://printer.local./jobs")]
    [InlineData("https://router.home.arpa./")]
    [InlineData("https://localhost./cats")]
    public void Links_with_a_key_are_told_to_nobody(string address) => Assert.Null(SafeLinks.Clean(address).Address);

    [Theory]
    [InlineData("https://youtu.be/abc?t=5&si=me", "https://youtu.be/abc")]
    [InlineData("https://www.youtube.com/shorts/abc?feature=share", "https://www.youtube.com/shorts/abc")]
    [InlineData("https://www.youtube.com/watch?v=abc&lc=Ugx0123456789abcdef0123456789#t=5", "https://www.youtube.com/watch?v=abc")]
    [InlineData("https://www.youtube.com/playlist?list=PL1", "https://www.youtube.com/playlist?list=PL1")]
    [InlineData("https://example.org/watch?v=abc&t=5", "https://example.org/watch?v=abc&t=5")]
    public void Nothing_follows_a_video(string address, string clean) => Assert.Equal(clean, SafeLinks.Clean(address).Address);

    [Theory]
    [InlineData("si", "youtube.com")]
    [InlineData("si", "open.spotify.com")]
    [InlineData("feature", "www.youtube.com")]
    [InlineData("pp", "music.youtube.com")]
    [InlineData("form", "www.bing.com")]
    [InlineData("cvid", "bing.com")]
    [InlineData("ei", "www.google.com")]
    [InlineData("qid", "www.amazon.com")]
    [InlineData("qid", "www.amazon.co.jp")]
    [InlineData("ei", "www.google.ca")]
    public void A_short_word_can_be_part_of_the_address(string word, string site)
    {
        var here = $"https://{site}/song";
        var other = $"https://example.org/song?{word}=part";
        Assert.Equal(here, SafeLinks.Clean($"{here}?{word}=part").Address);
        Assert.Equal(other, SafeLinks.Clean(other).Address);
        var elsewhere = $"https://{site}.example.org/song?{word}=part";
        Assert.Equal(elsewhere, SafeLinks.Clean(elsewhere).Address);
        Assert.Equal("", WebAddresses.Clean(other));
    }

    [Theory]
    [InlineData("https://www.facebook.com/watch/?v=123", "https://www.facebook.com/watch/?v=123")]
    [InlineData("https://example.org/song?album=one", "")]
    [InlineData("https://example.org/song?utm_source=one", "https://example.org/song")]
    public void A_track_needs_the_right_page(string address, string expected) => Assert.Equal(expected, WebAddresses.Clean(address));

    /// <summary>Someone's own list isn't told with the video.</summary>
    [Fact]
    public void Only_the_video_is_told() => Assert.Equal("https://www.youtube.com/watch?v=abc", SafeLinks.Clean("https://www.youtube.com/watch?v=abc&list=PL0123456789abcdef0123456789abcdef&index=3&t=5").Address);

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ&list=PL1&t=42s&pp=me", "https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://m.youtube.com/watch?t=5&v=dQw4w9WgXcQ#t=9", "https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ?si=me&t=42", "https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/shorts/dQw4w9WgXcQ?feature=share", "https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/embed/dQw4w9WgXcQ?start=5", "https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://music.youtube.com/watch?v=dQw4w9WgXcQ&si=me", "https://music.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/feed/subscriptions", "")]
    [InlineData("https://www.youtube.com/live/abc?si=me", "https://www.youtube.com/watch?v=abc")]
    [InlineData("https://open.spotify.com/playlist/abc", "")]
    [InlineData("https://open.spotify.com/intl-de/track/abc?si=me", "https://open.spotify.com/intl-de/track/abc")]
    [InlineData("https://soundcloud.com/ann/song?utm_source=me#t=1", "https://soundcloud.com/ann/song")]
    [InlineData("https://example.org/", "")]
    [InlineData("https://ann:secret@example.org/song", "")]
    [InlineData("http://192.168.1.5/song", "")]
    [InlineData("http://media.lan/song", "")]
    [InlineData("https://example.org:32400/song", "")]
    [InlineData("file:///C:/Music/song.mp3", "")]
    [InlineData("https://example.org/listen;jsessionid=EXAMPLE", "")]
    [InlineData("https://example.org/reset/token/EXAMPLE", "")]
    [InlineData("https://media.local./song", "")]
    [InlineData("https://example.org/share/0123456789abcdef0123456789abcdef", "")]
    [InlineData("https://ann.bandcamp.com/track/a-song-of-2026#lyrics", "https://ann.bandcamp.com/track/a-song-of-2026")]
    public void Links_of_what_plays_are_fit_to_tell_others(string address, string told) => Assert.Equal(told, WebAddresses.Clean(address));
}
