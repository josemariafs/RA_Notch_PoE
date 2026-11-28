using System;
using System.Diagnostics;
using System.Drawing;
using System.Text;

namespace Gili
{
    /// <summary>
    /// "Discreto": while a window that covers the notch area holds the foreground
    /// (a maximized browser, normally), the island becomes the thin click-through
    /// line and only comes back when the pointer rests on the top edge.
    /// </summary>
    partial class IslandForm
    {
        bool smartQuiet, smartChecked, smartWasQuiet;
        DateTime smartCheckedAt = DateTime.MinValue;

        bool SmartHideEnabled { get { return settings.GetBool("smart", true); } }
        string SmartScope { get { return settings.Get("smart.scope", "max"); } }

        static readonly string[] Browsers = { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc", "zen" };

        bool SmartQuiet()
        {
            if (!smartChecked || (DateTime.UtcNow - smartCheckedAt).TotalMilliseconds > 350)
            {
                smartChecked = true;
                smartCheckedAt = DateTime.UtcNow;
                bool was = smartQuiet;
                smartQuiet = ComputeSmartQuiet();
                if (smartQuiet && !smartWasQuiet)
                {
                    revealed = false;
                    dwellProgress = 0;
                }
                smartWasQuiet = smartQuiet;
                if (smartQuiet != was) Kick();
            }
            return smartQuiet;
        }

        bool ComputeSmartQuiet()
        {
            if (!SmartHideEnabled || fullscreen) return false;
            IntPtr h = Native.GetForegroundWindow();
            if (h == IntPtr.Zero || h == Handle) return false;

            var cls = new StringBuilder(256);
            Native.GetClassName(h, cls, 256);
            string c = cls.ToString();
            if (c.StartsWith("WindowsForms10") || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd" ||
                c == "Progman" || c == "WorkerW") return false;

            Native.RECT r;
            if (!Native.GetWindowRect(h, out r)) return false;
            if (r.Right <= r.Left || r.Bottom <= r.Top) return false;

            // Does it actually sit over the top-centre strip the island occupies?
            float half = 240 * scale;
            int left = (int)(monitorPx.Left + monitorPx.Width / 2 - half);
            int right = (int)(monitorPx.Left + monitorPx.Width / 2 + half);
            bool covers = r.Left <= left && r.Right >= right && r.Top <= monitorPx.Top + 1;
            if (!covers) return false;

            string scope = SmartScope;
            if (scope == "overlap") return true; // any window covering the notch area

            bool zoomed = Native.IsZoomed(h);
            bool wide = r.Right - r.Left >= monitorPx.Width * 0.9f;

            if (scope == "browser")
            {
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                return zoomed && IsBrowser(pid);
            }
            return zoomed || wide;
        }

        static bool IsBrowser(uint pid)
        {
            if (pid == 0) return false;
            try
            {
                string name = Process.GetProcessById((int)pid).ProcessName.ToLowerInvariant();
                foreach (var b in Browsers) if (name == b) return true;
            }
            catch (Exception) { }
            return false;
        }

        /// <summary>Colour of the little dot on the hint line: the most urgent agent, or none.</summary>
        Color? AgentDot()
        {
            if (!herdrOnline || herdrAgents.Count == 0) return null;
            bool working = false, done = false, idle = false;
            foreach (var a in herdrAgents)
            {
                if (a.Status == "blocked") return Theme.Blocked;
                if (a.Status == "done") done = true;
                else if (a.Status == "working") working = true;
                else idle = true;
            }
            if (done) return Theme.Done;
            if (working) return Theme.Working;
            return idle ? Theme.Idle : (Color?)null;
        }
    }
}
