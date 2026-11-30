using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using BenteOffice.Common.Theming;

namespace BenteOffice.Common.Controls
{
    public class NavigationPage
    {
        public NavigationPage(string title, string iconName, Control content)
        {
            Title = title;
            IconName = iconName;
            Content = content;
        }

        public string Title { get; set; }
        public string IconName { get; set; }
        public Control Content { get; private set; }
        public object Tag { get; set; }
    }

    /// <summary>
    /// Navigationsbereich wie im Mail-Programm von Office 2003: oben die Überschrift,
    /// darunter der Inhalt der aktiven Seite, unten große Umschaltflächen und eine Symbolleiste.
    /// </summary>
    public class NavigationPane : Control, IThemeable
    {
        private const int ButtonHeight = 32;
        private const int GripHeight = 7;
        private const int StripHeight = 30;

        private readonly PaneHeader _header;
        private readonly Panel _content;
        private readonly List<NavigationPage> _pages = new List<NavigationPage>();
        private NavigationPage _selected;
        private int _visibleButtons = int.MaxValue;
        private int _hoverIndex = -1;
        private bool _hoverSmall;
        private bool _draggingGrip;
        private readonly ToolTip _tip = new ToolTip();

        public event EventHandler SelectedPageChanged;

        public NavigationPane()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            _header = new PaneHeader { Dock = DockStyle.None, Height = 26, HeaderFontSize = 15f };
            _content = new Panel { BackColor = SystemColors.Window };
            Controls.Add(_header);
            Controls.Add(_content);
        }

        public IList<NavigationPage> Pages { get { return _pages.AsReadOnly(); } }

