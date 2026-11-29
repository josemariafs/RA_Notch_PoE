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
                return IsPinnable(p) ? p : -1;
            }
        }

        static bool IsPinnable(int page)
        {
            return page == 0 || page == WeatherPage || page == ShelfPage || page == NotifPage ||
                   page == ClipboardPage || page == AgentsPage;
        }

        void TogglePin(int page)
        {
            if (!IsPinnable(page)) return;
            settings.Set("pin", PinnedPage == page ? "" : page.ToString());
            settings.Save();
            Kick();
        }

        void PinnedText(out char icon, out Color accent, out string title, out string detail)
        {
            int p = PinnedPage;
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
        }

        float PinnedWidth()
        {
            if (Minimal) return 44;
            char icon; Color accent; string title, detail;
            PinnedText(out icon, out accent, out title, out detail);
            float tw = paint.Measure(title, Theme.Semi(12.5f));
            float dw = paint.Measure(detail, Theme.Ui(11f));
            return Math.Min(360, Math.Max(150, 40 + Math.Max(tw, dw) + 16));
        }

        void DrawPinned(float w, float h)
        {
            int p = PinnedPage;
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
    }
}
