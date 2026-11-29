using System;
using System.Drawing;

namespace Gili
{
    /// <summary>The pinned tab's summary in the collapsed island.</summary>
    partial class IslandForm
    {
        const char PinIcon = '\uE718';

        int PinnedPage
        {
            get
            {
                int p;
                if (!int.TryParse(settings.Get("pin", ""), out p)) return -1;
                return IsPinnable(p) && PageEnabled(p) ? p : -1;
            }
        }

        static bool IsPinnable(int page)
        {
            return page == 0 || page == WeatherPage || page == AgendaPage || page == ShelfPage || page == NotifPage ||
                   page == ClipboardPage || page == AgentsPage || page == SystemPage || page == AssistantPage;
        }

        /// <summary>Double pin: the island stays open instead of shrinking back into the notch.</summary>
        bool PinOpen
        {
            get { return PinnedPage >= 0 && settings.GetBool("pin.open", false); }
        }

        void TogglePin(int page)
        {
            if (!IsPinnable(page)) return;
            bool open = settings.GetBool("pin.open", false);
            if (PinnedPage != page)
            {
                // First click: pin this tab as the collapsed summary.
                settings.Set("pin", page.ToString());
                settings.Set("pin.open", false);
            }
            else if (!open)
            {
                // Second click: double pin, keep the whole panel open and floating.
                settings.Set("pin", page.ToString());
                settings.Set("pin.open", true);
            }
            else
            {
                // Third click: unpin completely.
                settings.Set("pin", "");
                settings.Set("pin.open", false);
            }
            settings.Save();
            if (PinnedPage == SystemPage) ResumeStats();
            if (PinOpen)
            {
                expanded = true;
                revealed = true;
            }
            Kick();
        }

        void ApplyOpenPin()
        {
            int p = PinnedPage;
            if (p < 0) return;
            var tabs = IslandTabs();
            int idx = Array.IndexOf(tabs, p);
            if (idx < 0) return;
            expanded = true;
            page = p;
            pageSpring.Snap(idx);
            if (p == SystemPage) ResumeStats();
            Kick();
            SyncVoice();
        }

