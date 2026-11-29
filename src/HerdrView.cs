using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Gili
{
    /// <summary>Herdr agents: live list in their own tab and a toast when one needs the person.</summary>
    partial class IslandForm
    {
        bool HerdrEnabled { get { return settings.GetBool("herdr", true); } }

        bool herdrWired;

        void StartHerdr()
        {
            if (!herdr.Available || !HerdrEnabled) return;
            if (!herdrWired)
            {
                herdrWired = true;
                herdr.Changed += list => Post(() => OnHerdrChanged(list));
                herdr.Attention += (a, kind) => Post(() => OnHerdrAttention(a, kind));
            }
            herdrAgents = herdr.Agents;
            herdr.Start();
        }

        void OnHerdrChanged(List<HerdrAgent> list)
        {
            herdrAgents = list;
            herdrOnline = herdr.Online;
            // The collapsed notch follows the agents too: a new job can switch the priority source.
            Kick();
        }

        void OnHerdrAttention(HerdrAgent a, string kind)
        {
            if (!HerdrEnabled) return;
            if (kind == "blocked")
                ShowAgentToast(Theme.IconBolt, Theme.Orange, "Un agente te espera", AgentLabel(a.Agent) + " · " + a.Project);
            else
                ShowAgentToast(RobotIcon, Theme.Done, "Agente terminado", AgentLabel(a.Agent) + " · " + a.Project);
        }

        void ShowAgentToast(char glyph, Color color, string title, string detail)
        {
            var t = ShowToast(View.Info, 4.0, 2, false, true);
            if (t == null) return;
            t.Glyph = glyph;
            t.Color = color;
            t.Title = title;
            t.Detail = detail;
        }

        bool HasBlockedAgent()
        {
            foreach (var a in herdrAgents) if (a.Blocked) return true;
            return false;
        }

        void ScrollAgents(int delta)
        {
            float max = Math.Max(0, herdrAgents.Count * 52 - (PageHeight(AgentsPage) - 84));
            agentScroll.Target = Math.Max(0, Math.Min(max, agentScroll.Target - delta / 120f * 52 * 2));
            Kick();
        }

        static string AgentLabel(string agent)
        {
            string k = (agent ?? "").ToLowerInvariant();
            if (k.EndsWith(".exe")) k = k.Substring(0, k.Length - 4);
            switch (k)
            {
                case "opencode": return "OpenCode";
                case "claude":
                case "claude-code": return "Claude";
                case "codex": return "Codex";
                case "cursor": return "Cursor";
                case "gemini": return "Gemini";
                case "copilot": return "Copilot";
                case "aider": return "Aider";
                case "pi": return "Pi";
                case "powershell":
                case "pwsh":
                case "cmd": return "Terminal";
                default:
                    if (k.Length == 0) return "Agente";
                    return char.ToUpperInvariant(k[0]) + k.Substring(1);
            }
        }

        static string AgentBadge(string agent)
        {
            string k = (agent ?? "").ToLowerInvariant();
            if (k.EndsWith(".exe")) k = k.Substring(0, k.Length - 4);
            switch (k)
            {
                case "opencode": return "OC";
                case "claude":
                case "claude-code": return "CL";
                case "codex": return "CX";
                case "cursor": return "CU";
                case "gemini": return "GE";
                case "copilot": return "CP";
                case "aider": return "AI";
                case "pi": return "PI";
                default: return k.Length >= 2 ? k.Substring(0, 2).ToUpperInvariant() : (k.Length == 1 ? k.ToUpperInvariant() : "AG");
            }
        }

        static Color AgentColor(string agent)
        {
            string k = (agent ?? "").ToLowerInvariant();
            if (k.EndsWith(".exe")) k = k.Substring(0, k.Length - 4);
            switch (k)
            {
                case "opencode": return Color.FromArgb(255, 232, 232, 237);
                case "claude":
                case "claude-code": return Color.FromArgb(255, 227, 137, 106);
                case "codex": return Color.FromArgb(255, 79, 209, 165);
                case "cursor": return Color.FromArgb(255, 143, 180, 255);
                case "gemini": return Color.FromArgb(255, 122, 167, 255);
                case "copilot": return Color.FromArgb(255, 180, 140, 255);
                case "aider": return Color.FromArgb(255, 155, 225, 93);
                default: return Color.FromArgb(255, 154, 160, 166);
            }
        }

        static Color StatusColor(string status)
        {
            if (status == "working") return Theme.Working;
            if (status == "blocked") return Theme.Blocked;
            if (status == "done") return Theme.Done;
            return Theme.Idle;
        }

        static string StatusWord(string status)
        {
            if (status == "working") return "TRABAJANDO";
            if (status == "blocked") return "TE ESPERA";
            if (status == "done") return "LISTO";
            return "INACTIVO";
        }

        static string ElapsedText(DateTime since, string status)
        {
            double s = Math.Max(0, (DateTime.UtcNow - since).TotalSeconds);
            string value;
            if (s < 60) value = ((int)s) + " s";
            else if (s < 3600) value = ((int)(s / 60)) + " m " + ((int)s % 60).ToString("00") + " s";
            else value = ((int)(s / 3600)) + " h " + ((int)(s / 60) % 60) + " m";
            return status == "working" || status == "blocked" ? value : "hace " + value;
        }

        void DrawAgentsPage(float w, float h)
        {
            var list = herdrAgents;
            int working = 0, blocked = 0, done = 0;
            foreach (var a in list)
            {
                if (a.Status == "working") working++;
                else if (a.Status == "blocked") blocked++;
                else if (a.Status == "done") done++;
            }

            paint.Text("Agentes · " + list.Count, Theme.Ui(11.5f), Theme.Sub, 20, 54);
            float right = w - 20;
            if (done > 0) right = AgentChip(right, 54, done + (done == 1 ? " listo" : " listos"), Theme.Done);
            if (working > 0) right = AgentChip(right, 54, working + " trabajando", Theme.Working);
            if (blocked > 0) right = AgentChip(right, 54, blocked + (blocked == 1 ? " te espera" : " te esperan"), Theme.Blocked);

            if (!herdr.Available || !herdrOnline)
            {
                paint.Icon(RobotIcon, 26, Theme.Faint, w / 2, 100);
                paint.TextCenter("Herdr no está abierto", Theme.Semi(14f), Theme.Sub, w / 2, 138);
                paint.TextCenter("Abre Herdr para ver aquí el estado de tus agentes", Theme.Ui(11.5f), Theme.Faint, w / 2, 160);
                return;
            }

            if (list.Count == 0)
            {
                paint.Icon(RobotIcon, 26, Theme.Faint, w / 2, 100);
                paint.TextCenter("Todo tranquilo", Theme.Semi(14f), Theme.Sub, w / 2, 138);
                paint.TextCenter("Cuando un agente empiece a trabajar aparecerá aquí", Theme.Ui(11.5f), Theme.Faint, w / 2, 160);
                return;
            }

            const float top = 72, rowH = 52;
            var area = new RectangleF(10, top - 2, w - 20, h - top - 6);
            var state = g.Save();
            g.SetClip(area, CombineMode.Intersect);
            for (int i = 0; i < list.Count; i++)
            {
                float y = top + i * rowH - agentScroll.Value;
                if (y + rowH < area.Top || y > area.Bottom) continue;
                var a = list[i];
                var row = new RectangleF(14, y, w - 28, rowH - 6);
                string id = "agent" + i;
                bool hover = Hover(id);
                if (hover) paint.FillRound(row, 14, Theme.Fill);

                Color c = AgentColor(a.Agent);
                Color sc = StatusColor(a.Status);
                paint.FillRound(new RectangleF(row.X + 4, row.Y + 6, 32, 32), 10, Theme.WithAlpha(c, 0.16f));
                paint.TextCenter(AgentBadge(a.Agent), Theme.Semi(10.5f), c, row.X + 20, row.Y + 22);

                float tx = row.X + 44;
                float nameW = paint.Measure(AgentLabel(a.Agent), Theme.Semi(12.5f));
                paint.Text(AgentLabel(a.Agent), Theme.Semi(12.5f), Theme.Text, tx, row.Y + 15);
                paint.FillCircle(tx + nameW + 10, row.Y + 15, 2.2f, sc);
                paint.Text(StatusWord(a.Status), Theme.Semi(9.5f), sc, tx + nameW + 15, row.Y + 15, 90, StringAlignment.Near);

                string sub = a.Project;
                if (a.Space.Length > 0 && !string.Equals(a.Space, a.Project, StringComparison.OrdinalIgnoreCase))
                    sub += " · " + a.Space;
                if (a.Tab.Length > 0) sub += " · " + a.Tab;
                paint.Text(sub, Theme.Ui(11f), Theme.Faint, tx, row.Y + 33, row.Right - tx - 92, StringAlignment.Near);

                paint.TextRight(ElapsedText(a.Since, a.Status), Theme.Ui(11f), Theme.Faint, row.Right - 34, row.Y + 15);
                if (hover)
                {
                    paint.TextRight("\u00BB", Theme.Semi(14f), Theme.Sub, row.Right - 12, row.Y + row.Height / 2);
                }

                var target = a;
                AddHit(row, id, delegate { herdr.Focus(target.Address); });
            }
            g.Restore(state);
        }

        /// <summary>Right-aligned count chip; returns the new right edge.</summary>
        float AgentChip(float right, float cy, string text, Color color)
        {
            var font = Theme.Semi(10.5f);
            float tw = paint.Measure(text, font) + 26;
            var r = new RectangleF(right - tw, cy - 10, tw, 20);
            paint.FillRound(r, 10, Theme.WithAlpha(color, 0.16f));
            paint.FillCircle(r.X + 10, cy, 2.5f, color);
            paint.Text(text, font, color, r.X + 16, cy, r.Width - 20, StringAlignment.Near);
            return r.X - 6;
        }
    }
}
