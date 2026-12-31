using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using TaskbarPlayer;

namespace TaskbarPlayer.Tests
{
    public static class SpotifyTests
    {
        private const int WaitTimeoutMs = 4000;
        private const string TestClientId = "test-client-id-123";
        private static readonly DateTime BaseUtc = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        private static readonly Regex RedirectUriRegex = new Regex("^http://127\\.0\\.0\\.1:([0-9]+)/callback$", RegexOptions.Compiled);
        private static string _cachedSeedJson;

        public static void Run()
        {
            _cachedSeedJson = null;

            T.Case("Connect full flow PKCE scopes redirect and tokens saved", TestConnectFullFlow);
            T.Case("Connect wrong state is rejected", TestConnectWrongState);
            T.Case("Connect favicon ignored then callback succeeds", TestConnectFaviconIgnored);
            T.Case("Connect access_denied throws Cancelled", TestConnectAccessDenied);
            T.Case("Connect caller cancellation throws Cancelled", TestConnectCallerCancellation);
            T.Case("IsConnected before after and Disconnect", TestIsConnectedLifecycle);
            T.Case("GetQueue tracks episodes null currently_playing missing images Hebrew", TestGetQueueParsing);
            T.Case("GetQueue image choice smallest >= 64 else first", TestGetQueueImageChoice);
            T.Case("Refresh proactively before expiry", TestRefreshBeforeExpiry);
            T.Case("Refresh on 401 once", TestRefreshOn401Once);
            T.Case("Refresh rotated and non-rotated refresh token", TestRefreshRotatedAndNonRotated);
            T.Case("Parallel calls refresh only once", TestParallelCallsRefreshOnce);
            T.Case("Refresh invalid_grant clears store and throws AuthExpired", TestInvalidGrantClearsStore);
            T.Case("Network exception throws Network and keeps store", TestNetworkExceptionKeepsStore);
            T.Case("5xx throws Network and keeps store", TestServerError5xx);
            T.Case("429 blocks until Retry-After passes then allows calls", TestRateLimit429);
            T.Case("403 throws Forbidden", TestForbidden403);
            T.Case("Not connected throws NotConnected without HTTP", TestNotConnected);
            T.Case("Save uses PUT and escaped uri", TestSaveUsesPutAndEscapedUri);
            T.Case("IsSaved returns true and false with escaped uri", TestIsSavedTrueAndFalse);
            T.Case("Volume: reading, setting and refusals", TestVolume);
            T.Case("Corrupt JSON in store is not connected without crash", TestCorruptJsonInStore);
            T.Case("ClientIdIn parses valid IDs and dashboard URLs and rejects bad inputs", TestClientIdIn);
            T.Case("CheckClientAsync handles invalid_grant invalid_client 500 and network failure", TestCheckClientAsync);
            T.Case("Callback HTML pages: success has window.close and both languages, cancelled has no script", TestCallbackPages);
        }

        private static void TestConnectFullFlow()
        {
            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(null);
            string capturedAuthUrl = null;
            string callbackResponse = null;
            Task callbackTask = null;

            var handler = new FakeHandler((req, rec, ct) =>
            {
                if (rec.Method == HttpMethod.Post && IsTokenEndpoint(rec.RequestUri))
                {
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK,
                        "{\"access_token\":\"tok-acc-1\",\"token_type\":\"Bearer\",\"expires_in\":3600,\"refresh_token\":\"tok-ref-1\"}"));
                }
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            });

            var client = new SpotifyClient(store, handler, clock.UtcNow);
            var connectTask = client.ConnectAsync(TestClientId, authUrl =>
            {
                capturedAuthUrl = authUrl;
                var q = ParseQueryFromUrl(authUrl);
                string redirectUri = GetOrEmpty(q, "redirect_uri");
                string state = GetOrEmpty(q, "state");
                int port = ExtractLoopbackPort(redirectUri);
                if (port > 0)
                {
                    callbackTask = Task.Run(() =>
                    {
                        callbackResponse = SendLoopbackGet(port, "/callback?code=code-xyz-99&state=" + Uri.EscapeDataString(state));
                    });
                }
            }, CancellationToken.None);

            WaitTask(connectTask, "full connect");
            if (callbackTask != null) WaitTask(callbackTask, "loopback callback");

            T.Ok(capturedAuthUrl != null, "openBrowser received authorize URL");
            Uri authUri = new Uri(capturedAuthUrl);
            T.Eq("https", authUri.Scheme, "authorize scheme");
            T.Eq("accounts.spotify.com", authUri.Host, "authorize host");
            T.Eq("/authorize", authUri.AbsolutePath, "authorize path");

            var authParams = ParseQueryFromUrl(capturedAuthUrl);
            T.Eq("code", GetOrEmpty(authParams, "response_type"), "response_type=code");
            T.Eq(TestClientId, GetOrEmpty(authParams, "client_id"), "authorize client_id");
            T.Eq("S256", GetOrEmpty(authParams, "code_challenge_method"), "code_challenge_method=S256");

            string challenge = GetOrEmpty(authParams, "code_challenge");
            string stateParam = GetOrEmpty(authParams, "state");
            string authRedirectUri = GetOrEmpty(authParams, "redirect_uri");
            T.Ok(!string.IsNullOrEmpty(challenge), "code_challenge present");
            T.Ok(!string.IsNullOrEmpty(stateParam), "state present");
            T.Ok(ExtractLoopbackPort(authRedirectUri) > 0, "redirect_uri matches http://127.0.0.1:PORT/callback");

            string scopeRaw = GetOrEmpty(authParams, "scope");
            var scopes = new HashSet<string>(scopeRaw.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            T.Ok(scopes.Contains("user-read-playback-state"), "scope user-read-playback-state");
            T.Ok(scopes.Contains("user-read-currently-playing"), "scope user-read-currently-playing");
            T.Ok(scopes.Contains("user-library-read"), "scope user-library-read");
            T.Ok(scopes.Contains("user-library-modify"), "scope user-library-modify");

            T.Ok(callbackResponse != null && callbackResponse.IndexOf("200", StringComparison.Ordinal) >= 0, "loopback returned HTTP 200");

            var reqs = handler.SnapshotRequests();
            T.Eq(1, reqs.Count, "exactly one token HTTP request");
            var tokenReq = reqs[0];
            T.Eq(HttpMethod.Post, tokenReq.Method, "token request is POST");
            T.Ok(IsTokenEndpoint(tokenReq.RequestUri), "token endpoint URL");
            var form = ParseFormEncoded(tokenReq.Body);
            T.Eq("authorization_code", GetOrEmpty(form, "grant_type"), "token grant_type");
            T.Eq(TestClientId, GetOrEmpty(form, "client_id"), "token client_id");
            T.Eq("code-xyz-99", GetOrEmpty(form, "code"), "token code");
            T.Eq(authRedirectUri, GetOrEmpty(form, "redirect_uri"), "redirect_uri identical in both steps");
            T.Ok(string.IsNullOrEmpty(GetOrEmpty(form, "client_secret")), "no client_secret sent");

            string verifier = GetOrEmpty(form, "code_verifier");
            T.Ok(verifier.Length >= 43 && verifier.Length <= 128, "code_verifier length 43-128 (got " + verifier.Length + ")");
            T.Eq(Base64UrlSha256(verifier), challenge, "S256 challenge matches base64url(SHA256(verifier))");

            T.Ok(client.IsConnected, "IsConnected after connect");
            T.Ok(store.SaveCount >= 1 && !string.IsNullOrEmpty(store.Peek()), "tokens persisted to store");

            var verifyHandler = new FakeHandler((req, rec, ct) => Task.FromResult(JsonResponse(HttpStatusCode.OK, "[true]")));
            var reloaded = new SpotifyClient(store, verifyHandler, clock.UtcNow);
            T.Ok(reloaded.IsConnected, "reloaded client IsConnected");
            bool saved = WaitTask(reloaded.IsSavedAsync("spotify:track:check", CancellationToken.None), "verify persisted token");
            T.Ok(saved, "reloaded client call succeeded");
            var vReqs = verifyHandler.SnapshotRequests();
            T.Eq(1, vReqs.Count, "reloaded client made 1 API request");
            T.Eq("Bearer", vReqs[0].AuthScheme, "reloaded auth scheme");
            T.Eq("tok-acc-1", vReqs[0].AuthParameter, "reloaded access token");
        }