        void PinnedText(out char icon, out Color accent, out string title, out string detail)
        {
            int p = SummaryPage;
            icon = Theme.IconPin;
            accent = Theme.DefaultAccent;
            title = "";
            detail = "";

            if (p == 0)
            {
                var m = mediaInfo;
                icon = Theme.IconMusic;
                accent = m.Present ? m.Accent : Theme.Sub;
                if (!m.Present) { title = "Sin reproducción"; detail = "Música"; return; }
                title = m.Title.Length > 0 ? m.Title : m.App;
                detail = m.Artist.Length > 0 ? m.Artist : m.App;
            }
            else if (p == WeatherPage)
            {
                icon = Theme.IconSun;
                accent = Theme.Orange;
                var wx = CurrentWeather();
                string city = settings.Get("city", "");
                if (wx == null) { title = "Sin datos"; detail = city.Length > 0 ? city : "Clima"; return; }
                title = Math.Round(wx.TempC) + "° · " + wx.Desc;
                detail = city.Length > 0 ? city : (weather != null ? weather.Place : "Clima");
            }
            else if (p == AgendaPage)
            {
                icon = Theme.IconCalendar;
                accent = MeetColor;
                var e = OngoingOrNext();
                if (e == null) { title = "Sin eventos"; detail = "Agenda"; return; }
                title = e.Title;
                if (e.AllDay) detail = DayLabel(e.Start) + " · todo el día";
                else if (e.Start <= DateTime.Now) detail = "Ahora · hasta " + MeetTime(e.End);
                else detail = DayLabel(e.Start) + " · " + MeetTime(e.Start);
            }
            else if (p == ShelfPage)
            {
                icon = Theme.IconFolder;
                accent = Theme.DefaultAccent;
                title = shelf.Count == 1 ? "1 archivo" : shelf.Count + " archivos";
                detail = "Estantería";
            }
            else if (p == NotifPage)
            {
                if (notifs.Count == 0)
                {
                    // Nada que contar: la pestaña fijada muestra la hora y el tiempo.
                    icon = Theme.IconSun;
                    accent = Theme.Orange;
                    title = ClockText();
                    var wx = CurrentWeather();
                    detail = wx != null ? Temp(wx) + " " + wx.Desc : DateText();
                }
                else
                {
                    icon = Theme.IconBell;
                    accent = Theme.Green;
                    title = unreadNotifs > 0 ? unreadNotifs + " sin leer" : "Notificaciones";
                    detail = NotifTitle(notifs[0]);
                }
            }
            else if (p == ClipboardPage)
            {
                icon = Theme.IconPaste;
                accent = Theme.DefaultAccent;
                title = "Portapapeles";
                detail = clips.Count > 0 ? clips[0].Preview : "Nada copiado";
            }
            else if (p == AgentsPage)
            {
                icon = RobotIcon;
                accent = Theme.Working;
                int blocked = 0, working = 0, done = 0;
                HerdrAgent first = null;
                foreach (var a in herdrAgents)
                {
                    if (a.Status == "blocked") { blocked++; if (first == null) first = a; }
                    else if (a.Status == "working") { working++; if (first == null) first = a; }
                    else if (a.Status == "done") done++;
                }
                if (!herdrOnline)
                {
                    title = "Herdr no está abierto";
                    detail = "Agentes";
                    return;
                }
                if (blocked > 0) { title = blocked + (blocked == 1 ? " agente te espera" : " agentes te esperan"); accent = Theme.Blocked; }
                else if (working > 0) { title = working + (working == 1 ? " trabajando" : " trabajando"); accent = Theme.Working; }
                else if (done > 0) { title = done + (done == 1 ? " listo" : " listos"); accent = Theme.Done; }
                else if (herdrAgents.Count > 0) { title = herdrAgents.Count + " inactivos"; accent = Theme.Idle; }
                else { title = "Sin agentes"; detail = "Herdr"; return; }
                detail = first != null ? first.Project + " · " + AgentLabel(first.Agent) : "Herdr";
            }
            else if (p == AssistantPage)
            {
                icon = Theme.IconChat;
                accent = Theme.DefaultAccent;
                title = aiBusy ? "Pensando…" : "Asistente IA";
                if (aiBusy) detail = aiQuestion.Length > 0 ? PinPreview(aiQuestion, 46) : "DeepSeek 4.1 Flash";
                else if (aiAnswer.Length > 0) detail = PinPreview(aiAnswer, 64);
                else if (aiQuestion.Length > 0) detail = PinPreview(aiQuestion, 64);
                else detail = "DeepSeek 4.1 Flash";
            }
            else if (p == SystemPage)
            {
                icon = Theme.IconSystem;
                string metric = SummaryFromPriority ? "fps" : MonitorMetric;
                if (metric == "auto") metric = gamePid > 0 ? "fps" : "auto";
                switch (metric)
                {
                    case "fps":
                        accent = FpsColor(gameFps);
                        title = gamePid > 0 ? ((int)Math.Round(gameFps)) + " FPS" : "Sin juego";
                        break;
                    case "cpu":
                        accent = CpuColor;
                        title = "CPU " + ((int)Math.Round(cpuLoad * 100)) + "%";
                        break;
                    case "ram":
                        accent = RamColor;
                        title = "RAM " + Gb(ramUsedGb);
                        break;
                    case "net":
                        accent = DownColor;
                        title = "↓ " + Speed(downBps);
                        break;
                    case "gpu":
                        accent = GpuColor;
                        title = gpu.Available ? "GPU " + ((int)Math.Round(gpuLoad * 100)) + "%" : "GPU —";
                        break;
                    case "low1":
                        accent = Theme.Orange;
                        title = frameStats != null ? "1% low " + ((int)Math.Round(frameStats.OnePercentLow)) + " FPS" : "1% low —";
                        break;
                    case "low01":
                        accent = Theme.Red;
                        title = frameStats != null ? "0,1% low " + ((int)Math.Round(frameStats.PointOnePercentLow)) + " FPS" : "0,1% low —";
                        break;
                    case "jitter":
                        accent = frameStats != null ? MoodColor(JitterMood(frameStats.JitterMs)) : Theme.DefaultAccent;
                        title = frameStats != null
                            ? "Jitter ±" + frameStats.JitterMs.ToString("0.0").Replace('.', ',') + " ms"
                            : "Jitter —";
                        break;
                    default:
                        // Automatic with no game: keep a useful system summary in the pinned badge.
                        accent = CpuColor;
                        title = "CPU " + ((int)Math.Round(cpuLoad * 100)) + "% · RAM " + Gb(ramUsedGb);
                        break;
                }
                detail = "";
            }
        }

        float PinnedWidth()
        {
            if (Minimal) return 44;
            int p = SummaryPage;
            char icon; Color accent; string title, detail;
            PinnedText(out icon, out accent, out title, out detail);
            if (p == SystemPage)
            {
                // No icon and no app name: just the selected datum, centred.
                bool face = MonitorMetric == "jitter" && frameStats != null;
                float sw = paint.Measure(title, Theme.Semi(MonitorTitleSize));
                float extra = face ? 24f : 0f;
                return Math.Min(360, Math.Max(86 + extra, sw + 28 + extra));
            }
            float tw = paint.Measure(title, Theme.Semi(12.5f));
            float dw = paint.Measure(detail, Theme.Ui(11f));
            return Math.Min(360, Math.Max(150, 40 + Math.Max(tw, dw) + 16));
        }

