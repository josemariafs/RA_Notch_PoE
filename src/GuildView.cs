using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;

namespace Gili
{
    /// <summary>The guild ladder tab: the top 20 clan characters in the selected leagues.</summary>
    partial class IslandForm
    {
        bool GuildEnabled { get { return settings.GetBool("poe2.enabled", true); } }

        bool PoeGameIsPoe1 { get { return settings.Get("poe.game", "poe2") == "poe1"; } }

        /// <summary>Bit mask of the leagues selected in Settings (0..3 = SC, HC, SSF, SSF HC).</summary>
        int GuildLeagueMask
        {
            get
            {
                bool poe1 = guild.Poe1;
                string key = poe1 ? "poe1.leagues" : "poe2.leagues";
                int mask = settings.GetInt(key, -1);
                if (mask < 0)
                {
                    // Migrate the old single-league setting.
                    string oldKey = poe1 ? "poe1.league" : "poe2.league";
                    int index = PoeLeagues.Clamp(settings.GetInt(oldKey, 0));
                    mask = 1 << index;
                }
                mask &= 0xF;
                return mask == 0 ? 1 : mask;
            }
        }

        bool guildWired;

        void StartGuild()
        {
            if (!GuildEnabled) return;
            if (!guildWired)
            {
                guildWired = true;
                guild.Changed += delegate { Post(delegate { Kick(); }); };
            }
            guild.SetSession(settings.Get("poe2.poesessid", ""));
            guild.SetLeagues(GuildLeagueMask);
            guild.Start();
        }

        void StopGuild()
        {
            guild.Stop();
        }

        /// <summary>Stops the current game service and starts one for the game selected in Settings.</summary>
        void SwitchGame()
        {
            bool poe1 = PoeGameIsPoe1;
            if (guild != null)
            {
                if (guild.Poe1 == poe1) return;
                guild.Stop();
            }
            guild = new PoeGuildService(poe1);
            guildWired = false;
            StartGuild();
            Kick();
        }

        void OpenGuildConfig()
        {
            string current = settings.Get("poe2.poesessid", "");
            using (var dialog = new GuildConfigDialog(current, GuildRoster.Name(guild.Poe1), GuildRoster.Count(guild.Poe1), GuildRoster.Status(guild.Poe1)))
            {
                if (dialog.ShowDialog() != DialogResult.OK) return;
                settings.Set("poe2.poesessid", dialog.ClearRequested ? "" : dialog.Session);
                settings.Save();
                guild.SetSession(settings.Get("poe2.poesessid", ""));
                guild.RefreshRosterNow();
                Kick();
            }
        }

        static string GuildAge(DateTime utc)
        {
            if (utc == DateTime.MinValue) return "";
            TimeSpan age = DateTime.UtcNow - utc;
            if (age.TotalSeconds < 60) return "ahora";
            if (age.TotalMinutes < 60) return "hace " + (int)age.TotalMinutes + " min";
            if (age.TotalHours < 24) return "hace " + (int)age.TotalHours + " h";
            return "hace " + (int)age.TotalDays + " d";
        }

        void DrawGuildPage(float w, float h)
        {
            List<GuildPlayer> list = guild.Top;

            paint.Text("Ranking · " + GuildRoster.Name(guild.Poe1), Theme.Semi(12.5f), Theme.Text, 18, 54);
            paint.TextRight((guild.Poe1 ? "PoE 1 · " : "PoE 2 · ") + guild.LeagueLabel, Theme.Ui(11f), Theme.Sub, w - 18, 54);

            string subtitle = list.Count == 0
                ? "Top " + PoeGuildService.TopCount
                : "Top " + list.Count + " · " + guild.TotalWithLeague + " con personaje";
            paint.Text(subtitle, Theme.Ui(10.5f), Theme.Faint, 18, 71);

            string status = guild.Status;
            DateTime updated = guild.UpdatedUtc;
            if (status == "Actualizado" && updated != DateTime.MinValue) status = "Datos de " + GuildAge(updated);
            else if (updated != DateTime.MinValue) status += " · " + GuildAge(updated);
            paint.TextRight(status, Theme.Ui(10.5f), Theme.Faint, w - 18, 71);

            if (list.Count == 0)
            {
                bool loading = guild.Status.IndexOf("Cargando", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               guild.Status.IndexOf("Actualizando", StringComparison.OrdinalIgnoreCase) >= 0;
                paint.Icon(Theme.IconTrophy, 26, Theme.Faint, w / 2, 170);
                paint.TextCenter(loading ? "Cargando el ranking…" : "Sin datos de la guild", Theme.Semi(14f), Theme.Sub, w / 2, 208);
                paint.TextCenter(loading
                    ? "Se consulta poe.ninja cada 5 minutos"
                    : "Comprueba la conexión o elige ligas en Ajustes", Theme.Ui(11.5f), Theme.Faint, w / 2, 230);
                return;
            }

            const float top = 88f, rowH = 38f;
            float colW = (w - 28 - 10) / 2f;
            for (int i = 0; i < list.Count; i++)
            {
                int col = i / 10, row = i % 10;
                float x = 14 + col * (colW + 10);
                float y = top + row * rowH;
                var cell = new RectangleF(x, y, colW, rowH - 4);
                GuildPlayer player = list[i];
                string id = "guild" + i;
                if (Hover(id)) paint.FillRound(cell, 12, Theme.Fill);

                Color leagueColor = PoeLeagues.ColorForUrl(guild.Poe1, player.LeagueUrl);

                // League stripe + rank + level + short code all share the league colour.
                paint.FillRound(new RectangleF(cell.X + 2, cell.Y + 8, 3f, cell.Height - 16), 1.5f, leagueColor);
                paint.Text((i + 1).ToString(), Theme.Semi(10.5f), leagueColor, cell.X + 13, cell.Y + 12);

                paint.Text(player.Character, Theme.Semi(12f), Theme.Text, cell.X + 28, cell.Y + 11,
                           cell.Width - 64, StringAlignment.Near);
                paint.TextRight(player.Level.ToString(), Theme.Semi(14f), leagueColor,
                                cell.Right - 8, cell.Y + 12);

                string code = PoeLeagues.ShortLabelForUrl(guild.Poe1, player.LeagueUrl);
                float codeW = string.IsNullOrEmpty(code) ? 0 : paint.Measure(code, Theme.Semi(8.5f)) + 8;
                string sub = player.AccountDisplay;
                if (!string.IsNullOrEmpty(player.ClassName)) sub += " · " + player.ClassName;
                paint.Text(sub, Theme.Ui(9.5f), Theme.Faint, cell.X + 28, cell.Y + 25,
                           cell.Width - 36 - codeW, StringAlignment.Near);
                if (codeW > 0)
                    paint.TextRight(code, Theme.Semi(8.5f), leagueColor, cell.Right - 8, cell.Y + 25);

                GuildPlayer target = player;
                AddHit(cell, id, delegate { OpenGuildPlayer(target); });
            }

            paint.TextRight("poe.ninja · clic para abrir el perfil", Theme.Ui(9.5f), Theme.Faint, w - 18, h - 10);
        }

        void OpenGuildPlayer(GuildPlayer player)
        {
            if (player == null) return;
            try
            {
                string url = "https://poe.ninja/" + (guild.Poe1 ? "poe1" : "poe2") + "/profile/" +
                             Uri.EscapeDataString(player.Account) + "/" +
                             Uri.EscapeDataString(player.LeagueUrl) + "/character/" +
                             Uri.EscapeDataString(player.Character);
                Process.Start(url);
            }
            catch (Exception ex) { Log.Write("open player: " + ex.Message); }
        }
    }
}
