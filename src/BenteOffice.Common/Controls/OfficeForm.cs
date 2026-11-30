using System;
using System.Drawing;
using System.Windows.Forms;
using BenteOffice.Common.Theming;

namespace BenteOffice.Common.Controls
{
    /// <summary>
    /// Basisformular für alle Bente-Office-Fenster: Schriftart Tahoma wie in Office 2003,
    /// automatische Anwendung des Farbschemas und Hilfsmethoden für Menüs und Symbolleisten.
    /// </summary>
    public class OfficeForm : Form, IThemeable
    {
        public static readonly Font DefaultUiFont = new Font("Tahoma", 8.25f);

        public OfficeForm()
        {
            Font = DefaultUiFont;
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
        }

        protected override void OnLoad(EventArgs e)
        {
            ThemeManager.Initialize();
            ThemeManager.Apply(this);
            base.OnLoad(e);
        }

        public virtual void ApplyTheme(OfficeTheme theme) { }

        // ----------- Hilfsmethoden -----------

        public static ToolStripMenuItem MenuOf(string text, params ToolStripItem[] items)
        {
            var m = new ToolStripMenuItem(text);
            m.DropDownItems.AddRange(items);
            return m;
        }

        public static ToolStripMenuItem Item(string text, string icon, Keys shortcut, EventHandler click)
        {
            var m = new ToolStripMenuItem(text);
            if (icon != null) m.Image = Icons.IconFactory.Get(icon);
            if (shortcut != Keys.None)
            {
                try { m.ShortcutKeys = shortcut; }
                catch (System.ComponentModel.InvalidEnumArgumentException) { m.ShortcutKeyDisplayString = shortcut.ToString(); }
            }
            if (click != null) m.Click += click;
            return m;
        }

        public static ToolStripMenuItem Item(string text, EventHandler click)
        {
            return Item(text, null, Keys.None, click);
        }

        public static ToolStripSeparator Sep() { return new ToolStripSeparator(); }

        public static ToolStripButton Button(string tooltip, string icon, EventHandler click, bool showText = false)
        {
            var b = new ToolStripButton(tooltip)
            {
                Image = icon != null ? Icons.IconFactory.Get(icon) : null,
                DisplayStyle = showText ? ToolStripItemDisplayStyle.ImageAndText : ToolStripItemDisplayStyle.Image,
                ToolTipText = tooltip,
                ImageScaling = ToolStripItemImageScaling.None
            };
            if (icon == null) b.DisplayStyle = ToolStripItemDisplayStyle.Text;
            if (click != null) b.Click += click;
            return b;
        }

        public static ToolStrip CreateToolStrip(params ToolStripItem[] items)
        {
            var ts = new ToolStrip
            {
                GripStyle = ToolStripGripStyle.Visible,
                RenderMode = ToolStripRenderMode.ManagerRenderMode,
                ImageScalingSize = new Size(16, 16),
                Padding = new Padding(2, 1, 2, 1)
            };
            ts.Items.AddRange(items);
            return ts;
        }
    }

    public class AboutDialog : OfficeForm
    {
        public AboutDialog(string productName, string iconName, string description)
        {
            Text = "Info über " + productName;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(420, 230);

            var head = new GradientPanel { Dock = DockStyle.Top, Height = 70, Style = GradientPanel.GradientStyle.Header };
            var pic = new PictureBox { Image = Icons.IconFactory.Get(iconName, 48), Size = new Size(48, 48), Location = new Point(14, 11), BackColor = Color.Transparent };
            var title = new Label { Text = productName, Font = new Font("Arial", 18f, FontStyle.Bold), ForeColor = Color.White, BackColor = Color.Transparent, AutoSize = true, Location = new Point(72, 12) };
            var sub = new Label { Text = "Bente Office – im Stil von 2003", ForeColor = Color.White, BackColor = Color.Transparent, AutoSize = true, Location = new Point(75, 44) };
            head.Controls.AddRange(new Control[] { pic, title, sub });

            var ver = typeof(AboutDialog).Assembly.GetName().Version;
            var info = new Label
            {
                Text = description + Environment.NewLine + Environment.NewLine +
                       "Version " + ver.ToString(3) + Environment.NewLine +
                       "© Hack-DV" + Environment.NewLine +
                       ".NET Framework " + Environment.Version,
                Location = new Point(16, 84),
                Size = new Size(390, 100)
            };
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(330, 192), Size = new Size(75, 24) };
            AcceptButton = ok; CancelButton = ok;
            Controls.AddRange(new Control[] { info, ok, head });
        }
    }
}
