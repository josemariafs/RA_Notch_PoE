using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using WinTimer = System.Windows.Forms.Timer;

namespace Gili
{
    enum View { Idle, Media, Timer, PrayerSoon, Volume, Charge, LowBattery, Track, Privacy, TimerDone, Adzan, Info, Expanded, Hint, Lyric, Clip, Rain, Network, Device, Saver, Meeting, MeetingSoon, Brightness, Notif, Pinned }

    /// <summary>A short-lived "live activity" that temporarily takes over the island.</summary>
    class Toast
    {
        public View View;
        public int Priority;
        public DateTime Shown;
        public bool Interactive;
        public string Title = "", Detail = "";
        public char Glyph;
        public Color Color;
        public bool Flag;
        public object Data;
    }

    class Hit
    {
        public RectangleF Rect;
        public string Id;
        public Action Action;
    }

    /// <summary>
    /// The island: a per-pixel-alpha layered window at the top centre of the primary monitor.
    /// It only renders while something moves; otherwise the last frame stays on screen at no cost.
    /// </summary>
    partial class IslandForm : Form
    {
        const float FloatGap = 8f, Pad = 30f, BubbleSize = 34f, BubbleGap = 8f;
        const int AgendaPage = 3, SystemPage = 4, NotifPage = 5, ClipboardPage = 6, ShelfPage = 7, SettingsPage = 8;
        const int WeatherPage = 20, AgentsPage = 21, AssistantPage = 22;
        const int AppBarMessage = Native.WM_APP + 0x31;
        static readonly Guid PowerSourceGuid = new Guid("5D3E9A59-E9D5-4B00-A6BD-FF34FF516548");
        static readonly Guid BatteryPercentGuid = new Guid("A7AD8041-B45A-4CAE-87A3-EECBB468A9E1");
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        readonly Settings settings = new Settings();
        readonly MediaService media = new MediaService();
        readonly AudioService audio = new AudioService();
        readonly Spectrum spectrum = new Spectrum();
        readonly PrivacyWatcher privacy = new PrivacyWatcher();
        readonly Pomodoro pomo = new Pomodoro();
        readonly Painter paint = new Painter();
        readonly HerdrService herdr = new HerdrService();
        List<HerdrAgent> herdrAgents = new List<HerdrAgent>();
        bool herdrOnline;

        // ---- live state -------------------------------------------------------------------
        MediaInfo mediaInfo = MediaInfo.None;
        bool mediaSeen;
        string pendingTrackToast;
        string lastTrackToastKey;
        DateTime lastTrackToastUtc = DateTime.MinValue;
        const double TrackToastRepeatMinutes = 20;
        float volume = 0.5f;
        bool muted, volumeKnown;
        bool hasBattery, onAc = true, powerKnown;
        int battery = 100;
        string[] micApps = new string[0], camApps = new string[0];
        bool fullscreen;
        PrayerSchedule prayers;
        string notifiedAdzan = "";
        bool locating;
        DateTime lastLocateUtc = DateTime.MinValue;
        Toast toast;
        DateTime volumeHudUntil;
        DateTime glowStart, glowUntil;
        Color glowColor = Theme.Green;

        // ---- interaction ------------------------------------------------------------------
        bool expanded, pointerInside;
        int page, bubblePage = 1;
        PointF mouseDip = new PointF(-100, -100);
        string hoverId, pressedId;
        bool notchDragPending, notchDragging, notchButtonDown;
        Point notchDragStart;
        readonly List<Hit> hits = new List<Hit>();
        RectangleF shellRect, bubbleRect;

        // ---- animation --------------------------------------------------------------------
        readonly Spring sw = new Spring(12, 380, 27, 0.05f), sh = new Spring(12, 380, 27, 0.05f), sr = new Spring(6, 380, 27, 0.05f);
        readonly Spring bubble = new Spring(0, 170, 17, 0.002f), opacity = new Spring(0, 160, 25, 0.002f);
        readonly Spring pageSpring = new Spring(0, 320, 32, 0.002f), volumeBar = new Spring(0.5f, 320, 30, 0.001f);
        readonly Spring topGap = new Spring(FloatGap, 380, 27, 0.02f);
        readonly Spring slide = new Spring(0.5f, 300, 34, 0.0005f); // horizontal anchor, 0 = left, 1 = right
        readonly Spring agentScroll = new Spring(0, 320, 32, 0.002f);
        Rectangle slideMonitor;
        Color bgColor;
        View current = View.Idle, previous = View.Idle;
        DateTime switchedUtc = DateTime.UtcNow, lastFrameUtc = DateTime.UtcNow;
        DateTime nextAutoStartCheckUtc = DateTime.MinValue;
        readonly float[] bands = new float[Spectrum.Bands];
        string lastMinute = "";

        // ---- window & canvas --------------------------------------------------------------
        float scale = 1f;
        Rectangle monitorPx;
        IntPtr monitorHandle;
        IntPtr memDC, dib, oldBitmap;
        Bitmap canvas;
        Graphics g;
        int canvasW, canvasH;
        bool canvasFull;
        bool windowShown = true;
        string lastRectDebug = "";
        IntPtr winEventHook, powerNotifySource, powerNotifyPercent;
        Native.WinEventProc winEventProc;
        readonly WinTimer frameTimer = new WinTimer(), clockTimer = new WinTimer(), toastTimer = new WinTimer();
        readonly WinTimer hoverTimer = new WinTimer(), leaveTimer = new WinTimer(), fullscreenTimer = new WinTimer();
        NotifyIcon tray;
        ContextMenuStrip menu;
        ToolStripMenuItem autoStartItem, visualizerItem, locationItem;
        Icon trayIcon;

        public IslandForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Text = "RA_MeSiAs's Notch";
            Bounds = new Rectangle(-32000, -32000, 1, 1);

            Theme.Init();
            Theme.ApplyFont(settings.Get("font", "segoe"));
            Theme.Apply(settings.Get("theme", "hitam"));
            bgColor = Theme.Bg;
            pomo.Load(settings);
            edgeTimer.Tick += delegate { EdgeTick(); };
            glassTimer.Tick += delegate { GlassTick(); };
            AllowDrop = ShelfEnabled;
            LoadShelf();

