using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace TaskbarPlayer
{
    public enum GuidePage { Welcome, Renew, Start, Step1, Step2, Step3, Existing, Approve, Fix, Done, Extra }

    /// <summary>First-run welcome and step-by-step Spotify setup window. Stays open when focus moves to the browser.</summary>
    public sealed class GuideWindow : Window
    {
        const double GuideWidth = 420;
        const string AppNameText = "My taskbar player";
        const string CreateUrl = "https://developer.spotify.com/dashboard/create";
        const string DashboardListUrl = "https://developer.spotify.com/dashboard";
        const string DashboardUrl = "https://developer.spotify.com/dashboard/";

        readonly App app;
        readonly IntPtr handle;
        readonly StackPanel body = new StackPanel();
        readonly ScrollViewer scroll;
        readonly DispatcherTimer pulse;
        readonly Ellipse[] dots = new Ellipse[3];
        readonly Button langBtn, closeBtn;

        TaskbarState anchor;
        RectI work;
        bool dragging, userMoved, listening, closed;
        GuidePage page;
        bool welcomeAsk, welcomeLive;
        Action onWelcomeDone;

        string activeClientId, failedCopy, retryCheckId, lastWrongHash, checkingId, previousClientId, replacedClientId;
        Func<string> statusMsg, approveError;
        int lastWrongAt;
        bool checking, showPasteBox, approveChecking, retrySavedCheck, startedConnect, appGone;
        TextBox pasteBox;
        CancellationTokenSource checkCts;
        Task<bool> lastConnect;
        int connectGen, pulseStep;

        public IntPtr Handle { get { return handle; } }
        public TaskbarState Anchor { get { return anchor; } }
        public GuidePage Page { get { return page; } }
        public bool IsWelcome { get { return page == GuidePage.Welcome; } }

        public GuideWindow(App app)
        {
            this.app = app;
            Title = "TASKBAR PLAYER"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = true; Topmost = true; Width = GuideWidth; SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.Manual; Left = -32000; Top = -32000;
            FlowDirection = S.He ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            UseLayoutRounding = true; FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 16;
            SetResourceReference(BackgroundProperty, "Bg");

            var header = new Grid { Margin = new Thickness(20, 10, 12, 4) };
            header.SetResourceReference(Panel.BackgroundProperty, "Clear");
            header.ColumnDefinitions.Add(new ColumnDefinition());
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var brand = Ui.Text(12, true, true);
            brand.Text = "TASKBAR PLAYER"; brand.FlowDirection = FlowDirection.LeftToRight;
            brand.HorizontalAlignment = HorizontalAlignment.Left; brand.VerticalAlignment = VerticalAlignment.Center;
            langBtn = new Button
            {
                Style = Ui.Style("Btn"), Content = S.OtherLanguage, FontSize = 13,
                Padding = new Thickness(8, 6, 8, 6), MinHeight = 34, Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand
            };
            langBtn.SetResourceReference(Control.ForegroundProperty, "Fg2");
            AutomationProperties.SetName(langBtn, S.OtherLanguage);
            langBtn.Click += delegate { app.SwitchGuideLanguage(); };
            closeBtn = Ui.Icon(Ui.Close, S.Close, 34, 34, delegate { Close(); });
            header.Children.Add(brand); Grid.SetColumn(langBtn, 1); header.Children.Add(langBtn); Grid.SetColumn(closeBtn, 2); header.Children.Add(closeBtn);
            header.MouseLeftButtonDown += HeaderMouseDown;

            body.Margin = new Thickness(20, 4, 20, 20);
            scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = body };

            var root = new DockPanel();
            DockPanel.SetDock(header, Dock.Top); root.Children.Add(header); root.Children.Add(scroll);
            Content = root;

            handle = new WindowInteropHelper(this).EnsureHandle();
            HwndSource src = HwndSource.FromHwnd(handle); if (src != null) src.AddHook(WndProc);
            int round = 2; Native.DwmSetWindowAttribute(handle, 33, ref round, 4);

            pulse = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(360) };
            pulse.Tick += delegate { pulseStep = (pulseStep + 1) % 3; UpdatePulse(); };

            PreviewKeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { e.Handled = true; if (page == GuidePage.Welcome) Close(); }
            };
        }

        void HeaderMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            RectI before, after;
            Native.GetWindowRect(handle, out before);
            dragging = true;
            try { DragMove(); }
            catch (InvalidOperationException) { }
            finally { dragging = false; }
            Native.GetWindowRect(handle, out after);
            if (!after.Same(before)) { userMoved = true; UpdateMaxHeight(Work(handle), DpiScale(handle)); }
        }

        public void LanguageChanged()
        {
            FlowDirection = S.He ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            langBtn.Content = S.OtherLanguage;
            AutomationProperties.SetName(langBtn, S.OtherLanguage);
            Ui.Name(closeBtn, S.Close);
            Render();
        }

        public void OpenWelcome(TaskbarState state, bool askStartup, Action onDone)
        {
            welcomeLive = true; onWelcomeDone = onDone; appGone = false;
            ShowWelcome(askStartup);
            OpenAt(state);
        }

        public void OpenSpotify(TaskbarState state, string savedId) { OpenSpotify(state, savedId, savedId); }

        public void OpenSpotify(TaskbarState state, string savedId, string previousId)
        {
            welcomeLive = false; onWelcomeDone = null; appGone = false;
            previousClientId = SpotifyClient.ClientIdIn(previousId); replacedClientId = null;
            if (string.IsNullOrEmpty(savedId))
            {
                ShowPage(GuidePage.Start);
                OpenAt(state);
                return;
            }
            activeClientId = savedId;
            approveChecking = true; approveError = null; retrySavedCheck = false;
            ShowPage(GuidePage.Approve);
            OpenAt(state);
            var ignored = CheckSavedAndConnectAsync(savedId);
        }

        public void OpenRenew(TaskbarState state)
        {
            welcomeLive = false; onWelcomeDone = null; appGone = false;
            previousClientId = SpotifyClient.ClientIdIn(app.Settings.SpotifyPreviousId) ?? SpotifyClient.ClientIdIn(app.Settings.SpotifyClientId); replacedClientId = null;
            ShowPage(GuidePage.Renew);
            OpenAt(state, false);
        }

        public void OpenExtra(TaskbarState state)
        {
            welcomeLive = false; onWelcomeDone = null; appGone = false;
            previousClientId = null; replacedClientId = null;
            ShowPage(GuidePage.Extra);
            OpenAt(state);
        }

        public void OpenAt(TaskbarState state) { OpenAt(state, true); }

        public void OpenAt(TaskbarState state, bool activate)
        {
            anchor = state;
            work = state == null ? new RectI() : Work(state.Taskbar);
            double scale = state != null && state.Scale > 0 ? state.Scale : 1.0;
            UpdateMaxHeight(work, scale);
            if (state != null && !userMoved)
            {
                RectI r = state.Placement.Mode == BarMode.Hidden ? work : state.Placement.Rect;
                // onto the right monitor first, so that sizes are measured with its DPI
                Native.SetWindowPos(handle, Native.TOPMOST, r.Left, r.Top - 10, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            UpdateLayout();
            if (!IsVisible) { ShowActivated = activate; Show(); }
            UpdateLayout();
            if (activate)
            {
                Activate();
                Native.SetForegroundWindow(handle);
            }
            if (checking || (page == GuidePage.Approve && approveError == null)) pulse.Start();
        }

        public void Reanchor(TaskbarState state)
        {
            if (closed || dragging || state == null || state.Placement == null) return;
            RectI newWork = Work(state.Taskbar);
            bool same = anchor != null && anchor.Taskbar == state.Taskbar && work.Same(newWork)
                && anchor.Scale == state.Scale
                && anchor.Placement.Mode == state.Placement.Mode
                && anchor.Placement.OpensUp == state.Placement.OpensUp
                && anchor.Placement.Rect.Same(state.Placement.Rect);

            if (userMoved)
            {
                RectI me;
                if (!IsVisible || Native.IsIconic(handle) || (Native.GetWindowRect(handle, out me) && OnAnyWorkArea(me)))
                {
                    if (!same) { anchor = state; work = newWork; }
                    UpdateMaxHeight(Work(handle), DpiScale(handle));
                    return;
                }
                userMoved = false;
                same = false;
            }
            if (same) return;

            anchor = state;
            work = newWork;
            double scale = state.Scale > 0 ? state.Scale : 1.0;
            UpdateMaxHeight(work, scale);
            if (!IsVisible || Native.IsIconic(handle)) return;
            RectI cur; Native.GetWindowRect(handle, out cur);
            RectI r = work.IsEmpty ? state.Placement.Rect : Layout.Panel(work, state.Placement.Rect, state.Placement.Mode == BarMode.Hidden, state.Placement.OpensUp, scale, cur.Width, cur.Height);
            Native.SetWindowPos(handle, IntPtr.Zero, r.Left, r.Top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        }

        static bool OnAnyWorkArea(RectI r)
        {
            if (r.IsEmpty) return false;
            bool on = false;
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr mon, IntPtr hdc, ref RectI clip, IntPtr data)
            {
                var mi = new Native.MONITORINFO { cbSize = 40 };
                if (Native.GetMonitorInfo(mon, ref mi))
                {
                    RectI w = mi.rcWork;
                    if (r.Left < w.Right && r.Right > w.Left && r.Top < w.Bottom && r.Bottom > w.Top) { on = true; return false; }
                }
                return true;
            }, IntPtr.Zero);
            return on;
        }

        void UpdateMaxHeight(RectI w, double scale)
        {
            if (scale <= 0) scale = 1.0;
            int gap = (int)Math.Round(12 * scale);
            MaxHeight = w.IsEmpty ? double.PositiveInfinity : Math.Max(1, (w.Height - 2 * gap) / scale);
        }

        static RectI Work(IntPtr hwnd)
        {
            var mi = new Native.MONITORINFO { cbSize = 40 };
            Native.GetMonitorInfo(Native.MonitorFromWindow(hwnd, 2), ref mi);
            return mi.rcWork;
        }

        static double DpiScale(IntPtr hwnd)
        {
            uint dpi = Native.GetDpiForWindow(hwnd);
            return (dpi == 0 ? 96 : dpi) / 96.0;
        }

        // keep the window inside work on opening; after the user drags it, never pull it back, only keep growth on screen
        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_CLIPBOARDUPDATE && listening)
                Dispatcher.BeginInvoke(new Action(OnClipboardUpdate));
            if (msg == Native.WM_WINDOWPOSCHANGING && !dragging)
            {
                var wp = (Native.WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(Native.WINDOWPOS));
                int w = wp.cx, h = wp.cy;
                RectI me; Native.GetWindowRect(handle, out me);
                if ((wp.flags & Native.SWP_NOSIZE) != 0) { w = me.Width; h = me.Height; }
                if (!userMoved)
                {
                    if (anchor != null && !work.IsEmpty)
                    {
                        RectI r = Layout.Panel(work, anchor.Placement.Rect, anchor.Placement.Mode == BarMode.Hidden, anchor.Placement.OpensUp, anchor.Scale, w, h);
                        wp.x = r.Left; wp.y = r.Top; wp.flags &= ~Native.SWP_NOMOVE;
                        Marshal.StructureToPtr(wp, lParam, false);
                    }
                }
                else if ((wp.flags & Native.SWP_NOSIZE) == 0 && w > 0 && h > 0)
                {
                    RectI cur = Work(handle);
                    if (!cur.IsEmpty)
                    {
                        int ox = (wp.flags & Native.SWP_NOMOVE) != 0 ? me.Left : wp.x;
                        int oy = (wp.flags & Native.SWP_NOMOVE) != 0 ? me.Top : wp.y;
                        int nx = Math.Max(cur.Left, Math.Min(ox, cur.Right - w));
                        int ny = Math.Max(cur.Top, Math.Min(oy, cur.Bottom - h));
                        if (nx != ox || ny != oy)
                        {
                            wp.x = nx; wp.y = ny; wp.flags &= ~Native.SWP_NOMOVE;
                            Marshal.StructureToPtr(wp, lParam, false);
                        }
                    }
                }
            }
            return IntPtr.Zero;
        }

        protected override void OnClosed(EventArgs e)
        {
            closed = true;
            pulse.Stop();
            SetListening(false);
            CancelCheck();
            if (pasteBox != null) { pasteBox.Clear(); pasteBox = null; }
            if (startedConnect && app.Spotify.Connecting) app.Spotify.CancelConnect();
            FinishWelcome();
            base.OnClosed(e);
        }

        void FinishWelcome()
        {
            if (!welcomeLive) return;
            welcomeLive = false;
            Action a = onWelcomeDone; onWelcomeDone = null;
            if (a != null) a();
        }

        void SetListening(bool on)
        {
            if (on == listening) return;
            if (on) listening = Native.AddClipboardFormatListener(handle);
            else { Native.RemoveClipboardFormatListener(handle); listening = false; }
        }

        void CancelCheck()
        {
            if (checkCts != null) { checkCts.Cancel(); checkCts.Dispose(); checkCts = null; }
            checking = false; checkingId = null;
        }

        // ---- rendering (pure UI, safe for self-test without displaying the window) ----

        public void ShowWelcome(bool askStartup)
        {
            welcomeAsk = askStartup;
            page = GuidePage.Welcome;
            Render();
        }

        public void ShowPage(GuidePage p)
        {
            page = p;
            Render();
        }

        void Render()
        {
            pulse.Stop();
            body.Children.Clear();
            scroll.ScrollToTop();
            TextBox focusBox = null;

            switch (page)
            {
                case GuidePage.Welcome: BuildWelcome(); break;
                case GuidePage.Renew: BuildRenew(); break;
                case GuidePage.Start: BuildStart(); break;
                case GuidePage.Step1: BuildStep1(); break;
                case GuidePage.Step2: BuildStep2(); break;
                case GuidePage.Step3: focusBox = BuildStep3(); break;
                case GuidePage.Existing: focusBox = BuildExisting(); break;
                case GuidePage.Approve: BuildApprove(); break;
                case GuidePage.Fix: BuildFix(); break;
                case GuidePage.Done: BuildDone(); break;
                case GuidePage.Extra: BuildExtra(); break;
            }
            if (focusBox != null && IsVisible) Dispatcher.BeginInvoke(new Action(delegate { focusBox.Focus(); }), DispatcherPriority.Input);
        }

        void BuildWelcome()
        {
            body.Children.Add(TitleText(S.WelcomeTitle));
            body.Children.Add(BodyText(S.WelcomeBody, false));
            if (welcomeAsk)
            {
                body.Children.Add(BodyText(S.WelcomeAsk, false));
                body.Children.Add(PrimaryBtn(S.Yes, delegate { var t = AutoStart.SetAsync(true); FinishWelcome(); Close(); }));
                body.Children.Add(SecondaryBtn(S.NotNow, delegate { FinishWelcome(); Close(); }));
            }
            else
            {
                body.Children.Add(PrimaryBtn(S.GotIt, delegate { FinishWelcome(); Close(); }));
            }
        }

        void BuildRenew()
        {
            body.Children.Add(TitleText(S.RenewTitle));
            body.Children.Add(BodyText(S.RenewBody, false));
            body.Children.Add(PrimaryBtn(S.RenewGo, GoRenew));
            body.Children.Add(SecondaryBtn(S.NotNow, delegate { Close(); }));
        }

        void BuildStart()
        {
            body.Children.Add(TitleText(S.Connect));
            if (appGone) body.Children.Add(AlertBox(S.AppGone));

            // biggest text on the page
            var noticeText = Ui.Text(24, true, false);
            noticeText.Text = S.PremiumOnly; noticeText.FontWeight = FontWeights.Bold;
            noticeText.TextWrapping = TextWrapping.Wrap; noticeText.TextTrimming = TextTrimming.None;
            var noticeBox = new Border
            {
                CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(2),
                Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 2, 0, 14), Child = noticeText
            };
            noticeBox.SetResourceReference(Border.BackgroundProperty, "Card");
            noticeBox.SetResourceReference(Border.BorderBrushProperty, "Fg");
            body.Children.Add(noticeBox);

            body.Children.Add(BodyText(S.StartBody, false));
            body.Children.Add(PrimaryBtn(S.StartGo, GoFromStart));
            var have = LinkBtn(S.HaveApp, GoExisting); have.Margin = new Thickness(0, 8, 0, 0);
            body.Children.Add(have);
            var policy = SmallText(S.PolicyNote); policy.Margin = new Thickness(0, 10, 0, 0);
            body.Children.Add(policy);
        }

        void BuildStep1()
        {
            body.Children.Add(StepHeader(1, S.Step1Title));
            if (failedCopy == null) body.Children.Add(BodyText(S.Copied4You, true));
            body.Children.Add(NumberedLine(1, S.Step1Line1));
            body.Children.Add(NumberedLine(2, S.Step1Line2));
            body.Children.Add(DrawingStep1());
            AddManualCopyIfNeeded();
            if (checking) body.Children.Add(WaitingRow(S.Checking));
            body.Children.Add(SmallText(S.Step1Login));
            body.Children.Add(PrimaryBtn(S.DoneNext, GoStep2));
            var links = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            links.Children.Add(LinkBtn(S.OpenAgain, delegate { App.OpenUrl(CreateUrl); }));
            links.Children.Add(CopyAgainLink(AppNameText));
            body.Children.Add(links);
        }

        void BuildStep2()
        {
            body.Children.Add(StepHeader(2, S.Step2Title));
            if (failedCopy == null) body.Children.Add(BodyText(S.Copied4You, true));
            body.Children.Add(NumberedLine(1, S.Step2Line1));
            body.Children.Add(NumberedLine(2, S.Step2Line2));
            body.Children.Add(NumberedLine(3, S.Step2Line3));
            body.Children.Add(NumberedLine(4, S.Step2Line4));
            body.Children.Add(DrawingStep2());
            AddManualCopyIfNeeded();
            if (checking) body.Children.Add(WaitingRow(S.Checking));
            body.Children.Add(PrimaryBtn(S.DoneNext, GoStep3));
            var links = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            links.Children.Add(CopyAgainLink(SpotifyClient.RedirectUri));
            links.Children.Add(LinkBtn(S.Back, GoStep1));
            body.Children.Add(links);
        }

        TextBox BuildStep3()
        {
            body.Children.Add(StepHeader(3, S.Step3Title));
            body.Children.Add(BodyText(S.Step3Line1, false));
            return BuildIdCapture(DashboardUrl, GoStep2);
        }

        TextBox BuildExisting()
        {
            body.Children.Add(TitleText(S.ExistingTitle));
            body.Children.Add(NumberedLine(1, S.ExistingLine1));
            body.Children.Add(NumberedLine(2, S.Step3Line1));
            return BuildIdCapture(DashboardListUrl, GoStart);
        }

        TextBox BuildIdCapture(string openUrl, Action onBack)
        {
            body.Children.Add(BodyText(S.Step3Body, true));
            body.Children.Add(DrawingStep3());

            if (checking) body.Children.Add(WaitingRow(S.Checking));
            else if (statusMsg != null)
            {
                body.Children.Add(AlertBox(statusMsg()));
                if (!string.IsNullOrEmpty(retryCheckId))
                {
                    string id = retryCheckId;
                    body.Children.Add(PrimaryBtn(S.TryAgain, delegate { var t = VerifyCandidateAsync(id, false); }));
                }
            }

            TextBox box = null;
            if (showPasteBox)
            {
                if (pasteBox == null)
                {
                    pasteBox = new TextBox
                    {
                        MaxLength = 256, FontSize = 15, Padding = new Thickness(10, 8, 10, 8), MinHeight = 40,
                        FlowDirection = FlowDirection.LeftToRight, BorderThickness = new Thickness(1.5),
                        Margin = new Thickness(0, 10, 0, 0)
                    };
                    pasteBox.SetResourceReference(Control.BackgroundProperty, "Card");
                    pasteBox.SetResourceReference(Control.ForegroundProperty, "Fg");
                    pasteBox.SetResourceReference(Control.BorderBrushProperty, "Fg");
                    pasteBox.SetResourceReference(TextBoxBase.CaretBrushProperty, "Fg");
                    AutomationProperties.SetName(pasteBox, "Client ID");
                    pasteBox.TextChanged += delegate
                    {
                        string id = SpotifyClient.ClientIdIn(pasteBox.Text);
                        if (id != null) { var t = VerifyCandidateAsync(id, false); }
                    };
                }
                body.Children.Add(pasteBox);
                box = pasteBox;
            }

            var links = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            links.Children.Add(LinkBtn(S.OpenAgain, delegate { App.OpenUrl(openUrl); }));
            links.Children.Add(LinkBtn(S.Back, onBack));
            if (!showPasteBox) links.Children.Add(LinkBtn(S.PasteLink, delegate { showPasteBox = true; Render(); }));
            body.Children.Add(links);
            return box;
        }

        void BuildApprove()
        {
            body.Children.Add(TitleText(S.ApproveTitle));
            if (approveChecking)
            {
                body.Children.Add(WaitingRow(S.Checking));
                return;
            }
            if (approveError != null)
            {
                body.Children.Add(AlertBox(approveError()));
                body.Children.Add(PrimaryBtn(S.TryAgain, delegate
                {
                    if (retrySavedCheck) { var t = CheckSavedAndConnectAsync(activeClientId); }
                    else { var t = StartConnectAsync(activeClientId); }
                }));
                if (!retrySavedCheck && !string.IsNullOrEmpty(activeClientId))
                {
                    var links = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                    links.Children.Add(LinkBtn(S.BrowserError, GoFix));
                    body.Children.Add(links);
                }
                return;
            }

            body.Children.Add(BodyText(S.ApproveBody, false));
            body.Children.Add(WaitingRow(null));
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            row.Children.Add(LinkBtn(S.OpenAgain, delegate
            {
                if (!string.IsNullOrEmpty(app.Spotify.AuthorizeUrl)) App.OpenUrl(app.Spotify.AuthorizeUrl);
                else if (!string.IsNullOrEmpty(activeClientId)) { var t = StartConnectAsync(activeClientId); }
            }));
            row.Children.Add(LinkBtn(S.BrowserError, GoFix));
            body.Children.Add(row);
        }

        void BuildFix()
        {
            body.Children.Add(TitleText(S.FixTitle));
            body.Children.Add(NumberedLine(1, S.FixLine1));
            body.Children.Add(NumberedLine(2, S.Step2Line1));
            body.Children.Add(NumberedLine(3, S.Step2Line2));
            body.Children.Add(NumberedLine(4, S.Step2Line4));
            AddManualCopyIfNeeded();
            body.Children.Add(PrimaryBtn(S.FixDone, delegate { var t = StartConnectAsync(activeClientId); }));
            var links = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            if (!string.IsNullOrEmpty(activeClientId))
                links.Children.Add(LinkBtn(S.OpenAgain, delegate { App.OpenUrl(DashboardUrl + activeClientId); }));
            links.Children.Add(CopyAgainLink(SpotifyClient.RedirectUri));
            body.Children.Add(links);
        }

        void BuildDone()
        {
            body.Children.Add(TitleText(S.DoneTitle));
            body.Children.Add(BodyText(S.DoneBody, false));
            body.Children.Add(PrimaryBtn(S.Finish, delegate { Close(); }));
        }

        void BuildExtra()
        {
            body.Children.Add(TitleText(S.ExtraTitle));
            string cur = (app.Settings.SpotifyClientId ?? "").Trim();
            if (cur.Length >= 4) body.Children.Add(AlertBox(S.ExtraKeep(cur.Substring(cur.Length - 4))));
            body.Children.Add(NumberedLine(1, S.ExtraLine1));
            body.Children.Add(NumberedLine(2, S.ExtraLine2));
            body.Children.Add(NumberedLine(3, S.ExtraLine3));
            body.Children.Add(SmallText(S.ExtraOther));
            string url = string.IsNullOrEmpty(replacedClientId) ? DashboardListUrl : DashboardUrl + replacedClientId;
            body.Children.Add(PrimaryBtn(S.ExtraOpen, delegate { App.OpenUrl(url); }));
            body.Children.Add(SecondaryBtn(S.Finish, delegate { Close(); }));
        }

        // ---- flow transitions ----

        void GoRenew()
        {
            string saved = SpotifyClient.ClientIdIn(app.Settings.SpotifyClientId);
            if (string.IsNullOrEmpty(saved)) { ShowPage(GuidePage.Start); return; }
            activeClientId = saved;
            var ignored = CheckSavedAndConnectAsync(saved);
        }

        void GoStart()
        {
            CancelCheck();
            SetListening(false);
            statusMsg = null; retryCheckId = null;
            ShowPage(GuidePage.Start);
        }

        void GoExisting()
        {
            CancelCheck();
            failedCopy = null; statusMsg = null; retryCheckId = null; lastWrongHash = null; showPasteBox = false;
            if (pasteBox != null) { pasteBox.Clear(); pasteBox = null; }
            App.OpenUrl(DashboardListUrl);
            ShowPage(GuidePage.Existing);
            SetListening(true);
        }

        void GoFromStart()
        {
            CancelCheck();
            SetListening(false);
            failedCopy = TryCopy(AppNameText) ? null : AppNameText;
            statusMsg = null; retryCheckId = null; showPasteBox = false;
            if (pasteBox != null) { pasteBox.Clear(); pasteBox = null; }
            App.OpenUrl(CreateUrl);
            ShowPage(GuidePage.Step1);
        }

        void GoStep1()
        {
            CancelCheck();
            SetListening(false);
            failedCopy = TryCopy(AppNameText) ? null : AppNameText;
            ShowPage(GuidePage.Step1);
        }

        void GoStep2()
        {
            failedCopy = TryCopy(SpotifyClient.RedirectUri) ? null : SpotifyClient.RedirectUri;
            statusMsg = null; retryCheckId = null;
            ShowPage(GuidePage.Step2);
            SetListening(true);
        }

        void GoStep3()
        {
            failedCopy = null; statusMsg = null; retryCheckId = null; lastWrongHash = null;      // asked for, so checked even right after a refusal
            ShowPage(GuidePage.Step3);
            SetListening(true);
            OnClipboardUpdate();
        }

        void GoFix()
        {
            connectGen++;
            if (startedConnect && app.Spotify.Connecting) app.Spotify.CancelConnect();
            failedCopy = TryCopy(SpotifyClient.RedirectUri) ? null : SpotifyClient.RedirectUri;
            if (!string.IsNullOrEmpty(activeClientId)) App.OpenUrl(DashboardUrl + activeClientId);
            ShowPage(GuidePage.Fix);
        }

        bool ListensForId() { return page == GuidePage.Step2 || page == GuidePage.Step3 || page == GuidePage.Existing; }

        async void OnClipboardUpdate()
        {
            if (closed || !ListensForId()) return;
            string text = await ReadClipboardAsync();
            if (closed || !ListensForId()) return;
            string id = SpotifyClient.ClientIdIn(text);
            if (id == null) return;
            await VerifyCandidateAsync(id, true);
        }

        async Task VerifyCandidateAsync(string id, bool fromClipboard)
        {
            if (closed || string.IsNullOrEmpty(id)) return;
            if (checking && string.Equals(id, checkingId, StringComparison.OrdinalIgnoreCase)) return;
            string hash = Hash(id);
            if (fromClipboard && hash == lastWrongHash && (uint)unchecked(Environment.TickCount - lastWrongAt) < 3000) return;

            CancelCheck();
            checking = true; checkingId = id; statusMsg = null; retryCheckId = null;
            var cts = checkCts = new CancellationTokenSource();
            Render();

            bool valid = false, cancelled = false;
            SpotifyException err = null;
            try { valid = await app.Spotify.CheckClientAsync(id, cts.Token); }
            catch (SpotifyException e)
            {
                if (e.Error == SpotifyError.Cancelled || checkCts != cts) cancelled = true;
                else err = e;
            }
            catch (Exception) { err = new SpotifyException(SpotifyError.Unknown); }

            if (closed || cancelled || checkCts != cts) return;
            checking = false; checkingId = null;
            if (!ListensForId()) return;

            if (err != null)
            {
                if (page == GuidePage.Step2) { Render(); return; }
                retryCheckId = id;
                SpotifyException captured = err;
                statusMsg = delegate { return S.Error(captured); };
                ShowPage(page);
                return;
            }
            if (!valid)
            {
                lastWrongHash = hash; lastWrongAt = Environment.TickCount;
                if (page == GuidePage.Step2) { Render(); return; }
                statusMsg = delegate { return S.WrongId; };
                retryCheckId = null;
                ShowPage(page);
                return;
            }

            lastWrongHash = null; statusMsg = null; retryCheckId = null;
            activeClientId = id;
            string old = SpotifyClient.ClientIdIn(app.Settings.SpotifyClientId), before = SpotifyClient.ClientIdIn(app.Settings.SpotifyPreviousId);
            if (old != null && !Same(old, id) && (before == null || Same(before, id))) app.Settings.SpotifyPreviousId = previousClientId = old;
            app.Settings.SpotifyClientId = id; app.Settings.Save();
            await StartConnectAsync(id);
        }

        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        async Task CheckSavedAndConnectAsync(string savedId)
        {
            CancelCheck();
            approveChecking = true; approveError = null; retrySavedCheck = false;
            var cts = checkCts = new CancellationTokenSource();
            ShowPage(GuidePage.Approve);

            bool valid = false, networkError = false, cancelled = false;
            try { valid = await app.Spotify.CheckClientAsync(savedId, cts.Token); }
            catch (SpotifyException e)
            {
                if (e.Error == SpotifyError.Cancelled || checkCts != cts) cancelled = true;
                else if (e.Error == SpotifyError.Network) networkError = true;
                else valid = true;          // unexpected answer: let the real sign-in decide
            }
            catch (Exception) { valid = true; }

            if (closed || cancelled || checkCts != cts) return;
            approveChecking = false;

            if (networkError)
            {
                retrySavedCheck = true;
                approveError = delegate { return S.Error(new SpotifyException(SpotifyError.Network)); };
                ShowPage(GuidePage.Approve);
                return;
            }
            if (!valid)
            {
                activeClientId = null; previousClientId = SpotifyClient.ClientIdIn(app.Settings.SpotifyPreviousId);
                if (Same(app.Spotify.ConnectedId, savedId)) app.Spotify.Disconnect();       // its keys can never work again
                app.Settings.SpotifyClientId = null; app.Settings.Save();
                appGone = true;
                ShowPage(GuidePage.Start);
                return;
            }
            await StartConnectAsync(savedId);
        }

        async Task StartConnectAsync(string id)
        {
            if (closed || string.IsNullOrEmpty(id)) return;
            activeClientId = id;
            approveChecking = false; approveError = null; retrySavedCheck = false;
            int gen = ++connectGen;
            SetListening(false);
            ShowPage(GuidePage.Approve);

            if (lastConnect != null && !lastConnect.IsCompleted)
            {
                app.Spotify.CancelConnect();
                await lastConnect;
                if (closed || gen != connectGen) return;
            }

            startedConnect = true;
            lastConnect = app.Spotify.SignInAsync(id);
            bool ok = await lastConnect;
            if (closed || gen != connectGen) return;
            startedConnect = false;

            if (ok)
            {
                SetListening(false);
                if (pasteBox != null) { pasteBox.Clear(); pasteBox = null; }
                if (app.Settings.SpotifyLater || app.Settings.SpotifyPreviousId != null) { app.Settings.SpotifyLater = false; app.Settings.SpotifyPreviousId = null; app.Settings.Save(); }
                string oldId = previousClientId;
                bool extra = false;
                if (!string.IsNullOrEmpty(oldId) && !string.Equals(oldId, id, StringComparison.OrdinalIgnoreCase))
                {
                    CancelCheck();
                    var cts = checkCts = new CancellationTokenSource();
                    try { extra = await app.Spotify.CheckClientAsync(oldId, cts.Token); }
                    catch (Exception) { extra = false; }
                    if (closed || gen != connectGen) return;
                }
                if (extra)
                {
                    replacedClientId = oldId;
                    var ignoredExtra = app.Spotify.RefreshAsync();
                    ShowPage(GuidePage.Extra);
                    return;
                }
                if (app.Media.Current != null && app.Media.Current.IsSpotify)
                {
                    TaskbarState target = anchor;
                    Close();
                    app.OpenQueue(target);
                    return;
                }
                var ignored = app.Spotify.RefreshAsync();
                ShowPage(GuidePage.Done);
                return;
            }

            approveError = delegate { return S.ApproveFailed; };
            ShowPage(GuidePage.Approve);
        }

        // ---- clipboard helpers (retry on lock; never log or persist clipboard text) ----

        static bool TryCopy(string text)
        {
            for (int i = 0; i < 5; i++)
            {
                try { Clipboard.SetText(text); return true; }
                catch (Exception) { Thread.Sleep(40); }
            }
            return false;
        }

        static async Task<string> ReadClipboardAsync()
        {
            for (int i = 0; i < 5; i++)
            {
                try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; }
                catch (Exception) { }
                await Task.Delay(40);
            }
            return null;
        }

        static string Hash(string s)
        {
            using (var sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(s)));
        }

        // ---- UI builders ----

        void AddManualCopyIfNeeded()
        {
            if (string.IsNullOrEmpty(failedCopy)) return;
            body.Children.Add(SmallText(S.CopyManual));
            var box = new TextBox
            {
                Text = failedCopy, IsReadOnly = true, FontSize = 14, Padding = new Thickness(8, 6, 8, 6),
                FlowDirection = FlowDirection.LeftToRight, BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 10)
            };
            box.SetResourceReference(Control.BackgroundProperty, "Card");
            box.SetResourceReference(Control.ForegroundProperty, "Fg");
            box.SetResourceReference(Control.BorderBrushProperty, "Line");
            AutomationProperties.SetName(box, S.CopyManual);
            box.GotKeyboardFocus += delegate { box.SelectAll(); };
            box.PreviewMouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e)
            {
                if (!box.IsKeyboardFocusWithin) { e.Handled = true; box.Focus(); }
            };
            body.Children.Add(box);
        }

        Button CopyAgainLink(string text)
        {
            Button btn = null;
            btn = LinkBtn(S.CopyAgain, delegate
            {
                if (TryCopy(text))
                {
                    failedCopy = null;
                    var tb = btn.Content as TextBlock;
                    if (tb != null) tb.Text = S.Copied;
                    AutomationProperties.SetName(btn, S.Copied);
                }
                else
                {
                    failedCopy = text;
                    Render();
                }
            });
            return btn;
        }

        UIElement StepHeader(int step, string title)
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            for (int i = 1; i <= 3; i++)
            {
                var dot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 6, 0) };
                dot.SetResourceReference(Shape.FillProperty, i <= step ? "Fg" : "Line");
                row.Children.Add(dot);
            }
            stack.Children.Add(row);
            var t = TitleText(title); t.Margin = new Thickness(0);
            stack.Children.Add(t);
            return stack;
        }

        UIElement NumberedLine(int num, string text)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var badge = Badge(num.ToString());
            badge.VerticalAlignment = VerticalAlignment.Top;
            badge.Margin = new Thickness(0, 2, 10, 0);
            var tb = BodyText(text, false); tb.Margin = new Thickness(0);
            g.Children.Add(badge); Grid.SetColumn(tb, 1); g.Children.Add(tb);
            return g;
        }

        UIElement WaitingRow(string label)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 10) };
            for (int i = 0; i < 3; i++)
            {
                var d = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                d.SetResourceReference(Shape.FillProperty, "Fg");
                dots[i] = d; row.Children.Add(d);
            }
            if (!string.IsNullOrEmpty(label))
            {
                var t = BodyText(label, true); t.Margin = new Thickness(4, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(t);
            }
            UpdatePulse();
            if (IsVisible) pulse.Start();
            return row;
        }

        void UpdatePulse()
        {
            for (int i = 0; i < 3; i++)
                if (dots[i] != null) dots[i].Opacity = i == pulseStep ? 1.0 : 0.28;
        }

        static UIElement AlertBox(string text)
        {
            var tb = BodyText(text, false); tb.Margin = new Thickness(0);
            var b = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1.5), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 4, 0, 10), Child = tb };
            b.SetResourceReference(Border.BackgroundProperty, "Card");
            b.SetResourceReference(Border.BorderBrushProperty, "Fg");
            return b;
        }

        static TextBlock TitleText(string text)
        {
            var t = Ui.Text(22, true, false); t.Text = text; t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None;
            t.Margin = new Thickness(0, 0, 0, 12); return t;
        }

        static TextBlock BodyText(string text, bool secondary)
        {
            var t = Ui.Text(16, false, secondary); t.Text = text; t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None;
            t.LineHeight = 23; t.Margin = new Thickness(0, 0, 0, 12); return t;
        }

        static TextBlock SmallText(string text)
        {
            var t = Ui.Text(13, false, true); t.Text = text; t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None;
            t.LineHeight = 19; t.Margin = new Thickness(0, 4, 0, 8); return t;
        }

        static Button PrimaryBtn(string text, Action click)
        {
            var b = new Button
            {
                Style = Ui.Style("Main"), Content = text, FontSize = 16, FontWeight = FontWeights.SemiBold,
                MinHeight = 44, Padding = new Thickness(16, 10, 16, 10),
                HorizontalAlignment = HorizontalAlignment.Stretch, IsDefault = true, Margin = new Thickness(0, 8, 0, 0)
            };
            AutomationProperties.SetName(b, text);
            b.Click += delegate { click(); };
            return b;
        }

        static Button SecondaryBtn(string text, Action click)
        {
            var b = new Button
            {
                Style = Ui.Style("Btn"), Content = text, FontSize = 16,
                MinHeight = 44, Padding = new Thickness(16, 10, 16, 10),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0)
            };
            b.SetResourceReference(Control.BackgroundProperty, "Hover");
            AutomationProperties.SetName(b, text);
            b.Click += delegate { click(); };
            return b;
        }

        static Button LinkBtn(string text, Action click)
        {
            var tb = Ui.Text(14, false, true); tb.Text = text; tb.TextDecorations = TextDecorations.Underline;
            tb.TextWrapping = TextWrapping.Wrap; tb.TextTrimming = TextTrimming.None;
            var b = new Button
            {
                Style = Ui.Style("Btn"), Content = tb, Padding = new Thickness(6, 6, 6, 6),
                HorizontalAlignment = HorizontalAlignment.Left, Cursor = Cursors.Hand, Margin = new Thickness(0, 2, 12, 0)
            };
            AutomationProperties.SetName(b, text);
            b.Click += delegate { click(); };
            return b;
        }

        // ---- simple theme-aware drawings of the Spotify form (always LTR, matching the website) ----

        static Border MockCard(UIElement child)
        {
            var b = new Border
            {
                FlowDirection = FlowDirection.LeftToRight, CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1), Padding = new Thickness(12), Margin = new Thickness(0, 4, 0, 12), Child = child
            };
            b.SetResourceReference(Border.BackgroundProperty, "Card");
            b.SetResourceReference(Border.BorderBrushProperty, "Line");
            return b;
        }

        static Border Badge(string num)
        {
            var t = Ui.Text(11, true, false); t.Text = num; t.TextTrimming = TextTrimming.None;
            t.SetResourceReference(TextBlock.ForegroundProperty, "Bg");
            t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center;
            var b = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Child = t };
            b.SetResourceReference(Border.BackgroundProperty, "Fg");
            return b;
        }

        static UIElement MockField(string label, string hint, string num, double height)
        {
            var s = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            var l = Ui.Text(11, true, false); l.Text = label; l.Margin = new Thickness(0, 0, 0, 3); s.Children.Add(l);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var h = Ui.Text(11, false, true); h.Text = hint; h.VerticalAlignment = VerticalAlignment.Center; h.Margin = new Thickness(8, 0, 6, 0);
            g.Children.Add(h);
            var badge = Badge(num); badge.Margin = new Thickness(0, 0, 5, 0); badge.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(badge, 1); g.Children.Add(badge);
            var box = new Border { Height = height, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(2), Child = g };
            box.SetResourceReference(Border.BackgroundProperty, "Hover");
            box.SetResourceReference(Border.BorderBrushProperty, "Fg");
            s.Children.Add(box);
            return s;
        }

        static UIElement DrawingStep1()
        {
            var s = new StackPanel();
            s.Children.Add(MockField("App name *", AppNameText, "1", 28));
            s.Children.Add(MockField("App description *", AppNameText, "2", 36));
            var dim = new StackPanel { Opacity = 0.35 };
            var wl = Ui.Text(10, false, true); wl.Text = "Website"; wl.Margin = new Thickness(0, 0, 0, 2); dim.Children.Add(wl);
            var wb = new Border { Height = 16, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1) };
            wb.SetResourceReference(Border.BorderBrushProperty, "Line");
            dim.Children.Add(wb); s.Children.Add(dim);
            return MockCard(s);
        }

        static UIElement DrawingStep2()
        {
            var s = new StackPanel();
            var l = Ui.Text(11, true, false); l.Text = "Redirect URI"; l.Margin = new Thickness(0, 0, 0, 4); s.Children.Add(l);

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var inputGrid = new Grid();
            inputGrid.ColumnDefinitions.Add(new ColumnDefinition());
            inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var u = Ui.Text(10.5, false, true); u.Text = SpotifyClient.RedirectUri; u.VerticalAlignment = VerticalAlignment.Center; u.Margin = new Thickness(7, 0, 4, 0);
            inputGrid.Children.Add(u);
            var b1 = Badge("1"); b1.Margin = new Thickness(0, 0, 4, 0); b1.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(b1, 1); inputGrid.Children.Add(b1);
            var input = new Border { Height = 30, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1.5), Child = inputGrid };
            input.SetResourceReference(Border.BackgroundProperty, "Bg");
            input.SetResourceReference(Border.BorderBrushProperty, "Fg");
            row.Children.Add(input);

            // Add button stands out visually
            var addRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var addTxt = Ui.Text(12, true, false); addTxt.Text = "Add"; addTxt.VerticalAlignment = VerticalAlignment.Center;
            addTxt.SetResourceReference(TextBlock.ForegroundProperty, "Bg");
            addRow.Children.Add(addTxt);
            var b2 = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Margin = new Thickness(6, 0, 0, 0) };
            b2.SetResourceReference(Border.BackgroundProperty, "Bg");
            var b2t = Ui.Text(10.5, true, false); b2t.Text = "2"; b2t.HorizontalAlignment = HorizontalAlignment.Center; b2t.VerticalAlignment = VerticalAlignment.Center;
            b2.Child = b2t; addRow.Children.Add(b2);
            var addBtn = new Border { Height = 30, CornerRadius = new CornerRadius(15), Padding = new Thickness(12, 0, 8, 0), Margin = new Thickness(8, 0, 0, 0), Child = addRow };
            addBtn.SetResourceReference(Border.BackgroundProperty, "Fg");
            Grid.SetColumn(addBtn, 1); row.Children.Add(addBtn);
            s.Children.Add(row);

            var terms = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            terms.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            terms.ColumnDefinitions.Add(new ColumnDefinition());
            terms.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var chk = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center };
            chk.SetResourceReference(Border.BackgroundProperty, "Fg");
            var tick = new TextBlock { Text = Ui.Check, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            tick.SetResourceReference(TextBlock.ForegroundProperty, "Bg");
            chk.Child = tick;
            var agree = Ui.Text(10.5, false, true); agree.Text = "I understand and agree with Spotify's Terms..."; agree.VerticalAlignment = VerticalAlignment.Center; agree.Margin = new Thickness(7, 0, 6, 0);
            var b3 = Badge("3"); b3.VerticalAlignment = VerticalAlignment.Center;
            terms.Children.Add(chk); Grid.SetColumn(agree, 1); terms.Children.Add(agree); Grid.SetColumn(b3, 2); terms.Children.Add(b3);
            s.Children.Add(terms);

            var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            var saveText = Ui.Text(12, true, false); saveText.Text = "Save"; saveText.VerticalAlignment = VerticalAlignment.Center;
            var savePill = new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1.5), Padding = new Thickness(16, 4, 16, 4), Child = saveText };
            savePill.SetResourceReference(Border.BackgroundProperty, "Hover");
            savePill.SetResourceReference(Border.BorderBrushProperty, "Fg");
            bottom.Children.Add(savePill);
            var b4 = Badge("4"); b4.Margin = new Thickness(6, 0, 0, 0); b4.VerticalAlignment = VerticalAlignment.Center;
            bottom.Children.Add(b4);
            s.Children.Add(bottom);

            return MockCard(s);
        }

        static UIElement DrawingStep3()
        {
            var s = new StackPanel();
            var l1 = Ui.Text(11, true, false); l1.Text = "Client ID"; l1.Margin = new Thickness(0, 0, 0, 4); s.Children.Add(l1);

            var idGrid = new Grid();
            idGrid.ColumnDefinitions.Add(new ColumnDefinition());
            idGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var idVal = Ui.Text(12, false, false); idVal.Text = "a1b2c3d4e5f60718293a4b5c6d7e8f90";
            idVal.VerticalAlignment = VerticalAlignment.Center; idVal.Margin = new Thickness(10, 0, 6, 0);
            idGrid.Children.Add(idVal);

            // simple two-rectangle copy icon inside a highlighted button
            var iconCanvas = new Canvas { Width = 14, Height = 14 };
            var backRect = new Rectangle { Width = 8, Height = 9, RadiusX = 1.5, RadiusY = 1.5, StrokeThickness = 1.4 };
            backRect.SetResourceReference(Shape.StrokeProperty, "Bg");
            Canvas.SetLeft(backRect, 4.5); Canvas.SetTop(backRect, 1);
            var frontRect = new Rectangle { Width = 8, Height = 9, RadiusX = 1.5, RadiusY = 1.5, StrokeThickness = 1.4 };
            frontRect.SetResourceReference(Shape.StrokeProperty, "Bg");
            frontRect.SetResourceReference(Shape.FillProperty, "Fg");
            Canvas.SetLeft(frontRect, 1.5); Canvas.SetTop(frontRect, 4);
            iconCanvas.Children.Add(backRect); iconCanvas.Children.Add(frontRect);

            var copyBox = new Border { Width = 28, Height = 26, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 3, 4, 3), Child = iconCanvas };
            copyBox.SetResourceReference(Border.BackgroundProperty, "Fg");
            Grid.SetColumn(copyBox, 1); idGrid.Children.Add(copyBox);

            var idField = new Border { Height = 34, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(2), Child = idGrid };
            idField.SetResourceReference(Border.BackgroundProperty, "PurpleBg");
            idField.SetResourceReference(Border.BorderBrushProperty, "PurpleLine");
            s.Children.Add(idField);

            var dim = new StackPanel { Opacity = 0.35, Margin = new Thickness(0, 10, 0, 0) };
            var l2 = Ui.Text(11, false, true); l2.Text = "Client secret"; l2.Margin = new Thickness(0, 0, 0, 3); dim.Children.Add(l2);
            var secVal = Ui.Text(11, false, true); secVal.Text = "••••••••••••••••••••••••••••"; secVal.VerticalAlignment = VerticalAlignment.Center; secVal.Margin = new Thickness(10, 0, 10, 0);
            var secField = new Border { Height = 28, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Child = secVal };
            secField.SetResourceReference(Border.BackgroundProperty, "Bg");
            secField.SetResourceReference(Border.BorderBrushProperty, "Line");
            dim.Children.Add(secField); s.Children.Add(dim);

            return MockCard(s);
        }
    }
}
