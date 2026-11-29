using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Gili
{
    /// <summary>The AI tab: a compact DeepSeek chat on top of the local OpenCode service.</summary>
    partial class IslandForm
    {
        class AiLine
        {
            public int Start;
            public string Text;
        }

        readonly AssistantService assistant = new AssistantService();
        readonly System.Windows.Forms.Timer aiCaretTimer = new System.Windows.Forms.Timer();
        string aiQuestion = "", aiAnswer = "", aiError = "";
        string aiInput = "";
        int aiCaret;
        bool aiBusy;
        bool aiInputActive, aiCaretOn, aiCaretTimerReady;
        int aiInputScroll;
        bool aiScreenLoaded, aiScreen, aiUsedScreen, aiCaptureError;
        IntPtr aiContextWindow;
        DateTime aiHoldUntil = DateTime.MinValue;
        IntPtr aiPreviousForeground;

        // ---- focus ---------------------------------------------------------------------------

        /// <summary>
        /// The notch normally never activates (it is WS_EX_NOACTIVATE). While the inline prompt
        /// is open it becomes activatable and takes the keyboard, because typing needs focus.
        /// </summary>
        void SetAiActivatable(bool on)
        {
            if (!IsHandleCreated) return;
            int ex = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE);
            ex = on ? (ex & ~Native.WS_EX_NOACTIVATE) : (ex | Native.WS_EX_NOACTIVATE);
            Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, ex);
        }

        void BeginAssistantInput()
        {
            if (aiBusy) return;
            aiInputActive = true;
            aiInput = "";
            aiCaret = 0;
            aiQuestion = "";
            aiAnswer = "";
            aiError = "";
            aiInputScroll = 0;
            aiHoldUntil = DateTime.MinValue;
            aiCaptureError = false;
            IntPtr foreground = Native.GetForegroundWindow();
            if (foreground != IntPtr.Zero && foreground != Handle) aiContextWindow = foreground;
            else if (aiContextWindow == IntPtr.Zero) aiContextWindow = aiPreviousForeground;
            aiPreviousForeground = foreground;
            SetAiActivatable(true);
            Activate();
            Native.SetForegroundWindow(Handle);
            Native.SetFocus(Handle);
            if (!aiCaretTimerReady)
            {
                aiCaretTimer.Interval = 530;
                aiCaretTimer.Tick += delegate { aiCaretOn = !aiCaretOn; Kick(); };
                aiCaretTimerReady = true;
            }
            aiCaretTimer.Start();
            ResetAiCaret();
            Kick();
        }

        /// <summary>Re-takes the keyboard after a click on the field or after another window stole it.</summary>
        void FocusAssistantInput()
        {
            if (!aiInputActive) return;
            Native.SetForegroundWindow(Handle);
            Native.SetFocus(Handle);
            ResetAiCaret();
            Kick();
        }

        void EndAssistantInput(bool returnFocus)
        {
            if (!aiInputActive) return;
            aiInputActive = false;
            aiCaretTimer.Stop();
            SetAiActivatable(false);
            IntPtr previous = aiPreviousForeground;
            aiPreviousForeground = IntPtr.Zero;
            if (returnFocus && previous != IntPtr.Zero) Native.SetForegroundWindow(previous);
            Kick();
        }

        void CancelAssistantInput()
        {
            aiInput = "";
            aiCaret = 0;
            EndAssistantInput(true);
        }

        /// <summary>Losing the keyboard (clicking another app) abandons the draft.</summary>
        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (aiInputActive)
            {
                aiInput = "";
                aiCaret = 0;
                EndAssistantInput(false);
            }
        }

        void ResetAiCaret()
        {
            aiCaretOn = true;
            if (aiCaretTimer.Enabled) { aiCaretTimer.Stop(); aiCaretTimer.Start(); }
        }

        void InsertAiText(string s)
        {
            if (string.IsNullOrEmpty(s)) return;
            if (aiInput.Length + s.Length > 1600) return;
            aiCaptureError = false;
            aiInput = aiInput.Insert(aiCaret, s);
            aiCaret += s.Length;
            ResetAiCaret();
            Kick();
        }

        void SendAssistant()
        {
            if (aiBusy) return;
            string prompt = aiInput.Trim();
            if (prompt.Length == 0) return;

            // Capture before closing the composer, so a failure keeps the draft and the toggle state.
            string image = null;
            if (AiScreen)
            {
                image = CaptureScreen();
                if (image == null)
                {
                    aiCaptureError = true;
                    FocusAssistantInput();
                    Kick();
                    return;
                }
            }
            aiCaptureError = false;
            aiUsedScreen = image != null;

            string windowTitle = "", windowApp = "";
            if (image != null) WindowInfo(aiContextWindow, out windowTitle, out windowApp);

            aiInput = "";
            aiCaret = 0;
            aiQuestion = prompt;
            aiAnswer = "";
            aiError = "";
            aiBusy = true;
            StopVoiceSession();
            EndAssistantInput(true);
            Kick();
            assistant.Ask(prompt, image, windowTitle, windowApp,
                delegate (string answer)
                {
                    Post(delegate
                    {
                        aiAnswer = answer;
                        aiError = "";
                        aiBusy = false;
                        aiHoldUntil = DateTime.UtcNow.AddSeconds(20);
                        Kick();
                        if (AiVoice) SpeakAnswer(answer);
                    });
                },
                delegate (string error)
                {
                    Post(delegate
                    {
                        aiError = error;
                        aiAnswer = "";
                        aiBusy = false;
                        aiHoldUntil = DateTime.UtcNow.AddSeconds(20);
                        Kick();
                        if (AiVoice) ScheduleListening();
                    });
                });
        }

        bool AiScreen
        {
            get
            {
                if (!aiScreenLoaded) { aiScreen = settings.GetBool("ai.screen", false); aiScreenLoaded = true; }
                return aiScreen;
            }
        }

        void ToggleAiScreen()
        {
            aiScreen = !AiScreen;
            aiScreenLoaded = true;
            aiCaptureError = false;
            settings.Set("ai.screen", aiScreen);
            settings.Save();
            Kick();
        }

        /// <summary>
        /// Grabs the monitor where the notch lives, without the notch itself: the window is
        /// temporarily excluded from screen captures (or hidden on systems without that API).
        /// </summary>
        string CaptureScreen()
        {
            bool already = glassExcluded; // the glass theme already keeps the window out of captures
            bool excluded = false, hidden = false;
            Bitmap shot = null;
            try
            {
                if (!already)
                {
                    excluded = Native.SetWindowDisplayAffinity(Handle, Native.WDA_EXCLUDEFROMCAPTURE);
                    if (!excluded)
                    {
                        Native.ShowWindow(Handle, Native.SW_HIDE);
                        hidden = true;
                    }
                }
                Thread.Sleep(excluded || already ? 120 : 90); // let DWM drop the notch from the frame
                shot = new Bitmap(monitorPx.Width, monitorPx.Height, PixelFormat.Format32bppArgb);
                using (var gr = Graphics.FromImage(shot))
                    gr.CopyFromScreen(monitorPx.Location, Point.Empty, monitorPx.Size, CopyPixelOperation.SourceCopy);
            }
            catch (Exception ex)
            {
                Log.Write("ai capture: " + ex.Message);
            }
            finally
            {
                if (hidden)
                {
                    Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE);
                    if (aiInputActive) FocusAssistantInput();
                    else Kick();
                }
                else if (excluded) Native.SetWindowDisplayAffinity(Handle, Native.WDA_NONE);
            }
            if (shot == null) return null;

            try
            {
                float f = Math.Min(1f, 1600f / shot.Width);
                int w = Math.Max(1, (int)Math.Round(shot.Width * f));
                int h = Math.Max(1, (int)Math.Round(shot.Height * f));
                using (var small = new Bitmap(w, h, PixelFormat.Format24bppRgb))
                {
                    using (var gr = Graphics.FromImage(small))
                    {
                        gr.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        gr.DrawImage(shot, 0, 0, w, h);
                    }
                    using (var ms = new MemoryStream())
                    {
                        var codec = JpegCodec();
                        if (codec == null) throw new Exception("no JPEG encoder");
                        using (var ps = new EncoderParameters(1))
                        {
                            ps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 82L);
                            small.Save(ms, codec, ps);
                        }
                        byte[] bytes = ms.ToArray();
                        string dump = Environment.GetEnvironmentVariable("NOTCH_AI_SHOT");
                        if (!string.IsNullOrEmpty(dump)) { try { File.WriteAllBytes(dump, bytes); } catch (Exception) { } }
                        return "data:image/jpeg;base64," + Convert.ToBase64String(bytes);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("ai encode: " + ex.Message);
                return null;
            }
            finally { shot.Dispose(); }
        }

        static ImageCodecInfo JpegCodec()
        {
            foreach (var codec in ImageCodecInfo.GetImageEncoders())
                if (codec.MimeType == "image/jpeg") return codec;
            return null;
        }

        /// <summary>Window title and executable of the app that was in front before the notch took focus.</summary>
        void WindowInfo(IntPtr hwnd, out string title, out string app)
        {
            title = "";
            app = "";
            if (hwnd == IntPtr.Zero) return;
            var sb = new StringBuilder(512);
            Native.GetWindowText(hwnd, sb, sb.Capacity);
            title = sb.ToString().Trim();
            if (title.Length > 180) title = title.Substring(0, 177) + "…";
            uint pid;
            Native.GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0) return;
            try
            {
                using (var process = Process.GetProcessById((int)pid))
                {
                    app = process.ProcessName;
                    try
                    {
                        string description = process.MainModule.FileVersionInfo.FileDescription;
                        app = string.IsNullOrEmpty(description) ? app + ".exe" : description + " (" + app + ".exe)";
                    }
                    catch (Exception) { app += ".exe"; }
                }
            }
            catch (Exception) { }
        }

        void ClearAssistant()
        {
            if (aiBusy || aiInputActive) return;
            aiQuestion = aiAnswer = aiError = "";
            aiHoldUntil = DateTime.MinValue;
            assistant.Clear();
            Kick();
        }

        // ---- keyboard ------------------------------------------------------------------------

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!aiInputActive) return;
            e.Handled = true;
            e.SuppressKeyPress = true;
            switch (e.KeyCode)
            {
                case Keys.Escape:
                    CancelAssistantInput();
                    return;
                case Keys.Enter:
                    if (e.Shift) InsertAiText("\n");
                    else SendAssistant();
                    return;
                case Keys.Back:
                    if (aiCaret > 0) { aiInput = aiInput.Remove(aiCaret - 1, 1); aiCaret--; }
                    break;
                case Keys.Delete:
                    if (aiCaret < aiInput.Length) aiInput = aiInput.Remove(aiCaret, 1);
                    break;
                case Keys.Left:
                    aiCaret = e.Control ? AiWordLeft(aiCaret) : Math.Max(0, aiCaret - 1);
                    break;
                case Keys.Right:
                    aiCaret = e.Control ? AiWordRight(aiCaret) : Math.Min(aiInput.Length, aiCaret + 1);
                    break;
                case Keys.Home:
                    aiCaret = 0;
                    break;
                case Keys.End:
                    aiCaret = aiInput.Length;
                    break;
                case Keys.V:
                    if (!e.Control) { e.SuppressKeyPress = false; e.Handled = false; return; }
                    PasteAssistant();
                    break;
                default:
                    e.SuppressKeyPress = false;
                    e.Handled = false;
                    return;
            }
            ResetAiCaret();
            Kick();
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (!aiInputActive) return;
            char c = e.KeyChar;
            if (c < ' ' || c == (char)127) { e.Handled = true; return; }
            InsertAiText(c.ToString());
            e.Handled = true;
        }

        void PasteAssistant()
        {
            try
            {
                if (!Clipboard.ContainsText()) return;
                string text = Clipboard.GetText().Replace("\r", "").Replace("\t", "    ");
                InsertAiText(text.Trim());
            }
            catch (Exception) { }
        }

        int AiWordLeft(int from)
        {
            int i = Math.Max(0, from);
            while (i > 0 && char.IsWhiteSpace(aiInput[i - 1])) i--;
            while (i > 0 && !char.IsWhiteSpace(aiInput[i - 1])) i--;
            return i;
        }

        int AiWordRight(int from)
        {
            int i = Math.Min(aiInput.Length, from);
            while (i < aiInput.Length && !char.IsWhiteSpace(aiInput[i])) i++;
            while (i < aiInput.Length && char.IsWhiteSpace(aiInput[i])) i++;
            return i;
        }

        // ---- drawing -------------------------------------------------------------------------

        void DrawAssistantPage(float w, float h)
        {
            paint.Text("Asistente", Theme.Semi(15f), Theme.Text, 18, 54);
            paint.TextRight("DeepSeek 4.1 Flash · OpenCode", Theme.Ui(10f), Theme.Faint, w - 18, 54);

            if (aiInputActive) { DrawAssistantComposer(w, h); return; }

            if (aiQuestion.Length == 0)
            {
                paint.Icon(Theme.IconChat, 24, Theme.Faint, w / 2, 104);
                paint.TextCenter("Pregúntame lo que quieras", Theme.Semi(15f), Theme.Text, w / 2, 138);
                paint.TextCenter("DeepSeek 4.1 Flash vía OpenCode", Theme.Ui(11f), Theme.Faint, w / 2, 158);
                PillButton(new RectangleF(w / 2 - 70, 184, 140, 34), "aiAsk", "Preguntar", Theme.DefaultAccent, Theme.Ink, BeginAssistantInput);
                VoiceToggle(new RectangleF(w / 2 - 92, 228, 88, 28), "aiVoiceHero");
                ScreenToggle(new RectangleF(w / 2 + 4, 228, 88, 28), "aiScreenHero");
                AiNote(w, 274);
                return;
            }

            paint.Text("Tú", Theme.Ui(9.5f), Theme.Faint, 18, 76);
            var question = WrapLines(aiQuestion, Theme.Semi(11.5f), w - 36, 2);
            float qy = 88, qLine = 16;
            for (int i = 0; i < question.Count; i++)
                paint.Text(question[i], Theme.Semi(11.5f), Theme.Text, 18, qy + qLine * (i + 0.5f), w - 36, StringAlignment.Near);
            float qBottom = qy + Math.Max(1, question.Count) * qLine;

            paint.Text(aiUsedScreen ? "IA · pantalla" : "IA", Theme.Ui(9.5f), Theme.Faint, 18, qBottom + 10);
            float answerTop = qBottom + 22;
            float buttonTop = h - 46;
            var area = new RectangleF(18, answerTop, w - 36, Math.Max(20, buttonTop - answerTop - 6));
            if (aiBusy)
            {
                paint.Text("Pensando…", Theme.Ui(11.5f), Theme.Sub, area.X, area.Y + 10, area.Width, StringAlignment.Near);
            }
            else if (aiError.Length > 0)
            {
                DrawAnswerArea(area, aiError, Theme.Red);
            }
            else if (aiAnswer.Length > 0)
            {
                DrawAnswerArea(area, aiAnswer, Theme.Text);
            }

            PillButton(new RectangleF(18, buttonTop, 104, 30), "aiAsk", aiBusy ? "Pensando…" : "Preguntar",
                       aiBusy ? Theme.Fill : Theme.DefaultAccent, aiBusy ? Theme.Sub : Theme.Ink, BeginAssistantInput);
            if (!aiBusy)
                PillButton(new RectangleF(130, buttonTop, 78, 30), "aiClear", "Nueva", Theme.Fill, Theme.Text, ClearAssistant);
            VoiceToggle(new RectangleF(w - 202, buttonTop, 88, 30), "aiVoiceAnswer");
            ScreenToggle(new RectangleF(w - 18 - 88, buttonTop, 88, 30), "aiScreenAnswer");
        }

        void DrawAssistantComposer(float w, float h)
        {
            paint.Text("TU PREGUNTA", Theme.Ui(9f), Theme.Faint, 18, 76);

            var field = new RectangleF(18, 86, w - 36, 122);
            paint.FillRound(field, 12, Theme.Fill);
            using (var path = Theme.Round(field, 12))
                g.DrawPath(paint.P(Theme.WithAlpha(Theme.DefaultAccent, 0.5f), 1.2f), path);

            var font = Theme.Ui(11.5f);
            float pad = 12, lineH = 17;
            var lines = AiLayout(aiInput, font, field.Width - pad * 2);
            int visible = Math.Max(1, (int)Math.Floor((field.Height - pad * 2) / lineH));
            int caretLine = AiCaretLine(lines, aiCaret);
            if (caretLine < aiInputScroll) aiInputScroll = caretLine;
            if (caretLine >= aiInputScroll + visible) aiInputScroll = caretLine - visible + 1;
            aiInputScroll = Math.Max(0, Math.Min(aiInputScroll, Math.Max(0, lines.Count - visible)));

            var state = g.Save();
            g.SetClip(field, CombineMode.Intersect);
            if (aiInput.Length == 0)
                paint.Text("Escribe tu pregunta…", font, Theme.Faint, field.X + pad, field.Y + pad + lineH / 2 + 1);
            for (int i = aiInputScroll; i < Math.Min(lines.Count, aiInputScroll + visible); i++)
            {
                var line = lines[i];
                float cy = field.Y + pad + (i - aiInputScroll) * lineH + lineH / 2 + 1;
                paint.Text(line.Text, font, Theme.Text, field.X + pad, cy);
                if (aiCaretOn && i == caretLine)
                {
                    int col = Math.Max(0, Math.Min(aiCaret - line.Start, line.Text.Length));
                    float cx = field.X + pad + paint.Measure(line.Text.Substring(0, col), font) + 1;
                    paint.FillRound(new RectangleF(cx, cy - 7.5f, 1.6f, 15), 0.8f, Theme.DefaultAccent);
                }
            }
            g.Restore(state);

            if (aiCaptureError)
                paint.Text("No se pudo capturar la pantalla. Vuelve a intentarlo.", Theme.Ui(9.5f), Theme.Orange, 18, 222);
            else
                paint.Text("Enter envía · Shift+Enter salta de línea · Esc cancela", Theme.Ui(9.5f), Theme.Faint, 18, 222);

            PillButton(new RectangleF(18, 240, 112, 32), "aiSend", "Enviar", Theme.DefaultAccent, Theme.Ink, SendAssistant);
            PillButton(new RectangleF(140, 240, 90, 32), "aiCancel", "Cancelar", Theme.Fill, Theme.Text, CancelAssistantInput);
            VoiceToggle(new RectangleF(w - 202, 241, 88, 30), "aiVoiceComposer");
            ScreenToggle(new RectangleF(w - 18 - 88, 241, 88, 30), "aiScreenComposer");
            AiNote(w, 302);

            var f = field;
            AddHit(f, "aiField", delegate { PlaceAssistantCaret(f); });
        }

        void ScreenToggle(RectangleF r, string id)
        {
            bool on = AiScreen;
            Color fill = on ? Theme.WithAlpha(Theme.DefaultAccent, 0.22f) : Theme.Fill;
            if (Hover(id)) fill = on ? Theme.WithAlpha(Theme.DefaultAccent, 0.32f) : Theme.FillHover;
            paint.FillRound(r, r.Height / 2, fill);
            paint.Icon(Theme.IconEye, 12.5f, on ? Theme.DefaultAccent : Theme.Sub, r.X + 21, r.Y + r.Height / 2);
            paint.Text("Pantalla", Theme.Ui(10.5f), on ? Theme.DefaultAccent : Theme.Sub, r.X + 31, r.Y + r.Height / 2);
            AddHit(r, id, ToggleAiScreen);
        }

        void AiScreenNote(float cx, float y)
        {
            if (AiScreen)
                paint.TextCenter("Se adjuntará una captura y la ventana activa", Theme.Ui(9.5f), Theme.Sub, cx, y);
            else
                paint.TextCenter("Se usa la sesión local de OpenCode", Theme.Ui(9.5f), Theme.Faint, cx, y);
        }

        void AiNote(float w, float y)
        {
            string note;
            Color color;
            if (aiVoiceNote.Length > 0) { note = aiVoiceNote; color = aiVoiceFailed ? Theme.Orange : Theme.Sub; }
            else if (aiSpeaking) { note = "Respondiendo en voz alta…"; color = Theme.Sub; }
            else if (aiListening) { note = "Escuchando… habla ahora"; color = Theme.DefaultAccent; }
            else if (AiVoice) { note = "Voz activada · toca el micrófono para desactivarla"; color = Theme.Sub; }
            else if (AiScreen) { note = "Se adjuntará una captura y la ventana activa"; color = Theme.Sub; }
            else { note = "Se usa la sesión local de OpenCode"; color = Theme.Faint; }
            paint.Text(note, Theme.Ui(9.5f), color, w / 2, y, w - 36, StringAlignment.Center);
        }

        void VoiceToggle(RectangleF r, string id)
        {
            bool on = AiVoice, speaking = aiSpeaking;
            Color accent = speaking ? Theme.Green : Theme.DefaultAccent;
            Color fill = on ? Theme.WithAlpha(accent, 0.22f) : Theme.Fill;
            if (Hover(id)) fill = on ? Theme.WithAlpha(accent, 0.34f) : Theme.FillHover;
            paint.FillRound(r, r.Height / 2, fill);
            paint.Icon(Theme.IconMic, 12.5f, on ? accent : Theme.Sub, r.X + 18, r.Y + r.Height / 2);
            string label = speaking ? "Hablando" : aiListening ? "Escuchando" : "Voz";
            paint.Text(label, Theme.Ui(9.5f), on ? accent : Theme.Sub, r.X + 29, r.Y + r.Height / 2);
            AddHit(r, id, ToggleAiVoice);
        }

        void PlaceAssistantCaret(RectangleF field)
        {
            FocusAssistantInput();
            var font = Theme.Ui(11.5f);
            float pad = 12, lineH = 17;
            var lines = AiLayout(aiInput, font, field.Width - pad * 2);
            // mouseDip is in window coordinates; the field is in page coordinates.
            float sx = hitScale > 0.01f ? hitScale : 1f;
            float px = (mouseDip.X - hitOrigin.X) / sx;
            float py = (mouseDip.Y - hitOrigin.Y) / sx;
            int row = (int)Math.Floor((py - field.Y - pad) / lineH) + aiInputScroll;
            if (row < 0) row = 0;
            if (row >= lines.Count) row = lines.Count - 1;
            var line = lines[row];
            float x = px - (field.X + pad);
            int best = 0;
            for (int k = 1; k <= line.Text.Length; k++)
            {
                if (paint.Measure(line.Text.Substring(0, k), font) <= x) best = k;
                else break;
            }
            aiCaret = Math.Max(0, Math.Min(aiInput.Length, line.Start + best));
            ResetAiCaret();
            Kick();
        }

        void DrawAnswerArea(RectangleF area, string text, Color color)
        {
            // No scrollbars: the answer is already asked to be brief, and this shrinks the
            // font a little before clipping so almost everything fits on screen.
            float width = area.Width;
            float size = 11.5f, lineH = 15f;
            var lines = WrapLines(text, Theme.Ui(size), width, 0);
            if (lines.Count * lineH > area.Height)
            {
                size = 10.5f; lineH = 14f;
                lines = WrapLines(text, Theme.Ui(size), width, 0);
            }
            if (lines.Count * lineH > area.Height)
            {
                size = 9.5f; lineH = 13f;
                lines = WrapLines(text, Theme.Ui(size), width, 0);
            }
            int fit = Math.Max(1, (int)(area.Height / lineH));
            if (lines.Count > fit) lines = WrapLines(text, Theme.Ui(size), width, fit);
            for (int i = 0; i < lines.Count; i++)
            {
                float cy = area.Y + lineH * (i + 0.5f);
                if (cy > area.Bottom) break;
                paint.Text(lines[i], Theme.Ui(size), color, area.X, cy, width, StringAlignment.Near);
            }
        }

        // ---- text layout ---------------------------------------------------------------------

        static int AiCaretLine(List<AiLine> lines, int caret)
        {
            for (int i = lines.Count - 1; i >= 0; i--)
                if (lines[i].Start <= caret) return i;
            return 0;
        }

        /// <summary>Word-wraps the prompt and remembers where each visual line starts in the raw text.</summary>
        List<AiLine> AiLayout(string text, Font font, float width)
        {
            var lines = new List<AiLine>();
            int n = text.Length, para = 0;
            while (true)
            {
                int end = text.IndexOf('\n', para);
                if (end < 0) end = n;
                if (end == para)
                {
                    lines.Add(new AiLine { Start = para, Text = "" });
                }
                else
                {
                    int lineStart = para, lastSpace = -1, pos = para;
                    while (pos < end)
                    {
                        if (text[pos] == ' ') lastSpace = pos;
                        if (pos > lineStart && paint.Measure(text.Substring(lineStart, pos + 1 - lineStart), font) > width)
                        {
                            int breakAt = lastSpace > lineStart ? lastSpace : pos;
                            lines.Add(new AiLine { Start = lineStart, Text = text.Substring(lineStart, breakAt - lineStart) });
                            lineStart = breakAt == lastSpace ? breakAt + 1 : breakAt;
                            lastSpace = -1;
                            pos = lineStart;
                            continue;
                        }
                        pos++;
                    }
                    lines.Add(new AiLine { Start = lineStart, Text = text.Substring(lineStart, end - lineStart) });
                }
                if (end >= n) break;
                para = end + 1;
            }
            if (lines.Count == 0) lines.Add(new AiLine { Start = 0, Text = "" });
            return lines;
        }

        List<string> WrapLines(string text, Font font, float width, int maxLines)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(text)) return result;
            string[] paragraphs = text.Replace("\r", "").Split('\n');
            foreach (string paragraph in paragraphs)
            {
                if (paragraph.Length == 0)
                {
                    result.Add("");
                    if (maxLines > 0 && result.Count >= maxLines) break;
                    continue;
                }
                var line = new StringBuilder();
                string[] words = paragraph.Split(' ');
                foreach (string word in words)
                {
                    string candidate = line.Length == 0 ? word : line.ToString() + " " + word;
                    if (paint.Measure(candidate, font) <= width)
                    {
                        line.Length = 0;
                        line.Append(candidate);
                    }
                    else
                    {
                        if (line.Length > 0)
                        {
                            result.Add(line.ToString());
                            line.Length = 0;
                            if (maxLines > 0 && result.Count >= maxLines) break;
                        }
                        if (paint.Measure(word, font) > width)
                        {
                            string rest = word;
                            while (rest.Length > 0)
                            {
                                int take = rest.Length;
                                while (take > 1 && paint.Measure(rest.Substring(0, take), font) > width) take--;
                                result.Add(rest.Substring(0, take));
                                rest = rest.Substring(take);
                                if (maxLines > 0 && result.Count >= maxLines) break;
                            }
                        }
                        else
                        {
                            line.Append(word);
                        }
                    }
                }
                if (line.Length > 0) result.Add(line.ToString());
                if (maxLines > 0 && result.Count >= maxLines) break;
            }

            if (maxLines > 0 && result.Count >= maxLines)
            {
                int last = result.Count - 1;
                string s = result[last];
                while (s.Length > 1 && paint.Measure(s + "…", font) > width) s = s.Substring(0, s.Length - 1);
                result[last] = s + "…";
            }
            return result;
        }
    }
}
