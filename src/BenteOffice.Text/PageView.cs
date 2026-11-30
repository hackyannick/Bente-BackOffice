using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Windows.Forms;
using BenteOffice.Common.Theming;

namespace BenteOffice.Text
{
    /// <summary>
    /// Arbeitsbereich im Seitenlayout: graue (schemaabhängige) Fläche mit einem zentrierten
    /// weißen Blatt, auf dem der Editor liegt. Der Editor wächst mit dem Inhalt, gescrollt wird außen.
    /// </summary>
    public class PageView : Panel
    {
        private const int Gap = 16;
        private readonly Panel _page;
        private readonly RichTextBoxEx _editor;
        private int _contentHeight;
        private float _zoom = 1f;
        private float _dpi = 96f;
        private PageLayout _layout = new PageLayout();

        public event EventHandler PageLayoutChanged;
        public event EventHandler ZoomChanged;

        public PageView()
        {
            AutoScroll = true;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);

            _page = new DoubleBufferedPanel { BackColor = Color.White };
            _page.Paint += PaintPage;
            _page.MouseDown += (s, e) => FocusEditorAt(e.Location);
            _editor = new RichTextBoxEx
            {
                BorderStyle = BorderStyle.None,
                ScrollBars = RichTextBoxScrollBars.None,
                WordWrap = true,
                AcceptsTab = true,
                HideSelection = false,
                DetectUrls = true,
                Multiline = true
            };
            _editor.ContentsResized += (s, e) =>
            {
                _contentHeight = e.NewRectangle.Height;
                UpdatePageLayout();
            };
            _editor.WheelScrolled += (s, e) => ScrollByWheel(e.Delta);
            _editor.SelectionChanged += (s, e) => EnsureCaretVisible();
            _editor.TextChanged += (s, e) => EnsureCaretVisible();
            _page.Controls.Add(_editor);
            Controls.Add(_page);

            using (var g = CreateGraphics()) _dpi = g.DpiX;
        }

        public RichTextBoxEx Editor { get { return _editor; } }
        public Panel Page { get { return _page; } }
        public float Dpi { get { return _dpi; } }

        public PageLayout PageFormat
        {
            get { return _layout; }
            set { _layout = value ?? new PageLayout(); UpdatePageLayout(); }
        }

        public float Zoom
        {
            get { return _zoom; }
            set
            {
                value = Math.Max(0.1f, Math.Min(5f, value));
                _zoom = value;
                // ZoomFactor ignoriert identische Werte – daher zuerst zurücksetzen
                try
                {
                    _editor.ZoomFactor = 1f;
                    _editor.ZoomFactor = value;
                }
                catch { }
                UpdatePageLayout();
            }
        }

        /// <summary>Setzt den Zoom erneut (z. B. nach dem Laden eines Dokuments).</summary>
        public void ReapplyZoom() { Zoom = _zoom; }

        private int Hundredths(int v) { return (int)Math.Round(v / 100f * _dpi * _zoom); }

        private Size PaperSizeHundredths
        {
            get
            {
                int w = _layout.PaperWidth, h = _layout.PaperHeight;
                if (_layout.Landscape) { var t = w; w = h; h = t; }
                return new Size(w, h);
            }
        }

        public int PageWidthPx { get { return Hundredths(PaperSizeHundredths.Width); } }
        public int PageHeightPx { get { return Hundredths(PaperSizeHundredths.Height); } }
        public int MarginLeftPx { get { return Hundredths(_layout.Margins.Left); } }
        public int MarginRightPx { get { return Hundredths(_layout.Margins.Right); } }
        public int MarginTopPx { get { return Hundredths(_layout.Margins.Top); } }
        public int MarginBottomPx { get { return Hundredths(_layout.Margins.Bottom); } }

        /// <summary>Nutzbare Texthöhe einer Seite (Pixel, gezoomt).</summary>
        public int PrintableHeightPx { get { return Math.Max(1, PageHeightPx - MarginTopPx - MarginBottomPx); } }

        public int PageCount
        {
            get { return Math.Max(1, (int)Math.Ceiling(_contentHeight * 1.0 / PrintableHeightPx)); }
        }

