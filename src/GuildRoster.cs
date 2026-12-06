using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Gili
{
    /// <summary>
    /// Roster of the guild shown in the ranking. It is embedded so the notch does not
    /// need a POESESSID or a request to pathofexile.com. To update it, drop a
    /// guild.txt (one account per line) in %APPDATA%\RAMeSiAsNotch\.
    /// </summary>
    static class GuildRoster
    {
        public const string GuildName = "Mediavida";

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

        static string[] cached;

        public static string[] Accounts
        {
            get { return Load(); }
        }

        static string[] Load()
        {
            if (cached != null) return cached;

            var list = new List<string>();
            try
            {
                string path = Path.Combine(Settings.Dir, "guild.txt");
                if (File.Exists(path))
                {
                    foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line[0] == '#') continue;
                        string account = Normalize(line);
                        if (account.Length > 0) list.Add(account);
                    }
                }
            }
            catch (Exception ex) { Log.Write("guild roster: " + ex.Message); }

            if (list.Count == 0)
                foreach (var account in Embedded) list.Add(account);

            cached = list.ToArray();
            return cached;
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
