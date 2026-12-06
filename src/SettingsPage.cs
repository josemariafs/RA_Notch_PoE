using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Gili
{
    /// <summary>The fourth tab: everything adjustable, changed with one click and applied immediately.</summary>
    partial class IslandForm
    {
        static readonly int[] RevealDelays = { 500, 1000, 2000, 3000 };
        bool autoStartCached;
        Color windowsAccentCached = Color.FromArgb(255, 0, 120, 212);

        /// <summary>Reads the registry-backed values once when the page opens rather than on every frame.</summary>
        void RefreshAutoStart()
        {
            try { autoStartCached = AutoStart.Enabled; }
            catch { autoStartCached = false; }
            windowsAccentCached = Theme.WindowsAccent();
        }

        /// <summary>Keeps the startup entry alive: the settings file remembers the user's choice if something deletes it.</summary>
        void SyncAutoStart()
        {
            bool wanted;
            if (settings.Has("autostart")) wanted = settings.GetBool("autostart", false);
            else
            {
                // First run with this version: adopt whatever the registry already says.
                try { wanted = AutoStart.Enabled; } catch { wanted = false; }
                settings.Set("autostart", wanted ? 1 : 0);
                settings.Save();
            }
            try
            {
                if (wanted && !AutoStart.Enabled) AutoStart.Enabled = true;
                else if (!wanted && AutoStart.Enabled) AutoStart.Enabled = false;
            }
            catch (Exception ex) { Log.Write("autostart: " + ex.Message); }
            RefreshAutoStart();
        }

        void SetAutoStart(bool enabled)
        {
            try
            {
                AutoStart.Enabled = enabled;
                settings.Set("autostart", AutoStart.Enabled ? 1 : 0);
                settings.Save();
            }
            catch (Exception ex) { Log.Write("autostart: " + ex.Message); }
            nextAutoStartCheckUtc = DateTime.UtcNow.AddMinutes(3);
            RefreshAutoStart();
            if (autoStartItem != null) autoStartItem.Checked = autoStartCached;
            Kick();
        }

        /// <summary>The startup entry can be removed by cleaners; put it back while the app is running.</summary>
        void CheckAutoStart()
        {
            if (DateTime.UtcNow < nextAutoStartCheckUtc) return;
            nextAutoStartCheckUtc = DateTime.UtcNow.AddMinutes(3);
            if (!settings.GetBool("autostart", false)) return;
            try
            {
                if (!AutoStart.Enabled)
                {
                    AutoStart.Enabled = true;
                    Log.Write("autostart: entry restored");
                }
            }
            catch (Exception ex) { Log.Write("autostart: " + ex.Message); }
        }

        void SetSetting(string key, object value)
        {
            settings.Set(key, value);
            settings.Save();
            switch (key)
            {
                case "theme":
                    Theme.Apply((string)value);
                    UpdateGlass();
                    break;
                case "font":
                    Theme.ApplyFont((string)value);
                    break;
                case "weather":
                    nextWeatherUtc = DateTime.MinValue;
                    MaybeRefreshWeather();
                    break;
                case "size":
                    UpdateMonitor();
                    break;
                case "monitor":
                    UpdateMonitor();
                    break;
                case "display":
                    if (AutoHide) Reveal(); // keep it on screen while the user is still in here
                    UpdateEdgeWatch();
                    break;
                case "position":
                    repositionUntil = DateTime.UtcNow.AddSeconds(1.5);
                    break;
                case "lyrics":
                    lyrics = null;
                    SyncLyricsTrack();
                    break;
                case "notif":
                    UpdateNotifWatch();
                    break;
                case "notif.all":
                    notifPrimed = false; // re-list without announcing what was already there
                    FetchNotifs(true);
                    break;
                case "poe2.enabled":
                    if (GuildEnabled) StartGuild();
                    else StopGuild();
                    break;
                case "poe2.leagues":
                case "poe1.leagues":
                    guild.SetLeagues(GuildLeagueMask);
                    break;
                case "poe.game":
                    SwitchGame();
                    break;
                case "shelf.enabled":
                    AllowDrop = ShelfEnabled;
                    if (!ShelfEnabled) dragOver = false;
                    break;
                case "agenda.enabled":
                    nextIcalUtc = DateTime.MinValue;
                    if (AgendaEnabled) MaybeRefreshIcal();
                    else
                    {
                        icalEvents = new List<CalEvent>();
                        agenda = new List<CalEvent>();
                        meetingAlerts.Clear();
                        if (toast != null && toast.View == View.Meeting) DismissToast();
                    }
                    break;
                case "smart":
                case "smart.scope":
                case "smart.profile":
                    smartChecked = false;
                    UpdateEdgeWatch();
                    break;
                case "notch.order":
                    // FPS is sampled only while the order needs it or Monitoring is open.
                    if (StatsWanted()) ResumeStats();
                    else StopStats();
                    break;
            }
            SyncTabIndex();
            Kick();
        }

        static readonly string[] SettingsSections = { "general", "music", "weather", "agenda", "shelf", "notifs", "clipboard", "ranking", "monitor", "priority" };
        static readonly string[] SettingsTitles = { "General", "Música", "Tiempo", "Agenda", "Estantería", "Notificaciones", "Portapapeles", "Ranking PoE", "Monitoring", "Prioridad del notch" };
        static readonly string[] SettingsSubtitles = { "Apariencia y notch", "Visualizer, letra y pista", "Activar el tiempo", "Activar la agenda", "Activar la estantería", "Avisos y contenido", "Activar el historial", "Juego, ligas y guild", "Sin ajustes propios", "Arrastra para ordenar" };
        const float SettingsTop = 62f, SectionHeaderH = 34f, SectionHeaderGap = 6f, SectionContentGap = 6f;

        string settingsSection;
        bool settingsSectionLoaded;
        const string DefaultSettingsSection = "general";

        string SettingsSection
        {
            get
            {
                if (!settingsSectionLoaded)
                {
                    string value = settings.Get("settings.section", DefaultSettingsSection);
                    if (value == "none") value = "";
                    else if (value.Length == 0) value = DefaultSettingsSection;
                    settingsSection = value;
                    settingsSectionLoaded = true;
                }
                return settingsSection;
            }
        }

        void ToggleSettingsSection(string key)
        {
            settingsSection = SettingsSection == key ? "" : key;
            settingsSectionLoaded = true;
            settings.Set("settings.section", settingsSection.Length == 0 ? "none" : settingsSection);
            settings.Save();
            Kick();
        }

        void DrawSettingsPage(float w, float h)
        {
            float y = SettingsTop;
            for (int i = 0; i < SettingsSections.Length; i++)
            {
                string key = SettingsSections[i];
                bool open = SettingsSection == key;
                DrawSettingsHeader(key, SettingsTitles[i], SettingsSubtitles[i], y, w, open);
                y += SectionHeaderH + SectionHeaderGap;
                if (open)
                {
                    DrawSettingsContent(key, y, w);
                    y += SettingsContentHeight(key) + SectionContentGap;
                }
            }
        }

        void DrawSettingsHeader(string key, string title, string subtitle, float y, float w, bool open)
        {
            string id = "sec:" + key;
            var row = new RectangleF(14, y, w - 28, SectionHeaderH);
            Color fill = open ? Theme.WithAlpha(Theme.DefaultAccent, 0.18f)
                              : Hover(id) ? Theme.FillHover : Theme.Fill;
            paint.FillRound(row, 12, fill);
            paint.Text(open ? "▾" : "▸", Theme.Semi(12f), open ? Theme.Text : Theme.Sub,
                       row.X + 12, y + SectionHeaderH / 2);
            paint.Text(title, Theme.Semi(12f), open ? Theme.Text : Theme.Sub,
                       row.X + 30, y + SectionHeaderH / 2);
            paint.TextRight(subtitle, Theme.Ui(10.5f), Theme.Faint, row.Right - 12, y + SectionHeaderH / 2);
            AddHit(row, id, delegate { ToggleSettingsSection(key); });
        }

        void DrawSettingsContent(string key, float y, float w)
        {
            if (key == "general") DrawGeneralSettings(y, w);
            else if (key == "music") DrawMusicSettings(y);
            else if (key == "weather") DrawWeatherSettings(y);
            else if (key == "agenda") DrawAgendaSettings(y);
            else if (key == "shelf") DrawShelfSettings(y);
            else if (key == "notifs") DrawNotifSettings(y);
            else if (key == "clipboard") DrawClipboardSettings(y);
            else if (key == "ranking") DrawRankingSettings(y, w);
            else if (key == "monitor") DrawMonitorSettings(y);
            else if (key == "priority") DrawNotchPriority(w, y + 6);
        }

        int SettingsContentHeight(string key)
        {
            switch (key)
            {
                case "general": return 454;
                case "notifs": return 80;
                case "ranking": return 158;
                case "priority": return 126;
                default: return 40;
            }
        }

        int SettingsPageHeight()
        {
            float h = SettingsTop;
            for (int i = 0; i < SettingsSections.Length; i++)
            {
                h += SectionHeaderH + SectionHeaderGap;
                if (SettingsSection == SettingsSections[i])
                    h += SettingsContentHeight(SettingsSections[i]) + SectionContentGap;
            }
            return (int)Math.Ceiling(h + 12);
        }

        void DrawGeneralSettings(float y, float w)
        {
            const float labelX = 18, controlX = 132;
            float cy = y + 6;

            SettingLabel("Apariencia", labelX, cy, true);
            Segmented("display", controlX, cy, new[] { "Siempre visible", "Ocultar solo" }, AutoHide ? 1 : 0, true,
                      i => SetSetting("display", i == 1 ? "auto" : "always"));
            cy += 38;

            int delayIndex = 0;
            for (int i = 0; i < RevealDelays.Length; i++)
                if (Math.Abs(RevealDelays[i] - RevealDelayMs) < Math.Abs(RevealDelays[delayIndex] - RevealDelayMs)) delayIndex = i;
            SettingLabel("Mostrar tras", labelX, cy, AutoHide);
            Segmented("delay", controlX, cy, new[] { "0,5 s", "1 s", "2 s", "3 s" }, delayIndex, AutoHide,
                      i => SetSetting("revealDelay", RevealDelays[i]));
            cy += 38;

            SettingLabel("Abrir panel", labelX, cy, true);
            Segmented("open", controlX, cy, new[] { "Al pasar", "Clic" }, settings.Get("open", "hover") == "click" ? 1 : 0, true,
                      i => SetSetting("open", i == 1 ? "click" : "hover"));
            cy += 38;

            SettingLabel("Tema", labelX, cy, true);
            string theme = settings.Get("theme", "hitam");
            int themeIndex = Math.Max(0, Array.IndexOf(Theme.Names, theme));
            for (int i = 0; i < Theme.Names.Length; i++)
            {
                int k = i;
                float sx = controlX + 13 + i * 30;
                string id = "theme" + i;
                if (i == themeIndex) paint.FillCircle(sx, cy, 14.5f, Theme.Text);
                else if (Hover(id)) paint.FillCircle(sx, cy, 14.5f, Theme.Faint);
                paint.FillCircle(sx, cy, 12.5f, i == themeIndex ? bgColor : Theme.Bg);
                DrawSwatch(i, sx, cy, 10.5f);
                AddHit(new RectangleF(sx - 14, cy - 14, 28, 28), id, delegate { SetSetting("theme", Theme.Names[k]); });
            }
            paint.Text(Theme.Labels[themeIndex], Theme.Ui(12f), Theme.Sub, controlX + Theme.Names.Length * 30 + 6, cy);
            cy += 38;

            SettingLabel("Forma", labelX, cy, true);
            Segmented("shape", controlX, cy, new[] { "Flotante", "Notch", "Minimal" }, Minimal ? 2 : Notch ? 1 : 0, true,
                      i => SetSetting("shape", i == 2 ? "minimal" : i == 1 ? "notch" : "float"));
            cy += 38;

            SettingLabel("Posición", labelX, cy, true);
            string position = settings.Get("position", "center");
            int positionIndex = position == "left" ? 0 : position == "right" ? 2 : 1;
            Segmented("position", controlX, cy, new[] { "Izquierda", "Centro", "Derecha" }, positionIndex, true,
                      i => SetSetting("position", i == 0 ? "left" : i == 2 ? "right" : "center"));
            cy += 38;

            SettingLabel("Tamaño", labelX, cy, true);
            string size = settings.Get("size", "m");
            Segmented("size", controlX, cy, new[] { "S", "M", "L", "FullScreen" },
                      size == "s" ? 0 : size == "l" ? 2 : size == "full" ? 3 : 1, true,
                      i => SetSetting("size", i == 0 ? "s" : i == 2 ? "l" : i == 3 ? "full" : "m"));
            cy += 38;

            var screens = Monitors();
            int monIndex = SelectedMonitorIndex();
            var monLabels = new string[screens.Length];
            for (int i = 0; i < screens.Length; i++)
            {
                int n = MonitorNumber(screens[i]);
                monLabels[i] = n > 0 ? n.ToString() : (i + 1).ToString();
            }
            SettingLabel("Pantalla", labelX, cy, screens.Length > 1);
            float monEnd = Segmented("monitor", controlX, cy, monLabels, monIndex, screens.Length > 1,
                                     i => SetSetting("monitor", screens[i].DeviceName));
            var chosenScreen = screens[monIndex];
            paint.Text(chosenScreen.Bounds.Width + "×" + chosenScreen.Bounds.Height + (chosenScreen.Primary ? " · principal" : ""),
                       Theme.Ui(11f), Theme.Faint, monEnd + 12, cy);
            cy += 38;

            SettingLabel("Fuente", labelX, cy, true);
            string fontName = settings.Get("font", "segoe");
            int fontIndex = Math.Max(0, Array.IndexOf(Theme.FontNames, fontName));
            Segmented("font", controlX, cy, Theme.FontLabels, fontIndex, true,
                      i => SetSetting("font", Theme.FontNames[i]));
            cy += 38;

            SettingLabel("Modo del notch", labelX, cy, true);
            cy += 24;
            int profileIndex = Math.Max(0, Array.IndexOf(ProfileKeys, NotchProfile));
            Segmented("profile", labelX, cy, ProfileLabels, profileIndex, true,
                      i => SetSetting("smart.profile", ProfileKeys[i]));
            cy += 38;

            float x = labelX;
            x = Toggle("tgAuto", x, cy, "Autoinicio", autoStartCached, delegate { SetAutoStart(!autoStartCached); });
            Toggle("tgHint", x + 6, cy, "Línea guía", settings.GetBool("hintLine", true),
                   delegate { SetSetting("hintLine", !settings.GetBool("hintLine", true)); });
        }

        void DrawMusicSettings(float y)
        {
            float cy = y + 6;
            float x = 18;
            x = Toggle("tgViz", x, cy, "Visualizer", settings.GetBool("visualizer", true),
                       delegate { SetSetting("visualizer", !settings.GetBool("visualizer", true)); });
            x = Toggle("tgLyrics", x + 6, cy, "Letra", LyricsEnabled, delegate { SetSetting("lyrics", !LyricsEnabled); });
            Toggle("tgTrackToast", x + 6, cy, "Pista", settings.GetBool("media.toast", true),
                   delegate { SetSetting("media.toast", !settings.GetBool("media.toast", true)); });
        }

        void DrawWeatherSettings(float y)
        {
            Toggle("tgWeather", 18, y + 6, "Tiempo", WeatherEnabled, delegate { SetSetting("weather", !WeatherEnabled); });
        }

        void DrawAgendaSettings(float y)
        {
            Toggle("tgAgenda", 18, y + 6, "Agenda", AgendaEnabled, delegate { SetSetting("agenda.enabled", !AgendaEnabled); });
        }

        void DrawShelfSettings(float y)
        {
            Toggle("tgShelf", 18, y + 6, "Estantería", ShelfEnabled, delegate { SetSetting("shelf.enabled", !ShelfEnabled); });
        }

        void DrawClipboardSettings(float y)
        {
            Toggle("tgClip", 18, y + 6, "Portapapeles", ClipboardEnabled, delegate { SetSetting("clipboard", !ClipboardEnabled); });
        }

        void DrawNotifSettings(float y)
        {
            float cy = y + 6;
            Toggle("tgNotif", 18, cy, "Avisos", NotifEnabled, delegate { SetSetting("notif", !NotifEnabled); });
            cy += 34;
            float x = Toggle("tgNotifText", 18, cy, "Contenido", NotifContent, delegate { SetSetting("notif.content", !NotifContent); });
            Toggle("tgNotifAll", x + 6, cy, "Todas", NotifAllApps, delegate { SetSetting("notif.all", !NotifAllApps); });
        }

        void DrawRankingSettings(float y, float w)
        {
            const float labelX = 18, controlX = 132;
            float cy = y + 6;

            SettingLabel("Juego", labelX, cy, true);
            Segmented("poegame", controlX, cy, new[] { "PoE 2", "PoE 1" }, guild.Poe1 ? 1 : 0, true,
                      i => SetSetting("poe.game", i == 1 ? "poe1" : "poe2"));
            cy += 38;

            SettingLabel(guild.Poe1 ? "Liga PoE 1" : "Liga PoE 2", labelX, cy, true);
            LeaguePicker("poe2league", controlX, cy, GuildLeagueMask, delegate(int i)
            {
                int next = GuildLeagueMask ^ (1 << i);
                if (next != 0) SetSetting(guild.Poe1 ? "poe1.leagues" : "poe2.leagues", next);
            });
            cy += 38;

            SettingLabel(guild.Poe1 ? "Guild PoE 1" : "Guild PoE 2", labelX, cy, true);
            var guildBtn = new RectangleF(controlX, cy - 13, 94, 26);
            paint.FillRound(guildBtn, 13, Hover("poe2guild") ? Theme.FillHover : Theme.Fill);
            paint.TextCenter("Configurar", Theme.Semi(11.5f), Theme.Text, guildBtn.X + guildBtn.Width / 2, cy);
            AddHit(guildBtn, "poe2guild", delegate { OpenGuildConfig(); });
            Color rosterColor = GuildRoster.Status(guild.Poe1).IndexOf("caducada", StringComparison.OrdinalIgnoreCase) >= 0
                ? Theme.Orange : Theme.Faint;
            paint.Text(GuildRoster.Name(guild.Poe1) + " · " + GuildRoster.Status(guild.Poe1), Theme.Ui(10.5f), rosterColor,
                       guildBtn.Right + 10, cy, w - guildBtn.Right - 28, StringAlignment.Near);
            cy += 38;

            Toggle("tgGuild", labelX, cy, "Ranking", GuildEnabled, delegate { SetSetting("poe2.enabled", !GuildEnabled); });
        }

        void DrawMonitorSettings(float y)
        {
            paint.Text("Hasta 3 métricas se eligen dentro de la pestaña Monitoring.", Theme.Ui(10.5f), Theme.Faint,
                       18, y + 6, 404, StringAlignment.Near);
        }

        void SettingLabel(string text, float x, float cy, bool enabled)
        {
            paint.Text(text, Theme.Ui(12f), enabled ? Theme.Sub : Theme.Faint, x, cy);
        }

        /// <summary>Pill-shaped segmented control; returns its right edge.</summary>
        float Segmented(string id, float x, float cy, string[] options, int selected, bool enabled, Action<int> pick)
        {
            var font = Theme.Semi(11.5f);
            const float height = 26, pad = 11;
            var widths = new float[options.Length];
            float total = 4;
            for (int i = 0; i < options.Length; i++) { widths[i] = paint.Measure(options[i], font) + pad * 2; total += widths[i]; }

            float baseAlpha = paint.Alpha;
            if (!enabled) paint.Alpha = baseAlpha * 0.4f;
            paint.FillRound(new RectangleF(x, cy - height / 2, total, height), height / 2, Theme.Fill);
            float ox = x + 2;
            for (int i = 0; i < options.Length; i++)
            {
                int k = i;
                var r = new RectangleF(ox, cy - height / 2 + 2, widths[i], height - 4);
                bool on = i == selected;
                if (on) FillSegment(r, r.Height / 2, i == 0, i == options.Length - 1, Theme.IsLight ? Color.White : Theme.FillHover);
                else if (enabled && Hover(id + i)) FillSegment(r, r.Height / 2, i == 0, i == options.Length - 1, Theme.Fill);
                paint.TextCenter(options[i], font, on ? Theme.Text : Theme.Sub, r.X + r.Width / 2, cy);
                if (enabled && !on) AddHit(r, id + i, delegate { pick(k); });
                ox += widths[i];
            }
            paint.Alpha = baseAlpha;
            return x + total;
        }

        /// <summary>Multi-select pill row: every league can be on or off at the same time.</summary>
        float LeaguePicker(string id, float x, float cy, int mask, Action<int> toggle)
        {
            var font = Theme.Semi(11.5f);
            const float height = 26, pad = 11;
            var widths = new float[PoeLeagues.Labels.Length];
            float total = 4;
            for (int i = 0; i < widths.Length; i++)
            {
                widths[i] = paint.Measure(PoeLeagues.Labels[i], font) + pad * 2;
                total += widths[i];
            }

            paint.FillRound(new RectangleF(x, cy - height / 2, total, height), height / 2, Theme.Fill);
            float ox = x + 2;
            for (int i = 0; i < widths.Length; i++)
            {
                int k = i;
                var r = new RectangleF(ox, cy - height / 2 + 2, widths[i], height - 4);
                bool on = (mask & (1 << i)) != 0;
                Color c = PoeLeagues.ColorFor(i);
                if (on) FillSegment(r, r.Height / 2, i == 0, i == widths.Length - 1, Theme.WithAlpha(c, 0.22f));
                else if (Hover(id + i)) FillSegment(r, r.Height / 2, i == 0, i == widths.Length - 1, Theme.FillHover);
                paint.TextCenter(PoeLeagues.Labels[i], font, on ? c : Theme.Sub, r.X + r.Width / 2, cy);
                AddHit(r, id + i, delegate { toggle(k); });
                ox += widths[i];
            }
            return x + total;
        }

        /// <summary>Fills a segment with rounded outer corners only.</summary>
        void FillSegment(RectangleF r, float radius, bool leftRound, bool rightRound, Color color)
        {
            using (var path = SegmentPath(r, radius, leftRound, rightRound))
                paint.G.FillPath(paint.B(color), path);
        }

        static GraphicsPath SegmentPath(RectangleF r, float radius, bool leftRound, bool rightRound)
        {
            float d = radius * 2;
            var path = new GraphicsPath();
            if (leftRound) path.AddArc(r.X, r.Y, d, d, 180, 90);
            else path.AddLine(r.X, r.Y, r.X, r.Y);
            path.AddLine(leftRound ? r.X + radius : r.X, r.Y,
                         rightRound ? r.Right - radius : r.Right, r.Y);
            if (rightRound) path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddLine(r.Right, rightRound ? r.Y + radius : r.Y,
                         r.Right, rightRound ? r.Bottom - radius : r.Bottom);
            if (rightRound) path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddLine(rightRound ? r.Right - radius : r.Right, r.Bottom,
                         leftRound ? r.X + radius : r.X, r.Bottom);
            if (leftRound) path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.AddLine(r.X, leftRound ? r.Bottom - radius : r.Bottom,
                         r.X, leftRound ? r.Y + radius : r.Y);
            path.CloseFigure();
            return path;
        }

        /// <summary>On/off chip with a dot; returns its right edge.</summary>
        float Toggle(string id, float x, float cy, string label, bool on, Action toggle)
        {
            var font = Theme.Semi(11.5f);
            float width = paint.Measure(label, font) + 34;
            var r = new RectangleF(x, cy - 14, width, 28);
            Color accent = Theme.Prayer;
            paint.FillRound(r, 14, on ? Theme.WithAlpha(accent, 0.2f) : Hover(id) ? Theme.FillHover : Theme.Fill);
            if (on) paint.FillCircle(r.X + 14, cy, 4f, accent);
            else paint.G.DrawEllipse(paint.P(Theme.Sub, 1.3f), r.X + 10, cy - 4, 8, 8);
            paint.Text(label, font, on ? accent : Theme.Sub, r.X + 24, cy);
            AddHit(r, id, toggle);
            return r.Right;
        }

        void DrawSwatch(int index, float cx, float cy, float radius)
        {
            var rect = new RectangleF(cx - radius, cy - radius, radius * 2, radius * 2);
            switch (Theme.Names[index])
            {
                case "hitam":
                    paint.FillCircle(cx, cy, radius, Color.Black);
                    paint.G.DrawEllipse(paint.P(Color.FromArgb(90, 255, 255, 255), 1f), rect);
                    break;
                case "adaptif":
                    paint.G.FillPie(paint.B(Color.FromArgb(255, 236, 72, 153)), rect.X, rect.Y, rect.Width, rect.Height, 90, 120);
                    paint.G.FillPie(paint.B(Color.FromArgb(255, 59, 130, 246)), rect.X, rect.Y, rect.Width, rect.Height, 210, 120);
                    paint.G.FillPie(paint.B(Color.FromArgb(255, 250, 204, 21)), rect.X, rect.Y, rect.Width, rect.Height, 330, 120);
                    break;
                case "terang":
                    paint.FillCircle(cx, cy, radius, Color.FromArgb(255, 246, 246, 248));
                    paint.G.DrawEllipse(paint.P(Color.FromArgb(70, 0, 0, 0), 1f), rect);
                    break;
                case "aksen":
                    paint.FillCircle(cx, cy, radius, windowsAccentCached);
                    break;
                case "kaca":
                    using (var lg = new System.Drawing.Drawing2D.LinearGradientBrush(rect, Color.FromArgb((int)(230 * paint.Alpha), 190, 220, 255),
                                                                                     Color.FromArgb((int)(150 * paint.Alpha), 120, 140, 200), 45f))
                        paint.G.FillEllipse(lg, rect);
                    paint.G.DrawArc(paint.P(Color.FromArgb(230, 255, 255, 255), 1.4f), RectangleF.Inflate(rect, -2.5f, -2.5f), 200, 110);
                    break;
                default:
                    paint.FillCircle(cx, cy, radius, Color.FromArgb(255, 10, 36, 27));
                    paint.FillCircle(cx + 2.5f, cy - 1.5f, radius * 0.42f, Color.FromArgb(255, 233, 196, 106));
                    break;
            }
        }
    }
}
