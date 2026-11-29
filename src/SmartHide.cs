using System;
using System.Diagnostics;
using System.Drawing;
using System.Text;

namespace Gili
{
    /// <summary>
    /// Notch profiles:
    ///   browser  - full notch everywhere, thin line over browsers
    ///   game     - full notch elsewhere, thin line over browsers and fullscreen games
    ///   always   - full notch everywhere, never reduced
    ///   reduced  - thin line everywhere until the pointer rests on the top edge
    /// </summary>
    partial class IslandForm
    {
        public static readonly string[] ProfileKeys = { "browser", "game", "always", "reduced" };
        public static readonly string[] ProfileLabels = { "Navegador", "Naveg. + juego", "Siempre", "Reducido" };

        bool smartQuiet, smartChecked, smartWasQuiet;
        DateTime smartCheckedAt = DateTime.MinValue;

        static readonly string[] Browsers = { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc", "zen" };

        string NotchProfile
        {
            get
            {
                string p = settings.Get("smart.profile", "");
                if (p.Length > 0) return p;
                // migrate the first version: smart on/off + scope
                if (!settings.GetBool("smart", true)) return "always";
                string scope = settings.Get("smart.scope", "");
                if (scope == "browser") return "browser";
                if (scope == "overlap") return "browser";
                return "game";
            }
        }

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
            string profile = NotchProfile;
            if (profile == "always") return false;
            if (profile == "reduced") return true;

            IntPtr h = Native.GetForegroundWindow();
            if (h == IntPtr.Zero || h == Handle) return fullscreen;

            var cls = new StringBuilder(256);
            Native.GetClassName(h, cls, 256);
            string c = cls.ToString();
            if (c.StartsWith("WindowsForms10") || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd" ||
                c == "Progman" || c == "WorkerW") return fullscreen;

            bool browser = false;
            Native.RECT r;
            if (Native.GetWindowRect(h, out r) && r.Right > r.Left && r.Bottom > r.Top)
            {
                // Follow the island: a notch anchored at the left/right must hide only when the
                // browser actually covers that side, not when it merely covers the screen centre.
                var island = IslandScreenRect();
                int left, right;
                if (island.IsEmpty)
                {
                    float half = 240 * scale;
                    left = (int)(monitorPx.Left + monitorPx.Width / 2 - half);
                    right = (int)(monitorPx.Left + monitorPx.Width / 2 + half);
                }
                else
                {
                    left = island.Left;
                    right = island.Right;
                }
                bool covers = r.Left <= left && r.Right >= right && r.Top <= monitorPx.Top + 1;
                if (covers)
                {
                    uint pid;
                    Native.GetWindowThreadProcessId(h, out pid);
                    browser = IsBrowser(pid);
                }
            }

            if (profile == "browser") return browser;
            return browser || fullscreen; // "game"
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

        /// <summary>Colour of the hint line: the most urgent agent, or none.</summary>
        Color? AgentStateColor()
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