        void DrawPinned(float w, float h)
        {
            int p = SummaryPage;
            if (p < 0) return;
            char icon; Color accent; string title, detail;
            PinnedText(out icon, out accent, out title, out detail);
            float cy = h / 2;

            if (Minimal)
            {
                // Forma Minimal: only the pinned tab's icon, and the island is exactly as wide as it.
                float cx = w / 2;
                if (p == 0)
                    DrawCover(mediaInfo, new RectangleF(cx - (h - 10) / 2, 5, h - 10, h - 10), 8);
                else if (p == NotifPage && notifs.Count == 0)
                {
                    var wx = CurrentWeather();
                    if (wx != null) WeatherArt.Draw(paint, wx.Code, cx, cy, 20, IsNight(DateTime.Now));
                    else
                    {
                        paint.FillCircle(cx, cy, 12, Theme.WithAlpha(accent, 0.18f));
                        paint.Icon(icon, 13.5f, accent, cx, cy);
                    }
                }
                else if (p == SystemPage)
                {
                    // Minimal shape: the value and a tiny label, directly on the black island.
                    string number, label;
                    MonitorBadge(out number, out label);
                    bool jitterFace = MonitorMetric == "jitter" && frameStats != null;
                    paint.TextCenter(number, Theme.Semi(number.Length <= 3 ? 13.5f : 12f), accent,
                                     jitterFace ? cx - 4 : cx, cy - 4);
                    paint.TextCenter(label, Theme.Ui(6.5f), Theme.Sub, cx, cy + 10);
                    if (jitterFace) DrawMoodFace(new RectangleF(cx + 8, cy - 12, 11, 11), JitterMood(frameStats.JitterMs));
                }
                else
                {
                    paint.FillCircle(cx, cy, 12, Theme.WithAlpha(accent, 0.18f));
                    paint.Icon(icon, 13.5f, accent, cx, cy);
                }

                int minimalTarget = p;
                AddHit(new RectangleF(0, 0, w, h), "pinOpen", delegate { revealed = AutoHide; Expand(minimalTarget); });
                return;
            }

            if (p == 0)
            {
                DrawCover(mediaInfo, new RectangleF(5, 5, h - 10, h - 10), 8);
                paint.Text(title, Theme.Semi(12.5f), Theme.Text, 36, cy - 8, w - 52, StringAlignment.Near);
                paint.Text(detail, Theme.Ui(11f), Theme.Sub, 36, cy + 8, w - 52, StringAlignment.Near);
            }
            else if (p == NotifPage && notifs.Count == 0)
            {
                var wx = CurrentWeather();
                if (wx != null) WeatherArt.Draw(paint, wx.Code, 22, cy, 20, IsNight(DateTime.Now));
                else
                {
                    paint.FillCircle(22, cy, 12, Theme.WithAlpha(accent, 0.18f));
                    paint.Icon(icon, 13.5f, accent, 22, cy);
                }
                paint.Text(title, Theme.Semi(12.5f), Theme.Text, 40, cy - 8, w - 54, StringAlignment.Near);
                paint.Text(detail, Theme.Ui(11f), Theme.Sub, 40, cy + 8, w - 54, StringAlignment.Near);
            }
            else if (p == SystemPage)
            {
                // Monitoring summary: only the selected datum, no icon and no app name.
                bool face = MonitorMetric == "jitter" && frameStats != null;
                float total = paint.Measure(title, Theme.Semi(MonitorTitleSize)) + (face ? 24f : 0f);
                float x = (w - total) / 2f;
                if (face)
                {
                    DrawMoodFace(new RectangleF(x, cy - 9, 18, 18), JitterMood(frameStats.JitterMs));
                    x += 24f;
                }
                paint.Text(title, Theme.Semi(MonitorTitleSize), accent, x, cy, w - x, StringAlignment.Near);
            }
            else
            {
                paint.FillCircle(22, cy, 12, Theme.WithAlpha(accent, 0.18f));
                paint.Icon(icon, 13.5f, accent, 22, cy);
                paint.Text(title, Theme.Semi(12.5f), Theme.Text, 40, cy - 8, w - 54, StringAlignment.Near);
                paint.Text(detail, Theme.Ui(11f), Theme.Sub, 40, cy + 8, w - 54, StringAlignment.Near);
            }

            int target = p;
            AddHit(new RectangleF(0, 0, w, h), "pinOpen", delegate { revealed = AutoHide; Expand(target); });
        }

        static string PinPreview(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new System.Text.StringBuilder(text.Length);
            bool space = false;
            foreach (char c in text)
            {
                char ch = char.IsWhiteSpace(c) ? ' ' : c;
                if (ch == ' ')
                {
                    if (space) continue;
                    space = true;
                }
                else space = false;
                sb.Append(ch);
            }
            string s = sb.ToString().Trim();
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }
    }
}
