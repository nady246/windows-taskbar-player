# TASKBAR PLAYER — Microsoft Store Listing

## English

### Short Description

A free, compact media player beside the Start button on the Windows 11 taskbar. Shows what is playing now with basic controls and an optional Spotify queue and Liked Songs button.

### Description

TASKBAR PLAYER places a small, fixed media bar beside the Start button on the Windows 11 taskbar. It displays the title, artist, and artwork of whatever is currently playing from any app that reports to Windows, such as Spotify or a web browser.

• Shows artwork, title, artist, play/pause, and next controls directly beside the Start button.
• Moves along with the Start button as apps open, and resizes automatically for taskbar height and DPI.
• Switches between full, compact, and artwork-only modes based on free space; moves near the clock if needed, and hides when there is no room.
• Hides automatically with the taskbar during auto-hide or full-screen apps.
• Click the bar to open an upward panel with artwork, progress, previous/play/pause/next, recently played tracks, and settings.
• Optional Spotify integration: connect with your own Client ID from developer.spotify.com (Premium required) to view the queue and add tracks to Liked Songs with the + button.
• Without Spotify, the panel shows recently played tracks.
• Runs as a transparent window above the taskbar without modifying or injecting code into Explorer.
• Hover over the bar and click X to close the app.
• Free, with no ads, no analytics, and no server of its own.

Note: Vertical taskbars, Windows 10, and jumping to a track from the queue are not supported.

TASKBAR PLAYER is an unofficial app and is not made by, endorsed by, or affiliated with Spotify or Microsoft.

### Product Features

1. Shows current track artwork, title, and artist beside the Windows 11 Start button.
2. Adapts to taskbar height, DPI, and available space (full, compact, or artwork-only mode).
3. Click to open a panel with progress, playback controls, recently played tracks, and settings.
4. Optional Spotify queue and Liked Songs button using your own Client ID and Spotify Premium.
5. Free app with no ads, no analytics, no own server, and no changes to Explorer.

### Search Terms

1. taskbar media player
2. windows 11 now playing
3. taskbar music controls
4. media overlay taskbar
5. spotify taskbar queue
6. currently playing widget
7. compact audio controller

## עברית

### תיאור קצר

נגן מדיה חינמי וקומפקטי לצד כפתור Start בשורת המשימות של Windows 11. מציג את המדיה המתנגנת כעת עם פקדי שליטה בסיסיים, ותור וסימון שירים שאהבתי ב-Spotify כאפשרות.

### תיאור

TASKBAR PLAYER מציג סרגל מדיה קטן וקבוע לצד כפתור Start בשורת המשימות של Windows 11. הסרגל מראה את שם השיר, האמן והעטיפה של כל מדיה המתנגנת דרך נגן שמדווח ל-Windows, כמו Spotify או דפדפן אינטרנט.

• מציג עטיפה, שם, אמן, השהיה/הפעלה והבא ישירות לצד כפתור Start.
• זז יחד עם כפתור Start כשנפתחות אפליקציות, ומתאים את גודלו לגובה השורה ול-DPI.
• עובר בין שלושה מצבים לפי המקום הפנוי: מלא, קומפקטי או עטיפה בלבד. כשאין מקום ליד Start עובר לרווח הפנוי ליד השעון, וכשאין מקום בכלל מוסתר.
• מוסתר יחד עם שורת המשימות במצב הסתרה אוטומטית או מסך מלא.
• לחיצה על הסרגל פותחת חלונית עם עטיפה, התקדמות, הקודם/השהיה/הבא, מה שהתנגן קודם והגדרות.
• חיבור אופציונלי ל-Spotify: שימוש ב-Client ID אישי שנוצר ב-developer.spotify.com (נדרש מנוי Premium) מאפשר להציג את התור ולהוסיף שירים ל״שירים שאהבתי״ עם כפתור +.
• ללא חיבור ל-Spotify, החלונית מציגה את רשימת הפריטים שהתנגנו קודם.
• פועל כחלון שקוף מעל שורת המשימות בלי לגעת ב-Explorer ובלי להזריק קוד.
• מעבר עם העכבר מציג כפתור X לסגירת האפליקציה.
• חינמי, ללא פרסומות, ללא אנליטיקס וללא שרת משלו.

הערה: שורת משימות אנכית, Windows 10 וקפיצה לשיר מתוך התור אינם נתמכים.

TASKBAR PLAYER היא אפליקציה לא רשמית, ואינה מיוצרת על ידי Spotify או Microsoft, אינה מאושרת על ידן ואינה קשורה אליהן.

### תכונות המוצר

1. מציג עטיפה, שם ואמן של המדיה המתנגנת לצד כפתור Start ב-Windows 11.
2. מתאים את עצמו לגובה השורה, ל-DPI ולמקום הפנוי (מלא, קומפקטי או עטיפה בלבד).
3. לחיצה פותחת חלונית עם התקדמות, פקדי שליטה, מה שהתנגן קודם והגדרות.
4. אפשרות לתור וכפתור + ל-Spotify עם Client ID אישי ומנוי Premium.
5. אפליקציה חינמית ללא פרסומות, ללא אנליטיקס, ללא שרת משלה וללא שינוי ב-Explorer.

### מונחי חיפוש

1. נגן לשורת המשימות
2. שליטה במדיה windows 11
3. תצוגת שיר מתנגן
4. סרגל מוזיקה windows
5. תור spotify שורת משימות
6. פקדי שמע קומפקטיים
7. מה מתנגן עכשיו

## runFullTrust Justification (English)

TASKBAR PLAYER uses a classic Win32/WPF desktop window (.NET Framework 4.8) and requires runFullTrust to locate the Windows 11 Start button and taskbar layout via UI Automation, keep a transparent top-level overlay window aligned beside Start without modifying or injecting code into Explorer, read current media state reported to Windows, and optionally open a local loopback port for Spotify Authorization Code + PKCE sign-in.

## Notes for Certification Testers (English)

1. Where the player appears: Launch TASKBAR PLAYER on Windows 11 with a horizontal taskbar. It appears as a small transparent bar beside the Start button (on the side away from the notification area; if there is not enough room beside Start, it moves to the free space beside the clock).
2. How to test without Spotify: A Spotify account is not required. Play any audio or video in a web browser (or any media player that reports to Windows media controls). The bar updates to show the media artwork, title, and artist, along with play/pause and next buttons.
3. How to open the panel: Click the player bar to open the flyout panel upward. It shows artwork, progress, previous/play/pause/next controls, recently played items, and settings.
4. Optional Spotify integration: The Spotify queue and "+" (add to Liked Songs) button are optional and require the user's own Spotify developer Client ID (created at developer.spotify.com) and a Spotify Premium subscription. Without connecting, the app works with any media player reporting to Windows and shows recently played items in the panel.
5. How to exit: Hover the mouse cursor over the player bar to reveal the X button, then click X to exit the app.
