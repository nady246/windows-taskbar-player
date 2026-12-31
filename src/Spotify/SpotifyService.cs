using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace TaskbarPlayer
{
    /// <summary>Queue and Liked Songs state for the UI. Lives on the UI thread.</summary>
    public sealed class SpotifyService
    {
        public event Action Changed;
        public event Action ConnectionLost;
        public List<QueueItem> Queue { get; private set; }
        public SpotifyException Error { get; private set; }
        public SpotifyException Notice { get; private set; }      // why the last click did nothing
        public SpotifyException CheckError { get; private set; }  // why the Liked Songs check has no answer; the queue is still good
        public string JumpingTo { get; private set; }                // the song the user picked in the queue, while on the way to it
        public bool Loading { get; private set; }
        public bool Connecting { get { return connecting != null; } }
        public bool IsConnected { get { return client.IsConnected; } }
        public bool NeedsRepair { get; private set; }
        public string AuthorizeUrl { get; private set; }
        public VolumeAccess VolumeAccess { get; private set; }
        public int Volume { get; private set; }                      // what to show: the value just asked for, or what Spotify said last
        public bool CanControl { get { return client.CanControl; } }

        readonly SpotifyClient client;
        CancellationTokenSource connecting;
        QueueItem current;
        string savedUri; bool saved, asleep; int savedAt, generation, track, moves;
        Task running; int askedTrack; bool again;       // again: the song changed after the request on its way was asked for
        readonly List<string> liking = new List<string>();      // songs (NowPlaying.Key) being added; one entry per click on its way
        string addedUri; int added;                             // the last song added, and how many were

        int wantedVolume, sureVolume, volumeSets, volumeAt, volumePutAt;      // sure: the last one Spotify confirmed; sets: counts the user's changes
        bool sendingVolume, volumeTouched, volumePut; Task volumeLook;

        public SpotifyService() : this(new SpotifyClient(new DpapiTokenStore(), new HttpClientHandler { AllowAutoRedirect = false }, delegate { return DateTime.UtcNow; })) { }
        public SpotifyService(SpotifyClient client) { this.client = client; }

        void Raise() { var c = Changed; if (c != null) c(); }
        void RaiseLost() { var c = ConnectionLost; if (c != null) c(); }
        static bool IsLost(SpotifyException e) { return e != null && (e.Error == SpotifyError.AuthExpired || e.Error == SpotifyError.BadClientId); }

        /// <summary>Marks the connection as broken. True when the user should hear about it now.</summary>
        bool Broke() { bool first = !NeedsRepair && !client.Told; NeedsRepair = true; return first; }
        void Works() { NeedsRepair = false; client.Told = false; }

        /// <summary>The user has seen that the connection is broken.</summary>
        public void Told() { client.Told = true; }
        public string ConnectedId { get { return client.ClientId; } }

        /// <summary>True only when Spotify confirmed that this exact track is in Liked Songs.</summary>
        public bool IsSaved(NowPlaying n) { return saved && Matches(n) && current.Uri == savedUri; }

        /// <summary>What the heart shows: saved, or being saved right now.</summary>
        public bool IsLiked(NowPlaying n) { return IsSaved(n) || (n != null && n.IsSpotify && liking.Contains(n.Key)); }

        /// <summary>True when there is nothing more to ask about this song.</summary>
        public bool Knows(NowPlaying n) { return Matches(n) && (!IsTrack(current.Uri) || current.Uri == savedUri); }

        /// <summary>Known, and Spotify is awake. While it sleeps after a long pause its queue is empty, so once a song plays there is more to ask.</summary>
        public bool Settled(NowPlaying n) { return Knows(n) && !(asleep && n.Playing); }

        /// <summary>Seconds until the next look at a song that is still not known, or 0 to stop looking.</summary>
        public static int RetryAfter(int attempt, bool connected, bool knows, SpotifyException error)
        {
            if (!connected || knows || IsLost(error)) return 0;
            if (error != null && error.Error == SpotifyError.NotConnected) return 0;
            int usual = attempt == 0 ? 2 : attempt == 1 ? 3 : attempt == 2 ? 6 : 0;
            if (usual == 0 || error == null || error.Error != SpotifyError.RateLimited) return usual;
            return error.RetryAfterSeconds > 60 ? 0 : Math.Max(usual, error.RetryAfterSeconds + 1);      // Spotify said when to come back
        }

        bool Matches(NowPlaying n)
        {
            return n != null && n.IsSpotify && current != null && !string.IsNullOrEmpty(current.Uri)
                && string.Equals((current.Title ?? "").Trim(), n.Title, StringComparison.OrdinalIgnoreCase)
                && (SameArtist((current.Artist ?? "").Trim(), n.Artist) || OtherLetters(current, n));
        }

        /// <summary>Windows may hold only the first artist, or all of them; two songs can share a title.</summary>
        static bool SameArtist(string api, string shown)
        {
            if (api.Length == 0 || shown.Length == 0) return true;
            int comma = api.IndexOf(", ", StringComparison.Ordinal);
            return api.IndexOf(shown, StringComparison.OrdinalIgnoreCase) >= 0
                || shown.IndexOf(comma > 0 ? api.Substring(0, comma) : api, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Spotify for Windows may write "Peer Tasi" where the server has the name in Hebrew. The same length is then the proof.</summary>
        static bool OtherLetters(QueueItem api, NowPlaying n)
        {
            string first = (api.Artist ?? "").Split(',')[0], shown = (n.Artist ?? "").Split(',')[0];
            return HasLetters(first, true) != HasLetters(shown, true) && HasLetters(first, false) != HasLetters(shown, false)
                && api.Seconds > 0 && Math.Abs(api.Seconds - n.Duration.TotalSeconds) <= 2;
        }

        static bool HasLetters(string s, bool latin)
        {
            foreach (char c in s ?? "") if (char.IsLetter(c) && (c < 0x250 || (c >= 0x1E00 && c < 0x1F00)) == latin) return true;
            return false;
        }

        /// <summary>What Spotify said about the previous song no longer counts.</summary>
        public void TrackChanged() { track++; current = null; if (JumpingTo == null) Notice = null; }

        /// <summary>The user pressed next or previous on the player.</summary>
        public void Moved() { moves++; }

        public Task RefreshAsync()
        {
            if (!IsConnected) return Task.FromResult(0);
            bool newer = askedTrack != track; askedTrack = track;
            if (running == null || running.IsCompleted) running = Load(); else if (newer) again = true;
            return running;
        }

        async Task Load() { do { again = false; await LoadOnce(); } while (again && IsConnected); }

        async Task LoadOnce()
        {
            int g = generation, t = track;
            bool connected = IsConnected, notify = false;
            Loading = true; Raise();
            try
            {
                QueueResult q = await client.GetQueueAsync(CancellationToken.None);
                if (g != generation) return;                    // disconnected meanwhile
                asleep = q.Current == null;
                if (t == track && !asleep) current = q.Current;      // after a long pause Spotify names no song: what is known about this one stays
                Queue = q.Items; Error = null; CheckError = null;
                if (current != null && current.Uri != null && current.Uri.StartsWith("spotify:track:", StringComparison.Ordinal) 
                    && (current.Uri != savedUri || unchecked(Environment.TickCount - savedAt) > 30000))
                {
                    string uri = current.Uri;
                    bool now; int before = added;
                    try { now = await client.IsSavedAsync(uri, CancellationToken.None); }
                    catch (SpotifyException e) { if (IsLost(e) || e.Error == SpotifyError.NotConnected) throw; if (g == generation) { CheckError = e; Works(); } return; }     // the queue is good without the heart
                    if (g != generation) return;
                    if (added == before || addedUri != uri) { saved = now; savedUri = uri; savedAt = Environment.TickCount; }      // added meanwhile: this answer is old
                }
                Works();
            }
            catch (SpotifyException e)
            {
                if (g == generation)
                {
                    Error = e;
                    if (connected && IsLost(e)) notify = Broke();
                }
            }
            catch (Exception e) { Log.Write("spotify", e); if (g == generation) Error = new SpotifyException { Error = SpotifyError.Unknown }; }
            finally { Loading = false; Raise(); }
            if (notify) RaiseLost();
        }

        /// <summary>Adds the track on screen. Never adds a different one if Spotify has already moved on.</summary>
        public async Task LikeAsync(Func<NowPlaying> shown)
        {
            Notice = null;
            NowPlaying wanted = shown(); int g = generation;
            if (wanted == null) return;
            string key = wanted.Key;
            bool notify = false;
            try
            {
                liking.Add(key); Raise();                       // the heart fills as soon as it is pressed
                notify = await Add(wanted, shown, g);
            }
            catch (Exception e) { Log.Write("spotify like", e); if (g == generation) Notice = new SpotifyException { Error = SpotifyError.Unknown }; }
            finally { if (g == generation) liking.Remove(key); }      // Disconnect has emptied the list already
            Raise();
            if (notify) RaiseLost();
        }

        /// <summary>The work of LikeAsync. True when the connection has just broken.</summary>
        async Task<bool> Add(NowPlaying wanted, Func<NowPlaying> shown, int g)
        {
            for (int i = 0; i < 3 && !Matches(wanted); i++)
            {
                if (i > 0) await Task.Delay(1000);              // Spotify's server is a little behind the player
                await RefreshAsync();
                if (g != generation) return false;
                NowPlaying n = shown();
                if (n == null || n.Key != wanted.Key) { Notice = new SpotifyException(SpotifyError.SongChanged); return false; }      // add nothing, and say so: the heart was already full
                wanted = n;                                     // Windows may give the right length a moment after the name
                if (Error != null) { Notice = Error; return false; }
            }
            if (!Matches(wanted) || !current.Uri.StartsWith("spotify:track:", StringComparison.Ordinal)) { Notice = new SpotifyException(asleep && !Matches(wanted) ? SpotifyError.NoSong : SpotifyError.NoMatch); return false; }
            string uri = current.Uri;
            bool connected = IsConnected, notify = false;
            try
            {
                await client.SaveAsync(uri, CancellationToken.None);
                if (g == generation)
                {
                    addedUri = uri; added++;
                    if (current == null || current.Uri == uri) { savedUri = uri; saved = true; savedAt = Environment.TickCount; }     // not over what is known about a newer song
                }
            }
            catch (SpotifyException e)
            {
                if (g == generation)
                {
                    Notice = e;
                    if (connected && IsLost(e)) notify = Broke();
                }
            }
            return notify;
        }

        /// <summary>
        /// Moves the player straight to a song the user picked in the queue; the songs before it are never played on the way.
        /// The next song: one "next". Further on: the playlist or album is started at that song, so it goes on after it.
        /// Where that can't be done, or the player ends up elsewhere, the song is started with the rest of the queue behind it.
        /// </summary>
        public async Task JumpAsync(QueueItem wanted, int position)
        {
            if (JumpingTo != null || wanted == null || string.IsNullOrEmpty(wanted.Uri)) return;
            Notice = null;
            if (!client.CanControl) { Notice = new SpotifyException(SpotifyError.NeedsReconnect); Raise(); return; }
            int g = generation; bool copy = current != null && current.Uri == wanted.Uri;      // it plays now, and the user picked it again further on
            bool connected = IsConnected;
            JumpingTo = wanted.Uri; Raise();
            SpotifyException failed = null;
            try
            {
                QueueResult q = await client.GetQueueAsync(CancellationToken.None);       // the list on screen may be old
                if (g != generation) return;
                bool there = q.Current != null && q.Current.Uri == wanted.Uri && (!copy || Nearest(q.Items, wanted.Uri, position) < 0);           // it started by itself meanwhile
                int at = there ? -1 : Nearest(q.Items, wanted.Uri, position);
                bool known = OneCopy(q, wanted.Uri);              // a playlist is started at the first copy of a song
                string context = at > 0 && known ? await Place() : null;
                if (g != generation) return;
                if (at == 0 || context != null)
                {
                    int t = track, m = moves; string from = q.Current == null ? null : q.Current.Uri, after = at + 1 < q.Items.Count ? q.Items[at + 1].Uri : null;
                    bool sent = false;
                    try
                    {
                        try { if (at == 0) await client.NextAsync(CancellationToken.None); else await client.PlayInAsync(context, wanted.Uri, CancellationToken.None); sent = true; }
                        catch (SpotifyException e)
                        {
                            if (IsLost(e) || e.Error == SpotifyError.RateLimited || e.Error == SpotifyError.NotConnected || (at == 0 && e.Error != SpotifyError.Network)) throw;
                            if (e.Error != SpotifyError.Network) context = null;        // a clear no: nothing to look for
                        }
                        if (g != generation) return;
                        if (at == 0 || context != null)
                        {
                            string now = await Arrived(from, wanted.Uri, g);
                            if (g != generation) return;
                            there = now == wanted.Uri || moves != m || track - t > 1      // the user has gone on from there: never pulled back
                                || (now == null || now == from ? track != t : now == after);      // the server is behind, but Windows saw the song change; or the song after it plays already
                        }
                    }
                    catch (SpotifyException e)
                    {
                        if (g != generation) return;
                        if (!sent || IsLost(e)) throw;
                        there = true;                       // it was done, only the look at it failed: starting the song again would be heard
                    }
                }
                if (!there)
                {
                    string kind = Kind(wanted.Uri);
                    if (kind == null) throw new SpotifyException(SpotifyError.Unknown);     // only songs and episodes can be started directly
                    var uris = new List<string> { wanted.Uri };
                    for (int i = at + 1; i < q.Items.Count; i++) if (Kind(q.Items[i].Uri) == kind) uris.Add(q.Items[i].Uri);
                    await client.PlayAsync(uris, CancellationToken.None);
                }
            }
            catch (SpotifyException e) { failed = e; }
            catch (Exception e) { Log.Write("spotify jump", e); failed = new SpotifyException(SpotifyError.Unknown); }
            finally { JumpingTo = null; }
            if (g != generation) return;
            if (!IsLost(failed)) await RefreshAsync();
            if (g == generation)
            {
                Notice = failed;
                bool notify = connected && IsLost(failed) && Broke();
                Raise();
                if (notify) RaiseLost();
            }
        }

        /// <summary>The playlist or album playing now. Not knowing it only costs the way to start the song.</summary>
        async Task<string> Place()
        {
            try { return await client.GetContextAsync(CancellationToken.None); }
            catch (SpotifyException e) { if (IsLost(e) || e.Error == SpotifyError.NotConnected || e.Error == SpotifyError.RateLimited) throw; return null; }
        }

        /// <summary>
        /// What plays after a command: the wanted song as soon as it is seen, or another one after two looks in a row,
        /// because an old answer can show another song in passing. Otherwise what was seen last. from: what played before.
        /// </summary>
        async Task<string> Arrived(string from, string uri, int g)
        {
            string last = null;
            for (int i = 0; i < 5; i++)
            {
                await Task.Delay(Pause);
                QueueResult now = await client.GetQueueAsync(CancellationToken.None);
                if (g != generation) return null;
                string at = now.Current == null ? null : now.Current.Uri;
                if (at == uri || (at != null && at == last && at != from)) return at;
                last = at;
            }
            return last;
        }

        /// <summary>
        /// True when the playlist holds the song once, as far as the queue shows. On repeat a short album comes round again
        /// inside the queue: when everything from the song on repeats at the same distance, it is the same copy.
        /// </summary>
        static bool OneCopy(QueueResult q, string uri)
        {
            var all = new List<string>(); all.Add(q.Current == null ? null : q.Current.Uri); foreach (QueueItem i in q.Items) all.Add(i.Uri);
            int first = all.IndexOf(uri), second = first < 0 ? -1 : all.IndexOf(uri, first + 1);
            if (second < 0) return first > 0;
            int lap = second - first, start = all.Count - lap;
            while (start > 0 && all[start - 1] == all[start - 1 + lap]) start--;
            return start <= first && all.Count - lap - start > 1;      // one song alone may be there twice
        }

        static bool IsTrack(string uri) { return uri != null && uri.StartsWith("spotify:track:", StringComparison.Ordinal); }
        static string Kind(string uri) { return IsTrack(uri) ? "track" : uri != null && uri.StartsWith("spotify:episode:", StringComparison.Ordinal) ? "episode" : null; }

        public int Pause = 700;                // ms between looks at the player; shorter in tests

        static int Nearest(List<QueueItem> items, string uri, int position)
        {
            int best = -1;
            for (int i = 0; i < items.Count; i++)
                if (items[i].Uri == uri && (best < 0 || Math.Abs(i - position) < Math.Abs(best - position))) best = i;
            return best;
        }

        public int VolumePause = 300, VolumeSettle = 2000;      // ms between sends; ms until the server knows about a change. Shorter in tests

        /// <summary>The connection was made before the app could control the player: says that one more approval is needed.</summary>
        public void AskControl() { Notice = new SpotifyException(SpotifyError.NeedsReconnect); Raise(); }

        /// <summary>Shows the volume at once and sends it behind. Runs on every mouse move, so it raises nothing by itself.</summary>
        public void SetVolume(int percent)
        {
            if (!IsConnected || VolumeAccess != VolumeAccess.Ok) return;
            if (!client.CanControl) { AskControl(); return; }
            Volume = wantedVolume = Math.Max(0, Math.Min(100, percent));
            volumeSets++; volumeTouched = true; volumeAt = Environment.TickCount;
            bool old = Notice != null; Notice = null;
            if (!sendingVolume) { sendingVolume = true; var t = SendVolume(); }
            if (old) Raise();
        }

        /// <summary>One request at a time, always with the newest value; those in between are skipped, the last one never is.</summary>
        async Task SendVolume()
        {
            int g = generation, sent = -1, tries = 0; bool connected = IsConnected; SpotifyException failed = null;
            try
            {
                while (failed == null)
                {
                    int wait = volumePut ? VolumePause - unchecked(Environment.TickCount - volumePutAt) : 0;      // also after an earlier run, so refusals in a row don't flood either
                    if (wait > 0) await Task.Delay(Math.Min(wait, VolumePause));
                    if (g != generation) return;
                    int to = wantedVolume; if (to == sent) break;
                    volumePut = true; volumePutAt = Environment.TickCount;
                    SpotifyException e = null;
                    try { await client.SetVolumeAsync(to, CancellationToken.None); } catch (SpotifyException x) { e = x; }
                    if (g != generation) return;
                    if (e == null) { sent = sureVolume = to; volumeAt = Environment.TickCount; }
                    else if (e.Error == SpotifyError.RateLimited && e.RetryAfterSeconds <= 5 && tries++ < 3) await Task.Delay(e.RetryAfterSeconds * 1000 + 50);
                    else failed = e;
                }
            }
            catch (Exception e) { Log.Write("spotify volume", e); failed = new SpotifyException(SpotifyError.Unknown); }
            finally { if (g == generation) sendingVolume = false; }      // after Disconnect a new run may be on its way already
            if (failed == null || g != generation) return;
            Volume = sureVolume;
            bool notify = false;
            if (failed.Status == 404 || failed.Reason == "NO_ACTIVE_DEVICE") VolumeAccess = VolumeAccess.NoDevice;      // the button itself says why
            else if (failed.Reason == "VOLUME_CONTROL_DISALLOW" || failed.Reason == "DEVICE_NOT_CONTROLLABLE") VolumeAccess = VolumeAccess.Unsupported;
            else { Notice = failed; notify = connected && IsLost(failed) && Broke(); }
            Raise();
            if (notify) RaiseLost();
        }

        /// <summary>The question about the volume that is on its way, or null.</summary>
        public Task VolumeOnItsWay { get { return volumeLook == null || volumeLook.IsCompleted ? null : volumeLook; } }

        /// <summary>Asks for the volume, unless the user is changing it: right after a change the server still has the old one.</summary>
        public Task RefreshVolumeAsync()
        {
            if (!IsConnected || sendingVolume || (volumeTouched && unchecked(Environment.TickCount - volumeAt) < VolumeSettle)) return Task.FromResult(0);
            if (volumeLook == null || volumeLook.IsCompleted) volumeLook = LookVolume();
            return volumeLook;
        }

        async Task LookVolume()
        {
            int g = generation, sets = volumeSets; bool connected = IsConnected; VolumeInfo v = null;
            try { v = await client.GetVolumeAsync(CancellationToken.None); }
            catch (SpotifyException e)
            {
                if (g != generation || !connected || !IsLost(e)) return;      // what is known stays
                Error = e; bool notify = Broke(); Raise();                    // this call was the one to find out; the others only hear "not connected"
                if (notify) RaiseLost();
                return;
            }
            catch (Exception e) { Log.Write("spotify volume", e); return; }
            if (g != generation || sets != volumeSets) return;                // disconnected, or changed by the user meanwhile
            bool ok = v.Access == VolumeAccess.Ok;
            if (v.Access == VolumeAccess && (!ok || v.Percent == Volume)) return;
            VolumeAccess = v.Access; if (ok) Volume = sureVolume = v.Percent;
            Raise();
        }

        public Task<bool> CheckClientAsync(string id, CancellationToken ct) { return client.CheckClientAsync(id, ct); }

        /// <summary>True when the user approved and the connection was made.</summary>
        public async Task<bool> SignInAsync(string clientId)
        {
            if (Connecting) return false;
            connecting = new CancellationTokenSource(); Error = null; Notice = null; AuthorizeUrl = null; Raise();
            bool ok = false;
            try { await client.ConnectAsync(clientId, delegate(string u) { AuthorizeUrl = u; App.OpenUrl(u); }, connecting.Token); ok = true; }
            catch (SpotifyException e) { ConnectFailed(e); }
            catch (Exception e) { Log.Write("spotify connect", e); ConnectFailed(new SpotifyException(SpotifyError.Unknown)); }
            finally { AuthorizeUrl = null; connecting.Dispose(); connecting = null; }
            if (ok) { NeedsRepair = false; Notice = null; }
            Raise();
            return ok;
        }

        public async Task ConnectAsync(string clientId)
        {
            if (Connecting) return;
            if (await SignInAsync(clientId)) await RefreshAsync();
        }

        /// <summary>A failed second approval must not hide a queue that still works.</summary>
        void ConnectFailed(SpotifyException e) { if (IsConnected) Notice = e; else Error = e; }

        public void CancelConnect() { if (connecting != null) connecting.Cancel(); }

        public void Disconnect()
        {
            generation++; track++; CancelConnect(); client.Disconnect(); NeedsRepair = false; Notice = null; Queue = null; current = null; savedUri = null; saved = false; Error = null; CheckError = null; liking.Clear();
            VolumeAccess = VolumeAccess.Unknown; Volume = sureVolume = 0; sendingVolume = volumeTouched = volumePut = false; volumeLook = null; Raise();
        }
    }
}