        private static void TestConnectWrongState()
        {
            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(null);
            Task callbackTask = null;

            var handler = new FakeHandler((req, rec, ct) =>
                Task.FromResult(JsonResponse(HttpStatusCode.OK,
                    "{\"access_token\":\"should-not-use\",\"expires_in\":3600,\"refresh_token\":\"r\"}")));

            var cts = new CancellationTokenSource();
            var client = new SpotifyClient(store, handler, clock.UtcNow);
            var connectTask = client.ConnectAsync(TestClientId, authUrl =>
            {
                var q = ParseQueryFromUrl(authUrl);
                int port = ExtractLoopbackPort(GetOrEmpty(q, "redirect_uri"));
                string expectedState = GetOrEmpty(q, "state");
                string wrongState = expectedState + "-tampered";
                if (port > 0)
                {
                    callbackTask = Task.Run(() =>
                    {
                        SendLoopbackGet(port, "/callback?code=evil-code&state=" + Uri.EscapeDataString(wrongState));
                    });
                }
            }, cts.Token);

            // A forged answer is refused and the app keeps waiting for the real one (SPEC); then the user cancels.
            for (int i = 0; i < 100 && callbackTask == null; i++) Thread.Sleep(20);
            if (callbackTask != null) WaitTask(callbackTask, "wrong state callback");
            Thread.Sleep(200);
            T.Ok(!connectTask.IsCompleted, "still waiting after a forged answer");
            cts.Cancel();
            SpotifyException ex = ExpectAnySpotifyException(() => WaitTask(connectTask, "wrong state connect"), "wrong state rejected");
            T.Ok(ex != null, "wrong state threw SpotifyException");
            T.Eq(0, handler.SnapshotRequests().Count, "wrong state did not call token endpoint");
            T.Ok(!client.IsConnected, "not connected after wrong state");
            T.Ok(store.Peek() == null, "nothing saved after wrong state");
        }

