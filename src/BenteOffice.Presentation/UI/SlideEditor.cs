using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common.Theming;
using BenteOffice.Presentation.Model;
using LE = BenteOffice.Presentation.Model.LayoutEngine;
using BenteOffice.Presentation.Rendering;

namespace BenteOffice.Presentation.UI
{
    public enum EditorTool
    {
        Select,
        TextBox,
        Rectangle,
        RoundedRectangle,
        Ellipse,
        Triangle,
        BlockArrow,
        Line,
        Arrow
    }

    /// <summary>
    /// Bearbeitungsbereich der Normalansicht: zeigt die Folie skaliert auf dem Arbeitsbereich,
    /// erlaubt Markieren, Verschieben, Größenändern und Erstellen von Objekten sowie die
    /// Textbearbeitung direkt auf der Folie.
    /// </summary>
    public partial class SlideEditor : Control, IThemeable
    {
        private const int SlideMargin = 18;
        private const int HandleSize = 7;
        private const float PxPerPt = 96f / 72f;

        private PresentationDocument _doc;
        private Slide _slide;
        private readonly List<SlideElement> _selection = new List<SlideElement>();
        private EditorTool _tool = EditorTool.Select;
        private bool _zoomFit = true;
        private float _zoom = 0.75f;
        private Point _scroll;          // Bildlaufposition in Pixeln
        private readonly HScrollBar _hScroll = new HScrollBar { Visible = false };
        private readonly VScrollBar _vScroll = new VScrollBar { Visible = false };

        // Zwischengespeichertes Folienbild
        private Bitmap _cache;
        private int _cacheVersion = -1;
        private Size _cacheSize;
        private SlideElement _cacheEditing;
        private string _cacheDesign;

        // Mausinteraktion
        private enum DragMode { None, Pending, Move, Resize, Create, Marquee }
        private DragMode _drag;
        private PointF _dragStart;      // Folienkoordinaten
        private Point _mouseDownPx;
        private int _handle = -1;
        private SlideElement _handleElement;
        private Dictionary<SlideElement, RectangleF> _origBounds;
        private Dictionary<SlideElement, Tuple<PointF, PointF>> _origLines;
        private PointF _dragCurrent;
        private bool _changeStarted;
        private SlideElement _pendingClickElement;

        // Übergangsvorschau
        private TransitionRenderer _preview;
        private Bitmap _previewFrom, _previewTo;
        private DateTime _previewStart;
        private int _previewDuration;
        private readonly Timer _previewTimer = new Timer { Interval = 15 };

        public SlideEditor()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.UserPaint | ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = ThemeManager.Current.Workspace;
            Controls.Add(_hScroll);
            Controls.Add(_vScroll);
            _hScroll.Scroll += (s, e) => { _scroll.X = _hScroll.Value; AfterScroll(); };
            _vScroll.Scroll += (s, e) => { _scroll.Y = _vScroll.Value; AfterScroll(); };
            _previewTimer.Tick += PreviewTick;
            InitTextEditing();
        }

        // =====================================================================
        // Ereignisse
        // =====================================================================

        /// <summary>Vor einer Änderung (für Rückgängig). Parameter: Beschreibung.</summary>
        public event Action<string> ChangeStarting;
        /// <summary>Die zuletzt begonnene Änderung hat nichts verändert.</summary>
        public event EventHandler ChangeAborted;
        /// <summary>Die Folie wurde geändert.</summary>
        public event EventHandler Changed;
        public event EventHandler SelectionChanged;
        public event EventHandler ToolChanged;
        public event EventHandler ZoomChanged;
        /// <summary>Formatierung an der Einfügemarke hat sich geändert (Textbearbeitung).</summary>
        public event EventHandler TextSelectionChanged;
        /// <summary>Doppelklick auf eine Form ohne Text (z. B. Linie, Grafik).</summary>
        public event EventHandler FormatRequested;

        public bool SnapToGrid { get; set; }
        public float GridSize { get; set; } = 6f;

        public PresentationDocument Document
        {
            get { return _doc; }
            set { _doc = value; InvalidateCache(); UpdateScrollBars(); Invalidate(); }
        }

        public Slide Slide
        {
            get { return _slide; }
            set
            {
                if (ReferenceEquals(_slide, value)) return;
                EndTextEdit(true);
                StopPreview();
                _slide = value;
                _selection.Clear();
                InvalidateCache();
                Invalidate();
                RaiseSelectionChanged();
            }
        }

        public EditorTool Tool
        {
            get { return _tool; }
            set
            {
                if (_tool == value) return;
                if (value != EditorTool.Select) EndTextEdit(true);
                _tool = value;
                Cursor = value == EditorTool.Select ? Cursors.Default : Cursors.Cross;
                var h = ToolChanged; if (h != null) h(this, EventArgs.Empty);
            }
        }

        public IList<SlideElement> Selection { get { return _selection.AsReadOnly(); } }

        public bool ZoomFit
        {
            get { return _zoomFit; }
            set { _zoomFit = value; AfterZoom(); }
        }

        /// <summary>Zoomfaktor (1 = 100 %, also 96 Pixel je Zoll).</summary>
        public float Zoom
        {
            get { return _zoomFit ? PixelScale / PxPerPt : _zoom; }
            set { _zoom = Math.Max(0.1f, Math.Min(4f, value)); _zoomFit = false; AfterZoom(); }
        }

        private void AfterZoom()
        {
            EndTextEdit(true);
            UpdateScrollBars();
            InvalidateCache();
            Invalidate();
            var h = ZoomChanged; if (h != null) h(this, EventArgs.Empty);
        }

