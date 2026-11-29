using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace Gili
{
    /// <summary>
    /// Read-only agenda: events come from the user's Google Calendar (secret iCal address), a countdown on the
    /// island in the last 15 minutes, an alert with an "Entrar" button before the start and another when it
    /// begins, and the Agenda tab. Nothing is ever written back to the calendar.
    /// </summary>
    partial class IslandForm
    {
        static readonly Color MeetColor = Color.FromArgb(255, 110, 150, 255);
        List<CalEvent> icalEvents = new List<CalEvent>();
        List<CalEvent> agenda = new List<CalEvent>();
        DateTime nextIcalUtc = DateTime.MinValue;
        bool icalBusy;
        readonly HashSet<string> meetingAlerts = new HashSet<string>();
        readonly Spring agendaScroll = new Spring(0, 320, 32, 0.2f);

        bool AgendaEnabled { get { return settings.GetBool("agenda.enabled", true); } }
        bool MeetingAlertsOn { get { return settings.GetBool("meeting.notify", true); } }

        /// <summary>Rebuilds the agenda for today and the next week.</summary>
        void RefreshAgenda()
        {
            if (!AgendaEnabled) { agenda = new List<CalEvent>(); return; }
            var from = DateTime.Today;
            var to = from.AddDays(8);
            var list = new List<CalEvent>();
            foreach (var e in icalEvents) if (e.End > from && e.Start < to) list.Add(e);
            list.Sort((a, b) =>
            {
                int byStart = a.Start.CompareTo(b.Start);
                return byStart != 0 ? byStart : string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
            });
            agenda = list;
        }

        void MaybeRefreshIcal()
        {
            if (!AgendaEnabled) return;
            string urls = settings.Get("calendar.ics", "").Trim();
            if (urls.Length == 0 || icalBusy || DateTime.UtcNow < nextIcalUtc) return;
            icalBusy = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                var events = CalendarFeed.Events(urls.Split('|'), DateTime.Today, DateTime.Today.AddDays(8));
                Post(() =>
                {
                    icalBusy = false;
                    if (!AgendaEnabled || settings.Get("calendar.ics", "").Trim().Length == 0)
                    {
                        // The user disconnected or disabled the agenda while the feed was downloading.
                        icalEvents = new List<CalEvent>();
                        agenda = new List<CalEvent>();
                        Kick();
                        return;
                    }
                    icalEvents = events;
                    nextIcalUtc = DateTime.UtcNow.AddMinutes(10);
                    RefreshAgenda();
                    Kick();
                });
            });
        }

        /// <summary>The event to count down to: starting within 15 minutes (or in progress for its first 5).</summary>
        CalEvent SoonMeeting()
        {
            if (!AgendaEnabled || !MeetingAlertsOn) return null;
            var now = DateTime.Now;
            foreach (var e in agenda)
            {
                if (e.AllDay) continue;
                if (e.Start > now.AddMinutes(15)) break;
                if (e.Start > now || now < e.Start.AddMinutes(5)) return e;
            }
            return null;
        }

        CalEvent OngoingOrNext()
        {
            if (!AgendaEnabled) return null;
            var now = DateTime.Now;
            CalEvent allDay = null;
            foreach (var e in agenda)
            {
                if (e.AllDay)
                {
                    if (allDay == null && e.End > now) allDay = e;
                    continue;
                }
                if (e.End > now) return e;
            }
            return allDay;
        }

        /// <summary>Called every second: the reminder before the start and the "it's starting" alert.</summary>
        void CheckMeetings()
        {
            if (!AgendaEnabled || !MeetingAlertsOn) return;
            var now = DateTime.Now;
            foreach (var e in agenda)
            {
                if (e.AllDay) continue;
                if (e.Start > now.AddMinutes(e.RemindMin + 1)) break;
                string key = e.Uid + "|" + e.Start.ToString("yyyyMMddHHmm");
                var remindAt = e.Start.AddMinutes(-e.RemindMin);
                if (e.RemindMin > 0 && now >= remindAt && now < e.Start && !meetingAlerts.Contains(key + "|soon"))
                {
                    meetingAlerts.Add(key + "|soon");
                    ShowMeetingAlert(e, false);
                }
                else if (now >= e.Start && now < e.Start.AddMinutes(2) && !meetingAlerts.Contains(key + "|start"))
                {
                    meetingAlerts.Add(key + "|start");
                    meetingAlerts.Add(key + "|soon");
                    ShowMeetingAlert(e, true);
                }
            }
        }

        void ShowMeetingAlert(CalEvent e, bool started)
        {
            var t = ShowToast(View.Meeting, started ? 45 : 30, 3, true);
            if (t == null) return;
            t.Data = e;
            t.Flag = started;
            Chime.Meeting();
            Pulse(MeetColor, 3);
        }

        void JoinMeeting(CalEvent e)
        {
            if (e == null || string.IsNullOrEmpty(e.Link)) return;
            try { Process.Start(e.Link); }
            catch (Exception ex) { Log.Write("join meeting: " + ex.Message); }
            DismissToast();
        }

        /// <summary>Connects a Google Calendar secret iCal address copied to the clipboard. Read-only.</summary>
        void LinkIcalFromClipboard()
        {
            string text = "";
            try { if (Clipboard.ContainsText()) text = Clipboard.GetText().Trim(); } catch { }
            if (!CalendarFeed.LooksLikeIcs(text))
            {
                ShowInfo(Theme.IconCalendar, MeetColor, "Copia la dirección iCal secreta", "Google Calendar › Ajustes", true);
                try { Process.Start("https://calendar.google.com/calendar/u/0/r/settings"); }
                catch { }
                return;
            }
            settings.Set("calendar.ics", text);
            settings.Save();
            nextIcalUtc = DateTime.MinValue;
            icalBusy = false;
            MaybeRefreshIcal();
            ShowInfo(Theme.IconCalendar, MeetColor, "Google Calendar conectado", "Solo lectura", true);
        }

        void DisconnectIcal()
        {
            settings.Set("calendar.ics", "");
            settings.Save();
            icalEvents = new List<CalEvent>();
            agenda = new List<CalEvent>();
            nextIcalUtc = DateTime.MinValue;
            ShowInfo(Theme.IconCalendar, Theme.Sub, "Google Calendar desconectado", "", true);
            Kick();
        }

        static string MeetTime(DateTime t) { return t.ToString("HH':'mm", System.Globalization.CultureInfo.InvariantCulture); }

        static string DayLabel(DateTime d)
        {
            if (d.Date == DateTime.Today) return "Hoy";
            if (d.Date == DateTime.Today.AddDays(1)) return "Mañana";
            return DayNames[(int)d.DayOfWeek] + ", " + d.Day + " " + MonthNames[d.Month - 1];
        }

        static string Until(TimeSpan left)
        {
            if (left.TotalSeconds <= 0) return "en curso";
            int minutes = (int)Math.Ceiling(left.TotalMinutes);
            if (minutes < 60) return "en " + minutes + " min";
            if (minutes < 24 * 60) return "en " + (minutes / 60) + " h " + (minutes % 60) + " min";
            return "";
        }

        // ---- views ---------------------------------------------------------------------------------

        void DrawCalendarIcon(float cx, float cy, float size, Color c)
        {
            float s = size / 16f;
            var body = new RectangleF(cx - 7 * s, cy - 6 * s, 14 * s, 13 * s);
            using (var path = Theme.Round(body, 2.5f * s)) paint.G.DrawPath(paint.P(c, 1.5f * s), path);
            paint.G.DrawLine(paint.P(c, 1.5f * s), body.X, body.Y + 4 * s, body.Right, body.Y + 4 * s);
            paint.G.DrawLine(paint.P(c, 1.6f * s), cx - 3.5f * s, cy - 8 * s, cx - 3.5f * s, cy - 4.5f * s);
            paint.G.DrawLine(paint.P(c, 1.6f * s), cx + 3.5f * s, cy - 8 * s, cx + 3.5f * s, cy - 4.5f * s);
            paint.FillCircle(cx - 2.5f * s, cy + 3 * s, 1.2f * s, c);
            paint.FillCircle(cx + 2.5f * s, cy + 3 * s, 1.2f * s, c);
        }

        void DrawMeetingSoon(float w, float h)
        {
            var e = SoonMeeting();
            if (e == null) return;
            float cy = h / 2;
            DrawCalendarIcon(20, cy, 15, MeetColor);
            var left = e.Start - DateTime.Now;
            string right = left.TotalSeconds > 0 ? "−" + Mmss(left.TotalMilliseconds) : "ahora";
            float rw = paint.Measure(right, Theme.Semi(14.5f));
            paint.Text(e.Title, Theme.Semi(12.5f), Theme.Text, 34, cy, w - 34 - rw - 30 - PrivacyExtra(), StringAlignment.Near);
            paint.TextRight(right, Theme.Semi(14.5f), MeetColor, w - 16 - PrivacyExtra(), cy);
            DrawPrivacyDot(w, cy);
        }

        void DrawMeetingAlert(float w, float h)
        {
            var e = toast != null ? toast.Data as CalEvent : null;
            if (e == null) return;
            bool started = toast.Flag;
            paint.FillCircle(37, 36, 19, Theme.WithAlpha(MeetColor, 0.2f));
            DrawCalendarIcon(37, 36, 18, MeetColor);
            string head = started ? "Empieza el evento" : "Empieza en " + Math.Max(1, (int)Math.Ceiling((e.Start - DateTime.Now).TotalMinutes)) + " min";
            paint.Text(head, Theme.Ui(11.5f), MeetColor, 68, 22, w - 86, StringAlignment.Near);
            paint.Text(e.Title, Theme.Semi(15f), Theme.Text, 68, 42, w - 86, StringAlignment.Near);
            float bw = w - 36;
            if (!string.IsNullOrEmpty(e.Link))
            {
                float joinW = bw * 0.62f;
                PillButton(new RectangleF(18, 70, joinW, 32), "meetJoin", "Entrar", MeetColor, Color.White, delegate { JoinMeeting(e); });
                PillButton(new RectangleF(18 + joinW + 10, 70, bw - joinW - 10, 32), "meetClose", "Cerrar", Theme.Fill, Theme.Text, DismissToast);
            }
            else PillButton(new RectangleF(18, 70, bw, 32), "meetClose", "Vale", Theme.Fill, Theme.Text, DismissToast);
        }

        void DrawAgendaPage(float w, float h)
        {
            var now = DateTime.Now;
            float top = 50;
            var next = OngoingOrNext();
            string headline = next == null ? "Sin eventos"
                            : next.AllDay ? (next.Start.Date == now.Date ? "Hoy · todo el día" : DayLabel(next.Start) + " · todo el día")
                            : next.Start <= now ? "En curso"
                            : DayLabel(next.Start) + " · " + Until(next.Start - now);
            paint.Text("Agenda", Theme.Semi(14f), Theme.Text, 20, top + 3);
            paint.Text(headline, Theme.Ui(11.5f), Theme.Sub, 20 + paint.Measure("Agenda", Theme.Semi(14f)) + 10, top + 3, w - 200, StringAlignment.Near);

            float listTop = top + 24, rowH = 38;
            var area = new RectangleF(12, listTop - 2, w - 24, h - listTop - 38);
            bool linked = settings.Get("calendar.ics", "").Length > 0;
            if (agenda.Count == 0)
            {
                DrawCalendarIcon(w / 2, listTop + 34, 22, Theme.Faint);
                string empty = linked ? "No hay eventos esta semana" : "Conecta tu Google Calendar (solo lectura)";
                paint.TextCenter(empty, Theme.Ui(12f), Theme.Sub, w / 2, listTop + 66);
            }
            var state = g.Save();
            g.SetClip(area, CombineMode.Intersect);
            string lastDay = null;
            float y = listTop - agendaScroll.Value;
            for (int i = 0; i < agenda.Count; i++)
            {
                var e = agenda[i];
                string day = DayLabel(e.Start);
                if (day != lastDay)
                {
                    lastDay = day;
                    paint.Text(day.ToUpperInvariant(), Theme.Semi(10f), Theme.Faint, 22, y + 8);
                    y += 18;
                }
                var row = new RectangleF(16, y, w - 32, rowH - 4);
                bool ongoing = e.Start <= now && e.End > now, past = e.End <= now;
                if (ongoing) paint.FillRound(row, 11, Theme.WithAlpha(MeetColor, 0.2f));
                else if (Hover("agenda" + i)) paint.FillRound(row, 11, Theme.Fill);
                float a0 = paint.Alpha;
                if (past) paint.Alpha = a0 * 0.45f;
                if (e.AllDay)
                {
                    paint.Text("Todo el día", Theme.Ui(10.5f), ongoing ? MeetColor : Theme.Text, row.X + 9, row.Y + row.Height / 2);
                }
                else
                {
                    paint.Text(MeetTime(e.Start), Theme.Semi(12.5f), ongoing ? MeetColor : Theme.Text, row.X + 10, row.Y + row.Height / 2 - 7);
                    paint.Text(MeetTime(e.End), Theme.Ui(10.5f), Theme.Faint, row.X + 10, row.Y + row.Height / 2 + 8);
                }
                bool hasJoin = !string.IsNullOrEmpty(e.Link) && !past;
                float textX = row.X + (e.AllDay ? 78 : 58);
                float textRight = row.Right - (hasJoin ? 80 : 12);
                paint.Text(e.Title, Theme.Semi(12.5f), Theme.Text, textX, row.Y + row.Height / 2, textRight - textX, StringAlignment.Near);
                paint.Alpha = a0;
                if (hasJoin)
                {
                    var ev = e;
                    var join = new RectangleF(row.Right - 72, row.Y + row.Height / 2 - 12, 64, 24);
                    PillButton(join, "agendaJoin" + i, "Entrar", ongoing || (e.Start - now).TotalMinutes <= 10 ? MeetColor : Theme.Fill,
                               ongoing || (e.Start - now).TotalMinutes <= 10 ? Color.White : Theme.Text, delegate { JoinMeeting(ev); });
                }
                y += rowH;
            }
            g.Restore(state);

            // footer: Google Calendar connection (read-only)
            var foot = new RectangleF(16, h - 30, w - 32, 22);
            if (!linked)
            {
                if (Hover("icalLink")) paint.FillRound(foot, 11, Theme.Fill);
                paint.TextCenter("Conectar Google Calendar (solo lectura)", Theme.Ui(10.5f), Theme.Faint, w / 2, foot.Y + 11);
                AddHit(foot, "icalLink", LinkIcalFromClipboard);
            }
            else
            {
                var quit = new RectangleF(foot.Right - 58, foot.Y, 58, foot.Height);
                if (Hover("icalOff")) paint.FillRound(quit, 11, Theme.Fill);
                paint.TextCenter("Google Calendar · solo lectura", Theme.Ui(10.5f), Theme.Faint, foot.X + (foot.Width - 58) / 2, foot.Y + 11);
                paint.TextCenter("Quitar", Theme.Ui(10.5f), Theme.Sub, quit.X + quit.Width / 2, foot.Y + 11);
                AddHit(quit, "icalOff", DisconnectIcal);
            }
        }

        void ScrollAgenda(int delta)
        {
            float content = 0;
            string lastDay = null;
            foreach (var e in agenda) { string d = DayLabel(e.Start); if (d != lastDay) { lastDay = d; content += 18; } content += 38; }
            float max = Math.Max(0, content - (PageHeight(AgendaPage) - 110));
            agendaScroll.Target = Math.Max(0, Math.Min(max, agendaScroll.Target - delta / 120f * 38));
            Kick();
        }
    }
}
