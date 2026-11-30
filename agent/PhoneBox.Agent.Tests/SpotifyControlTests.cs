using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.WebUtilities;
using PhoneBox.Agent;
using Xunit;

public sealed class SpotifyControlTests
{
    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => respond(request);
    }
    private sealed class Fixture : IDisposable
    {
        public readonly string DirectoryPath = Path.Combine(Path.GetTempPath(), "phonebox-spotify-" + Guid.NewGuid().ToString("N"));
        public ConfigStore Config { get; }
        public Fixture(bool manual = false)
        {
            Directory.CreateDirectory(DirectoryPath);
            var path = Path.Combine(DirectoryPath,"config.json");
            File.WriteAllText(path, JsonSerializer.Serialize(new { controls = new { spotifyClientId = "test-client", spotifyToken = manual ? "manual-token" : null } }));
            Config = new ConfigStore(path);
        }
        public SpotifyControl Create(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler) => new(Config,new AgentEndpoint(19885),new HttpClient(new Handler(handler))) { PlayCheckDelay = TimeSpan.Zero };
        public void Dispose() => Directory.Delete(DirectoryPath, true);
    }
    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) => new(status) {Content=new StringContent(json,Encoding.UTF8,"application/json")};

    [Fact]
    public void TracksCarryTheSmallestUsableCoverFromSpotifysImageServer()
    {
        var track = SpotifyControl.TrackOf(JsonNode.Parse("""
            {"uri":"spotify:track:0000000000000000000001","name":"Song","artists":[{"name":"A"},{"name":"B"}],
             "album":{"images":[{"url":"https://i.scdn.co/image/big640","width":640},{"url":"https://i.scdn.co/image/mid300","width":300},
                                {"url":"https://i.scdn.co/image/tiny32","width":32}]},"external_urls":{"spotify":"https://open.spotify.com/x"}}
            """))!;
        Assert.Equal("A, B", track["artist"]!.GetValue<string>());
        Assert.Equal("https://i.scdn.co/image/mid300", track["image"]!.GetValue<string>());
        Assert.Null(track["external_urls"]); // only id, name, artist and cover reach the phone
    }

    [Fact]
    public async Task ThePlayingEpisodeAndQueuedEpisodesAreAskedFor()
    {
        using var fixture = new Fixture(manual: true);
        var asked = new List<string>();
        using var spotify = fixture.Create(r =>
        {
            asked.Add(r.RequestUri!.PathAndQuery);
            return Task.FromResult(r.RequestUri!.AbsolutePath.EndsWith("/queue")
                ? Json("""{"queue":[]}""")
                : Json("""{"is_playing":true,"item":{"uri":"spotify:episode:0000000000000000000002","name":"Ep","show":{"name":"Show"},"images":[]}}"""));
        });
        var snap = await spotify.Snapshot(default);
        Assert.Equal("Ep", snap["current"]!["name"]!.GetValue<string>());
        Assert.All(asked, path => Assert.Contains("additional_types=track,episode", path));
    }

    [Fact]
    public void CoversFromAnyOtherHostAreDropped()
    {
        var track = SpotifyControl.TrackOf(JsonNode.Parse("""
            {"uri":"spotify:track:0000000000000000000001","name":"Song","artists":[],
             "album":{"images":[{"url":"https://evil.example/i.scdn.co/image/x","width":300},{"url":"http://i.scdn.co/image/abc","width":300},
                                {"url":"https://i.scdn.co/image/abc?x=1","width":300}]}}
            """))!;
        Assert.Null(track["image"]);
    }

    [Fact]
    public void EpisodesUseTheShowNameAndTheirOwnImages()
    {
        var episode = SpotifyControl.TrackOf(JsonNode.Parse("""
            {"uri":"spotify:episode:0000000000000000000002","name":"Ep 1","show":{"name":"The Show"},
             "images":[{"url":"https://i.scdn.co/image/ep64","width":64}]}
            """))!;
        Assert.Equal("The Show", episode["artist"]!.GetValue<string>());
        Assert.Equal("https://i.scdn.co/image/ep64", episode["image"]!.GetValue<string>());
    }

    [Fact]
    public async Task PkceUsesSingleUseStateAndDoesNotWriteTokensIntoSettings()
    {
        using var fixture = new Fixture(); var calls = 0; string? tokenBody = null;
        using var spotify = fixture.Create(async r=> { calls++; Assert.Equal("accounts.spotify.com",r.RequestUri!.Host); tokenBody=await r.Content!.ReadAsStringAsync();return Json("""{"access_token":"secret-access","refresh_token":"secret-refresh","expires_in":3600}"""); });
        var query = QueryHelpers.ParseQuery(new Uri(spotify.Begin()).Query);
        Assert.Equal("S256",query["code_challenge_method"]); Assert.Equal(43,query["code_challenge"].ToString().Length);
        Assert.Equal("http://127.0.0.1:19885/api/controls/spotify/callback",query["redirect_uri"]);
        var scopes = query["scope"].ToString().Split(' ');
        Assert.Contains("user-library-read", scopes);
        Assert.Contains("playlist-read-private", scopes);
        Assert.Contains("playlist-modify-private", scopes);
        Assert.Contains("playlist-modify-public", scopes);
        var state=query["state"].ToString();
        Assert.False(await spotify.Complete("wrong-state","code",default)); Assert.Equal(0,calls);
        Assert.True(await spotify.Complete(state,"code",default));
        Assert.Contains("code_verifier=",tokenBody); Assert.False(spotify.HasPendingState(state));
        Assert.False(await spotify.Complete(state,"code",default)); Assert.Equal(1,calls);
        Assert.DoesNotContain("secret-access",File.ReadAllText(fixture.Config.Path));
        Assert.DoesNotContain("secret-refresh",JsonSerializer.Serialize(fixture.Config.Get().ToPublic()));
    }

    [Fact]
    public async Task StartingAnotherSignInInvalidatesThePreviousState()
    {
        using var fixture=new Fixture();using var spotify=fixture.Create(_=>throw new Exception("No token exchange expected"));
        var first=QueryHelpers.ParseQuery(new Uri(spotify.Begin()).Query)["state"].ToString();
        var second=QueryHelpers.ParseQuery(new Uri(spotify.Begin()).Query)["state"].ToString();
        Assert.False(spotify.HasPendingState(first));Assert.True(spotify.HasPendingState(second));
        await spotify.Disconnect(default);Assert.False(spotify.HasPendingState(second));
    }

    [Fact]
    public async Task DisconnectPersistsAcrossRestartAndDisablesManualTokenFallback()
    {
        using var fixture=new Fixture(manual:true);var calls=0;
        Task<HttpResponseMessage> Handler(HttpRequestMessage r){calls++;return Task.FromResult(Json("{}"));}
        using(var spotify=fixture.Create(Handler))await spotify.Disconnect(default);
        using(var restarted=fixture.Create(Handler))Assert.False((await restarted.Snapshot(default))["connected"]!.GetValue<bool>());
        Assert.Equal(0,calls);
    }

    [Fact]
    public async Task QueueCommandsRejectUnobservedItemsAndSaveUsesCurrentItem()
    {
        using var fixture=new Fixture(manual:true);var paths=new List<string>();
        using var spotify=fixture.Create(r=>{
            paths.Add(r.Method+" "+r.RequestUri!.PathAndQuery);
            return Task.FromResult(r.Method==HttpMethod.Put?new HttpResponseMessage(HttpStatusCode.NoContent):Json(r.RequestUri.AbsolutePath.EndsWith("queue")
                ? """{"queue":[{"uri":"spotify:track:abcdefghijklmnopqrstuv","name":"Queued","artists":[]}]}"""
                : """{"item":{"uri":"spotify:track:1234567890123456789012","name":"Current","artists":[]},"is_playing":true}"""));
        });
        Assert.False((await spotify.Act("play-queued","spotify:track:0000000000000000000000",default)).Ok);
        Assert.False((await spotify.Act("favorite", "spotify:track:abcdefghijklmnopqrstuv", default)).Ok);
        Assert.DoesNotContain(paths,p=>p.StartsWith("PUT"));
        Assert.True((await spotify.Act("favorite", "spotify:track:1234567890123456789012", default)).Ok);
        Assert.True((await spotify.Act("favorite", null, default)).Ok);
        var saves = paths.Where(p => p.StartsWith("PUT")).ToArray();
        Assert.Equal(2, saves.Length);
        Assert.All(saves, p => Assert.Equal("PUT /v1/me/library?uris=spotify%3Atrack%3A1234567890123456789012", p));
    }

    [Fact]
    public async Task SpotifyLikesReadSavedStateAndSerializeTogglesForTheCurrentTrack()
    {
        const string track = "spotify:track:1234567890123456789012";
        var writes = new List<HttpMethod>();
        var liked = false;
        using var fixture = new Fixture(manual: true);
        using var spotify = fixture.Create(async request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/currently-playing"))
                return Json("""{"item":{"uri":"spotify:track:1234567890123456789012","name":"Current","artists":[{"name":"Artist"}]}}""");

            Assert.Equal(track, QueryHelpers.ParseQuery(request.RequestUri.Query)["uris"].ToString());
            if (path.EndsWith("/contains"))
            {
                var result = liked;
                await Task.Yield();
                return Json(result ? "[true]" : "[false]");
            }

            Assert.Equal("/v1/me/library", path);
            writes.Add(request.Method);
            liked = request.Method == HttpMethod.Put;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });

        Assert.True(Lan.AllowedOverLan("/api/controls/spotify/liked"));
        Assert.True(Lan.AllowedOverLan("/api/controls/spotify/action/toggle-favorite"));
        var before = await spotify.LikedTrack(default);
        Assert.True(before.Ok, before.Error);
        Assert.Equal(track, before.Current?["id"]?.GetValue<string>());
        Assert.False(before.Liked);
        var toggles = await Task.WhenAll(spotify.ToggleFavorite(track, default), spotify.ToggleFavorite(track, default));
        Assert.All(toggles, result => Assert.True(result.Ok, result.Error));
        Assert.Equal(new[] { HttpMethod.Put, HttpMethod.Delete }, writes);
        Assert.True(toggles[0].Liked);
        Assert.False(toggles[1].Liked);
        Assert.False((await spotify.LikedTrack(default)).Liked);
    }

    [Theory]
    [InlineData("[false]", true)]
    [InlineData("[]", false)]
    public async Task SpotifyLikesWillNotWriteIfTrackChangesOrSavedStateIsMissing(string state, bool changeTrack)
    {
        const string track = "spotify:track:1234567890123456789012";
        var playingReads = 0;
        using var fixture = new Fixture(manual: true);
        using var spotify = fixture.Create(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            if (request.RequestUri!.AbsolutePath.EndsWith("/contains")) return Task.FromResult(Json(state));
            var now = ++playingReads == 2 && changeTrack ? "spotify:track:0000000000000000000000" : track;
            return Task.FromResult(Json(JsonSerializer.Serialize(new { item = new { uri = now, name = "Current" } })));
        });

        Assert.False((await spotify.ToggleFavorite(null, default)).Ok);
        Assert.False((await spotify.ToggleFavorite("spotify:album:1234567890123456789012", default)).Ok);
        Assert.Equal(0, playingReads);
        Assert.False((await spotify.ToggleFavorite(track, default)).Ok);
        Assert.Equal(changeTrack ? 2 : 1, playingReads);
    }

    [Fact]
    public async Task SpotifyReturnsOnlyOwnedPlaylistsAcrossBoundedApiPages()
    {
        using var fixture = new Fixture(manual: true);
        var paths = new List<string>();
        using var spotify = fixture.Create(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("api.spotify.com", request.RequestUri!.Host);
            var path = request.RequestUri.PathAndQuery;
            paths.Add(path);
            return Task.FromResult(Json(path switch
            {
                "/v1/me" => """{"id":"connected-owner"}""",
                "/v1/me/playlists?limit=50&offset=0" => """
                    {"items":[{"id":"1234567890123456789012","owner":{"id":"connected-owner"},"name":"Owned private","public":false},
                              {"id":"abcdefghijklmnopqrstuv","owner":{"id":"someone-else"},"name":"Followed public","public":true}],
                     "next":"https://invalid.example/never-fetch-this"}
                    """,
                "/v1/me/player/currently-playing?additional_types=track,episode" => """
                    {"item":{"uri":"spotify:track:0000000000000000000001","name":"Current","artists":[{"name":"Artist"}]}}
                    """,
                _ when path.StartsWith("/v1/me/playlists?limit=50&offset=", StringComparison.Ordinal) => """
                    {"items":[{"id":"0000000000000000000001","owner":{"id":"connected-owner"},"name":"Owned other","public":null}],
                     "next":"https://invalid.example/never-fetch-this"}
                    """,
                _ => throw new InvalidOperationException("Unexpected request " + path),
            }));
        });

        Assert.True(Lan.AllowedOverLan("/api/controls/spotify/playlists"));
        Assert.True(Lan.AllowedOverLan("/api/controls/spotify/action/add-to-playlist"));
        var response = await spotify.OwnedPlaylists(default);
        Assert.True(response.Ok, response.Error);
        Assert.True(response.Truncated);
        Assert.Equal(10, paths.Count(path => path.StartsWith("/v1/me/playlists?")));
        Assert.Equal("spotify:track:0000000000000000000001", response.Current?["id"]?.GetValue<string>());
        Assert.Collection(response.Playlists!,
            first => { Assert.Equal("Owned private", first.Name); Assert.False(first.Public); },
            second => { Assert.Equal("Owned other", second.Name); Assert.Null(second.Public); });
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task SpotifyAppendsOnlyTheExpectedCurrentTrackToAnOwnedPlaylist(bool owned, bool currentTrackMatches)
    {
        const string id = "1234567890123456789012";
        const string track = "spotify:track:0000000000000000000001";
        var calls = new List<string>();
        using var fixture = new Fixture(manual: true);
        using var spotify = fixture.Create(async request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            calls.Add(path);
            if (path == $"/v1/playlists/{id}/items")
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Equal(track, JsonNode.Parse(await request.Content!.ReadAsStringAsync())?["uris"]?[0]?.GetValue<string>());
                return Json("""{"snapshot_id":"new-snapshot"}""", HttpStatusCode.Created);
            }

            Assert.Equal(HttpMethod.Get, request.Method);
            return path switch
            {
                "/v1/me" => Json("""{"id":"connected-owner"}"""),
                $"/v1/playlists/{id}" => Json(JsonSerializer.Serialize(new { id, owner = new { id = owned ? "connected-owner" : "someone-else" } })),
                "/v1/me/player/currently-playing" => Json(JsonSerializer.Serialize(new { item = new { uri = currentTrackMatches ? track : "spotify:track:0000000000000000000002" } })),
                _ => throw new InvalidOperationException("Unexpected request " + path),
            };
        });

        Assert.False((await spotify.AddToPlaylist("../injected", track, default)).Ok);
        Assert.False((await spotify.AddToPlaylist(id, "spotify:episode:0000000000000000000001", default)).Ok);
        Assert.Empty(calls);
        var result = await spotify.AddToPlaylist(id, track, default);
        Assert.Equal(owned && currentTrackMatches, result.Ok);
        Assert.Equal(owned && currentTrackMatches, calls.Contains($"/v1/playlists/{id}/items"));
    }

    [Theory]
    [InlineData("spotify:playlist:37i9dQZF1DXcBWIGoYBM5M", 204, true, true)]   // inside the playlist: the rest of it follows
    [InlineData("spotify:playlist:37i9dQZF1DXcBWIGoYBM5M", 204, false, false)] // accepted, but nothing plays (a suggested or
                                                                               // hand-queued track, #441): on its own
    [InlineData("spotify:album:4aawyAB9vmqN3uQ7FjRGTy", 404, false, false)]    // refused (queued by hand): on its own
    [InlineData("spotify:artist:0OdUWJ0sBjDrqHygGUXeCF", 204, true, false)]    // no offset in an artist context: on its own
    [InlineData(null, 204, true, false)]                                       // nothing playing from a context
    public async Task A_queued_track_plays_inside_the_playlist_or_album_playing(string? context, int contextAnswer, bool contextPlays, bool inContext)
    {
        const string queued = "spotify:track:abcdefghijklmnopqrstuv";
        using var fixture = new Fixture(manual: true); var plays = new List<string>();
        var current = "spotify:track:1234567890123456789012";
        using var spotify = fixture.Create(async r =>
        {
            if (r.Method == HttpMethod.Put)
            {
                var body = await r.Content!.ReadAsStringAsync();
                plays.Add(body);
                var viaContext = body.Contains("context_uri");
                if (viaContext && contextAnswer != 204) return new HttpResponseMessage((HttpStatusCode)contextAnswer);
                // Spotify answers 204 to a context offset it can't find, and then plays nothing
                current = !viaContext || contextPlays ? queued : "";
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }
            return Json(r.RequestUri!.AbsolutePath.EndsWith("queue")
                ? "{\"queue\":[{\"uri\":\"" + queued + "\",\"name\":\"Queued\",\"artists\":[]}]}"
                : current.Length == 0 ? "{\"item\":null,\"is_playing\":false}"
                : "{\"item\":{\"uri\":\"" + current + "\",\"name\":\"Current\",\"artists\":[]},\"is_playing\":true"
                  + (context is null ? "" : ",\"context\":{\"type\":\"x\",\"uri\":\"" + context + "\"}") + "}");
        });
        Assert.True((await spotify.Act("play-queued", queued, default)).Ok);
        var last = JsonNode.Parse(plays[^1])!;
        if (inContext)
        {
            Assert.Single(plays);
            Assert.Equal(context, (string?)last["context_uri"]);
            Assert.Equal(queued, (string?)last["offset"]!["uri"]);
        }
        else Assert.Equal(queued, (string?)last["uris"]![0]);
        Assert.Equal(queued, current);
        // the context stays on the computer
        Assert.DoesNotContain("context", (await spotify.Snapshot(default)).ToJsonString());
    }

    [Fact]
    public async Task RateLimitSuppressesRepeatedHttpRequests()
    {
        using var fixture=new Fixture(manual:true);var calls=0;
        using var spotify=fixture.Create(_=>{calls++;var r=Json("{}",HttpStatusCode.TooManyRequests);r.Headers.RetryAfter=new(TimeSpan.FromSeconds(30));return Task.FromResult(r);});
        Assert.False((await spotify.Snapshot(default))["connected"]!.GetValue<bool>());
        Assert.False((await spotify.Act("favorite",null,default)).Ok);
        Assert.Equal(1,calls);
    }

    [Theory]
    [InlineData("spotify:track:1234567890123456789012",true)]
    [InlineData("https://example.com/",false)]
    [InlineData("spotify:playlist:../../token",false)]
    public void PlaybackTargetsAreSpotifyUrisOnly(string uri,bool valid)=>Assert.Equal(valid,SpotifyControl.PlaybackUri(uri));

    [Fact]
    public async Task ClientChangesInvalidateSnapshotReconnectClearsRateLimitAndEmptyRefreshPreservesToken()
    {
        using var fixture = new Fixture(manual: true);
        var rateLimit = false;
        var tokenCalls = 0;
        using var spotify = fixture.Create(req =>
        {
            if (req.RequestUri!.Host == "accounts.spotify.com")
            {
                tokenCalls++;
                return Task.FromResult(tokenCalls == 1
                    ? Json("""{"access_token":"a1","refresh_token":"keep-refresh","expires_in":30}""")
                    : Json("""{"access_token":"a2","refresh_token":"","expires_in":30}"""));
            }
            if (rateLimit)
            {
                var r429 = Json("{}", HttpStatusCode.TooManyRequests);
                r429.Headers.RetryAfter = new(TimeSpan.FromSeconds(120));
                return Task.FromResult(r429);
            }
            return Task.FromResult(req.RequestUri.AbsolutePath.EndsWith("/queue")
                ? Json("""{"queue":[]}""")
                : Json("""{"is_playing":true,"item":{"uri":"spotify:track:1111111111111111111111","name":"Song","artists":[]}}"""));
        });

        Assert.True((await spotify.Snapshot(default))["connected"]!.GetValue<bool>());

        // Changing clientId invalidates cached snapshot immediately
        File.WriteAllText(fixture.Config.Path, JsonSerializer.Serialize(new { controls = new { spotifyClientId = "other-client" } }));
        File.SetLastWriteTimeUtc(fixture.Config.Path, DateTime.UtcNow.AddMinutes(1));
        Assert.False((await spotify.Snapshot(default))["connected"]!.GetValue<bool>());

        // Rate limit lockout is cleared on PKCE Complete, and empty refresh_token="" preserves keep-refresh across refreshes
        File.WriteAllText(fixture.Config.Path, JsonSerializer.Serialize(new { controls = new { spotifyClientId = "pkce-client", spotifyToken = "temp-tok" } }));
        File.SetLastWriteTimeUtc(fixture.Config.Path, DateTime.UtcNow.AddMinutes(2));
        rateLimit = true;
        Assert.False((await spotify.Snapshot(default))["connected"]!.GetValue<bool>());
        rateLimit = false;
        await spotify.Disconnect(default);
        File.WriteAllText(fixture.Config.Path, JsonSerializer.Serialize(new { controls = new { spotifyClientId = "pkce-client" } }));
        File.SetLastWriteTimeUtc(fixture.Config.Path, DateTime.UtcNow.AddMinutes(3));
        var state = QueryHelpers.ParseQuery(new Uri(spotify.Begin()).Query)["state"].ToString();
        Assert.True(await spotify.Complete(state, "code", default));
        Assert.True((await spotify.Snapshot(default))["connected"]!.GetValue<bool>());
        Assert.Equal(3, tokenCalls); // 1 Complete + 2 refreshes (proving second refresh kept "keep-refresh")
    }
}