        public void ApplyTheme(OfficeTheme theme)
        {
            BackColor = theme.Workspace;
            Invalidate();
        }

        // =====================================================================
        // Geometrie
        // =====================================================================

        private Size ViewSize
        {
            get
            {
                return new Size(ClientSize.Width - (_vScroll.Visible ? _vScroll.Width : 0), ClientSize.Height - (_hScroll.Visible ? _hScroll.Height : 0));
            }
        }

        /// <summary>Pixel je Punkt.</summary>
        public float PixelScale
        {
            get
            {
                if (_doc == null) return 1f;
                if (!_zoomFit) return _zoom * PxPerPt;
                var vs = ClientSize;
                float sx = (vs.Width - 2 * SlideMargin) / _doc.Width, sy = (vs.Height - 2 * SlideMargin) / _doc.Height;
                return Math.Max(0.05f, Math.Min(sx, sy));
            }
        }

        /// <summary>Rechteck der Folie in Steuerelementkoordinaten.</summary>
        public RectangleF SlideRect
        {
            get
            {
                if (_doc == null) return RectangleF.Empty;
                float s = PixelScale;
                float w = (float)Math.Round(_doc.Width * s), h = (float)Math.Round(_doc.Height * s);
                var vs = ViewSize;
                float x = w + 2 * SlideMargin <= vs.Width ? (vs.Width - w) / 2 : SlideMargin - _scroll.X;
                float y = h + 2 * SlideMargin <= vs.Height ? (vs.Height - h) / 2 : SlideMargin - _scroll.Y;
                return new RectangleF((float)Math.Round(x), (float)Math.Round(y), w, h);
            }
        }

        public PointF ToSlide(Point p)
        {
            var r = SlideRect;
            float s = PixelScale;
            return new PointF((p.X - r.X) / s, (p.Y - r.Y) / s);
        }

        public PointF ToScreen(PointF p)
        {
            var r = SlideRect;
            float s = PixelScale;
            return new PointF(r.X + p.X * s, r.Y + p.Y * s);
        }

        public RectangleF ToScreen(RectangleF b)
        {
            var a = ToScreen(b.Location);
            float s = PixelScale;
            return new RectangleF(a.X, a.Y, b.Width * s, b.Height * s);
        }

        private void UpdateScrollBars()
        {
            if (_doc == null || _zoomFit)
            {
                _hScroll.Visible = _vScroll.Visible = false;
                _scroll = Point.Empty;
                return;
            }
            float s = PixelScale;
            int w = (int)(_doc.Width * s) + 2 * SlideMargin, h = (int)(_doc.Height * s) + 2 * SlideMargin;
            bool needH = w > ClientSize.Width, needV = h > ClientSize.Height;
            if (needH && !needV) needV = h > ClientSize.Height - _hScroll.Height;
            if (needV && !needH) needH = w > ClientSize.Width - _vScroll.Width;
            _hScroll.Visible = needH;
            _vScroll.Visible = needV;
            _vScroll.SetBounds(ClientSize.Width - _vScroll.Width, 0, _vScroll.Width, ClientSize.Height - (needH ? _hScroll.Height : 0));
            _hScroll.SetBounds(0, ClientSize.Height - _hScroll.Height, ClientSize.Width - (needV ? _vScroll.Width : 0), _hScroll.Height);
            var vs = ViewSize;
            if (needH)
            {
                _hScroll.Maximum = w; _hScroll.LargeChange = Math.Max(1, vs.Width); _hScroll.SmallChange = 20;
                _scroll.X = Math.Max(0, Math.Min(_scroll.X, w - vs.Width));
                _hScroll.Value = Math.Min(_scroll.X, Math.Max(0, _hScroll.Maximum - _hScroll.LargeChange + 1));
            }
            else _scroll.X = 0;
            if (needV)
            {
                _vScroll.Maximum = h; _vScroll.LargeChange = Math.Max(1, vs.Height); _vScroll.SmallChange = 20;
                _scroll.Y = Math.Max(0, Math.Min(_scroll.Y, h - vs.Height));
                _vScroll.Value = Math.Min(_scroll.Y, Math.Max(0, _vScroll.Maximum - _vScroll.LargeChange + 1));
            }
            else _scroll.Y = 0;
        }

        private void AfterScroll()
        {
            PositionTextBox();
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateScrollBars();
            if (_zoomFit) InvalidateCache();
            PositionTextBox();
            var h = ZoomChanged; if (h != null && _zoomFit) h(this, EventArgs.Empty);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if ((ModifierKeys & Keys.Control) != 0)
            {
                Zoom = Zoom * (e.Delta > 0 ? 1.1f : 1 / 1.1f);
                return;
            }
            if (_vScroll.Visible)
            {
                int max = _vScroll.Maximum - _vScroll.LargeChange + 1;
                _scroll.Y = Math.Max(0, Math.Min(max, _scroll.Y - e.Delta / 2));
                _vScroll.Value = Math.Max(_vScroll.Minimum, Math.Min(_scroll.Y, max));
                AfterScroll();
            }
            else if (!_editing)
            {
                var h = WheelSlide;
                if (h != null) h(this, e.Delta > 0 ? -1 : 1);
            }
        }

        /// <summary>Mausrad ohne Bildlauf: vorige (-1) oder nächste (+1) Folie.</summary>
        public event EventHandler<int> WheelSlide;

        // =====================================================================
        // Zeichnen
        // =====================================================================

