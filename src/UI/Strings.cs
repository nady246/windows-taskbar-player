using System.Globalization;

namespace TaskbarPlayer
{
    /// <summary>English on a new install, or Hebrew when chosen; null follows Windows (Hebrew on a Hebrew Windows, English everywhere else).</summary>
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
        public static string QueueNeeds { get { return P("כדי לראות את התור, להוסיף שירים שאהבת ולשנות ווליום, צריך לחבר את Spotify פעם אחת.", "Connect Spotify once to see the queue, add Liked Songs and change the volume."); } }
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

        public static string Volume { get { return P("ווליום Spotify", "Spotify volume"); } }
        public static string VolumeHint(int n) { return P("ווליום Spotify: " + n + "%. גוררים למעלה או למטה, או לוחצים", "Spotify volume: " + n + "%. Drag up or down, or click"); }
        public static string VolumeNoDevice { get { return P("מפעילים שיר ב-Spotify כדי לשנות את הווליום", "Play a song in Spotify to change its volume"); } }
        public static string VolumeUnsupported { get { return P("המכשיר שמנגן עכשיו לא מאפשר לשנות את הווליום מכאן", "The device playing now doesn't let other apps change its volume"); } }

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
        public static string RenewTitle { get { return P("צריך לאשר שוב את Spotify", "Spotify needs your OK again"); } }
        public static string RenewBody { get { return P("Spotify מבקש אישור מחדש בערך פעם בחצי שנה. זה לוקח לחיצה אחת.", "Spotify asks for a new OK about every 6 months. It takes one click."); } }
        public static string RenewGo { get { return P("לאשר עכשיו", "Approve now"); } }
        public static string AppGone { get { return P("האפליקציה שיצרתם ב-Spotify כבר לא קיימת. יוצרים חדשה, 3 צעדים קצרים.", "The app you made at Spotify is gone. Make a new one in 3 short steps."); } }
        public static string HaveApp { get { return P("כבר יצרתם שם אפליקציה? להשתמש בה", "Already made an app there? Use it"); } }
        public static string ExistingTitle { get { return P("משתמשים באפליקציה שכבר יש", "Use the app you already have"); } }
        public static string ExistingLine1 { get { return P("לוחצים על האפליקציה ברשימה", "Click your app in the list"); } }
        public static string ExtraTitle { get { return P("נשארה אפליקציה מיותרת ב-Spotify", "There's an extra app at Spotify"); } }
        public static string ExtraLine1 { get { return P("פותחים את האפליקציה המיותרת", "Open the extra app"); } }
        public static string ExtraLine2 { get { return FixLine1; } }
        public static string ExtraLine3 { get { return P("בתחתית הדף לוחצים Delete app, ומאשרים בחלון שנפתח", "At the bottom, click Delete app, then confirm in the window that opens"); } }
        public static string ExtraKeep(string last4) { return P("לא למחוק את זו שה-Client ID שלה נגמר ב-\u200E" + last4 + "\u200E. הנגן משתמש בה.", "Don't delete the one whose Client ID ends in " + last4 + ". The player uses it."); }
        public static string ExtraOther { get { return P("משתמשים בנגן גם במחשב אחר? כדאי לבדוק קודם באיזו אפליקציה הוא משתמש.", "Use the player on another computer too? First check which app it uses."); } }
        public static string ExtraOpen { get { return P("לפתוח את Spotify", "Open Spotify"); } }
        public static string ExtraLink { get { return P("יש שתי אפליקציות ב-Spotify?", "Two apps at Spotify?"); } }

        public static string Error(SpotifyException e)
        {
            switch (e.Error)
            {
                case SpotifyError.Network: return P("אין חיבור ל-Spotify כרגע.", "Can't reach Spotify right now.");
                case SpotifyError.AuthExpired: return P("החיבור ל-Spotify פג. צריך לחבר שוב.", "The Spotify connection expired. Connect again.");
                case SpotifyError.Forbidden: return P("Spotify לא אישר את הבקשה. צריך Premium, וחשבון שמורשה באפליקציה שיצרת.", "Spotify refused. You need Premium and an account allowed in the app you created.");
                case SpotifyError.RateLimited: return P("יותר מדי בקשות ל-Spotify. אפשר לנסות שוב מאוחר יותר.", "Too many requests to Spotify. Try again later.");
                case SpotifyError.BadClientId: return BadClientId;
                case SpotifyError.NeedsReconnect: return P("כדי לעבור לשיר מתוך התור או לשנות ווליום, Spotify צריך אישור נוסף. מאשרים פעם אחת בדפדפן.", "To jump to a song in the queue or change the volume, Spotify needs one more approval in the browser.");
                case SpotifyError.NoMatch: return P("Spotify לא זיהה את השיר הזה, אז הוא לא נוסף.", "Spotify didn't recognise this item, so it was not added.");
                case SpotifyError.SongChanged: return P("השיר התחלף לפני שהספקנו להוסיף אותו, אז הוא לא נוסף.", "The song changed before it could be added, so it was not added.");
                case SpotifyError.NoSong: return P("Spotify לא מדווח כרגע איזה שיר מתנגן, אז הוא לא נוסף. מפעילים את השיר ומנסים שוב.", "Spotify isn't saying which song is on right now, so it was not added. Play the song and try again.");
                case SpotifyError.Cancelled: return P("החיבור בוטל.", "The connection was cancelled.");
                default: return P("משהו השתבש מול Spotify.", "Something went wrong with Spotify.");
            }
        }
    }
}