            frameTimer.Interval = 15;
            frameTimer.Tick += delegate { Frame(); };
            clockTimer.Interval = 1000;
            clockTimer.Tick += delegate { ClockTick(); };
            toastTimer.Tick += delegate { toastTimer.Stop(); DismissToast(); };
            hoverTimer.Interval = 350; // long enough that passing over the island on the way to a tab does nothing
            hoverTimer.Tick += delegate
            {
                hoverTimer.Stop();
                if (notchDragPending || notchDragging) return;
                if (pointerInside && !expanded && CanExpand() && settings.Get("open", "hover") == "hover") Expand(PointerPage());
            };
            leaveTimer.Interval = 320;
            leaveTimer.Tick += delegate
            {
                leaveTimer.Stop();
                if (notchDragPending || notchDragging) return;
                // FullScreen is sticky: leaving the monitor or focusing another app must not close it.
                if (FullScreenSize && expanded) return;
                // Double pin: the panel was explicitly asked to stay open.
                if (PinOpen) return;
                // Voice mode is hands-free: the panel must stay open while it listens.
                if (AiVoice && AiPageVisible) { leaveTimer.Start(); return; }
                // Keep the AI page open while its prompt or request is active.
                if (aiInputActive) { leaveTimer.Start(); return; }
                if (aiBusy) { leaveTimer.Start(); return; }
                // A fresh answer should stay readable even though the pointer is in another app.
                if (DateTime.UtcNow < aiHoldUntil) { leaveTimer.Start(); return; }
                // Moving the island (e.g. changing its anchor in Settings) leaves the pointer behind;
                // give it a moment to reach the new position before auto-closing the panel.
                if (DateTime.UtcNow < repositionUntil) { leaveTimer.Start(); return; }
                if (!pointerInside && expanded && Environment.GetEnvironmentVariable("NOTCH_KEEP_OPEN") != "1") { expanded = false; StopVoiceSession(); Kick(); }
            };
            fullscreenTimer.Interval = 350;
            fullscreenTimer.Tick += delegate { fullscreenTimer.Stop(); CheckFullscreen(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style = Native.WS_POPUP;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
                // The inline AI prompt needs real keyboard focus; everything else stays non-activating.
                if (!aiInputActive) cp.ExStyle |= Native.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateMonitor();

            var abd = new Native.APPBARDATA();
            abd.cbSize = Marshal.SizeOf(typeof(Native.APPBARDATA));
            abd.hWnd = Handle;
            abd.uCallbackMessage = AppBarMessage;
            Native.SHAppBarMessage(0, ref abd); // ABM_NEW: lets the shell tell us about fullscreen apps

            winEventProc = delegate
            {
                // Remember the app the user is working in; the AI screen questions use it later.
                IntPtr foreground = Native.GetForegroundWindow();
                if (foreground != IntPtr.Zero && foreground != Handle) aiContextWindow = foreground;
                fullscreenTimer.Stop();
                fullscreenTimer.Start();
            };
            winEventHook = Native.SetWinEventHook(3, 3, IntPtr.Zero, winEventProc, 0, 0, 0); // EVENT_SYSTEM_FOREGROUND

            Guid source = PowerSourceGuid, percent = BatteryPercentGuid;
            powerNotifySource = Native.RegisterPowerSettingNotification(Handle, ref source, 0);
            powerNotifyPercent = Native.RegisterPowerSettingNotification(Handle, ref percent, 0);
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            BuildTray();
            SyncAutoStart();

            media.Changed += m => Post(() => OnMedia(m));
            audio.VolumeChanged += (level, mute, initial) => Post(() => OnVolume(level, mute, initial));
            StartFeeds(); // also restarts the spectrum capture when the output device changes
            privacy.Changed += (mic, cam) => Post(() => OnPrivacy(mic, cam));
            lyricsService.Ready += l => Post(() => OnLyricsReady(l));
            media.Start();
            audio.Start();
            privacy.Start();
            ReadPower();
            SetupPrayers();
            CheckFullscreen();

            int hour = DateTime.Now.Hour;
            string greeting = hour < 12 ? "Buenos días" : hour < 20 ? "Buenas tardes" : "Buenas noches";
            UpdateEdgeWatch();
            StartClipboard();
            StartNotifications();
            StartHerdr();
            StartBrightness();
            StartStats();
            if (StatsWanted()) ResumeStats();
            UpdateGlass();
            MaybeRefreshWeather();
            MaybeRefreshIcal();
            RefreshAgenda();
            var t = ShowToast(View.Info, 2.6, 1, false, true);
            t.Glyph = hour >= 6 && hour < 18 ? Theme.IconSun : Theme.IconMoon;
            t.Color = hour >= 6 && hour < 18 ? Theme.Orange : Theme.Prayer;
            t.Title = greeting;
            t.Detail = ClockText();

            opacity.Target = 1;
            clockTimer.Start();
            Kick();

            if (Environment.GetEnvironmentVariable("NOTCH_TEST_TOAST") == "1")
            {
                var soon = new WinTimer { Interval = 1500 };
                soon.Tick += delegate
                {
                    soon.Stop(); soon.Dispose();
                    ShowAgentToast(RobotIcon, Theme.Done, "Agente terminado", "pinturillo · OpenCode");
                };
                soon.Start();
            }

            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--video") > 0)
            {
                var start = new WinTimer { Interval = 3500 };
                start.Tick += delegate { start.Stop(); start.Dispose(); StartVideo(); };
                start.Start();
            }
            else if (Array.IndexOf(Environment.GetCommandLineArgs(), "--selftest") > 0)
            {
                var start = new WinTimer { Interval = 4000 };
                start.Tick += delegate { start.Stop(); start.Dispose(); StartSelfTest(); };
                start.Start();
            }
            else if (Array.IndexOf(Environment.GetCommandLineArgs(), "--demo") > 0)
            {
                var start = new WinTimer { Interval = 3000 };
                start.Tick += delegate { start.Stop(); start.Dispose(); StartDemo(); };
                start.Start();
            }
            else if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NOTCH_PAGE")))
            {
                var start = new WinTimer { Interval = 900 };
                start.Tick += delegate
                {
                    start.Stop(); start.Dispose();
                    string p = (Environment.GetEnvironmentVariable("NOTCH_PAGE") ?? "").ToLowerInvariant();
                    int id = p == "agents" || p == "agentes" ? AgentsPage
                           : p == "weather" || p == "clima" ? WeatherPage
                           : p == "agenda" || p == "calendar" || p == "calendario" ? AgendaPage
                           : p == "settings" || p == "ajustes" ? SettingsPage
                           : p == "monitoring" || p == "monitor" ? SystemPage
                           : p == "assistant" || p == "asistente" || p == "ia" ? AssistantPage
                           : p == "notif" ? NotifPage : 0;
                    revealed = true;
                    Expand(id);
                };
                start.Start();
            }
            if (PinOpen) ApplyOpenPin();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            var abd = new Native.APPBARDATA();
            abd.cbSize = Marshal.SizeOf(typeof(Native.APPBARDATA));
            abd.hWnd = Handle;
            Native.SHAppBarMessage(1, ref abd); // ABM_REMOVE
            if (winEventHook != IntPtr.Zero) Native.UnhookWinEvent(winEventHook);
            if (powerNotifySource != IntPtr.Zero) Native.UnregisterPowerSettingNotification(powerNotifySource);
            if (powerNotifyPercent != IntPtr.Zero) Native.UnregisterPowerSettingNotification(powerNotifyPercent);
            if (demoStartedTimer) pomo.Reset(); // never persist the demo's pretend timer
            SavePomo();
            StopClipboard();
            StopNotifications();
            herdr.Stop();
            StopFeeds();
            StopBrightness();
            aiCaretTimer.Stop();
            DisposeVoice();
            fps.Stop();
            gpu.Dispose();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            base.OnFormClosed(e);
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case Native.WM_CLIPBOARDUPDATE:
                    OnClipboardUpdate();
                    return;
                case Native.WM_MOUSEACTIVATE:
                    m.Result = (IntPtr)(aiInputActive ? Native.MA_ACTIVATE : Native.MA_NOACTIVATE);
                    return;
                case Native.WM_POWERBROADCAST:
                    ReadPower();
                    m.Result = (IntPtr)1;
                    return;
                case Native.WM_DEVICECHANGE:
                {
                    long ev = m.WParam.ToInt64();
                    if (ev == Native.DBT_DEVICEARRIVAL || ev == Native.DBT_DEVICEREMOVECOMPLETE)
                    {
                        var letters = Native.VolumeLetters(m.LParam);
                        bool arrived = ev == Native.DBT_DEVICEARRIVAL;
                        if (letters != null) Post(() => OnVolume(letters, arrived));
                    }
                    break;
                }
                case AppBarMessage:
                    if (m.WParam.ToInt64() == 2) { fullscreenTimer.Stop(); fullscreenTimer.Start(); } // ABN_FULLSCREENAPP
                    return;
                case Native.WM_DPICHANGED:
                case Native.WM_DISPLAYCHANGE:
                    BeginInvoke(new Action(OnDisplayChanged));
                    if (m.Msg == Native.WM_DPICHANGED) return;
                    break;
            }
            base.WndProc(ref m);
        }

        void Post(Action action)
        {
            if (!IsHandleCreated || IsDisposed) return;
            try { BeginInvoke(action); } catch (InvalidOperationException) { }
        }

        // ---- monitor / canvas -------------------------------------------------------------

        void OnDisplaySettingsChanged(object sender, EventArgs e) { Post(OnDisplayChanged); }

        void OnDisplayChanged()
        {
            UpdateMonitor();
            CheckMonitors();
            Kick();
        }