        public void InvalidateCache()
        {
            _cacheVersion = -1;
            Invalidate();
        }

        /// <summary>Nach Änderungen am Modell von außen aufrufen.</summary>
        public void RefreshSlide()
        {
            _selection.RemoveAll(e => _slide == null || !_slide.Elements.Contains(e));
            InvalidateCache();
            RaiseSelectionChanged();
        }

        private void EnsureCache(RectangleF r)
        {
            var size = new Size(Math.Max(1, (int)r.Width), Math.Max(1, (int)r.Height));
            if (_cache != null && _cacheVersion == _slide.Version && _cacheSize == size && ReferenceEquals(_cacheEditing, _editElement) && _cacheDesign == _slide.DesignKey)
                return;
            if (_cache != null) _cache.Dispose();
            _cache = SlideRenderer.RenderBitmap(_doc, _slide, size.Width, size.Height, new RenderOptions { ShowPrompts = true, EditingElement = _editElement });
            _cacheVersion = _slide.Version;
            _cacheSize = size;
            _cacheEditing = _editElement;
            _cacheDesign = _slide.DesignKey;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            if (_doc == null || _slide == null) return;
            var r = SlideRect;
            using (var shadow = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
                g.FillRectangle(shadow, r.X + 3, r.Y + 3, r.Width, r.Height);

            if (_preview != null)
            {
                float t = (float)((DateTime.Now - _previewStart).TotalMilliseconds / _previewDuration);
                g.SetClip(r);
                _preview.Draw(g, Rectangle.Round(r), t);
                g.ResetClip();
                return;
            }

            EnsureCache(r);
            g.DrawImageUnscaled(_cache, (int)r.X, (int)r.Y);
            using (var p = new Pen(Color.FromArgb(60, 60, 60))) g.DrawRectangle(p, r.X - 1, r.Y - 1, r.Width + 1, r.Height + 1);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var el in _selection) DrawSelection(g, el);

            if (_drag == DragMode.Marquee)
            {
                var a = ToScreen(_dragStart); var b = ToScreen(_dragCurrent);
                var mr = RectangleF.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
                using (var p = new Pen(Color.Black) { DashStyle = DashStyle.Dot }) g.DrawRectangle(p, mr.X, mr.Y, mr.Width, mr.Height);
            }
            else if (_drag == DragMode.Create)
            {
                var a = ToScreen(_dragStart); var b = ToScreen(_dragCurrent);
                using (var p = new Pen(Color.FromArgb(40, 40, 40)) { DashStyle = DashStyle.Dash })
                {
                    if (_tool == EditorTool.Line || _tool == EditorTool.Arrow) g.DrawLine(p, a, b);
                    else
                    {
                        var cr = CreationRect();
                        var sr = ToScreen(cr);
                        if (_tool == EditorTool.Ellipse) g.DrawEllipse(p, sr);
                        else g.DrawRectangle(p, sr.X, sr.Y, sr.Width, sr.Height);
                    }
                }
            }
        }

