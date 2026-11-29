using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Gili
{
    /// <summary>
    /// "FullScreen" size: the open island covers the monitor and lays out every tab at once in
    /// a masonry of cards. It stays until the × is pressed, even if another app takes focus.
    /// </summary>
    partial class IslandForm
    {
        static readonly int[] FullScreenPages = { 0, WeatherPage, ShelfPage, NotifPage, ClipboardPage, AgentsPage, SystemPage, AssistantPage, SettingsPage };
        const float CardW = 440f, CardGap = 14f;

        void DrawFullScreen(float w, float h, DateTime now)
        {
            // Keep the backdrop clickable so clicks do not fall through, but do not close on it.
            AddHit(new RectangleF(0, 0, w, h), "fullBackdrop", delegate { });

            const float padL = 30, padR = 30, padT = 86, padB = 30;
            var area = new RectangleF(padL, padT, Math.Max(120f, w - padL - padR), Math.Max(120f, h - padT - padB));

            // Pick the column count that lets the cards be as large as possible.
            int cols = 2;
            float fit = 0f, compW = 0f, compH = 0f;
            for (int n = 2; n <= 4; n++)
            {
                float nw, nh;
                LayoutFullScreen(n, out nw, out nh);
                float f = Math.Min(area.Width / nw, area.Height / nh);
                f = Math.Min(f, 1.55f);
                if (f > fit) { fit = f; cols = n; compW = nw; compH = nh; }
            }

            paint.Text("Todo", Theme.Semi(19f), Theme.Text, padL, 34);
            paint.Text(DateText(), Theme.Ui(12f), Theme.Sub, padL, 58);

            float x0 = area.X + (area.Width - compW * fit) / 2f;
            float y0 = area.Y + (area.Height - compH * fit) / 2f;
            var colH = new float[cols];

            foreach (int pg in FullScreenPages)
            {
                int c = 0;
                for (int i = 1; i < cols; i++) if (colH[i] < colH[c]) c = i;
                float cardH = PageHeight(pg);
                var card = new RectangleF(x0 + c * (CardW + CardGap) * fit, y0 + colH[c] * fit, CardW * fit, cardH * fit);
                colH[c] += cardH + CardGap;

                float radius = 10f + 8f * Math.Min(1f, fit);
                paint.FillRound(card, radius, Theme.WithAlpha(Theme.Text, 0.045f));
                using (var pen = new Pen(Theme.WithAlpha(Theme.Text, 0.07f), 1f))
                using (var outline = Theme.Round(card, radius)) g.DrawPath(pen, outline);

                // The card itself swallows clicks on its empty space; the page's own hits are added after.
                AddHit(card, "fullCard" + pg, delegate { });

                var state = g.Save();
                using (var clip = Theme.Round(card, radius)) g.SetClip(clip, CombineMode.Intersect);
                g.TranslateTransform(card.X, card.Y);
                g.ScaleTransform(fit, fit);
                PointF oldOrigin = hitOrigin;
                float oldScale = hitScale;
                RectangleF oldClip = hitClip;
                hitOrigin = new PointF(card.X, card.Y);
                hitScale = fit;
                hitClip = card;
                DrawPage(pg, CardW, cardH, now);
                hitOrigin = oldOrigin;
                hitScale = oldScale;
                hitClip = oldClip;
                g.Restore(state);
            }

            var close = new RectangleF(w - 30 - 34, 18, 34, 34);
            paint.TextRight("Cierra con la ×", Theme.Ui(11f), Theme.Faint, close.X - 12, 35);
            bool hot = Hover("fullCloseBtn");
            paint.FillCircle(close.X + 17, close.Y + 17, 17, hot ? Theme.FillHover : Theme.Fill);
            paint.TextCenter("×", Theme.Semi(19f), Theme.Text, close.X + 17, close.Y + 17);
            AddHit(close, "fullCloseBtn", delegate { expanded = false; StopVoiceSession(); Kick(); });
        }

        void LayoutFullScreen(int cols, out float outW, out float outH)
        {
            var heights = new float[cols];
            foreach (int pg in FullScreenPages)
            {
                int c = 0;
                for (int i = 1; i < cols; i++) if (heights[i] < heights[c]) c = i;
                heights[c] += PageHeight(pg) + CardGap;
            }
            float tallest = 0;
            foreach (float v in heights) tallest = Math.Max(tallest, v);
            outW = cols * CardW + (cols - 1) * CardGap;
            outH = tallest - CardGap;
        }
    }
}
