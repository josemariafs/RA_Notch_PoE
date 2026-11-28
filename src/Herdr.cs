using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Gili
{
    /// <summary>One Herdr agent as `hc ls --json` describes it.</summary>
    class HerdrAgent
    {
        public string Address = "", Agent = "", Status = "", Cwd = "", Where = "";
        public string Project = "", Space = "", Tab = "";
        public int Turn;
        public DateTime Since = DateTime.UtcNow;

        public bool Working { get { return Status == "working"; } }
        public bool Blocked { get { return Status == "blocked"; } }
    }

    /// <summary>
    /// Polls Herdr's core (`hc ls --json`) for the agents it runs and turns status
    /// changes into events the island can show. This only reads Herdr's public CLI,
    /// so the island keeps working when Herdr is not installed.
    /// </summary>
    class HerdrService
    {
        const int PollMs = 1500;

        class Transition
        {
            public HerdrAgent Agent;
            public string Previous;
            public bool Known;
        }

        readonly string hcPath, appPath;
        readonly object sync = new object();
        readonly Dictionary<string, string> statusByAddress = new Dictionary<string, string>();
        readonly Dictionary<string, DateTime> sinceByAddress = new Dictionary<string, DateTime>();
        List<HerdrAgent> agents = new List<HerdrAgent>();
        Thread thread;
        volatile bool running;
        bool online;

        /// <summary>Raised on the polling thread with the current agent list.</summary>
        public event Action<List<HerdrAgent>> Changed;
        /// <summary>Raised on the polling thread when an agent finishes ("done") or needs the person ("blocked").</summary>
        public event Action<HerdrAgent, string> Attention;

        public HerdrService()
        {
            hcPath = Resolve("herdr-core", "hc.exe");
            appPath = Resolve("herdr-app", "herdr-app.exe");
        }

        public bool Online { get { return online; } }

        public bool Available { get { return hcPath != null; } }

        public List<HerdrAgent> Agents
        {
            get { lock (sync) return new List<HerdrAgent>(agents); }
        }

        static string Resolve(string folder, string file)
        {
            try
            {
                string local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
                if (!string.IsNullOrEmpty(local))
                {
                    string full = Path.Combine(local, Path.Combine("Programs", folder));
                    full = Path.Combine(full, file);
                    if (File.Exists(full)) return full;
                }
            }
            catch (Exception ex) { Log.Write("herdr path: " + ex.Message); }
            return null;
        }

        public void Start()
        {
            if (thread != null || hcPath == null) return;
            running = true;
            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Name = "herdr";
            thread.Start();
        }

        public void Stop()
        {
            running = false;
            thread = null;
        }

        void Run()
        {
            while (running)
            {
                try { Poll(); }
                catch (Exception ex) { Log.Write("herdr poll: " + ex.Message); }
                for (int i = 0; i < PollMs / 100 && running; i++) Thread.Sleep(100);
            }
        }

        void Poll()
        {
            string json;
            int code = Exec(hcPath, "ls --json", 5000, out json);
            bool ok = code == 0 && !string.IsNullOrEmpty(json);
            if (!ok)
            {
                if (online)
                {
                    online = false;
                    statusByAddress.Clear();
                    sinceByAddress.Clear();
                    Publish(new List<HerdrAgent>());
                }
                return;
            }

            var root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) return;
            object termsObj;
            if (!root.TryGetValue("terminals", out termsObj)) return;
            var terms = termsObj as object[];
            if (terms == null) return;

            DateTime now = DateTime.UtcNow;
            var fresh = new List<HerdrAgent>();
            var transitions = new List<Transition>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in terms)
            {
                var t = item as Dictionary<string, object>;
                if (t == null) continue;
                string address = Str(t, "address");
                string status = Str(t, "status");
                if (address.Length == 0 || status.Length == 0) continue;

                var a = new HerdrAgent();
                a.Address = address;
                a.Agent = Str(t, "agent");
                a.Status = status;
                a.Cwd = Str(t, "cwd");
                a.Where = Str(t, "where");
                a.Turn = Int(t, "turn");
                a.Project = ProjectOf(a);
                SplitWhere(a);

                string prev;
                bool known = statusByAddress.TryGetValue(address, out prev);
                DateTime since;
                if (known && prev == status && sinceByAddress.TryGetValue(address, out since)) a.Since = since;
                else a.Since = now;

                sinceByAddress[address] = a.Since;
                statusByAddress[address] = status;
                seen.Add(address);
                fresh.Add(a);

                transitions.Add(new Transition { Agent = a, Previous = prev, Known = known });
            }

            var stale = new List<string>();
            foreach (var key in statusByAddress.Keys) if (!seen.Contains(key)) stale.Add(key);
            foreach (var key in stale) { statusByAddress.Remove(key); sinceByAddress.Remove(key); }

            fresh.Sort(delegate(HerdrAgent x, HerdrAgent y)
            {
                int rx = StatusRank(x.Status), ry = StatusRank(y.Status);
                if (rx != ry) return rx - ry;
                int byTime = x.Since.CompareTo(y.Since);
                if (byTime != 0) return byTime;
                return string.CompareOrdinal(x.Address, y.Address);
            });

            bool wasOffline = !online;
            online = true;
            Publish(fresh);
            if (wasOffline) return; // the first poll is the baseline, not news

            foreach (var t in transitions)
            {
                if (!t.Known || t.Previous == t.Agent.Status) continue;
                if (t.Previous == "working" || t.Previous == "blocked")
                {
                    if (t.Agent.Blocked) Raise(t.Agent, "blocked");
                    else if (t.Agent.Status == "idle" || t.Agent.Status == "done") Raise(t.Agent, "done");
                }
                else if (t.Agent.Blocked) Raise(t.Agent, "blocked");
            }
        }

        static int StatusRank(string status)
        {
            if (status == "blocked") return 0;
            if (status == "done") return 1;
            if (status == "working") return 2;
            return 3;
        }

        void Raise(HerdrAgent a, string kind)
        {
            var handler = Attention;
            if (handler != null) handler(a, kind);
        }

        void Publish(List<HerdrAgent> list)
        {
            lock (sync) agents = list;
            var handler = Changed;
            if (handler != null) handler(list);
        }

        static string ProjectOf(HerdrAgent a)
        {
            try
            {
                if (a.Cwd.Length > 0)
                {
                    string trimmed = a.Cwd.TrimEnd('\\', '/');
                    if (trimmed.Length > 0)
                    {
                        string name = Path.GetFileName(trimmed);
                        if (!string.IsNullOrEmpty(name)) return name;
                    }
                }
            }
            catch (Exception) { }
            return a.Where.Length > 0 ? a.Where : a.Agent;
        }

        static void SplitWhere(HerdrAgent a)
        {
            int slash = a.Where.IndexOf(" / ", StringComparison.Ordinal);
            if (slash > 0)
            {
                a.Space = a.Where.Substring(0, slash);
                a.Tab = a.Where.Substring(slash + 3);
            }
            else a.Space = a.Where;
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            return d.TryGetValue(key, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : "";
        }

        static int Int(Dictionary<string, object> d, string key)
        {
            object v;
            int n;
            return d.TryGetValue(key, out v) && v != null && int.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out n) ? n : 0;
        }

        /// <summary>Focuses the agent's terminal in Herdr and brings its window forward.</summary>
        public void Focus(string address)
        {
            if (appPath == null || string.IsNullOrEmpty(address)) return;
            string ignored;
            Exec(appPath, "do agent.focus --terminal " + address, 4000, out ignored);
            Exec(appPath, "", 3000, out ignored); // a second start asks the running window to come forward
        }

        static int Exec(string exe, string args, int timeoutMs, out string stdout)
        {
            stdout = "";
            try
            {
                var psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.WorkingDirectory = Path.GetDirectoryName(exe);
                using (var p = Process.Start(psi))
                {
                    var outTask = p.StandardOutput.ReadToEndAsync();
                    var errTask = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch (Exception) { }
                        return -1;
                    }
                    stdout = outTask.Result;
                    errTask.Wait(2000);
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                Log.Write("herdr exec (" + Path.GetFileName(exe) + "): " + ex.Message);
                return -1;
            }
        }
    }
}
