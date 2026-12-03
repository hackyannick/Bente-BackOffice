using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Linq;
using BenteOffice.Presentation.Model;
using LE = BenteOffice.Presentation.Model.LayoutEngine;
using BenteOffice.Presentation.Rendering;

namespace BenteOffice.Presentation.UI
{
    /// <summary>Druck von Folien, Handzetteln, Notizenseiten und der Gliederung.</summary>
    public sealed class PresentationPrinter : IDisposable
    {
        private readonly PresentationDocument _doc;
        private readonly PrintDocument _print = new PrintDocument();
        private List<int> _slides;
        private int _page;
        private List<Tuple<string, int, bool>> _outline;
        private int _outlinePos;

        public PrintWhat What = PrintWhat.Slides;
        public int HandoutsPerPage = 6;
        public bool Frame = true;
        public bool Grayscale;
        public List<int> Range;
        public bool CurrentOnly;
        public int CurrentIndex;
        public string Title = "";

        public PresentationPrinter(PresentationDocument doc)
        {
            _doc = doc;
            _print.BeginPrint += (s, e) => Begin();
            _print.QueryPageSettings += (s, e) => e.PageSettings.Landscape = What == PrintWhat.Slides && _doc.Width >= _doc.Height;
            _print.PrintPage += PrintPage;
        }

        public PrintDocument Document { get { return _print; } }
        public int SlideCount { get { return _doc.Slides.Count; } }

        /// <summary>Liest Bereichsangaben wie "1;3;5-8" (1-basiert) ein.</summary>
        public static List<int> ParseRange(string text, int count)
        {
            var result = new List<int>();
            if (string.IsNullOrWhiteSpace(text)) return null;
            foreach (var part in text.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var bits = part.Split('-');
                int a, b;
                if (bits.Length == 1 && int.TryParse(bits[0], out a)) b = a;
                else if (bits.Length == 2 && int.TryParse(bits[0], out a) && int.TryParse(bits[1], out b)) { }
                else return null;
                if (a > b) { var t = a; a = b; b = t; }
                for (int i = a; i <= b; i++) if (i >= 1 && i <= count && !result.Contains(i - 1)) result.Add(i - 1);
            }
            result.Sort();
            return result;
        }

        private void Begin()
        {
            if (CurrentOnly) _slides = new List<int> { Math.Max(0, Math.Min(_doc.Slides.Count - 1, CurrentIndex)) };
            else if (Range != null && Range.Count > 0) _slides = Range.ToList();
            else _slides = Enumerable.Range(0, _doc.Slides.Count).ToList();
            _page = 0;
            _outline = null;
            _outlinePos = 0;
            _print.DocumentName = string.IsNullOrEmpty(Title) ? "Präsentation" : Title;
            _print.DefaultPageSettings.Landscape = What == PrintWhat.Slides && _doc.Width >= _doc.Height;
        }