        private static void TestConnectFaviconIgnored()
        {
            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(null);
            Task callbackTask = null;

            var handler = new FakeHandler((req, rec, ct) =>
            {
                if (rec.Method == HttpMethod.Post && IsTokenEndpoint(rec.RequestUri))
                {
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK,
                        "{\"access_token\":\"fav-acc\",\"expires_in\":3600,\"refresh_token\":\"fav-ref\"}"));
                }
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            });

            var client = new SpotifyClient(store, handler, clock.UtcNow);
            var connectTask = client.ConnectAsync(TestClientId, authUrl =>
            {
                var q = ParseQueryFromUrl(authUrl);
                int port = ExtractLoopbackPort(GetOrEmpty(q, "redirect_uri"));
                string state = GetOrEmpty(q, "state");
                if (port > 0)
                {
                    callbackTask = Task.Run(() =>
                    {
                        SendLoopbackGet(port, "/favicon.ico");
                        SendLoopbackGet(port, "/callback?code=after-fav&state=" + Uri.EscapeDataString(state));
                    });
                }
            }, CancellationToken.None);

            WaitTask(connectTask, "favicon then callback connect");
            if (callbackTask != null) WaitTask(callbackTask, "favicon loopback task");

            T.Ok(client.IsConnected, "connected after /favicon.ico then /callback");
            var reqs = handler.SnapshotRequests();
            T.Eq(1, reqs.Count, "token request sent once");
            T.Eq("after-fav", GetOrEmpty(ParseFormEncoded(reqs[0].Body), "code"), "code from /callback used");
        }

        private static void TestConnectAccessDenied()
        {
            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(null);
            Task callbackTask = null;

            var handler = new FakeHandler((req, rec, ct) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));

            var client = new SpotifyClient(store, handler, clock.UtcNow);
            var connectTask = client.ConnectAsync(TestClientId, authUrl =>
            {
                var q = ParseQueryFromUrl(authUrl);
                int port = ExtractLoopbackPort(GetOrEmpty(q, "redirect_uri"));
                string state = GetOrEmpty(q, "state");
                if (port > 0)
                {
                    callbackTask = Task.Run(() =>
                    {
                        SendLoopbackGet(port, "/callback?error=access_denied&state=" + Uri.EscapeDataString(state));
                    });
                }
            }, CancellationToken.None);

            ExpectSpotifyError(() => WaitTask(connectTask, "access_denied connect"), SpotifyError.Cancelled, "access_denied => Cancelled");
            if (callbackTask != null) WaitTask(callbackTask, "access_denied callback");

            T.Eq(0, handler.SnapshotRequests().Count, "access_denied did not call token endpoint");
            T.Ok(!client.IsConnected, "not connected after access_denied");
            T.Ok(store.Peek() == null, "store empty after access_denied");
        }

        private static void TestConnectCallerCancellation()
        {
            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(null);
            var handler = new FakeHandler((req, rec, ct) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));

            var client = new SpotifyClient(store, handler, clock.UtcNow);
            using (var cts = new CancellationTokenSource())
            {
                cts.CancelAfter(1500);
                var connectTask = client.ConnectAsync(TestClientId, authUrl =>
                {
                    cts.CancelAfter(80);
                }, cts.Token);

                ExpectSpotifyError(() => WaitTask(connectTask, "caller cancel connect"), SpotifyError.Cancelled, "caller cancellation => Cancelled");
            }

            T.Eq(0, handler.SnapshotRequests().Count, "cancelled connect did not call token endpoint");
            T.Ok(!client.IsConnected, "not connected after cancellation");
            T.Ok(store.Peek() == null, "store empty after cancellation");
        }

        private static void TestIsConnectedLifecycle()
        {
            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(null);
            Task callbackTask = null;

            var handler = new FakeHandler((req, rec, ct) =>
            {
                if (rec.Method == HttpMethod.Post && IsTokenEndpoint(rec.RequestUri))
                {
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK,
                        "{\"access_token\":\"life-acc\",\"expires_in\":3600,\"refresh_token\":\"life-ref\"}"));
                }
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            });

            var client = new SpotifyClient(store, handler, clock.UtcNow);
            T.Ok(!client.IsConnected, "IsConnected false before connect");

            var connectTask = client.ConnectAsync(TestClientId, authUrl =>
            {
                var q = ParseQueryFromUrl(authUrl);
                int port = ExtractLoopbackPort(GetOrEmpty(q, "redirect_uri"));
                string state = GetOrEmpty(q, "state");
                if (port > 0)
                {
                    callbackTask = Task.Run(() =>
                    {
                        SendLoopbackGet(port, "/callback?code=life-code&state=" + Uri.EscapeDataString(state));
                    });
                }
            }, CancellationToken.None);

            WaitTask(connectTask, "lifecycle connect");
            if (callbackTask != null) WaitTask(callbackTask, "lifecycle callback");

            T.Ok(client.IsConnected, "IsConnected true after connect");
            T.Ok(!string.IsNullOrEmpty(store.Peek()), "store populated after connect");

            client.Disconnect();
            T.Ok(!client.IsConnected, "IsConnected false after Disconnect");
            T.Ok(store.ClearCount >= 1 && store.Peek() == null, "Disconnect clears store");
            ExpectSpotifyError(() => WaitTask(client.GetQueueAsync(CancellationToken.None), "queue after disconnect"),
                SpotifyError.NotConnected, "GetQueue after Disconnect throws NotConnected");
        }

        private static void TestGetQueueParsing()
        {
            string seedJson = GetSeedConnectedJson();
            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(seedJson);

            string hebrewTitle = "\u05E9\u05D9\u05E8 \u05DC\u05E9\u05DC\u05D5\u05DD";
            string hebrewArtist = "\u05D0\u05E8\u05D9\u05E7 \u05D0\u05D9\u05D9\u05E0\u05E9\u05D8\u05D9\u05D9\u05DF";
            string hebrewEp = "\u05E4\u05E8\u05E7 \u05E8\u05D0\u05E9\u05D5\u05DF";

            string queueJson1 = "{"
                + "\"currently_playing\":{"
                + "  \"type\":\"track\","
                + "  \"uri\":\"spotify:track:heb1\","
                + "  \"name\":\"" + hebrewTitle + "\","
                + "  \"artists\":[{\"name\":\"" + hebrewArtist + "\"}],"
                + "  \"album\":{\"images\":[{\"url\":\"https://img/300.jpg\",\"width\":300},{\"url\":\"https://img/64.jpg\",\"width\":64}]}"
                + "},"
                + "\"queue\":["
                + "  {\"type\":\"track\",\"uri\":\"spotify:track:noimg\",\"name\":\"No Image Track\",\"artists\":[{\"name\":\"Artist A\"},{\"name\":\"Artist B\"}],\"album\":{}},"
                + "  {\"type\":\"episode\",\"uri\":\"spotify:episode:ep1\",\"name\":\"" + hebrewEp + "\",\"show\":{\"name\":\"My Podcast\"},\"images\":[{\"url\":\"https://img/ep128.jpg\",\"width\":128}]},"
                + "  {\"type\":\"track\",\"uri\":\"spotify:track:nullfields\",\"name\":\"Sparse Track\",\"artists\":null,\"album\":null},"
                + "  {\"type\":\"episode\",\"uri\":\"spotify:episode:epnull\",\"name\":\"Sparse Ep\",\"show\":null,\"images\":null}"
                + "]"
                + "}";

            string queueJson2 = "{\"currently_playing\":null,\"queue\":[]}";

            int callIndex = 0;
            var handler = new FakeHandler((req, rec, ct) =>
            {
                callIndex++;
                if (callIndex == 1) return Task.FromResult(JsonResponse(HttpStatusCode.OK, queueJson1));
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, queueJson2));
            });

            var client = new SpotifyClient(store, handler, clock.UtcNow);
            QueueResult r1 = WaitTask(client.GetQueueAsync(CancellationToken.None), "queue full");

            var reqs = handler.SnapshotRequests();
            T.Eq(1, reqs.Count, "queue made 1 request");
            T.Eq(HttpMethod.Get, reqs[0].Method, "queue uses GET");
            T.Eq("https://api.spotify.com/v1/me/player/queue", reqs[0].RequestUri.AbsoluteUri, "queue URL");
            T.Eq("Bearer", reqs[0].AuthScheme, "queue Bearer scheme");
            T.Eq("seed-access", reqs[0].AuthParameter, "queue Bearer token");

            T.Ok(r1 != null && r1.Current != null, "currently_playing parsed");
            T.Eq("spotify:track:heb1", r1.Current.Uri, "current uri");
            T.Eq(hebrewTitle, r1.Current.Title, "current Hebrew title");
            T.Eq(hebrewArtist, r1.Current.Artist, "current Hebrew artist");
            T.Eq("https://img/64.jpg", r1.Current.ImageUrl, "current image");

            T.Ok(r1.Items != null && r1.Items.Count == 4, "queue has 4 items");
            T.Eq("spotify:track:noimg", r1.Items[0].Uri, "item 0 uri");
            T.Eq("No Image Track", r1.Items[0].Title, "item 0 title");
            T.Ok(r1.Items[0].Artist != null && r1.Items[0].Artist.IndexOf("Artist A", StringComparison.Ordinal) >= 0, "item 0 artist");
            T.Ok(string.IsNullOrEmpty(r1.Items[0].ImageUrl), "item 0 missing images => empty/null");

            T.Eq("spotify:episode:ep1", r1.Items[1].Uri, "episode uri");
            T.Eq(hebrewEp, r1.Items[1].Title, "episode Hebrew title");
            T.Eq("My Podcast", r1.Items[1].Artist, "episode show name as Artist");
            T.Eq("https://img/ep128.jpg", r1.Items[1].ImageUrl, "episode image");

            T.Eq("spotify:track:nullfields", r1.Items[2].Uri, "sparse track uri");
            T.Eq("Sparse Track", r1.Items[2].Title, "sparse track title");
            T.Eq("spotify:episode:epnull", r1.Items[3].Uri, "sparse episode uri");
            T.Eq("Sparse Ep", r1.Items[3].Title, "sparse episode title");

            QueueResult r2 = WaitTask(client.GetQueueAsync(CancellationToken.None), "queue null current");
            T.Ok(r2 != null, "null currently_playing result not null");
            T.Ok(r2.Current == null, "null currently_playing => Current is null");
            T.Ok(r2.Items != null && r2.Items.Count == 0, "empty queue => 0 items");
        }

        private static void TestGetQueueImageChoice()
        {
            string seedJson = GetSeedConnectedJson();
            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(seedJson);

            string queueJson = "{"
                + "\"currently_playing\":null,"
                + "\"queue\":["
                + "  {\"type\":\"track\",\"uri\":\"spotify:track:i1\",\"name\":\"Exact64\",\"artists\":[{\"name\":\"A\"}],\"album\":{\"images\":[{\"url\":\"https://i/640\",\"width\":640},{\"url\":\"https://i/64\",\"width\":64},{\"url\":\"https://i/32\",\"width\":32}]}},"
                + "  {\"type\":\"track\",\"uri\":\"spotify:track:i2\",\"name\":\"SmallestAbove64\",\"artists\":[{\"name\":\"A\"}],\"album\":{\"images\":[{\"url\":\"https://i/640\",\"width\":640},{\"url\":\"https://i/128\",\"width\":128},{\"url\":\"https://i/300\",\"width\":300},{\"url\":\"https://i/48\",\"width\":48}]}},"
                + "  {\"type\":\"track\",\"uri\":\"spotify:track:i3\",\"name\":\"AllUnder64\",\"artists\":[{\"name\":\"A\"}],\"album\":{\"images\":[{\"url\":\"https://i/48\",\"width\":48},{\"url\":\"https://i/32\",\"width\":32},{\"url\":\"https://i/16\",\"width\":16}]}},"
                + "  {\"type\":\"track\",\"uri\":\"spotify:track:i4\",\"name\":\"NoWidths\",\"artists\":[{\"name\":\"A\"}],\"album\":{\"images\":[{\"url\":\"https://i/first\"},{\"url\":\"https://i/second\"}]}},"
                + "  {\"type\":\"track\",\"uri\":\"spotify:track:i5\",\"name\":\"EmptyImages\",\"artists\":[{\"name\":\"A\"}],\"album\":{\"images\":[]}}"
                + "]"
                + "}";

            var handler = new FakeHandler((req, rec, ct) => Task.FromResult(JsonResponse(HttpStatusCode.OK, queueJson)));
            var client = new SpotifyClient(store, handler, clock.UtcNow);
            QueueResult r = WaitTask(client.GetQueueAsync(CancellationToken.None), "image choice");

            T.Ok(r != null && r.Items != null && r.Items.Count == 5, "5 items for image choice");
            T.Eq("https://i/64", r.Items[0].ImageUrl, "picks exact width 64");
            T.Eq("https://i/128", r.Items[1].ImageUrl, "picks smallest width >= 64 (128)");
            T.Eq("https://i/48", r.Items[2].ImageUrl, "falls back to first when all < 64");
            T.Eq("https://i/first", r.Items[3].ImageUrl, "falls back to first when width missing");
            T.Ok(string.IsNullOrEmpty(r.Items[4].ImageUrl), "empty images => null or empty");
        }

        private static void TestRefreshBeforeExpiry()
        {
            string seedJson = GetSeedConnectedJson();
            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(seedJson);

            var handler = new FakeHandler((req, rec, ct) =>
            {
                if (rec.Method == HttpMethod.Post && IsTokenEndpoint(rec.RequestUri))
                {
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK,
                        "{\"access_token\":\"refreshed-acc\",\"token_type\":\"Bearer\",\"expires_in\":3600,\"refresh_token\":\"refreshed-ref\"}"));
                }
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, "[true]"));
            });

            var client = new SpotifyClient(store, handler, clock.UtcNow);

            clock.Advance(TimeSpan.FromSeconds(3500));
            bool ok1 = WaitTask(client.IsSavedAsync("spotify:track:t1", CancellationToken.None), "before window");
            T.Ok(ok1, "call before 60s window succeeded");
            var reqs1 = handler.SnapshotRequests();
            T.Eq(1, reqs1.Count, "no refresh when > 60s left");
            T.Eq("seed-access", reqs1[0].AuthParameter, "old token used when > 60s left");

            clock.Advance(TimeSpan.FromSeconds(50));
            bool ok2 = WaitTask(client.IsSavedAsync("spotify:track:t1", CancellationToken.None), "inside window");
            T.Ok(ok2, "call inside 60s window succeeded");
            var reqs2 = handler.SnapshotRequests();
            T.Eq(3, reqs2.Count, "token refresh + API request");
            T.Ok(reqs2[1].Method == HttpMethod.Post && IsTokenEndpoint(reqs2[1].RequestUri), "refresh sent before API");
            var form = ParseFormEncoded(reqs2[1].Body);
            T.Eq("refresh_token", GetOrEmpty(form, "grant_type"), "refresh grant_type");
            T.Eq("seed-refresh", GetOrEmpty(form, "refresh_token"), "refresh token sent");
            T.Eq(TestClientId, GetOrEmpty(form, "client_id"), "refresh client_id");
            T.Eq("refreshed-acc", reqs2[2].AuthParameter, "API used refreshed token");
            T.Ok(store.SaveCount >= 1, "refreshed tokens saved");
        }

        private static void TestRefreshOn401Once()
        {
            string seedJson = GetSeedConnectedJson();

            var clockA = new FakeClock(BaseUtc);
            var storeA = new MemoryTokenStore(seedJson);
            var handlerA = new FakeHandler((req, rec, ct) =>
            {
                if (rec.Method == HttpMethod.Post && IsTokenEndpoint(rec.RequestUri))
                {
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK,
                        "{\"access_token\":\"after-401-acc\",\"expires_in\":3600,\"refresh_token\":\"after-401-ref\"}"));
                }
                if (rec.AuthParameter == "seed-access")
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, "[true]"));
            });

            var clientA = new SpotifyClient(storeA, handlerA, clockA.UtcNow);
            bool saved = WaitTask(clientA.IsSavedAsync("spotify:track:u401", CancellationToken.None), "401 recovery");
            T.Ok(saved, "401 recovered after refresh");
            var reqsA = handlerA.SnapshotRequests();
            T.Eq(3, reqsA.Count, "401 -> refresh -> retry (3 requests)");
            T.Eq("seed-access", reqsA[0].AuthParameter, "initial call used old token");
            T.Ok(reqsA[1].Method == HttpMethod.Post && IsTokenEndpoint(reqsA[1].RequestUri), "second call was refresh");
            T.Eq("after-401-acc", reqsA[2].AuthParameter, "retry used refreshed token");

            var clockB = new FakeClock(BaseUtc);
            var storeB = new MemoryTokenStore(seedJson);
            int tokenCallsB = 0;
            int apiCallsB = 0;
            var handlerB = new FakeHandler((req, rec, ct) =>
            {
                if (rec.Method == HttpMethod.Post && IsTokenEndpoint(rec.RequestUri))
                {
                    Interlocked.Increment(ref tokenCallsB);
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK,
                        "{\"access_token\":\"still-bad-acc\",\"expires_in\":3600}"));
                }
                Interlocked.Increment(ref apiCallsB);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
            });

            var clientB = new SpotifyClient(storeB, handlerB, clockB.UtcNow);
            SpotifyException exB = ExpectAnySpotifyException(
                () => WaitTask(clientB.IsSavedAsync("spotify:track:u401b", CancellationToken.None), "double 401"),
                "double 401 fails");
            T.Ok(exB != null, "double 401 threw SpotifyException");
            T.Eq(1, tokenCallsB, "double 401 refreshed only once");
            T.Eq(2, apiCallsB, "double 401 tried API twice total");
        }

        private static void TestRefreshRotatedAndNonRotated()
        {
            string seedJson = GetSeedConnectedJson();
            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(seedJson);

            int refreshIndex = 0;
            var seenRefreshTokens = new List<string>();
            var handler = new FakeHandler((req, rec, ct) =>
            {
                if (rec.Method == HttpMethod.Post && IsTokenEndpoint(rec.RequestUri))
                {
                    var form = ParseFormEncoded(rec.Body);
                    seenRefreshTokens.Add(GetOrEmpty(form, "refresh_token"));
                    refreshIndex++;
                    if (refreshIndex == 1)
                    {
                        return Task.FromResult(JsonResponse(HttpStatusCode.OK,
                            "{\"access_token\":\"acc-v2\",\"expires_in\":3600}"));
                    }
                    if (refreshIndex == 2)
                    {
                        return Task.FromResult(JsonResponse(HttpStatusCode.OK,
                            "{\"access_token\":\"acc-v3\",\"expires_in\":3600,\"refresh_token\":\"rotated-ref-2\"}"));
                    }
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK,
                        "{\"access_token\":\"acc-v4\",\"expires_in\":3600}"));
                }
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, "[true]"));
            });

            clock.Advance(TimeSpan.FromSeconds(3550));
            var client1 = new SpotifyClient(store, handler, clock.UtcNow);
            WaitTask(client1.IsSavedAsync("spotify:track:r1", CancellationToken.None), "non-rotated refresh");

            clock.Advance(TimeSpan.FromSeconds(3550));
            var client2 = new SpotifyClient(store, handler, clock.UtcNow);
            WaitTask(client2.IsSavedAsync("spotify:track:r2", CancellationToken.None), "rotated refresh");

            clock.Advance(TimeSpan.FromSeconds(3550));
            var client3 = new SpotifyClient(store, handler, clock.UtcNow);
            WaitTask(client3.IsSavedAsync("spotify:track:r3", CancellationToken.None), "post-rotation refresh");

            T.Eq(3, seenRefreshTokens.Count, "3 refresh calls made");
            T.Eq("seed-refresh", seenRefreshTokens[0], "1st refresh used initial refresh token");
            T.Eq("seed-refresh", seenRefreshTokens[1], "2nd refresh kept old refresh token when omitted");
            T.Eq("rotated-ref-2", seenRefreshTokens[2], "3rd refresh used rotated refresh token");
        }

        private static void TestParallelCallsRefreshOnce()
        {
            string seedJson = GetSeedConnectedJson();
            var clock = new FakeClock(BaseUtc);
            clock.Advance(TimeSpan.FromSeconds(3550));
            var store = new MemoryTokenStore(seedJson);

            int tokenCalls = 0;
            var handler = new FakeHandler(async (req, rec, ct) =>
            {
                if (rec.Method == HttpMethod.Post && IsTokenEndpoint(rec.RequestUri))
                {
                    Interlocked.Increment(ref tokenCalls);
                    await Task.Delay(120, ct).ConfigureAwait(false);
                    return JsonResponse(HttpStatusCode.OK,
                        "{\"access_token\":\"parallel-acc\",\"expires_in\":3600,\"refresh_token\":\"parallel-ref\"}");
                }
                return JsonResponse(HttpStatusCode.OK, "[true]");
            });

            var client = new SpotifyClient(store, handler, clock.UtcNow);
            var tasks = new Task<bool>[5];
            for (int i = 0; i < tasks.Length; i++)
                tasks[i] = client.IsSavedAsync("spotify:track:p" + i, CancellationToken.None);

            bool[] results = WaitTask(Task.WhenAll(tasks), "parallel refresh");
            for (int i = 0; i < results.Length; i++)
                T.Ok(results[i], "parallel call " + i + " succeeded");

            T.Eq(1, tokenCalls, "parallel calls refreshed only once");
            var reqs = handler.SnapshotRequests();
            int apiWithNewToken = 0;
            for (int i = 0; i < reqs.Count; i++)
            {
                if (reqs[i].Method == HttpMethod.Get && reqs[i].AuthParameter == "parallel-acc")
                    apiWithNewToken++;
            }
            T.Eq(5, apiWithNewToken, "all 5 parallel API calls used refreshed token");
        }

        private static void TestInvalidGrantClearsStore()
        {
            string seedJson = GetSeedConnectedJson();
            var clock = new FakeClock(BaseUtc);
            clock.Advance(TimeSpan.FromSeconds(3550));
            var store = new MemoryTokenStore(seedJson);

            var handler = new FakeHandler((req, rec, ct) =>
            {
                if (rec.Method == HttpMethod.Post && IsTokenEndpoint(rec.RequestUri))
                {
                    return Task.FromResult(JsonResponse(HttpStatusCode.BadRequest,
                        "{\"error\":\"invalid_grant\",\"error_description\":\"Refresh token revoked\"}"));
                }
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, "[true]"));
            });

            var client = new SpotifyClient(store, handler, clock.UtcNow);
            ExpectSpotifyError(() => WaitTask(client.GetQueueAsync(CancellationToken.None), "invalid_grant"),
                SpotifyError.AuthExpired, "invalid_grant => AuthExpired");

            T.Ok(store.ClearCount >= 1 && store.Peek() == null, "invalid_grant cleared store");
            T.Ok(!client.IsConnected, "not connected after invalid_grant");
        }

        private static void TestNetworkExceptionKeepsStore()
        {
            string seedJson = GetSeedConnectedJson();
            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(seedJson);

            var handler = new FakeHandler((req, rec, ct) =>
            {
                throw new HttpRequestException("simulated network failure");
            });

            var client = new SpotifyClient(store, handler, clock.UtcNow);

            ExpectSpotifyError(() => WaitTask(client.GetQueueAsync(CancellationToken.None), "network api"),
                SpotifyError.Network, "API HttpRequestException => Network");
            T.Eq(0, store.ClearCount, "API network failure did not clear store");
            T.Eq(seedJson, store.Peek(), "API network failure kept stored tokens");
            T.Ok(client.IsConnected, "still connected after API network failure");

            clock.Advance(TimeSpan.FromSeconds(3550));
            ExpectSpotifyError(() => WaitTask(client.GetQueueAsync(CancellationToken.None), "network refresh"),
                SpotifyError.Network, "refresh HttpRequestException => Network");
            T.Eq(0, store.ClearCount, "refresh network failure did not clear store");
            T.Eq(seedJson, store.Peek(), "refresh network failure kept stored tokens");
            T.Ok(client.IsConnected, "still connected after refresh network failure");
        }

        private static void TestServerError5xx()
        {
            string seedJson = GetSeedConnectedJson();
            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(seedJson);

            int n = 0;
            var handler = new FakeHandler((req, rec, ct) =>
            {
                n++;
                HttpStatusCode code = (n == 1) ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.InternalServerError;
                return Task.FromResult(new HttpResponseMessage(code));
            });

            var client = new SpotifyClient(store, handler, clock.UtcNow);
            ExpectSpotifyError(() => WaitTask(client.GetQueueAsync(CancellationToken.None), "503"),
                SpotifyError.Network, "503 => Network");
            ExpectSpotifyError(() => WaitTask(client.IsSavedAsync("spotify:track:e500", CancellationToken.None), "500"),
                SpotifyError.Network, "500 => Network");

            T.Eq(0, store.ClearCount, "5xx did not clear store");
            T.Eq(seedJson, store.Peek(), "5xx kept stored tokens");
            T.Ok(client.IsConnected, "still connected after 5xx");
        }

        private static void TestRateLimit429()
        {
            string seedJson = GetSeedConnectedJson();
            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(seedJson);

            int serverCalls = 0;
            var handler = new FakeHandler((req, rec, ct) =>
            {
                int c = Interlocked.Increment(ref serverCalls);
                if (c == 1)
                {
                    var resp = new HttpResponseMessage((HttpStatusCode)429);
                    resp.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(12));
                    return Task.FromResult(resp);
                }
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, "[true]"));
            });

            var client = new SpotifyClient(store, handler, clock.UtcNow);

            SpotifyException ex1 = ExpectSpotifyError(
                () => WaitTask(client.IsSavedAsync("spotify:track:rl1", CancellationToken.None), "429 first"),
                SpotifyError.RateLimited, "429 => RateLimited");
            T.Eq(1, serverCalls, "429 never auto-retried");
            if (ex1 != null)
                T.Eq(12, ex1.RetryAfterSeconds, "RetryAfterSeconds from header");

            clock.Advance(TimeSpan.FromSeconds(5));
            SpotifyException ex2 = ExpectSpotifyError(
                () => WaitTask(client.IsSavedAsync("spotify:track:rl2", CancellationToken.None), "429 blocked"),
                SpotifyError.RateLimited, "blocked during Retry-After => RateLimited");
            T.Eq(1, serverCalls, "blocked call did not hit server");
            if (ex2 != null)
                T.Ok(ex2.RetryAfterSeconds >= 1 && ex2.RetryAfterSeconds <= 12, "remaining RetryAfterSeconds positive");

            clock.Advance(TimeSpan.FromSeconds(8));
            bool ok = WaitTask(client.IsSavedAsync("spotify:track:rl3", CancellationToken.None), "after Retry-After");
            T.Ok(ok, "call succeeds after Retry-After passes");
            T.Eq(2, serverCalls, "server called once Retry-After passed");
        }

        private static void TestForbidden403()
        {
            string seedJson = GetSeedConnectedJson();
            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(seedJson);

            var handler = new FakeHandler((req, rec, ct) =>
                Task.FromResult(JsonResponse(HttpStatusCode.Forbidden, "{\"error\":{\"status\":403,\"message\":\"Forbidden\"}}")));

            var client = new SpotifyClient(store, handler, clock.UtcNow);
            ExpectSpotifyError(() => WaitTask(client.GetQueueAsync(CancellationToken.None), "403"),
                SpotifyError.Forbidden, "403 => Forbidden");
            T.Eq(0, store.ClearCount, "403 did not clear store");
            T.Ok(client.IsConnected, "still connected after 403");
        }

        private static void TestNotConnected()
        {
            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(null);
            var handler = new FakeHandler((req, rec, ct) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

            var client = new SpotifyClient(store, handler, clock.UtcNow);
            T.Ok(!client.IsConnected, "IsConnected false when store empty");
            ExpectSpotifyError(() => WaitTask(client.GetQueueAsync(CancellationToken.None), "queue not connected"),
                SpotifyError.NotConnected, "GetQueue when not connected");
            ExpectSpotifyError(() => WaitTask(client.IsSavedAsync("spotify:track:abc", CancellationToken.None), "isSaved not connected"),
                SpotifyError.NotConnected, "IsSaved when not connected");
            ExpectSpotifyError(() => WaitTask(client.SaveAsync("spotify:track:abc", CancellationToken.None), "save not connected"),
                SpotifyError.NotConnected, "Save when not connected");
            T.Eq(0, handler.SnapshotRequests().Count, "not connected made no HTTP requests");
        }

        private static void TestSaveUsesPutAndEscapedUri()
        {
            string seedJson = GetSeedConnectedJson();
            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(seedJson);

            var handler = new FakeHandler((req, rec, ct) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

            var client = new SpotifyClient(store, handler, clock.UtcNow);
            string trackUri = "spotify:track:4uLU6hMCjMI75M1A2tKUQC";
            WaitTask(client.SaveAsync(trackUri, CancellationToken.None), "save track");

            var reqs = handler.SnapshotRequests();
            T.Eq(1, reqs.Count, "Save made 1 request");
            T.Eq(HttpMethod.Put, reqs[0].Method, "Save uses PUT");
            T.Eq("https", reqs[0].RequestUri.Scheme, "Save scheme");
            T.Eq("api.spotify.com", reqs[0].RequestUri.Host, "Save host");
            T.Eq("/v1/me/library", reqs[0].RequestUri.AbsolutePath, "Save path");
            string expectedEscaped = "uris=" + Uri.EscapeDataString(trackUri);
            T.Ok(reqs[0].RequestUri.Query.IndexOf(expectedEscaped, StringComparison.OrdinalIgnoreCase) >= 0,
                "Save query contains escaped uri (" + reqs[0].RequestUri.Query + ")");
            T.Eq("Bearer", reqs[0].AuthScheme, "Save Bearer scheme");
            T.Eq("seed-access", reqs[0].AuthParameter, "Save Bearer token");
            T.Ok(string.IsNullOrEmpty(reqs[0].Body), "Save has no body");
        }

        private static void TestVolume()
        {
            var clock = new FakeClock(BaseUtc);
            HttpStatusCode code = HttpStatusCode.OK; string body = "";
            var handler = new FakeHandler((req, rec, ct) => Task.FromResult(JsonResponse(code, body)));
            var client = new SpotifyClient(new MemoryTokenStore(GetSeedConnectedJson()), handler, clock.UtcNow);
            Func<string, string> read = delegate(string b) { body = b; VolumeInfo v = WaitTask(client.GetVolumeAsync(CancellationToken.None), "volume"); return v.Access + " " + v.Percent; };

            T.Eq("Ok 57", read("{\"device\":{\"is_restricted\":false,\"supports_volume\":true,\"volume_percent\":57}}"), "volume: read");
            T.Eq("/v1/me/player", handler.SnapshotRequests()[0].RequestUri.AbsolutePath, "volume: asked at the player");
            T.Eq("Ok 0", read("{\"device\":{\"supports_volume\":true,\"volume_percent\":0}}"), "volume: silent is not missing");
            T.Eq("Ok 30", read("{\"device\":{\"volume_percent\":30}}"), "volume: supports_volume missing counts as yes");
            T.Eq("Ok 100", read("{\"device\":{\"volume_percent\":140}}"), "volume: never above 100");
            T.Eq("Unsupported 0", read("{\"device\":{\"supports_volume\":false,\"volume_percent\":100}}"), "volume: a device that doesn't allow it");
            T.Eq("Unsupported 0", read("{\"device\":{\"is_restricted\":true,\"supports_volume\":true,\"volume_percent\":50}}"), "volume: a restricted device");
            T.Eq("Unsupported 0", read("{\"device\":{\"supports_volume\":true,\"volume_percent\":null}}"), "volume: no number");
            foreach (string none in new[] { "", "{}", "{\"device\":null}", "[]", "not json" }) T.Eq("NoDevice 0", read(none), "volume: no device (" + none + ")");

            code = HttpStatusCode.NoContent; body = "";
            int before = handler.SnapshotRequests().Count;
            foreach (int v in new[] { 35, -5, 250 }) WaitTask(client.SetVolumeAsync(v, CancellationToken.None), "set volume");
            var reqs = handler.SnapshotRequests();
            T.Eq(HttpMethod.Put, reqs[before].Method, "volume: PUT"); T.Eq("/v1/me/player/volume", reqs[before].RequestUri.AbsolutePath, "volume: address");
            T.Eq("?volume_percent=35", reqs[before].RequestUri.Query, "volume: value"); T.Eq("?volume_percent=0", reqs[before + 1].RequestUri.Query, "volume: never below 0"); T.Eq("?volume_percent=100", reqs[before + 2].RequestUri.Query, "volume: never above 100");

            foreach (string b in new[] { "{\"error\":{\"status\":403,\"message\":\"m\",\"reason\":\"VOLUME_CONTROL_DISALLOW\"}}", "", "x", "{\"error\":\"text\"}", "[1]" })
            {
                code = HttpStatusCode.Forbidden; body = b; SpotifyException e = null;
                try { client.SetVolumeAsync(1, CancellationToken.None).GetAwaiter().GetResult(); } catch (SpotifyException x) { e = x; }
                T.Ok(e != null && e.Error == SpotifyError.Forbidden && e.Status == 403 && e.Reason == (b.Contains("DISALLOW") ? "VOLUME_CONTROL_DISALLOW" : null), "volume: the reason of a refusal (" + b + ")");
            }
        }

        private static void TestIsSavedTrueAndFalse()
        {
            string seedJson = GetSeedConnectedJson();
            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(seedJson);

            int n = 0;
            var handler = new FakeHandler((req, rec, ct) =>
            {
                n++;
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, n == 1 ? "[true]" : "[false]"));
            });

            var client = new SpotifyClient(store, handler, clock.UtcNow);
            string uri1 = "spotify:track:saved1";
            string uri2 = "spotify:track:unsaved2";

            bool res1 = WaitTask(client.IsSavedAsync(uri1, CancellationToken.None), "isSaved true");
            bool res2 = WaitTask(client.IsSavedAsync(uri2, CancellationToken.None), "isSaved false");

            T.Eq(true, res1, "IsSaved returns true");
            T.Eq(false, res2, "IsSaved returns false");

            var reqs = handler.SnapshotRequests();
            T.Eq(2, reqs.Count, "IsSaved made 2 requests");
            T.Eq(HttpMethod.Get, reqs[0].Method, "IsSaved uses GET");
            T.Eq("/v1/me/library/contains", reqs[0].RequestUri.AbsolutePath, "IsSaved path");
            T.Ok(reqs[0].RequestUri.Query.IndexOf("uris=" + Uri.EscapeDataString(uri1), StringComparison.OrdinalIgnoreCase) >= 0,
                "IsSaved 1 escaped uri");
            T.Ok(reqs[1].RequestUri.Query.IndexOf("uris=" + Uri.EscapeDataString(uri2), StringComparison.OrdinalIgnoreCase) >= 0,
                "IsSaved 2 escaped uri");
        }

        private static void TestCorruptJsonInStore()
        {
            var clock = new FakeClock(BaseUtc);
            string[] badValues = new string[] { "{not valid json!!!", "", "{}", "null", "[]" };
            for (int i = 0; i < badValues.Length; i++)
            {
                var store = new MemoryTokenStore(badValues[i]);
                var handler = new FakeHandler((req, rec, ct) =>
                    Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
                var client = new SpotifyClient(store, handler, clock.UtcNow);
                T.Ok(!client.IsConnected, "corrupt store[" + i + "] => not connected");
                ExpectSpotifyError(() => WaitTask(client.GetQueueAsync(CancellationToken.None), "corrupt store[" + i + "]"),
                    SpotifyError.NotConnected, "corrupt store[" + i + "] => NotConnected");
                T.Eq(0, handler.SnapshotRequests().Count, "corrupt store[" + i + "] made no HTTP calls");
            }
        }

        private static void TestClientIdIn()
        {
            const string id = "0123456789abcdef0123456789abcdef";
            const string upper = "0123456789ABCDEFabcdef0123456789";

            T.Eq(id, SpotifyClient.ClientIdIn(id), "plain 32-hex ID");
            T.Eq(upper, SpotifyClient.ClientIdIn(upper), "mixed-case 32-hex ID");
            T.Eq(id, SpotifyClient.ClientIdIn("  \r\n\t " + id + " \n\r "), "spaces and line breaks around ID");
            T.Eq(id, SpotifyClient.ClientIdIn("https://developer.spotify.com/dashboard/" + id), "dashboard address without tail");
            T.Eq(id, SpotifyClient.ClientIdIn("developer.spotify.com/dashboard/" + id), "dashboard address without scheme");
            T.Eq(id, SpotifyClient.ClientIdIn("https://developer.spotify.com/dashboard/" + id + "/settings"), "dashboard address with path tail");
            T.Eq(id, SpotifyClient.ClientIdIn("https://developer.spotify.com/dashboard/" + id + "/"), "dashboard address with slash tail");
            T.Eq(id, SpotifyClient.ClientIdIn("https://developer.spotify.com/dashboard/" + id + "?tab=users#top"), "dashboard address with query and fragment tail");
            T.Eq(id, SpotifyClient.ClientIdIn("  https://developer.spotify.com/dashboard/" + id + "/settings \r\n"), "dashboard address with surrounding whitespace");

            T.Eq((string)null, SpotifyClient.ClientIdIn(id.Substring(0, 31)), "31 characters rejected");
            T.Eq((string)null, SpotifyClient.ClientIdIn(id + "a"), "33 characters rejected");
            T.Eq((string)null, SpotifyClient.ClientIdIn("https://developer.spotify.com/dashboard/" + id.Substring(0, 31)), "dashboard 31 chars rejected");
            T.Eq((string)null, SpotifyClient.ClientIdIn("https://developer.spotify.com/dashboard/" + id + "0"), "dashboard 33 chars rejected");
            T.Eq((string)null, SpotifyClient.ClientIdIn("https://developer.spotify.com/dashboard/" + id + "0/settings"), "dashboard 33 chars with tail rejected");
            T.Eq((string)null, SpotifyClient.ClientIdIn("0123456789abcdef0123456789abcdef01234567"), "40-character hash rejected");
            T.Eq((string)null, SpotifyClient.ClientIdIn("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz"), "non-hex 32 chars rejected");
            T.Eq((string)null, SpotifyClient.ClientIdIn("https://example.com/" + id), "other web address rejected");
            T.Eq((string)null, SpotifyClient.ClientIdIn("https://example.com/dashboard/" + id), "other host dashboard rejected");
            T.Eq((string)null, SpotifyClient.ClientIdIn("https://notdeveloper.spotify.com/dashboard/" + id), "lookalike host rejected");
            T.Eq((string)null, SpotifyClient.ClientIdIn("https://developer.spotify.com/dashboard/create"), "dashboard create page rejected");
            T.Eq((string)null, SpotifyClient.ClientIdIn(SpotifyClient.RedirectUri), "redirect URI rejected");
            T.Eq((string)null, SpotifyClient.ClientIdIn(null), "null rejected");
            T.Eq((string)null, SpotifyClient.ClientIdIn(""), "empty rejected");
            T.Eq((string)null, SpotifyClient.ClientIdIn("   \r\n\t  "), "whitespace rejected");
        }

        private static void TestCheckClientAsync()
        {
            const string id = "0123456789abcdef0123456789abcdef";
            var clock = new FakeClock(BaseUtc);

            var okHandler = new FakeHandler((req, rec, ct) =>
                Task.FromResult(JsonResponse(HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\",\"error_description\":\"Invalid authorization code\"}")));
            var okClient = new SpotifyClient(new MemoryTokenStore(null), okHandler, clock.UtcNow);
            T.Eq(true, WaitTask(okClient.CheckClientAsync(id, CancellationToken.None), "check invalid_grant"), "invalid_grant => true");
            var reqs = okHandler.SnapshotRequests();
            T.Eq(1, reqs.Count, "CheckClientAsync sent 1 request");
            T.Eq(HttpMethod.Post, reqs[0].Method, "CheckClientAsync uses POST");
            T.Ok(IsTokenEndpoint(reqs[0].RequestUri), "CheckClientAsync hits token endpoint");
            var form = ParseFormEncoded(reqs[0].Body);
            T.Eq("authorization_code", GetOrEmpty(form, "grant_type"), "CheckClientAsync grant_type");
            T.Eq(id, GetOrEmpty(form, "client_id"), "CheckClientAsync client_id");
            T.Eq("x", GetOrEmpty(form, "code"), "CheckClientAsync code=x");
            T.Eq(SpotifyClient.RedirectUri, GetOrEmpty(form, "redirect_uri"), "CheckClientAsync redirect_uri");
            T.Eq(64, GetOrEmpty(form, "code_verifier").Length, "CheckClientAsync code_verifier is 64 chars");

            var badHandler = new FakeHandler((req, rec, ct) =>
                Task.FromResult(JsonResponse(HttpStatusCode.BadRequest, "{\"error\":\"invalid_client\",\"error_description\":\"Invalid client\"}")));
            var badClient = new SpotifyClient(new MemoryTokenStore(null), badHandler, clock.UtcNow);
            T.Eq(false, WaitTask(badClient.CheckClientAsync(id, CancellationToken.None), "check invalid_client"), "invalid_client => false");

            var errHandler = new FakeHandler((req, rec, ct) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));
            var errClient = new SpotifyClient(new MemoryTokenStore(null), errHandler, clock.UtcNow);
            ExpectSpotifyError(() => WaitTask(errClient.CheckClientAsync(id, CancellationToken.None), "check 500"),
                SpotifyError.Network, "500 => Network");

            var netHandler = new FakeHandler((req, rec, ct) => { throw new HttpRequestException("offline"); });
            var netClient = new SpotifyClient(new MemoryTokenStore(null), netHandler, clock.UtcNow);
            ExpectSpotifyError(() => WaitTask(netClient.CheckClientAsync(id, CancellationToken.None), "check offline"),
                SpotifyError.Network, "no network => Network");

            int rateCalls = 0;
            var rateHandler = new FakeHandler((req, rec, ct) =>
            {
                Interlocked.Increment(ref rateCalls);
                var resp = new HttpResponseMessage((HttpStatusCode)429);
                resp.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(15));
                return Task.FromResult(resp);
            });
            var rateClient = new SpotifyClient(new MemoryTokenStore(null), rateHandler, clock.UtcNow);
            ExpectSpotifyError(() => WaitTask(rateClient.CheckClientAsync(id, CancellationToken.None), "check 429"),
                SpotifyError.Unknown, "429 => Unknown");
            ExpectSpotifyError(() => WaitTask(rateClient.CheckClientAsync(id, CancellationToken.None), "check 429 blocked"),
                SpotifyError.Unknown, "blocked during Retry-After => Unknown");
            T.Eq(1, rateCalls, "blocked CheckClientAsync did not hit server");

            var weirdHandler = new FakeHandler((req, rec, ct) =>
                Task.FromResult(JsonResponse(HttpStatusCode.BadRequest, "{\"error\":\"invalid_request\"}")));
            var weirdClient = new SpotifyClient(new MemoryTokenStore(null), weirdHandler, clock.UtcNow);
            ExpectSpotifyError(() => WaitTask(weirdClient.CheckClientAsync(id, CancellationToken.None), "check unexpected 400"),
                SpotifyError.Unknown, "unexpected 400 => Unknown");

            var okStatusHandler = new FakeHandler((req, rec, ct) =>
                Task.FromResult(JsonResponse(HttpStatusCode.Forbidden, "{}")));
            var okStatusClient = new SpotifyClient(new MemoryTokenStore(null), okStatusHandler, clock.UtcNow);
            ExpectSpotifyError(() => WaitTask(okStatusClient.CheckClientAsync(id, CancellationToken.None), "check 403"),
                SpotifyError.Unknown, "403 => Unknown");

            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                var cancelHandler = new FakeHandler((req, rec, ct) => { ct.ThrowIfCancellationRequested(); return Task.FromResult(JsonResponse(HttpStatusCode.OK, "{}")); });
                var cancelClient = new SpotifyClient(new MemoryTokenStore(null), cancelHandler, clock.UtcNow);
                ExpectSpotifyError(() => WaitTask(cancelClient.CheckClientAsync(id, cts.Token), "check cancelled"),
                    SpotifyError.Cancelled, "cancelled => Cancelled");
            }
        }

        private static void TestCallbackPages()
        {
            var clock = new FakeClock(BaseUtc);
            string okResp = null;
            Task okCb = null;
            var okHandler = new FakeHandler((req, rec, ct) =>
                Task.FromResult(JsonResponse(HttpStatusCode.OK,
                    "{\"access_token\":\"cb-acc\",\"expires_in\":3600,\"refresh_token\":\"cb-ref\"}")));
            var okClient = new SpotifyClient(new MemoryTokenStore(null), okHandler, clock.UtcNow);
            var okTask = okClient.ConnectAsync(TestClientId, authUrl =>
            {
                var q = ParseQueryFromUrl(authUrl);
                int port = ExtractLoopbackPort(GetOrEmpty(q, "redirect_uri"));
                string state = GetOrEmpty(q, "state");
                okCb = Task.Run(() => { okResp = SendLoopbackGet(port, "/callback?code=cb-secret-code&state=" + Uri.EscapeDataString(state)); });
            }, CancellationToken.None);
            WaitTask(okTask, "callback ok connect");
            if (okCb != null) WaitTask(okCb, "callback ok response");

            T.Ok(okResp != null && okResp.IndexOf("window.close", StringComparison.Ordinal) >= 0, "success page has window.close");
            T.Ok(okResp.IndexOf("הכול מוכן! אפשר לסגור את הדף הזה.", StringComparison.Ordinal) >= 0, "success page has Hebrew title");
            T.Ok(okResp.IndexOf("ממשיכים בנגן.", StringComparison.Ordinal) >= 0, "success page has Hebrew subtitle");
            T.Ok(okResp.IndexOf("All done! You can close this tab.", StringComparison.Ordinal) >= 0, "success page has English title");
            T.Ok(okResp.IndexOf("Continue in the player.", StringComparison.Ordinal) >= 0, "success page has English subtitle");
            T.Ok(okResp.IndexOf("cb-secret-code", StringComparison.Ordinal) < 0, "success page does not echo code");

            string cancelResp = null;
            Task cancelCb = null;
            var cancelHandler = new FakeHandler((req, rec, ct) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));
            var cancelClient = new SpotifyClient(new MemoryTokenStore(null), cancelHandler, clock.UtcNow);
            var cancelTask = cancelClient.ConnectAsync(TestClientId, authUrl =>
            {
                var q = ParseQueryFromUrl(authUrl);
                int port = ExtractLoopbackPort(GetOrEmpty(q, "redirect_uri"));
                string state = GetOrEmpty(q, "state");
                cancelCb = Task.Run(() => { cancelResp = SendLoopbackGet(port, "/callback?error=access_denied&state=" + Uri.EscapeDataString(state)); });
            }, CancellationToken.None);
            ExpectSpotifyError(() => WaitTask(cancelTask, "callback cancel connect"), SpotifyError.Cancelled, "callback cancel => Cancelled");
            if (cancelCb != null) WaitTask(cancelCb, "callback cancel response");

            T.Ok(cancelResp != null && cancelResp.IndexOf("החיבור בוטל. אפשר לסגור את הדף.", StringComparison.Ordinal) >= 0, "cancelled page keeps Hebrew text");
            T.Ok(cancelResp.IndexOf("Cancelled. You can close this page.", StringComparison.Ordinal) >= 0, "cancelled page keeps English text");
            T.Ok(cancelResp.IndexOf("<script", StringComparison.OrdinalIgnoreCase) < 0 && cancelResp.IndexOf("window.close", StringComparison.Ordinal) < 0, "cancelled page has no script");
        }

        // --- Helpers ---

        private static string GetSeedConnectedJson()
        {
            if (_cachedSeedJson != null) return _cachedSeedJson;

            var clock = new FakeClock(BaseUtc);
            var store = new MemoryTokenStore(null);
            Task callbackTask = null;

            var handler = new FakeHandler((req, rec, ct) =>
            {
                if (rec.Method == HttpMethod.Post && IsTokenEndpoint(rec.RequestUri))
                {
                    return Task.FromResult(JsonResponse(HttpStatusCode.OK,
                        "{\"access_token\":\"seed-access\",\"token_type\":\"Bearer\",\"expires_in\":3600,\"refresh_token\":\"seed-refresh\"}"));
                }
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            });

            var client = new SpotifyClient(store, handler, clock.UtcNow);
            var connectTask = client.ConnectAsync(TestClientId, authUrl =>
            {
                var q = ParseQueryFromUrl(authUrl);
                int port = ExtractLoopbackPort(GetOrEmpty(q, "redirect_uri"));
                string state = GetOrEmpty(q, "state");
                if (port > 0)
                {
                    callbackTask = Task.Run(() =>
                    {
                        SendLoopbackGet(port, "/callback?code=seed-code&state=" + Uri.EscapeDataString(state));
                    });
                }
            }, CancellationToken.None);

            WaitTask(connectTask, "seed connect");
            if (callbackTask != null) WaitTask(callbackTask, "seed callback");

            string json = store.Peek();
            if (string.IsNullOrEmpty(json))
                throw new InvalidOperationException("Seed connect did not persist tokens");

            _cachedSeedJson = json;
            return _cachedSeedJson;
        }

        private static bool IsTokenEndpoint(Uri uri)
        {
            return uri != null
                && string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase)
                && string.Equals(uri.Host, "accounts.spotify.com", StringComparison.OrdinalIgnoreCase)
                && string.Equals(uri.AbsolutePath, "/api/token", StringComparison.Ordinal);
        }

        private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json)
        {
            var resp = new HttpResponseMessage(status);
            resp.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return resp;
        }

        private static void WaitTask(Task task, string label)
        {
            if (!task.Wait(WaitTimeoutMs))
                throw new TimeoutException("Timed out waiting for " + label);
        }

        private static TResult WaitTask<TResult>(Task<TResult> task, string label)
        {
            if (!task.Wait(WaitTimeoutMs))
                throw new TimeoutException("Timed out waiting for " + label);
            return task.Result;
        }

        private static SpotifyException ExpectSpotifyError(Action action, SpotifyError expected, string label)
        {
            SpotifyException se = CaptureSpotifyException(action, label);
            if (se != null)
                T.Eq(expected, se.Error, label);
            return se;
        }

        private static SpotifyException ExpectAnySpotifyException(Action action, string label)
        {
            return CaptureSpotifyException(action, label);
        }

        private static SpotifyException CaptureSpotifyException(Action action, string label)
        {
            try
            {
                action();
            }
            catch (AggregateException agg)
            {
                Exception inner = agg.Flatten().InnerExceptions[0];
                var se = inner as SpotifyException;
                if (se == null)
                {
                    T.Ok(false, label + " (expected SpotifyException, got " + inner.GetType().Name + ": " + inner.Message + ")");
                    return null;
                }
                return se;
            }
            catch (SpotifyException se)
            {
                return se;
            }
            T.Ok(false, label + " (expected SpotifyException, but succeeded)");
            return null;
        }

        private static Dictionary<string, string> ParseQueryFromUrl(string url)
        {
            int idx = url.IndexOf('?');
            if (idx < 0 || idx == url.Length - 1) return new Dictionary<string, string>(StringComparer.Ordinal);
            string query = url.Substring(idx + 1);
            int hash = query.IndexOf('#');
            if (hash >= 0) query = query.Substring(0, hash);
            return ParseFormEncoded(query);
        }

        private static Dictionary<string, string> ParseFormEncoded(string text)
        {
            var dict = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(text)) return dict;
            string[] pairs = text.Split('&');
            for (int i = 0; i < pairs.Length; i++)
            {
                string pair = pairs[i];
                if (pair.Length == 0) continue;
                int eq = pair.IndexOf('=');
                string k = eq >= 0 ? pair.Substring(0, eq) : pair;
                string v = eq >= 0 ? pair.Substring(eq + 1) : "";
                dict[UrlDecode(k)] = UrlDecode(v);
            }
            return dict;
        }

        private static string UrlDecode(string s)
        {
            return Uri.UnescapeDataString(s.Replace('+', ' '));
        }

        private static string GetOrEmpty(Dictionary<string, string> dict, string key)
        {
            string val;
            return dict.TryGetValue(key, out val) ? val : "";
        }

        private static int ExtractLoopbackPort(string redirectUri)
        {
            if (string.IsNullOrEmpty(redirectUri)) return -1;
            Match m = RedirectUriRegex.Match(redirectUri);
            if (!m.Success) return -1;
            int port;
            if (!int.TryParse(m.Groups[1].Value, out port)) return -1;
            return (port >= 1 && port <= 65535) ? port : -1;
        }

        private static string Base64UrlSha256(string verifier)
        {
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.ASCII.GetBytes(verifier));
                return Convert.ToBase64String(hash).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            }
        }

        private static string SendLoopbackGet(int port, string pathAndQuery)
        {
            Exception lastErr = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    using (var tcp = new TcpClient())
                    {
                        tcp.SendTimeout = 2500;
                        tcp.ReceiveTimeout = 2500;
                        IAsyncResult ar = tcp.BeginConnect(IPAddress.Loopback, port, null, null);
                        if (!ar.AsyncWaitHandle.WaitOne(2500))
                            throw new TimeoutException("Loopback TCP connect timed out on port " + port);
                        tcp.EndConnect(ar);

                        using (NetworkStream stream = tcp.GetStream())
                        {
                            string req = "GET " + pathAndQuery + " HTTP/1.1\r\nHost: 127.0.0.1:" + port + "\r\nConnection: close\r\n\r\n";
                            byte[] reqBytes = Encoding.ASCII.GetBytes(req);
                            stream.Write(reqBytes, 0, reqBytes.Length);
                            stream.Flush();

                            using (var ms = new MemoryStream())
                            {
                                byte[] buf = new byte[1024];
                                try
                                {
                                    while (true)
                                    {
                                        int read = stream.Read(buf, 0, buf.Length);
                                        if (read <= 0) break;
                                        ms.Write(buf, 0, read);
                                        if (ms.Length > 65536 || HasCompleteContentLengthBody(ms))
                                            break;
                                    }
                                }
                                catch (IOException)
                                {
                                    // Peer closed or timed out after receiving the request
                                }
                                return Encoding.UTF8.GetString(ms.ToArray());
                            }
                        }
                    }
                }
                catch (SocketException ex)
                {
                    lastErr = ex;
                    Thread.Sleep(25);
                }
            }
            throw lastErr ?? new IOException("Loopback request failed on port " + port);
        }

        private static bool HasCompleteContentLengthBody(MemoryStream ms)
        {
            byte[] data = ms.GetBuffer();
            int len = (int)ms.Length;
            int headerEnd = -1;
            for (int i = 0; i <= len - 4; i++)
            {
                if (data[i] == '\r' && data[i + 1] == '\n' && data[i + 2] == '\r' && data[i + 3] == '\n')
                {
                    headerEnd = i + 4;
                    break;
                }
            }
            if (headerEnd < 0) return false;
            string headers = Encoding.ASCII.GetString(data, 0, headerEnd);
            string[] lines = headers.Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                {
                    int cl;
                    if (int.TryParse(lines[i].Substring("Content-Length:".Length).Trim(), out cl))
                        return (len - headerEnd) >= cl;
                }
            }
            return false;
        }

        private sealed class FakeClock
        {
            private readonly object _gate = new object();
            private DateTime _now;

            public FakeClock(DateTime startUtc)
            {
                _now = DateTime.SpecifyKind(startUtc, DateTimeKind.Utc);
            }

            public DateTime UtcNow()
            {
                lock (_gate) { return _now; }
            }

            public void Advance(TimeSpan delta)
            {
                lock (_gate) { _now = _now.Add(delta); }
            }
        }

        private sealed class MemoryTokenStore : ITokenStore
        {
            private readonly object _gate = new object();
            private string _json;
            public int SaveCount;
            public int ClearCount;

            public MemoryTokenStore(string initialJson)
            {
                _json = initialJson;
            }

            public string Load()
            {
                lock (_gate) { return _json; }
            }

            public void Save(string json)
            {
                lock (_gate)
                {
                    _json = json;
                    SaveCount++;
                }
            }

            public void Clear()
            {
                lock (_gate)
                {
                    _json = null;
                    ClearCount++;
                }
            }

            public string Peek()
            {
                lock (_gate) { return _json; }
            }
        }

        private sealed class RecordedRequest
        {
            public HttpMethod Method;
            public Uri RequestUri;
            public string Body;
            public string ContentType;
            public string AuthScheme;
            public string AuthParameter;
        }

        private sealed class FakeHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, RecordedRequest, CancellationToken, Task<HttpResponseMessage>> _responder;
            private readonly object _gate = new object();
            private readonly List<RecordedRequest> _requests = new List<RecordedRequest>();

            public FakeHandler(Func<HttpRequestMessage, RecordedRequest, CancellationToken, Task<HttpResponseMessage>> responder)
            {
                _responder = responder;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                string body = null;
                string contentType = null;
                if (request.Content != null)
                {
                    body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (request.Content.Headers != null && request.Content.Headers.ContentType != null)
                        contentType = request.Content.Headers.ContentType.MediaType;
                }

                var rec = new RecordedRequest();
                rec.Method = request.Method;
                rec.RequestUri = request.RequestUri;
                rec.Body = body;
                rec.ContentType = contentType;
                if (request.Headers != null && request.Headers.Authorization != null)
                {
                    rec.AuthScheme = request.Headers.Authorization.Scheme;
                    rec.AuthParameter = request.Headers.Authorization.Parameter;
                }

                lock (_gate) { _requests.Add(rec); }
                return await _responder(request, rec, cancellationToken).ConfigureAwait(false);
            }

            public List<RecordedRequest> SnapshotRequests()
            {
                lock (_gate) { return new List<RecordedRequest>(_requests); }
            }
        }
    }
}
