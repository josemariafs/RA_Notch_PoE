using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using WinTimer = System.Windows.Forms.Timer;

namespace Gili
{
    /// <summary>
    /// The Monitoring tab: FPS of the foreground game plus CPU, memory and network use.
    /// The full sample runs while the tab is visible; the FPS counter keeps running when the
    /// collapsed notch may show it, so the priority order can switch to a game on its own.
    /// </summary>
    partial class IslandForm
    {
        [StructLayout(LayoutKind.Sequential)]
        struct FILETIME { public uint Low, High; public ulong Value { get { return ((ulong)High << 32) | Low; } } }

        [StructLayout(LayoutKind.Sequential)]
        class MEMORYSTATUSEX
        {
            public uint dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            public uint dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX buffer);

        const int History = 60;
        static readonly Color CpuColor = Color.FromArgb(255, 255, 140, 90), RamColor = Color.FromArgb(255, 170, 140, 255),
                              DownColor = Color.FromArgb(255, 90, 176, 255), GpuColor = Color.FromArgb(255, 120, 220, 255);
        readonly WinTimer statsTimer = new WinTimer { Interval = 1000 };
        readonly FpsMonitor fps = new FpsMonitor();
        readonly GpuMonitor gpu = new GpuMonitor();
        readonly Queue<float> fpsHistory = new Queue<float>(), cpuHistory = new Queue<float>(),
                              ramHistory = new Queue<float>(), netHistory = new Queue<float>(), gpuHistory = new Queue<float>();
        readonly List<FpsSample> otherGames = new List<FpsSample>();
        ulong lastIdle, lastKernel, lastUser;
        long lastRx = -1;
        DateTime lastNetSample;
        float cpuLoad, downBps, gpuLoad;
        double ramUsedGb;
        int gamePid = -1;
        float gameFps, gameAverage;
        bool gameFullscreen;
        string gameName = "";
        FrameStats frameStats;
        bool statsPrimed;

        void StartStats()
        {
            statsTimer.Tick += delegate
            {
                // The FPS counter also runs while the collapsed notch waits for a game: that is how
                // the priority order can switch to FPS on its own. CPU/RAM/GPU are needed while the
                // Monitoring page is on screen or when Monitoring is the winning notch summary.
                if (!StatsWanted()) { StopStats(); return; }
                string before = NotchWinner();
                if (!fps.Running) fps.Start();
                if (MonitoringVisible() || NotchWinner() == "fps") SampleStats();
                SampleFps();
                // Repaint when the chosen source changed, when the FPS number is on screen, or when
                // the Monitoring page is open. The state watch also catches the media pause timeout.
                string after = NotchWinner();
                if (MonitoringVisible() || after == "fps" || after != before || DesiredView() != current) Kick();
            };
        }

        bool MonitoringVisible()
        {
            return expanded && (page == SystemPage || FullScreenSize);
        }

        /// <summary>True while the Monitoring page is open or the collapsed notch can show FPS.</summary>
        bool StatsWanted()
        {
            if (MonitoringVisible()) return true;
            foreach (string source in NotchOrder()) if (source == "fps") return true;
            return false;
        }

        void StopStats()
        {
            if (statsTimer.Enabled) statsTimer.Stop();
            statsPrimed = false;
            fps.Stop();
            gamePid = -1;
            gameFps = gameAverage = 0;
            gameFullscreen = false;
            gameName = "";
            frameStats = null;
            fpsHistory.Clear();
            otherGames.Clear();
            Kick();
        }

        /// <summary>Called when the Monitoring tab becomes visible.</summary>
        void ResumeStats()
        {
            if (!StatsWanted()) { StopStats(); return; }
            if (!statsTimer.Enabled)
            {
                SampleStats(); // prime the counters so the first visible numbers are real
                statsTimer.Start();
            }
            if (!fps.Running) fps.Start();
            Kick();
        }

