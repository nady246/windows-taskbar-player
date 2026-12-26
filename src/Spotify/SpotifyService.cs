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
        public bool Loading { get; private set; }
        public bool Connecting { get { return connecting != null; } }
        public bool IsConnected { get { return client.IsConnected; } }

        readonly SpotifyClient client;
        CancellationTokenSource connecting;
        QueueItem current;
        string savedUri; bool saved;
        Task running;

        public SpotifyService()
        {
            client = new SpotifyClient(new DpapiTokenStore(), new HttpClientHandler { AllowAutoRedirect = false }, delegate { return DateTime.UtcNow; });
        }

        void Raise() { var c = Changed; if (c != null) c(); }

        /// <summary>True only when Spotify confirmed that this exact track is in Liked Songs.</summary>
        public bool IsSaved(NowPlaying n) { return saved && Matches(n) && current.Uri == savedUri; }

        bool Matches(NowPlaying n)
        {
            return n != null && n.IsSpotify && current != null && !string.IsNullOrEmpty(current.Uri)
                && string.Equals((current.Title ?? "").Trim(), n.Title, StringComparison.OrdinalIgnoreCase);
        }

        public Task RefreshAsync()
        {
            if (!IsConnected) return Task.FromResult(0);
            if (running == null || running.IsCompleted) running = Load();
            return running;
        }

        async Task Load()
        {
            Loading = true; Raise();
            try
            {
                QueueResult q = await client.GetQueueAsync(CancellationToken.None);
                current = q.Current; Queue = q.Items; Error = null;
                if (current != null && current.Uri != null && current.Uri.StartsWith("spotify:track:", StringComparison.Ordinal) && current.Uri != savedUri)
                {
                    string uri = current.Uri;
                    saved = await client.IsSavedAsync(uri, CancellationToken.None);
                    savedUri = uri;
                }
            }
            catch (SpotifyException e) { Error = e; }
            catch (Exception e) { Log.Write("spotify", e); Error = new SpotifyException { Error = SpotifyError.Unknown }; }
            finally { Loading = false; }
            Raise();
        }

        /// <summary>Adds the track on screen. Never adds a different one if Spotify has already moved on.</summary>
        public async Task LikeAsync(Func<NowPlaying> shown)
        {
            if (!Matches(shown())) await RefreshAsync();
            if (!Matches(shown())) await RefreshAsync();
            if (!Matches(shown()) || !current.Uri.StartsWith("spotify:track:", StringComparison.Ordinal)) return;
            string uri = current.Uri;
            try { await client.SaveAsync(uri, CancellationToken.None); savedUri = uri; saved = true; Error = null; }
            catch (SpotifyException e) { Error = e; }
            catch (Exception e) { Log.Write("spotify like", e); Error = new SpotifyException { Error = SpotifyError.Unknown }; }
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
            client.Disconnect(); Queue = null; current = null; savedUri = null; saved = false; Error = null; Raise();
        }
    }
}
