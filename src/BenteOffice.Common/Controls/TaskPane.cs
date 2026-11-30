using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using BenteOffice.Common.Theming;

namespace BenteOffice.Common.Controls
{
    /// <summary>
    /// Aufgabenbereich (rechts) wie in Office 2003 – Überschrift mit Schließen-Knopf
    /// und Abschnitte mit Verknüpfungen.
    /// </summary>
    public class TaskPane : Panel, IThemeable
    {
        private readonly Label _title;
        private readonly Label _close;
        private readonly FlowLayoutPanel _body;

        public TaskPane()
        {
            Width = 230;
            Padding = new Padding(1);
            DoubleBuffered = true;

            _body = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(8, 6, 8, 6)
            };
            _body.Resize += (s, e) =>
            {
                foreach (Control c in _body.Controls) c.Width = Math.Max(50, _body.ClientSize.Width - 20);
            };

            var head = new GradientPanel { Dock = DockStyle.Top, Height = 26, Style = GradientPanel.GradientStyle.Toolbar };
            _title = new Label { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Tahoma", 9.5f, FontStyle.Bold), BackColor = Color.Transparent, Padding = new Padding(4, 0, 0, 0) };
            _close = new Label { Text = "×", Dock = DockStyle.Right, Width = 22, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Arial", 12f, FontStyle.Bold), BackColor = Color.Transparent, Cursor = Cursors.Hand };
            _close.Click += (s, e) => Visible = false;
            head.Controls.Add(_title);
            head.Controls.Add(_close);

            Controls.Add(_body);
            Controls.Add(head);
        }

        public string Title { get { return _title.Text; } set { _title.Text = value; } }

        public void Clear() { _body.Controls.Clear(); }

        public void AddSection(string title)
        {
            var lbl = new Label
            {
                Text = title,
                AutoSize = false,
                Height = 24,
                Width = Math.Max(50, _body.ClientSize.Width - 20),
                TextAlign = ContentAlignment.BottomLeft,
                Font = new Font("Tahoma", 8.5f, FontStyle.Bold),
                Margin = new Padding(0, 8, 0, 4),
                Tag = "section"
            };
            lbl.Paint += (s, e) =>
            {
                using (var p = new Pen(ThemeManager.Current.SeparatorDark))
                    e.Graphics.DrawLine(p, 0, lbl.Height - 1, lbl.Width, lbl.Height - 1);
            };
            _body.Controls.Add(lbl);
            ApplyTheme(ThemeManager.Current);
        }

        public LinkLabel AddLink(string text, string iconName, Action action)
        {
            var row = new Panel { Height = 20, Width = Math.Max(50, _body.ClientSize.Width - 20), Margin = new Padding(0, 1, 0, 1), BackColor = Color.Transparent };
            var link = new LinkLabel
            {
                Text = text,
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                LinkBehavior = LinkBehavior.HoverUnderline,
                AutoEllipsis = true
            };
            if (iconName != null)
            {
                var pic = new PictureBox { Image = Icons.IconFactory.Get(iconName, 16), Width = 20, Dock = DockStyle.Left, SizeMode = PictureBoxSizeMode.CenterImage, Cursor = Cursors.Hand };
                pic.Click += (s, e) => { if (action != null) action(); };
                row.Controls.Add(link);
                row.Controls.Add(pic);
            }
            else row.Controls.Add(link);
            link.LinkClicked += (s, e) => { if (action != null) action(); };
            _body.Controls.Add(row);
            ApplyTheme(ThemeManager.Current);
            return link;
        }

        public void AddText(string text)
        {
            var lbl = new Label { Text = text, AutoSize = false, Width = Math.Max(50, _body.ClientSize.Width - 20), Height = 32, Margin = new Padding(0, 2, 0, 2) };
            _body.Controls.Add(lbl);
            ApplyTheme(ThemeManager.Current);
        }

        public void AddControl(Control c)
        {
            c.Width = Math.Max(50, _body.ClientSize.Width - 20);
            _body.Controls.Add(c);
        }

        public void ApplyTheme(OfficeTheme theme)
        {
            BackColor = theme.Border;
            _body.BackColor = theme.IsDark ? Color.FromArgb(240, 240, 242) : Lighten(theme.PanelBack, 0.55f);
            _title.ForeColor = theme.ToolText;
            _close.ForeColor = theme.ToolText;
            foreach (Control c in _body.Controls)
            {
                if ("section".Equals(c.Tag)) c.ForeColor = theme.HeaderEnd;
                foreach (var l in AllLinks(c)) { l.LinkColor = Color.FromArgb(0, 0, 160); l.ActiveLinkColor = Color.FromArgb(200, 80, 0); }
            }
        }

        private static System.Collections.Generic.IEnumerable<LinkLabel> AllLinks(Control c)
        {
            var l = c as LinkLabel;
            if (l != null) yield return l;
            foreach (Control child in c.Controls)
                foreach (var x in AllLinks(child)) yield return x;
        }

        public static Color Lighten(Color c, float amount)
        {
            return Color.FromArgb(
                (int)(c.R + (255 - c.R) * amount),
                (int)(c.G + (255 - c.G) * amount),
                (int)(c.B + (255 - c.B) * amount));
        }
    }