        void SampleStats()
        {
            try
            {
                FILETIME idle, kernel, user;
                if (GetSystemTimes(out idle, out kernel, out user))
                {
                    if (statsPrimed)
                    {
                        double di = idle.Value - lastIdle, dk = kernel.Value - lastKernel, du = user.Value - lastUser;
                        double total = dk + du; // kernel time includes idle time
                        cpuLoad = total > 0 ? (float)Math.Max(0, Math.Min(1, (total - di) / total)) : 0;
                    }
                    lastIdle = idle.Value; lastKernel = kernel.Value; lastUser = user.Value;
                }

                var mem = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(mem)) ramUsedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / 1073741824.0;

                long rx = 0;
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    rx += nic.GetIPStatistics().BytesReceived;
                }
                var now = DateTime.UtcNow;
                if (statsPrimed && lastRx >= 0)
                {
                    double secs = Math.Max(0.2, (now - lastNetSample).TotalSeconds);
                    downBps = (float)Math.Max(0, (rx - lastRx) / secs);
                }
                lastRx = rx; lastNetSample = now;
                statsPrimed = true;

                gpu.Sample();
                gpuLoad = gpu.Usage;
                EnqueueHistory(cpuHistory, cpuLoad);
                EnqueueHistory(ramHistory, (float)ramUsedGb);
                EnqueueHistory(netHistory, downBps);
                EnqueueHistory(gpuHistory, gpuLoad);
            }
            catch (Exception ex) { Log.Write("stats: " + ex.Message); }
        }

        static void EnqueueHistory(Queue<float> history, float value)
        {
            history.Enqueue(value);
            while (history.Count > History) history.Dequeue();
        }

        static float HistoryMax(Queue<float> history, int window, float floor)
        {
            int skip = Math.Max(0, history.Count - window);
            float max = floor;
            int index = 0;
            foreach (float value in history)
            {
                if (index++ < skip) continue;
                max = Math.Max(max, value);
            }
            return max * 1.15f;
        }

        static string Speed(float bytesPerSecond)
        {
            double bits = bytesPerSecond * 8;
            if (bits >= 1e6) return (bits / 1e6).ToString(bits >= 1e8 ? "0" : "0.0").Replace('.', ',') + " Mbps";
            if (bits >= 1e3) return (bits / 1e3).ToString("0") + " Kbps";
            return "0 Kbps";
        }

        static string Gb(double gb) { return gb.ToString(gb >= 100 ? "0" : "0.0").Replace('.', ',') + " GB"; }

        // ---- page -----------------------------------------------------------------------------------

        static readonly string[] DesktopApps =
        {
            "explorer", "dwm", "shellexperiencehost", "startmenuexperiencehost", "textinputhost",
            "searchhost", "applicationframehost", "systemsettings", "taskmgr", "opera", "chrome",
            "msedge", "firefox", "brave", "vivaldi", "discord", "spotify", "steam", "steamwebhelper",
            "mailclient", "razerappengine", "nzxt cam", "streamdock", "opacitywnd",
            "ramesiasnotch", "windowsterminal", "wt", "code", "code-insiders", "devenv",
            "powershell", "pwsh", "cmd", "conhost", "opencode", "nvidia app"
        };

        static bool IsDesktopApp(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            name = name.ToLowerInvariant();
            foreach (string app in DesktopApps) if (name == app) return true;
            return false;
        }

        static string ProcessName(int pid)
        {
            try { return Process.GetProcessById(pid).ProcessName; }
            catch (Exception) { return "PID " + pid; }
        }

        static int ForegroundPid()
        {
            IntPtr h = Native.GetForegroundWindow();
            if (h == IntPtr.Zero) return -1;
            uint pid;
            Native.GetWindowThreadProcessId(h, out pid);
            if (pid == 0 || pid == (uint)Process.GetCurrentProcess().Id) return -1;
            return (int)pid;
        }

        static Color FpsColor(float value)
        {
            if (value >= 50) return Theme.Green;
            if (value >= 30) return Theme.Orange;
            if (value > 0) return Theme.Red;
            return Theme.Faint;
        }

        /// <summary>Jitter mood: 0 happy, 1 neutral, 2 sad, 3 crying.</summary>
        static int JitterMood(float jitter)
        {
            if (jitter <= 1.0f) return 0;
            if (jitter <= 2.5f) return 1;
            if (jitter <= 5.0f) return 2;
            return 3;
        }

        static Color MoodColor(int mood)
        {
            if (mood == 0) return Theme.Green;
            if (mood == 1) return Color.FromArgb(255, 205, 205, 215);
            if (mood == 2) return Theme.Orange;
            return Theme.Red;
        }

        void DrawMoodFace(RectangleF r, int mood)
        {
            Color c = MoodColor(mood);
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            float rad = Math.Min(r.Width, r.Height) / 2f;
            paint.FillCircle(cx, cy, rad, Theme.WithAlpha(c, 0.16f));
            float eye = Math.Max(0.8f, rad * 0.16f);
            paint.FillCircle(cx - rad * 0.34f, cy - rad * 0.2f, eye, c);
            paint.FillCircle(cx + rad * 0.34f, cy - rad * 0.2f, eye, c);

            var mouth = new RectangleF(cx - rad * 0.5f, cy - rad * 0.05f, rad, rad * 0.75f);
            var pen = paint.P(Theme.WithAlpha(c, 0.9f), Math.Max(1f, rad * 0.12f));
            if (mood == 0) paint.G.DrawArc(pen, mouth, 20, 140);        // smile
            else if (mood == 1) paint.G.DrawLine(pen, cx - rad * 0.35f, cy + rad * 0.32f, cx + rad * 0.35f, cy + rad * 0.32f);
            else paint.G.DrawArc(pen, mouth, 200, 140);                 // frown
            if (mood == 3)
            {
                Color tear = Color.FromArgb(220, 120, 200, 255);
                paint.FillCircle(cx - rad * 0.34f, cy + rad * 0.12f, rad * 0.13f, tear);
                paint.FillCircle(cx + rad * 0.34f, cy + rad * 0.12f, rad * 0.13f, tear);
            }
        }

        static readonly string[] MonitorMetricKeys = { "fps", "cpu", "ram", "net", "gpu", "low1", "low01", "jitter", "fpsgraph" };

        bool IsMetricKey(string metric)
        {
            for (int i = 0; i < MonitorMetricKeys.Length; i++)
                if (MonitorMetricKeys[i] == metric) return true;
            return false;
        }

        /// <summary>Up to three Monitoring tiles shown in the collapsed notch.</summary>
        List<string> MonitorMetrics
        {
            get
            {
                string raw = settings.Get("monitor.pins", "");
                if (raw.Length == 0)
                {
                    raw = settings.Get("monitor.pin", "fps");
                    if (raw == "auto") raw = "fps";
                }

                var list = new List<string>();
                foreach (string part in raw.Split(','))
                {
                    string metric = part.Trim();
                    if (IsMetricKey(metric) && !list.Contains(metric) && list.Count < 3) list.Add(metric);
                }
                if (list.Count == 0) list.Add("fps");
                if (list.Contains("fps"))
                {
                    list.Remove("fps");
                    list.Insert(0, "fps");
                }
                return list;
            }
        }

        bool IsMetricSelected(string metric)
        {
            return MonitorMetrics.Contains(metric);
        }

        /// <summary>First selected datum; used by the Minimal shape.</summary>
        string MonitorMetric
        {
            get { return MonitorMetrics[0]; }
        }

        float MonitorTitleSize
        {
            get
            {
                List<string> list = MonitorMetrics;
                if (list.Count > 1) return 11.5f;
                string metric = list[0];
                return (metric == "fps" || metric == "auto") && gamePid > 0 ? 14f : 12f;
            }
        }

        int FrameWindowSeconds
        {
            get
            {
                int s = settings.GetInt("monitor.window", 60);
                return s == 10 || s == 30 || s == 60 ? s : 60;
            }
        }

        void SelectWindow(int seconds)
        {
            if (seconds != 10 && seconds != 30 && seconds != 60) return;
            settings.Set("monitor.window", seconds);
            settings.Save();
            if (gamePid > 0) frameStats = fps.StatsFor(gamePid, seconds);
            int skip = Math.Max(0, fpsHistory.Count - seconds);
            float sum = 0;
            int used = 0, index = 0;
            foreach (float value in fpsHistory)
            {
                if (index++ < skip) continue;
                sum += value;
                used++;
            }
            if (used > 0) gameAverage = sum / used;
            Kick();
        }

        void SelectMetric(string metric)
        {
            if (!IsMetricKey(metric)) return;

            var list = MonitorMetrics;
            if (list.Contains(metric))
            {
                if (list.Count > 1) list.Remove(metric);
            }
            else if (list.Count < 3)
            {
                list.Add(metric);
            }

            settings.Set("monitor.pins", string.Join(",", list.ToArray()));
            settings.Save();
            Kick();
        }

        void MonitorBadge(out string number, out string label)
        {
            MetricValue(MonitorMetric, out number, out label);
        }

        void MetricValue(string metric, out string number, out string label)
        {
            if (metric == "auto") metric = gamePid > 0 ? "fps" : "cpu";
            switch (metric)
            {
                case "fps":
                    number = gamePid > 0 ? ((int)Math.Round(gameFps)).ToString() : "—";
                    label = "FPS";
                    break;
                case "ram":
                    number = ramUsedGb.ToString("0.0").Replace('.', ',');
                    label = "GB RAM";
                    break;
                case "net":
                    double bits = downBps * 8;
                    if (bits >= 1e6)
                    {
                        number = (bits / 1e6).ToString(bits >= 1e8 ? "0" : "0.0").Replace('.', ',');
                        label = "Mbps";
                    }
                    else if (bits >= 1e3)
                    {
                        number = (bits / 1e3).ToString("0");
                        label = "Kbps";
                    }
                    else
                    {
                        number = "0";
                        label = "Kbps";
                    }
                    break;
                case "gpu":
                    number = gpu.Available ? ((int)Math.Round(gpuLoad * 100)) + "%" : "—";
                    label = "GPU";
                    break;
                case "low1":
                    number = frameStats != null ? ((int)Math.Round(frameStats.OnePercentLow)).ToString() : "—";
                    label = "1% LOW";
                    break;
                case "low01":
                    number = frameStats != null ? ((int)Math.Round(frameStats.PointOnePercentLow)).ToString() : "—";
                    label = "0,1%";
                    break;
                case "jitter":
                    number = frameStats != null ? frameStats.JitterMs.ToString("0.0").Replace('.', ',') : "—";
                    label = "JITTER";
                    break;
                case "fpsgraph":
                    number = gamePid > 0 ? ((int)Math.Round(gameFps)).ToString() : "—";
                    label = "FPS";
                    break;
                default:
                    number = ((int)Math.Round(cpuLoad * 100)) + "%";
                    label = "CPU";
                    break;
            }
        }

        Color MetricColor(string metric)
        {
            switch (metric)
            {
                case "fps": return gamePid > 0 ? FpsColor(gameFps) : Theme.Sub;
                case "cpu": return CpuColor;
                case "ram": return RamColor;
                case "net": return DownColor;
                case "gpu": return GpuColor;
                case "low1": return Theme.Orange;
                case "low01": return Theme.Red;
                case "jitter": return frameStats != null ? MoodColor(JitterMood(frameStats.JitterMs)) : Theme.DefaultAccent;
                case "fpsgraph": return gamePid > 0 ? FpsColor(gameFps) : Theme.Sub;
                default: return Theme.DefaultAccent;
            }
        }

        string MetricSummary(string metric)
        {
            string number, label;
            MetricValue(metric, out number, out label);
            switch (metric)
            {
                case "fps": return number + " FPS";
                case "cpu": return "CPU " + number;
                case "ram": return "RAM " + number + " GB";
                case "net": return "↓ " + number + " " + label;
                case "gpu": return "GPU " + number;
                case "low1": return "1% " + number;
                case "low01": return "0,1% " + number;
                case "jitter": return "Jitter";
                case "fpsgraph": return "Gráfico";
                default: return label + " " + number;
            }
        }

        string MonitorSummaryText()
        {
            var parts = new List<string>();
            foreach (string metric in MonitorMetrics) parts.Add(MetricSummary(metric));
            return string.Join(" · ", parts.ToArray());
        }

        void SampleFps()
        {
            var samples = fps.Sample();
            if (samples == null) return;

            int pid = ForegroundPid();
            FpsSample current = null;
            foreach (var sample in samples)
            {
                if (sample.Pid == pid) { current = sample; break; }
            }

            bool fullscreen = pid > 0 && Native.IsFullscreenOnMonitor(monitorHandle);
            bool desktop = pid <= 0 || (IsDesktopApp(ProcessName(pid)) && !fullscreen);
            // A foreground app only becomes the monitored one when it is actually presenting.
            // Once it is, a pause keeps its name on screen with 0 FPS instead of flickering away.
            if (!desktop && (current != null || pid == gamePid))
            {
                if (pid != gamePid)
                {
                    gamePid = pid;
                    gameName = current != null ? current.Name : ProcessName(pid);
                    fpsHistory.Clear();
                }
                if (current != null) gameName = current.Name;
                gameFullscreen = fullscreen;
                gameFps = current != null ? current.Fps : 0;
                fpsHistory.Enqueue(gameFps);
                while (fpsHistory.Count > History) fpsHistory.Dequeue();
                int window = FrameWindowSeconds;
                int skip = Math.Max(0, fpsHistory.Count - window);
                float sum = 0;
                int used = 0, index = 0;
                foreach (float value in fpsHistory)
                {
                    if (index++ < skip) continue;
                    sum += value;
                    used++;
                }
                gameAverage = used > 0 ? sum / used : 0;
            }
            else
            {
                gamePid = -1;
                gameFps = gameAverage = 0;
                gameFullscreen = false;
                gameName = "";
                fpsHistory.Clear();
            }
            frameStats = gamePid > 0 && current != null ? fps.StatsFor(gamePid, FrameWindowSeconds) : null;

            otherGames.Clear();
            foreach (var sample in samples)
            {
                if (sample.Pid == gamePid || sample.Fps < 5f || IsDesktopApp(sample.Name)) continue;
                otherGames.Add(sample);
                if (otherGames.Count == 2) break;
            }
        }

        void DrawStatCard(RectangleF r, string metric, string label, string value, string extra,
                          Color accent, Queue<float> history, float max, int window)
        {
            bool selected = IsMetricSelected(metric);
            paint.FillRound(r, 11, selected ? Theme.WithAlpha(accent, 0.13f) : Hover("mon." + metric) ? Theme.FillHover : Theme.Fill);
            if (selected)
            {
                using (var path = Theme.Round(r, 11))
                using (var pen = new Pen(Theme.WithAlpha(accent, 0.7f * paint.Alpha), 1f))
                    paint.G.DrawPath(pen, path);
            }
            paint.FillCircle(r.X + 10, r.Y + 11, 2.8f, accent);
            paint.Text(label, Theme.Ui(9.5f), Theme.Faint, r.X + 17, r.Y + 11);
            if (!string.IsNullOrEmpty(extra))
                paint.TextRight(extra, Theme.Ui(8f), Theme.Faint, r.Right - 9, r.Y + 11);
            paint.Text(value, Theme.Semi(11.5f), Theme.Text, r.X + 10, r.Y + 25, r.Width - 20, StringAlignment.Near);
            DrawStatSpark(new RectangleF(r.X + 10, r.Y + 40, r.Width - 20, r.Height - 48), history, max, accent, window);
            AddHit(r, "mon." + metric, delegate { SelectMetric(metric); });
        }

        void DrawFrameCard(RectangleF r, string metric, string label, string value, Color accent)
        {
            bool selected = IsMetricSelected(metric);
            paint.FillRound(r, 11, selected ? Theme.WithAlpha(accent, 0.13f) : Hover("mon." + metric) ? Theme.FillHover : Theme.Fill);
            if (selected)
            {
                using (var path = Theme.Round(r, 11))
                using (var pen = new Pen(Theme.WithAlpha(accent, 0.7f * paint.Alpha), 1f))
                    paint.G.DrawPath(pen, path);
            }
            paint.FillCircle(r.X + 10, r.Y + 12, 2.8f, accent);
            paint.Text(label, Theme.Ui(9.5f), Theme.Faint, r.X + 17, r.Y + 12);
            Color valueColor = Theme.Text;
            int mood = -1;
            if (metric == "jitter")
            {
                mood = frameStats != null ? JitterMood(frameStats.JitterMs) : 1;
                valueColor = MoodColor(mood);
            }
            if (metric == "jitter")
            {
                // Only the face: the numeric jitter value is intentionally hidden.
                DrawMoodFace(new RectangleF(r.Right - 34, r.Y + 9, 26, 26), mood);
            }
            else
            {
                paint.Text(value, Theme.Semi(14f), valueColor, r.X + 10, r.Y + 31, r.Width - 20, StringAlignment.Near);
            }
            AddHit(r, "mon." + metric, delegate { SelectMetric(metric); });
        }

        void DrawStatSpark(RectangleF r, Queue<float> values, float max, Color c, int window)
        {
            int count = Math.Min(values.Count, window);
            if (count < 2) return;
            int skip = Math.Max(0, values.Count - count);
            max = Math.Max(0.0001f, max);
            float step = r.Width / Math.Max(1, window - 1), x0 = r.Right - step * (count - 1);
            var points = new List<PointF>();
            int i = 0, index = 0;
            foreach (float value in values)
            {
                if (index++ < skip) continue;
                points.Add(new PointF(x0 + step * i, r.Bottom - r.Height * Math.Min(1f, value / max)));
                i++;
            }
            using (var area = new GraphicsPath())
            {
                area.AddLine(points[0].X, r.Bottom, points[0].X, points[0].Y);
                area.AddLines(points.ToArray());
                area.AddLine(points[points.Count - 1].X, points[points.Count - 1].Y, points[points.Count - 1].X, r.Bottom);
                area.CloseFigure();
                paint.G.FillPath(paint.B(Theme.WithAlpha(c, 0.13f)), area);
            }
            paint.G.DrawLine(paint.P(Theme.WithAlpha(Theme.Text, 0.07f), 1f), r.X, r.Bottom, r.Right, r.Bottom);
            paint.G.DrawLines(paint.P(c, 1.3f), points.ToArray());
        }

        void DrawFpsSpark(RectangleF r)
        {
            int count = Math.Min(fpsHistory.Count, FrameWindowSeconds);
            if (count < 2) return;

            int skip = fpsHistory.Count - count, index = 0;
            var values = new List<float>();
            float max = 60f;
            foreach (float value in fpsHistory)
            {
                if (index++ < skip) continue;
                values.Add(value);
                max = Math.Max(max, value);
            }
            max = Math.Max(60f, max * 1.15f);

            float step = r.Width / Math.Max(1, count - 1);
            var points = new List<PointF>();
            for (int i = 0; i < values.Count; i++)
                points.Add(new PointF(r.X + step * i, r.Bottom - r.Height * Math.Min(1f, values[i] / max)));
            paint.G.DrawLines(paint.P(FpsColor(gameFps), 1.4f), points.ToArray());
        }

        void DrawFpsGraph(RectangleF r)
        {
            bool selected = IsMetricSelected("fpsgraph");
            Color gc = FpsColor(gameFps);
            paint.FillRound(r, 12, selected ? Theme.WithAlpha(gc, 0.10f) : Hover("mon.fpsgraph") ? Theme.FillHover : Theme.Fill);
            if (selected)
            {
                using (var path = Theme.Round(r, 12))
                using (var pen = new Pen(Theme.WithAlpha(gc, 0.55f * paint.Alpha), 1f))
                    paint.G.DrawPath(pen, path);
            }
            AddHit(r, "mon.fpsgraph", delegate { SelectMetric("fpsgraph"); });

            // Window selector: the FPS graph and the frame-time stats share this choice.
            float tx = r.X + 10;
            var tiny = Theme.Ui(9f);
            paint.Text("Ventana", tiny, Theme.Faint, tx, r.Y + 12);
            tx += paint.Measure("Ventana", tiny) + 7;
            string[] labels = { "10s", "30s", "60s" };
            int[] seconds = { 10, 30, 60 };
            for (int k = 0; k < labels.Length; k++)
            {
                int sec = seconds[k];
                float tw = paint.Measure(labels[k], Theme.Semi(9f)) + 12;
                var tab = new RectangleF(tx, r.Y + 3, tw, 18);
                bool on = FrameWindowSeconds == sec;
                if (on) paint.FillRound(tab, 9, Theme.FillHover);
                else if (Hover("win" + sec)) paint.FillRound(tab, 9, Theme.Fill);
                paint.TextCenter(labels[k], Theme.Semi(9f), on ? Theme.Text : Theme.Sub, tab.X + tab.Width / 2, tab.Y + 9);
                AddHit(tab, "win" + sec, delegate { SelectWindow(sec); });
                tx += tw + 3;
            }

            int count = Math.Min(fpsHistory.Count, FrameWindowSeconds);
            if (count < 2)
            {
                paint.TextCenter("Esperando fotogramas…", Theme.Ui(10.5f), Theme.Faint, r.X + r.Width / 2, r.Y + r.Height / 2);
                return;
            }
            int skip = fpsHistory.Count - count, index = 0;
            var values = new List<float>();
            foreach (float value in fpsHistory)
            {
                if (index++ < skip) continue;
                values.Add(value);
            }

            float max = 60f;
            foreach (float value in values) max = Math.Max(max, value);
            max = (float)Math.Ceiling(Math.Max(60f, max * 1.15f) / 30f) * 30f;
            paint.TextRight(((int)max).ToString(), Theme.Ui(9.5f), Theme.Faint, r.Right - 10, r.Y + 12);

            float top = r.Y + 27, bottom = r.Bottom - 10, left = r.X + 10, right = r.Right - 10;
            float step = (right - left) / Math.Max(1, FrameWindowSeconds - 1), x0 = right - step * (count - 1);
            var points = new List<PointF>();
            int i = 0;
            foreach (float value in values)
            {
                points.Add(new PointF(x0 + step * i, bottom - (bottom - top) * Math.Min(1f, value / max)));
                i++;
            }

            Color c = FpsColor(gameFps);
            using (var area = new GraphicsPath())
            {
                area.AddLine(points[0].X, bottom, points[0].X, points[0].Y);
                area.AddLines(points.ToArray());
                area.AddLine(points[points.Count - 1].X, points[points.Count - 1].Y, points[points.Count - 1].X, bottom);
                area.CloseFigure();
                paint.G.FillPath(paint.B(Theme.WithAlpha(c, 0.16f)), area);
            }
            paint.G.DrawLines(paint.P(c, 1.7f), points.ToArray());

            if (max > 60f)
            {
                float y60 = bottom - (bottom - top) * (60f / max);
                using (var pen = new Pen(Theme.WithAlpha(Theme.Text, 0.12f * paint.Alpha), 1f))
                {
                    pen.DashStyle = DashStyle.Dot;
                    paint.G.DrawLine(pen, left, y60, right, y60);
                }
            }
        }

        void DrawSystemPage(float w, float h)
        {
            paint.Text("Monitoring", Theme.Semi(15f), Theme.Text, 18, 54);
            bool live = fps.Running;
            paint.FillCircle(w - 58, 54, 3.5f, live ? Theme.Green : Theme.Orange);
            paint.Text(live ? "en vivo" : "sin datos", Theme.Ui(10.5f), live ? Theme.Sub : Theme.Faint, w - 50, 54);
            paint.Text("Clic en hasta 3 datos para mostrarlos en el notch", Theme.Ui(9.5f), Theme.Faint, 18, 72);

            // The big FPS block is itself a selectable tile for the collapsed summary.
            var hero = new RectangleF(12, 78, 196, 116);
            bool fpsSelected = IsMetricSelected("fps");
            if (fpsSelected)
            {
                Color fc = FpsColor(gameFps);
                paint.FillRound(hero, 14, Theme.WithAlpha(fc, 0.12f));
                using (var path = Theme.Round(hero, 14))
                {
                    using (var glow = new Pen(Theme.WithAlpha(fc, 0.18f * paint.Alpha), 3.5f))
                        paint.G.DrawPath(glow, path);
                    using (var pen = new Pen(Theme.WithAlpha(fc, 0.55f * paint.Alpha), 1f))
                        paint.G.DrawPath(pen, path);
                }
                using (var inner = Theme.Round(RectangleF.Inflate(hero, -2f, -2f), 12f))
                using (var pen = new Pen(Theme.WithAlpha(Color.White, 0.045f * paint.Alpha), 1f))
                    paint.G.DrawPath(pen, inner);
            }
            else if (Hover("mon.fps")) paint.FillRound(hero, 14, Theme.Fill);
            AddHit(hero, "mon.fps", delegate { SelectMetric("fps"); });

            if (gamePid > 0)
            {
                string number = ((int)Math.Round(gameFps)).ToString();
                paint.Text(number, Theme.Semi(44f), FpsColor(gameFps), 26, 116);
                float numberWidth = paint.Measure(number, Theme.Semi(44f));
                paint.Text("FPS", Theme.Semi(13f), Theme.Sub, 26 + numberWidth + 8, 123);
                string detail;
                if (gameFps > 0.5f)
                {
                    detail = (1000f / gameFps).ToString("0.0").Replace('.', ',') + " ms";
                    if (gameAverage > 0) detail += " · media " + ((int)Math.Round(gameAverage)) + " FPS";
                }
                else detail = "Sin fotogramas";
                paint.Text(detail, Theme.Ui(11f), Theme.Faint, 26, 156, 170, StringAlignment.Near);
            }
            else
            {
                paint.Text("—", Theme.Semi(32f), Theme.Faint, 26, 118);
                paint.Text("Sin juego", Theme.Semi(13f), Theme.Sub, 26, 150, 170, StringAlignment.Near);
                paint.Text("Pon un juego en marcha", Theme.Ui(11f), Theme.Faint, 26, 168, 170, StringAlignment.Near);
            }

            DrawFpsGraph(new RectangleF(216, 64, w - 234, 128));

            float gap = 8f, fw = (w - 36 - gap * 2) / 3f, fy = 198;
            string low1 = frameStats != null ? ((int)Math.Round(frameStats.OnePercentLow)) + " FPS" : "—";
            string low01 = frameStats != null ? ((int)Math.Round(frameStats.PointOnePercentLow)) + " FPS" : "—";
            string jitter = frameStats != null ? "±" + frameStats.JitterMs.ToString("0.0").Replace('.', ',') + " ms" : "—";
            DrawFrameCard(new RectangleF(18, fy, fw, 48), "low1", "1% low", low1, Theme.Orange);
            DrawFrameCard(new RectangleF(18 + fw + gap, fy, fw, 48), "low01", "0,1% low", low01, Theme.Red);
            DrawFrameCard(new RectangleF(18 + (fw + gap) * 2, fy, fw, 48), "jitter", "Jitter", jitter, Theme.DefaultAccent);

            float cw = (w - 36 - gap * 3) / 4f, py = 254;
            string gpuValue = gpu.Available ? ((int)Math.Round(gpuLoad * 100)) + "%" : "—";
            string gpuExtra = gpu.Available ? gpu.VramGb.ToString("0.0").Replace('.', ',') + " GB" : "";
            DrawStatCard(new RectangleF(18, py, cw, 78), "cpu", "CPU", ((int)Math.Round(cpuLoad * 100)) + "%",
                         null, CpuColor, cpuHistory, 1f, FrameWindowSeconds);
            DrawStatCard(new RectangleF(18 + cw + gap, py, cw, 78), "ram", "RAM", Gb(ramUsedGb),
                         null, RamColor, ramHistory, HistoryMax(ramHistory, FrameWindowSeconds, 1f), FrameWindowSeconds);
            DrawStatCard(new RectangleF(18 + (cw + gap) * 2, py, cw, 78), "net", "Red", "↓ " + Speed(downBps),
                         null, DownColor, netHistory, HistoryMax(netHistory, FrameWindowSeconds, 1f), FrameWindowSeconds);
            DrawStatCard(new RectangleF(18 + (cw + gap) * 3, py, cw, 78), "gpu", "GPU", gpuValue,
                         gpuExtra, GpuColor, gpuHistory, 1f, FrameWindowSeconds);

            if (otherGames.Count > 0)
            {
                paint.Text("Otros activos", Theme.Ui(10f), Theme.Faint, 18, 348);
                float row = 364;
                foreach (var sample in otherGames)
                {
                    paint.FillCircle(21, row, 2.5f, FpsColor(sample.Fps));
                    paint.Text(sample.Name, Theme.Semi(11.5f), Theme.Text, 30, row, w - 112, StringAlignment.Near);
                    paint.TextRight(((int)Math.Round(sample.Fps)) + " FPS", Theme.Semi(11.5f), Theme.Sub, w - 18, row);
                    row += 18;
                }
            }
            else
            {
                paint.Text("Solo la app en primer plano está presentando fotogramas", Theme.Ui(10.5f), Theme.Faint, 18, 348);
            }
        }
    }
}
