using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;

namespace Gili
{
    /// <summary>The guild ladder tab: the top 20 clan characters in the selected league.</summary>
    partial class IslandForm
    {
        bool GuildEnabled { get { return settings.GetBool("poe2.enabled", true); } }

        int GuildLeagueIndex { get { return Poe2Leagues.Clamp(settings.GetInt("poe2.league", 0)); } }

        bool guildWired;

        void StartGuild()
        {
            if (!GuildEnabled) return;
            if (!guildWired)
            {
                guildWired = true;
                guild.Changed += delegate { Post(delegate { Kick(); }); };
            }
            guild.SetLeague(GuildLeagueIndex);
            guild.Start();
        }

        void StopGuild()
        {
            guild.Stop();
        }

        GuildPlayer GuildTopPlayer()
        {
            List<GuildPlayer> list = guild.Top;
            return list.Count > 0 ? list[0] : null;
        }

        static Color GuildMedal(int rank)
        {
            if (rank == 1) return Color.FromArgb(255, 236, 197, 92);
            if (rank == 2) return Color.FromArgb(255, 198, 203, 214);
            if (rank == 3) return Color.FromArgb(255, 208, 142, 92);
            return Theme.Faint;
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

            paint.Text("Ranking · " + GuildRoster.GuildName, Theme.Semi(12.5f), Theme.Text, 18, 54);
            paint.TextRight(guild.LeagueName, Theme.Ui(11f), Theme.Sub, w - 18, 54);

            string subtitle = list.Count == 0
                ? "Top " + Poe2GuildService.TopCount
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
                    : "Comprueba la conexión o elige otra liga en Ajustes", Theme.Ui(11.5f), Theme.Faint, w / 2, 230);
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

                Color medal = GuildMedal(i + 1);
                paint.Text((i + 1).ToString(), Theme.Semi(10.5f), medal, cell.X + 8, cell.Y + 12);

                paint.Text(player.Character, Theme.Semi(12f), Theme.Text, cell.X + 26, cell.Y + 11,
                           cell.Width - 62, StringAlignment.Near);
                paint.TextRight(player.Level.ToString(), Theme.Semi(14f), i < 3 ? medal : Theme.Text,
                                cell.Right - 8, cell.Y + 12);

                string sub = player.AccountDisplay;
                if (!string.IsNullOrEmpty(player.ClassName)) sub += " · " + player.ClassName;
                paint.Text(sub, Theme.Ui(9.5f), Theme.Faint, cell.X + 26, cell.Y + 25,
                           cell.Width - 34, StringAlignment.Near);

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
                string url = "https://poe.ninja/poe2/profile/" +
                             Uri.EscapeDataString(player.Account) + "/" +
                             Uri.EscapeDataString(player.LeagueUrl) + "/character/" +
                             Uri.EscapeDataString(player.Character);
                Process.Start(url);
            }
            catch (Exception ex) { Log.Write("open player: " + ex.Message); }
        }
    }
}