        private void DrawSelection(Graphics g, SlideElement el)
        {
            var sh = el as ShapeElement;
            if (sh != null && sh.IsLine)
            {
                DrawHandle(g, ToScreen(sh.LineStart));
                DrawHandle(g, ToScreen(sh.LineEnd));
                return;
            }
            var r = ToScreen(el.Bounds);
            if (ReferenceEquals(el, _editElement))
            {
                var outer = RectangleF.Inflate(r, 4, 4);
                using (var hb = new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.FromArgb(110, 110, 110), Color.Transparent))
                using (var path = new GraphicsPath())
                {
                    path.AddRectangle(outer);
                    path.AddRectangle(r);
                    path.FillMode = FillMode.Alternate;
                    g.FillPath(hb, path);
                }
            }
            else
            {
                using (var p = new Pen(Color.FromArgb(90, 90, 90)) { DashStyle = DashStyle.Dot })
                    g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
            }
            foreach (var pt in HandlePoints(r)) DrawHandle(g, pt);
        }

        private static void DrawHandle(Graphics g, PointF c)
        {
            var hr = new RectangleF(c.X - HandleSize / 2f, c.Y - HandleSize / 2f, HandleSize, HandleSize);
            g.FillEllipse(Brushes.White, hr);
            using (var p = new Pen(Color.FromArgb(60, 60, 60))) g.DrawEllipse(p, hr);
        }

        private static PointF[] HandlePoints(RectangleF r)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            return new[]
            {
                new PointF(r.Left, r.Top), new PointF(cx, r.Top), new PointF(r.Right, r.Top), new PointF(r.Right, cy),
                new PointF(r.Right, r.Bottom), new PointF(cx, r.Bottom), new PointF(r.Left, r.Bottom), new PointF(r.Left, cy)
            };
        }

        // =====================================================================
        // Auswahl
        // =====================================================================

        private void RaiseSelectionChanged()
        {
            var h = SelectionChanged; if (h != null) h(this, EventArgs.Empty);
        }

        public void SelectOnly(SlideElement el)
        {
            _selection.Clear();
            if (el != null) _selection.Add(el);
            Invalidate();
            RaiseSelectionChanged();
        }

        public void SelectElements(IEnumerable<SlideElement> els)
        {
            _selection.Clear();
            _selection.AddRange(els.Where(e => _slide != null && _slide.Elements.Contains(e)));
            Invalidate();
            RaiseSelectionChanged();
        }

        public void SelectAll()
        {
            if (_editing) { _rtb.SelectAll(); return; }
            if (_slide == null) return;
            SelectElements(_slide.Elements.ToList());
        }

        public void ClearSelection()
        {
            EndTextEdit(true);
            if (_selection.Count == 0) return;
            _selection.Clear();
            Invalidate();
            RaiseSelectionChanged();
        }

        public SlideElement HitTest(PointF p)
        {
            if (_slide == null) return null;
            float tol = 4 / PixelScale;
            for (int i = _slide.Elements.Count - 1; i >= 0; i--)
            {
                var e = _slide.Elements[i];
                var sh = e as ShapeElement;
                if (sh != null && sh.IsLine)
                {
                    if (DistanceToSegment(p, sh.LineStart, sh.LineEnd) <= Math.Max(tol, sh.LineWidth / 2 + tol / 2)) return e;
                    continue;
                }
                var b = e.Bounds;
                if (b.Width < tol * 2 || b.Height < tol * 2) b.Inflate(tol, tol);
                if (!b.Contains(p)) continue;
                if (sh != null && sh.Kind == ShapeKind.Ellipse && !sh.FillColor.IsEmpty)
                {
                    float dx = (p.X - (b.X + b.Width / 2)) / (b.Width / 2), dy = (p.Y - (b.Y + b.Height / 2)) / (b.Height / 2);
                    if (dx * dx + dy * dy > 1.05f) continue;
                }
                return e;
            }
            return null;
        }

        private static float DistanceToSegment(PointF p, PointF a, PointF b)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y;
            float len2 = dx * dx + dy * dy;
            float t = len2 < 1e-6f ? 0 : Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2));
            float px = a.X + t * dx - p.X, py = a.Y + t * dy - p.Y;
            return (float)Math.Sqrt(px * px + py * py);
        }

        /// <summary>Griff unter dem Mauszeiger (Element und Griffnummer).</summary>
        private bool HitHandle(Point p, out SlideElement element, out int handle)
        {
            element = null; handle = -1;
            for (int i = _selection.Count - 1; i >= 0; i--)
            {
                var el = _selection[i];
                PointF[] pts;
                var sh = el as ShapeElement;
                if (sh != null && sh.IsLine) pts = new[] { ToScreen(sh.LineStart), ToScreen(sh.LineEnd) };
                else pts = HandlePoints(ToScreen(el.Bounds));
                for (int k = 0; k < pts.Length; k++)
                {
                    if (Math.Abs(pts[k].X - p.X) <= HandleSize / 2 + 2 && Math.Abs(pts[k].Y - p.Y) <= HandleSize / 2 + 2)
                    {
                        element = el; handle = k;
                        return true;
                    }
                }
            }
            return false;
        }

        private static Cursor HandleCursor(int handle, bool line)
        {
            if (line) return Cursors.Cross;
            switch (handle)
            {
                case 0: case 4: return Cursors.SizeNWSE;
                case 2: case 6: return Cursors.SizeNESW;
                case 1: case 5: return Cursors.SizeNS;
                default: return Cursors.SizeWE;
            }
        }

        // =====================================================================
        // Änderungen
        // =====================================================================

        private void BeginChange(string description)
        {
            var h = ChangeStarting; if (h != null) h(description);
        }

        private void AbortChange()
        {
            var h = ChangeAborted; if (h != null) h(this, EventArgs.Empty);
        }

        private void EndChange()
        {
            if (_slide != null) _slide.Touch();
            InvalidateCache();
            var h = Changed; if (h != null) h(this, EventArgs.Empty);
        }

        /// <summary>Führt eine Änderung an den markierten Elementen mit Rückgängig-Unterstützung aus.</summary>
        public void ModifySelection(string description, Action<SlideElement> action)
        {
            if (_selection.Count == 0) return;
            BeginChange(description);
            foreach (var el in _selection.ToList()) action(el);
            EndChange();
        }

        public void InsertElement(SlideElement el, string description)
        {
            if (_slide == null) return;
            EndTextEdit(true);
            BeginChange(description);
            _slide.Elements.Add(el);
            EndChange();
            SelectOnly(el);
        }

        public void InsertElements(IList<SlideElement> els, string description)
        {
            if (_slide == null || els.Count == 0) return;
            EndTextEdit(true);
            BeginChange(description);
            _slide.Elements.AddRange(els);
            EndChange();
            SelectElements(els);
        }

        public void DeleteSelection()
        {
            if (_editing || _selection.Count == 0) return;
            BeginChange("Löschen");
            foreach (var el in _selection.ToList())
            {
                var sh = el as ShapeElement;
                // leere Platzhalter wie in PowerPoint wiederherstellbar: Platzhalter mit Text werden geleert
                if (sh != null && sh.IsPlaceholder && sh.HasText)
                {
                    sh.Paragraphs = new List<TextParagraph> { new TextParagraph { Align = sh.Paragraphs.Count > 0 ? sh.Paragraphs[0].Align : TextAlign.Left } };
                    sh.Paragraphs[0].Runs.Add(new TextRun());
                    continue;
                }
                _slide.Elements.Remove(el);
            }
            _selection.Clear();
            EndChange();
            RaiseSelectionChanged();
        }

        public void Nudge(float dx, float dy)
        {
            if (_selection.Count == 0) return;
            BeginChange("Verschieben");
            foreach (var el in _selection) el.Bounds = new RectangleF(el.Bounds.X + dx, el.Bounds.Y + dy, el.Bounds.Width, el.Bounds.Height);
            EndChange();
        }

        public enum ZOrder { Front, Back, Forward, Backward }

        public void ChangeZOrder(ZOrder order)
        {
            if (_selection.Count == 0 || _slide == null) return;
            EndTextEdit(true);
            BeginChange(order == ZOrder.Front ? "In den Vordergrund" : order == ZOrder.Back ? "In den Hintergrund" : order == ZOrder.Forward ? "Eine Ebene nach vorne" : "Eine Ebene nach hinten");
            var list = _slide.Elements;
            var sel = list.Where(e => _selection.Contains(e)).ToList();
            switch (order)
            {
                case ZOrder.Front:
                    foreach (var e in sel) { list.Remove(e); list.Add(e); }
                    break;
                case ZOrder.Back:
                    for (int i = sel.Count - 1; i >= 0; i--) { list.Remove(sel[i]); list.Insert(0, sel[i]); }
                    break;
                case ZOrder.Forward:
                    for (int i = list.Count - 2; i >= 0; i--)
                        if (sel.Contains(list[i]) && !sel.Contains(list[i + 1])) { var t = list[i]; list[i] = list[i + 1]; list[i + 1] = t; }
                    break;
                case ZOrder.Backward:
                    for (int i = 1; i < list.Count; i++)
                        if (sel.Contains(list[i]) && !sel.Contains(list[i - 1])) { var t = list[i]; list[i] = list[i - 1]; list[i - 1] = t; }
                    break;
            }
            EndChange();
        }

        public enum AlignMode { Left, Center, Right, Top, Middle, Bottom }

        public void AlignSelection(AlignMode mode)
        {
            if (_selection.Count == 0 || _doc == null) return;
            RectangleF reference = _selection.Count == 1 ? new RectangleF(0, 0, _doc.Width, _doc.Height)
                : _selection.Select(e => e.Bounds).Aggregate(RectangleF.Union);
            BeginChange("Ausrichten");
            foreach (var e in _selection)
            {
                var b = e.Bounds;
                switch (mode)
                {
                    case AlignMode.Left: b.X = reference.Left; break;
                    case AlignMode.Center: b.X = reference.X + (reference.Width - b.Width) / 2; break;
                    case AlignMode.Right: b.X = reference.Right - b.Width; break;
                    case AlignMode.Top: b.Y = reference.Top; break;
                    case AlignMode.Middle: b.Y = reference.Y + (reference.Height - b.Height) / 2; break;
                    case AlignMode.Bottom: b.Y = reference.Bottom - b.Height; break;
                }
                e.Bounds = b;
            }
            EndChange();
        }

        private float Snap(float v)
        {
            bool snap = SnapToGrid ^ ((ModifierKeys & Keys.Alt) != 0);
            if (!snap || GridSize <= 0) return v;
            return (float)Math.Round(v / GridSize) * GridSize;
        }

        // =====================================================================
        // Maus
        // =====================================================================

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (_preview != null) StopPreview();
            if (_doc == null || _slide == null) return;
            var pt = ToSlide(e.Location);

            if (_editing)
            {
                if (_editElement.Bounds.Contains(pt) && e.Button == MouseButtons.Left)
                {
                    _rtb.Focus();
                    return;
                }
                EndTextEdit(true);
            }

            if (e.Button == MouseButtons.Right)
            {
                var hit = HitTest(pt);
                if (hit != null && !_selection.Contains(hit)) SelectOnly(hit);
                else if (hit == null && _selection.Count > 0) ClearSelection();
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            _mouseDownPx = e.Location;
            _changeStarted = false;

            if (_tool != EditorTool.Select)
            {
                _drag = DragMode.Create;
                _dragStart = _dragCurrent = new PointF(Snap(pt.X), Snap(pt.Y));
                Capture = true;
                return;
            }

            SlideElement hEl; int handle;
            if (HitHandle(e.Location, out hEl, out handle))
            {
                _drag = DragMode.Resize;
                _handle = handle;
                _handleElement = hEl;
                _dragStart = pt;
                SaveOriginals();
                Capture = true;
                return;
            }

            var el = HitTest(pt);
            bool ctrl = (ModifierKeys & (Keys.Control | Keys.Shift)) != 0;
            if (el != null)
            {
                if (ctrl)
                {
                    if (_selection.Contains(el)) _selection.Remove(el); else _selection.Add(el);
                    Invalidate();
                    RaiseSelectionChanged();
                }
                else if (!_selection.Contains(el)) SelectOnly(el);
                _pendingClickElement = el;
                _drag = _selection.Contains(el) ? DragMode.Pending : DragMode.None;
                _dragStart = pt;
                SaveOriginals();
                Capture = true;
            }
            else
            {
                if (!ctrl && _selection.Count > 0) { _selection.Clear(); RaiseSelectionChanged(); }
                _drag = DragMode.Marquee;
                _dragStart = _dragCurrent = pt;
                Capture = true;
                Invalidate();
            }
        }

        private void SaveOriginals()
        {
            _origBounds = _selection.ToDictionary(s => s, s => s.Bounds);
            _origLines = _selection.OfType<ShapeElement>().Where(s => s.IsLine).ToDictionary(s => (SlideElement)s, s => Tuple.Create(s.LineStart, s.LineEnd));
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left || _slide == null || _tool != EditorTool.Select) return;
            var el = HitTest(ToSlide(e.Location));
            var sh = el as ShapeElement;
            if (sh != null && sh.CanHoldText)
            {
                _drag = DragMode.None;
                Capture = false;
                BeginTextEdit(sh, false, e.Location);
            }
            else if (el != null)
            {
                var h = FormatRequested; if (h != null) h(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_doc == null || _slide == null) return;
            var pt = ToSlide(e.Location);
            bool shift = (ModifierKeys & Keys.Shift) != 0;

            switch (_drag)
            {
                case DragMode.None:
                    UpdateHoverCursor(e.Location, pt);
                    return;

                case DragMode.Pending:
                    if (Math.Abs(e.X - _mouseDownPx.X) + Math.Abs(e.Y - _mouseDownPx.Y) < 4) return;
                    _drag = DragMode.Move;
                    goto case DragMode.Move;

                case DragMode.Move:
                    {
                        if (!_changeStarted) { BeginChange("Verschieben"); _changeStarted = true; }
                        float dx = pt.X - _dragStart.X, dy = pt.Y - _dragStart.Y;
                        if (shift) { if (Math.Abs(dx) > Math.Abs(dy)) dy = 0; else dx = 0; }
                        var primary = _pendingClickElement != null && _origBounds.ContainsKey(_pendingClickElement) ? _origBounds[_pendingClickElement] : _origBounds.Values.First();
                        float nx = Snap(primary.X + dx), ny = Snap(primary.Y + dy);
                        dx = nx - primary.X; dy = ny - primary.Y;
                        foreach (var kv in _origBounds)
                            kv.Key.Bounds = new RectangleF(kv.Value.X + dx, kv.Value.Y + dy, kv.Value.Width, kv.Value.Height);
                        _slide.Touch();
                        Invalidate();
                    }
                    return;

                case DragMode.Resize:
                    if (!_changeStarted)
                    {
                        if (Math.Abs(e.X - _mouseDownPx.X) + Math.Abs(e.Y - _mouseDownPx.Y) < 2) return;
                        BeginChange("Größe ändern");
                        _changeStarted = true;
                    }
                    DoResize(pt, shift, (ModifierKeys & Keys.Control) != 0);
                    _slide.Touch();
                    Invalidate();
                    return;

                case DragMode.Create:
                case DragMode.Marquee:
                    _dragCurrent = _drag == DragMode.Create ? new PointF(Snap(pt.X), Snap(pt.Y)) : pt;
                    if (_drag == DragMode.Create && shift && (_tool == EditorTool.Line || _tool == EditorTool.Arrow))
                        _dragCurrent = Constrain45(_dragStart, _dragCurrent);
                    Invalidate();
                    return;
            }
        }

        private static PointF Constrain45(PointF a, PointF b)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y;
            double ang = Math.Atan2(dy, dx);
            double step = Math.PI / 4;
            ang = Math.Round(ang / step) * step;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            return new PointF(a.X + (float)Math.Cos(ang) * len, a.Y + (float)Math.Sin(ang) * len);
        }

        private void UpdateHoverCursor(Point px, PointF pt)
        {
            if (_tool != EditorTool.Select) { Cursor = Cursors.Cross; return; }
            SlideElement hEl; int handle;
            if (HitHandle(px, out hEl, out handle))
            {
                var sh = hEl as ShapeElement;
                Cursor = HandleCursor(handle, sh != null && sh.IsLine);
                return;
            }
            var el = HitTest(pt);
            if (el == null) { Cursor = Cursors.Default; return; }
            var s = el as ShapeElement;
            if (s != null && s.CanHoldText && s.Kind == ShapeKind.TextBox && _selection.Contains(el))
            {
                var inner = RectangleF.Inflate(el.Bounds, -6 / PixelScale, -6 / PixelScale);
                Cursor = inner.Contains(pt) ? Cursors.IBeam : Cursors.SizeAll;
            }
            else Cursor = Cursors.SizeAll;
        }

        private void DoResize(PointF pt, bool keepAspect, bool fromCenter)
        {
            var el = _handleElement;
            var sh = el as ShapeElement;
            if (sh != null && sh.IsLine)
            {
                var orig = _origLines[el];
                var p = new PointF(Snap(pt.X), Snap(pt.Y));
                if (_handle == 0) { if (keepAspect) p = Constrain45(orig.Item2, p); sh.SetLine(p, orig.Item2); }
                else { if (keepAspect) p = Constrain45(orig.Item1, p); sh.SetLine(orig.Item1, p); }
                return;
            }
            var r = _origBounds[el];
            float dx = pt.X - _dragStart.X, dy = pt.Y - _dragStart.Y;
            float l = r.Left, t = r.Top, rt = r.Right, b = r.Bottom;
            int h = _handle;
            bool left = h == 0 || h == 6 || h == 7, right = h == 2 || h == 3 || h == 4;
            bool top = h == 0 || h == 1 || h == 2, bottom = h == 4 || h == 5 || h == 6;
            if (left) l = Snap(r.Left + dx);
            if (right) rt = Snap(r.Right + dx);
            if (top) t = Snap(r.Top + dy);
            if (bottom) b = Snap(r.Bottom + dy);

            bool corner = (left || right) && (top || bottom);
            if ((keepAspect || el is PictureElement && corner) && r.Width > 0 && r.Height > 0)
            {
                float ratio = r.Width / r.Height;
                if (corner)
                {
                    float w = Math.Abs(rt - l), hh = Math.Abs(b - t);
                    if (w / ratio > hh) hh = w / ratio; else w = hh * ratio;
                    if (left) l = rt - w; else rt = l + w;
                    if (top) t = b - hh; else b = t + hh;
                }
                else if (left || right)
                {
                    float w = Math.Abs(rt - l), hh = w / ratio, cy = r.Y + r.Height / 2;
                    t = cy - hh / 2; b = cy + hh / 2;
                }
                else
                {
                    float hh = Math.Abs(b - t), w = hh * ratio, cx = r.X + r.Width / 2;
                    l = cx - w / 2; rt = cx + w / 2;
                }
            }
            if (fromCenter)
            {
                float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
                if (left || right) { float hw = Math.Abs((left ? l : rt) - cx); l = cx - hw; rt = cx + hw; }
                if (top || bottom) { float hh = Math.Abs((top ? t : b) - cy); t = cy - hh; b = cy + hh; }
            }
            var nr = RectangleF.FromLTRB(Math.Min(l, rt), Math.Min(t, b), Math.Max(l, rt), Math.Max(t, b));
            if (nr.Width < 1) nr.Width = 1;
            if (nr.Height < 1) nr.Height = 1;
            el.Bounds = nr;
            if (sh != null && sh.AutoGrow) FitAutoGrow(sh);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Capture = false;
            var mode = _drag;
            _drag = DragMode.None;
            if (_doc == null || _slide == null) return;

            switch (mode)
            {
                case DragMode.Pending:
                    // Klick in den Textbereich eines Textfelds/Platzhalters: Text direkt bearbeiten (wie PowerPoint)
                    {
                        var sh = _pendingClickElement as ShapeElement;
                        var pt = ToSlide(e.Location);
                        bool modifiers = (ModifierKeys & (Keys.Control | Keys.Shift)) != 0;
                        if (sh != null && !modifiers && sh.Kind == ShapeKind.TextBox && _selection.Count == 1 && ReferenceEquals(_selection[0], sh))
                        {
                            var inner = RectangleF.Inflate(sh.Bounds, -5 / PixelScale, -5 / PixelScale);
                            if (inner.Contains(pt)) BeginTextEdit(sh, false, e.Location);
                        }
                    }
                    break;
                case DragMode.Move:
                case DragMode.Resize:
                    if (_changeStarted) EndChange();
                    break;
                case DragMode.Marquee:
                    {
                        var r = RectangleF.FromLTRB(Math.Min(_dragStart.X, _dragCurrent.X), Math.Min(_dragStart.Y, _dragCurrent.Y), Math.Max(_dragStart.X, _dragCurrent.X), Math.Max(_dragStart.Y, _dragCurrent.Y));
                        if (r.Width > 1 || r.Height > 1)
                        {
                            var hits = _slide.Elements.Where(el => r.Contains(el.Bounds) || (el.Bounds.Width == 0 || el.Bounds.Height == 0) && r.Contains(new PointF(el.Bounds.X + el.Bounds.Width / 2, el.Bounds.Y + el.Bounds.Height / 2))).ToList();
                            if ((ModifierKeys & (Keys.Control | Keys.Shift)) != 0) hits = _selection.Union(hits).ToList();
                            SelectElements(hits);
                        }
                        Invalidate();
                    }
                    break;
                case DragMode.Create:
                    FinishCreate();
                    break;
            }
            _pendingClickElement = null;
        }

        private RectangleF CreationRect()
        {
            float l = Math.Min(_dragStart.X, _dragCurrent.X), t = Math.Min(_dragStart.Y, _dragCurrent.Y);
            float w = Math.Abs(_dragCurrent.X - _dragStart.X), h = Math.Abs(_dragCurrent.Y - _dragStart.Y);
            if ((ModifierKeys & Keys.Shift) != 0 && _tool != EditorTool.TextBox)
            {
                float m = Math.Max(w, h);
                if (_dragCurrent.X < _dragStart.X) l = _dragStart.X - m;
                if (_dragCurrent.Y < _dragStart.Y) t = _dragStart.Y - m;
                w = h = m;
            }
            return new RectangleF(l, t, w, h);
        }

        private void FinishCreate()
        {
            var design = _slide.Design;
            var tool = _tool;
            float px = 3 / PixelScale;
            ShapeElement s;
            if (tool == EditorTool.Line || tool == EditorTool.Arrow)
            {
                var b = _dragCurrent;
                if (Math.Abs(b.X - _dragStart.X) < px && Math.Abs(b.Y - _dragStart.Y) < px) b = new PointF(_dragStart.X + 108, _dragStart.Y);
                s = new ShapeElement { Kind = tool == EditorTool.Line ? ShapeKind.Line : ShapeKind.Arrow, LineColor = design.ShapeLine, LineWidth = 1.5f };
                s.SetLine(_dragStart, b);
            }
            else if (tool == EditorTool.TextBox)
            {
                var r = CreationRect();
                if (r.Width < 20) r = new RectangleF(_dragStart.X, _dragStart.Y, 240, 30);
                s = new ShapeElement { Kind = ShapeKind.TextBox, Bounds = r, AutoGrow = true, WordWrap = true };
                s.Paragraphs.Add(new TextParagraph(""));
                s.Bounds = new RectangleF(r.X, r.Y, r.Width, SlideRenderer.MeasureTextHeight(design, s, r.Width));
            }
            else
            {
                var r = CreationRect();
                if (r.Width < px && r.Height < px) r = new RectangleF(_dragStart.X, _dragStart.Y, 72, 72);
                r.Width = Math.Max(r.Width, 2); r.Height = Math.Max(r.Height, 2);
                ShapeKind k;
                switch (tool)
                {
                    case EditorTool.RoundedRectangle: k = ShapeKind.RoundedRectangle; break;
                    case EditorTool.Ellipse: k = ShapeKind.Ellipse; break;
                    case EditorTool.Triangle: k = ShapeKind.Triangle; break;
                    case EditorTool.BlockArrow: k = ShapeKind.BlockArrow; break;
                    default: k = ShapeKind.Rectangle; break;
                }
                s = new ShapeElement { Kind = k, Bounds = r, FillColor = design.ShapeFill, LineColor = design.ShapeLine, LineWidth = 0.75f, Anchor = VerticalAnchor.Middle };
            }
            Tool = EditorTool.Select;
            InsertElement(s, tool == EditorTool.TextBox ? "Textfeld einfügen" : "AutoForm einfügen");
            if (tool == EditorTool.TextBox) BeginTextEdit(s, false, null, true);
            Invalidate();
        }

        /// <summary>Passt die Höhe eines mitwachsenden Textfelds an den Text an.</summary>
        public void FitAutoGrow(ShapeElement s)
        {
            if (s == null || !s.AutoGrow || _slide == null) return;
            float h = SlideRenderer.MeasureTextHeight(_slide.Design, s, s.Bounds.Width);
            s.Bounds = new RectangleF(s.Bounds.X, s.Bounds.Y, s.Bounds.Width, Math.Max(10, h));
        }

        // =====================================================================
        // Tastatur
        // =====================================================================

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: case Keys.Tab:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_editing || e.Handled) return;
            float step = e.Control ? 1f : (SnapToGrid ? GridSize : 6f);
            switch (e.KeyCode)
            {
                case Keys.Left: if (_selection.Count > 0) { Nudge(-step, 0); e.Handled = true; } else RaiseWheel(-1); break;
                case Keys.Right: if (_selection.Count > 0) { Nudge(step, 0); e.Handled = true; } else RaiseWheel(1); break;
                case Keys.Up: if (_selection.Count > 0) { Nudge(0, -step); e.Handled = true; } else RaiseWheel(-1); break;
                case Keys.Down: if (_selection.Count > 0) { Nudge(0, step); e.Handled = true; } else RaiseWheel(1); break;
                case Keys.PageUp: RaiseWheel(-1); e.Handled = true; break;
                case Keys.PageDown: RaiseWheel(1); e.Handled = true; break;
                case Keys.Delete:
                case Keys.Back:
                    DeleteSelection(); e.Handled = true; break;
                case Keys.Escape:
                    if (_tool != EditorTool.Select) Tool = EditorTool.Select;
                    else ClearSelection();
                    e.Handled = true;
                    break;
                case Keys.Tab:
                    if (_slide != null && _slide.Elements.Count > 0)
                    {
                        int idx = _selection.Count > 0 ? _slide.Elements.IndexOf(_selection[_selection.Count - 1]) : -1;
                        int n = _slide.Elements.Count;
                        idx = e.Shift ? (idx <= 0 ? n - 1 : idx - 1) : (idx + 1) % n;
                        SelectOnly(_slide.Elements[idx]);
                    }
                    e.Handled = true;
                    break;
                case Keys.F2:
                case Keys.Enter:
                    {
                        var sh = SingleTextShape;
                        if (sh != null) { BeginTextEdit(sh, false, null, true); e.Handled = true; }
                    }
                    break;
            }
        }

        private void RaiseWheel(int dir)
        {
            var h = WheelSlide; if (h != null) h(this, dir);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (_editing || e.Handled || char.IsControl(e.KeyChar)) return;
            var sh = SingleTextShape;
            if (sh == null && _selection.Count == 0 && _slide != null)
            {
                // wie PowerPoint: ohne Markierung in den Titelplatzhalter schreiben, wenn er leer ist
                var title = _slide.TitleShape;
                if (title != null && !title.HasText) sh = title;
            }
            if (sh == null) return;
            BeginTextEdit(sh, true, null);
            if (_editing)
            {
                _rtb.SelectedText = e.KeyChar.ToString();
                e.Handled = true;
            }
        }

        /// <summary>Genau ein markiertes Element, das Text aufnehmen kann.</summary>
        public ShapeElement SingleTextShape
        {
            get
            {
                if (_selection.Count != 1) return null;
                var sh = _selection[0] as ShapeElement;
                return sh != null && sh.CanHoldText ? sh : null;
            }
        }

        // =====================================================================
        // Übergangsvorschau
        // =====================================================================

        public void PlayTransitionPreview(Bitmap from, Bitmap to, TransitionKind kind, TransitionSpeed speed)
        {
            StopPreview();
            EndTextEdit(true);
            var r = SlideRect;
            if (r.Width < 4 || r.Height < 4) { from.Dispose(); to.Dispose(); return; }
            _previewFrom = from;
            _previewTo = to;
            _preview = new TransitionRenderer(from, to, kind);
            _previewDuration = Math.Max(1, TransitionRenderer.DurationMs(speed));
            _previewStart = DateTime.Now;
            _previewTimer.Start();
            Invalidate();
        }

        private void PreviewTick(object sender, EventArgs e)
        {
            if (_preview == null) { _previewTimer.Stop(); return; }
            if ((DateTime.Now - _previewStart).TotalMilliseconds > _previewDuration + 150) StopPreview();
            Invalidate();
        }

        public void StopPreview()
        {
            _previewTimer.Stop();
            if (_preview != null) _preview.Dispose();
            if (_previewFrom != null) _previewFrom.Dispose();
            if (_previewTo != null) _previewTo.Dispose();
            _preview = null; _previewFrom = _previewTo = null;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                StopPreview();
                _previewTimer.Dispose();
                if (_cache != null) _cache.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
