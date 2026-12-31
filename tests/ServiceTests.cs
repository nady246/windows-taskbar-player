// The rules around the heart and Disconnect. Built against TaskbarPlayer.exe.
using System; using System.Collections.Generic; using System.Net; using System.Net.Http; using System.Threading; using System.Threading.Tasks;
namespace TaskbarPlayer.Tests
{
    static class ServiceTests
    {
        /// <summary>A pretend Spotify player with a queue. Lag: how many looks show the old state. LostContext: the playlist starts at another song.</summary>
        sealed class Player : HttpMessageHandler
        {
            public List<string> Order = new List<string> { "0", "1", "2", "3", "2", "5" }; public int At, Nexts, Lag, Plays; public string Context = "spotify:playlist:p", Asked; public List<string> Heard = new List<string>(); public bool LostContext, StateDown; public HttpStatusCode ContextStatus = HttpStatusCode.NoContent; public string Played; public HttpStatusCode NextStatus = HttpStatusCode.NoContent; int seen; bool moved; public Action OnNext;
            public bool Acts, Wrap; public string Hand; public Action<int> OnLook; int looks;      // Acts: does it, then answers with an error. Wrap: on repeat. Hand: a song queued by hand. OnLook: before the n-th look after a command
            static string U(string x) { return x.Contains(":") ? x : "spotify:track:" + x; }
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage m, CancellationToken ct)
            {
                await Task.Delay(5); string u = m.RequestUri.AbsoluteUri;
                if (m.Method == HttpMethod.Post) { Nexts++; if (NextStatus == HttpStatusCode.NoContent || Acts) { At++; Heard.Add(Order[At]); } seen = 0; if (OnNext != null) OnNext(); return new HttpResponseMessage(NextStatus); }
                if (m.Method == HttpMethod.Put)
                {
                    string body = await m.Content.ReadAsStringAsync(); Plays++; if (OnNext != null) OnNext();
                    if (!body.Contains("context_uri")) { Played = body; return new HttpResponseMessage(HttpStatusCode.NoContent); }
                    Asked = body; if (ContextStatus != HttpStatusCode.NoContent && !Acts) return new HttpResponseMessage(ContextStatus);
                    int to = Order.FindIndex(Wrap ? 0 : At + 1, delegate(string x) { return body.Contains(U(x) + "\""); }); At = LostContext || to < 0 ? 1 : to; Heard.Add(Order[At]); seen = 0; moved = true;
                    return new HttpResponseMessage(ContextStatus);
                }
                if (u.EndsWith("/me/player")) return StateDown ? new HttpResponseMessage(HttpStatusCode.BadGateway) : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Context == null ? "{\"context\":null}" : "{\"context\":{\"type\":\"" + Context.Split(':')[1] + "\",\"uri\":\"" + Context + "\"}}") };
                if (u.Contains("/contains")) return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[false]") };
                if ((Nexts > 0 || moved) && OnLook != null) OnLook(++looks);
                int at = (Nexts > 0 || moved) && seen++ < Lag ? 0 : At; string q = Hand == null ? "" : "{\"name\":\"n\",\"uri\":\"" + U(Hand) + "\"}";
                for (int i = at + 1; i < (Wrap ? at + 21 : Order.Count); i++) q += (q == "" ? "" : ",") + "{\"name\":\"n\",\"uri\":\"" + U(Order[i % Order.Count]) + "\"}";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"currently_playing\":{\"name\":\"n\",\"uri\":\"" + U(Order[at]) + "\"},\"queue\":[" + q + "]}") };
            }
        }
        static SpotifyService With(Player p, Store s) { return new SpotifyService(new SpotifyClient(s, p, delegate { return DateTime.UtcNow; })) { Pause = 10 }; }
        static QueueItem Pick(string id) { return new QueueItem { Uri = "spotify:track:" + id }; }

        static async Task Address()
        {
            for (int busy = 0; busy < 2; busy++)
            {
                System.Net.Sockets.TcpListener other = null; if (busy == 1) { other = new System.Net.Sockets.TcpListener(IPAddress.Loopback, SpotifyClient.Port); other.Start(); }
                string url = ""; var stop = new CancellationTokenSource(); var c = new SpotifyClient(new Store(), new Web(), delegate { return DateTime.UtcNow; });
                try { await c.ConnectAsync("id", delegate(string u) { url = Uri.UnescapeDataString(u); stop.Cancel(); }, stop.Token); } catch (SpotifyException) { }
                bool exact = url.Contains("redirect_uri=http://127.0.0.1:43821/callback&");
                T.Ok(busy == 0 ? exact : !exact && url.Contains("redirect_uri=http://127.0.0.1:") && url.Contains("/callback&"), busy == 0 ? "address is exactly the one shown to the user" : "port taken: uses another one");
                T.Ok(url.Contains("user-modify-playback-state"), "asks to control playback"); if (other != null) other.Stop();
            }
        }

        static async Task Jumps()
        {
            var p = new Player(); var s = With(p, new Store()); await s.JumpAsync(Pick("1"), 0); T.Ok(p.At == 1 && p.Nexts == 1 && p.Played == null && s.Notice == null, "jump: first in the queue");
            p = new Player { Lag = 2 }; s = With(p, new Store()); await s.JumpAsync(Pick("3"), 2); T.Ok(p.At == 3 && p.Played == null && p.Plays == 1, "jump: third in the queue, server lags, not started twice");
            p = new Player(); s = With(p, new Store()); await s.JumpAsync(Pick("5"), 4); T.Ok(string.Join(",", p.Heard) == "5" && p.Nexts == 0, "jump: straight to the song, none of the songs before it is played: " + string.Join(",", p.Heard));
            T.Ok(p.Asked == "{\"context_uri\":\"spotify:playlist:p\",\"offset\":{\"uri\":\"spotify:track:5\"}}", "jump: inside its playlist, so the playlist goes on: " + p.Asked);
            foreach (string where in new[] { null, "spotify:artist:a" }) { p = new Player { Context = where }; s = With(p, new Store()); await s.JumpAsync(Pick("3"), 2); T.Ok(p.Asked == null && p.Nexts == 0 && p.Plays == 1 && p.Played == "{\"uris\":[\"spotify:track:3\",\"spotify:track:2\",\"spotify:track:5\"]}", "jump: no playlist to start in (" + where + "), one direct start"); }
            p = new Player { StateDown = true }; s = With(p, new Store()); await s.JumpAsync(Pick("3"), 2); T.Ok(p.Nexts == 0 && p.Plays == 1 && p.Played != null && s.Notice == null, "jump: the place is not known, one direct start");
            foreach (var code in new[] { HttpStatusCode.NotFound, HttpStatusCode.Forbidden, HttpStatusCode.BadGateway }) { p = new Player { ContextStatus = code }; s = With(p, new Store()); await s.JumpAsync(Pick("3"), 2); T.Ok(p.Nexts == 0 && p.Played != null && p.Played.StartsWith("{\"uris\":[\"spotify:track:3\"") && s.Notice == null, "jump: the playlist refuses it (" + code + "), started directly"); }
            p = new Player(); s = With(p, new Store()); await s.JumpAsync(Pick("2"), 3); T.Ok(p.Nexts == 0 && p.Asked == null && p.Played == "{\"uris\":[\"spotify:track:2\",\"spotify:track:5\"]}", "jump: the song is in the queue twice, goes on from the one clicked: " + p.Played);
            p = new Player { LostContext = true }; s = With(p, new Store()); await s.JumpAsync(Pick("3"), 2); T.Ok(p.Played == "{\"uris\":[\"spotify:track:3\",\"spotify:track:2\",\"spotify:track:5\"]}", "jump: the playlist started another song, starts the right one and what follows it: " + p.Played);
            p = new Player(); s = With(p, new Store()); await s.JumpAsync(Pick("77"), 2); T.Ok(p.Nexts == 0 && p.Played.StartsWith("{\"uris\":[\"spotify:track:77\",\"spotify:track:1\""), "jump: no longer in the queue, starts it and the queue goes on");
            p = new Player { At = 1 }; s = With(p, new Store()); await s.JumpAsync(Pick("1"), 0); T.Ok(p.Nexts == 0 && p.Played == null && s.Notice == null, "jump: it has just started by itself, nothing is touched");
            p = new Player { NextStatus = HttpStatusCode.BadGateway }; s = With(p, new Store()); await s.JumpAsync(Pick("1"), 0); T.Ok(p.Played != null && p.Played.StartsWith("{\"uris\":[\"spotify:track:1\",\"spotify:track:2\""), "jump: server error on the way, starts it directly");
            p = new Player(); for (int i = 10; i < 30; i++) p.Order.Add("" + i); s = With(p, new Store()); await s.JumpAsync(Pick("20"), 15); T.Ok(p.Nexts == 0 && p.At == p.Order.IndexOf("20") && p.Played == null && p.Plays == 1, "jump: far away, straight there too");
            p = new Player { NextStatus = HttpStatusCode.Forbidden }; s = With(p, new Store()); await s.JumpAsync(Pick("1"), 0); T.Ok(p.Nexts == 1 && p.Played == null && s.Notice != null && s.Notice.Error == SpotifyError.Forbidden && s.JumpingTo == null, "jump: refused, stops and says so");
            var old = new Store(); old.Json = old.Json.Replace("user-modify-playback-state", "x"); p = new Player(); s = With(p, old); await s.JumpAsync(Pick("1"), 0); T.Ok(p.Nexts == 0 && s.Notice.Error == SpotifyError.NeedsReconnect, "jump: older connection asks for approval");
            p = new Player(); s = With(p, new Store()); await Task.WhenAll(s.JumpAsync(Pick("3"), 2), s.JumpAsync(Pick("3"), 2)); T.Ok(p.At == 3 && p.Plays == 1, "jump: a double click moves once");
            p = new Player(); s = With(p, new Store()); p.OnNext = delegate { s.Disconnect(); }; await s.JumpAsync(Pick("3"), 2); T.Ok(p.Plays == 1 && s.JumpingTo == null && !s.IsConnected, "jump: disconnect stops it");
            p = new Player { Order = new List<string> { "0", "1", "0", "3" } }; s = With(p, new Store()); await s.RefreshAsync(); await s.JumpAsync(Pick("0"), 1); T.Ok(p.Nexts == 0 && p.Asked == null && p.Played == "{\"uris\":[\"spotify:track:0\",\"spotify:track:3\"]}" && s.Notice == null, "jump: a later copy of the song that is playing");
            p = new Player { Order = new List<string> { "0", "0", "3" } }; s = With(p, new Store()); await s.RefreshAsync(); p.At = 1; await s.JumpAsync(Pick("0"), 0); T.Ok(p.Nexts == 0 && p.Played == null && s.Notice == null, "jump: that copy has just started by itself, nothing is touched");

            // done, but the answer was lost: not started a second time
            p = new Player { ContextStatus = HttpStatusCode.BadGateway, Acts = true }; s = With(p, new Store()); await s.JumpAsync(Pick("3"), 2); T.Ok(p.At == 3 && p.Plays == 1 && p.Played == null && s.Notice == null, "jump: done but answered with an error, not started twice");
            p = new Player { NextStatus = HttpStatusCode.BadGateway, Acts = true }; s = With(p, new Store()); await s.JumpAsync(Pick("1"), 0); T.Ok(p.At == 1 && p.Nexts == 1 && p.Plays == 0 && s.Notice == null, "jump: next done but answered with an error, not started again");

            // the user goes on right after the jump: never pulled back
            p = new Player(); s = With(p, new Store()); p.OnLook = delegate(int n) { if (n == 1) { p.At = 5; s.Moved(); } }; await s.JumpAsync(Pick("3"), 2); T.Ok(p.At == 5 && p.Plays == 1 && s.Notice == null, "jump: next pressed on the bar meanwhile, not pulled back");
            p = new Player(); s = With(p, new Store()); p.OnLook = delegate(int n) { if (n == 1) { p.At = 5; s.TrackChanged(); s.TrackChanged(); } }; await s.JumpAsync(Pick("3"), 2); T.Ok(p.At == 5 && p.Plays == 1, "jump: skipped twice in Spotify itself, not pulled back");
            p = new Player(); s = With(p, new Store()); p.OnLook = delegate(int n) { if (n == 1) p.At++; }; await s.JumpAsync(Pick("3"), 2); T.Ok(p.At == 4 && p.Plays == 1, "jump: already at the song after it, not pulled back");
            p = new Player { Lag = 99 }; s = With(p, new Store()); p.OnNext = delegate { s.TrackChanged(); }; await s.JumpAsync(Pick("3"), 2); T.Ok(p.Plays == 1 && s.Notice == null, "jump: the server stays behind but Windows saw the song change, not started twice");
            p = new Player { Lag = 99 }; s = With(p, new Store()); await s.JumpAsync(Pick("3"), 2); T.Ok(p.Plays == 2 && p.Played != null, "jump: accepted and nothing happened anywhere, started directly");

            // a short album on repeat comes round again inside the queue; that is not a second copy
            var album = new List<string>(); for (int i = 0; i < 12; i++) album.Add("" + i);
            foreach (string hand in new[] { null, "88" }) foreach (string id in new[] { "4", "10" }) { p = new Player { Order = album, Wrap = true, Hand = hand, Context = "spotify:album:a" }; s = With(p, new Store()); await s.JumpAsync(Pick(id), int.Parse(id) - (hand == null ? 1 : 0)); T.Ok(p.Asked != null && p.Played == null && p.Order[p.At] == id, "jump: album of 12 on repeat stays in the album (song " + id + ", queued by hand: " + (hand ?? "none") + ")"); }

            // podcasts
            var show = new List<string> { "spotify:episode:a", "spotify:episode:b", "spotify:episode:c", "7", "spotify:episode:d" }; var third = new QueueItem { Uri = "spotify:episode:c" };
            p = new Player { Order = show, Context = "spotify:show:s" }; s = With(p, new Store()); await s.JumpAsync(third, 1); T.Ok(p.At == 2 && p.Plays == 1 && p.Asked != null && s.Notice == null, "jump: an episode further on, inside its podcast");
            p = new Player { Order = show, Context = null }; s = With(p, new Store()); await s.JumpAsync(third, 1); T.Ok(p.Played == "{\"uris\":[\"spotify:episode:c\",\"spotify:episode:d\"]}" && s.Notice == null, "jump: an episode without a podcast is started directly: " + p.Played);
        }

        /// <summary>A slow cover: when the name is shown, and when the song is left out because the player has moved on.</summary>
        static async Task Covers()
        {
            foreach (string way in new[] { "quick", "slow", "slow, told again about the same song", "slow, skipped on", "quick, skipped on", "slow, skipped on later" })
            {
                bool slow = way.StartsWith("slow"), again = way.Contains("again"), passed = way.EndsWith("on"), later = way.EndsWith("later"); int shown = 0, asked = 0;
                var cover = new TaskCompletionSource<bool>(); if (!slow) cover.SetResult(true);
                Task<bool> t = MediaService.WaitForCover(cover.Task, 20, delegate { shown++; if (later) { passed = true; } }, delegate { return again || passed; }, delegate { asked++; return Task.FromResult(passed); });
                await Task.Delay(120); bool early = t.IsCompleted; if (slow) cover.TrySetResult(true); bool left = await t;
                T.Ok(left == passed && shown == (slow && way != "slow, skipped on" ? 1 : 0) && early == (!slow || way == "slow, skipped on"), "cover: " + way);
            }
        }

        /// <summary>The service lives on the UI thread: these run on a real one, so nothing here depends on luck with threads.</summary>
        static void OnUi(Func<Task> test)
        {
            Exception failed = null;
            var th = new Thread(delegate()
            {
                var d = System.Windows.Threading.Dispatcher.CurrentDispatcher; SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(d));
                d.BeginInvoke(new Action(async delegate { try { await test(); } catch (Exception e) { failed = e; } d.InvokeShutdown(); }));
                System.Windows.Threading.Dispatcher.Run();
            });
            th.SetApartmentState(ApartmentState.STA); th.Start(); th.Join();
            T.Ok(failed == null, "volume tests ran to the end: " + failed);
        }

        /// <summary>A pretend Spotify with a volume. Answer: what a PUT gets, by its number. Delay: how slow it is.</summary>
        sealed class Speaker : HttpMessageHandler
        {
            public int Real = 40, Delay = 5, Most, Gets, Limit = 1; public List<int> Puts = new List<int>(); public List<int> Times = new List<int>(); public Func<int, HttpStatusCode> Answer; public string Reason, Device, TokenError; public Task HoldPut, HoldGet; int now;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage m, CancellationToken ct)
            {
                string u = m.RequestUri.AbsoluteUri;
                if (TokenError != null && u.Contains("/api/token")) return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("{\"error\":\"" + TokenError + "\"}") };
                if (u.Contains("/api/token")) return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"access_token\":\"n\",\"refresh_token\":\"m\",\"scope\":\"user-modify-playback-state\",\"expires_in\":3600}") };
                if (m.Method == HttpMethod.Get) { Gets++; int seen = Real; string device = Device; if (HoldGet != null) await HoldGet; await Task.Delay(Delay); return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(device ?? "{\"device\":{\"supports_volume\":true,\"volume_percent\":" + seen + "}}") }; }
                int v = int.Parse(u.Substring(u.IndexOf("volume_percent=") + 15)); Puts.Add(v); Times.Add(Environment.TickCount); int nr = Puts.Count;
                now++; Most = Math.Max(Most, now);
                if (HoldPut != null) await HoldPut; await Task.Delay(Delay); now--;
                var code = Answer == null ? HttpStatusCode.NoContent : Answer(nr); if (code == HttpStatusCode.NoContent) Real = v;
                var r = new HttpResponseMessage(code) { Content = new StringContent(Reason == null ? "" : "{\"error\":{\"reason\":\"" + Reason + "\"}}") };
                if ((int)code == 429) r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(Limit));
                return r;
            }
        }
        static async Task<SpotifyService> Loud(Speaker p, Store st = null)
        {
            var s = new SpotifyService(new SpotifyClient(st ?? new Store(), p, delegate { return DateTime.UtcNow; })) { VolumePause = 40, VolumeSettle = 0 };
            await s.RefreshVolumeAsync(); return s;
        }
        static async Task Quiet(SpotifyService s, Speaker p) { int n = -1; while (n != p.Puts.Count) { n = p.Puts.Count; await Task.Delay(150 + p.Delay); } }

        static async Task Volumes()
        {
            var p = new Speaker(); var s = new SpotifyService(new SpotifyClient(new Store(), p, delegate { return DateTime.UtcNow; }));
            s.SetVolume(10); T.Ok(p.Puts.Count == 0 && s.VolumeAccess == VolumeAccess.Unknown, "volume: nothing is sent before it is known");
            s = await Loud(p); T.Ok(s.VolumeAccess == VolumeAccess.Ok && s.Volume == 40, "volume: read when asked");
            int raised = 0; s.Changed += delegate { raised++; }; await s.RefreshVolumeAsync(); T.Ok(raised == 0 && p.Gets == 2, "volume: the same answer changes nothing on screen");
            await Task.WhenAll(s.RefreshVolumeAsync(), s.RefreshVolumeAsync()); T.Ok(p.Gets == 3, "volume: two looks at once, one request");

            // a drag over a slow server
            p = new Speaker { Delay = 60 }; s = await Loud(p); raised = 0; s.Changed += delegate { raised++; }; bool follows = true;
            for (int i = 1; i <= 50; i++) { s.SetVolume(40 + i); follows &= s.Volume == 40 + i; await Task.Delay(8); }
            await Quiet(s, p);
            T.Ok(follows && raised == 0, "volume: the screen follows every step at once, without redrawing the panel");
            T.Ok(p.Puts.Count >= 2 && p.Puts.Count < 20 && p.Most == 1, "volume: 50 steps, few requests, never two at once: " + p.Puts.Count + ", " + p.Most);
            T.Ok(p.Puts[p.Puts.Count - 1] == 90 && p.Real == 90 && s.Volume == 90, "volume: the last step always arrives");
            bool rising = true, spaced = true; for (int i = 1; i < p.Puts.Count; i++) { rising &= p.Puts[i] > p.Puts[i - 1]; spaced &= p.Times[i] - p.Times[i - 1] >= 30; } T.Ok(rising && spaced, "volume: in order, none twice, and spaced");
            int sent = p.Puts.Count; s.SetVolume(200); await Quiet(s, p); s.SetVolume(-3); await Quiet(s, p); T.Ok(p.Puts.Count == sent + 2 && p.Puts[sent] == 100 && p.Real == 0 && s.Volume == 0, "volume: stays between 0 and 100");

            // refused: back to what Spotify last confirmed, and never a flood
            p = new Speaker { Answer = delegate(int n) { return n == 1 ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden; } }; s = await Loud(p); s.SetVolume(55); await Quiet(s, p);
            s.SetVolume(70); T.Ok(s.Volume == 70, "volume: shown before the answer"); await Quiet(s, p);
            T.Ok(s.Volume == 55 && s.Notice != null && s.Notice.Error == SpotifyError.Forbidden && s.VolumeAccess == VolumeAccess.Ok, "volume: no Premium, goes back and says so");
            sent = p.Puts.Count; for (int i = 0; i < 40; i++) { s.SetVolume(60 + i % 7); await Task.Delay(5); } await Quiet(s, p); spaced = p.Puts.Count > sent + 1; for (int i = sent + 1; i < p.Puts.Count; i++) spaced &= p.Times[i] - p.Times[i - 1] >= 30; T.Ok(spaced, "volume: refusals in a row are spaced like the rest: " + (p.Puts.Count - sent));
            p.Answer = null; s.SetVolume(20); T.Ok(s.Notice == null, "volume: a new try clears the message"); await Quiet(s, p); T.Ok(s.Volume == 20 && p.Real == 20, "volume: works again");

            foreach (string why in new[] { "404", "NO_ACTIVE_DEVICE", "VOLUME_CONTROL_DISALLOW", "DEVICE_NOT_CONTROLLABLE" })
            {
                bool code = why == "404"; p = new Speaker { Reason = code ? null : why, Answer = delegate { return code ? HttpStatusCode.NotFound : HttpStatusCode.Forbidden; } }; s = await Loud(p); s.SetVolume(70); await Quiet(s, p);
                T.Ok(s.Volume == 40 && s.Notice == null && s.VolumeAccess == (code || why == "NO_ACTIVE_DEVICE" ? VolumeAccess.NoDevice : VolumeAccess.Unsupported), "volume: " + why + ", the button says why");
                s.SetVolume(80); T.Ok(p.Puts.Count == 1 && s.Volume == 40, "volume: " + why + ", nothing more is sent"); await s.RefreshVolumeAsync(); T.Ok(s.VolumeAccess == VolumeAccess.Ok, "volume: " + why + ", back when Spotify says so");
            }

            // told to wait: waits, then sends the newest
            p = new Speaker { Answer = delegate(int n) { return n == 1 ? (HttpStatusCode)429 : HttpStatusCode.NoContent; } }; s = await Loud(p); s.SetVolume(50); await Task.Delay(100); s.SetVolume(66); await Task.Delay(500); int early = p.Puts.Count; await Task.Delay(700);
            T.Ok(early == 1 && p.Puts.Count == 2 && p.Puts[1] == 66 && s.Volume == 66 && s.Notice == null, "volume: a short rate limit is waited out, then the newest value is sent");
            p = new Speaker { Limit = 60, Answer = delegate { return (HttpStatusCode)429; } }; s = await Loud(p); s.SetVolume(50); await Quiet(s, p); T.Ok(p.Puts.Count == 1 && s.Volume == 40 && s.Notice != null && s.Notice.Error == SpotifyError.RateLimited, "volume: a long rate limit is not waited for");

            p = new Speaker { Answer = delegate { return (HttpStatusCode)429; } }; s = await Loud(p); s.SetVolume(50); await Task.Delay(5500); T.Ok(p.Puts.Count == 4 && s.Volume == 40 && s.Notice != null, "volume: rate limited again and again, gives up after 3 more tries: " + p.Puts.Count);

            // the change is the one that finds out the connection is broken
            p = new Speaker { TokenError = "invalid_grant", Answer = delegate { return HttpStatusCode.Unauthorized; } }; s = await Loud(p); int told = 0; s.ConnectionLost += delegate { told++; }; s.SetVolume(50); await Quiet(s, p); T.Ok(told == 1 && !s.IsConnected && s.NeedsRepair, "volume: a broken connection found by a change is told, once: " + told);

            // an answer that was asked for before the change
            var hold = new TaskCompletionSource<bool>(); p = new Speaker(); s = await Loud(p); p.HoldGet = hold.Task; Task look = s.RefreshVolumeAsync(); s.SetVolume(80); await Quiet(s, p); hold.SetResult(true); await look; T.Ok(s.Volume == 80, "volume: an old answer doesn't move it back");
            p.HoldGet = null; s.VolumeSettle = 5000; p.Real = 10; int gets = p.Gets; await s.RefreshVolumeAsync(); T.Ok(p.Gets == gets && s.Volume == 80, "volume: not asked right after a change"); s.VolumeSettle = 0; await s.RefreshVolumeAsync(); T.Ok(s.Volume == 10, "volume: asked later");
            p.Device = "{\"device\":null}"; await s.RefreshVolumeAsync(); T.Ok(s.VolumeAccess == VolumeAccess.NoDevice, "volume: Spotify was closed");

            // disconnected in the middle, and connected again before the old request ends
            hold = new TaskCompletionSource<bool>(); p = new Speaker(); var st = new Store(); var client = new SpotifyClient(st, p, delegate { return DateTime.UtcNow; }); s = new SpotifyService(client) { VolumePause = 40, VolumeSettle = 0 }; await s.RefreshVolumeAsync();
            p.HoldPut = hold.Task; s.SetVolume(70); while (p.Puts.Count == 0) await Task.Delay(5); s.Disconnect(); T.Ok(s.Volume == 0 && s.VolumeAccess == VolumeAccess.Unknown, "volume: disconnect clears it");
            await client.ConnectAsync("id", Approve, CancellationToken.None); p.HoldPut = null; p.Real = 33; await s.RefreshVolumeAsync(); T.Ok(s.Volume == 33, "volume: read again on the new connection");
            s.SetVolume(44); await Quiet(s, p); T.Ok(p.Real == 44 && s.Volume == 44, "volume: works while the old request still hangs"); var hold2 = new TaskCompletionSource<bool>(); p.HoldPut = hold2.Task; s.SetVolume(45); while (p.Puts.Count < 3) await Task.Delay(5);
            hold.SetResult(true); await Task.Delay(80); T.Ok(s.Volume == 45 && s.Notice == null, "volume: the old request changes nothing"); s.SetVolume(46); await Task.Delay(150); T.Ok(p.Puts.Count == 3, "volume: and doesn't let a second one out beside the new one"); p.HoldPut = null; hold2.SetResult(true); await Quiet(s, p); T.Ok(p.Real == 46, "volume: which still sends the last value");

            var old = new Store(); old.Json = old.Json.Replace("user-modify-playback-state", "x"); p = new Speaker(); s = await Loud(p, old); s.SetVolume(70); T.Ok(!s.CanControl && p.Puts.Count == 0 && s.Volume == 40 && s.Notice.Error == SpotifyError.NeedsReconnect, "volume: older connection asks for approval");

            // the look is the one that finds out the connection is broken
            var w = new Web { TokenError = "invalid_grant" }; s = New(w, ExpiredStore()); int lost = 0; s.ConnectionLost += delegate { lost++; }; await Task.WhenAll(s.RefreshVolumeAsync(), s.RefreshAsync()); T.Ok(lost == 1 && s.NeedsRepair && !s.IsConnected, "volume: an expired connection found by the look is told, once");
        }

        static async Task Hearts()
        {
            var one = Song("Intro", "One"); var other = Song("Other", "One");

            // pressed: filled at once, confirmed only when Spotify says so
            var hold = new TaskCompletionSource<bool>(); var w = new Web { PutHold = hold.Task }; var s = New(w, new Store()); await s.RefreshAsync();
            bool seen = false; s.Changed += delegate { seen = s.IsLiked(one); };
            T.Ok(!s.IsLiked(one) && !s.IsLiked(null), "heart: not saved stays empty");
            Task like = s.LikeAsync(delegate { return one; });
            T.Ok(s.IsLiked(one) && seen, "heart: filled and shown as soon as it is pressed");
            while (w.Puts == 0) await Task.Delay(5);
            T.Ok(s.IsLiked(one) && !s.IsSaved(one) && !s.IsLiked(other), "heart: pending like is liked, not yet saved, and only this song");
            hold.SetResult(true); await like;
            T.Ok(s.IsSaved(one) && s.IsLiked(one) && seen && s.Notice == null, "heart: success stays filled");

            foreach (bool network in new[] { false, true })
            {
                w = new Web(); s = New(w, new Store()); await s.RefreshAsync();
                if (network) w.NetworkDown = true; else w.PutStatus = HttpStatusCode.Forbidden;
                bool last = true; s.Changed += delegate { last = s.IsLiked(one); };
                await s.LikeAsync(delegate { return one; });
                T.Ok(!s.IsLiked(one) && !last && s.Notice != null && s.Notice.Error == (network ? SpotifyError.Network : SpotifyError.Forbidden), "heart: failed like goes back to empty (network " + network + ")");
            }

            // every early return empties it again, and says so
            w = new Web { Uri = "spotify:episode:5" }; s = New(w, new Store()); bool shownFilled = true; s.Changed += delegate { shownFilled = s.IsLiked(one); };
            await s.LikeAsync(delegate { return one; }); T.Ok(!s.IsLiked(one) && !shownFilled, "heart: nothing to add, empty again");
            w = new Web { QueueStatus = HttpStatusCode.BadGateway }; s = New(w, new Store()); shownFilled = true; s.Changed += delegate { shownFilled = s.IsLiked(one); };
            await s.LikeAsync(delegate { return one; }); T.Ok(!s.IsLiked(one) && !shownFilled, "heart: queue failed, empty again");
            w = new Web { Title = "Old" }; s = New(w, new Store()); NowPlaying cur = one; w.OnQueue = delegate { cur = other; }; shownFilled = true; s.Changed += delegate { shownFilled = s.IsLiked(one); };
            await s.LikeAsync(delegate { return cur; }); T.Ok(!s.IsLiked(one) && !shownFilled && w.Puts == 0, "heart: song changed before adding, empty again"); T.Ok(s.Notice != null && s.Notice.Error == SpotifyError.SongChanged, "heart: song changed before adding, says so");
            w = new Web { Title = "Old" }; s = New(w, new Store()); cur = one; w.OnQueue = delegate { s.Disconnect(); cur = other; }; await s.LikeAsync(delegate { return cur; }); T.Ok(s.Notice == null && w.Puts == 0, "heart: disconnected before adding, no message about the song");
            w = new Web(); s = New(w, new Store()); int asks = 0;
            await s.LikeAsync(delegate { if (asks++ > 0) throw new InvalidOperationException("x"); return Song("Nope", "One"); });
            T.Ok(!s.IsLiked(Song("Nope", "One")) && s.Notice != null, "heart: an unexpected error empties it and does not throw");

            // the song changes while the like is on its way
            hold = new TaskCompletionSource<bool>(); w = new Web { PutHold = hold.Task }; s = New(w, new Store()); await s.RefreshAsync();
            like = s.LikeAsync(delegate { return one; }); while (w.Puts == 0) await Task.Delay(5);
            s.TrackChanged(); w.Title = "Other"; w.Uri = "spotify:track:2"; await s.RefreshAsync();
            T.Ok(!s.IsLiked(other) && s.Knows(other), "heart: song changed during the like, the new one is empty");
            hold.SetResult(true); await like;
            T.Ok(!s.IsLiked(other) && s.Knows(other), "heart: the old like ending does not touch the new song");

            // two likes at once
            hold = new TaskCompletionSource<bool>(); w = new Web { PutHold = hold.Task }; s = New(w, new Store()); await s.RefreshAsync();
            like = s.LikeAsync(delegate { return one; }); while (w.Puts == 0) await Task.Delay(5);
            await s.LikeAsync(delegate { return one; });
            w.PutStatus = HttpStatusCode.Forbidden; hold.SetResult(true); await like;
            T.Ok(s.IsLiked(one) && s.IsSaved(one), "heart: a second like of the song that succeeded stays filled");
            hold = new TaskCompletionSource<bool>(); w = new Web { PutHold = hold.Task }; s = New(w, new Store()); await s.RefreshAsync();
            like = s.LikeAsync(delegate { return one; }); while (w.Puts == 0) await Task.Delay(5);
            w.PutStatus = HttpStatusCode.Forbidden; await s.LikeAsync(delegate { return one; });
            T.Ok(s.IsLiked(one), "heart: one like ending does not clear the other that is still on its way");
            hold.SetResult(true); await like; T.Ok(!s.IsLiked(one), "heart: both refused, empty");

            // an older "not saved" answer arriving after the like
            var savedHold = new TaskCompletionSource<bool>(); w = new Web { SavedHold = savedHold.Task }; s = New(w, new Store()); bool asked = false; w.OnSavedAsked = delegate { asked = true; };
            Task refresh = s.RefreshAsync(); while (!asked) await Task.Delay(5);
            await s.LikeAsync(delegate { return one; }); savedHold.SetResult(true); await refresh;
            T.Ok(s.IsSaved(one) && s.Knows(one), "heart: an answer asked for before the like does not empty it");

            // filled from the start
            w = new Web { Saved = true }; s = New(w, new Store()); await s.RefreshAsync();
            T.Ok(s.IsLiked(one) && s.IsSaved(one) && s.Knows(one) && w.Puts == 0, "heart: already in Liked Songs, filled without adding");
            w = new Web(); s = New(w, new Store()); await s.RefreshAsync(); T.Ok(!s.IsLiked(one) && s.Knows(one), "heart: known not to be saved");
            T.Ok(!s.Knows(other) && !s.Knows(null), "knows: not about another song");

            // Windows writes the artist in Latin letters, Spotify's server in Hebrew
            Func<string, string, double, NowPlaying> len = delegate(string t, string a, double sec) { var n = Song(t, a); n.Duration = TimeSpan.FromSeconds(sec); return n; };
            w = new Web { Title = "אהבה חולה", Artist = "פאר טסי", Saved = true }; s = New(w, new Store()); await s.RefreshAsync();
            T.Ok(s.IsLiked(len("אהבה חולה", "Peer Tasi", 182.4)), "alphabets: same title and length, artist in other letters, filled ahead");
            T.Ok(!s.IsLiked(len("אהבה חולה", "Peer Tasi", 190)) && !s.IsLiked(len("אהבה חולה", "Peer Tasi", 0)), "alphabets: another length, or none, is not proof");
            T.Ok(!s.IsLiked(len("אהבה חולה", "עומר אדם", 182)) && !s.IsLiked(len("אחר", "Peer Tasi", 182)), "alphabets: another artist in the same letters, or another title, is not it");
            w = new Web { Title = "אהבה חולה", Artist = "פאר טסי" }; s = New(w, new Store()); NowPlaying heb = len("אהבה חולה", "Peer Tasi", 182); await s.LikeAsync(delegate { return heb; });
            T.Ok(s.IsSaved(heb) && w.Added.Count == 1 && s.Notice == null, "alphabets: can be added");
            w = new Web { Artist = "Omer Adam" }; s = New(w, new Store()); await s.RefreshAsync(); T.Ok(s.Knows(len("Intro", "עומר אדם", 181)) && !s.Knows(len("Intro", "Eden Hason", 182)), "alphabets: the other way round");

            w = new Web { Title = "אהבה חולה", Artist = "פאר טסי" }; s = New(w, new Store()); int shownTimes = 0;
            await s.LikeAsync(delegate { return len("אהבה חולה", "Peer Tasi", shownTimes++ == 0 ? 240 : 182); });
            T.Ok(w.Added.Count == 1 && s.Notice == null, "alphabets: Windows still had the length of the song before when the heart was pressed");
            w = new Web { Title = "אהבה חולה", Artist = "פאר טסי, עומר אדם" }; s = New(w, new Store()); await s.RefreshAsync();
            T.Ok(s.Knows(len("אהבה חולה", "Peer Tasi, עומר אדם", 182)), "alphabets: only the first of two artists is in other letters");
            T.Ok(!s.Knows(len("אהבה חולה", "אייל גולן, Omer Adam", 182)), "alphabets: another first artist in the same letters is not it");

            // after a long pause Spotify names no song at all
            w = new Web { Saved = true }; s = New(w, new Store()); await s.RefreshAsync(); w.Asleep = true; await s.RefreshAsync();
            T.Ok(s.IsLiked(one) && s.Knows(one), "asleep: a filled heart stays filled");
            NowPlaying live = Song("Intro", "One"); live.Playing = true; one.Playing = false;
            T.Ok(s.Settled(one) && !s.Settled(live), "asleep: asked again once the song plays, not while it is paused");
            w.Asleep = false; await s.RefreshAsync(); T.Ok(s.Settled(live) && s.Queue.Count > 0, "asleep: the queue is back"); w.Asleep = true; await s.RefreshAsync();
            s.TrackChanged(); await s.RefreshAsync(); T.Ok(!s.IsLiked(other) && !s.Knows(other), "asleep: nothing is kept for the next song");
            w = new Web(); s = New(w, new Store()); await s.RefreshAsync(); w.Asleep = true; await s.LikeAsync(delegate { return one; });
            T.Ok(s.IsSaved(one) && w.Added.Count == 1 && w.Added[0] == "spotify:track:1" && s.Notice == null, "asleep: a song already known can still be added");
            w = new Web { Asleep = true }; s = New(w, new Store()); await s.LikeAsync(delegate { return one; });
            T.Ok(!s.IsLiked(one) && w.Puts == 0 && s.Notice != null && s.Notice.Error.ToString() == "NoSong", "asleep: an unknown song is not added, and says why");
            w.Asleep = false; await s.LikeAsync(delegate { return one; }); T.Ok(s.IsSaved(one) && s.Notice == null, "asleep: works once Spotify plays");
            w = new Web { SavedStatus = HttpStatusCode.BadGateway }; s = New(w, new Store()); await s.RefreshAsync();
            T.Ok(!s.Knows(one) && s.Error == null && s.CheckError != null, "knows: the saved check failed");
            w.SavedStatus = HttpStatusCode.OK; w.Saved = true; await s.RefreshAsync(); T.Ok(s.Knows(one) && s.IsLiked(one) && s.CheckError == null, "knows: the next look fills it");
            w = new Web { SavedStatus = (HttpStatusCode)429 }; s = New(w, new Store()); await s.RefreshAsync();
            T.Ok(s.CheckError != null && s.CheckError.Error == SpotifyError.RateLimited, "knows: a rate limit on the check is remembered");
            foreach (string uri in new[] { "spotify:episode:5", "spotify:local:a:b:c:1" })
            {
                w = new Web { Uri = uri }; s = New(w, new Store()); await s.RefreshAsync(); T.Ok(s.Knows(one) && !s.IsLiked(one), "knows: not a track, nothing more to ask (" + uri + ")");
            }

            hold = new TaskCompletionSource<bool>(); w = new Web { PutHold = hold.Task }; s = New(w, new Store()); await s.RefreshAsync();
            like = s.LikeAsync(delegate { return one; }); while (w.Puts == 0) await Task.Delay(5);
            s.Disconnect(); T.Ok(!s.IsLiked(one) && !s.Knows(one), "heart: disconnect clears");
            hold.SetResult(true); await like; T.Ok(!s.IsLiked(one), "heart: stays empty when the old like ends");
        }

        static void Retries()
        {
            Func<SpotifyError, SpotifyException> err = delegate(SpotifyError e) { return new SpotifyException(e); };
            T.Eq(2, SpotifyService.RetryAfter(0, true, false, null), "retry: first after 2 s, the server is often just behind after a skip");
            T.Eq(3, SpotifyService.RetryAfter(1, true, false, null), "retry: then after 3 s");
            T.Eq(6, SpotifyService.RetryAfter(2, true, false, null), "retry: then after 6 s");
            T.Eq(0, SpotifyService.RetryAfter(3, true, false, null), "retry: then stops");
            T.Eq(0, SpotifyService.RetryAfter(0, false, false, null), "retry: not when disconnected");
            T.Eq(0, SpotifyService.RetryAfter(0, true, true, null), "retry: not when known");
            T.Eq(2, SpotifyService.RetryAfter(0, true, false, err(SpotifyError.Network)), "retry: after a network failure");
            foreach (SpotifyError e in new[] { SpotifyError.AuthExpired, SpotifyError.BadClientId, SpotifyError.NotConnected })
                T.Eq(0, SpotifyService.RetryAfter(0, true, false, err(e)), "retry: not on " + e);
            Func<int, SpotifyException> limited = delegate(int sec) { return new SpotifyException(SpotifyError.RateLimited) { RetryAfterSeconds = sec }; };
            T.Eq(6, SpotifyService.RetryAfter(0, true, false, limited(5)), "retry: a short rate limit is waited out");
            T.Eq(61, SpotifyService.RetryAfter(1, true, false, limited(60)), "retry: a rate limit of a minute too");
            T.Eq(0, SpotifyService.RetryAfter(0, true, false, limited(61)), "retry: not after a long rate limit");
            T.Eq(0, SpotifyService.RetryAfter(3, true, false, limited(5)), "retry: a rate limit does not go on for ever");
            T.Eq(2, SpotifyService.RetryAfter(0, true, false, limited(0)), "retry: a rate limit without a time");
        }

        sealed class Store : ITokenStore
        {
            public string Json = "{\"clientId\":\"c\",\"access\":\"a\",\"refresh\":\"r\",\"scope\":\"user-modify-playback-state\",\"expiresUtc\":\"" + DateTime.UtcNow.AddHours(1).Ticks + "\"}";
            public string Load() { return Json; } public void Save(string j) { Json = j; } public void Clear() { Json = null; }
        }
        sealed class Web : HttpMessageHandler
        {
            public string Title = "Intro", Artist = "One", Uri = "spotify:track:1"; public bool Saved, NetworkDown, Asleep; public int Ms = 182000; public List<string> Added = new List<string>(); public Action OnQueue; public HttpStatusCode QueueStatus = HttpStatusCode.OK, PutStatus = HttpStatusCode.OK, SavedStatus = HttpStatusCode.OK; public int Queues, Puts; public Task PutHold, SavedHold; public Action OnSavedAsked; public string NewTokens, TokenError = "invalid_grant"; public Task Hold;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage m, CancellationToken ct)
            {
                await Task.Delay(20); string u = m.RequestUri.AbsoluteUri, body = "";
                if (NetworkDown && !u.Contains("/api/token")) throw new HttpRequestException("down");
                if (m.Method == HttpMethod.Put) { Puts++; if (PutHold != null && Puts == 1) await PutHold; if (PutStatus == HttpStatusCode.OK) Added.Add(System.Uri.UnescapeDataString(u.Substring(u.IndexOf("uris=") + 5))); return new HttpResponseMessage(PutStatus) { Content = new StringContent("") }; }
                if (u.Contains("/api/token") && NewTokens != null) return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(NewTokens) };
                if (u.Contains("/api/token")) return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("{\"error\":\"" + TokenError + "\"}") };
                if (u.Contains("/contains") && SavedStatus != HttpStatusCode.OK) return new HttpResponseMessage(SavedStatus) { Content = new StringContent("") };
                if (u.Contains("/contains")) { body = Saved ? "[true]" : "[false]"; if (OnSavedAsked != null) OnSavedAsked(); if (SavedHold != null) await SavedHold; }
                else
                {
                    if (QueueStatus != HttpStatusCode.OK)
                    {
                        var r = new HttpResponseMessage(QueueStatus) { Content = new StringContent("") };
                        if ((int)QueueStatus == 429) r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
                        return r;
                    }
                    Queues++; body = Asleep ? "{\"currently_playing\":null,\"queue\":[]}" : "{\"currently_playing\":{\"name\":\"" + Title + "\",\"uri\":\"" + Uri + "\",\"duration_ms\":" + Ms + ",\"artists\":[{\"name\":\"" + Artist + "\"},{\"name\":\"Guest\"}]},\"queue\":[{\"name\":\"n\",\"uri\":\"spotify:track:9\"}]}"; if (OnQueue != null) OnQueue(); if (Hold != null && Queues == 1) await Hold;
                }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
            }
        }
        static NowPlaying Song(string t, string a) { return new NowPlaying { AppId = "SpotifyAB.SpotifyMusic!Spotify", Title = t, Artist = a }; }
        static SpotifyService New(Web w, Store s) { return new SpotifyService(new SpotifyClient(s, w, delegate { return DateTime.UtcNow; })); }

        static int Main() { Run().Wait(); Console.WriteLine("service: passed " + T.Passed + ", failed " + T.Failed); return T.Failed; }
        /// <summary>Plays the browser: answers the sign-in page's address with an approval.</summary>
        static void Approve(string url)
        {
            string back = null, state = null;
            foreach (string part in url.Substring(url.IndexOf('?') + 1).Split('&')) { if (part.StartsWith("redirect_uri=")) back = System.Uri.UnescapeDataString(part.Substring(13)); if (part.StartsWith("state=")) state = part.Substring(6); }
            Task.Run(async delegate { using (var h = new HttpClient()) await h.GetStringAsync(back + "?code=x&state=" + state); });
        }
        static void SettingsDefaults()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            string missing = System.IO.Path.Combine(dir, "missing-" + Guid.NewGuid().ToString("N") + ".json");
            Settings s0 = Settings.Load(missing);
            T.Ok(s0.AllMonitors, "settings: new install defaults AllMonitors to true");
            T.Ok(s0.Language == "en", "settings: missing file defaults Language to en");

            string existing = System.IO.Path.Combine(dir, "existing-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                System.IO.File.WriteAllText(existing, "{\"Welcomed\":true}");
                Settings s1 = Settings.Load(existing);
                T.Ok(!s1.AllMonitors && s1.Welcomed, "settings: existing file without AllMonitors stays false");
                T.Ok(s1.Language == null, "settings: existing file without Language stays null");

                System.IO.File.WriteAllText(existing, "{\"AllMonitors\":false,\"Welcomed\":true}");
                T.Ok(!Settings.Load(existing).AllMonitors, "settings: existing file with AllMonitors=false stays false");

                System.IO.File.WriteAllText(existing, "{\"AllMonitors\":true}");
                T.Ok(Settings.Load(existing).AllMonitors, "settings: existing file with AllMonitors=true stays true");
                T.Ok(Settings.Load(existing).SpinDisc == null, "settings: the disc follows Windows until chosen");
                System.IO.File.WriteAllText(existing, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new Settings { SpinDisc = true }));
                T.Ok(Settings.Load(existing).SpinDisc == true, "settings: a chosen disc setting is kept");
            }
            finally { if (System.IO.File.Exists(existing)) System.IO.File.Delete(existing); }
        }

        static void SettingsWritten()
        {
            string before = Settings.FolderForTests, dir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings-" + Guid.NewGuid().ToString("N"));
            Settings.FolderForTests = dir;
            try
            {
                var s = new Settings(); for (int i = 0; i < 20; i++) { s.Language = "l" + i; s.Save(); }
                T.Eq("l19", Settings.Load().Language, "settings: written in order, and read only after that");
                s.Language = "end"; s.Save(); Settings.Flush(); T.Ok(System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "settings.json")).Contains("end"), "settings: on the disk before leaving");
            }
            finally { Settings.FolderForTests = before; if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true); }
        }

        static NowPlaying Song(string title, bool playing, int at) { return new NowPlaying { AppId = "a", Title = title, Artist = "b", Playing = playing, Position = TimeSpan.FromSeconds(at) }; }
        static void PressedPause()
        {
            NowPlaying shown = Song("x", false, 60), n = Song("x", true, 58);
            T.Ok(MediaService.Hope(n, shown, false, true) && !n.Playing && n.Position == shown.Position, "pause: an old answer from the player doesn't undo it");
            n = Song("x", false, 61); T.Ok(!MediaService.Hope(n, shown, false, true) && n.Position.TotalSeconds == 61, "pause: the player confirmed");
            n = Song("x", true, 62); T.Ok(!MediaService.Hope(n, shown, false, false) && n.Playing, "pause: never confirmed, back to the truth");
            n = Song("y", true, 0); T.Ok(!MediaService.Hope(n, shown, false, true) && n.Playing, "pause: another song started");
            T.Ok(!MediaService.Hope(null, shown, false, true), "pause: the player closed");
            shown = Song("x", true, 60); n = Song("x", true, 58);
            NowPlaying late = Song("x", false, 59), expired = Song("x", true, 61);
            T.Ok(MediaService.Hope(n, shown, true, true, true) && n.Playing && n.Position.TotalSeconds == 58 && MediaService.Hope(late, shown, true, true, true) && late.Playing && late.Position == shown.Position && !MediaService.Hope(expired, shown, true, false, true) && !MediaService.Hope(Song("y", true, 0), shown, true, true, true), "pause then play: matching state keeps hope until time runs out");
        }

        static Store ExpiredStore()
        {
            return new Store { Json = "{\"clientId\":\"c\",\"access\":\"a\",\"refresh\":\"r\",\"scope\":\"user-modify-playback-state\",\"expiresUtc\":\"" + DateTime.UtcNow.AddHours(-1).Ticks + "\"}" };
        }

        static async Task ConnectionLostTests()
        {
            var oldOpener = App.Opener;
            try
            {
                // invalid_grant -> ConnectionLost raised once, after Changed & state update, NeedsRepair true
                var w = new Web { TokenError = "invalid_grant" };
                var s = New(w, ExpiredStore());
                int lost = 0, changed = 0, changedAtLost = -1;
                bool loadingAtLost = true, repairAtLost = false;
                SpotifyError errAtLost = SpotifyError.Unknown;
                s.Changed += delegate { changed++; };
                s.ConnectionLost += delegate { lost++; changedAtLost = changed; loadingAtLost = s.Loading; repairAtLost = s.NeedsRepair; errAtLost = s.Error == null ? SpotifyError.Unknown : s.Error.Error; };
                await s.RefreshAsync();
                T.Ok(lost == 1 && !s.IsConnected && s.NeedsRepair, "invalid_grant: raises ConnectionLost once and sets NeedsRepair");
                T.Ok(changedAtLost == changed && changed >= 2 && !loadingAtLost && repairAtLost && errAtLost == SpotifyError.AuthExpired, "invalid_grant: ConnectionLost fires after state update and Changed");
                await s.RefreshAsync();
                T.Ok(lost == 1, "invalid_grant: not raised again on subsequent call");

                // can be raised again after a successful sign-in; NeedsRepair clears on sign-in
                App.Opener = Approve;
                w.NewTokens = "{\"access_token\":\"n\",\"refresh_token\":\"m\",\"scope\":\"user-modify-playback-state\",\"expires_in\":10}";
                await s.SignInAsync("c");
                T.Ok(s.IsConnected && !s.NeedsRepair && lost == 1, "sign-in succeeds: clears NeedsRepair without raising ConnectionLost");
                w.NewTokens = null; w.TokenError = "invalid_grant";
                await s.RefreshAsync();
                T.Ok(lost == 2 && s.NeedsRepair, "after successful sign-in, ConnectionLost can be raised again");

                // Disconnect clears NeedsRepair and does NOT raise ConnectionLost
                s.Disconnect();
                T.Ok(!s.NeedsRepair && lost == 2, "Disconnect clears NeedsRepair without raising ConnectionLost");

                // invalid_client (deleted app): IsConnected stays true, ConnectionLost raised once even across multiple calls
                w = new Web { TokenError = "invalid_client" };
                s = New(w, ExpiredStore());
                lost = 0; s.ConnectionLost += delegate { lost++; };
                await s.RefreshAsync();
                T.Ok(lost == 1 && s.IsConnected && s.NeedsRepair && s.Error != null && s.Error.Error == SpotifyError.BadClientId, "invalid_client: raises ConnectionLost once, stays connected, NeedsRepair true");
                await s.RefreshAsync();
                T.Ok(lost == 1 && s.NeedsRepair, "invalid_client: second call does not raise ConnectionLost again");

                // failed sign-in does not clear NeedsRepair or raise ConnectionLost
                App.Opener = delegate(string url)
                {
                    string back = null, state = null;
                    foreach (string part in url.Substring(url.IndexOf('?') + 1).Split('&')) { if (part.StartsWith("redirect_uri=")) back = System.Uri.UnescapeDataString(part.Substring(13)); if (part.StartsWith("state=")) state = part.Substring(6); }
                    Task.Run(async delegate { using (var h = new HttpClient()) await h.GetStringAsync(back + "?error=access_denied&state=" + state); });
                };
                await s.SignInAsync("c");
                T.Ok(lost == 1 && s.NeedsRepair, "failed sign-in: keeps NeedsRepair and does not raise ConnectionLost");

                // LikeAsync (SaveAsync) triggers ConnectionLost on AuthExpired / BadClientId
                w = new Web { PutStatus = HttpStatusCode.Unauthorized, TokenError = "invalid_client" };
                s = New(w, new Store());
                lost = 0; s.ConnectionLost += delegate { lost++; };
                var one = Song("Intro", "One");
                await s.RefreshAsync();
                await s.LikeAsync(delegate { return one; });
                T.Ok(lost == 1 && s.NeedsRepair && s.Notice != null && s.Notice.Error == SpotifyError.BadClientId, "LikeAsync: invalid_client raises ConnectionLost once");

                // JumpAsync triggers ConnectionLost on AuthExpired / BadClientId
                w = new Web { TokenError = "invalid_grant" };
                s = New(w, ExpiredStore());
                lost = 0; s.ConnectionLost += delegate { lost++; };
                await s.JumpAsync(Pick("9"), 0);
                T.Ok(lost == 1 && s.NeedsRepair && s.Notice != null && s.Notice.Error == SpotifyError.AuthExpired, "JumpAsync: invalid_grant raises ConnectionLost once");

                // Not raised for network failure, 429, 403, or Disconnect
                w = new Web { NetworkDown = true };
                s = New(w, new Store()); lost = 0; s.ConnectionLost += delegate { lost++; };
                await s.RefreshAsync();
                T.Ok(lost == 0 && !s.NeedsRepair && s.Error != null && s.Error.Error == SpotifyError.Network, "network failure: no ConnectionLost, no NeedsRepair");

                w = new Web { QueueStatus = (HttpStatusCode)429 };
                s = New(w, new Store()); lost = 0; s.ConnectionLost += delegate { lost++; };
                await s.RefreshAsync();
                T.Ok(lost == 0 && !s.NeedsRepair && s.Error != null && s.Error.Error == SpotifyError.RateLimited, "429: no ConnectionLost, no NeedsRepair");

                w = new Web { QueueStatus = HttpStatusCode.Forbidden };
                s = New(w, new Store()); lost = 0; s.ConnectionLost += delegate { lost++; };
                await s.RefreshAsync();
                T.Ok(lost == 0 && !s.NeedsRepair && s.Error != null && s.Error.Error == SpotifyError.Forbidden, "403: no ConnectionLost, no NeedsRepair");

                s.Disconnect();
                T.Ok(lost == 0 && !s.NeedsRepair, "Disconnect: no ConnectionLost");

                // a passing fault: works again by itself
                w = new Web { QueueStatus = HttpStatusCode.Unauthorized, NewTokens = "{\"access_token\":\"n\",\"refresh_token\":\"m\",\"scope\":\"user-modify-playback-state\",\"expires_in\":3600}" };
                s = New(w, new Store()); lost = 0; s.ConnectionLost += delegate { lost++; };
                await s.RefreshAsync(); T.Ok(lost == 1 && s.NeedsRepair && s.IsConnected, "401 twice: connection marked as broken");
                w.QueueStatus = HttpStatusCode.OK; await s.RefreshAsync();
                T.Ok(!s.NeedsRepair && s.Error == null && s.Queue != null, "passing fault: the next good answer clears NeedsRepair");
                w.QueueStatus = HttpStatusCode.Unauthorized; await s.RefreshAsync(); T.Ok(lost == 2, "a new break after that is told again");

                // deleted app: told once, also after a restart
                var kept = ExpiredStore(); w = new Web { TokenError = "invalid_client" };
                s = New(w, kept); lost = 0; s.ConnectionLost += delegate { lost++; };
                await s.RefreshAsync(); s.Told();
                s = New(w, kept); s.ConnectionLost += delegate { lost++; };
                await s.RefreshAsync(); T.Ok(lost == 1 && s.NeedsRepair, "deleted app: not told again after a restart, still marked as broken");
                App.Opener = Approve; w.NewTokens = "{\"access_token\":\"n\",\"refresh_token\":\"m\",\"scope\":\"user-modify-playback-state\",\"expires_in\":10}";
                T.Ok(await s.SignInAsync("d") && s.ConnectedId == "d", "sign-in says it succeeded");
                w.NewTokens = null; await s.RefreshAsync(); T.Ok(lost == 2, "a new connection that breaks is told");

                // new keys arrive but Spotify still refuses: also told once
                kept = new Store(); w = new Web { QueueStatus = HttpStatusCode.Unauthorized, NewTokens = "{\"access_token\":\"n\",\"refresh_token\":\"m\",\"scope\":\"user-modify-playback-state\",\"expires_in\":3600}" };
                s = New(w, kept); lost = 0; s.ConnectionLost += delegate { lost++; };
                await s.RefreshAsync(); s.Told(); await s.RefreshAsync();
                s = New(w, kept); s.ConnectionLost += delegate { lost++; };
                await s.RefreshAsync(); T.Ok(lost == 1 && s.NeedsRepair, "refused with fresh keys: not told again after a restart");

                T.Ok(MediaService.BrowserOf("Chrome.UserData.Profile1") == "Chrome" && MediaService.BrowserOf("Chrome") == null && MediaService.BrowserOf("chrome.exe") == null && MediaService.BrowserOf("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify") == null && MediaService.BrowserOf(null) == null, "a second browser profile is still that browser");

                // the colour of a cover
                Func<int, byte[], byte[], byte[]> pix = delegate(int count, byte[] rgbA, byte[] rgbB) { var pxs = new byte[400]; for (int k = 0; k < 100; k++) { var use = k < count ? rgbA : rgbB; pxs[k * 4] = use[2]; pxs[k * 4 + 1] = use[1]; pxs[k * 4 + 2] = use[0]; pxs[k * 4 + 3] = 255; } return pxs; };
                var red = System.Windows.Media.Color.FromRgb(200, 30, 30);
                T.Ok(Tint.Same(Tint.Pick(pix(20, new byte[] { 200, 30, 30 }, new byte[] { 20, 20, 20 })), red), "tint: colour wins over black");
                T.Ok(Tint.Same(Tint.Pick(pix(100, new byte[] { 90, 90, 90 }, null)), System.Windows.Media.Color.FromRgb(90, 90, 90)), "tint: a grey cover stays grey");
                T.Ok(Tint.Pick(new byte[400]) == null && Tint.Of(null) == null, "tint: nothing to see, no colour");
                var dark = Tint.Fit(System.Windows.Media.Colors.Black, false); var pale = Tint.Fit(System.Windows.Media.Colors.White, true);
                T.Ok(dark.R > 100 && pale.R < 145, "tint: seen on dark and on light");

                // a click on a song while the approval is open doesn't turn it into a failure
                var few = new Store(); few.Json = few.Json.Replace("user-modify-playback-state", "x");
                w = new Web { NewTokens = "{\"access_token\":\"n\",\"refresh_token\":\"m\",\"scope\":\"user-modify-playback-state\",\"expires_in\":3600}" }; s = New(w, few);
                App.Opener = delegate(string url) { var j = s.JumpAsync(Pick("9"), 0); Approve(url); };
                T.Ok(await s.SignInAsync("c") && s.Notice == null, "approval succeeds although a click was refused meanwhile");
            }
            finally { App.Opener = oldOpener; }
        }

        static async Task Run()
        {
            SettingsDefaults(); SettingsWritten(); PressedPause();
            await ConnectionLostTests();
            await Hearts(); Retries();
            await Jumps(); await Covers(); await Address();
            OnUi(Volumes);
            var checkWeb = new Web(); var checkSvc = New(checkWeb, new Store());
            T.Ok(await checkSvc.CheckClientAsync("0123456789abcdef0123456789abcdef", CancellationToken.None), "service exposes CheckClientAsync");
            var w = new Web(); var s = New(w, new Store()); var one = Song("Intro", "One");
            await s.LikeAsync(delegate { return one; }); T.Ok(w.Added.Count == 1 && w.Added[0] == "spotify:track:1" && s.IsSaved(one), "adds the song on screen");

            w = new Web(); s = New(w, new Store()); await s.RefreshAsync();              // server still on "Intro" by One
            var two = Song("Intro", "Two"); s.TrackChanged(); await s.LikeAsync(delegate { return two; });
            T.Ok(w.Added.Count == 0 && s.Notice != null && s.Notice.Error == SpotifyError.NoMatch, "same title, other artist: adds nothing and says so"); T.Ok(!s.IsSaved(two), "no false check mark");

            w = new Web(); s = New(w, new Store()); var shown = Song("New", "X"); int asked = 0; w.OnQueue = delegate { if (++asked == 1) { w.Title = "New"; w.Artist = "X"; w.Uri = "spotify:track:2"; } };
            await s.LikeAsync(delegate { return shown; }); T.Ok(w.Added.Count == 1 && w.Added[0] == "spotify:track:2", "waits for a server that lags behind");

            w = new Web { Title = "Old" }; s = New(w, new Store()); NowPlaying cur = Song("A", "One"); w.OnQueue = delegate { cur = Song("B", "One"); w.Title = "B"; };
            await s.LikeAsync(delegate { return cur; }); T.Ok(w.Added.Count == 0, "song changed after the click: adds nothing");

            w = new Web { Uri = "spotify:episode:5" }; s = New(w, new Store()); await s.LikeAsync(delegate { return one; }); T.Ok(w.Added.Count == 0 && s.Notice != null, "podcast: adds nothing and says so");
            w = new Web { PutStatus = HttpStatusCode.Forbidden }; s = New(w, new Store()); await s.LikeAsync(delegate { return one; }); T.Ok(!s.IsSaved(one) && s.Notice.Error == SpotifyError.Forbidden, "refused: not shown as added");
            w = new Web(); s = New(w, new Store()); await s.LikeAsync(delegate { return Song("Intro", "One, Guest"); }); T.Ok(w.Added.Count == 1, "Windows lists all artists");

            w = new Web(); var st = new Store(); s = New(w, st); w.OnQueue = delegate { s.Disconnect(); }; await s.RefreshAsync();
            T.Ok(!s.IsConnected && s.Queue == null && s.Error == null && st.Json == null, "disconnect during a request leaves nothing behind");

            foreach (HttpStatusCode code in new[] { HttpStatusCode.Forbidden, (HttpStatusCode)429, HttpStatusCode.BadGateway })
            {
                w = new Web { SavedStatus = code }; s = New(w, new Store()); await s.RefreshAsync();
                T.Ok(s.Queue != null && s.Queue.Count == 1 && s.Error == null && !s.IsSaved(one), "the Liked Songs check failed (" + (int)code + "): the queue is still shown");
            }
            w = new Web { SavedStatus = HttpStatusCode.Unauthorized }; s = New(w, new Store()); await s.RefreshAsync();
            T.Ok(!s.IsConnected && s.Error != null && s.Error.Error == SpotifyError.AuthExpired, "sign-in expired during the Liked Songs check: says so");

            w = new Web { Title = "Old", Saved = true }; s = New(w, new Store()); Task again = null;
            w.OnQueue = delegate { if (again != null) return; w.Title = "New"; w.Uri = "spotify:track:2"; s.TrackChanged(); again = s.RefreshAsync(); };
            await s.RefreshAsync(); await again;
            T.Ok(s.IsSaved(Song("New", "One")) && w.Queues == 2, "song changed during a request: the new one is looked up, once");
            w = new Web(); s = New(w, new Store()); await Task.WhenAll(s.RefreshAsync(), s.RefreshAsync()); T.Ok(w.Queues == 1, "two refreshes at once: one request");
            w = new Web(); st = new Store(); s = New(w, st); w.OnQueue = delegate { s.TrackChanged(); var t = s.RefreshAsync(); s.Disconnect(); }; await s.RefreshAsync();
            T.Ok(w.Queues == 1 && s.Queue == null && s.Error == null && !s.Loading && st.Json == null, "song changed, then disconnect: nothing more is asked");

            w = new Web { Title = "A", Saved = true }; s = New(w, new Store()); int look = 0;
            w.OnQueue = delegate
            {
                look++; Task t;
                if (look == 1) { s.TrackChanged(); t = s.RefreshAsync(); s.TrackChanged(); w.Title = "B"; w.Uri = "spotify:track:2"; }     // A, B, and C already on screen
                if (look == 2) { w.Title = "C"; w.Uri = "spotify:track:3"; t = s.RefreshAsync(); }                                          // the refresh of C itself
            };
            await s.RefreshAsync(); T.Ok(s.IsSaved(Song("C", "One")) && w.Queues == 3, "song changed twice during a request: the last one is looked up");

            var hold = new TaskCompletionSource<bool>(); w = new Web { Hold = hold.Task, NewTokens = "{\"access_token\":\"n\",\"refresh_token\":\"m\",\"expires_in\":3600}" };
            var client = new SpotifyClient(new Store(), w, delegate { return DateTime.UtcNow; }); s = new SpotifyService(client);
            Task old1 = s.RefreshAsync(); while (w.Queues == 0) await Task.Delay(5);
            s.Disconnect(); await client.ConnectAsync("id", Approve, CancellationToken.None); again = s.RefreshAsync(); hold.SetResult(true); await old1; await again;
            T.Ok(s.IsConnected && s.Queue != null && s.Queue.Count == 1 && w.Queues == 2, "connected again during an old request: the queue is loaded");

            var oldOpener = App.Opener;
            try
            {
                App.Opener = Approve;
                var qHold = new TaskCompletionSource<bool>();
                w = new Web { Hold = qHold.Task, NewTokens = "{\"access_token\":\"n\",\"refresh_token\":\"m\",\"expires_in\":3600}" };
                st = new Store { Json = null }; s = New(w, st); int raised = 0; s.Changed += delegate { raised++; };
                await s.SignInAsync("id");
                T.Ok(s.IsConnected && s.Error == null && s.Notice == null && w.Queues == 0 && s.Queue == null && raised >= 2, "SignInAsync signs in and raises without waiting for RefreshAsync");
                qHold.SetResult(true);

                w = new Web { NewTokens = "{\"access_token\":\"n\",\"refresh_token\":\"m\",\"expires_in\":3600}" };
                st = new Store { Json = null }; s = New(w, st);
                await s.ConnectAsync("id");
                T.Ok(s.IsConnected && w.Queues == 1 && s.Queue != null && s.Queue.Count == 1, "ConnectAsync signs in and refreshes");
            }
            finally { App.Opener = oldOpener; }
        }
    }
}