        /// <summary>Monitors in Windows' own display order (DISPLAY1, DISPLAY2, ...).</summary>
        Screen[] Monitors()
        {
            var all = (Screen[])Screen.AllScreens.Clone();
            Array.Sort(all, delegate (Screen a, Screen b)
            {
                int na = MonitorNumber(a), nb = MonitorNumber(b);
                if (na != nb) return na.CompareTo(nb);
                return string.Compare(a.DeviceName, b.DeviceName, StringComparison.OrdinalIgnoreCase);
            });
            return all;
        }

        /// <summary>The number in \\.\DISPLAY1, or 0 when the name has none.</summary>
        static int MonitorNumber(Screen screen)
        {
            string name = screen.DeviceName ?? "";
            int i = name.Length;
            while (i > 0 && char.IsDigit(name[i - 1])) i--;
            int n;
            return i < name.Length && int.TryParse(name.Substring(i), out n) ? n : 0;
        }

        int SelectedMonitorIndex()
        {
            var all = Monitors();
            string wanted = settings.Get("monitor", "");
            for (int i = 0; i < all.Length; i++)
                if (string.Equals(all[i].DeviceName, wanted, StringComparison.OrdinalIgnoreCase)) return i;
            for (int i = 0; i < all.Length; i++)
                if (all[i].Primary) return i;
            return 0;
        }

