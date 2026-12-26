// The rules around "+" and Disconnect. Built against TaskbarPlayer.exe.
using System; using System.Collections.Generic; using System.Net; using System.Net.Http; using System.Threading; using System.Threading.Tasks;
namespace TaskbarPlayer.Tests
{
    static class ServiceTests
    {
        sealed class Store : ITokenStore
        {
            public string Json = "{\"clientId\":\"c\",\"access\":\"a\",\"refresh\":\"r\",\"expiresUtc\":\"" + DateTime.UtcNow.AddHours(1).Ticks + "\"}";
            public string Load() { return Json; } public void Save(string j) { Json = j; } public void Clear() { Json = null; }
        }
        sealed class Web : HttpMessageHandler
        {
            public string Title = "Intro", Artist = "One", Uri = "spotify:track:1"; public bool Saved; public List<string> Added = new List<string>(); public Action OnQueue; public HttpStatusCode PutStatus = HttpStatusCode.OK;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage m, CancellationToken ct)
            {
                await Task.Delay(20); string u = m.RequestUri.AbsoluteUri, body = "";
                if (m.Method == HttpMethod.Put) { if (PutStatus == HttpStatusCode.OK) Added.Add(System.Uri.UnescapeDataString(u.Substring(u.IndexOf("uris=") + 5))); return new HttpResponseMessage(PutStatus) { Content = new StringContent("") }; }
                if (u.Contains("/contains")) body = Saved ? "[true]" : "[false]";
                else { body = "{\"currently_playing\":{\"name\":\"" + Title + "\",\"uri\":\"" + Uri + "\",\"artists\":[{\"name\":\"" + Artist + "\"},{\"name\":\"Guest\"}]},\"queue\":[{\"name\":\"n\",\"uri\":\"spotify:track:9\"}]}"; if (OnQueue != null) OnQueue(); }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
            }
        }
        static NowPlaying Song(string t, string a) { return new NowPlaying { AppId = "SpotifyAB.SpotifyMusic!Spotify", Title = t, Artist = a }; }
        static SpotifyService New(Web w, Store s) { return new SpotifyService(new SpotifyClient(s, w, delegate { return DateTime.UtcNow; })); }

        static int Main() { Run().Wait(); Console.WriteLine("service: passed " + T.Passed + ", failed " + T.Failed); return T.Failed; }
        static async Task Run()
        {
            var w = new Web(); var s = New(w, new Store()); var one = Song("Intro", "One");
            await s.LikeAsync(delegate { return one; }); T.Ok(w.Added.Count == 1 && w.Added[0] == "spotify:track:1" && s.IsSaved(one), "adds the song on screen");

            w = new Web(); s = New(w, new Store()); await s.RefreshAsync();              // server still on "Intro" by One
            var two = Song("Intro", "Two"); s.TrackChanged(); await s.LikeAsync(delegate { return two; });
            T.Ok(w.Added.Count == 0 && s.LikeError != null && s.LikeError.Error == SpotifyError.NoMatch, "same title, other artist: adds nothing and says so"); T.Ok(!s.IsSaved(two), "no false check mark");

            w = new Web(); s = New(w, new Store()); var shown = Song("New", "X"); int asked = 0; w.OnQueue = delegate { if (++asked == 1) { w.Title = "New"; w.Artist = "X"; w.Uri = "spotify:track:2"; } };
            await s.LikeAsync(delegate { return shown; }); T.Ok(w.Added.Count == 1 && w.Added[0] == "spotify:track:2", "waits for a server that lags behind");

            w = new Web { Title = "Old" }; s = New(w, new Store()); NowPlaying cur = Song("A", "One"); w.OnQueue = delegate { cur = Song("B", "One"); w.Title = "B"; };
            await s.LikeAsync(delegate { return cur; }); T.Ok(w.Added.Count == 0, "song changed after the click: adds nothing");

            w = new Web { Uri = "spotify:episode:5" }; s = New(w, new Store()); await s.LikeAsync(delegate { return one; }); T.Ok(w.Added.Count == 0 && s.LikeError != null, "podcast: adds nothing and says so");
            w = new Web { PutStatus = HttpStatusCode.Forbidden }; s = New(w, new Store()); await s.LikeAsync(delegate { return one; }); T.Ok(!s.IsSaved(one) && s.LikeError.Error == SpotifyError.Forbidden, "refused: not shown as added");
            w = new Web(); s = New(w, new Store()); await s.LikeAsync(delegate { return Song("Intro", "One, Guest"); }); T.Ok(w.Added.Count == 1, "Windows lists all artists");

            w = new Web(); var st = new Store(); s = New(w, st); w.OnQueue = delegate { s.Disconnect(); }; await s.RefreshAsync();
            T.Ok(!s.IsConnected && s.Queue == null && s.Error == null && st.Json == null, "disconnect during a request leaves nothing behind");
        }
    }
}