    /// <summary>
    /// Farbauswahl-Schaltfläche (Schriftfarbe, Füllfarbe) mit der Office-2003-Farbpalette.
    /// Klick auf das Symbol wendet die zuletzt gewählte Farbe an, der Pfeil öffnet die Palette.
    /// </summary>
    public class ToolStripColorButton : ToolStripSplitButton
    {
        private Color _color;
        private readonly string _iconName;

        public static readonly Color[] Palette =
        {
            Color.FromArgb(0,0,0), Color.FromArgb(153,51,0), Color.FromArgb(51,51,0), Color.FromArgb(0,51,0), Color.FromArgb(0,51,102), Color.FromArgb(0,0,128), Color.FromArgb(51,51,153), Color.FromArgb(51,51,51),
            Color.FromArgb(128,0,0), Color.FromArgb(255,102,0), Color.FromArgb(128,128,0), Color.FromArgb(0,128,0), Color.FromArgb(0,128,128), Color.FromArgb(0,0,255), Color.FromArgb(102,102,153), Color.FromArgb(128,128,128),
            Color.FromArgb(255,0,0), Color.FromArgb(255,153,0), Color.FromArgb(153,204,0), Color.FromArgb(51,153,102), Color.FromArgb(51,204,204), Color.FromArgb(51,102,255), Color.FromArgb(128,0,128), Color.FromArgb(153,153,153),
            Color.FromArgb(255,0,255), Color.FromArgb(255,204,0), Color.FromArgb(255,255,0), Color.FromArgb(0,255,0), Color.FromArgb(0,255,255), Color.FromArgb(0,204,255), Color.FromArgb(153,51,102), Color.FromArgb(192,192,192),
            Color.FromArgb(255,153,204), Color.FromArgb(255,204,153), Color.FromArgb(255,255,153), Color.FromArgb(204,255,204), Color.FromArgb(204,255,255), Color.FromArgb(153,204,255), Color.FromArgb(204,153,255), Color.FromArgb(255,255,255)
        };

        public event EventHandler ColorSelected;

        public ToolStripColorButton(string iconName, Color initial, string emptyText = null)
        {
            _iconName = iconName;
            _color = initial;
            DisplayStyle = ToolStripItemDisplayStyle.Image;
            UpdateImage();

            var host = new PaletteControl(this, emptyText);
            var tsHost = new ToolStripControlHost(host) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = host.Size };
            DropDown = new ToolStripDropDown { Padding = Padding.Empty };
            DropDown.Items.Add(tsHost);
            ButtonClick += (s, e) => Raise();
        }