        public NavigationPage SelectedPage
        {
            get { return _selected; }
            set
            {
                if (value == _selected || value == null) return;
                _selected = value;
                _content.SuspendLayout();
                _content.Controls.Clear();
                value.Content.Dock = DockStyle.Fill;
                _content.Controls.Add(value.Content);
                _content.ResumeLayout();
                _header.Text = value.Title;
                Invalidate();
                var h = SelectedPageChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        public NavigationPage AddPage(string title, string iconName, Control content)
        {
            var p = new NavigationPage(title, iconName, content);
            _pages.Add(p);
            if (_selected == null) SelectedPage = p;
            PerformLayout();
            Invalidate();
            return p;
        }

        public int VisibleButtons
        {
            get
            {
                int maxButtons = Height <= 0 ? _pages.Count : Math.Max(0, (Height - _header.Height - 80 - StripHeight - GripHeight) / ButtonHeight);
                return Math.Max(0, Math.Min(Math.Min(_visibleButtons, _pages.Count), maxButtons));
            }
            set { _visibleButtons = Math.Max(0, value); PerformLayout(); Invalidate(); }
        }

        private int ButtonsTop { get { return Height - StripHeight - VisibleButtons * ButtonHeight; } }
        private int GripTop { get { return ButtonsTop - GripHeight; } }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            _header.SetBounds(0, 0, Width, _header.Height);
            _content.SetBounds(1, _header.Height, Math.Max(0, Width - 2), Math.Max(0, GripTop - _header.Height));
        }

        public void ApplyTheme(OfficeTheme theme)
        {
            BackColor = theme.PanelBack;
            Invalidate();
        }

        private Rectangle ButtonRect(int i) { return new Rectangle(0, ButtonsTop + i * ButtonHeight, Width, ButtonHeight); }

        private List<int> SmallIndices()
        {
            var list = new List<int>();
            for (int i = VisibleButtons; i < _pages.Count; i++) list.Add(i);
            return list;
        }

        private Rectangle SmallRect(int slot)
        {
            int w = 24;
            int x = Width - 18 - (SmallIndices().Count - slot) * (w + 2);
            return new Rectangle(x, Height - StripHeight + 3, w, StripHeight - 6);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var t = ThemeManager.Current;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;

            // Rahmen um Inhalt
            using (var p = new Pen(t.Border))
                g.DrawRectangle(p, 0, _header.Height, Width - 1, Math.Max(0, GripTop - _header.Height));

            // Griff
            var grip = new Rectangle(0, GripTop, Width, GripHeight);
            if (grip.Height > 0)
            {
                using (var br = new LinearGradientBrush(grip, t.HeaderBegin, t.HeaderEnd, 90f)) g.FillRectangle(br, grip);
                using (var dark = new SolidBrush(t.GripDark))
                using (var light = new SolidBrush(t.GripLight))
                    for (int i = -4; i <= 4; i++)
                    {
                        int cx = Width / 2 + i * 4, cy = grip.Y + 2;
                        g.FillRectangle(light, cx + 1, cy + 1, 2, 2);
                        g.FillRectangle(dark, cx, cy, 2, 2);
                    }
            }

            using (var bold = new Font(Font.FontFamily, 9f, FontStyle.Bold))
            {
                for (int i = 0; i < VisibleButtons; i++)
                {
                    var r = ButtonRect(i);
                    var page = _pages[i];
                    PaintButtonBack(g, r, page == _selected, !_hoverSmall && _hoverIndex == i, t);
                    var img = Icons.IconFactory.Get(page.IconName, 24);
                    g.DrawImage(img, 6, r.Y + 4, 24, 24);
                    var col = (page == _selected || (!_hoverSmall && _hoverIndex == i)) ? Color.Black : t.ToolText;
                    TextRenderer.DrawText(g, page.Title, bold, new Rectangle(36, r.Y, Width - 40, r.Height), col, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                    using (var p = new Pen(t.ToolBorder)) g.DrawLine(p, 0, r.Y, Width, r.Y);
                }
            }

            // Untere Leiste
            var strip = new Rectangle(0, Height - StripHeight, Width, StripHeight);
            using (var br = new LinearGradientBrush(strip, t.ToolBegin, t.ToolEnd, 90f)) g.FillRectangle(br, strip);
            using (var p = new Pen(t.ToolBorder)) g.DrawLine(p, 0, strip.Y, Width, strip.Y);
            var small = SmallIndices();
            for (int s = 0; s < small.Count; s++)
            {
                var r = SmallRect(s);
                var page = _pages[small[s]];
                bool sel = page == _selected, hov = _hoverSmall && _hoverIndex == small[s];
                if (sel || hov) PaintButtonBack(g, r, sel, hov, t);
                g.DrawImage(Icons.IconFactory.Get(page.IconName, 16), r.X + (r.Width - 16) / 2, r.Y + (r.Height - 16) / 2, 16, 16);
            }
            // Pfeil für Konfiguration
            using (var b = new SolidBrush(t.IsDark ? Color.White : Color.Black))
            {
                int ax = Width - 11, ay = strip.Y + StripHeight / 2;
                g.FillPolygon(b, new[] { new Point(ax - 3, ay - 1), new Point(ax + 4, ay - 1), new Point(ax, ay + 3) });
            }
            using (var p = new Pen(t.Border)) g.DrawRectangle(p, 0, GripTop, Width - 1, Height - GripTop - 1);
        }

        private static void PaintButtonBack(Graphics g, Rectangle r, bool selected, bool hover, OfficeTheme t)
        {
            Color a, b;
            if (selected && hover) { a = t.PressedBegin; b = t.PressedEnd; }
            else if (selected) { a = t.CheckedBegin; b = t.CheckedEnd; }
            else if (hover) { a = t.HoverBegin; b = t.HoverEnd; }
            else { a = t.ToolBegin; b = t.ToolEnd; }
            using (var br = new LinearGradientBrush(r, a, b, 90f)) g.FillRectangle(br, r);
        }

        private void HitTest(Point pt, out int index, out bool small)
        {
            index = -1; small = false;
            for (int i = 0; i < VisibleButtons; i++)
                if (ButtonRect(i).Contains(pt)) { index = i; return; }
            var list = SmallIndices();
            for (int s = 0; s < list.Count; s++)
                if (SmallRect(s).Contains(pt)) { index = list[s]; small = true; return; }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_draggingGrip)
            {
                int avail = Height - StripHeight - e.Y;
                int n = (int)Math.Round(avail / (double)ButtonHeight);
                n = Math.Max(0, Math.Min(_pages.Count, n));
                if (n != VisibleButtons) { _visibleButtons = n; PerformLayout(); Invalidate(); }
                return;
            }
            Cursor = new Rectangle(0, GripTop, Width, GripHeight).Contains(e.Location) ? Cursors.SizeNS : Cursors.Default;
            int idx; bool sm;
            HitTest(e.Location, out idx, out sm);
            if (idx != _hoverIndex || sm != _hoverSmall)
            {
                _hoverIndex = idx; _hoverSmall = sm;
                if (sm && idx >= 0) _tip.SetToolTip(this, _pages[idx].Title); else _tip.SetToolTip(this, null);
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverIndex = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && new Rectangle(0, GripTop, Width, GripHeight).Contains(e.Location))
            {
                _draggingGrip = true;
                Capture = true;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_draggingGrip) { _draggingGrip = false; Capture = false; return; }
            if (e.Button != MouseButtons.Left) return;
            int idx; bool sm;
            HitTest(e.Location, out idx, out sm);
            if (idx >= 0) SelectedPage = _pages[idx];
            else if (e.Y > Height - StripHeight && e.X > Width - 18) ShowConfigMenu(e.Location);
        }

        private void ShowConfigMenu(Point pt)
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Mehr Schaltflächen anzeigen", null, (s, a) => VisibleButtons = VisibleButtons + 1);
            menu.Items.Add("Weniger Schaltflächen anzeigen", null, (s, a) => VisibleButtons = Math.Max(0, VisibleButtons - 1));
            menu.Show(this, pt);
        }
    }
}
