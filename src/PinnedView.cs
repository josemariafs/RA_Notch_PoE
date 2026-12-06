using System;
using System.Collections.Generic;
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
                   page == ClipboardPage || page == GuildPage || page == SystemPage;
        }

        /// <summary>Pinned: the panel stays expanded on the current tab, anchored to the notch.</summary>
        bool PanelPinned
        {
            get { return PinnedPage >= 0; }
        }

        void TogglePin(int page)
        {
            if (!IsPinnable(page)) return;
            if (PanelPinned)
            {
                settings.Set("pin", "");
            }
            else
            {
                settings.Set("pin", page.ToString());
                expanded = true;
                revealed = true;
            }
            settings.Save();
            if (PinnedPage == SystemPage) ResumeStats();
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
            revealed = true;
            page = p;
            pageSpring.Snap(idx);
            if (p == SystemPage) ResumeStats();
            Kick();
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
            else if (p == GuildPage)
            {
                // Only the FPS value: no icon and no "Ranking PoE2" line in the notch.
                icon = Theme.IconSystem;
                accent = gamePid > 0 ? FpsColor(gameFps) : Theme.Sub;
                title = gamePid > 0 ? ((int)Math.Round(gameFps)) + " FPS" : "Sin juego";
                detail = "";
            }
            else if (p == SystemPage)
            {
                icon = Theme.IconSystem;
                title = MonitorSummaryText();
                accent = MetricColor(MonitorMetric);
                detail = "";
            }
        }

        /// <summary>True when the Monitoring selection describes the running game (FPS, graph, lows, jitter).</summary>
        bool MonitorSummaryHasGameStats()
        {
            foreach (string metric in MonitorMetrics)
                if (metric == "fps" || metric == "fpsgraph" || metric == "low1" || metric == "low01" || metric == "jitter")
                    return true;
            return false;
        }

        bool MonitorSummaryHasJitter()
        {
            return MonitorMetrics.Contains("jitter");
        }

        bool MonitorSummaryHasGraph()
        {
            return MonitorMetrics.Contains("fpsgraph");
        }

        void BuildMonitorSummary(out bool hasFps, out string fpsText, out string restText)
        {
            hasFps = false;
            fpsText = "";
            var rest = new List<string>();
            foreach (string metric in MonitorMetrics)
            {
                if (metric == "jitter" || metric == "fpsgraph") continue;
                string text = MetricSummary(metric);
                if (metric == "fps") { hasFps = true; fpsText = text; }
                else rest.Add(text);
            }
            restText = string.Join(" · ", rest.ToArray());
        }

        float MonitorSummaryWidth(string fallbackTitle)
        {
            bool hasFps; string fpsText, restText;
            BuildMonitorSummary(out hasFps, out fpsText, out restText);
            bool face = MonitorSummaryHasJitter();
            bool graph = MonitorSummaryHasGraph();
            float fpsW = hasFps ? paint.Measure(fpsText, Theme.Semi(13.5f)) : 0f;
            Font restFont = hasFps ? Theme.Ui(10.5f) : Theme.Semi(MonitorTitleSize);
            float restW = restText.Length > 0 ? paint.Measure(restText, restFont) : 0f;
            float sepW = hasFps && (restText.Length > 0 || face || graph) ? paint.Measure(" · ", Theme.Ui(10.5f)) : 0f;
            float gap = restText.Length > 0 && face ? 6f : 0f;
            float faceW = face ? 20f : 0f;
            float graphW = graph ? 52f : 0f;
            float graphGap = graph && (fpsW + restW + faceW) > 0 ? 8f : 0f;
            float content = fpsW + sepW + restW + gap + faceW + graphGap + graphW;
            if (content <= 0) content = paint.Measure(fallbackTitle, Theme.Semi(MonitorTitleSize));
            return Math.Min(360, Math.Max(86, content + 28));
        }

        void DrawMonitorSummary(float w, float h, Color accent, string fallbackTitle)
        {
            bool hasFps; string fpsText, restText;
            BuildMonitorSummary(out hasFps, out fpsText, out restText);
            bool face = MonitorSummaryHasJitter();
            bool graph = MonitorSummaryHasGraph();
            int mood = frameStats != null ? JitterMood(frameStats.JitterMs) : 1;
            float cy = h / 2;

            float fpsW = hasFps ? paint.Measure(fpsText, Theme.Semi(13.5f)) : 0f;
            Font restFont = hasFps ? Theme.Ui(10.5f) : Theme.Semi(MonitorTitleSize);
            float restW = restText.Length > 0 ? paint.Measure(restText, restFont) : 0f;
            float sepW = hasFps && (restText.Length > 0 || face || graph) ? paint.Measure(" · ", Theme.Ui(10.5f)) : 0f;
            float gap = restText.Length > 0 && face ? 6f : 0f;
            float faceW = face ? 20f : 0f;
            float graphW = graph ? 52f : 0f;
            float graphGap = graph && (fpsW + restW + faceW) > 0 ? 8f : 0f;
            float total = fpsW + sepW + restW + gap + faceW + graphGap + graphW;
            float x = (w - total) / 2f;

            if (hasFps)
            {
                // FPS is the main datum: larger and coloured, the rest are secondary.
                paint.Text(fpsText, Theme.Semi(13.5f), accent, x, cy, w - x, StringAlignment.Near);
                x += fpsW;
                if (restText.Length > 0 || face || graph)
                {
                    paint.Text(" · ", Theme.Ui(10.5f), Theme.Faint, x, cy);
                    x += sepW;
                }
            }
            if (restText.Length > 0)
            {
                paint.Text(restText, restFont, Theme.Sub, x, cy, w - x, StringAlignment.Near);
                x += restW;
            }
            if (face)
            {
                if (gap > 0) x += gap;
                DrawMoodFace(new RectangleF(x, cy - 9, 18, 18), mood);
                x += faceW;
            }
            if (graph)
            {
                if (graphGap > 0) x += graphGap;
                DrawFpsSpark(new RectangleF(x, cy - 9, 52, 18));
            }
            else if (total <= 0)
            {
                paint.TextCenter(fallbackTitle, Theme.Semi(MonitorTitleSize), accent, w / 2, cy);
            }
        }

        float PinnedWidth()
        {
            if (Minimal) return 44;
            int p = SummaryPage;
            char icon; Color accent; string title, detail;
            PinnedText(out icon, out accent, out title, out detail);
            if (p == SystemPage) return MonitorSummaryWidth(title);
            if (p == GuildPage && MonitorSummaryHasGameStats()) return MonitorSummaryWidth(title);
            if (p == GuildPage)
            {
                // Only the FPS: no icon, no detail.
                float sw = paint.Measure(title, Theme.Semi(MonitorTitleSize));
                return Math.Min(360, Math.Max(86, sw + 28));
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
                    if (MonitorMetrics.Count == 1 && MonitorMetric == "fpsgraph")
                    {
                        DrawFpsSpark(new RectangleF(cx - 24, cy - 9, 48, 18));
                    }
                    else if (MonitorMetrics.Count == 1 && MonitorMetric == "jitter")
                    {
                        int mood = frameStats != null ? JitterMood(frameStats.JitterMs) : 1;
                        DrawMoodFace(new RectangleF(cx - 11, cy - 11, 22, 22), mood);
                    }
                    else
                    {
                        // Minimal shape: the value and a tiny label, directly on the black island.
                        string number, label;
                        MonitorBadge(out number, out label);
                        paint.TextCenter(number, Theme.Semi(number.Length <= 3 ? 13.5f : 12f), accent, cx, cy - 4);
                        paint.TextCenter(label, Theme.Ui(6.5f), Theme.Sub, cx, cy + 10);
                    }
                }
                else if (p == GuildPage)
                {
                    // Minimal shape: only the number (no icon, no "Ranking PoE2").
                    string number = title;
                    if (number.EndsWith(" FPS", StringComparison.Ordinal)) number = number.Substring(0, number.Length - 4);
                    paint.TextCenter(number, Theme.Semi(number.Length <= 3 ? 13.5f : 9.5f), accent, cx, cy);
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
                DrawMonitorSummary(w, h, accent, title);
            }
            else if (p == GuildPage)
            {
                // The ranking's notch summary is the FPS block, so it gains the rest of the
                // selected Monitoring data (graph, jitter…) instead of hiding it.
                if (MonitorSummaryHasGameStats()) DrawMonitorSummary(w, h, accent, title);
                else paint.TextCenter(title, Theme.Semi(MonitorTitleSize), accent, w / 2, cy);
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
