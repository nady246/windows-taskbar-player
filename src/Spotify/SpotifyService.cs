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
        public List<QueueItem> Queue { get; private set; }
        public SpotifyException Error { get; private set; }
        public SpotifyException LikeError { get; private set; }      // why the last "+" did nothing
        public bool Loading { get; private set; }
        public bool Connecting { get { return connecting != null; } }
        public bool IsConnected { get { return client.IsConnected; } }

        readonly SpotifyClient client;
        CancellationTokenSource connecting;
        QueueItem current;
        string savedUri; bool saved; int savedAt, generation, track;
        Task running;

        public SpotifyService() : this(new SpotifyClient(new DpapiTokenStore(), new HttpClientHandler { AllowAutoRedirect = false }, delegate { return DateTime.UtcNow; })) { }
        public SpotifyService(SpotifyClient client) { this.client = client; }

        void Raise() { var c = Changed; if (c != null) c(); }

        /// <summary>True only when Spotify confirmed that this exact track is in Liked Songs.</summary>
        public bool IsSaved(NowPlaying n) { return saved && Matches(n) && current.Uri == savedUri; }

        bool Matches(NowPlaying n)
        {
            return n != null && n.IsSpotify && current != null && !string.IsNullOrEmpty(current.Uri)
                && string.Equals((current.Title ?? "").Trim(), n.Title, StringComparison.OrdinalIgnoreCase)
                && SameArtist((current.Artist ?? "").Trim(), n.Artist);
        }

        /// <summary>Windows may hold only the first artist, or all of them; two songs can share a title.</summary>
        static bool SameArtist(string api, string shown)
        {
            if (api.Length == 0 || shown.Length == 0) return true;
            int comma = api.IndexOf(", ", StringComparison.Ordinal);
            return api.IndexOf(shown, StringComparison.OrdinalIgnoreCase) >= 0
                || shown.IndexOf(comma > 0 ? api.Substring(0, comma) : api, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>What Spotify said about the previous song no longer counts.</summary>
        public void TrackChanged() { track++; current = null; LikeError = null; }

        public Task RefreshAsync()
        {
            if (!IsConnected) return Task.FromResult(0);
            if (running == null || running.IsCompleted) running = Load();
            return running;
        }

        async Task Load()
        {
            int g = generation, t = track;
            Loading = true; Raise();
            try
            {
                QueueResult q = await client.GetQueueAsync(CancellationToken.None);
                if (g != generation) return;                    // disconnected meanwhile
                if (t == track) current = q.Current;
                Queue = q.Items; Error = null;
                if (current != null && current.Uri != null && current.Uri.StartsWith("spotify:track:", StringComparison.Ordinal) 
                    && (current.Uri != savedUri || unchecked(Environment.TickCount - savedAt) > 30000))
                {
                    string uri = current.Uri;
                    bool now = await client.IsSavedAsync(uri, CancellationToken.None);
                    if (g != generation) return;
                    saved = now; savedUri = uri; savedAt = Environment.TickCount;
                }
            }
            catch (SpotifyException e) { if (g == generation) Error = e; }
            catch (Exception e) { Log.Write("spotify", e); if (g == generation) Error = new SpotifyException { Error = SpotifyError.Unknown }; }
            finally { Loading = false; Raise(); }
        }

        /// <summary>Adds the track on screen. Never adds a different one if Spotify has already moved on.</summary>
        public async Task LikeAsync(Func<NowPlaying> shown)
        {
            LikeError = null;
            NowPlaying wanted = shown(); int g = generation;
            for (int i = 0; i < 3 && !Matches(wanted); i++)
            {
                if (i > 0) await Task.Delay(1000);              // Spotify's server is a little behind the player
                await RefreshAsync();
                if (g != generation || shown() == null || shown().Key != wanted.Key) return;      // the song changed: add nothing
                if (Error != null) { LikeError = Error; Raise(); return; }
            }
            if (!Matches(wanted) || !current.Uri.StartsWith("spotify:track:", StringComparison.Ordinal)) { LikeError = new SpotifyException(SpotifyError.NoMatch); Raise(); return; }
            string uri = current.Uri;
            try { await client.SaveAsync(uri, CancellationToken.None); if (g == generation) { savedUri = uri; saved = true; savedAt = Environment.TickCount; } }
            catch (SpotifyException e) { if (g == generation) LikeError = e; }
            catch (Exception e) { Log.Write("spotify like", e); LikeError = new SpotifyException { Error = SpotifyError.Unknown }; }
            Raise();
        }

        public async Task ConnectAsync(string clientId)
        {
            if (Connecting) return;
            connecting = new CancellationTokenSource(); Error = null; Raise();
            try { await client.ConnectAsync(clientId, App.OpenUrl, connecting.Token); }
            catch (SpotifyException e) { Error = e; }
            catch (Exception e) { Log.Write("spotify connect", e); Error = new SpotifyException { Error = SpotifyError.Unknown }; }
            finally { connecting.Dispose(); connecting = null; }
            Raise();
            if (IsConnected && Error == null) await RefreshAsync();
        }

        public void CancelConnect() { if (connecting != null) connecting.Cancel(); }

        public void Disconnect()
        {
            generation++; client.Disconnect(); LikeError = null; Queue = null; current = null; savedUri = null; saved = false; Error = null; Raise();
        }
    }
}