        /// <summary>Gewählte Farbe; Color.Empty steht für "Keine Farbe/Automatisch".</summary>
        public Color SelectedColor
        {
            get { return _color; }
            set { _color = value; UpdateImage(); }
        }

        private void Raise()
        {
            var h = ColorSelected;
            if (h != null) h(this, EventArgs.Empty);
        }

        internal void Pick(Color c)
        {
            SelectedColor = c;
            DropDown.Close();
            Raise();
        }

        private void UpdateImage()
        {
            var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            {
                g.DrawImage(Icons.IconFactory.Get(_iconName, 16), 0, 0);
                using (var b = new SolidBrush(_color.IsEmpty ? Color.White : _color))
                    g.FillRectangle(b, 1, 12, 14, 4);
                if (_color.IsEmpty)
                    using (var p = new Pen(Color.Gray)) g.DrawRectangle(p, 1, 12, 13, 3);
            }
            var old = Image;
            Image = bmp;
            if (old != null) old.Dispose();
        }

        private class PaletteControl : Control
        {
            private readonly ToolStripColorButton _owner;
            private readonly string _emptyText;
            private int _hover = -2;
            private const int Cell = 18;
            private const int TopOffset = 26;

            public PaletteControl(ToolStripColorButton owner, string emptyText)
            {
                _owner = owner;
                _emptyText = emptyText ?? "Automatisch";
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
                Size = new Size(8 * Cell + 8, TopOffset + 5 * Cell + 30);
                BackColor = Color.FromArgb(252, 252, 249);
            }

            private Rectangle CellRect(int i) { return new Rectangle(4 + (i % 8) * Cell, TopOffset + (i / 8) * Cell, Cell, Cell); }
            private Rectangle EmptyRect { get { return new Rectangle(4, 3, Width - 8, 20); } }
            private Rectangle MoreRect { get { return new Rectangle(4, Height - 25, Width - 8, 21); } }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                var t = ThemeManager.Current;
                DrawItemBack(g, EmptyRect, _hover == -1, t);
                TextRenderer.DrawText(g, _emptyText, Font, EmptyRect, Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                for (int i = 0; i < Palette.Length; i++)
                {
                    var r = CellRect(i);
                    if (_hover == i) DrawItemBack(g, r, true, t);
                    using (var b = new SolidBrush(Palette[i])) g.FillRectangle(b, r.X + 3, r.Y + 3, r.Width - 6, r.Height - 6);
                    using (var p = new Pen(Color.Gray)) g.DrawRectangle(p, r.X + 3, r.Y + 3, r.Width - 7, r.Height - 7);
                }
                DrawItemBack(g, MoreRect, _hover == 100, t);
                TextRenderer.DrawText(g, "Weitere Farben...", Font, MoreRect, Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            private static void DrawItemBack(Graphics g, Rectangle r, bool hover, OfficeTheme t)
            {
                if (!hover) return;
                using (var b = new SolidBrush(t.MenuHover)) g.FillRectangle(b, r);
                using (var p = new Pen(t.HoverBorder)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
            }

            private int Hit(Point p)
            {
                if (EmptyRect.Contains(p)) return -1;
                if (MoreRect.Contains(p)) return 100;
                for (int i = 0; i < Palette.Length; i++) if (CellRect(i).Contains(p)) return i;
                return -2;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                var h = Hit(e.Location);
                if (h != _hover) { _hover = h; Invalidate(); }
            }

            protected override void OnMouseLeave(EventArgs e) { _hover = -2; Invalidate(); }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                var h = Hit(e.Location);
                if (h == -1) _owner.Pick(Color.Empty);
                else if (h >= 0 && h < Palette.Length) _owner.Pick(Palette[h]);
                else if (h == 100)
                {
                    _owner.DropDown.Close();
                    using (var dlg = new ColorDialog { FullOpen = true, Color = _owner.SelectedColor.IsEmpty ? Color.Black : _owner.SelectedColor })
                        if (dlg.ShowDialog() == DialogResult.OK) _owner.Pick(dlg.Color);
                }
            }
        }
    }
}
