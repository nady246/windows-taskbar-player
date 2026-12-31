using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace TaskbarPlayer
{
    public sealed class QueueItem { public string Uri, Title, Artist, ImageUrl; public double Seconds; }
    public sealed class QueueResult { public QueueItem Current; public List<QueueItem> Items = new List<QueueItem>(); }
    public enum SpotifyError { NotConnected, AuthExpired, Forbidden, RateLimited, Network, Cancelled, BadClientId, Unknown, NoMatch, NeedsReconnect, SongChanged, NoSong }

    /// <summary>Whether the volume of what plays now can be changed. NoDevice: Spotify is asleep or closed. Unsupported: for example a phone.</summary>
    public enum VolumeAccess { Unknown, Ok, NoDevice, Unsupported }
    public sealed class VolumeInfo { public VolumeAccess Access; public int Percent; }

    public sealed class SpotifyException : Exception
    {
        public SpotifyError Error; public int RetryAfterSeconds;
        public int Status; public string Reason;      // Spotify's own answer, when there was one
        public SpotifyException() { }
        public SpotifyException(SpotifyError e) : base("Spotify: " + e) { Error = e; }
    }

    public interface ITokenStore { string Load(); void Save(string json); void Clear(); }

    /// <summary>Spotify Web API with Authorization Code + PKCE. The tokens never leave this class unencrypted except to the store.</summary>
    public sealed class SpotifyClient
    {
        const string TokenUrl = "https://accounts.spotify.com/api/token", Api = "https://api.spotify.com/v1/";
        const string Scopes = "user-read-playback-state user-read-currently-playing user-library-read user-library-modify " + Control;
        const string Control = "user-modify-playback-state";

        /// <summary>The address to register at Spotify. Fixed, because the user copies it into a form there.</summary>
        public const int Port = 43821;
        public const string RedirectUri = "http://127.0.0.1:43821/callback";

        sealed class Tokens { public string ClientId, Access, Refresh, Scope; public DateTime Expires; public bool Told; }
        sealed class Reply { public int Status; public string Body; public int RetryAfter; }

        readonly ITokenStore store; readonly HttpClient http; readonly Func<DateTime> now;
        readonly SemaphoreSlim refreshing = new SemaphoreSlim(1, 1);
        readonly object gate = new object();      // tokens in memory and in the store change together
        volatile Tokens tokens;
        DateTime blockedUntil = DateTime.MinValue;

        public SpotifyClient(ITokenStore store, HttpMessageHandler handler, Func<DateTime> utcNow)
        {
            this.store = store; now = utcNow;
            http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 4 * 1024 * 1024 };
            tokens = Parse(store.Load());
        }

        public bool IsConnected { get { return tokens != null; } }

        /// <summary>False for a connection made before the app could change the song: the user has to approve once more.</summary>
        public bool CanControl { get { Tokens t = tokens; return t != null && (" " + t.Scope + " ").Contains(" " + Control + " "); } }

        /// <summary>The app this connection was made with.</summary>
        public string ClientId { get { Tokens t = tokens; return t == null ? null : t.ClientId; } }

        /// <summary>The user already heard that this connection is broken. Kept with the keys, so a restart doesn't repeat it.</summary>
        public bool Told
        {
            get { Tokens t = tokens; return t != null && t.Told; }
            set { lock (gate) { if (tokens == null || tokens.Told == value) return; tokens.Told = value; store.Save(Serialize(tokens)); } }
        }

        public void Disconnect() { lock (gate) { tokens = null; store.Clear(); } }

        /// <summary>Finds a 32-hex Client ID either on its own or in a Spotify dashboard address.</summary>
        public static string ClientIdIn(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string s = text.Trim();
            if (s.Length == 32 && IsHex(s, 0, 32)) return s;
            const string marker = "developer.spotify.com/dashboard/";
            int pos = 0;
            while ((pos = s.IndexOf(marker, pos, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                bool head = pos == 0 || s[pos - 1] == '/' || char.IsWhiteSpace(s[pos - 1]);
                int start = pos + marker.Length, end = start + 32;
                if (head && end <= s.Length && IsHex(s, start, 32)
                    && (end == s.Length || !(char.IsLetterOrDigit(s[end]) || s[end] == '-' || s[end] == '_')))
                    return s.Substring(start, 32);
                pos += marker.Length;
            }
            return null;
        }

        static bool IsHex(string s, int start, int count)
        {
            for (int i = 0; i < count; i++)
            {
                char c = s[start + i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
            }
            return true;
        }

        /// <summary>Checks whether Spotify recognises this Client ID without signing in.</summary>
        public async Task<bool> CheckClientAsync(string id, CancellationToken ct)
        {
            var form = new Dictionary<string, string> {
                { "grant_type", "authorization_code" }, { "client_id", id }, { "code", "x" },
                { "redirect_uri", RedirectUri }, { "code_verifier", new string('a', 64) } };
            Reply r;
            try { r = await Send(HttpMethod.Post, TokenUrl, form, null, ct).ConfigureAwait(false); }
            catch (SpotifyException e)
            {
                if (e.Error == SpotifyError.Cancelled || e.Error == SpotifyError.Network) throw;
                throw new SpotifyException(SpotifyError.Unknown);
            }
            var o = Json(r.Body) as IDictionary<string, object>;
            string error = Str(o, "error");
            if (r.Status == 400 && error == "invalid_grant") return true;
            if (r.Status == 400 && error == "invalid_client") return false;
            throw new SpotifyException(r.Status >= 500 ? SpotifyError.Network : SpotifyError.Unknown);
        }

        // ---- sign-in ----

        public async Task ConnectAsync(string clientId, Action<string> openBrowser, CancellationToken ct)
        {
            string verifier = Random(64), state = Random(24), challenge;
            using (var sha = SHA256.Create()) challenge = Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));

            TcpListener listener = Listen();
            string code, redirect;
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                limit.CancelAfter(TimeSpan.FromMinutes(5));
                try
                {
                    redirect = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/callback";
                    var result = new TaskCompletionSource<string>();
                    using (limit.Token.Register(delegate { result.TrySetException(new SpotifyException(SpotifyError.Cancelled)); }))
                    {
                        var accepting = Accept(listener, state, result, limit.Token);
                        openBrowser("https://accounts.spotify.com/authorize?response_type=code&client_id=" + Uri.EscapeDataString(clientId)
                            + "&scope=" + Uri.EscapeDataString(Scopes) + "&redirect_uri=" + Uri.EscapeDataString(redirect)
                            + "&state=" + state + "&code_challenge_method=S256&code_challenge=" + challenge);
                        code = await result.Task.ConfigureAwait(false);
                    }
                }
                catch (SocketException) { throw new SpotifyException(SpotifyError.Unknown); }
                finally { limit.Cancel(); listener.Stop(); }
            }

            var form = new Dictionary<string, string> {
                { "grant_type", "authorization_code" }, { "code", code }, { "redirect_uri", redirect }, { "client_id", clientId }, { "code_verifier", verifier } };
            Tokens t = await RequestTokens(form, clientId, null, ct).ConfigureAwait(false);
            blockedUntil = DateTime.MinValue;
            lock (gate)
            {
                if (ct.IsCancellationRequested) throw new SpotifyException(SpotifyError.Cancelled);      // cancelled or disconnected at the last moment
                store.Save(Serialize(t)); tokens = t;
            }
        }

        static TcpListener Listen()
        {
            try { var l = new TcpListener(IPAddress.Loopback, Port); l.Start(); return l; }
            catch (SocketException) { }
            // Another program holds the port. With PKCE Spotify accepts any port on 127.0.0.1 when the path matches.
            try { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); return l; }
            catch (SocketException) { throw new SpotifyException(SpotifyError.Unknown); }
        }

        /// <summary>Serves each browser connection separately, so an idle one can't block the real callback.</summary>
        static async Task Accept(TcpListener listener, string state, TaskCompletionSource<string> result, CancellationToken ct)
        {
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    TcpClient c = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    var ignored = Serve(c, state, result, ct);
                }
            }
            catch (Exception e)
            {
                if (!ct.IsCancellationRequested) result.TrySetException(e is SocketException ? new SpotifyException(SpotifyError.Unknown) : e);
            }
        }

        static async Task Serve(TcpClient client, string state, TaskCompletionSource<string> result, CancellationToken ct)
        {
            using (client)
            using (ct.Register(client.Close))
            {
                try
                {
                    NetworkStream s = client.GetStream();
                    var data = new byte[8192]; int n = 0; string head = "";
                    while (head.IndexOf("\r\n\r\n", StringComparison.Ordinal) < 0)
                    {
                        if (n == data.Length) return;
                        int got = await s.ReadAsync(data, n, data.Length - n, ct).ConfigureAwait(false);
                        if (got == 0) return;
                        n += got; head = Encoding.ASCII.GetString(data, 0, n);
                    }
                    string[] first = head.Substring(0, head.IndexOf("\r\n", StringComparison.Ordinal)).Split(' ');
                    string target = first.Length > 1 ? first[1] : "", path = target, query = "";
                    int q = target.IndexOf('?'); if (q >= 0) { path = target.Substring(0, q); query = target.Substring(q + 1); }
                    var args = Query(query);
                    string gotState, code, error;
                    args.TryGetValue("state", out gotState); args.TryGetValue("code", out code); args.TryGetValue("error", out error);

                    // Anything without our state isn't Spotify's answer to this request: refuse it and keep waiting.
                    if (first[0] != "GET" || path != "/callback" || gotState != state || (code == null && error == null))
                    { await Answer(s, "404 Not Found", "", ct).ConfigureAwait(false); return; }

                    bool ok = !string.IsNullOrEmpty(code) && error == null;
                    try
                    {
                        await Answer(s, "200 OK", "<!doctype html><meta charset=utf-8><title>TASKBAR PLAYER</title><body style='font:18px Segoe UI,sans-serif;text-align:center;margin-top:18vh'>"
                            + (ok ? "<h1 dir=rtl style='font-size:28px;margin:0 0 8px'>הכול מוכן! אפשר לסגור את הדף הזה.</h1>"
                                  + "<p dir=rtl style='font-size:16px;color:#666;margin:0 0 28px'>ממשיכים בנגן.</p>"
                                  + "<h1 style='font-size:28px;margin:0 0 8px'>All done! You can close this tab.</h1>"
                                  + "<p style='font-size:16px;color:#666;margin:0'>Continue in the player.</p>"
                                  + "<script>setTimeout(function(){try{window.close()}catch(e){}},1500)</script>"
                                  : "<p dir=rtl>החיבור בוטל. אפשר לסגור את הדף.</p><p>Cancelled. You can close this page.</p>"), ct).ConfigureAwait(false);
                    }
                    catch (Exception) { }             // the browser left early, the answer still counts
                    if (ok) result.TrySetResult(code);
                    else result.TrySetException(new SpotifyException(error == "access_denied" ? SpotifyError.Cancelled : SpotifyError.Unknown));
                }
                catch (Exception) { }                 // a broken connection; the next one may be the real one
            }
        }

        static async Task Answer(NetworkStream s, string status, string html, CancellationToken ct)
        {
            byte[] body = Encoding.UTF8.GetBytes(html);
            byte[] head = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
            await s.WriteAsync(head, 0, head.Length, ct).ConfigureAwait(false);
            await s.WriteAsync(body, 0, body.Length, ct).ConfigureAwait(false);
        }

        static Dictionary<string, string> Query(string q)
        {
            var d = new Dictionary<string, string>();
            foreach (string part in q.Split('&'))
            {
                int i = part.IndexOf('='); if (i <= 0) continue;
                d[part.Substring(0, i)] = Uri.UnescapeDataString(part.Substring(i + 1).Replace('+', ' '));
            }
            return d;
        }

        // ---- tokens ----

        async Task<Tokens> RequestTokens(Dictionary<string, string> form, string clientId, string oldRefresh, CancellationToken ct)
        {
            Reply r = await Send(HttpMethod.Post, TokenUrl, form, null, ct).ConfigureAwait(false);
            var o = Json(r.Body) as IDictionary<string, object>;
            if (r.Status == 200)
            {
                string access = Str(o, "access_token"), refresh = Str(o, "refresh_token") ?? oldRefresh;
                if (string.IsNullOrEmpty(access) || string.IsNullOrEmpty(refresh)) throw new SpotifyException(SpotifyError.Unknown);
                object e; double seconds = 3600;
                if (o.TryGetValue("expires_in", out e) && e != null) double.TryParse(Convert.ToString(e, System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out seconds);
                return new Tokens { ClientId = clientId, Access = access, Refresh = refresh, Scope = Str(o, "scope"), Expires = now().AddSeconds(seconds) };
            }
            string error = Str(o, "error");
            if (error == "invalid_grant") throw new SpotifyException(SpotifyError.AuthExpired);
            if (error == "invalid_client") throw new SpotifyException(SpotifyError.BadClientId);
            throw Failure(r);
        }

        async Task<Tokens> Fresh(string rejectedAccess, CancellationToken ct)
        {
            Tokens t = tokens;
            if (t == null) throw new SpotifyException(SpotifyError.NotConnected);
            if (t.Access != rejectedAccess && t.Expires > now().AddSeconds(60)) return t;
            try { await refreshing.WaitAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { throw new SpotifyException(SpotifyError.Cancelled); }
            try
            {
                t = tokens;                         // another call may have refreshed while this one waited
                if (t == null) throw new SpotifyException(SpotifyError.NotConnected);
                if (t.Access != rejectedAccess && t.Expires > now().AddSeconds(60)) return t;
                Tokens fresh;
                try
                {
                    fresh = await RequestTokens(new Dictionary<string, string> { { "grant_type", "refresh_token" }, { "refresh_token", t.Refresh }, { "client_id", t.ClientId } },
                        t.ClientId, t.Refresh, ct).ConfigureAwait(false);
                }
                catch (SpotifyException e)
                {
                    if (e.Error == SpotifyError.AuthExpired) lock (gate) { if (tokens == t) Disconnect(); }
                    throw;
                }
                lock (gate)
                {
                    if (tokens != t) throw new SpotifyException(SpotifyError.NotConnected);     // disconnected meanwhile
                    if (string.IsNullOrEmpty(fresh.Scope)) fresh.Scope = t.Scope;
                    fresh.Told = t.Told;
                    tokens = fresh; store.Save(Serialize(fresh));
                }
                return fresh;
            }
            finally { refreshing.Release(); }
        }

        // ---- calls ----

        async Task<string> Call(HttpMethod method, string path, CancellationToken ct, string json = null)
        {
            Tokens t = await Fresh(null, ct).ConfigureAwait(false);
            Reply r = await Send(method, Api + path, null, t.Access, ct, json).ConfigureAwait(false);
            if (r.Status == 401)
            {
                t = await Fresh(t.Access, ct).ConfigureAwait(false);
                r = await Send(method, Api + path, null, t.Access, ct, json).ConfigureAwait(false);
            }
            if (r.Status >= 200 && r.Status < 300) return r.Body;
            throw Failure(r);
        }

        static SpotifyException Failure(Reply r)
        {
            SpotifyError e = r.Status == 401 ? SpotifyError.AuthExpired : r.Status == 403 ? SpotifyError.Forbidden : r.Status == 429 ? SpotifyError.RateLimited
                : r.Status >= 500 ? SpotifyError.Network : SpotifyError.Unknown;
            return new SpotifyException(e) { Status = r.Status, RetryAfterSeconds = r.RetryAfter, Reason = Str(Get(Json(r.Body) as IDictionary<string, object>, "error") as IDictionary<string, object>, "reason") };
        }

        async Task<Reply> Send(HttpMethod method, string url, Dictionary<string, string> form, string bearer, CancellationToken ct, string json = null)
        {
            double wait = (blockedUntil - now()).TotalSeconds;
            if (wait > 0) throw new SpotifyException(SpotifyError.RateLimited) { RetryAfterSeconds = (int)Math.Ceiling(wait) };
            try
            {
                using (var m = new HttpRequestMessage(method, url))
                {
                    if (form != null) m.Content = new FormUrlEncodedContent(form);
                    if (json != null) m.Content = new StringContent(json, Encoding.UTF8, "application/json");
                    if (bearer != null) m.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
                    using (HttpResponseMessage a = await http.SendAsync(m, ct).ConfigureAwait(false))
                    {
                        var r = new Reply { Status = (int)a.StatusCode, Body = a.Content == null ? "" : await a.Content.ReadAsStringAsync().ConfigureAwait(false) };
                        if (r.Status == 429)
                        {
                            var h = a.Headers.RetryAfter; double s = 30;
                            if (h != null && h.Delta != null) s = h.Delta.Value.TotalSeconds;
                            else if (h != null && h.Date != null) s = (h.Date.Value.UtcDateTime - now()).TotalSeconds;
                            r.RetryAfter = (int)Math.Max(1, Math.Min(s, 7 * 86400));
                            blockedUntil = now().AddSeconds(r.RetryAfter);
                        }
                        return r;
                    }
                }
            }
            catch (OperationCanceledException) { throw new SpotifyException(ct.IsCancellationRequested ? SpotifyError.Cancelled : SpotifyError.Network); }
            catch (HttpRequestException) { throw new SpotifyException(SpotifyError.Network); }
            catch (System.IO.IOException) { throw new SpotifyException(SpotifyError.Network); }
        }

        public async Task<QueueResult> GetQueueAsync(CancellationToken ct)
        {
            var o = Json(await Call(HttpMethod.Get, "me/player/queue", ct).ConfigureAwait(false)) as IDictionary<string, object>;
            var r = new QueueResult();
            if (o == null) return r;
            r.Current = Item(Get(o, "currently_playing"));
            foreach (object x in List(o, "queue")) { QueueItem i = Item(x); if (i != null) r.Items.Add(i); }
            return r;
        }

        public async Task<bool> IsSavedAsync(string trackUri, CancellationToken ct)
        {
            var a = Json(await Call(HttpMethod.Get, "me/library/contains?uris=" + Uri.EscapeDataString(trackUri), ct).ConfigureAwait(false)) as IEnumerable;
            if (a != null) foreach (object x in a) return x is bool && (bool)x;
            return false;
        }

        public Task SaveAsync(string trackUri, CancellationToken ct) { return Call(HttpMethod.Put, "me/library?uris=" + Uri.EscapeDataString(trackUri), ct); }

        public Task NextAsync(CancellationToken ct) { return Call(HttpMethod.Post, "me/player/next", ct); }

        /// <summary>Spotify's own volume on the device that plays now.</summary>
        public async Task<VolumeInfo> GetVolumeAsync(CancellationToken ct)
        {
            var o = Json(await Call(HttpMethod.Get, "me/player", ct).ConfigureAwait(false)) as IDictionary<string, object>;
            var d = Get(o, "device") as IDictionary<string, object>;
            if (d == null) return new VolumeInfo { Access = VolumeAccess.NoDevice };
            object fixedVolume = Get(d, "supports_volume"), restricted = Get(d, "is_restricted"), v = Get(d, "volume_percent");
            if ((fixedVolume is bool && !(bool)fixedVolume) || (restricted is bool && (bool)restricted) || !(v is int || v is long || v is double || v is decimal))
                return new VolumeInfo { Access = VolumeAccess.Unsupported };
            return new VolumeInfo { Access = VolumeAccess.Ok, Percent = (int)Math.Round(Math.Max(0, Math.Min(100, Number(d, "volume_percent")))) };
        }

        public Task SetVolumeAsync(int percent, CancellationToken ct)
        {
            return Call(HttpMethod.Put, "me/player/volume?volume_percent=" + Math.Max(0, Math.Min(100, percent)).ToString(System.Globalization.CultureInfo.InvariantCulture), ct);
        }

        /// <summary>The playlist, album or podcast that is playing, or null when there is none that can be started in the middle.</summary>
        public async Task<string> GetContextAsync(CancellationToken ct)
        {
            var o = Json(await Call(HttpMethod.Get, "me/player", ct).ConfigureAwait(false)) as IDictionary<string, object>;
            var c = Get(o, "context") as IDictionary<string, object>; string type = Str(c, "type");
            return type == "playlist" || type == "album" || type == "show" || type == "collection" ? Str(c, "uri") : null;      // collection: Liked Songs
        }

        /// <summary>Starts a playlist, an album or a podcast at one of its items.</summary>
        public Task PlayInAsync(string contextUri, string trackUri, CancellationToken ct)
        {
            return Call(HttpMethod.Put, "me/player/play", ct, new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "context_uri", contextUri }, { "offset", new Dictionary<string, object> { { "uri", trackUri } } } }));
        }

        public Task PlayAsync(IEnumerable<string> trackUris, CancellationToken ct)
        {
            return Call(HttpMethod.Put, "me/player/play", ct, new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "uris", trackUris } }));
        }

        // ---- reading JSON that may be missing anything ----

        static QueueItem Item(object raw)
        {
            var o = raw as IDictionary<string, object>; if (o == null) return null;
            var names = new List<string>();
            foreach (object a in List(o, "artists")) { string n = Str(a as IDictionary<string, object>, "name"); if (!string.IsNullOrEmpty(n)) names.Add(n); }
            var show = Get(o, "show") as IDictionary<string, object>;
            string artist = names.Count > 0 ? string.Join(", ", names) : Str(show, "name") ?? "";
            IEnumerable images = List(o, "images");
            if (!images.GetEnumerator().MoveNext()) images = List(Get(o, "album") as IDictionary<string, object> ?? show, "images");
            return new QueueItem { Uri = Str(o, "uri"), Title = Str(o, "name") ?? "", Artist = artist, ImageUrl = Image(images), Seconds = Number(o, "duration_ms") / 1000 };
        }

        static string Image(IEnumerable images)
        {
            string first = null, best = null; int bestWidth = int.MaxValue;
            foreach (object x in images)
            {
                var o = x as IDictionary<string, object>; string url = Str(o, "url"); if (string.IsNullOrEmpty(url)) continue;
                if (first == null) first = url;
                object w = Get(o, "width"); int width = w is int ? (int)w : 0;
                if (width >= 64 && width < bestWidth) { best = url; bestWidth = width; }
            }
            return best ?? first;
        }

        static object Get(IDictionary<string, object> o, string key) { object v; return o != null && o.TryGetValue(key, out v) ? v : null; }
        static string Str(IDictionary<string, object> o, string key) { return Get(o, key) as string; }
        static double Number(IDictionary<string, object> o, string key) { object v = Get(o, key); return v is int || v is long || v is double || v is decimal ? Convert.ToDouble(v) : 0; }
        static IEnumerable List(IDictionary<string, object> o, string key) { object v = Get(o, key); return v is string || !(v is IEnumerable) ? new object[0] : (IEnumerable)v; }

        static object Json(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            try { return new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 }.DeserializeObject(s); }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        static string Serialize(Tokens t)
        {
            return new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "clientId", t.ClientId }, { "access", t.Access }, { "refresh", t.Refresh }, { "scope", t.Scope }, { "told", t.Told ? "1" : "" },
                { "expiresUtc", t.Expires.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) } });
        }

        static Tokens Parse(string json)
        {
            var o = Json(json) as IDictionary<string, object>; long ticks;
            var t = new Tokens { ClientId = Str(o, "clientId"), Access = Str(o, "access"), Refresh = Str(o, "refresh"), Scope = Str(o, "scope"), Told = Str(o, "told") == "1" };
            if (string.IsNullOrEmpty(t.ClientId) || string.IsNullOrEmpty(t.Refresh)) return null;
            if (!long.TryParse(Str(o, "expiresUtc"), out ticks) || ticks < 0 || ticks > DateTime.MaxValue.Ticks) ticks = 0;
            t.Expires = new DateTime(ticks, DateTimeKind.Utc);
            return t;
        }

        static string Random(int bytes)
        {
            var b = new byte[bytes]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
            return Base64Url(b);
        }
        static string Base64Url(byte[] b) { return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_'); }
    }
}
