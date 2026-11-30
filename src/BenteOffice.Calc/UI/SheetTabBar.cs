using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using BenteOffice.Common.Theming;

namespace BenteOffice.Calc.UI
{
    public class TabEventArgs : EventArgs
    {
        public int Index;
        public Point Location;
    }

    /// <summary>Blattregister unten im Fenster (Tabelle1, Tabelle2 …) mit Navigationsschaltflächen.</summary>
    public class SheetTabBar : Control, IThemeable
    {
        private const int NavWidth = 15;
        private const int NavCount = 4;
        private readonly List<string> _names = new List<string>();
        private int _selected;
        private int _first;
        private readonly List<Rectangle> _tabRects = new List<Rectangle>();
        private int _hoverNav = -1;

        public event EventHandler SelectedIndexChanged;
        public event EventHandler<TabEventArgs> TabDoubleClick;
        public event EventHandler<TabEventArgs> TabRightClick;

        public SheetTabBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Height = 20;
            Font = new Font("Arial", 8.25f);
        }

        public void SetTabs(IEnumerable<string> names, int selected)
        {
            _names.Clear();
            _names.AddRange(names);
            _selected = Math.Max(0, Math.Min(_names.Count - 1, selected));
            if (_first > _selected) _first = _selected;
            if (_first >= _names.Count) _first = 0;
            Invalidate();
        }

        public int SelectedIndex
        {
            get { return _selected; }
            set
            {
                if (value < 0 || value >= _names.Count || value == _selected) return;
                _selected = value;
                EnsureVisible(value);
                Invalidate();
                var h = SelectedIndexChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        private void EnsureVisible(int index)
        {
            if (index < _first) _first = index;
            // grob: nach rechts scrollen, bis sichtbar
            using (var g = CreateGraphics())
            {
                while (_first < index)
                {
                    int x = NavWidth * NavCount + 6;
                    for (int i = _first; i <= index; i++) x += TabWidth(g, i) - 6;
                    if (x <= Width - 10) break;
                    _first++;
                }
            }
        }

        public void ApplyTheme(OfficeTheme theme) { Invalidate(); }

        private int TabWidth(Graphics g, int i)
        {
            using (var bold = new Font(Font, FontStyle.Bold))
                return TextRenderer.MeasureText(g, _names[i], bold).Width + 22;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var t = ThemeManager.Current;
            var g = e.Graphics;
            using (var br = new LinearGradientBrush(ClientRectangle, t.ToolMiddle, t.ToolBegin, 90f)) g.FillRectangle(br, ClientRectangle);
            using (var p = new Pen(t.ToolBorder)) g.DrawLine(p, 0, 0, Width, 0);

            // Navigationsknöpfe
            for (int i = 0; i < NavCount; i++)
            {
                var r = new Rectangle(2 + i * NavWidth, 3, NavWidth - 1, Height - 6);
                if (_hoverNav == i)
                {
                    using (var br = new LinearGradientBrush(r, t.HoverBegin, t.HoverEnd, 90f)) g.FillRectangle(br, r);
                    using (var p = new Pen(t.HoverBorder)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
                }
                DrawNavArrow(g, r, i, t.IsDark && _hoverNav != i ? Color.White : Color.Black);
            }

            _tabRects.Clear();
            for (int i = 0; i < _names.Count; i++) _tabRects.Add(Rectangle.Empty);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int x = 2 + NavCount * NavWidth + 6;
            // inaktive zuerst, aktive zuletzt (liegt oben)
            var positions = new Dictionary<int, int>();
            for (int i = _first; i < _names.Count; i++)
            {
                int w = TabWidth(g, i);
                positions[i] = x;
                _tabRects[i] = new Rectangle(x, 0, w, Height - 1);
                x += w - 8;
                if (x > Width) break;
            }
            for (int i = _names.Count - 1; i >= _first; i--)
                if (i != _selected && positions.ContainsKey(i)) DrawTab(g, i, _tabRects[i], false, t);
            if (positions.ContainsKey(_selected)) DrawTab(g, _selected, _tabRects[_selected], true, t);
        }

        private void DrawTab(Graphics g, int i, Rectangle r, bool active, OfficeTheme t)
        {
            var pts = new[]
            {
                new Point(r.Left, r.Top), new Point(r.Right, r.Top),
                new Point(r.Right - 7, r.Bottom), new Point(r.Left + 7, r.Bottom)
            };
            using (var br = new SolidBrush(active ? Color.White : Color.FromArgb(t.IsDark ? 200 : 255, Blend(t.ToolBegin, Color.White))))
                g.FillPolygon(br, pts);
            using (var p = new Pen(t.ToolBorder))
            {
                g.DrawLine(p, pts[1], pts[2]);
                g.DrawLine(p, pts[2], pts[3]);
                g.DrawLine(p, pts[3], pts[0]);
                if (!active) g.DrawLine(p, pts[0], pts[1]);
            }
            using (var f = new Font(Font, active ? FontStyle.Bold : FontStyle.Regular))
                TextRenderer.DrawText(g, _names[i], f, r, Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        private static Color Blend(Color a, Color b)
        {
            return Color.FromArgb((a.R * 2 + b.R) / 3, (a.G * 2 + b.G) / 3, (a.B * 2 + b.B) / 3);
        }

        private static void DrawNavArrow(Graphics g, Rectangle r, int i, Color c)
        {
            int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            using (var br = new SolidBrush(c))
            {
                bool left = i < 2;
                var tri = left
                    ? new[] { new Point(cx - 2, cy), new Point(cx + 2, cy - 4), new Point(cx + 2, cy + 4) }
                    : new[] { new Point(cx + 2, cy), new Point(cx - 2, cy - 4), new Point(cx - 2, cy + 4) };
                g.FillPolygon(br, tri);
                if (i == 0) g.FillRectangle(br, cx - 4, cy - 4, 1, 9);
                if (i == 3) g.FillRectangle(br, cx + 3, cy - 4, 1, 9);
            }
        }

        private int HitTab(Point p)
        {
            if (_selected < _tabRects.Count && _tabRects[_selected].Contains(p)) return _selected;
            for (int i = 0; i < _tabRects.Count; i++) if (_tabRects[i].Contains(p)) return i;
            return -1;
        }

        private int HitNav(Point p)
        {
            if (p.X < 2 || p.X >= 2 + NavCount * NavWidth) return -1;
            return (p.X - 2) / NavWidth;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitNav(e.Location);
            if (h != _hoverNav) { _hoverNav = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverNav = -1; Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int nav = HitNav(e.Location);
            if (nav >= 0 && e.Button == MouseButtons.Left)
            {
                if (nav == 0) _first = 0;
                else if (nav == 1) _first = Math.Max(0, _first - 1);
                else if (nav == 2) _first = Math.Min(Math.Max(0, _names.Count - 1), _first + 1);
                else _first = Math.Max(0, _names.Count - 1);
                Invalidate();
                return;
            }
            int i = HitTab(e.Location);
            if (i < 0) return;
            SelectedIndex = i;
            if (e.Button == MouseButtons.Right)
            {
                var h = TabRightClick;
                if (h != null) h(this, new TabEventArgs { Index = i, Location = e.Location });
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int i = HitTab(e.Location);
            if (i < 0) return;
            var h = TabDoubleClick;
            if (h != null) h(this, new TabEventArgs { Index = i, Location = e.Location });
        }
    }
}
