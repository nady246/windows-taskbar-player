using System.Globalization;

namespace TaskbarPlayer
{
    /// <summary>Hebrew on a Hebrew Windows, English everywhere else, unless chosen in the settings.</summary>
    public static class S
    {
        public static bool He { get; private set; }
        public static void Use(string language) { He = (string.IsNullOrEmpty(language) ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : language) == "he"; }
        static string P(string he, string en) { return He ? he : en; }

        public static string Nothing { get { return P("לא מתנגן כלום", "Nothing playing"); } }
        public static string Play { get { return P("הפעלה", "Play"); } }
        public static string Pause { get { return P("השהיה", "Pause"); } }
        public static string Next { get { return P("הבא", "Next"); } }
        public static string Previous { get { return P("הקודם", "Previous"); } }
        public static string AddLiked { get { return P("הוספה לשירים שאהבתי", "Add to Liked Songs"); } }
        public static string InLiked { get { return P("כבר בשירים שאהבתי", "Already in Liked Songs"); } }
        public static string CloseApp { get { return P("סגירת הנגן", "Close the player"); } }
        public static string Open { get { return P("פתיחת החלונית", "Open the panel"); } }
        public static string UpNext { get { return P("הבא בתור ב-Spotify", "Up next on Spotify"); } }
        public static string JumpTo { get { return P("מעבר לשיר: ", "Go to: "); } }
        public static string Jumping { get { return P("עובר לשיר…", "Going to the song…"); } }
        public static string Reconnect { get { return P("אישור ב-Spotify", "Approve in Spotify"); } }
        public static string OpenSpotify { get { return P("פתיחת Spotify", "Open Spotify"); } }
        public static string Recent { get { return P("התנגן קודם", "Recently played"); } }
        public static string QueueEmpty { get { return P("התור ריק", "The queue is empty"); } }
        public static string Loading { get { return P("טוען…", "Loading…"); } }
        public static string OtherPlayers { get { return P("נגנים פתוחים", "Open players"); } }
        public static string SettingsTitle { get { return P("הגדרות", "Settings"); } }
        public static string Back { get { return P("חזרה", "Back"); } }
        public static string Startup { get { return P("הפעלה עם Windows", "Start with Windows"); } }
        public static string StartupBlocked { get { return P("כבוי בהגדרות Windows. להפעלה: הגדרות > אפליקציות > הפעלה.", "Turned off in Windows. To turn it on: Settings > Apps > Startup."); } }
        public static string HideIdle { get { return P("הסתרה כשלא מתנגן כלום", "Hide when nothing is playing"); } }
        public static string AllMonitors { get { return P("הצגה בכל המסכים", "Show on all monitors"); } }
        public static string OtherLanguage { get { return He ? "English" : "עברית"; } }
        public static string QueueNeeds { get { return P("כדי לראות את התור ולהוסיף שירים שאהבת, צריך לחבר את Spotify פעם אחת.", "Connect Spotify once to see the queue and add Liked Songs."); } }
        public static string Connect { get { return P("חיבור Spotify", "Connect Spotify"); } }
        public static string Connecting { get { return P("ממתין לאישור בדפדפן…", "Waiting for your approval in the browser…"); } }
        public static string Cancel { get { return P("ביטול", "Cancel"); } }
        public static string Disconnect { get { return P("ניתוק Spotify", "Disconnect Spotify"); } }
        public static string Connected { get { return P("Spotify מחובר", "Spotify is connected"); } }
        public static string ConnectHow { get { return P(
            "1. פותחים את אתר המפתחים של Spotify ויוצרים אפליקציה (דורש Premium).\n2. ב-Redirect URI מדביקים את הכתובת שלמטה, ומסמנים Web API.\n3. מעתיקים לכאן את ה-Client ID.",
            "1. Open the Spotify developer site and create an app (needs Premium).\n2. Paste the address below as the Redirect URI and tick Web API.\n3. Copy the Client ID here."); } }
        public static string OpenSite { get { return P("פתיחת האתר", "Open the site"); } }
        public static string Copy { get { return P("העתקת הכתובת", "Copy the address"); } }
        public static string Copied { get { return P("הועתק", "Copied"); } }
        public static string BadClientId { get { return P("ה-Client ID לא תקין. צריך להעתיק אותו שוב מהאתר.", "The Client ID is not valid. Copy it again from the site."); } }
        public static string Unofficial { get { return P("אפליקציה לא רשמית, לא קשורה ל-Spotify או ל-Microsoft.", "Unofficial app, not affiliated with Spotify or Microsoft."); } }
        public static string Seek { get { return P("מיקום בשיר", "Position"); } }

        public static string Error(SpotifyException e)
        {
            switch (e.Error)
            {
                case SpotifyError.Network: return P("אין חיבור ל-Spotify כרגע.", "Can't reach Spotify right now.");
                case SpotifyError.AuthExpired: return P("החיבור ל-Spotify פג. צריך לחבר שוב.", "The Spotify connection expired. Connect again.");
                case SpotifyError.Forbidden: return P("Spotify לא אישר את הבקשה. צריך Premium, וחשבון שמורשה באפליקציה שיצרת.", "Spotify refused. You need Premium and an account allowed in the app you created.");
                case SpotifyError.RateLimited: return P("יותר מדי בקשות ל-Spotify. אפשר לנסות שוב מאוחר יותר.", "Too many requests to Spotify. Try again later.");
                case SpotifyError.BadClientId: return BadClientId;
                case SpotifyError.NeedsReconnect: return P("כדי לעבור לשיר מתוך התור, Spotify צריך אישור נוסף. מאשרים פעם אחת בדפדפן.", "To jump to a song in the queue, Spotify needs one more approval in the browser.");
                case SpotifyError.NoMatch: return P("Spotify לא זיהה את השיר הזה, אז הוא לא נוסף.", "Spotify didn't recognise this item, so it was not added.");
                case SpotifyError.Cancelled: return P("החיבור בוטל.", "The connection was cancelled.");
                default: return P("משהו השתבש מול Spotify.", "Something went wrong with Spotify.");
            }
        }
    }
}
