# Technical spec (shared by all workers)

Compiler: the csc.exe shipped with .NET Framework 4.8 => **C# 5 ONLY**. Forbidden: `?.`, `??=`, `$"..."`, `nameof`, `=>` members, auto-property initialisers, `out var`, tuples, pattern matching, `using static`, exception filters, await in catch/finally. async/await, lambdas and LINQ are fine. No NuGet. Namespace `TaskbarPlayer`.

## Core/Layout.cs  (pure, physical pixels)
```csharp
public struct RectI { public int Left, Top, Right, Bottom; public RectI(int l,int t,int r,int b); public int Width; public int Height; public bool IsEmpty; }
public enum BarMode { Hidden, Mini, Compact, Full }
public sealed class TaskbarSnapshot {
  public RectI Bar;                // taskbar window rect
  public RectI Monitor;            // monitor rect
  public double Scale;             // 1.0 = 96 dpi
  public RectI Start;              // Start button; IsEmpty if not found
  public RectI Tray;               // notification area; IsEmpty if not found
  public List<RectI> Obstacles;    // every taskbar button, including Start and tray
}
public sealed class Placement { public BarMode Mode; public RectI Rect; public bool OpensUp; }
public static class Layout { public static Placement Compute(TaskbarSnapshot s); }
```
Rules (DIP values are multiplied by Scale):
1. Hidden if: Start is empty; bar is vertical (Height > Width); less than half of the bar's height is inside Monitor (auto-hidden).
2. Preferred gap = free space beside Start on the side AWAY from the tray (LTR Windows: left; mirrored RTL Windows, tray left of Start: right), out to the nearest obstacle or bar edge. Tray empty => left.
3. Usable width = gap - 8 DIP margin on each side. Full if usable >= 200, Compact if >= 116, Mini if >= 40 DIP, otherwise gap is not usable.
4. If the preferred gap is not usable, use the gap between the tray and the nearest obstacle on the tray's inner side, same thresholds. Neither usable => Hidden.
5. Width: Full = min(usable, 300 DIP), Compact = 116, Mini = 40. The rect touches the anchor (Start in rule 2, tray in rule 4) leaving the 8 DIP margin.
6. Top/Bottom = the bar's. OpensUp = bar centre is in the lower half of Monitor.
7. The rect never overlaps an obstacle and never leaves the bar. Obstacles overlapping Start or lying outside the bar must not crash it.

While Windows doesn't list the taskbar buttons (UI Automation finds no Start), `Layout.Blind` updates the last snapshot from the native `Start` and `TrayNotifyWnd` child windows. If nothing moved the old snapshot is kept; otherwise the side of the app buttons counts as taken. When only the notification area changed, the known app buttons are kept. A second taskbar that was never seen whole takes its side from the main taskbar; if that isn't known either, the player stays hidden there.

## Spotify/SpotifyClient.cs
```csharp
public sealed class QueueItem { public string Uri, Title, Artist, ImageUrl; public double Seconds; }
public sealed class QueueResult { public QueueItem Current; public List<QueueItem> Items; }
public enum SpotifyError { NotConnected, AuthExpired, Forbidden, RateLimited, Network, Cancelled, BadClientId, Unknown, NoMatch, NeedsReconnect, SongChanged, NoSong }
public sealed class SpotifyException : Exception { public SpotifyError Error; public int RetryAfterSeconds; }
public interface ITokenStore { string Load(); void Save(string json); void Clear(); }
public sealed class SpotifyClient {
  public SpotifyClient(ITokenStore store, HttpMessageHandler handler, Func<DateTime> utcNow);  // handler injectable for tests
  public bool IsConnected { get; }
  public Task ConnectAsync(string clientId, Action<string> openBrowser, CancellationToken ct);
  public void Disconnect();
  public Task<QueueResult> GetQueueAsync(CancellationToken ct);
  public Task<bool> IsSavedAsync(string trackUri, CancellationToken ct);
  public Task SaveAsync(string trackUri, CancellationToken ct);
}
```
- Auth: Authorization Code + PKCE (S256), no secret. Authorize https://accounts.spotify.com/authorize ; token POST https://accounts.spotify.com/api/token (form encoded). Loopback `http://127.0.0.1:43821/callback` (fixed, the user registers it; another port only if 43821 is taken, which Spotify allows with PKCE) with **TcpListener** bound to IPAddress.Loopback (not HttpListener). A callback with a wrong `state`, or any other path (favicon), is refused and the app keeps waiting; 5 minute timeout => Cancelled; answer the browser with a tiny UTF-8 HTML page saying it can be closed (Hebrew and English), HTML-encoding anything echoed. `error=access_denied` => Cancelled.
- Scopes: user-read-playback-state user-read-currently-playing user-library-read user-library-modify user-modify-playback-state
- POST https://api.spotify.com/v1/me/player/next ; PUT https://api.spotify.com/v1/me/player/play {"uris":[...]} -> 204. The next song in the queue is one POST next. A song further on is one PUT play with {"context_uri":...,"offset":{"uri":...}} (the context comes from GET /v1/me/player), or {"uris":[the chosen song and the rest of the queue]} when there is no context or the song is not in it. Never one next per song. A command that may have been done is looked at before anything else is sent, and the player is never pulled back from where the user went meanwhile (SpotifyService.JumpAsync).
- GET https://api.spotify.com/v1/me/player/queue -> currently_playing, queue[] (tracks: name, artists[].name, album.images[]; episodes: name, show.name, images[]). Smallest image with width >= 64, else first. Null/missing fields must not throw.
- GET https://api.spotify.com/v1/me/library/contains?uris={escaped} -> [bool]
- PUT https://api.spotify.com/v1/me/library?uris={escaped} -> 200, no body
- The bar and the panel show a heart button: empty = not in Liked Songs, pressing it saves the track and fills the heart; a track already saved shows a filled heart by itself. If the song changes before it could be added, the panel says that it was not added. There is no remove.
- Refresh 60 s before expiry and once on 401; one refresh at a time (SemaphoreSlim). Store a returned refresh_token, else keep the old one. invalid_grant => Clear() and AuthExpired. invalid_client => BadClientId. Network error/timeout/5xx => Network, tokens kept. 429 => RateLimited with Retry-After; until that time passes, throw RateLimited without calling the server. The only automatic retry is the look at the song on screen (at most twice, and only when Retry-After is a minute or less). 403 => Forbidden.
- Token JSON holds clientId, access, refresh, expiresUtc. Never log tokens. JSON through System.Web.Script.Serialization.JavaScriptSerializer. 15 s HTTP timeout. ConfigureAwait(false) everywhere.