        void UpdateMonitor()
        {
            var all = Monitors();
            if (all.Length == 0) return;
            var screen = all[SelectedMonitorIndex()];
            monitorPx = screen.Bounds;
            IntPtr mon = Native.MonitorFromPoint(new Native.POINT(monitorPx.Left + 1, monitorPx.Top + 1), 0);
            if (mon == IntPtr.Zero) mon = Native.MonitorFromPoint(new Native.POINT(0, 0), 1); // monitor vanished
            monitorHandle = mon;
            var mi = new Native.MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFO));
            if (Native.GetMonitorInfo(mon, ref mi))
                monitorPx = Rectangle.FromLTRB(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom);
            glassHash = 0; // force a fresh glass backdrop for the new monitor
            float s = 1f;
            try
            {
                uint dx, dy;
                if (Native.GetDpiForMonitor(mon, 0, out dx, out dy) == 0) s = dx / 96f;
            }
            catch (Exception ex) { Log.Write("dpi: " + ex.Message); }
            float target = s * SizeFactor();
            float forced;
            if (float.TryParse(Environment.GetEnvironmentVariable("GILI_SCALE"), System.Globalization.NumberStyles.Float, Inv, out forced) && forced > 0.5f)
                target = forced; // video capture renders the island larger
            bool wantFullCanvas = FullScreenSize;
            if (canvas == null || Math.Abs(target - scale) > 0.001f || canvasFull != wantFullCanvas ||
                (wantFullCanvas && (canvasW < monitorPx.Width + 4 || canvasH < monitorPx.Height + 4)))
            {
                scale = target;
                CreateCanvas();
            }
        }

        void CreateCanvas()
        {
            if (g != null) { g.Dispose(); canvas.Dispose(); Native.SelectObject(memDC, oldBitmap); Native.DeleteObject(dib); Native.DeleteDC(memDC); }
            canvasFull = FullScreenSize;
            if (canvasFull)
            {
                canvasW = monitorPx.Width + 4;
                canvasH = monitorPx.Height + 4;
            }
            else
            {
                canvasW = (int)Math.Ceiling(2 * (250 + Pad) * scale) + 4;
                // Tall enough for the Settings page, which now also holds the notch priority list.
                canvasH = (int)Math.Ceiling((FloatGap + 810 + Pad) * scale) + 4;
            }
            var bmi = new Native.BITMAPINFOHEADER();
            bmi.biSize = Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
            bmi.biWidth = canvasW;
            bmi.biHeight = -canvasH; // top-down
            bmi.biPlanes = 1;
            bmi.biBitCount = 32;
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            memDC = Native.CreateCompatibleDC(screen);
            Native.ReleaseDC(IntPtr.Zero, screen);
            IntPtr bits;
            dib = Native.CreateDIBSection(memDC, ref bmi, 0, out bits, IntPtr.Zero, 0);
            oldBitmap = Native.SelectObject(memDC, dib);
            canvas = new Bitmap(canvasW, canvasH, canvasW * 4, PixelFormat.Format32bppPArgb, bits);
            g = Graphics.FromImage(canvas);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.AssumeLinear; // gamma-corrected blending would wash out the translucent greys
            paint.G = g;
        }

        // ---- state machine ------------------------------------------------------------------

        bool MediaVisible()
        {
            // Paused is not "now playing": the notch falls back to the next source in the priority
            // list, and the track comes back the moment playback resumes.
            return mediaInfo.Present && mediaInfo.Playing;
        }

        bool PrayerSoon()
        {
            if (prayers == null || !settings.GetBool("prayer.notify", true)) return false;
            int i; DateTime t;
            prayers.Next(DateTime.Now, out i, out t);
            double minutes = (t - DateTime.Now).TotalMinutes;
            return minutes > 0 && minutes <= 15;
        }

        View DesiredView()
        {
            if (expanded) return View.Expanded;
            if (toast != null) return toast.View;
            if ((AutoHide || SmartQuiet()) && !revealed) return View.Hint;
            // A pinned tab is an explicit choice, except for the summaries the priority list drives
            // (music, FPS, agents): those switch automatically so a game or a song takes over.
            if (PinnedPage >= 0 && !PriorityManagedPage(PinnedPage)) return View.Pinned;
            if (SoonMeeting() != null) return View.MeetingSoon;
            string winner = NotchWinner();
            if (winner == "media") return LyricOnScreen(DateTime.UtcNow) ? View.Lyric : View.Media;
            if (winner == "fps" || winner == "agents") return View.Pinned;
            return View.Idle;
        }

        bool BubbleWanted()
        {
            return false; // the split bubble belonged to the focus timer and prayer countdown
        }

        float PrivacyExtra() { return micApps.Length + camApps.Length > 0 ? 16 : 0; }

        SizeF ViewSize(View v)
        {
            switch (v)
            {
                case View.Idle: return new SizeF(IdleWidth(), 34);
                case View.Media:
                {
                    // Size the compact player to the title so long song names (and browser tabs) fit.
                    float tw = Math.Max(paint.Measure(MediaTitle(), Theme.Semi(12.5f)), paint.Measure(MediaSubtitle(), Theme.Ui(10.5f)));
                    return new SizeF(Math.Min(400, Math.Max(234, 90 + tw)) + PrivacyExtra() + UnreadExtra(), 36);
                }
                case View.Lyric: return new SizeF(LyricWidth(), 36);
                case View.Timer: return new SizeF(214 + PrivacyExtra(), 36);
                case View.PrayerSoon: return new SizeF(232 + PrivacyExtra(), 36);
                case View.Volume: return new SizeF(300, 44);
                case View.Charge:
                case View.LowBattery: return new SizeF(340, 46);
                case View.Network: return new SizeF(330, 46);
                case View.Device: return new SizeF(360, 46);
                case View.Saver: return new SizeF(320, 46);
                case View.Pinned: return new SizeF(PinnedWidth(), 38);
                case View.MeetingSoon: return new SizeF(260 + PrivacyExtra(), 36);
                case View.Brightness: return new SizeF(300, 44);
                case View.Meeting: return new SizeF(372, 116);
                case View.Track: return new SizeF(360, 74);
                case View.Privacy: return new SizeF(290, 38);
                case View.TimerDone: return new SizeF(372, 118);
                case View.Adzan: return new SizeF(372, 112);
                case View.Info: return new SizeF(InfoWidth(), 40);
                case View.Hint: return new SizeF(56 + 90 * Ease.OutCubic(dwellProgress), (AgentStateColor().HasValue ? 8f : 4f) + 2 * dwellProgress);
                case View.Clip: return new SizeF(ClipToastWidth(toast != null ? toast.Data as ClipItem : null), toast != null && toast.Data is ClipItem && ((ClipItem)toast.Data).Kind == ClipKind.Image ? 70 : 44);
                case View.Rain: return new SizeF(340, 44);
                case View.Notif: return new SizeF(380, 62);
                case View.Expanded:
                    if (FullScreenSize)
                        return new SizeF(monitorPx.Width / Math.Max(0.1f, scale), monitorPx.Height / Math.Max(0.1f, scale));
                    return new SizeF(440, PageHeight(page));
                default: return new SizeF(440, PageHeight(page));
            }
        }

        float ViewRadius(View v, SizeF size)
        {
            float r;
            switch (v)
            {
                case View.Expanded: r = FullScreenSize ? 0 : 40; break;
                case View.Hint: return 3;
                case View.TimerDone:
                case View.Meeting:
                case View.Adzan: r = 34; break;
                case View.Track: r = 28; break;
                default: r = size.Height / 2; break;
            }
            // A notch hangs from the screen edge: gently rounded bottom corners instead of pill ends.
            if (Notch && !PinOpen) r = Math.Min(r, size.Height <= 46 ? 13f : size.Height <= 90 ? 20f : 30f);
            return r;
        }

        /// <summary>Re-evaluates what the island should show and starts animating towards it.</summary>
        void Kick()
        {
            if (g == null) return;
            View want = DesiredView();
            if (want != current)
            {
                previous = current;
                current = want;
                switchedUtc = DateTime.UtcNow;
            }
            SizeF size = ViewSize(current);
            sw.Target = size.Width;
            sh.Target = size.Height;
            sr.Target = ViewRadius(current, size);
            bubble.Target = BubbleWanted() ? 1 : 0;
            opacity.Target = 1;
            bool full = FullScreenSize && current == View.Expanded;
            topGap.Target = current == View.Hint || (Notch && !PinOpen) || full ? 0 : FloatGap;
            UpdateClickThrough();
            spectrum.SetActive(VisualizerVisible() && !spectrum.Failed && !mediaInfo.TrackKey.StartsWith("demo"));
            if (!frameTimer.Enabled)
            {
                lastFrameUtc = DateTime.UtcNow;
                frameTimer.Interval = 15;
                frameTimer.Start();
            }
        }

        bool VisualizerVisible()
        {
            if (fullscreen || !mediaInfo.Present || !mediaInfo.Playing || !settings.GetBool("visualizer", true)) return false;
            return current == View.Media || current == View.Lyric || current == View.Track || (current == View.Expanded && (page == 0 || FullScreenSize));
        }

        bool SpringsMoving(DateTime now)
        {
            return !sw.Settled || !sh.Settled || !sr.Settled || !bubble.Settled || !opacity.Settled ||
                   !pageSpring.Settled || !volumeBar.Settled || !topGap.Settled || !lyricScroll.Settled || !clipScroll.Settled || !notifScroll.Settled || !agendaScroll.Settled || !brightnessBar.Settled || !agentScroll.Settled || !slide.Settled ||
                   PrioritySlotsMoving() || bgColor != TargetBg() ||
                   (now - switchedUtc).TotalSeconds < 0.45 ||
                   (toast != null && (now - toast.Shown).TotalSeconds < 1.0);
        }

        void Frame()
        {
            var now = DateTime.UtcNow;
            float dt = (float)Math.Min(0.05, Math.Max(0.001, (now - lastFrameUtc).TotalSeconds));
            lastFrameUtc = now;
            sw.Step(dt); sh.Step(dt); sr.Step(dt); bubble.Step(dt); opacity.Step(dt); pageSpring.Step(dt); volumeBar.Step(dt); topGap.Step(dt); lyricScroll.Step(dt); clipScroll.Step(dt); notifScroll.Step(dt); agendaScroll.Step(dt); brightnessBar.Step(dt); agentScroll.Step(dt); slide.Step(dt);
            StepPrioritySlots(dt);
            bgColor = StepColor(bgColor, TargetBg(), dt);
            UpdateBands(dt, now);
            UpdateLyrics(now);

            if (opacity.Target == 0 && opacity.Value < 0.01f)
            {
                if (windowShown) { Native.ShowWindow(Handle, Native.SW_HIDE); windowShown = false; }
                frameTimer.Stop();
                return;
            }
            if (!windowShown)
            {
                Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE);
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
                windowShown = true;
            }

            try { Render(now); }
            catch (Exception ex) { Log.Write("render: " + ex); }

            bool moving = SpringsMoving(now);
            bool live = VisualizerVisible() || now < glowUntil || (expanded && page == 0 && mediaInfo.Playing) ||
                        (expanded && page == AgentsPage) ||
                        (LyricsReady && mediaInfo.Playing && (current == View.Media || current == View.Lyric)) ||
                        (toast != null && IsAnimatedToast(current) && (now - toast.Shown).TotalSeconds < 3.5);
            if (!moving && !live) frameTimer.Stop();
            else frameTimer.Interval = moving ? 15 : 33;
        }

        void UpdateBands(float dt, DateTime now)
        {
            if (spectrum.Active)
            {
                spectrum.CopyBands(bands);
            }
            else if ((spectrum.Failed || mediaInfo.TrackKey.StartsWith("demo")) && VisualizerVisible())
            {
                // Loopback capture unavailable (or demo): gentle synthetic motion instead of a frozen bar.
                double t = (now - DateTime.Today.ToUniversalTime()).TotalSeconds;
                for (int i = 0; i < bands.Length; i++)
                    bands[i] = (float)(0.35 + 0.25 * Math.Sin(t * (2.3 + i * 0.41) + i) + 0.15 * Math.Sin(t * 5.1 + i * 1.7));
            }
            else
            {
                for (int i = 0; i < bands.Length; i++) bands[i] = Math.Max(0, bands[i] - dt * 2.5f);
            }
        }

        // ---- rendering ----------------------------------------------------------------------

        void Render(DateTime now)
        {
            float W = sw.Value, H = sh.Value;
            float R = Math.Max(0, Math.Min(sr.Value, Math.Min(W, H) / 2));
            float p = Math.Max(0, bubble.Value);
            bool full = FullScreenSize && current == View.Expanded;
            float gap = Math.Max(0, topGap.Value);
            int pxW, pxH;
            float cx;
            if (full)
            {
                // FullScreen: the layered window is exactly the monitor, while the shell grows
                // from the compact island to the whole screen.
                pxW = monitorPx.Width;
                pxH = monitorPx.Height;
                cx = pxW / scale / 2f;
            }
            else
            {
                float half = W / 2 + (p > 0.001f ? BubbleGap + BubbleSize : 0);
                pxW = Math.Min(canvasW - (canvasW & 1), 2 * (int)Math.Ceiling((half + Pad) * scale));
                pxH = Math.Min(canvasH, (int)Math.Ceiling((gap + Math.Max(H, BubbleSize) + Pad) * scale));
                cx = pxW / scale / 2f;
            }
            // Horizontal anchor: left, centre or right. The padding keeps the shadow and notch ears on-screen.
            string position = NotchPosition;
            // The anchor is animated so dragging the notch to another slot (or picking a position in
            // Settings) glides it there instead of teleporting.
            float anchor = position == "left" ? 0f : position == "right" ? 1f : 0.5f;
            if (slideMonitor != monitorPx) { slideMonitor = monitorPx; slide.Snap(anchor); } // new monitor: no cross-screen glide
            else slide.Target = anchor;
            int slideSpan = Math.Max(0, monitorPx.Width - pxW);
            windowLeftPx = monitorPx.Left + (int)Math.Round((slide.Settled ? anchor : slide.Value) * slideSpan);
            if (Environment.GetEnvironmentVariable("NOTCH_DEBUG_RECT") == "1" && lastRectDebug != windowLeftPx + "/" + pxW + "/" + scale + "/" + monitorPx)
            {
                lastRectDebug = windowLeftPx + "/" + pxW + "/" + scale + "/" + monitorPx;
                Log.Write("rect: leftPx=" + windowLeftPx + " pxW=" + pxW + " scale=" + scale + " monitor=" + monitorPx + " size=" + W + "x" + H);
            }

            g.ResetTransform();
            g.ResetClip();
            g.Clear(Color.Transparent);
            g.ScaleTransform(scale, scale);
            paint.Alpha = 1f;
            paint.Crisp = !SpringsMoving(now);

            shellRect = new RectangleF(cx - W / 2, gap, W, H);
            float cy = gap + Math.Min(H, 40f) / 2f;
            // Notch shape: the top corners straighten as the island touches the screen edge.
            float topR = Notch && !PinOpen ? R * Ease.Clamp01(gap / FloatGap) : R;

            // As the island shrinks into the hint line it changes from the theme background to the line colour.
            float hintness = Ease.Clamp01((22f - H) / 16f);
            Color shellColor = Theme.Mix(bgColor, Theme.WithAlpha(HintColor(), HintAlpha()), hintness);

            // bubble geometry: it slides out of the island's right end
            float bubbleR = BubbleSize / 2 * (0.45f + 0.55f * Ease.Clamp01(p));
            float bubbleX = shellRect.Right - BubbleSize / 2 + p * (BubbleGap + BubbleSize);
            bubbleRect = p > 0.02f ? new RectangleF(bubbleX - bubbleR, cy - bubbleR, bubbleR * 2, bubbleR * 2) : RectangleF.Empty;

            if (full)
            {
                g.FillRectangle(paint.B(shellColor), shellRect);
            }
            else
            {
                if (hintness < 0.9f)
                {
                    paint.Alpha = 1 - hintness;
                    DrawShadow(shellRect, R);
                    if (!bubbleRect.IsEmpty) DrawShadow(bubbleRect, bubbleR);
                    paint.Alpha = 1f;
                }
                DrawGlow(now, shellRect, R);
                bool glass = GlassActive && hintness < 0.6f;
                if (!bubbleRect.IsEmpty)
                {
                    if (glass)
                        using (var circle = new GraphicsPath()) { circle.AddEllipse(bubbleRect); DrawGlass(circle, bubbleRect); }
                    else DrawBubbleShape(cy, bubbleX, bubbleR);
                }
                // Notch: the ears (concave fillets) grow in as the island reaches the screen edge, so it looks like it
                // grows out of the bezel. Body and ears are one shape, so solid themes and glass both fill it.
                float ear = Notch && !PinOpen ? NotchEar * Ease.Clamp01(1 - gap / FloatGap) * (1 - Ease.Clamp01(hintness * 1.5f)) : 0;
                using (var shape = ear > 0.5f ? Theme.NotchPath(shellRect, R, ear) : Theme.Round(shellRect, topR, R))
                {
                    if (glass) DrawGlass(shape, shellRect, ear);
                    else g.FillPath(paint.B(shellColor), shape);
                }
            }

            hits.Clear();
            if (current != View.Hint || previous != View.Hint)
            {
                if (full) g.SetClip(shellRect, CombineMode.Intersect);
                else using (var clip = Theme.Round(shellRect, topR, R)) g.SetClip(clip);
                DrawContent(now);
                g.ResetClip();
            }
            if (!bubbleRect.IsEmpty) DrawBubbleContent(now, cy, bubbleX, bubbleR, Ease.Clamp01((p - 0.55f) / 0.45f));

            g.Flush(FlushIntention.Sync);
            lastWindowPx = new Rectangle(windowLeftPx, monitorPx.Top, pxW, pxH);
            DebugDump(now, pxW, pxH);
            var dst = new Native.POINT(windowLeftPx, monitorPx.Top);
            var size = new Native.SIZE(pxW, pxH);
            var src = new Native.POINT(0, 0);
            var blend = new Native.BLENDFUNCTION();
            blend.SourceConstantAlpha = (byte)(255 * Ease.Clamp01(opacity.Value));
            blend.AlphaFormat = 1; // AC_SRC_ALPHA
            Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, memDC, ref src, 0, ref blend, Native.ULW_ALPHA);
        }

        bool Notch { get { return settings.Get("shape", "notch") != "float"; } }
        bool Minimal { get { return settings.Get("shape", "notch") == "minimal"; } }
        bool FullScreenSize { get { return settings.Get("size", "m") == "full"; } }
        string NotchPosition
        {
            get
            {
                string p = settings.Get("position", "center");
                return p == "left" || p == "right" ? p : "center";
            }
        }

        float SizeFactor()
        {
            string s = settings.Get("size", "m");
            return s == "s" ? 0.88f : s == "l" ? 1.15f : 1f;
        }

        /// <summary>Theme background; the adaptive theme tints it with the artwork colour while music shows.</summary>
        Color TargetBg()
        {
            if (settings.Get("theme", "hitam") != "adaptif" || !mediaInfo.Present) return Theme.Bg;
            bool musicOnScreen = current == View.Media || current == View.Lyric || current == View.Track || (current == View.Expanded && (page == 0 || FullScreenSize));
            return musicOnScreen ? Theme.Tint(mediaInfo.Accent) : Theme.Bg;
        }

        static Color StepColor(Color from, Color to, float dt)
        {
            if (from == to) return to;
            float k = Math.Min(1f, dt * 7f);
            int r = from.R + (int)Math.Round((to.R - from.R) * k), gg = from.G + (int)Math.Round((to.G - from.G) * k),
                b = from.B + (int)Math.Round((to.B - from.B) * k);
            var next = Color.FromArgb(255, r, gg, b);
            return Math.Abs(next.R - to.R) + Math.Abs(next.G - to.G) + Math.Abs(next.B - to.B) <= 3 ? to : next;
        }

        /// <summary>Radius of the concave fillets that blend the notch into the top edge of the screen.</summary>
        const float NotchEar = 16f;

        void DrawShadow(RectangleF r, float radius)
        {
            for (int i = 0; i < 4; i++)
            {
                float grow = 1.2f + i * 2.4f;
                var rr = new RectangleF(r.X - grow, r.Y - grow + 2.5f + i, r.Width + grow * 2, r.Height + grow * 2);
                paint.FillRound(rr, radius + grow, Color.FromArgb(Math.Max(0, Theme.ShadowAlpha - i * 5), 0, 0, 0));
            }
        }

        void DrawGlow(DateTime now, RectangleF r, float radius)
        {
            if (now >= glowUntil) return;
            float age = (float)(now - glowStart).TotalSeconds;
            float env = Ease.Clamp01(age / 0.25f) * Ease.Clamp01((float)(glowUntil - now).TotalSeconds / 0.6f);
            float pulse = 0.6f + 0.4f * (float)Math.Sin(age * Math.PI * 2 * 0.8);
            for (int i = 0; i < 5; i++)
            {
                float grow = 1.5f + i * 2.8f;
                var rr = new RectangleF(r.X - grow, r.Y - grow, r.Width + grow * 2, r.Height + grow * 2);
                paint.FillRound(rr, radius + grow, Color.FromArgb((int)(env * pulse * (96 - i * 18)), glowColor));
            }
        }

        void Pulse(Color color, double seconds)
        {
            glowColor = color;
            glowStart = DateTime.UtcNow;
            glowUntil = glowStart.AddSeconds(seconds);
            Kick();
        }

        /// <summary>The bubble body plus a gooey neck while it is detaching from the island.</summary>
        void DrawBubbleShape(float cy, float bx, float br)
        {
            float islandRight = shellRect.Right;
            float gap = (bx - br) - islandRight;
            if (gap < 7f)
            {
                float t = Ease.Clamp01((7f - gap) / 10f);
                float waist = br * 0.75f * t;
                float x0 = islandRight - 6, x1 = bx - br * 0.5f;
                if (x1 > x0 + 1 && waist > 0.8f)
                {
                    float hA = Math.Min(shellRect.Height / 2, 18f) * 0.9f, hB = br * 0.9f, mid = (x0 + x1) / 2;
                    using (var path = new GraphicsPath())
                    {
                        path.AddBezier(x0, cy - hA, mid, cy - waist, mid, cy - waist, x1, cy - hB);
                        path.AddLine(x1, cy - hB, x1, cy + hB);
                        path.AddBezier(x1, cy + hB, mid, cy + waist, mid, cy + waist, x0, cy + hA);
                        path.CloseFigure();
                        g.FillPath(paint.B(bgColor), path);
                    }
                }
            }
            paint.FillCircle(bx, cy, br, bgColor);
        }

        void DrawContent(DateTime now)
        {
            float t = (float)(now - switchedUtc).TotalSeconds;
            float outA = 1 - Ease.OutCubic(t / 0.13f);
            float inA = Ease.OutCubic((t - 0.06f) / 0.26f);
            if (previous != current && outA > 0.01f) DrawView(previous, outA, 1f - (1 - outA) * 0.05f, false, now);
            DrawView(current, inA, 0.93f + 0.07f * inA, inA > 0.85f, now);
        }

        // ---- input ----------------------------------------------------------------------------

        bool InShape(PointF p)
        {
            var s = shellRect;
            s.Inflate(1, 1);
            return s.Contains(p) || (!bubbleRect.IsEmpty && bubbleRect.Contains(p));
        }

        bool CanExpand() { return toast == null || !toast.Interactive; }

        int PointerPage()
        {
            if (!bubbleRect.IsEmpty && bubbleRect.Contains(mouseDip)) return bubblePage;
            return DefaultPage();
        }

        int DefaultPage()
        {
            if (HerdrEnabled && HasBlockedAgent()) return AgentsPage;
            if (unreadNotifs > 0 && NotifEnabled) return NotifPage;
            return 0;
        }

        void Expand(int pg)
        {
            if (toast != null && toast.Interactive) return;
            toast = null;
            toastTimer.Stop();
            expanded = true;
            if (AutoHide && !revealed) Reveal();
            var tabs = IslandTabs();
            if (tabs.Length == 0) return;
            int idx = Array.IndexOf(tabs, pg);
            if (idx < 0) idx = 0;
            page = tabs[idx];
            if (page == SettingsPage) SyncAutoStart();
            if (page == NotifPage || FullScreenSize) MarkNotifsRead();
            if (page == SystemPage || FullScreenSize) ResumeStats();
            pageSpring.Snap(idx);
            Kick();
            SyncVoice();
        }

        void SetPage(int pg)
        {
            if (aiInputActive && pg != page) { aiInput = ""; aiCaret = 0; EndAssistantInput(true); }
            var tabs = IslandTabs();
            if (tabs.Length == 0) return;
            int idx = Array.IndexOf(tabs, pg);
            if (idx < 0) idx = 0;
            page = tabs[idx];
            if (page == SettingsPage) SyncAutoStart();
            if (page == NotifPage) MarkNotifsRead();
            if (page == SystemPage || FullScreenSize) ResumeStats();
            pageSpring.Target = idx;
            Kick();
            SyncVoice();
        }

        /// <summary>Keeps the animated tab strip in sync when a settings toggle hides a tab.</summary>
        void SyncTabIndex()
        {
            var tabs = IslandTabs();
            if (tabs.Length == 0) return;
            int idx = Array.IndexOf(tabs, page);
            if (idx < 0) { page = tabs[0]; idx = 0; }
            pageSpring.Target = idx;
        }

        string HitAt(PointF p)
        {
            for (int i = hits.Count - 1; i >= 0; i--)
                if (hits[i].Rect.Contains(p)) return hits[i].Id;
            return null;
        }

        void PointerEnter()
        {
            pointerInside = true;
            leaveTimer.Stop();
            // The user is back: once they leave again, the island can collapse as usual.
            aiHoldUntil = DateTime.MinValue;
            if (!expanded && !notchDragPending && !notchDragging) { hoverTimer.Stop(); hoverTimer.Start(); }
        }

        void PointerLeave()
        {
            pointerInside = false;
            hoverTimer.Stop();
            leaveTimer.Stop();
            if (notchDragPending || notchDragging) return;
            leaveTimer.Start();
            if (hoverId != null) { hoverId = null; Kick(); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (videoRecording) return; // a stray cursor must not open or close panels mid-take
            if (priorityDragId != null)
            {
                UpdatePriorityDrag((e.Y / scale - hitOrigin.Y) / Math.Max(0.01f, hitScale));
                return;
            }
            if (notchDragPending)
            {
                if (!notchButtonDown)
                {
                    EndNotchDrag();
                    return;
                }
                var c = Cursor.Position;
                if (!notchDragging && Math.Abs(c.X - notchDragStart.X) + Math.Abs(c.Y - notchDragStart.Y) >= 6)
                {
                    notchDragging = true;
                    hoverTimer.Stop();
                    leaveTimer.Stop();
                    hoverId = null;
                    Cursor = Cursors.SizeAll;
                    if (Environment.GetEnvironmentVariable("NOTCH_DEBUG_DRAG") == "1")
                        Log.Write("drag: begin at " + c);
                }
                if (notchDragging)
                {
                    SnapNotchToCursor();
                    return;
                }
            }
            mouseDip = new PointF(e.X / scale, e.Y / scale);
            if (TryDragOut(mouseDip)) return;
            bool inside = InShape(mouseDip);
            if (inside && !pointerInside) PointerEnter();
            else if (!inside && pointerInside) { PointerLeave(); return; }
            string id = inside ? HitAt(mouseDip) : null;
            if (id != hoverId) { hoverId = id; Kick(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (videoRecording) return;
            if (priorityDragId != null) return; // Capture keeps the drag alive outside the island
            if (pointerInside) PointerLeave();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (Environment.GetEnvironmentVariable("NOTCH_DEBUG_DRAG") == "1")
                Log.Write("drag: raw down " + e.Button + " at " + e.X + "," + e.Y);
            if (e.Button == MouseButtons.Left)
            {
                var p = new PointF(e.X / scale, e.Y / scale);
                pressedId = HitAt(p);
                // Dragging a row of the notch priority list reorders it; the list only exists in Settings.
                if (expanded && page == SettingsPage && pressedId != null && pressedId.StartsWith("prio:", StringComparison.Ordinal))
                {
                    if (BeginPriorityDrag(pressedId.Substring(5), p.Y))
                    {
                        hoverId = null;
                        return;
                    }
                }
                ArmShelfDrag(pressedId, p);
                // A press on empty notch space can become a drag: moving it snaps the island to the
                // closest of the allowed anchors (monitor × left/centre/right).
                if (!expanded && !videoRecording && (pressedId == null || pressedId == "pinOpen") && CanExpand() && InShape(p))
                {
                    notchDragPending = true;
                    notchButtonDown = true;
                    notchDragStart = Cursor.Position;
                    Capture = true;
                    if (Environment.GetEnvironmentVariable("NOTCH_DEBUG_DRAG") == "1")
                        Log.Write("drag: down at " + notchDragStart + " hit=" + (pressedId ?? "-") + " inside=" + InShape(p));
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (priorityDragId != null)
            {
                if (e.Button == MouseButtons.Left) DropPriorityRow();
                else ResetPriorityDrag();
                pressedId = null;
                dragCandidate = null;
                return;
            }
            var p = new PointF(e.X / scale, e.Y / scale);
            if (e.Button == MouseButtons.Right)
            {
                menu.Show(Control.MousePosition);
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            notchButtonDown = false;
            if (notchDragging)
            {
                EndNotchDrag();
                pressedId = null;
                dragCandidate = null;
                return;
            }
            if (notchDragPending)
            {
                notchDragPending = false;
                if (Capture) Capture = false;
            }
            string id = HitAt(p);
            if (id != null && id == pressedId)
            {
                foreach (var h in hits)
                {
                    if (h.Id != id) continue;
                    try { h.Action(); } catch (Exception ex) { Log.Write("action " + id + ": " + ex.Message); }
                    break;
                }
            }
            else if (id == null && !expanded && InShape(p) && CanExpand())
            {
                hoverTimer.Stop();
                Expand(PointerPage());
            }
            pressedId = null;
            dragCandidate = null;
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (priorityDragId != null && !Capture) ResetPriorityDrag();
            if (!Capture && (notchDragPending || notchDragging))
            {
                bool wasDragging = notchDragging;
                notchDragPending = false;
                notchDragging = false;
                notchButtonDown = false;
                Cursor = Cursors.Default;
                if (wasDragging)
                {
                    settings.Save();
                    pointerInside = false;
                    hoverId = null;
                }
                Kick();
            }
        }

        /// <summary>Finds the closest allowed anchor: the monitor under the cursor and its left, centre or right slot.</summary>
        void SnapNotchToCursor()
        {
            var screen = Screen.FromPoint(Cursor.Position);
            if (screen == null) return;
            float half = Math.Min(Math.Max(1f, lastWindowPx.Width / 2f), screen.Bounds.Width / 2f);
            float left = screen.Bounds.Left + half;
            float center = screen.Bounds.Left + screen.Bounds.Width / 2f;
            float right = screen.Bounds.Right - half;
            int x = Cursor.Position.X;
            float dl = Math.Abs(x - left), dc = Math.Abs(x - center), dr = Math.Abs(x - right);
            string position = dl <= dc && dl <= dr ? "left" : dr <= dc ? "right" : "center";

            bool monitorChanged = !string.Equals(settings.Get("monitor", ""), screen.DeviceName, StringComparison.OrdinalIgnoreCase);
            bool positionChanged = NotchPosition != position;
            if (!monitorChanged && !positionChanged) return;
            settings.Set("monitor", screen.DeviceName);
            settings.Set("position", position);
            if (Environment.GetEnvironmentVariable("NOTCH_DEBUG_DRAG") == "1")
                Log.Write("drag: snap " + screen.DeviceName + " " + position + " at " + Cursor.Position);
            if (monitorChanged) UpdateMonitor();
            Kick();
        }

        void EndNotchDrag()
        {
            bool wasDragging = notchDragging;
            notchDragPending = false;
            notchDragging = false;
            notchButtonDown = false;
            if (Capture) Capture = false;
            Cursor = Cursors.Default;
            if (!wasDragging) return;
            settings.Save();
            // The island may have jumped away from the pointer: let the next mouse move decide.
            pointerInside = false;
            hoverId = null;
            Kick();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (expanded && page == ClipboardPage)
            {
                ScrollClipboard(e.Delta);
                return;
            }
            if (expanded && page == NotifPage)
            {
                ScrollNotifs(e.Delta);
                return;
            }
            if (expanded && page == AgendaPage)
            {
                ScrollAgenda(e.Delta);
                return;
            }
            if (expanded && page == AgentsPage)
            {
                ScrollAgents(e.Delta);
                return;
            }
            // The assistant never scrolls: its answers are brief and auto-fit.
            if (expanded && page == AssistantPage) return;
            volume = Ease.Clamp01(volume + e.Delta / 120f * 0.04f);
            volumeBar.Target = volume;
            audio.SetVolume(volume);
        }

        // ---- system events --------------------------------------------------------------------

        void OnMedia(MediaInfo m)
        {
            if (mediaInfo.TrackKey.StartsWith("demo")) { demoSavedMedia = m; return; } // the demo restores it afterwards
            var prev = mediaInfo;
            // Short clips (YouTube ads, previews) should not announce themselves as a new song.
            bool shortClip = m.DurationMs > 0 && m.DurationMs < 31000;
            if (m.Present && m.TrackKey != prev.TrackKey && mediaSeen && m.Title.Length > 0 && !shortClip) pendingTrackToast = m.TrackKey;
            if (!m.Present) pendingTrackToast = null; // a vanished session must not fire later
            mediaInfo = m;
            SyncLyricsTrack();
            if (m.Present) mediaSeen = true;
            if (pendingTrackToast != null && pendingTrackToast == m.TrackKey && m.Playing)
            {
                pendingTrackToast = null;
                // A browser session that flaps in and out would otherwise announce the same track forever.
                bool repeated = m.TrackKey == lastTrackToastKey && (DateTime.UtcNow - lastTrackToastUtc).TotalMinutes < TrackToastRepeatMinutes;
                if (!expanded && !repeated && settings.GetBool("media.toast", true))
                {
                    lastTrackToastKey = m.TrackKey;
                    lastTrackToastUtc = DateTime.UtcNow;
                    Log.Write("track toast: " + m.App + " · " + (m.Artist.Length > 0 ? m.Artist + " - " : "") + m.Title);
                    ShowToast(View.Track, 3.4, 1, false);
                }
            }
            Kick();
        }

        void OnVolume(float level, bool mute, bool initial)
        {
            volume = level;
            muted = mute;
            volumeBar.Target = level;
            if (initial || !volumeKnown)
            {
                volumeKnown = true;
                volumeBar.Snap(level);
                return;
            }
            if (expanded) volumeHudUntil = DateTime.UtcNow.AddSeconds(1.3);
            else ShowToast(View.Volume, 1.6, 1, false, true); // a direct user action: show it even while hidden
            Kick();
        }

        void OnPrivacy(string[] mic, string[] cam)
        {
            string newMic = null, newCam = null;
            foreach (var a in mic) if (Array.IndexOf(micApps, a) < 0) { newMic = a; break; }
            foreach (var a in cam) if (Array.IndexOf(camApps, a) < 0) { newCam = a; break; }
            micApps = mic;
            camApps = cam;
            if (newCam != null || newMic != null)
            {
                var t = ShowToast(View.Privacy, 3.0, 2, false);
                if (t != null)
                {
                    t.Flag = newCam != null;
                    t.Title = newCam ?? newMic;
                }
            }
            Kick();
        }

        int batterySecondsLeft = -1;

        void ReadPower()
        {
            bool hb, ac, saver; int level, secondsLeft;
            Native.ReadPower(out hb, out ac, out level, out saver, out secondsLeft);
            batterySecondsLeft = secondsLeft;
            if (!powerKnown)
            {
                powerKnown = true;
                hasBattery = hb; onAc = ac; battery = level;
                CheckSaver(saver);
                return;
            }
            bool acChanged = ac != onAc;
            int prevLevel = battery;
            hasBattery = hb; onAc = ac; battery = level;
            CheckSaver(saver);
            if (!hb) return;
            if (acChanged)
            {
                var t = ShowToast(View.Charge, 3.2, 2, false);
                if (t != null) { t.Flag = ac; t.Data = ac ? "plug" : "unplug"; }
                if (ac) { Pulse(Theme.Green, 1.8); }
            }
            else if (ac && level >= 100 && prevLevel < 100)
            {
                var t = ShowToast(View.Charge, 4.5, 2, false);
                if (t != null) { t.Flag = true; t.Data = "full"; }
            }
            else if (!ac && ((prevLevel > 20 && level <= 20) || (prevLevel > 10 && level <= 10) || (prevLevel > 5 && level <= 5)))
            {
                ShowToast(View.LowBattery, level <= 5 ? 7 : 4.5, level <= 5 ? 3 : 2, false);
                Pulse(Theme.Red, level <= 5 ? 4 : 2.5);
            }
            Kick();
        }

        void CheckFullscreen()
        {
            bool fs = Native.IsFullscreenOnMonitor(monitorHandle);
            if (Environment.GetEnvironmentVariable("NOTCH_IGNORE_FULLSCREEN") == "1") fs = false; // development aid
            if (!fs && windowShown)
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            if (fs == fullscreen) return;
            fullscreen = fs;
            if (fs && !PinOpen) expanded = false;
            Kick();
        }

        void ClockTick()
        {
            var local = DateTime.Now;
            if (prayers == null || prayers.Day != local.Date) SetupPrayers(); // coordinates for the weather
            if (mediaInfo.Present) SyncLyricsTrack(); // late durations and retries after a busy server
            MaybeRefreshWeather();
            MaybeRefreshIcal();
            CheckMeetings();
            CheckRain();
            CheckNotifPoll();
            CheckAutoStart();

            string minute = local.ToString("HHmm", Inv);
            bool redraw = minute != lastMinute;
            lastMinute = minute;
            if (expanded || DesiredView() != current) redraw = true;
            if (redraw || current == View.Pinned || current == View.MeetingSoon) Kick();
        }

        void CheckAdzan(DateTime local)
        {
            if (prayers == null || !settings.GetBool("prayer.notify", true)) return;
            foreach (int i in PrayerCalc.Adzan)
            {
                DateTime t = prayers.Times[i];
                if (local < t || local >= t.AddMinutes(2)) continue;
                string key = t.ToString("yyyyMMddHHmm", Inv) + i;
                if (key == notifiedAdzan) continue;
                notifiedAdzan = key;
                var ts = ShowToast(View.Adzan, 30, 3, true);
                if (ts != null)
                {
                    ts.Title = PrayerCalc.Names[i];
                    ts.Detail = Hm(t);
                }
                Chime.Adzan();
                Pulse(Theme.Prayer, 4);
            }
        }

        void SetupPrayers()
        {
            if (!settings.Has("lat") || !settings.Has("lon"))
            {
                prayers = null;
                if ((DateTime.UtcNow - lastLocateUtc).TotalMinutes > 10) DetectLocation(false);
                return;
            }
            prayers = PrayerSchedule.For(DateTime.Now, settings.GetDouble("lat", 0), settings.GetDouble("lon", 0),
                                         settings.Get("city", ""), settings.GetInt("prayer.ihtiyat", 2));
        }

        void DetectLocation(bool announce)
        {
            if (locating) return;
            locating = true;
            lastLocateUtc = DateTime.UtcNow;
            Kick();
            ThreadPool.QueueUserWorkItem(delegate
            {
                var r = LocationService.Detect();
                Post(() =>
                {
                    locating = false;
                    if (r == null)
                    {
                        if (announce) ShowInfo(Theme.IconPin, Theme.Red, "No se pudo detectar la ubicación", "revisa la conexión");
                        Kick();
                        return;
                    }
                    settings.Set("lat", r.Lat.ToString("0.0000", Inv));
                    settings.Set("lon", r.Lon.ToString("0.0000", Inv));
                    settings.Set("city", r.City);
                    settings.Set("bmkg.adm4", ""); // re-resolve the weather station for the new place
                    nextWeatherUtc = DateTime.MinValue;
                    settings.Save();
                    SetupPrayers();
                    if (announce) ShowInfo(Theme.IconPin, Theme.Prayer, "Ubicación", r.City);
                    Kick();
                });
            });
        }

        // ---- toasts ---------------------------------------------------------------------------

        Toast ShowToast(View v, double seconds, int priority, bool interactive, bool force = false)
        {
            var now = DateTime.UtcNow;
            if (toast != null && toast.Priority > priority) return null;
            // While hidden, only things worth interrupting for drop the island down (charger, mic, timer, adzan).
            if (AutoHide && !revealed && !force && !demoActive && priority < 2) return null;
            if (expanded)
            {
                if (priority < 3) return null;
                expanded = false;
            }
            bool same = toast != null && toast.View == v;
            var t = same ? toast : new Toast();
            t.View = v;
            t.Priority = priority;
            t.Interactive = interactive;
            if (!same) t.Shown = now;
            toast = t;
            toastTimer.Stop();
            toastTimer.Interval = Math.Max(1, (int)(seconds * 1000));
            toastTimer.Start();
            Kick();
            // Callers fill in Title/Detail/Data as soon as this returns. Re-measure on the next
            // message-loop turn so the island widens for the real text instead of the empty toast.
            Post(Kick);
            return t;
        }

        void ShowInfo(char glyph, Color color, string title, string detail, bool force = false)
        {
            var t = ShowToast(View.Info, 2.8, 1, false, force);
            if (t == null) return;
            t.Glyph = glyph;
            t.Color = color;
            t.Title = title;
            t.Detail = detail;
        }

        void DismissToast()
        {
            toastTimer.Stop();
            toast = null;
            Kick();
        }

        // ---- pomodoro actions -------------------------------------------------------------------

        void ToggleTimer()
        {
            if (pomo.Running) pomo.Pause(DateTime.UtcNow);
            else pomo.Start(DateTime.UtcNow);
            SavePomo();
            Kick();
        }

        void SavePomo()
        {
            pomo.Save(settings);
            settings.Save();
        }

        // ---- tray -----------------------------------------------------------------------------

        void BuildTray()
        {
            menu = new ContextMenuStrip();
            var title = new ToolStripMenuItem("RA_MeSiAs's Notch") { Enabled = false };
            autoStartItem = new ToolStripMenuItem("Iniciar con Windows", null, delegate { SetAutoStart(!AutoStart.Enabled); });
            visualizerItem = new ToolStripMenuItem("Visualizador", null, delegate
            {
                settings.Set("visualizer", !settings.GetBool("visualizer", true));
                settings.Save();
                Kick();
            });
            locationItem = new ToolStripMenuItem("Ubicación del tiempo");
            locationItem.DropDownItems.Add("Detectar de nuevo", null, delegate { DetectLocation(true); });
            locationItem.DropDownItems.Add("Editar settings.ini", null, delegate
            {
                settings.Save();
                try { Process.Start("notepad.exe", "\"" + settings.FilePath + "\""); }
                catch (Exception ex) { Log.Write("notepad: " + ex.Message); }
            });
            locationItem.DropDownItems.Add("Recargar ajustes", null, delegate
            {
                settings.Load();
                SyncAutoStart();
                SyncTabIndex();
                AllowDrop = ShelfEnabled;
                SetupPrayers();
                Kick();
            });
            var openSettings = new ToolStripMenuItem("Ajustes", null, delegate { revealed = AutoHide; Expand(SettingsPage); });
            var exit = new ToolStripMenuItem("Salir", null, delegate { Close(); });

            menu.Items.AddRange(new ToolStripItem[] {
                title, new ToolStripSeparator(), openSettings, autoStartItem, visualizerItem, locationItem,
                new ToolStripSeparator(), exit });
            menu.Opening += delegate
            {
                try { autoStartItem.Checked = AutoStart.Enabled; } catch { }
                visualizerItem.Checked = settings.GetBool("visualizer", true);
                string city = settings.Get("city", "");
                locationItem.Text = "Ubicación: " + (city.Length > 0 ? city : "sin detectar");
            };

            trayIcon = MakeTrayIcon();
            tray = new NotifyIcon { Icon = trayIcon, Text = "RA_MeSiAs's Notch", ContextMenuStrip = menu, Visible = true };
        }

        static Icon MakeTrayIcon()
        {
            try
            {
                var appIcon = Icon.ExtractAssociatedIcon(System.Windows.Forms.Application.ExecutablePath);
                if (appIcon != null) return appIcon;
            }
            catch (Exception ex) { Log.Write("tray icon: " + ex.Message); }
            using (var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            {
                using (var gr = Graphics.FromImage(bmp))
                {
                    gr.SmoothingMode = SmoothingMode.AntiAlias;
                    var pill = new RectangleF(2, 9, 28, 14);
                    using (var path = Theme.Round(pill, 7))
                    using (var lg = new LinearGradientBrush(pill, Color.FromArgb(255, 72, 220, 170), Color.FromArgb(255, 150, 120, 255), 0f))
                        gr.FillPath(lg, path);
                    gr.FillEllipse(Brushes.White, 20, 12.5f, 7, 7);
                }
                IntPtr h = bmp.GetHicon();
                var icon = (Icon)Icon.FromHandle(h).Clone();
                Native.DestroyIcon(h);
                return icon;
            }
        }
    }
}
