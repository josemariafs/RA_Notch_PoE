using System;
using System.Drawing;
using System.Windows.Forms;

namespace Gili
{
    /// <summary>Small dialog where each user pastes their own POESESSID.</summary>
    class GuildConfigDialog : Form
    {
        readonly TextBox box;
        public bool ClearRequested { get; private set; }
        public string Session { get { return box.Text.Trim(); } }

        public GuildConfigDialog(string current, string guildName, int memberCount, string status)
        {
            Text = "Guild de Path of Exile 2";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(520, 252);
            BackColor = Color.FromArgb(24, 24, 26);
            ForeColor = Color.FromArgb(235, 235, 240);
            Font = new Font("Segoe UI", 9f);
            TopMost = true;

            var title = new Label();
            title.Text = guildName + " · " + memberCount + " miembros";
            title.Font = new Font("Segoe UI Semibold", 11f);
            title.ForeColor = Color.White;
            title.AutoSize = true;
            title.Location = new Point(20, 16);
            Controls.Add(title);

            var state = new Label();
            state.Text = status;
            state.ForeColor = Color.FromArgb(160, 160, 168);
            state.AutoSize = true;
            state.Location = new Point(20, 40);
            Controls.Add(state);

            var label = new Label();
            label.Text = "POESESSID de pathofexile.com";
            label.ForeColor = Color.FromArgb(210, 210, 218);
            label.AutoSize = true;
            label.Location = new Point(20, 72);
            Controls.Add(label);

            box = new TextBox();
            box.Text = current ?? "";
            box.UseSystemPasswordChar = true;
            box.BackColor = Color.FromArgb(40, 40, 45);
            box.ForeColor = Color.White;
            box.BorderStyle = BorderStyle.FixedSingle;
            box.Font = new Font("Consolas", 9.5f);
            box.Location = new Point(20, 93);
            box.Width = 476;
            Controls.Add(box);

            var help = new Label();
            help.Text = "DevTools > Application > Cookies > https://www.pathofexile.com > POESESSID.\n" +
                        "Se guarda solo en este equipo (%APPDATA%\\RAMeSiAsNotch\\settings.ini) y solo se\n" +
                        "envía a pathofexile.com para leer el roster. No se manda a poe.ninja. Si caduca,\n" +
                        "vuelve a copiarla aquí.";
            help.ForeColor = Color.FromArgb(150, 150, 158);
            help.Location = new Point(20, 124);
            help.Size = new Size(476, 64);
            Controls.Add(help);

            var save = MakeButton("Guardar", 236, 204, 88);
            save.DialogResult = DialogResult.OK;
            Controls.Add(save);

            var clear = MakeButton("Borrar", 330, 204, 80);
            clear.Click += delegate
            {
                ClearRequested = true;
                box.Text = "";
                DialogResult = DialogResult.OK;
            };
            Controls.Add(clear);

            var cancel = MakeButton("Cancelar", 416, 204, 80);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            AcceptButton = save;
            CancelButton = cancel;
        }

        Button MakeButton(string text, int x, int y, int width)
        {
            var button = new Button();
            button.Text = text;
            button.Location = new Point(x, y);
            button.Size = new Size(width, 30);
            button.FlatStyle = FlatStyle.Flat;
            button.BackColor = Color.FromArgb(45, 45, 50);
            button.ForeColor = Color.White;
            button.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 88);
            return button;
        }
    }
}
