using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Gili
{
    /// <summary>
    /// Order in which the collapsed notch picks what to show. The first source with something to
    /// report wins; "Hora y tiempo" is always available, so it acts as the fallback. The rows in
    /// Settings are dragged to reorder them, and both they and the island animate the change.
    /// </summary>
    partial class IslandForm
    {
        static readonly string[] NotchSources = { "media", "fps", "agents", "idle" };
        static readonly string[] NotchSourceLabels = { "Multimedia", "FPS del juego", "Agentes Herdr", "Hora y tiempo" };

        const float PriorityRowH = 26f, PriorityRowGap = 4f, PriorityRowX = 18f;
        const float PriorityListTopDefault = 632f;
        float priorityListTop = PriorityListTopDefault;

        // One spring per source: its value is the row's slot (0..3), so reordering slides the rows.
        readonly Dictionary<string, Spring> prioritySlots = new Dictionary<string, Spring>();
        string priorityDragId;
        int priorityDragFrom = -1, priorityDragTo = -1;
        float priorityDragGrab, priorityDragY, priorityDragSlot;

        /// <summary>The user's order, with unknown or repeated ids dropped and missing ones appended.</summary>
        string[] NotchOrder()
        {
            var order = new List<string>();
            foreach (string part in settings.Get("notch.order", "").Split(','))
            {
                string id = part.Trim().ToLowerInvariant();
                if (Array.IndexOf(NotchSources, id) >= 0 && !order.Contains(id)) order.Add(id);
            }
            foreach (string id in NotchSources) if (!order.Contains(id)) order.Add(id);
            return order.ToArray();
        }

        static string NotchSourceLabel(string id)
        {
            int i = Array.IndexOf(NotchSources, id);
            return i >= 0 ? NotchSourceLabels[i] : id;
        }

        bool NotchSourceAvailable(string id)
        {
            switch (id)
            {
                case "media": return MediaVisible();
                case "fps": return gamePid > 0;
                case "agents": return AgentsBusy();
                default: return true; // idle: clock and weather are always there
            }
        }

        /// <summary>First source in the user's order that has something to show.</summary>
        string NotchWinner()
        {
            foreach (string id in NotchOrder()) if (NotchSourceAvailable(id)) return id;
            return "idle";
        }

        /// <summary>Page whose summary represents the winning source, or -1 when the clock is enough.</summary>
        int SummaryPageForWinner(string winner)
        {
            if (winner == "fps") return SystemPage;
            if (winner == "agents") return AgentsPage;
            return -1;
        }

        bool AgentsBusy()
        {
            if (!HerdrEnabled || !herdrOnline) return false;
            foreach (var a in herdrAgents) if (a.Working || a.Blocked) return true;
            return false;
        }

        /// <summary>The priority list drives these summaries, so a pin on them no longer freezes the notch.</summary>
        static bool PriorityManagedPage(int page) { return page == 0 || page == SystemPage || page == AgentsPage; }

        /// <summary>Page shown by the collapsed island: the pin's page, or the preferred automatic source.</summary>
        int SummaryPage
        {
            get
            {
                int pin = PinnedPage;
                if (pin >= 0 && !PriorityManagedPage(pin)) return pin;
                return SummaryPageForWinner(NotchWinner());
            }
        }

        /// <summary>True while the summary comes from the automatic order instead of a pinned page.</summary>
        bool SummaryFromPriority
        {
            get { int pin = PinnedPage; return pin < 0 || PriorityManagedPage(pin); }
        }

        string NotchSourceStatus(string id)
        {
            switch (id)
            {
                case "media":
                    if (!mediaInfo.Present) return "Sin música";
                    return mediaInfo.Playing ? "Sonando" : "En pausa";
                case "fps":
                    return gamePid > 0 ? ((int)Math.Round(gameFps)) + " FPS" : "Sin juego";
                case "agents":
                    if (!AgentsBusy()) return "Sin agentes";
                    int busy = 0;
                    foreach (var a in herdrAgents) if (a.Working || a.Blocked) busy++;
                    return busy + (busy == 1 ? " activo" : " activos");
                default:
                    return "Siempre";
            }
        }

        Spring PrioritySlot(string id)
        {
            Spring s;
            if (!prioritySlots.TryGetValue(id, out s))
            {
                s = new Spring(Math.Max(0, Array.IndexOf(NotchOrder(), id)), 320f, 30f, 0.002f);
                prioritySlots[id] = s;
            }
            return s;
        }

        void StepPrioritySlots(float dt)
        {
            foreach (var s in prioritySlots.Values) s.Step(dt);
        }

        bool PrioritySlotsMoving()
        {
            foreach (var s in prioritySlots.Values) if (!s.Settled) return true;
            return false;
        }

        /// <summary>Draws the list. Called at the bottom of the Settings page.</summary>
        void DrawNotchPriority(float w, float y)
        {
            SettingLabel("Prioridad del notch", PriorityRowX, y, true);
            paint.TextRight("Arrastra para ordenar", Theme.Ui(10.5f), Theme.Faint, w - PriorityRowX, y);
            y += 20;
            priorityListTop = y;

            string[] order = NotchOrder();
            string winner = NotchWinner();

            // While a row is being dragged, the others already make room for it: draw the list as it
            // would look if the row were dropped now, and let the springs animate each row's slot.
            var preview = new List<string>(order);
            if (priorityDragId != null)
            {
                preview.Remove(priorityDragId);
                preview.Insert(Math.Max(0, Math.Min(preview.Count, priorityDragTo)), priorityDragId);
            }
            var slotOf = new Dictionary<string, int>();
            for (int i = 0; i < preview.Count; i++) slotOf[preview[i]] = i;
            foreach (string id in preview)
            {
                if (id == priorityDragId) continue;
                PrioritySlot(id).Target = slotOf[id];
            }

            foreach (string id in preview) if (id != priorityDragId) DrawPriorityRow(id, slotOf[id], w, winner);
            if (priorityDragId != null) DrawPriorityRow(priorityDragId, slotOf[priorityDragId], w, winner);
        }

        void DrawPriorityRow(string id, int number, float w, string winner)
        {
            bool dragged = id == priorityDragId;
            float top = dragged
                ? priorityDragY - priorityDragGrab
                : priorityListTop + PrioritySlot(id).Value * (PriorityRowH + PriorityRowGap);
            var r = new RectangleF(PriorityRowX, top, w - PriorityRowX * 2, PriorityRowH);
            bool active = id == winner;

            if (dragged)
            {
                // Lifted look: soft shadow, an opaque base so the row underneath does not show
                // through, a stronger fill and an accent outline.
                paint.FillRound(new RectangleF(r.X - 2, r.Y + 3, r.Width + 4, r.Height), 13, Color.FromArgb(70, 0, 0, 0));
                paint.FillRound(r, 12, Color.FromArgb(236, bgColor));
                paint.FillRound(r, 12, Theme.FillHover);
                using (var path = Theme.Round(r, 12))
                    paint.G.DrawPath(paint.P(Theme.WithAlpha(Theme.DefaultAccent, 0.85f), 1.2f), path);
            }
            else
            {
                Color fill = active ? Theme.WithAlpha(Theme.DefaultAccent, 0.16f) : Hover("prio:" + id) ? Theme.FillHover : Theme.Fill;
                paint.FillRound(r, 12, fill);
            }

            float cy = r.Y + r.Height / 2;
            for (int d = 0; d < 3; d++) paint.FillCircle(r.X + 12, cy - 4 + d * 4, 1.2f, Theme.Faint);
            paint.Text((number + 1).ToString(), Theme.Ui(10.5f), Theme.Faint, r.X + 22, cy);
            paint.Text(NotchSourceLabel(id), Theme.Semi(11.5f), active ? Theme.Text : Theme.Sub,
                       r.X + 38, cy, r.Width - 150, StringAlignment.Near);
            paint.TextRight(NotchSourceStatus(id), Theme.Ui(10.5f), active ? Theme.DefaultAccent : Theme.Faint, r.Right - 12, cy);
            if (!dragged) AddHit(r, "prio:" + id, delegate { }); // the row is a drag handle, not a button
        }

        /// <summary>Starts dragging a row. Returns false when the id is not part of the list.</summary>
        bool BeginPriorityDrag(string id, float y)
        {
            int index = Array.IndexOf(NotchOrder(), id);
            if (index < 0) return false;
            float rowTop = priorityListTop + PrioritySlot(id).Value * (PriorityRowH + PriorityRowGap);
            priorityDragId = id;
            priorityDragFrom = priorityDragTo = index;
            priorityDragGrab = Math.Max(0f, Math.Min(PriorityRowH, y - rowTop));
            priorityDragY = y;
            priorityDragSlot = PrioritySlot(id).Value;
            Cursor = Cursors.SizeNS;
            Capture = true;
            Kick();
            return true;
        }

        /// <summary>Moves the dragged row with the pointer and picks the slot it would land in.</summary>
        void UpdatePriorityDrag(float y)
        {
            if (priorityDragId == null) return;
            priorityDragY = y;
            float top = y - priorityDragGrab;
            priorityDragSlot = (top - priorityListTop) / (PriorityRowH + PriorityRowGap);
            int last = Math.Max(0, NotchOrder().Length - 1);
            int to = (int)Math.Round((top + PriorityRowH / 2f - priorityListTop) / (PriorityRowH + PriorityRowGap));
            priorityDragTo = Math.Max(0, Math.Min(last, to));
            Kick();
        }

        void ResetPriorityDrag()
        {
            if (priorityDragId == null && priorityDragFrom < 0) return;
            priorityDragId = null;
            priorityDragFrom = priorityDragTo = -1;
            if (Capture) Capture = false;
            Cursor = Cursors.Default;
            // A cancelled drag: the previewed rows slide back to the saved order.
            foreach (var pair in prioritySlots) pair.Value.Target = Math.Max(0, Array.IndexOf(NotchOrder(), pair.Key));
            Kick();
        }

        void DropPriorityRow()
        {
            string id = priorityDragId;
            int from = priorityDragFrom, to = priorityDragTo;
            float slot = priorityDragSlot;
            ResetPriorityDrag();
            if (id == null || from < 0 || to < 0) return;

            if (to != from)
            {
                var order = new List<string>(NotchOrder());
                if (from >= order.Count) return;
                order.RemoveAt(from);
                order.Insert(Math.Max(0, Math.Min(order.Count, to)), id);
                // The dragged row settles from where the pointer left it; the rest are already there.
                Spring dragged = PrioritySlot(id);
                dragged.Value = slot;
                dragged.Velocity = 0;
                dragged.Target = to;
                SetSetting("notch.order", string.Join(",", order.ToArray()));
            }
            else
            {
                PrioritySlot(id).Target = from; // dropped in place: slide back from the pointer
                Kick();
            }
        }
    }
}
