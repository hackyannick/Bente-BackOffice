using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Common.Controls;
using BenteOffice.Common.Icons;
using BenteOffice.Common.Theming;

namespace BenteOffice.Launcher
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            ThemeManager.Initialize();
            SplashScreen.Start("Bente Office", "app_office");
            var form = new StartForm();
            SplashScreen.CloseWhenIdle();
            Application.Run(form);
        }
    }

    /// <summary>Startfenster "Bente Office" mit den Programmen und der Farbschema-Auswahl.</summary>
    internal class StartForm : OfficeForm
    {
        private readonly ComboBox _theme = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };

        public StartForm()
        {
            Text = "Bente Office";
            Icon = IconFactory.GetIcon("app_office");
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(730, 330);

            var head = new GradientPanel { Dock = DockStyle.Top, Height = 74, Style = GradientPanel.GradientStyle.Header };
            head.Controls.Add(new PictureBox { Image = IconFactory.Get("app_office", 48), Size = new Size(48, 48), Location = new Point(16, 13), BackColor = Color.Transparent });
            head.Controls.Add(new Label { Text = "Bente Office", Font = new Font("Arial", 20f, FontStyle.Bold), ForeColor = Color.White, BackColor = Color.Transparent, AutoSize = true, Location = new Point(74, 10) });
            head.Controls.Add(new Label { Text = "Textverarbeitung · Tabellenkalkulation · Präsentation · E-Mail und Kalender", UseMnemonic = false, ForeColor = Color.White, BackColor = Color.Transparent, AutoSize = true, Location = new Point(78, 46) });

            var tiles = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20, 18, 10, 0), BackColor = Color.Transparent };
            tiles.Controls.Add(new AppTile("Bente Text", "Dokumente schreiben", "app_text", "BenteText.exe", "Text", "BenteOffice.Text"));
            tiles.Controls.Add(new AppTile("Bente Tabelle", "Tabellen berechnen", "app_calc", "BenteTabelle.exe", "Tabelle", "BenteOffice.Calc"));
            tiles.Controls.Add(new AppTile("Bente Präsentation", "Folien gestalten und vorführen", "app_present", "BentePraesentation.exe", "Praesentation", "BenteOffice.Presentation"));
            tiles.Controls.Add(new AppTile("Bente Mail", "E-Mail, Kalender, Kontakte (Exchange)", "app_mail", "BenteMail.exe", "Mail", "BenteOffice.Mail"));

            var bottom = new GradientPanel { Dock = DockStyle.Bottom, Height = 44, Style = GradientPanel.GradientStyle.Toolbar };
            bottom.Controls.Add(new Label { Text = "Farbschema:", AutoSize = true, Location = new Point(16, 15), BackColor = Color.Transparent });
            _theme.Location = new Point(96, 11);
            foreach (var t in OfficeTheme.All) _theme.Items.Add(t);
            _theme.SelectedItem = ThemeManager.Current;
            _theme.SelectedIndexChanged += (s, e) => ThemeManager.SetTheme((OfficeTheme)_theme.SelectedItem);
            bottom.Controls.Add(_theme);
            bottom.Controls.Add(new Label { Text = "gilt für alle Bente-Office-Programme", AutoSize = true, Location = new Point(304, 15), ForeColor = Color.DimGray, BackColor = Color.Transparent });

            var body = new GradientPanel { Dock = DockStyle.Fill, Style = GradientPanel.GradientStyle.Panel };
            body.Controls.Add(tiles);
            Controls.Add(body);
            Controls.Add(bottom);
            Controls.Add(head);
            ThemeManager.ThemeChanged += (s, e) => { if (!_theme.Focused) _theme.SelectedItem = ThemeManager.Current; };
        }
    }

    internal class AppTile : Control
    {
        private readonly string _title, _sub, _icon, _exe, _distFolder, _project;
        private bool _hover, _down;

        public AppTile(string title, string sub, string icon, string exe, string distFolder, string project)
        {
            _title = title; _sub = sub; _icon = icon; _exe = exe; _distFolder = distFolder; _project = project;
            Size = new Size(160, 150);
            Margin = new Padding(4);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var t = ThemeManager.Current;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(2, 2, Width - 5, Height - 5);
            using (var path = Rounded(r, 6))
            {
                Color a = _down ? t.PressedBegin : _hover ? t.HoverBegin : Color.White;
                Color b = _down ? t.PressedEnd : _hover ? t.HoverEnd : t.ToolMiddle;
                using (var br = new LinearGradientBrush(r, a, b, 90f)) g.FillPath(br, path);
                using (var p = new Pen(_hover ? t.HoverBorder : t.Border)) g.DrawPath(p, path);
            }
            g.DrawImage(IconFactory.Get(_icon, 48), (Width - 48) / 2, 18, 48, 48);
            using (var f = new Font("Tahoma", 10f, FontStyle.Bold))
                TextRenderer.DrawText(g, _title, f, new Rectangle(4, 76, Width - 8, 22), Color.Black, TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(g, _sub, Font, new Rectangle(8, 100, Width - 16, 40), Color.DimGray, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
        }

        /// <summary>Sucht das Programm im selben Ordner, im Unterordner (Verteilung) oder im Build-Ordner des Projekts.</summary>
        private string FindExe()
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var candidates = new[]
            {
                Path.Combine(baseDir, _exe),
                Path.Combine(baseDir, _distFolder, _exe),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", _project, "bin", "Release", _exe)),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", _project, "bin", "Debug", _exe))
            };
            foreach (var c in candidates) if (File.Exists(c)) return c;
            return null;
        }

        private static GraphicsPath Rounded(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            int d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _down = false;
            Invalidate();
            base.OnMouseUp(e);
            if (!ClientRectangle.Contains(e.Location)) return;
            try
            {
                var path = FindExe();
                if (path == null) throw new FileNotFoundException("Programm nicht gefunden: " + _exe);
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path) });
            }
            catch (Exception ex) { Ui.Error(FindForm(), "Das Programm konnte nicht gestartet werden.", ex); }
        }
    }
}
