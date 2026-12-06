using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Gili
{
    /// <summary>
    /// Roster of the guild shown in the ranking. Each user can configure a
    /// POESESSID in Settings; with it the app reads /my-guild/poe2 and saves the
    /// members to guild.txt. Without it, the embedded Mediavida roster is used.
    /// </summary>
    static class GuildRoster
    {
        public const string DefaultGuildName = "Mediavida";

        static readonly string[] Embedded =
        {
            "RA_MeSiAs-2149",
            "Reisak-2094",
            "Krosa-0512",
            "Larn0x-6476",
            "moletron-7371",
            "attilon-5975",
            "babri-2601",
            "hsk-2229",
            "Darkshines-5529",
            "aluminio-4919",
            "soryus-5118",
            "kagondei-1469",
            "elkider-5489",
            "DaemonSniper-2498",
            "jilker-0102",
            "Fakete-7354",
            "ifenlor-0413",
            "skivtor-3639",
            "Erpotro-6293",
            "Artherius-7653",
            "Mystearica-3825",
            "miguelaje-4876",
            "gorguldin-4619",
            "Blueskyez-6694",
            "z3r082-4853",
            "Honnin-1734",
            "rugendall-3471",
            "Maetsu-0284",
            "Pillarsofsalt-0776",
            "optimusgz-5033",
            "keygy-4125",
            "NazK-2442",
            "josemp84-5989",
            "gatchanww2-7497",
            "Scyrak-7755",
            "paiste-4398",
            "custerstukov-5308",
            "gan2vskirbys-6121",
            "Zamdoc-0473",
            "automecanic-6165",
            "dereknin-1625",
            "Carcelero-7314",
            "Seick-7671",
            "Sat331-7448",
            "Krules-7842",
            "Maikelnait91-1867",
            "Laz0rbean-6571",
            "Kony646-6924",
            "Xtra20-2071",
            "gaxxyy-0042",
            "wakkox-1336",
            "deniz1001-7353",
            "Zeroxerz-7853",
            "Merdento-2495",
            "DurzoStern-7973",
            "Barvaroja-3236",
            "FeedMeGTR-4600",
            "Nyulock-4895",
            "Zelmete-6527",
            "HashFTW-6316",
            "rayworld666-2697",
            "Archiiii-3338",
            "pantocreitor-3919",
            "dzorO-1881",
            "Bouzas-7878",
            "MarkRenton-0610",
            "blakkjon3-4501",
            "Slagazor-5946",
            "aureox-3052",
            "sk1zo-6715",
            "madburLao-7997",
            "p4n0ramX-5155",
            "Ghzzt-2353",
            "voprak994-6645",
            "sherokuN-0943",
            "reksx-7301",
            "Drakken-8095",
            "Samuraty-0707",
            "defilerchan-1534",
            "penE23cm-3865",
            "Tandroo-2440",
            "HolaSoyElNuevo-0811",
            "kukutza-2599",
            "KarKnovatoR-1580",
            "K4m3l-1142",
            "Deiv0rz-3464",
            "btoman7-0648",
            "Valdër-2108",
            "Chaipzor-4706",
            "Levelrises-3387",
            "Hassone92-3027",
            "JaviSg97-1501",
            "Flacuch0-2274",
            "Karume-0474",
            "PechoTeX-1424",
            "Leloluch-6685",
            "DioX1984-2603",
            "Sidiox3-1153",
            "Travenk90-4803",
            "Willyto_-1140",
            "endurancezodk-6831",
            "Dani_cg-1210",
            "aMS1989-4379",
            "Oso-3625",
            "goldieh-5339",
            "Squalol-9773",
            "IIDenveRII-2437",
            "Pedrikola-2235",
            "Rojosier-3670",
            "insaneinet-1505",
            "nestor93-7970",
            "Nanower-8391",
            "Arzor-8591",
            "Psicotropica-8727",
            "Harote-1829",
            "Masturbinho-4291",
            "rubcordoba-6487",
            "Mastertitan-6757",
            "IsabelLaCatolica-9461",
            "MarcusBronxT-5282",
            "Haylesin-9231",
            "Eilin1212-9024",
        };

        class RosterState
        {
            public string[] Cached;
            public HashSet<string> Members;
            public string Name = DefaultGuildName;
            public string Status = "Roster local";
            public string Id = "";
        }

        static readonly object sync = new object();
        static readonly RosterState poe1 = new RosterState();
        static readonly RosterState poe2 = new RosterState();

        static RosterState State(bool poe1Game) { return poe1Game ? poe1 : poe2; }

        static string FilePath(bool poe1Game)
        {
            return Path.Combine(Settings.Dir, poe1Game ? "guild-poe1.txt" : "guild.txt");
        }

        public static string Name(bool poe1Game)
        {
            RosterState state = State(poe1Game);
            lock (sync) return state.Name;
        }

        public static string Status(bool poe1Game)
        {
            RosterState state = State(poe1Game);
            lock (sync) return state.Status;
        }

        public static string Id(bool poe1Game)
        {
            RosterState state = State(poe1Game);
            lock (sync) return state.Id;
        }

        public static int Count(bool poe1Game) { return Load(poe1Game).Length; }
        public static string[] Accounts(bool poe1Game) { return Load(poe1Game); }

        static string[] Load(bool poe1Game)
        {
            RosterState state = State(poe1Game);
            lock (sync)
            {
                if (state.Cached != null) return state.Cached;

                var list = new List<string>();
                bool fileRoster = false;
                try
                {
                    string path = FilePath(poe1Game);
                    if (File.Exists(path))
                    {
                        fileRoster = true;
                        foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
                        {
                            string line = raw.Trim();
                            if (line.Length == 0) continue;
                            if (line.StartsWith("# guild:", StringComparison.OrdinalIgnoreCase))
                            {
                                state.Name = line.Substring(8).Trim();
                                continue;
                            }
                            if (line.StartsWith("# id:", StringComparison.OrdinalIgnoreCase))
                            {
                                state.Id = line.Substring(5).Trim();
                                continue;
                            }
                            if (line[0] == '#') continue;
                            string account = Normalize(line);
                            if (account.Length > 0) list.Add(account);
                        }
                    }
                }
                catch (Exception ex) { Log.Write("guild roster: " + ex.Message); }

                if (list.Count == 0)
                {
                    state.Name = DefaultGuildName;
                    state.Id = "";
                    foreach (var account in Embedded) list.Add(account);
                    fileRoster = false;
                }

                state.Cached = list.ToArray();
                state.Members = new HashSet<string>(state.Cached, StringComparer.OrdinalIgnoreCase);
                state.Status = state.Cached.Length + " miembros" + (fileRoster ? "" : " · roster local");
                return state.Cached;
            }
        }

        public static bool IsMember(bool poe1Game, string account)
        {
            if (string.IsNullOrEmpty(account)) return false;
            RosterState state = State(poe1Game);
            HashSet<string> set = state.Members;
            if (set == null)
            {
                Load(poe1Game);
                set = state.Members;
            }
            return set != null && set.Contains(account);
        }

        public static void Reload(bool poe1Game)
        {
            RosterState state = State(poe1Game);
            lock (sync) { state.Cached = null; state.Members = null; }
            Load(poe1Game);
        }

        public static void SetStatus(bool poe1Game, string value)
        {
            RosterState state = State(poe1Game);
            lock (sync) state.Status = value ?? "";
        }

        /// <summary>True when the roster file is missing or older than maxAge.</summary>
        public static bool NeedsRefresh(bool poe1Game, TimeSpan maxAge)
        {
            try
            {
                string path = FilePath(poe1Game);
                if (!File.Exists(path)) return true;
                return DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > maxAge;
            }
            catch (Exception) { return true; }
        }

        /// <summary>
        /// Reads the user's guild page with the POESESSID and replaces the roster.
        /// The cookie only goes to pathofexile.com; it is never sent to poe.ninja.
        /// </summary>
        public static bool Refresh(bool poe1Game, string poesessid, out string error)
        {
            error = null;
            RosterState state = State(poe1Game);
            if (string.IsNullOrEmpty(poesessid) || poesessid.Trim().Length == 0)
            {
                error = "Sin POESESSID";
                SetStatus(poe1Game, "Roster local");
                return false;
            }

            HttpWebRequest request = null;
            try
            {
                string url = poe1Game
                    ? "https://www.pathofexile.com/my-guild"
                    : "https://www.pathofexile.com/my-guild/poe2";
                request = (HttpWebRequest)WebRequest.Create(url);
                request.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
                                    "(KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36";
                request.Accept = "text/html,application/xhtml+xml";
                var cookies = new CookieContainer();
                cookies.Add(new Uri("https://www.pathofexile.com"), new Cookie("POESESSID", poesessid.Trim()));
                request.CookieContainer = cookies;
                request.Timeout = 20000;
                request.ReadWriteTimeout = 20000;
                request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

                using (var response = (HttpWebResponse)request.GetResponse())
                using (var stream = response.GetResponseStream())
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    string html = reader.ReadToEnd();
                    return ParseAndSave(poe1Game, state, html, out error);
                }
            }
            catch (WebException ex)
            {
                var response = ex.Response as HttpWebResponse;
                int code = response != null ? (int)response.StatusCode : 0;
                if (response != null) response.Close();
                if (code == 401 || code == 403) error = "Sesión caducada o sin acceso a la guild";
                else if (code > 0) error = "No se pudo leer la guild (HTTP " + code + ")";
                else error = "Sin conexión";
                SetStatus(poe1Game, error);
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                SetStatus(poe1Game, "Error: " + ex.Message);
                return false;
            }
        }

        static bool ParseAndSave(bool poe1Game, RosterState state, string html, out string error)
        {
            error = null;
            string parsedName = Match(html, "<h1[^>]*class=\"name\"[^>]*>([^<]+)</h1>");
            if (parsedName.Length == 0)
                parsedName = Match(html, "<title>\\s*Guild Overview\\s*-\\s*Path of Exile\\s*-\\s*([^<]+)</title>");
            if (parsedName.Length == 0) parsedName = DefaultGuildName;

            string parsedId = Match(html, "/guild/profile/(\\d+)");

            if (html.IndexOf("class=\"members\"", StringComparison.OrdinalIgnoreCase) < 0 &&
                html.IndexOf("class=\"member\"", StringComparison.OrdinalIgnoreCase) < 0)
            {
                error = "La página no parece la de una guild";
                SetStatus(poe1Game, error);
                return false;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = new List<string>();
            foreach (Match match in Regex.Matches(html, "/account/view-profile/([^\"]+)", RegexOptions.IgnoreCase))
            {
                string raw = match.Groups[1].Value;
                try { raw = Uri.UnescapeDataString(raw); } catch (Exception) { }
                raw = WebUtility.HtmlDecode(raw);
                string account = Normalize(raw);
                if (account.Length > 0 && seen.Add(account)) list.Add(account);
            }

            if (list.Count == 0)
            {
                error = "La página no contenía miembros";
                SetStatus(poe1Game, error);
                return false;
            }

            try
            {
                Directory.CreateDirectory(Settings.Dir);
                var sb = new StringBuilder();
                sb.AppendLine("# guild: " + parsedName);
                if (parsedId.Length > 0) sb.AppendLine("# id: " + parsedId);
                sb.AppendLine("# updated: " + DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
                foreach (string account in list) sb.AppendLine(account);
                File.WriteAllText(FilePath(poe1Game), sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                error = "No se pudo guardar el roster: " + ex.Message;
                SetStatus(poe1Game, error);
                return false;
            }

            lock (sync)
            {
                state.Name = parsedName;
                state.Id = parsedId;
                state.Cached = list.ToArray();
                state.Members = new HashSet<string>(state.Cached, StringComparer.OrdinalIgnoreCase);
                state.Status = state.Cached.Length + " miembros";
            }
            return true;
        }

        static string Match(string html, string pattern)
        {
            Match match = Regex.Match(html, pattern, RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (!match.Success) return "";
            return WebUtility.HtmlDecode(match.Groups[1].Value).Trim();
        }

        /// <summary>Accepts "Name#1234" or "Name-1234" and returns the URL-safe form.</summary>
        public static string Normalize(string account)
        {
            if (string.IsNullOrEmpty(account)) return "";
            string a = account.Trim();
            int hash = a.LastIndexOf('#');
            if (hash > 0) a = a.Substring(0, hash) + "-" + a.Substring(hash + 1);
            return a;
        }

        /// <summary>"Name-1234" -> "Name#1234" for display.</summary>
        public static string DisplayName(string account)
        {
            if (string.IsNullOrEmpty(account)) return "";
            int dash = account.LastIndexOf('-');
            if (dash > 0 && account.Length - dash - 1 == 4)
            {
                bool digits = true;
                for (int i = dash + 1; i < account.Length; i++)
                    if (account[i] < '0' || account[i] > '9') { digits = false; break; }
                if (digits) return account.Substring(0, dash) + "#" + account.Substring(dash + 1);
            }
            return account;
        }
    }
}
