using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace Gili
{
    /// <summary>Weather anywhere in the world from Open-Meteo (no key, no station code).</summary>
    static class OpenMeteo
    {
        const string UserAgent = "RAMeSiAsNotch/1.0 (Windows notch)";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static WeatherReport Fetch(double lat, double lon, string place)
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } // TLS 1.2
            string url = "https://api.open-meteo.com/v1/forecast?latitude=" + lat.ToString("0.0000", Inv) +
                         "&longitude=" + lon.ToString("0.0000", Inv) +
                         "&hourly=temperature_2m,relative_humidity_2m,weather_code&forecast_days=2&timezone=auto";
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = 10000;
            req.ReadWriteTimeout = 10000;
            req.UserAgent = UserAgent;
            string json;
            using (var resp = req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                json = sr.ReadToEnd();

            var root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) return null;
            var hourly = root.ContainsKey("hourly") ? root["hourly"] as Dictionary<string, object> : null;
            if (hourly == null) return null;
            var times = hourly.ContainsKey("time") ? hourly["time"] as object[] : null;
            var temps = hourly.ContainsKey("temperature_2m") ? hourly["temperature_2m"] as object[] : null;
            var hums = hourly.ContainsKey("relative_humidity_2m") ? hourly["relative_humidity_2m"] as object[] : null;
            var codes = hourly.ContainsKey("weather_code") ? hourly["weather_code"] as object[] : null;
            if (times == null || temps == null || codes == null) return null;

            var report = new WeatherReport { FetchedUtc = DateTime.UtcNow };
            report.Place = string.IsNullOrEmpty(place) ? "Mi ubicación" : place;
            int n = Math.Min(times.Length, Math.Min(temps.Length, codes.Length));
            for (int i = 0; i < n; i++)
            {
                DateTime when;
                if (!DateTime.TryParseExact(Convert.ToString(times[i], Inv), "yyyy-MM-dd'T'HH:mm", Inv, DateTimeStyles.None, out when))
                    continue;
                var e = new WeatherEntry();
                e.Local = when;
                e.TempC = Num(temps[i]);
                e.Humidity = hums != null && i < hums.Length ? (int)Num(hums[i]) : 0;
                int wmo = (int)Num(codes[i]);
                e.Code = ArtCode(wmo);
                e.Desc = Describe(wmo);
                report.Entries.Add(e);
            }
            return report.Entries.Count > 0 ? report : null;
        }

        static double Num(object o)
        {
            double d;
            return o != null && double.TryParse(Convert.ToString(o, Inv), NumberStyles.Float, Inv, out d) ? d : 0;
        }

        /// <summary>Maps a WMO weather code to the small set of shapes WeatherArt draws.</summary>
        static int ArtCode(int wmo)
        {
            if (wmo == 0) return 0;
            if (wmo == 1 || wmo == 2) return 2;
            if (wmo == 3) return 3;
            if (wmo == 45 || wmo == 48) return 45;
            if (wmo >= 51 && wmo <= 57) return 60;
            if (wmo >= 61 && wmo <= 67) return 63;
            if (wmo >= 71 && wmo <= 77) return 71;
            if (wmo >= 80 && wmo <= 82) return 80;
            if (wmo == 85 || wmo == 86) return 85;
            if (wmo >= 95) return 95;
            return 3;
        }

        static string Describe(int wmo)
        {
            switch (wmo)
            {
                case 0: return "Despejado";
                case 1: return "Casi despejado";
                case 2: return "Parcialmente nublado";
                case 3: return "Nublado";
                case 45:
                case 48: return "Niebla";
                case 51:
                case 53:
                case 55: return "Llovizna";
                case 56:
                case 57: return "Llovizna helada";
                case 61: return "Lluvia ligera";
                case 63: return "Lluvia";
                case 65: return "Lluvia fuerte";
                case 66:
                case 67: return "Lluvia helada";
                case 71:
                case 73:
                case 75: return "Nieve";
                case 77: return "Granos de nieve";
                case 80: return "Chubascos";
                case 81:
                case 82: return "Chubascos fuertes";
                case 85:
                case 86: return "Chubascos de nieve";
                case 95: return "Tormenta";
                case 96:
                case 99: return "Tormenta con granizo";
                default: return "Variable";
            }
        }
    }

    partial class IslandForm
    {
        void DrawWeatherPage(float w, float h)
        {
            var report = weather;
            var now = CurrentWeather();
            string place = settings.Get("city", "");
            if (place.Length == 0 && report != null) place = report.Place;
            paint.Text(place.Length > 0 ? place : "Clima", Theme.Ui(11.5f), Theme.Sub, 20, 54);

            var refresh = new RectangleF(w - 18 - 78, 43, 78, 22);
            if (Hover("wxRefresh")) paint.FillRound(refresh, 11, Theme.Fill);
            paint.TextCenter(weatherBusy ? "…" : "Actualizar", Theme.Ui(11.5f), Theme.Sub, refresh.X + refresh.Width / 2, refresh.Y + 11);
            AddHit(refresh, "wxRefresh", delegate { nextWeatherUtc = DateTime.MinValue; MaybeRefreshWeather(); Kick(); });

            if (now == null)
            {
                paint.Icon(Theme.IconSun, 26, Theme.Faint, w / 2, 100);
                paint.TextCenter(weatherBusy ? "Consultando el tiempo…" : "Sin datos del tiempo", Theme.Semi(14f), Theme.Sub, w / 2, 138);
                paint.TextCenter("Comprueba tu conexión o vuelve a intentarlo", Theme.Ui(11.5f), Theme.Faint, w / 2, 160);
                return;
            }

            WeatherArt.Draw(paint, now.Code, 54, 128, 44, IsNight(DateTime.Now));
            paint.Text(Math.Round(now.TempC) + "°", Theme.Semi(40f), Theme.Text, 88, 124);
            paint.Text(now.Desc, Theme.Semi(13.5f), Theme.Sub, 90, 152);
            if (now.Humidity > 0) paint.Text("Humedad " + now.Humidity + "%", Theme.Ui(11f), Theme.Faint, 90, 170);

            paint.Text("Próximas horas", Theme.Ui(11f), Theme.Faint, 20, 196);

            DateTime local = DateTime.Now;
            int shown = 0;
            for (int i = 0; i < report.Entries.Count && shown < 5; i++)
            {
                var e = report.Entries[i];
                if (e.Local < local.AddMinutes(-30)) continue;
                float x = 22 + shown * ((w - 44) / 5f);
                float cy = 222;
                paint.Text(e.Local.ToString("HH:mm", Inv), Theme.Ui(10.5f), Theme.Faint, x + 16, cy - 16, 42, StringAlignment.Center);
                WeatherArt.Draw(paint, e.Code, x + 16, cy + 4, 20, IsNight(e.Local));
                paint.TextCenter(Math.Round(e.TempC) + "°", Theme.Semi(12f), Theme.Sub, x + 16, cy + 24);
                shown++;
            }
        }
    }
}