        private void DrawSlide(Graphics g, int index, RectangleF target)
        {
            // Seitenverhältnis wahren
            float aspect = _doc.Height / _doc.Width;
            var r = target;
            if (r.Height / r.Width > aspect) { float h = r.Width * aspect; r = new RectangleF(r.X, r.Y + (r.Height - h) / 2, r.Width, h); }
            else { float w = r.Height / aspect; r = new RectangleF(r.X + (r.Width - w) / 2, r.Y, w, r.Height); }
            int px = (int)Math.Min(2400, Math.Max(200, r.Width / 100f * 200));
            using (var bmp = SlideRenderer.RenderBitmap(_doc, _doc.Slides[index], px))
            {
                if (Grayscale)
                {
                    using (var ia = new ImageAttributes())
                    {
                        var cm = new ColorMatrix(new[]
                        {
                            new[] { 0.3f, 0.3f, 0.3f, 0, 0 }, new[] { 0.59f, 0.59f, 0.59f, 0, 0 }, new[] { 0.11f, 0.11f, 0.11f, 0, 0 },
                            new float[] { 0, 0, 0, 1, 0 }, new float[] { 0, 0, 0, 0, 1 }
                        });
                        ia.SetColorMatrix(cm);
                        g.DrawImage(bmp, Rectangle.Round(r), 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
                    }
                }
                else g.DrawImage(bmp, r);
            }
            if (Frame) using (var p = new Pen(Color.Black, 1f)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
        }

        private void Footer(Graphics g, Rectangle m, int pageNo)
        {
            using (var f = new Font("Arial", 9f))
            using (var sf = new StringFormat { Alignment = StringAlignment.Far })
                g.DrawString(pageNo.ToString(), f, Brushes.Black, new RectangleF(m.X, m.Bottom + 6, m.Width, 20), sf);
        }

        private void PrintPage(object sender, PrintPageEventArgs e)
        {
            var g = e.Graphics;
            var m = e.MarginBounds;
            switch (What)
            {
                case PrintWhat.Slides:
                    {
                        if (_slides.Count == 0) { e.HasMorePages = false; return; }
                        DrawSlide(g, _slides[_page], m);
                        _page++;
                        e.HasMorePages = _page < _slides.Count;
                    }
                    break;

                case PrintWhat.Handouts:
                    {
                        int per = Math.Max(1, HandoutsPerPage);
                        int cols = per <= 3 ? 1 : per == 9 ? 3 : 2;
                        int rows = per <= 3 ? per : (per + cols - 1) / cols;
                        using (var f = new Font("Arial", 10f, FontStyle.Bold))
                            g.DrawString(_print.DocumentName, f, Brushes.Black, m.X, m.Y - 30);
                        float gap = 24;
                        float areaW = per == 3 ? m.Width * 0.5f : m.Width;
                        float cw = (areaW - (cols - 1) * gap) / cols, ch = (m.Height - (rows - 1) * gap) / rows;
                        for (int k = 0; k < per; k++)
                        {
                            int idx = _page * per + k;
                            if (idx >= _slides.Count) break;
                            int col = k % cols, row = k / cols;
                            var cell = new RectangleF(m.X + col * (cw + gap), m.Y + row * (ch + gap), cw, ch);
                            DrawSlide(g, _slides[idx], cell);
                            if (per == 3)
                            {
                                using (var p = new Pen(Color.FromArgb(150, 150, 150)))
                                    for (float y = cell.Y + 12; y < cell.Bottom - 4; y += 22)
                                        g.DrawLine(p, m.X + areaW + gap, y, m.Right, y);
                            }
                        }
                        _page++;
                        Footer(g, m, _page);
                        e.HasMorePages = _page * per < _slides.Count;
                    }
                    break;

                case PrintWhat.Notes:
                    {
                        if (_slides.Count == 0) { e.HasMorePages = false; return; }
                        int idx = _slides[_page];
                        var top = new RectangleF(m.X + m.Width * 0.1f, m.Y, m.Width * 0.8f, m.Height * 0.45f);
                        DrawSlide(g, idx, top);
                        var notes = _doc.Slides[idx].Notes ?? "";
                        using (var f = new Font("Arial", 12f))
                            g.DrawString(notes.Replace("\n", Environment.NewLine), f, Brushes.Black, new RectangleF(m.X + m.Width * 0.08f, m.Y + m.Height * 0.5f, m.Width * 0.84f, m.Height * 0.48f));
                        _page++;
                        Footer(g, m, idx + 1);
                        e.HasMorePages = _page < _slides.Count;
                    }
                    break;

                case PrintWhat.Outline:
                    {
                        if (_outline == null)
                        {
                            _outline = new List<Tuple<string, int, bool>>();
                            foreach (var i in _slides)
                            {
                                var s = _doc.Slides[i];
                                _outline.Add(Tuple.Create((i + 1) + "   " + s.TitleText, 0, true));
                                foreach (var b in s.Elements.OfType<ShapeElement>().Where(x => LE.IsBodyLike(x) || x.Placeholder == PlaceholderKind.Subtitle))
                                    foreach (var p in b.Paragraphs.Where(p => !p.IsEmpty))
                                        _outline.Add(Tuple.Create("• " + p.Text.Replace("\v", " "), p.Level + 1, false));
                            }
                        }
                        float y = m.Y;
                        using (var bold = new Font("Arial", 12f, FontStyle.Bold))
                        using (var normal = new Font("Arial", 11f))
                        {
                            while (_outlinePos < _outline.Count)
                            {
                                var item = _outline[_outlinePos];
                                var f = item.Item3 ? bold : normal;
                                float x = m.X + item.Item2 * 24;
                                var size = g.MeasureString(item.Item1, f, (int)(m.Right - x));
                                if (y + size.Height > m.Bottom && y > m.Y) break;
                                if (item.Item3 && _outlinePos > 0) y += 6;
                                g.DrawString(item.Item1, f, Brushes.Black, new RectangleF(x, y, m.Right - x, size.Height + 2));
                                y += size.Height + 2;
                                _outlinePos++;
                            }
                        }
                        _page++;
                        Footer(g, m, _page);
                        e.HasMorePages = _outlinePos < _outline.Count;
                    }
                    break;
            }
        }

        public void Dispose() { _print.Dispose(); }
    }
}
