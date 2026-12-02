using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using BenteOffice.Common.Icons;
using BenteOffice.Common.Theming;
using BenteOffice.Presentation.Model;
using BenteOffice.Presentation.Rendering;

namespace BenteOffice.Presentation.UI
{
    /// <summary>
    /// Folienminiaturen: senkrechte Liste (Registerkarte "Folien") oder Raster (Foliensortierung).
    /// Unterstützt Mehrfachauswahl und Umsortieren per Ziehen.
    /// </summary>
    public class SlideListView : ScrollableControl, IThemeable
    {
        private sealed class Thumb
        {
            public int Version;
            public string Design;
            public Size Size;
            public Bitmap Bitmap;
        }

        private readonly ConditionalWeakTable<Slide, Thumb> _thumbs = new ConditionalWeakTable<Slide, Thumb>();
        private PresentationDocument _doc;
        private readonly SortedSet<int> _selected = new SortedSet<int>();
        private int _current;
        private int _anchor;
        private bool _grid;
        private float _gridZoom = 1f;

        private bool _mouseDown;
        private Point _downPos;
        private bool _dragging;
        private int _dropIndex = -1;
        private readonly Timer _scrollTimer = new Timer { Interval = 60 };
        private int _scrollDir;

        public SlideListView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.UserPaint | ControlStyles.Selectable, true);
            TabStop = true;
            AutoScroll = true;
            BackColor = Color.White;
            _scrollTimer.Tick += (s, e) =>
            {
                if (!_dragging || _scrollDir == 0) { _scrollTimer.Stop(); return; }
                var p = AutoScrollPosition;
                AutoScrollPosition = new Point(-p.X, Math.Max(0, -p.Y + _scrollDir * 24));
                UpdateDrop(PointToClient(Cursor.Position));
                Invalidate();
            };
        }

        public event EventHandler CurrentChanged;
        public event EventHandler SelectionChanged;
        /// <summary>Markierte Folien sollen an die Einfügeposition verschoben werden.</summary>
        public event Action<IList<int>, int> MoveRequested;
        public event EventHandler DeleteRequested;
        public event EventHandler NewSlideRequested;
        public event EventHandler ItemActivated;

        /// <summary>Raster-Darstellung (Foliensortierung) statt senkrechter Liste.</summary>
        public bool GridMode
        {
            get { return _grid; }
            set { _grid = value; UpdateLayout(); }
        }

        /// <summary>Größe der Miniaturen in der Foliensortierung (1 = Standard).</summary>
        public float GridZoom
        {
            get { return _gridZoom; }
            set { _gridZoom = Math.Max(0.4f, Math.Min(3f, value)); UpdateLayout(); }
        }

        public PresentationDocument Document
        {
            get { return _doc; }
            set
            {
                _doc = value;
                _selected.Clear();
                _current = 0;
                if (_doc != null && _doc.Slides.Count > 0) _selected.Add(0);
                UpdateLayout();
            }
        }

        public int CurrentIndex
        {
            get { return _current; }
        }

        public IList<int> SelectedIndices
        {
            get
            {
                var list = _selected.Where(i => _doc != null && i < _doc.Slides.Count).ToList();
                if (list.Count == 0 && _doc != null && _doc.Slides.Count > 0) list.Add(Math.Min(_current, _doc.Slides.Count - 1));
                return list;
            }
        }

        /// <summary>Setzt die aktuelle Folie (und markiert nur sie).</summary>
        public void SetCurrent(int index, bool raise = false)
        {
            if (_doc == null) return;
            index = Math.Max(0, Math.Min(_doc.Slides.Count - 1, index));
            _current = _anchor = index;
            _selected.Clear();
            if (index >= 0) _selected.Add(index);
            EnsureVisible(index);
            Invalidate();
            if (raise) { RaiseCurrent(); RaiseSelection(); }
        }

        public void SetSelection(IEnumerable<int> indices, int current)
        {
            _selected.Clear();
            foreach (var i in indices) if (_doc != null && i >= 0 && i < _doc.Slides.Count) _selected.Add(i);
            _current = Math.Max(0, Math.Min(_doc == null ? 0 : _doc.Slides.Count - 1, current));
            if (_selected.Count == 0) _selected.Add(_current);
            EnsureVisible(_current);
            Invalidate();
        }

        public void RefreshAll()
        {
            UpdateLayout();
        }

        public void ApplyTheme(OfficeTheme theme)
        {
            BackColor = _grid ? Color.FromArgb(255, 255, 255) : Color.White;
            Invalidate();
        }

        private void RaiseCurrent() { var h = CurrentChanged; if (h != null) h(this, EventArgs.Empty); }
        private void RaiseSelection() { var h = SelectionChanged; if (h != null) h(this, EventArgs.Empty); }

        // ------------------------------------------------------------------
        // Anordnung
        // ------------------------------------------------------------------

        private int Count { get { return _doc == null ? 0 : _doc.Slides.Count; } }

        private float Aspect { get { return _doc == null ? 0.75f : _doc.Height / _doc.Width; } }

        private Size ThumbSize
        {
            get
            {
                if (_grid)
                {
                    int w = (int)(160 * _gridZoom);
                    return new Size(w, Math.Max(1, (int)(w * Aspect)));
                }
                int tw = Math.Max(40, ClientSize.Width - 34 - 10);
                return new Size(tw, Math.Max(1, (int)(tw * Aspect)));
            }
        }

        private int Columns
        {
            get
            {
                if (!_grid) return 1;
                int cell = ThumbSize.Width + 40;
                return Math.Max(1, (ClientSize.Width - 20) / cell);
            }
        }

        private Size CellSize
        {
            get
            {
                var t = ThumbSize;
                return _grid ? new Size(t.Width + 40, t.Height + 40) : new Size(ClientSize.Width, t.Height + 16);
            }
        }

        /// <summary>Rechteck der Miniatur (ohne Bildlauf-Versatz).</summary>
        private Rectangle ThumbRect(int i)
        {
            var t = ThumbSize;
            var c = CellSize;
            if (_grid)
            {
                int cols = Columns;
                int x0 = Math.Max(10, (ClientSize.Width - cols * c.Width) / 2);
                return new Rectangle(x0 + (i % cols) * c.Width + 20, 14 + (i / cols) * c.Height + 6, t.Width, t.Height);
            }
            return new Rectangle(30, 8 + i * c.Height, t.Width, t.Height);
        }

        private void UpdateLayout()
        {
            if (_doc == null) { AutoScrollMinSize = Size.Empty; Invalidate(); return; }
            var c = CellSize;
            int rows = (Count + Columns - 1) / Columns;
            AutoScrollMinSize = new Size(0, rows * c.Height + 20);
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateLayout();
        }

        public void EnsureVisible(int i)
        {
            if (_doc == null || i < 0 || i >= Count) return;
            var r = ThumbRect(i);
            r.Inflate(0, 10);
            int top = -AutoScrollPosition.Y;
            if (r.Top < top) AutoScrollPosition = new Point(0, r.Top);
            else if (r.Bottom > top + ClientSize.Height) AutoScrollPosition = new Point(0, r.Bottom - ClientSize.Height);
        }

        private int HitIndex(Point client)
        {
            var p = new Point(client.X - AutoScrollPosition.X, client.Y - AutoScrollPosition.Y);
            for (int i = 0; i < Count; i++)
            {
                var r = ThumbRect(i);
                r.Inflate(_grid ? 18 : 30, 8);
                if (r.Contains(p)) return i;
            }
            return -1;
        }

        /// <summary>Einfügeposition (0..Count) für eine Mausposition beim Ziehen.</summary>
        private int DropIndexAt(Point client)
        {
            var p = new Point(client.X - AutoScrollPosition.X, client.Y - AutoScrollPosition.Y);
            if (Count == 0) return 0;
            if (!_grid)
            {
                for (int i = 0; i < Count; i++)
                {
                    var r = ThumbRect(i);
                    if (p.Y < r.Top + r.Height / 2) return i;
                }
                return Count;
            }
            int best = Count; double bestD = double.MaxValue;
            for (int i = 0; i <= Count; i++)
            {
                Point anchor;
                if (i < Count) { var r = ThumbRect(i); anchor = new Point(r.Left - 10, r.Top + r.Height / 2); }
                else { var r = ThumbRect(Count - 1); anchor = new Point(r.Right + 10, r.Top + r.Height / 2); }
                double d = Math.Pow(anchor.X - p.X, 2) + Math.Pow((anchor.Y - p.Y) * 1.6, 2);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        // ------------------------------------------------------------------
        // Zeichnen
        // ------------------------------------------------------------------

        private Bitmap GetThumb(Slide s, Size size)
        {
            Thumb t;
            if (_thumbs.TryGetValue(s, out t) && t.Version == s.Version && t.Size == size && t.Design == s.DesignKey && t.Bitmap != null)
                return t.Bitmap;
            if (t != null && t.Bitmap != null) t.Bitmap.Dispose();
            if (t == null) { t = new Thumb(); _thumbs.Add(s, t); }
            t.Bitmap = SlideRenderer.RenderBitmap(_doc, s, size.Width, size.Height);
            t.Version = s.Version;
            t.Size = size;
            t.Design = s.DesignKey;
            return t.Bitmap;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            if (_doc == null) return;
            var theme = ThemeManager.Current;
            g.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
            var clip = new Rectangle(-AutoScrollPosition.X, -AutoScrollPosition.Y, ClientSize.Width, ClientSize.Height);
            using (var numFont = new Font("Tahoma", 8.25f))
            {
                for (int i = 0; i < Count; i++)
                {
                    var r = ThumbRect(i);
                    var cell = Rectangle.Inflate(r, 14, 12);
                    if (!cell.IntersectsWith(clip)) continue;
                    var slide = _doc.Slides[i];
                    bool sel = _selected.Contains(i);
                    bool focused = Focused || _grid;
                    if (sel)
                    {
                        var hr = Rectangle.Inflate(r, 4, 4);
                        using (var p = new Pen(focused ? theme.Accent : theme.AccentLight, 3f)) g.DrawRectangle(p, hr);
                    }
                    using (var shadow = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(shadow, r.X + 2, r.Y + 2, r.Width, r.Height);
                    g.DrawImageUnscaled(GetThumb(slide, r.Size), r.X, r.Y);
                    using (var p = new Pen(Color.FromArgb(120, 120, 120))) g.DrawRectangle(p, r.X - 1, r.Y - 1, r.Width + 1, r.Height + 1);

                    if (_grid)
                    {
                        TextRenderer.DrawText(g, (i + 1).ToString(), numFont, new Rectangle(r.Right - 40, r.Bottom + 4, 40, 16), Color.Black, TextFormatFlags.Right);
                        if (slide.Transition != TransitionKind.None)
                            g.DrawImage(IconFactory.Get("transition"), r.X, r.Bottom + 4, 16, 16);
                        if (slide.AdvanceAfter > 0)
                            TextRenderer.DrawText(g, TimeSpan.FromSeconds(slide.AdvanceAfter).ToString(@"mm\:ss"), numFont, new Rectangle(r.X + 20, r.Bottom + 4, 60, 16), Color.Black, TextFormatFlags.Left);
                    }
                    else
                    {
                        TextRenderer.DrawText(g, (i + 1).ToString(), numFont, new Rectangle(2, r.Y, 22, 16), Color.Black, TextFormatFlags.Right);
                        if (slide.Transition != TransitionKind.None)
                            g.DrawImage(IconFactory.Get("transition"), 8, r.Y + 18, 14, 14);
                    }
                    if (i == _current && Focused && _selected.Count > 1)
                        using (var p = new Pen(Color.Black) { DashStyle = DashStyle.Dot }) g.DrawRectangle(p, Rectangle.Inflate(r, 6, 6));
                }

                if (_dragging && _dropIndex >= 0)
                {
                    using (var p = new Pen(Color.Black, 2f))
                    {
                        if (!_grid)
                        {
                            int y = _dropIndex < Count ? ThumbRect(_dropIndex).Top - 6 : ThumbRect(Count - 1).Bottom + 6;
                            g.DrawLine(p, 20, y, ClientSize.Width - 6, y);
                            g.FillPolygon(Brushes.Black, new[] { new Point(16, y - 4), new Point(22, y), new Point(16, y + 4) });
                        }
                        else
                        {
                            Rectangle rr = _dropIndex < Count ? ThumbRect(_dropIndex) : ThumbRect(Count - 1);
                            int x = _dropIndex < Count ? rr.Left - 12 : rr.Right + 12;
                            g.DrawLine(p, x, rr.Top - 4, x, rr.Bottom + 4);
                        }
                    }
                }
            }
        }

        // ------------------------------------------------------------------
        // Maus und Tastatur
        // ------------------------------------------------------------------

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            int i = HitIndex(e.Location);
            if (i < 0) return;
            if (e.Button == MouseButtons.Right)
            {
                if (!_selected.Contains(i)) { _selected.Clear(); _selected.Add(i); }
                bool changed = _current != i;
                _current = i;
                Invalidate();
                if (changed) RaiseCurrent();
                RaiseSelection();
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            var mods = ModifierKeys;
            if ((mods & Keys.Shift) != 0)
            {
                _selected.Clear();
                for (int k = Math.Min(_anchor, i); k <= Math.Max(_anchor, i); k++) _selected.Add(k);
            }
            else if ((mods & Keys.Control) != 0)
            {
                if (_selected.Contains(i) && _selected.Count > 1) _selected.Remove(i); else _selected.Add(i);
                _anchor = i;
            }
            else if (!_selected.Contains(i))
            {
                _selected.Clear();
                _selected.Add(i);
                _anchor = i;
            }
            bool cur = _current != i;
            _current = i;
            _mouseDown = true;
            _downPos = e.Location;
            Invalidate();
            if (cur) RaiseCurrent();
            RaiseSelection();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_mouseDown) return;
            if (!_dragging && Math.Abs(e.X - _downPos.X) + Math.Abs(e.Y - _downPos.Y) > 5)
            {
                _dragging = true;
                Capture = true;
            }
            if (_dragging)
            {
                UpdateDrop(e.Location);
                _scrollDir = e.Y < 16 ? -1 : e.Y > ClientSize.Height - 16 ? 1 : 0;
                if (_scrollDir != 0 && !_scrollTimer.Enabled) _scrollTimer.Start();
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        private void UpdateDrop(Point p)
        {
            _dropIndex = DropIndexAt(p);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool wasDragging = _dragging;
            _mouseDown = false;
            _dragging = false;
            _scrollTimer.Stop();
            Capture = false;
            if (wasDragging && _dropIndex >= 0)
            {
                var sel = SelectedIndices;
                int drop = _dropIndex;
                _dropIndex = -1;
                Invalidate();
                // Verschieben nur, wenn sich die Reihenfolge tatsächlich ändert
                bool noop = sel.Count > 0 && sel.Last() - sel.First() == sel.Count - 1 && drop >= sel.First() && drop <= sel.Last() + 1;
                if (!noop)
                {
                    var h = MoveRequested; if (h != null) h(sel, drop);
                }
                return;
            }
            if (e.Button == MouseButtons.Left && (ModifierKeys & (Keys.Control | Keys.Shift)) == 0)
            {
                int i = HitIndex(e.Location);
                if (i >= 0 && _selected.Count > 1)
                {
                    _selected.Clear();
                    _selected.Add(i);
                    Invalidate();
                    RaiseSelection();
                }
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (HitIndex(e.Location) >= 0) { var h = ItemActivated; if (h != null) h(this, EventArgs.Empty); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Invalidate();
        }

        protected override void OnScroll(ScrollEventArgs se)
        {
            base.OnScroll(se);
            Invalidate();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up: case Keys.Down: case Keys.Left: case Keys.Right: case Keys.Home: case Keys.End:
                case Keys.PageUp: case Keys.PageDown: case Keys.Enter:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_doc == null || Count == 0) return;
            int cols = Columns;
            int target = _current;
            switch (e.KeyCode)
            {
                case Keys.Up: target = _current - cols; break;
                case Keys.Down: target = _current + cols; break;
                case Keys.Left: target = _current - 1; break;
                case Keys.Right: target = _current + 1; break;
                case Keys.Home: target = 0; break;
                case Keys.End: target = Count - 1; break;
                case Keys.PageUp: target = _current - Math.Max(1, ClientSize.Height / CellSize.Height) * cols; break;
                case Keys.PageDown: target = _current + Math.Max(1, ClientSize.Height / CellSize.Height) * cols; break;
                case Keys.Delete:
                    { var h = DeleteRequested; if (h != null) h(this, EventArgs.Empty); }
                    e.Handled = true;
                    return;
                case Keys.Enter:
                    if (_grid) { var h = ItemActivated; if (h != null) h(this, EventArgs.Empty); }
                    else { var h = NewSlideRequested; if (h != null) h(this, EventArgs.Empty); }
                    e.Handled = true;
                    return;
                case Keys.A:
                    if (e.Control)
                    {
                        _selected.Clear();
                        for (int k = 0; k < Count; k++) _selected.Add(k);
                        Invalidate();
                        RaiseSelection();
                        e.Handled = true;
                    }
                    return;
                default:
                    return;
            }
            target = Math.Max(0, Math.Min(Count - 1, target));
            if (e.Shift)
            {
                _selected.Clear();
                for (int k = Math.Min(_anchor, target); k <= Math.Max(_anchor, target); k++) _selected.Add(k);
                _current = target;
            }
            else
            {
                _current = _anchor = target;
                _selected.Clear();
                _selected.Add(target);
            }
            EnsureVisible(target);
            Invalidate();
            RaiseCurrent();
            RaiseSelection();
            e.Handled = true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _scrollTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