        /// <summary>Seitennummer (1-basiert) der Einfügemarke – geschätzt anhand der Höhe.</summary>
        public int CurrentPage
        {
            get
            {
                var pos = CaretPoint();
                return Math.Max(1, pos.Y / PrintableHeightPx + 1);
            }
        }

        private Point CaretPoint()
        {
            int idx = _editor.SelectionStart;
            if (idx >= _editor.TextLength && _editor.TextLength > 0)
            {
                var p = _editor.GetPositionFromCharIndex(_editor.TextLength - 1);
                if (_editor.Text.EndsWith("\n")) p.Y += (int)(_editor.Font.GetHeight() * _zoom);
                return p;
            }
            return _editor.GetPositionFromCharIndex(idx);
        }

        public void UpdatePageLayout()
        {
            int pageW = PageWidthPx;
            int textW = Math.Max(50, pageW - MarginLeftPx - MarginRightPx);
            int minTextH = PrintableHeightPx;
            int textH = Math.Max(minTextH, _contentHeight + (int)(30 * _zoom));
            // auf ganze Seiten aufrunden, damit das Blatt wie Seiten wirkt
            int pages = Math.Max(1, (int)Math.Ceiling(textH * 1.0 / PrintableHeightPx));
            if (_contentHeight + 20 < pages * PrintableHeightPx) textH = Math.Max(textH, pages * PrintableHeightPx);

            int pageH = textH + MarginTopPx + MarginBottomPx;
            AutoScrollMinSize = new Size(pageW + 2 * Gap, pageH + 2 * Gap);

            int x = Math.Max(Gap, (ClientSize.Width - pageW) / 2) + AutoScrollPosition.X;
            int y = Gap + AutoScrollPosition.Y;
            SuspendLayout();
            _page.SetBounds(x, y, pageW, pageH);
            _editor.SetBounds(MarginLeftPx, MarginTopPx, textW, textH);
            ResumeLayout();
            Invalidate();
            _page.Invalidate();
            var h = PageLayoutChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        /// <summary>Verhindert das Springen an den Dokumentanfang, wenn der Editor den Fokus erhält.</summary>
        protected override Point ScrollToControl(Control activeControl)
        {
            return DisplayRectangle.Location;
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            UpdatePageLayout();
        }

        protected override void OnScroll(ScrollEventArgs se)
        {
            base.OnScroll(se);
            var h = PageLayoutChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            var h = PageLayoutChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _editor.Focus();
        }

        private void FocusEditorAt(Point pageLocation)
        {
            _editor.Focus();
            if (pageLocation.Y > _editor.Bottom)
            {
                _editor.SelectionStart = _editor.TextLength;
                _editor.SelectionLength = 0;
            }
        }

        public void ScrollByWheel(int delta)
        {
            if ((ModifierKeys & Keys.Control) == Keys.Control)
            {
                Zoom = (float)Math.Round(_zoom + (delta > 0 ? 0.1f : -0.1f), 1);
                var z = ZoomChanged;
                if (z != null) z(this, EventArgs.Empty);
                return;
            }
            int step = (int)(48 * _zoom) * Math.Sign(delta) * Math.Max(1, Math.Abs(delta) / 120);
            int newY = Math.Max(0, -AutoScrollPosition.Y - step);
            AutoScrollPosition = new Point(-AutoScrollPosition.X, newY);
            var h = PageLayoutChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        public void EnsureCaretVisible()
        {
            if (!_editor.IsHandleCreated) return;
            var p = CaretPoint();
            var inView = PointToClient(_editor.PointToScreen(p));
            int lineH = (int)((_editor.SelectionFont != null ? _editor.SelectionFont.GetHeight() : 16) * _zoom) + 4;
            int curY = -AutoScrollPosition.Y;
            int curX = -AutoScrollPosition.X;
            if (inView.Y < 0)
                AutoScrollPosition = new Point(curX, Math.Max(0, curY + inView.Y - 10));
            else if (inView.Y + lineH > ClientSize.Height)
                AutoScrollPosition = new Point(curX, curY + (inView.Y + lineH - ClientSize.Height) + 10);
            else return;
            var h = PageLayoutChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            // Schatten des Blattes
            var r = _page.Bounds;
            using (var b = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
            {
                e.Graphics.FillRectangle(b, r.Right, r.Top + 4, 4, r.Height);
                e.Graphics.FillRectangle(b, r.Left + 4, r.Bottom, r.Width, 4);
            }
            using (var p = new Pen(Color.FromArgb(60, 60, 60)))
                e.Graphics.DrawRectangle(p, r.Left - 1, r.Top - 1, r.Width + 1, r.Height + 1);
        }

        private void PaintPage(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            // Eckmarken der Satzspiegel-Ecken (wie in Word)
            using (var p = new Pen(Color.FromArgb(170, 170, 170)))
            {
                int l = MarginLeftPx, t = MarginTopPx, rr = _page.Width - MarginRightPx;
                int len = (int)(14 * _zoom);
                g.DrawLine(p, l - len, t, l - 1, t); g.DrawLine(p, l - 1, t - len, l - 1, t);
                g.DrawLine(p, rr, t, rr + len, t); g.DrawLine(p, rr, t - len, rr, t);
            }
            // Seitenumbrüche andeuten
            int ph = PrintableHeightPx;
            using (var p = new Pen(Color.FromArgb(150, 150, 150)) { DashStyle = DashStyle.Dash })
            using (var f = new Font("Tahoma", 7f))
            {
                for (int y = MarginTopPx + ph, n = 2; y < _page.Height - MarginBottomPx; y += ph, n++)
                {
                    g.DrawLine(p, 4, y, MarginLeftPx - 6, y);
                    g.DrawLine(p, _page.Width - MarginRightPx + 6, y, _page.Width - 4, y);
                    TextRenderer.DrawText(g, "Seite " + n, f, new Point(4, y + 2), Color.FromArgb(150, 150, 150));
                }
            }
        }

        public void ApplyTheme(OfficeTheme theme)
        {
            BackColor = theme.Workspace;
            Invalidate();
        }

        private class DoubleBufferedPanel : Panel
        {
            public DoubleBufferedPanel()
            {
                DoubleBuffered = true;
                SetStyle(ControlStyles.ResizeRedraw, true);
            }
        }
    }

    /// <summary>Seitenformat in 1/100 Zoll (unabhängig von installierten Druckern).</summary>
    public class PageLayout
    {
        public PageLayout()
        {
            PaperName = "A4";
            PaperWidth = 827;
            PaperHeight = 1169;
            // Standardränder (DE): oben 2,5 cm, unten 2 cm, links 2,5 cm, rechts 2,5 cm
            Margins = new Margins(98, 98, 98, 79);
        }

        public string PaperName { get; set; }
        public int PaperWidth { get; set; }
        public int PaperHeight { get; set; }
        public bool Landscape { get; set; }
        public Margins Margins { get; set; }

        public void ApplyTo(PageSettings ps)
        {
            try
            {
                PaperSize match = null;
                foreach (PaperSize size in ps.PrinterSettings.PaperSizes)
                    if (Math.Abs(size.Width - PaperWidth) < 5 && Math.Abs(size.Height - PaperHeight) < 5) { match = size; break; }
                ps.PaperSize = match ?? new PaperSize(PaperName, PaperWidth, PaperHeight);
            }
            catch { }
            try { ps.Landscape = Landscape; } catch { }
            ps.Margins = new Margins(Margins.Left, Margins.Right, Margins.Top, Margins.Bottom);
        }

        public void ReadFrom(PageSettings ps)
        {
            try
            {
                var size = ps.PaperSize;
                if (size != null) { PaperName = size.PaperName; PaperWidth = size.Width; PaperHeight = size.Height; }
            }
            catch { }
            try { Landscape = ps.Landscape; } catch { }
            Margins = new Margins(ps.Margins.Left, ps.Margins.Right, ps.Margins.Top, ps.Margins.Bottom);
        }
    }
}
