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
        public static string SpinDisc { get { return P("דיסק מסתובב סביב הלוגו", "Spinning disc around the logo"); } }
        public static string OtherLanguage { get { return He ? "English" : "עברית"; } }
        public static string QueueNeeds { get { return P("כדי לראות את התור ולהוסיף שירים שאהבת, צריך לחבר את Spotify פעם אחת.", "Connect Spotify once to see the queue and add Liked Songs."); } }
        public static string Connect { get { return P("חיבור Spotify", "Connect Spotify"); } }
        public static string ReconnectAgain { get { return P("התחברות מחדש", "Reconnect"); } }
        public static string StartOver { get { return P("הגדרה מההתחלה", "Set up from scratch"); } }
        public static string ApproveAgain { get { return P("Spotify לא מחובר. מתחברים בלחיצה אחת ואישור בדפדפן.", "Spotify isn't connected. One click and an approval in the browser connects it."); } }
        public static string Connecting { get { return P("ממתין לאישור בדפדפן…", "Waiting for your approval in the browser…"); } }
        public static string Cancel { get { return P("ביטול", "Cancel"); } }
        public static string Disconnect { get { return P("ניתוק Spotify", "Disconnect Spotify"); } }
        public static string Connected { get { return P("Spotify מחובר", "Spotify is connected"); } }
        public static string BadClientId { get { return P("ה-Client ID לא תקין. צריך להעתיק אותו שוב מהאתר.", "The Client ID is not valid. Copy it again from the site."); } }
        public static string Unofficial { get { return P("אפליקציה לא רשמית, לא קשורה ל-Spotify או ל-Microsoft.", "Unofficial app, not affiliated with Spotify or Microsoft."); } }
        public static string Seek { get { return P("מיקום בשיר", "Position"); } }

        // guide
        public static string Close { get { return P("סגירה", "Close"); } }
        public static string WelcomeTitle { get { return P("הנגן כאן, ליד כפתור Start", "Your player is here, beside Start"); } }
        public static string WelcomeBody { get { return P("מפעילים שיר, והוא יופיע שם לבד.", "Play a song and it shows up there."); } }
        public static string WelcomeAsk { get { return P("להפעיל אותו לבד כשהמחשב נדלק?", "Start it when the computer starts?"); } }
        public static string Yes { get { return P("כן", "Yes"); } }
        public static string NotNow { get { return P("לא עכשיו", "Not now"); } }
        public static string GotIt { get { return P("הבנתי", "Got it"); } }
        public static string PremiumOnly { get { return P("הפיצ'ר זמין למשתמשי פרימיום בלבד", "This feature is for Premium users only"); } }
        public static string StartBody { get { return P("3 צעדים קצרים. עושים אותם פעם אחת.", "3 short steps. You do them once."); } }
        public static string StartGo { get { return P("יש לי Premium, מתחילים", "I have Premium, start"); } }
        public static string PolicyNote { get { return P("לאור המדיניות של ספוטיפיי ההגדרה כך מחייבת", "Spotify's policy requires this setup"); } }
        public static string Step1Title { get { return P("צעד 1 מתוך 3", "Step 1 of 3"); } }
        public static string Step2Title { get { return P("צעד 2 מתוך 3", "Step 2 of 3"); } }
        public static string Step3Title { get { return P("צעד 3 מתוך 3", "Step 3 of 3"); } }
        public static string Step1Line1 { get { return P("לוחצים על App name, ואז Ctrl+V", "Click App name, then Ctrl+V"); } }
        public static string Step1Line2 { get { return P("לוחצים על App description, ואז Ctrl+V", "Click App description, then Ctrl+V"); } }
        public static string Copied4You { get { return P("כבר העתקנו בשבילכם, נשאר רק להדביק.", "We already copied it for you. Just paste."); } }
        public static string Step1Login { get { return P("ביקשו להתחבר? נכנסים לחשבון Spotify הרגיל.", "Asked to sign in? Use your regular Spotify account."); } }
        public static string DoneNext { get { return P("עשיתי, הבא", "Done, next"); } }
        public static string OpenAgain { get { return P("הדף לא נפתח? לפתוח שוב", "Page didn't open? Open again"); } }
        public static string CopyAgain { get { return P("להעתיק שוב", "Copy again"); } }
        public static string Copied { get { return P("הועתק", "Copied"); } }
        public static string CopyManual { get { return P("לא הצלחנו להעתיק לבד. העתיקו מכאן:", "Couldn't copy automatically. Copy from here:"); } }
        public static string Step2Line1 { get { return P("לוחצים על Redirect URI, ואז Ctrl+V", "Click Redirect URI, then Ctrl+V"); } }
        public static string Step2Line2 { get { return P("לוחצים Add", "Click Add"); } }
        public static string Step2Line3 { get { return P("מסמנים את התיבה למטה", "Tick the box at the bottom"); } }
        public static string Step2Line4 { get { return P("לוחצים Save", "Click Save"); } }
        public static string Step3Line1 { get { return P("לוחצים על סמל ההעתקה ליד Client ID", "Click the copy icon next to Client ID"); } }
        public static string Step3Body { get { return P("ברגע שתעתיקו, נמשיך לבד.", "Once you copy it, we'll continue on our own."); } }
        public static string PasteLink { get { return P("לא ממשיך לבד? להדביק כאן", "Not continuing? Paste here"); } }
        public static string Checking { get { return P("בודקים…", "Checking…"); } }
        public static string WrongId { get { return P("זה לא המספר הנכון. מעתיקים את Client ID, לא את Client secret.", "Wrong ID. Copy Client ID, not Client secret."); } }
        public static string TryAgain { get { return P("לנסות שוב", "Try again"); } }
        public static string ApproveTitle { get { return P("עוד לחיצה אחת", "One more click"); } }
        public static string ApproveBody { get { return P("בדפדפן, לוחצים על הכפתור לאישור (Agree).", "In the browser, click Agree."); } }
        public static string BrowserError { get { return P("הופיעה שגיאה בדפדפן?", "Seeing an error in the browser?"); } }
        public static string ApproveFailed { get { return P("האישור לא הושלם.", "Approval wasn't completed."); } }
        public static string FixTitle { get { return P("כנראה חסרה לחיצה על Add", "Probably missed clicking Add"); } }
        public static string FixLine1 { get { return P("ליד App details לוחצים Edit", "Next to App details, click Edit"); } }
        public static string FixDone { get { return P("תיקנתי, לנסות שוב", "Fixed it, try again"); } }
        public static string DoneTitle { get { return P("זהו, מחובר!", "All set, connected!"); } }
        public static string DoneBody { get { return P("מפעילים שיר ב-Spotify ולוחצים על הנגן כדי לראות את התור.", "Play a song in Spotify and click the player to see the queue."); } }
        public static string Finish { get { return P("סיום", "Done"); } }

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
