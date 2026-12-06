using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Gili
{
    /// <summary>One public character, as poe.ninja's profile API describes it.</summary>
    class GuildCharacter
    {
        public string Name { get; set; }
        public int Level { get; set; }
        public string ClassName { get; set; }
        public string League { get; set; }
        public string LeagueUrl { get; set; }
        public bool IsCurrent { get; set; }
        public string Updated { get; set; }
    }

    /// <summary>What we know about one guild account.</summary>
    class GuildAccountEntry
    {
        public long FetchedUtcTicks { get; set; }
        public bool Found { get; set; }
        public List<GuildCharacter> Characters { get; set; }

        public GuildAccountEntry()
        {
            Characters = new List<GuildCharacter>();
        }
    }

    /// <summary>A row of the guild ladder.</summary>
    class GuildPlayer
    {
        public string Account { get; set; }
        public string AccountDisplay { get; set; }
        public string Character { get; set; }
        public int Level { get; set; }
        public string ClassName { get; set; }
        public string League { get; set; }
        public string LeagueUrl { get; set; }
        public bool IsCurrent { get; set; }
        public string Updated { get; set; }
    }

    class GuildCache
    {
        public Dictionary<string, GuildAccountEntry> Accounts { get; set; }
        public long LastFullScanUtcTicks { get; set; }

        public GuildCache()
        {
            Accounts = new Dictionary<string, GuildAccountEntry>(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Which leagues the settings can pick. poe.ninja names the current softcore
    /// challenge league; the other three are the usual variants. The base slug is
    /// resolved from poe.ninja so the selector keeps working next season.
    /// </summary>
    /// <summary>League names and colour codes for PoE1 and PoE2.</summary>
    static class PoeLeagues
    {
        public static readonly string[] Labels = { "Softcore", "Hardcore", "SSF", "SSF HC" };
        public const int Count = 4;

        class LeagueSet
        {
            public string[] Keys;
            public string[] Names;
            public DateTime ResolvedUtc;
            public LeagueSet(string[] keys, string[] names) { Keys = keys; Names = names; }
        }

        static readonly object sync = new object();
        static readonly LeagueSet poe1 = new LeagueSet(
            new[] { "covens", "covenshc", "covensssf", "covenshcssf" },
            new[] { "Covens", "Hardcore Covens", "SSF Covens", "HC SSF Covens" });
        static readonly LeagueSet poe2 = new LeagueSet(
            new[] { "runesofaldur", "runesofaldurhc", "runesofaldurssf", "runesofaldurhcssf" },
            new[] { "Runes of Aldur", "HC Runes of Aldur", "SSF Runes of Aldur", "HC SSF Runes of Aldur" });

        static LeagueSet SetFor(bool poe1Game)
        {
            return poe1Game ? poe1 : poe2;
        }

        public static string Key(bool poe1Game, int index)
        {
            LeagueSet set = SetFor(poe1Game);
            lock (sync) return set.Keys[Clamp(index)];
        }

        public static string Name(bool poe1Game, int index)
        {
            LeagueSet set = SetFor(poe1Game);
            lock (sync) return set.Names[Clamp(index)];
        }

        public static int Clamp(int index)
        {
            return index < 0 ? 0 : index >= Count ? Count - 1 : index;
        }

        /// <summary>Index of the league a character belongs to, or -1 when it is not one of the four.</summary>
        public static int IndexOfUrl(bool poe1Game, string url)
        {
            if (string.IsNullOrEmpty(url)) return -1;
            LeagueSet set = SetFor(poe1Game);
            lock (sync)
            {
                for (int i = 0; i < set.Keys.Length; i++)
                    if (string.Equals(set.Keys[i], url, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        /// <summary>Colour code: blue SC, green SSF, yellow HC, orange SSF HC.</summary>
        public static Color ColorFor(int index)
        {
            switch (Clamp(index))
            {
                case 0: return Color.FromArgb(255, 74, 158, 255);
                case 1: return Color.FromArgb(255, 235, 199, 94);
                case 2: return Color.FromArgb(255, 92, 214, 132);
                default: return Color.FromArgb(255, 240, 140, 60);
            }
        }

        public static Color ColorForUrl(bool poe1Game, string url)
        {
            int index = IndexOfUrl(poe1Game, url);
            return index >= 0 ? ColorFor(index) : Theme.Faint;
        }

        public static string ShortLabel(int index)
        {
            switch (Clamp(index))
            {
                case 0: return "SC";
                case 1: return "HC";
                case 2: return "SSF";
                default: return "SSF HC";
            }
        }

        public static string ShortLabelForUrl(bool poe1Game, string url)
        {
            int index = IndexOfUrl(poe1Game, url);
            return index >= 0 ? ShortLabel(index) : "";
        }

        /// <summary>Summary used in the page header: one label, several, or "all".</summary>
        public static string LabelForMask(int mask)
        {
            mask &= 0xF;
            if (mask == 0) return "Sin ligas";
            if (mask == 0xF) return "Todas las ligas";
            var parts = new List<string>();
            for (int i = 0; i < Count; i++)
                if ((mask & (1 << i)) != 0) parts.Add(Labels[i]);
            return string.Join(" · ", parts.ToArray());
        }

        /// <summary>Reads index-state and rebuilds the four slugs (at most every 12 h).</summary>
        public static void Resolve(bool poe1Game, bool force)
        {
            LeagueSet set = SetFor(poe1Game);
            lock (sync)
            {
                if (!force && set.ResolvedUtc != DateTime.MinValue &&
                    (DateTime.UtcNow - set.ResolvedUtc).TotalHours < 12) return;
            }

            string json;
            try { json = Poe2Http.Get("https://poe.ninja/" + (poe1Game ? "poe1" : "poe2") + "/api/data/index-state"); }
            catch (Exception ex) { Log.Write("poe leagues: " + ex.Message); return; }
            if (json == null) return;

            var root = Json.Obj(json);
            if (root == null) return;
            object raw;
            if (!root.TryGetValue("buildLeagues", out raw)) return;
            var list = raw as object[];
            if (list == null) return;

            Dictionary<string, object> baseEntry = null;
            foreach (var item in list)
            {
                var d = item as Dictionary<string, object>;
                if (d == null) continue;
                string name = Json.Str(d, "name");
                if (Json.Bool(d, "isPrivate")) continue;

                if (poe1Game)
                {
                    if (string.Equals(name, "Standard", StringComparison.OrdinalIgnoreCase)) continue;
                    if (string.Equals(name, "Solo Self-Found", StringComparison.OrdinalIgnoreCase)) continue;
                    if (name.StartsWith("Hardcore", StringComparison.OrdinalIgnoreCase)) continue;
                    if (name.StartsWith("HC ", StringComparison.OrdinalIgnoreCase)) continue;
                    if (name.StartsWith("SSF", StringComparison.OrdinalIgnoreCase)) continue;
                    if (name.IndexOf("Ruthless", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                }
                else
                {
                    if (!Json.Bool(d, "indexed")) continue;
                    if (Json.Bool(d, "hardcore")) continue;
                    if (name.IndexOf("SSF", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (string.Equals(name, "Standard", StringComparison.OrdinalIgnoreCase)) continue;
                }

                baseEntry = d;
                break;
            }
            if (baseEntry == null) return;

            string baseSlug = Json.Str(baseEntry, "url");
            if (baseSlug.Length == 0) return;
            string baseName = Json.Str(baseEntry, "displayName");
            if (baseName.Length == 0) baseName = Json.Str(baseEntry, "name");
            if (baseName.Length == 0) baseName = poe1Game ? "Covens" : "Runes of Aldur";

            string[] nextKeys = { baseSlug, baseSlug + "hc", baseSlug + "ssf", baseSlug + "hcssf" };
            string[] nextNames = { baseName, "HC " + baseName, "SSF " + baseName, "HC SSF " + baseName };

            for (int i = 0; i < nextKeys.Length; i++)
            {
                foreach (var item in list)
                {
                    var d = item as Dictionary<string, object>;
                    if (d == null) continue;
                    if (!string.Equals(Json.Str(d, "url"), nextKeys[i], StringComparison.OrdinalIgnoreCase)) continue;
                    string display = Json.Str(d, "displayName");
                    if (display.Length > 0) nextNames[i] = display;
                    break;
                }
            }

            lock (sync)
            {
                set.Keys = nextKeys;
                set.Names = nextNames;
                set.ResolvedUtc = DateTime.UtcNow;
            }
        }
    }

    /// <summary>Small helpers so the JSON stays readable without a third-party library.</summary>
    static class Json
    {
        public static object Parse(string text, int maxLength)
        {
            var serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = maxLength;
            return serializer.DeserializeObject(text);
        }

        public static Dictionary<string, object> Obj(string text)
        {
            return Parse(text, 8 * 1024 * 1024) as Dictionary<string, object>;
        }

        public static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return "";
            return Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
        }

        public static int Int(Dictionary<string, object> d, string key)
        {
            object v;
            int n;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return 0;
            return int.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out n) ? n : 0;
        }

        public static bool Bool(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return false;
            bool b;
            if (v is bool) return (bool)v;
            return bool.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out b) && b;
        }
    }

    /// <summary>HTTP with a polite minimum gap between poe.ninja requests.</summary>
    static class Poe2Http
    {
        const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
                                 "(KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36";
        const int MinGapMs = 600;
        static readonly object gate = new object();
        static DateTime nextUtc = DateTime.MinValue;

        static Poe2Http()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
            catch (Exception) { }
        }

        /// <summary>GET a JSON/text URL. Returns null for 404. Retries 429 and transient errors.</summary>
        public static string Get(string url)
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                Throttle();
                HttpWebRequest request = null;
                try
                {
                    request = (HttpWebRequest)WebRequest.Create(url);
                    request.UserAgent = UserAgent;
                    request.Accept = "application/json";
                    request.Timeout = 20000;
                    request.ReadWriteTimeout = 20000;
                    request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

                    using (var response = (HttpWebResponse)request.GetResponse())
                    using (var stream = response.GetResponseStream())
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                        return reader.ReadToEnd();
                }
                catch (WebException ex)
                {
                    var response = ex.Response as HttpWebResponse;
                    int status = response != null ? (int)response.StatusCode : 0;
                    if (status == 404 || status == 401 || status == 403) return null;
                    if (status == 429)
                    {
                        int wait = RetryAfter(response, attempt);
                        if (response != null) response.Close();
                        Thread.Sleep(wait);
                        continue;
                    }
                    if (response != null) response.Close();
                    if (attempt == 3) throw;
                    Thread.Sleep(700 * (attempt + 1));
                }
                finally
                {
                    if (request != null) request.Abort();
                }
            }
            return null;
        }

        static int RetryAfter(HttpWebResponse response, int attempt)
        {
            try
            {
                string value = response == null ? null : response.Headers["Retry-After"];
                int seconds;
                if (!string.IsNullOrEmpty(value) && int.TryParse(value, out seconds) && seconds > 0)
                    return Math.Min(90000, seconds * 1000);
            }
            catch (Exception) { }
            return Math.Min(60000, 2000 * (1 << attempt));
        }

        static void Throttle()
        {
            lock (gate)
            {
                DateTime now = DateTime.UtcNow;
                if (now < nextUtc)
                {
                    int wait = (int)Math.Ceiling((nextUtc - now).TotalMilliseconds);
                    if (wait > 0) Thread.Sleep(wait);
                }
                nextUtc = DateTime.UtcNow.AddMilliseconds(MinGapMs);
            }
        }
    }

    /// <summary>
    /// Keeps the guild ladder fresh with one request per account. Every cycle it
    /// refreshes the 20 players on screen plus a small rotating batch, so the
    /// whole roster is covered over time without hammering poe.ninja.
    /// </summary>
    class PoeGuildService
    {
        public const int TopCount = 20;
        const int RefreshMs = 5 * 60 * 1000;
        const int RotateBatch = 6;
        const int TopFreshMs = 4 * 60 * 1000;
        const int RotateFreshMs = 45 * 60 * 1000;
        const int MissingFreshMs = 6 * 60 * 60 * 1000;
        const int FullScanHours = 6;

        readonly object sync = new object();
        readonly GuildCache cache = new GuildCache();
        readonly bool poe1;
        readonly string cachePath;

        List<GuildPlayer> top = new List<GuildPlayer>();
        int totalWithLeague;
        volatile int leagueMask = 1;
        string status = "Iniciando…";
        DateTime updatedUtc = DateTime.MinValue;

        Thread thread;
        volatile bool running;
        volatile bool leagueChanged;
        volatile string session = "";
        volatile bool rosterRefresh;
        DateTime nextRosterAttemptUtc = DateTime.MinValue;

        public event Action Changed;

        public PoeGuildService(bool poe1)
        {
            this.poe1 = poe1;
            cachePath = Path.Combine(Settings.Dir, poe1 ? "poe1guild.json" : "poe2guild.json");
            LoadCache();
            Recompute();
        }

        public bool Poe1 { get { return poe1; } }

        public List<GuildPlayer> Top
        {
            get { lock (sync) return new List<GuildPlayer>(top); }
        }

        public int TotalWithLeague
        {
            get { lock (sync) return totalWithLeague; }
        }

        public string Status
        {
            get { lock (sync) return status; }
        }

        public DateTime UpdatedUtc
        {
            get { lock (sync) return updatedUtc; }
        }

        public string LeagueLabel
        {
            get { return PoeLeagues.LabelForMask(leagueMask); }
        }

        public bool HasData
        {
            get { lock (sync) return top.Count > 0; }
        }

        public void SetLeagues(int mask)
        {
            mask &= 0xF;
            if (mask == 0) mask = 1;
            leagueMask = mask;
            leagueChanged = true;
            Recompute();
            RaiseChanged();
        }

        /// <summary>Sets the user's POESESSID and refreshes the roster when it is stale.</summary>
        public void SetSession(string value)
        {
            session = value == null ? "" : value.Trim();
            if (session.Length == 0)
                GuildRoster.SetStatus(poe1, GuildRoster.Count(poe1) + " miembros · roster local");
            else if (GuildRoster.NeedsRefresh(poe1, TimeSpan.FromHours(12)))
                rosterRefresh = true;
            leagueChanged = true;
            RaiseChanged();
        }

        /// <summary>Forces a guild roster refresh (used after saving the cookie in Settings).</summary>
        public void RefreshRosterNow()
        {
            rosterRefresh = true;
            leagueChanged = true;
        }

        public void Start()
        {
            if (thread != null) return;
            running = true;
            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Name = "poe-guild";
            thread.Start();
        }

        public void Stop()
        {
            running = false;
            Thread t = thread;
            thread = null;
            if (t != null && t != Thread.CurrentThread) t.Join(1500);
            SaveCache();
        }

        void Run()
        {
            PoeLeagues.Resolve(poe1, true);

            bool needFull = NeedFullScan();
            lock (sync) Log.Write((poe1 ? "poe1" : "poe2") + ": " + cache.Accounts.Count + " cuentas en caché, full=" + needFull);
            if (needFull)
            {
                try { FullScan(); }
                catch (Exception ex) { Log.Write("poe scan: " + ex.Message); }
            }

            while (running)
            {
                if (!string.IsNullOrEmpty(session) && DateTime.UtcNow >= nextRosterAttemptUtc)
                    rosterRefresh = true;

                bool refreshed = false;
                if (rosterRefresh)
                {
                    rosterRefresh = false;
                    refreshed = RefreshRoster();
                }

                try
                {
                    if (NeedFullScan()) FullScan();
                    else if (!refreshed) RefreshCycle();
                }
                catch (Exception ex)
                {
                    Log.Write((poe1 ? "poe1" : "poe2") + " cycle: " + ex.Message);
                    SetStatus("Sin conexión · reintentando");
                    RaiseChanged();
                }

                for (int i = 0; i < RefreshMs / 100 && running; i++)
                {
                    if (leagueChanged) { leagueChanged = false; break; }
                    if (rosterRefresh) break;
                    Thread.Sleep(100);
                }
            }
        }

        bool NeedFullScan()
        {
            lock (sync)
            {
                long last = cache.LastFullScanUtcTicks;
                return cache.Accounts.Count == 0 || last == 0 ||
                       (DateTime.UtcNow - new DateTime(last, DateTimeKind.Utc)).TotalHours >= FullScanHours;
            }
        }

        /// <summary>Reads the guild roster with the saved cookie; true when it changed.</summary>
        bool RefreshRoster()
        {
            string current = session;
            if (string.IsNullOrEmpty(current))
            {
                GuildRoster.SetStatus(poe1, GuildRoster.Count(poe1) + " miembros · roster local");
                RaiseChanged();
                return false;
            }

            GuildRoster.SetStatus(poe1, "Actualizando guild…");
            RaiseChanged();

            string error;
            bool ok = GuildRoster.Refresh(poe1, current, out error);
            if (!ok)
            {
                nextRosterAttemptUtc = DateTime.UtcNow.AddMinutes(30);
                Log.Write((poe1 ? "poe1" : "poe2") + " guild: " + error);
                RaiseChanged();
                return false;
            }

            nextRosterAttemptUtc = DateTime.UtcNow.AddHours(6);
            lock (sync) cache.LastFullScanUtcTicks = 0;
            Log.Write((poe1 ? "poe1" : "poe2") + " guild: " + GuildRoster.Name(poe1) + " · " + GuildRoster.Count(poe1) + " miembros");
            RaiseChanged();
            return true;
        }

        void FullScan()
        {
            string[] accounts = GuildRoster.Accounts(poe1);
            int done = 0;
            for (int i = 0; i < accounts.Length && running; i++)
            {
                string account = accounts[i];
                GuildAccountEntry entry = Entry(account);
                long age = AgeMs(entry);
                if (age < 0 || age > 30 * 60 * 1000)
                {
                    try { FetchInto(account, entry); }
                    catch (Exception ex) { Log.Write("poe fetch " + account + ": " + ex.Message); }
                }

                done++;
                if (done % 6 == 0 || done == accounts.Length)
                {
                    Recompute();
                    SetStatus(done == accounts.Length ? "Actualizado" : "Cargando " + done + "/" + accounts.Length + "…");
                    SaveCache();
                    RaiseChanged();
                }
            }

            lock (sync) cache.LastFullScanUtcTicks = DateTime.UtcNow.Ticks;
            Recompute();
            SetStatus("Actualizado");
            SaveCache();
            RaiseChanged();
        }

        void RefreshCycle()
        {
            PoeLeagues.Resolve(poe1, false);

            var topAccounts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var player in Top) topAccounts.Add(player.Account);

            var targets = new List<string>();
            foreach (var player in Top)
            {
                GuildAccountEntry entry = Entry(player.Account);
                if (AgeMs(entry) > TopFreshMs) targets.Add(player.Account);
            }

            // Rotate through the rest so someone moving up is not invisible forever.
            var candidates = new List<KeyValuePair<string, long>>();
            foreach (string account in GuildRoster.Accounts(poe1))
            {
                if (topAccounts.Contains(account)) continue;
                GuildAccountEntry entry = Entry(account);
                long age = AgeMs(entry);
                if (entry != null && !entry.Found && age >= 0 && age < MissingFreshMs) continue;
                if (age >= 0 && age < RotateFreshMs) continue;
                candidates.Add(new KeyValuePair<string, long>(account, entry == null ? 0 : entry.FetchedUtcTicks));
            }
            candidates.Sort(delegate(KeyValuePair<string, long> x, KeyValuePair<string, long> y) { return x.Value.CompareTo(y.Value); });
            for (int i = 0; i < candidates.Count && i < RotateBatch; i++) targets.Add(candidates[i].Key);

            int done = 0;
            foreach (string account in targets)
            {
                if (!running) break;
                try { FetchInto(account, Entry(account)); }
                catch (Exception ex) { Log.Write("poe fetch " + account + ": " + ex.Message); }
                done++;
                if (done % 5 == 0 || done == targets.Count)
                {
                    Recompute();
                    SetStatus("Actualizando " + done + "/" + targets.Count + "…");
                    RaiseChanged();
                }
            }

            Recompute();
            SetStatus("Actualizado");
            SaveCache();
            RaiseChanged();
        }

        void FetchInto(string account, GuildAccountEntry entry)
        {
            string url = "https://poe.ninja/" + (poe1 ? "poe1" : "poe2") + "/api/profile/characters/" +
                         Uri.EscapeDataString(account) + "/1";
            string json;
            try { json = Poe2Http.Get(url); }
            catch (Exception ex)
            {
                Log.Write("poe fetch " + account + ": " + ex.Message);
                return;
            }

            var characters = new List<GuildCharacter>();
            bool found = json != null;
            if (found)
            {
                var list = Json.Parse(json, 8 * 1024 * 1024) as object[];
                if (list != null)
                {
                    foreach (var item in list)
                    {
                        var d = item as Dictionary<string, object>;
                        if (d == null) continue;
                        var c = new GuildCharacter();
                        c.Name = Json.Str(d, "name");
                        c.Level = Json.Int(d, "level");
                        c.ClassName = Json.Str(d, "className");
                        c.League = Json.Str(d, "league");
                        c.LeagueUrl = Json.Str(d, "leagueUrl");
                        c.IsCurrent = Json.Bool(d, "isCurrent");
                        c.Updated = Json.Str(d, "updated");
                        if (c.Name.Length > 0) characters.Add(c);
                    }
                }
            }

            lock (sync)
            {
                entry.Characters = characters;
                entry.Found = found;
                entry.FetchedUtcTicks = DateTime.UtcNow.Ticks;
            }
        }

        GuildAccountEntry Entry(string account)
        {
            lock (sync)
            {
                GuildAccountEntry entry;
                if (!cache.Accounts.TryGetValue(account, out entry))
                {
                    entry = new GuildAccountEntry();
                    cache.Accounts[account] = entry;
                }
                return entry;
            }
        }

        static long AgeMs(GuildAccountEntry entry)
        {
            if (entry == null || entry.FetchedUtcTicks == 0) return -1;
            return (long)(DateTime.UtcNow - new DateTime(entry.FetchedUtcTicks, DateTimeKind.Utc)).TotalMilliseconds;
        }

        void Recompute()
        {
            int mask = leagueMask & 0xF;
            if (mask == 0) mask = 1;
            var players = new List<GuildPlayer>();
            int total = 0;
            long newestTicks = 0;

            lock (sync)
            {
                foreach (var pair in cache.Accounts)
                {
                    if (pair.Value == null || pair.Value.Characters == null) continue;
                    if (!GuildRoster.IsMember(poe1, pair.Key)) continue;
                    GuildCharacter best = null;
                    foreach (var c in pair.Value.Characters)
                    {
                        int league = PoeLeagues.IndexOfUrl(poe1, c.LeagueUrl);
                        if (league < 0 || (mask & (1 << league)) == 0) continue;
                        if (best == null || Better(c, best)) best = c;
                    }
                    if (best == null) continue;

                    total++;
                    if (pair.Value.FetchedUtcTicks > newestTicks) newestTicks = pair.Value.FetchedUtcTicks;
                    var player = new GuildPlayer();
                    player.Account = pair.Key;
                    player.AccountDisplay = GuildRoster.DisplayName(pair.Key);
                    player.Character = best.Name;
                    player.Level = best.Level;
                    player.ClassName = best.ClassName;
                    player.League = best.League;
                    player.LeagueUrl = best.LeagueUrl;
                    player.IsCurrent = best.IsCurrent;
                    player.Updated = best.Updated;
                    players.Add(player);
                }
            }

            players.Sort(delegate(GuildPlayer x, GuildPlayer y)
            {
                int byLevel = y.Level.CompareTo(x.Level);
                if (byLevel != 0) return byLevel;
                int byCurrent = y.IsCurrent.CompareTo(x.IsCurrent);
                if (byCurrent != 0) return byCurrent;
                int byDate = string.CompareOrdinal(y.Updated, x.Updated);
                if (byDate != 0) return byDate;
                return string.Compare(x.AccountDisplay, y.AccountDisplay, StringComparison.OrdinalIgnoreCase);
            });

            var next = new List<GuildPlayer>();
            for (int i = 0; i < players.Count && i < TopCount; i++) next.Add(players[i]);

            lock (sync)
            {
                top = next;
                totalWithLeague = total;
                updatedUtc = newestTicks > 0
                    ? new DateTime(newestTicks, DateTimeKind.Utc)
                    : DateTime.MinValue;
                if (next.Count == 0 && cache.Accounts.Count > 0)
                    status = "Sin personajes en esta liga";
            }
        }

        static bool Better(GuildCharacter a, GuildCharacter b)
        {
            if (a.Level != b.Level) return a.Level > b.Level;
            if (a.IsCurrent != b.IsCurrent) return a.IsCurrent;
            return string.CompareOrdinal(a.Updated, b.Updated) > 0;
        }

        void SetStatus(string value)
        {
            lock (sync) status = value;
        }

        void RaiseChanged()
        {
            Action handler = Changed;
            if (handler != null) handler();
        }

        void LoadCache()
        {
            try
            {
                if (!File.Exists(cachePath)) return;
                string json = File.ReadAllText(cachePath, Encoding.UTF8);
                var serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = 16 * 1024 * 1024;
                var data = serializer.Deserialize<GuildCache>(json);
                if (data == null || data.Accounts == null) return;

                lock (sync)
                {
                    cache.Accounts.Clear();
                    foreach (var pair in data.Accounts) cache.Accounts[pair.Key] = pair.Value;
                    cache.LastFullScanUtcTicks = data.LastFullScanUtcTicks;
                }
            }
            catch (Exception ex) { Log.Write("poe cache load: " + ex.Message); }
        }

        void SaveCache()
        {
            try
            {
                string json;
                lock (sync)
                {
                    var serializer = new JavaScriptSerializer();
                    serializer.MaxJsonLength = 16 * 1024 * 1024;
                    json = serializer.Serialize(cache);
                }
                Directory.CreateDirectory(Settings.Dir);
                File.WriteAllText(cachePath, json, new UTF8Encoding(false));
            }
            catch (Exception ex) { Log.Write("poe cache save: " + ex.Message); }
        }
    }
}
