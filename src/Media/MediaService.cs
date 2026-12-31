using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace TaskbarPlayer
{
    public sealed class NowPlaying
    {
        public string AppId, AppName, Title, Artist;
        public bool Playing, CanToggle, CanNext, CanPrevious, CanSeek;
        public BitmapSource Art, Icon;
        public TimeSpan Position, Duration;
        public DateTime PositionAt;            // UTC time at which Position was true
        public double Rate = 1.0;

        public bool IsSpotify { get { return AppId != null && AppId.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0; } }
        public string Key { get { return AppId + "\n" + Title + "\n" + Artist; } }

        public TimeSpan PositionNow()
        {
            TimeSpan p = Position;
            if (Playing) p += TimeSpan.FromSeconds((DateTime.UtcNow - PositionAt).TotalSeconds * Rate);
            if (p < TimeSpan.Zero) p = TimeSpan.Zero;
            return p > Duration ? Duration : p;
        }
    }

    public sealed class PlayedItem { public string Title, Artist; public BitmapSource Art; }

    /// <summary>Reads and controls whatever reports media to Windows. Lives on the UI thread.</summary>
    public sealed class MediaService
    {
        public event Action Changed;
        public event Action Skipped;           // next or previous was pressed here
        public NowPlaying Current { get; private set; }
        public List<PlayedItem> History { get; private set; }
        public List<KeyValuePair<string, string>> Players { get; private set; }     // id, display name
        public string PinnedId;

        readonly Dispatcher ui;
        readonly DispatcherTimer poll;
        readonly Dictionary<string, string> names = new Dictionary<string, string>();
        readonly Dictionary<string, BitmapSource> icons = new Dictionary<string, BitmapSource>();
        readonly HashSet<string> iconLoading = new HashSet<string>();
        GlobalSystemMediaTransportControlsSessionManager manager;
        readonly List<GlobalSystemMediaTransportControlsSession> hooked = new List<GlobalSystemMediaTransportControlsSession>();
        GlobalSystemMediaTransportControlsSession session;
        volatile bool dirtyArt;
        bool dirty, running;
        string artKey;
        DateTime shownSince, reconnected;
        HashSet<string> wasPlaying = new HashSet<string>();

        public MediaService(Dispatcher dispatcher)
        {
            ui = dispatcher;
            History = new List<PlayedItem>();
            Players = new List<KeyValuePair<string, string>>();
            poll = new DispatcherTimer(TimeSpan.FromSeconds(3), DispatcherPriority.Background, delegate { Request(false); }, ui);
        }

        public async Task StartAsync() { await ConnectAsync(); poll.Start(); }

        async Task ConnectAsync()
        {
            for (int i = 0; manager == null; i++)
            {
                try { manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); }
                catch (Exception e) { Log.Write("media start", e); }
                if (manager == null) await Task.Delay(i < 5 ? 1000 : 10000);     // right after sign-in the service may not be up
            }
            manager.SessionsChanged += delegate { Request(true); };
            manager.CurrentSessionChanged += delegate { Request(false); };
            Request(true);
        }

        /// <summary>The Windows media service restarted: forget everything that belonged to it and ask again.</summary>
        void Reconnect()
        {
            manager = null; hooked.Clear(); session = null; Publish(null);
            var ignored = ConnectLater();
        }

        async Task ConnectLater()
        {
            bool again = (DateTime.UtcNow - reconnected).TotalMinutes < 1;      // it keeps failing: ask less often
            reconnected = DateTime.UtcNow;
            await Task.Delay(again ? 10000 : 1500);
            await ConnectAsync();
        }

        void Request(bool art)
        {
            if (art) dirtyArt = true;
            ui.BeginInvoke(new Action(Kick), DispatcherPriority.Normal);
        }

        async void Kick()
        {
            dirty = true;
            if (running || manager == null) return;
            running = true;
            try
            {
                while (dirty && manager != null) { dirty = false; await RefreshAsync(); }
            }
            catch (Exception e) { Log.Write("media", e); }
            finally { running = false; }
        }

        void Hook(IReadOnlyList<GlobalSystemMediaTransportControlsSession> all)
        {
            bool same = all.Count == hooked.Count;
            for (int i = 0; same && i < all.Count; i++) same = ReferenceEquals(all[i], hooked[i]) || all[i].Equals(hooked[i]);
            if (same) return;
            foreach (var s in hooked)
            {
                try { s.MediaPropertiesChanged -= OnProps; s.PlaybackInfoChanged -= OnPlayback; s.TimelinePropertiesChanged -= OnTimeline; }
                catch (Exception) { }          // the player already closed
            }
            hooked.Clear();
            foreach (var s in all)
            {
                try { s.MediaPropertiesChanged += OnProps; s.PlaybackInfoChanged += OnPlayback; s.TimelinePropertiesChanged += OnTimeline; hooked.Add(s); }
                catch (Exception e) { Log.Write("media hook", e); }
            }
        }

        void OnProps(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs a) { Request(true); }
        void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs a) { Request(false); }
        void OnTimeline(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs a) { Request(false); }

        async Task RefreshAsync()
        {
            bool wantArt = dirtyArt; dirtyArt = false;
            IReadOnlyList<GlobalSystemMediaTransportControlsSession> all; string systemId = null;
            try { all = manager.GetSessions(); }
            catch (Exception e) { Log.Write("media service", e); Reconnect(); return; }
            Hook(all);
            try { var system = manager.GetCurrentSession(); if (system != null) systemId = system.SourceAppUserModelId; }
            catch (Exception) { }              // the current player closed while we looked
            await LearnNames(all);
            var infos = new List<SessionInfo>(); var live = new List<GlobalSystemMediaTransportControlsSession>();
            var players = new List<KeyValuePair<string, string>>();
            foreach (var s in all)
            {
                try
                {
                    var pb = s.GetPlaybackInfo();
                    if (pb == null || pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed) continue;
                    string id = s.SourceAppUserModelId;
                    infos.Add(new SessionInfo { Id = id, IsSystemCurrent = id == systemId, Playing = pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing });
                    live.Add(s);
                    if (!players.Exists(delegate(KeyValuePair<string, string> p) { return p.Key == id; })) players.Add(new KeyValuePair<string, string>(id, NameOf(id)));
                }
                catch (Exception) { }          // closed while we looked
            }
            Unpin(infos);
            int pick = SessionPicker.Pick(infos, Current == null ? null : Current.AppId, PinnedId);
            Players = players;
            if (pick < 0) { session = null; Publish(null); return; }

            session = live[pick];
            NowPlaying n;
            GlobalSystemMediaTransportControlsSessionMediaProperties props;
            try
            {
                props = await Within(session.TryGetMediaPropertiesAsync().AsTask(), 3000);
                n = Read(session, infos[pick].Id, props);
            }
            catch (Exception e) { Log.Write("media read", e); return; }     // keep what is shown; the poll tries again
            if (n == null) return;

            bool sameTrack = Current != null && Current.Key == n.Key;
            if (sameTrack) n.Art = Current.Art;
            if (wantArt || !sameTrack || (n.Art == null && artKey != n.Key))
            {
                Task<BitmapSource> loading = LoadArt(props.Thumbnail);
                Action show = null; if (!sameTrack) show = delegate { n.Icon = IconOf(n.AppId); Publish(n); };
                if (await WaitForCover(loading, 400, show, delegate { return dirtyArt; }, delegate { return Passed(n); })) { dirty = true; return; }      // skipped on: go straight to the song that plays now
                BitmapSource art = await loading;
                if (art != null || !sameTrack) n.Art = art;
                artKey = n.Key;
            }
            n.Icon = IconOf(n.AppId);
            Publish(n);
        }

        /// <summary>
        /// Waits for a cover. A slow one doesn't hold back the name: after ms the song is shown without it.
        /// True when the player told of a change (told) and is already at another song (passed), so this one is left out at once.
        /// </summary>
        public static async Task<bool> WaitForCover(Task loading, int ms, Action show, Func<bool> told, Func<Task<bool>> passed)
        {
            if (show != null && await Task.WhenAny(loading, Task.Delay(ms)) != loading)
            {
                if (told() && await passed()) return true;
                show();
            }
            await loading;
            return told() && await passed();
        }

        /// <summary>True when the player is already at another song, so this one was only on the way.</summary>
        async Task<bool> Passed(NowPlaying n)
        {
            try { NowPlaying now = Read(session, n.AppId, await Within(session.TryGetMediaPropertiesAsync().AsTask(), 3000)); return now != null && now.Key != n.Key; }
            catch (Exception) { return false; }     // the next look finds out
        }

        /// <summary>A chosen player stays until it closes, or until it is quiet and another one starts.</summary>
        void Unpin(List<SessionInfo> infos)
        {
            var playing = new HashSet<string>(); bool exists = false, started = false;
            foreach (SessionInfo i in infos)
            {
                if (i.Id == PinnedId) exists = true;
                if (!i.Playing) continue;
                playing.Add(i.Id);
                if (i.Id != PinnedId && !wasPlaying.Contains(i.Id)) started = true;
            }
            if (PinnedId != null && (!exists || (started && !playing.Contains(PinnedId)))) PinnedId = null;
            wasPlaying = playing;
        }

        NowPlaying Read(GlobalSystemMediaTransportControlsSession s, string id, GlobalSystemMediaTransportControlsSessionMediaProperties p)
        {
            if (p == null) return null;
            var pb = s.GetPlaybackInfo(); var c = pb.Controls; var tl = s.GetTimelineProperties();
            string title = (p.Title ?? "").Trim(), artist = (p.Artist ?? "").Trim();
            if (artist.Length == 0) artist = (p.AlbumArtist ?? "").Trim();
            var n = new NowPlaying
            {
                AppId = id, AppName = NameOf(id), Title = title.Length > 0 ? title : NameOf(id), Artist = artist,
                Playing = pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                CanNext = c.IsNextEnabled, CanPrevious = c.IsPreviousEnabled, CanSeek = c.IsPlaybackPositionEnabled,
                CanToggle = c.IsPlayPauseToggleEnabled || c.IsPauseEnabled || c.IsPlayEnabled,
                Rate = pb.PlaybackRate ?? 1.0
            };
            if (tl != null)
            {
                n.Duration = tl.EndTime - tl.StartTime;
                n.Position = tl.Position - tl.StartTime;
                n.PositionAt = tl.LastUpdatedTime.UtcDateTime;
                if (n.PositionAt.Year < 2000) n.PositionAt = DateTime.UtcNow;
            }
            return n;
        }

        void Publish(NowPlaying n)
        {
            NowPlaying old = Current;
            if (hoped != null && !Hope(n, old, hoped.Value, DateTime.UtcNow < hopeUntil, holdHope)) { hoped = null; holdHope = false; }
            if (old != null && (n == null || n.Key != old.Key))
            {
                bool heard = (DateTime.UtcNow - shownSince).TotalSeconds >= 3;       // songs skipped on the way don't count
                if (heard) if (History.Count == 0 || History[0].Title != old.Title || History[0].Artist != old.Artist)
                    History.Insert(0, new PlayedItem { Title = old.Title, Artist = old.Artist, Art = old.Art });
                if (History.Count > 20) History.RemoveAt(20);
            }
            if (old == null || n == null || n.Key != old.Key) shownSince = DateTime.UtcNow;
            Current = n;
            var c = Changed; if (c != null) c();
        }

        /// <summary>A second browser profile reports "Chrome.UserData.Profile1": the browser itself is "Chrome". null for any other app.</summary>
        public static string BrowserOf(string id)
        {
            if (id == null) return null;
            foreach (string b in new[] { "Chrome", "MSEdge", "Brave", "Vivaldi", "Chromium" })
                if (id.StartsWith(b + ".", StringComparison.OrdinalIgnoreCase) && !id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return b;
            return null;
        }

        string NameOf(string id)
        {
            string name;
            if (id == null) return "";
            if (names.TryGetValue(id, out name) && !string.IsNullOrEmpty(name)) return name;
            name = id;                          // Windows doesn't know it, or hasn't answered yet
            int bang = name.LastIndexOf('!'); if (bang >= 0) name = name.Substring(bang + 1);
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = Path.GetFileNameWithoutExtension(name);
            return name;
        }

        /// <summary>Asks Windows for the names of players not seen before. The shell can take long, so the UI thread doesn't wait for it.</summary>
        async Task LearnNames(IReadOnlyList<GlobalSystemMediaTransportControlsSession> all)
        {
            var asked = new List<Task>();
            foreach (var s in all)
            {
                string id; try { id = s.SourceAppUserModelId; } catch (Exception) { continue; }
                if (id == null || names.ContainsKey(id)) continue;
                names[id] = null; asked.Add(LearnName(id));
            }
            if (asked.Count > 0) await Task.WhenAny(Task.WhenAll(asked), Task.Delay(1500));
        }

        async Task LearnName(string id)
        {
            var found = new TaskCompletionSource<string>();
            var t = new Thread(delegate()               // shell:AppsFolder needs STA
            {
                string name = Native.AppName(id);
                if (string.IsNullOrEmpty(name) && BrowserOf(id) != null) name = Native.AppName(BrowserOf(id));
                found.TrySetResult(name);
            }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA); t.Start();
            names[id] = await found.Task;
        }

        BitmapSource IconOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            BitmapSource icon;
            if (icons.TryGetValue(id, out icon)) return icon;
            if (iconLoading.Add(id))
            {
                // shell:AppsFolder COM needs STA, and icon reads must not stall playback updates
                try
                {
                    var t = new Thread(delegate()
                    {
                        BitmapSource loaded = Native.AppIcon(id);
                        ui.BeginInvoke(new Action(delegate
                        {
                            iconLoading.Remove(id);
                            icons[id] = loaded;         // failures (null) stay cached too
                            if (loaded != null && Current != null && Current.AppId == id)
                            {
                                Current.Icon = loaded;
                                var c = Changed; if (c != null) c();
                            }
                        }), DispatcherPriority.Background);
                    }) { IsBackground = true };
                    t.SetApartmentState(ApartmentState.STA);
                    t.Start();
                }
                catch { iconLoading.Remove(id); icons[id] = null; }
            }
            return null;
        }

        static async Task<R> Within<R>(Task<R> task, int ms)
        {
            if (await Task.WhenAny(task, Task.Delay(ms)) != task)
            {
                var ignored = task.ContinueWith(delegate(Task<R> t) { var e = t.Exception; });
                throw new TimeoutException();
            }
            return await task;
        }

        static async Task<BitmapSource> LoadArt(IRandomAccessStreamReference reference)
        {
            if (reference == null) return null;
            try
            {
                using (var stream = await Within(reference.OpenReadAsync().AsTask(), 3000))
                using (var net = stream.AsStreamForRead())
                {
                    var ms = new MemoryStream();
                    await Within(Copy(net, ms), 3000);
                    if (ms.Length == 0) return null;
                    ms.Position = 0;
                    return await OnArtThread<BitmapSource>(delegate      // not on the UI thread: this is the very moment the disc turns over
                    {
                        var b = new BitmapImage();
                        b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                        b.DecodePixelWidth = 256; b.StreamSource = ms; b.EndInit(); b.Freeze();
                        Tint.Of(b); return (BitmapSource)b;
                    });
                }
            }
            catch (Exception) { return null; }     // a missing or broken cover is normal
        }

        static readonly Queue<Action> artJobs = new Queue<Action>();
        static Thread artThread;

        static Task<R> OnArtThread<R>(Func<R> work)
        {
            var done = new TaskCompletionSource<R>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (artJobs)
            {
                if (artThread == null)
                {
                    var t = new Thread(ArtLoop) { IsBackground = true };
                    t.SetApartmentState(ApartmentState.STA);
                    t.Start();
                    artThread = t;
                }
                artJobs.Enqueue(delegate
                {
                    try { done.SetResult(work()); }
                    catch (Exception e) { done.SetException(e); }
                });
                Monitor.Pulse(artJobs);
            }
            return done.Task;
        }

        static void ArtLoop()
        {
            for (;;)
            {
                Action job;
                lock (artJobs)
                {
                    while (artJobs.Count == 0) Monitor.Wait(artJobs);
                    job = artJobs.Dequeue();
                }
                job();
            }
        }

        static async Task<bool> Copy(Stream from, Stream to) { await from.CopyToAsync(to); return true; }

        void Skip() { var s = Skipped; if (s != null) s(); }

        bool? hoped; DateTime hopeUntil; int hopes; bool holdHope;      // what play or pause should lead to, until the player confirms it

        /// <summary>Shows the new state at once; players confirm it only after a moment.</summary>
        public async void Toggle()
        {
            NowPlaying n = Current; if (session == null || n == null) return;
            int mine = ++hopes; holdHope = hoped != null && DateTime.UtcNow < hopeUntil;
            hoped = !n.Playing; hopeUntil = DateTime.UtcNow.AddSeconds(1.5);
            n.Position = n.PositionNow(); n.PositionAt = DateTime.UtcNow; n.Playing = hoped.Value;
            var c = Changed; if (c != null) c();
            bool done = await Send(delegate(GlobalSystemMediaTransportControlsSession s) { return s.TryTogglePlayPauseAsync().AsTask(); });
            if (done) await Task.Delay(1600);
            if (mine != hopes || hoped == null) return;
            hoped = null; holdHope = false; Request(false);                // refused, or never confirmed: back to what the player says
        }

        /// <summary>While the player still tells the old state of the same song, the hoped one stays on screen. False when there is nothing left to wait for.</summary>
        public static bool Hope(NowPlaying n, NowPlaying shown, bool hoped, bool inTime)
        {
            return Hope(n, shown, hoped, inTime, false);
        }

        public static bool Hope(NowPlaying n, NowPlaying shown, bool hoped, bool inTime, bool hold)
        {
            if (n == null || shown == null || n.Key != shown.Key || !inTime) return false;
            if (n.Playing == hoped) return hold;
            n.Playing = hoped; n.Position = shown.Position; n.PositionAt = shown.PositionAt; return true;
        }

        public void Next() { Skip(); var t = Send(delegate(GlobalSystemMediaTransportControlsSession s) { return s.TrySkipNextAsync().AsTask(); }); }
        public void Previous() { Skip(); var t = Send(delegate(GlobalSystemMediaTransportControlsSession s) { return s.TrySkipPreviousAsync().AsTask(); }); }
        public void Seek(TimeSpan t)
        {
            var sent = Send(delegate(GlobalSystemMediaTransportControlsSession s)
            {
                return s.TryChangePlaybackPositionAsync((s.GetTimelineProperties().StartTime + t).Ticks).AsTask();
            });
        }

        async Task<bool> Send(Func<GlobalSystemMediaTransportControlsSession, Task<bool>> action)
        {
            var s = session; if (s == null) return false;
            bool done = false;
            try { done = await Within(action(s), 5000); }
            catch (Exception e) { Log.Write("media command", e); }
            Request(false); return done;
        }

        public void Pin(string id) { PinnedId = id; Request(true); }
    }
}
