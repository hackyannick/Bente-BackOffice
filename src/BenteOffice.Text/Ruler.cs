using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using BenteOffice.Common.Theming;

namespace BenteOffice.Text
{
    /// <summary>
    /// Horizontales Lineal mit Zentimeter-Skala, Seitenrändern und verschiebbaren Einzugsmarken
    /// (Erstzeileneinzug, hängender Einzug, linker und rechter Einzug).
    /// </summary>
    public class Ruler : Control
    {
        private readonly PageView _view;
        private enum Marker { None, FirstLine, Hanging, LeftBox, Right }
        private Marker _drag = Marker.None;
        private int _dragX;

        public Ruler(PageView view)
        {
            _view = view;
            Height = 22;
            Dock = DockStyle.Top;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            _view.PageLayoutChanged += (s, e) => Invalidate();
            _view.Editor.SelectionChanged += (s, e) => Invalidate();
        }

        private RichTextBoxEx Ed { get { return _view.Editor; } }
        private float Z { get { return _view.Zoom; } }

        private int PageLeft { get { return _view.Left + _view.Page.Left; } }
        private int Origin { get { return PageLeft + _view.MarginLeftPx; } }
        private int TextRight { get { return PageLeft + _view.PageWidthPx - _view.MarginRightPx; } }

        private int FirstLineX { get { return Origin + (int)(Ed.SelectionIndent * Z); } }
        private int LeftX { get { return Origin + (int)((Ed.SelectionIndent + Ed.SelectionHangingIndent) * Z); } }
        private int RightX { get { return TextRight - (int)(Ed.SelectionRightIndent * Z); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var t = ThemeManager.Current;
            var g = e.Graphics;
            using (var b = new LinearGradientBrush(ClientRectangle, t.MenuBarEnd, t.MenuBarBegin, 90f))
                g.FillRectangle(b, ClientRectangle);

            int top = 4, h = Height - 8;
            var full = new Rectangle(PageLeft, top, _view.PageWidthPx, h);
            using (var b = new SolidBrush(t.IsDark ? Color.FromArgb(150, 150, 150) : t.AccentLight)) g.FillRectangle(b, full);
            var text = new Rectangle(Origin, top, Math.Max(0, TextRight - Origin), h);
            g.FillRectangle(Brushes.White, text);
            using (var p = new Pen(t.Border)) g.DrawRectangle(p, full);

            float cm = _view.Dpi / 2.54f * Z;
            if (cm < 2) return;
            using (var p = new Pen(Color.FromArgb(60, 60, 60)))
            using (var f = new Font("Tahoma", 6.75f))
            {
                // vom linken Rand aus in beide Richtungen
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    for (int i = dir == 1 ? 0 : 1; ; i++)
                    {
                        for (int q = 0; q < 4; q++)
                        {
                            float x = Origin + dir * (i * cm + q * cm / 4f);
                            if (x < full.Left || x > full.Right) goto nextDir;
                            if (q == 0)
                            {
                                if (i == 0) continue;
                                var s = i.ToString();
                                var sz = TextRenderer.MeasureText(s, f);
                                TextRenderer.DrawText(g, s, f, new Point((int)x - sz.Width / 2 + 1, top + (h - sz.Height) / 2), Color.FromArgb(40, 40, 40));
                            }
                            else if (q == 2) g.DrawLine(p, x, top + h / 2 - 2, x, top + h / 2 + 2);
                            else g.DrawLine(p, x, top + h / 2, x, top + h / 2 + 1);
                        }
                    }
                    nextDir:;
                }
            }

            // Einzugsmarken
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var fill = new SolidBrush(Color.FromArgb(235, 235, 235)))
            using (var p = new Pen(Color.FromArgb(70, 70, 70)))
            {
                int fx = FirstLineX;
                var down = new[] { new Point(fx - 4, 0), new Point(fx + 4, 0), new Point(fx + 4, 3), new Point(fx, 7), new Point(fx - 4, 3) };
                g.FillPolygon(fill, down); g.DrawPolygon(p, down);

                int lx = LeftX;
                var up = new[] { new Point(lx, Height - 9), new Point(lx + 4, Height - 5), new Point(lx + 4, Height - 4), new Point(lx - 4, Height - 4), new Point(lx - 4, Height - 5) };
                g.FillPolygon(fill, up); g.DrawPolygon(p, up);
                g.FillRectangle(fill, lx - 4, Height - 4, 8, 4); g.DrawRectangle(p, lx - 4, Height - 4, 8, 3);

                int rx = RightX;
                var rup = new[] { new Point(rx, Height - 9), new Point(rx + 4, Height - 5), new Point(rx + 4, Height - 1), new Point(rx - 4, Height - 1), new Point(rx - 4, Height - 5) };
                g.FillPolygon(fill, rup); g.DrawPolygon(p, rup);
            }
        }

        private Marker Hit(Point pt)
        {
            if (Math.Abs(pt.X - FirstLineX) <= 5 && pt.Y <= 8) return Marker.FirstLine;
            if (Math.Abs(pt.X - LeftX) <= 5 && pt.Y >= Height - 5) return Marker.LeftBox;
            if (Math.Abs(pt.X - LeftX) <= 5 && pt.Y >= Height - 10) return Marker.Hanging;
            if (Math.Abs(pt.X - RightX) <= 5 && pt.Y >= Height - 10) return Marker.Right;
            return Marker.None;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _drag = Hit(e.Location);
            _dragX = e.X;
            if (_drag != Marker.None) Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_drag == Marker.None)
            {
                Cursor = Hit(e.Location) != Marker.None ? Cursors.SizeWE : Cursors.Default;
                return;
            }
            int textWidth = (int)((TextRight - Origin) / Z);
            int pos = (int)Math.Round((e.X - Origin) / Z);
            pos = Math.Max(0, Math.Min(textWidth - 20, pos));
            switch (_drag)
            {
                case Marker.FirstLine:
                    {
                        int left = Ed.SelectionIndent + Ed.SelectionHangingIndent;
                        Ed.SelectionIndent = pos;
                        Ed.SelectionHangingIndent = left - pos;
                        break;
                    }
                case Marker.Hanging:
                    Ed.SelectionHangingIndent = pos - Ed.SelectionIndent;
                    break;
                case Marker.LeftBox:
                    {
                        int delta = pos - (Ed.SelectionIndent + Ed.SelectionHangingIndent);
                        int newIndent = Math.Max(0, Ed.SelectionIndent + delta);
                        int hanging = Ed.SelectionHangingIndent;
                        Ed.SelectionIndent = newIndent;
                        Ed.SelectionHangingIndent = hanging;
                        break;
                    }
                case Marker.Right:
                    {
                        int fromRight = (int)Math.Round((TextRight - e.X) / Z);
                        Ed.SelectionRightIndent = Math.Max(0, Math.Min(textWidth - 40, fromRight));
                        break;
                    }
            }
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_drag != Marker.None)
            {
                _drag = Marker.None;
                Capture = false;
                Ed.Focus();
            }
        }
    }
}
