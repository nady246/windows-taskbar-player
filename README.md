# TASKBAR PLAYER

**A small now-playing bar beside the Start button on the Windows 11 taskbar.**

![A 15-second demo of TASKBAR PLAYER](docs/demo.webp)

*A 15-second demo. The player is a real recording of version 1.3.1, and the background is drawn.*

<p dir="rtl"><em>סרטון הדגמה של 15 שניות. הנגן צולם מגרסה 1.3.1 האמיתית, והרקע מצויר.</em></p>

## Links

- **Install:** [TASKBAR PLAYER by Nadav on the Microsoft Store](https://apps.microsoft.com/detail/9NCPX7PPBJ3N) (free, available in Israel)
- **Privacy:** [privacy policy](https://docs.google.com/document/d/1mihb3EFldJvjne3ZcCslE414tyDAt5aqU_ivor05XAo/view)

## What it does

- **Shows what is playing:** cover, title and artist from any app that reports to Windows, such as Spotify or a web browser.
- **Play, pause and next:** right on the taskbar, without opening the music app.
- **Fits in by itself:** it follows the Start button, adapts to the taskbar's height and display scaling, and shrinks when space is short.
- **Stays out of the way:** it hides with the taskbar, in full-screen apps and while the Start menu is open.
- **Opens upward:** click the bar for a panel with progress, previous and next, recently played tracks and settings.
- **Optional Spotify connection:** see the queue and jump to a song in it, add the current song to Liked Songs with the heart, and change Spotify's volume.

The interface is in English and Hebrew.

## Requirements

- Windows 11 with a horizontal taskbar. Windows 10 and vertical taskbars are not supported.
- For the Spotify features only: Spotify Premium and your own Client ID from developer.spotify.com. A short guide in the app helps you set it up. Everything else works without Spotify.

## Privacy in short

- No ads, no analytics and no server of its own. The developer receives no information from the app.
- Without the Spotify setup, the app sends nothing over the network. With it, the app talks only to Spotify.
- Spotify sign-in keys are encrypted by Windows for your user, and the app never sees your Spotify password.

The full details are in the [privacy policy](https://docs.google.com/document/d/1mihb3EFldJvjne3ZcCslE414tyDAt5aqU_ivor05XAo/view).

## Technical details

- **App:** a WPF desktop app on .NET Framework 4.8, packaged as MSIX for the Microsoft Store.
- **Placement:** a transparent window above the taskbar. It reads the taskbar layout through UI Automation, and does not change Explorer or inject code into it.
- **Animation:** the spinning disc is drawn on the graphics card, and falls back to the older method when no suitable card is available.
- **Spotify sign-in:** OAuth with PKCE, completed on the computer itself. The sign-in keys are encrypted with Windows DPAPI.
- **System:** Windows 11 (build 22000 or later).

### Folder layout

- `src/`: the app. `Taskbar/` finds the free place on the taskbar, `Media/` reads what is playing from Windows, `Spotify/` holds the optional Spotify connection, `UI/` holds the bar, the panel and the setup guide, and `Core/` holds settings, layout and start with Windows.
- `tests/`: automatic tests. `tests/live/` holds checks that open real windows on the screen.
- `msix/`: the Store package manifest and logos.
- `store/`: the Store texts and screenshots.
- `docs/`: specification and design.

### Build steps

The build uses the C# compiler that comes with Windows. It also needs the Windows SDK (10.0.26100) and the .NET Framework 4.8.1 Developer Pack.

1. **Build:** `.\build.ps1` creates `out\TaskbarPlayer.exe` and runs its self-test.
2. **Build and test:** `.\build.ps1 -Test` also runs the automatic tests.
3. **Store package:** `.\build_msix.ps1` builds, tests and creates an unsigned MSIX under `releases\<version>\`.
4. **Test install:** `.\install_test.ps1` installs the last package build on this computer. It needs Developer Mode. `-Remove` removes the app.

## Maintenance and liability

**I maintain this project at my own discretion.** There is no commitment to updates, fixes, support or the project's future.

**It is provided as is, and you use it at your own risk.** As far as the law allows, I am not responsible for anything that may happen because of it or in connection with it, including damage, lost data, or problems with your computer or your Spotify account.

## License

- **Personal use, no profit:** you may use, change, remix and share the code under the [Personal Noncommercial License 1.0](LICENSE.md).
- **For profit, or for the benefit of any organization:** only with a separate written agreement with me. When there is revenue, it includes a share for me. See [COMMERCIAL-USE.md](COMMERCIAL-USE.md).

The code is source-available, not open source in the usual sense. Third-party components keep their own licenses. The Store version is subject to the Store's terms.

TASKBAR PLAYER is an unofficial app. It is not made, endorsed or sponsored by Spotify or Microsoft.

---

<div dir="rtl">

## בעברית

**נגן קטן בשורת המשימות של Windows 11, ממש ליד כפתור Start.** הוא מראה מה מתנגן עכשיו בכל אפליקציה שמדווחת ל-Windows, עם השהיה ומעבר לשיר הבא. חיבור ל-Spotify הוא רשות, ומוסיף את התור, כפתור לב וכפתור ווליום. לחיבור נדרשים מנוי Premium ו-Client ID אישי.

- **להתקנה:** [TASKBAR PLAYER by Nadav ב-Microsoft Store](https://apps.microsoft.com/detail/9NCPX7PPBJ3N) (חינם, זמין בישראל)
- **פרטיות:** [מדיניות הפרטיות](https://docs.google.com/document/d/1mihb3EFldJvjne3ZcCslE414tyDAt5aqU_ivor05XAo/view)

### פירוט טכני

- **האפליקציה:** תוכנת WPF על <code dir="ltr">.NET Framework 4.8</code>, ארוזה כ-MSIX ל-Microsoft Store.
- **המיקום:** חלון שקוף מעל שורת המשימות. הוא קורא את מבנה השורה דרך UI Automation, ולא משנה את Explorer או מזריק אליו קוד.
- **האנימציה:** הדיסק המסתובב מצויר בכרטיס המסך, וחוזר לשיטה הישנה כשאין כרטיס מתאים.
- **ההתחברות ל-Spotify:** בשיטת OAuth עם PKCE, שמסתיימת במחשב עצמו. מפתחות ההתחברות מוצפנים באמצעות DPAPI של Windows.
- **המערכת:** Windows 11 (גרסת build 22000 ומעלה), עם שורת משימות אופקית.

### מבנה התיקיות

- **האפליקציה:** <code dir="ltr">src/</code>. בתוכה, <code dir="ltr">Taskbar/</code> מוצא את המקום הפנוי בשורת המשימות, <code dir="ltr">Media/</code> קורא מ-Windows מה מתנגן, <code dir="ltr">Spotify/</code> הוא החיבור ל-Spotify (רשות), <code dir="ltr">UI/</code> כולל את הנגן, את הפאנל ואת מדריך ההגדרה, ו-<code dir="ltr">Core/</code> כולל הגדרות, חישובי מיקום והפעלה עם Windows.
- **בדיקות אוטומטיות:** <code dir="ltr">tests/</code>. ב-<code dir="ltr">tests/live/</code> יש בדיקות שפותחות חלונות אמיתיים על המסך.
- **חבילת החנות:** <code dir="ltr">msix/</code>. המניפסט והלוגואים.
- **עמוד החנות:** <code dir="ltr">store/</code>. הטקסטים וצילומי המסך.
- **אפיון ועיצוב:** <code dir="ltr">docs/</code>

### שלבי הבנייה

הבנייה משתמשת במהדר C#&lrm; שמגיע עם Windows. נדרשים גם Windows SDK (10.0.26100) ו-<code dir="ltr">.NET Framework 4.8.1 Developer Pack</code>.

1. **בנייה:** <code dir="ltr">.&#92;build.ps1</code> יוצר את <code dir="ltr">out&#92;TaskbarPlayer.exe</code> ומריץ את הבדיקה העצמית שלו.
2. **בנייה ובדיקות:** <code dir="ltr">.&#92;build.ps1 -Test</code> מריץ גם את הבדיקות האוטומטיות.
3. **חבילה לחנות:** <code dir="ltr">.&#92;build_msix.ps1</code> בונה, בודק ויוצר MSIX לא חתום בתיקייה <code dir="ltr">releases&#92;&lt;version&gt;&#92;</code>.
4. **התקנת ניסיון:** <code dir="ltr">.&#92;install_test.ps1</code> מתקין במחשב הזה את החבילה האחרונה שנבנתה. נדרש מצב מפתחים. <code dir="ltr">-Remove</code> מסיר את האפליקציה.

### תחזוקה ואחריות

**אני מתחזק את הפרויקט לפי ראות עיניי.** אין התחייבות לעדכונים, לתיקון תקלות, למענה לפניות או להמשך הפרויקט.

**הפרויקט ניתן כמות שהוא, והשימוש בו על אחריותך.** ככל שהחוק מתיר, אני לא אחראי לשום דבר שעלול לקרות בגללו או בקשר אליו, כולל נזק, אובדן מידע או תקלה במחשב או בחשבון ה-Spotify שלך.

### רישיון

- **שימוש אישי ללא רווח:** מותר להשתמש בקוד, לשנות אותו, לבנות עליו ולשתף אותו, לפי [הרישיון לשימוש אישי ולא מסחרי](LICENSE.md).
- **למטרות רווח או לתועלת ארגון כלשהו:** רק בהסכם נפרד בכתב איתי. כשיש הכנסות, ההסכם כולל אחוז מהן עבורי. הפרטים ב[שימוש מסחרי וארגוני](COMMERCIAL-USE.md).

הקוד גלוי, אבל זה לא "קוד פתוח" במובן המקובל. רכיבים של צד שלישי נשארים תחת הרישיונות שלהם.

זו אפליקציה לא רשמית, ש-Spotify ו-Microsoft לא יצרו, לא אישרו ולא נותנות לה חסות.

</div>
