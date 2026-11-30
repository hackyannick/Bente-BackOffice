using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.Windows.Forms;
using BenteOffice.Calc.Engine;
using BenteOffice.Calc.Model;

namespace BenteOffice.Calc.UI
{
    /// <summary>Druckt den belegten Bereich (oder die Auswahl) eines Blatts, seitenweise erst nach unten, dann nach rechts.</summary>
    public class SheetPrinter : IDisposable
    {
        private readonly Sheet _sheet;
        private readonly SheetView _view;
        private CellRange _range;
        private List<Tuple<int, int, int, int>> _pages;
        private int _pageIndex;

        public PrintDocument Document { get; private set; }
        public bool PrintGridLines { get; set; }
        public bool PrintHeadings { get; set; }

        public SheetPrinter(Sheet sheet, SheetView view, PageSettings settings)
        {
            _sheet = sheet;
            _view = view;
            PrintGridLines = true;
            Document = new PrintDocument { DocumentName = sheet.Name };
            if (settings != null) Document.DefaultPageSettings = (PageSettings)settings.Clone();
            Document.BeginPrint += OnBeginPrint;
            Document.PrintPage += OnPrintPage;
        }

        public CellRange? PrintRange { get; set; }

        // Pixel (96 dpi) → 1/100 Zoll
        private float ColW(int c) { return _sheet.GetColWidth(c) * 100f / 96f; }
        private float RowH(int r) { return _sheet.GetRowHeight(r) * 100f / 96f; }

        private void OnBeginPrint(object sender, PrintEventArgs e)
        {
            _pageIndex = 0;
            var used = PrintRange ?? _sheet.UsedRange ?? new CellRange(0, 0, 0, 0);
            _range = used;
            var bounds = Document.DefaultPageSettings.Bounds;
            var m = Document.DefaultPageSettings.Margins;
            float pageW = bounds.Width - m.Left - m.Right - (PrintHeadings ? 30 : 0);
            float pageH = bounds.Height - m.Top - m.Bottom - 40 - (PrintHeadings ? 14 : 0);

            var colBreaks = Breaks(_range.C1, _range.C2, pageW, ColW);
            var rowBreaks = Breaks(_range.R1, _range.R2, pageH, RowH);
            _pages = new List<Tuple<int, int, int, int>>();
            foreach (var cb in colBreaks)
                foreach (var rb in rowBreaks)
                    _pages.Add(Tuple.Create(rb.Item1, cb.Item1, rb.Item2, cb.Item2));
        }

        private static List<Tuple<int, int>> Breaks(int from, int to, float size, Func<int, float> measure)
        {
            var list = new List<Tuple<int, int>>();
            int start = from;
            float acc = 0;
            for (int i = from; i <= to; i++)
            {
                float w = measure(i);
                if (acc + w > size && i > start)
                {
                    list.Add(Tuple.Create(start, i - 1));
                    start = i; acc = 0;
                }
                acc += w;
            }
            list.Add(Tuple.Create(start, to));
            return list;
        }

        private void OnPrintPage(object sender, PrintPageEventArgs e)
        {
            var g = e.Graphics;
            var m = e.MarginBounds;
            var p = _pages[_pageIndex];
            int r1 = p.Item1, c1 = p.Item2, r2 = p.Item3, c2 = p.Item4;
            float x0 = m.Left + (PrintHeadings ? 30 : 0), y0 = m.Top + (PrintHeadings ? 14 : 0);

            using (var headFont = new Font("Arial", 8f))
            using (var gridPen = new Pen(Color.FromArgb(160, 160, 160), 0.5f))
            using (var borderPen = new Pen(Color.Black, 1f))
            {
                // Überschriften
                if (PrintHeadings)
                {
                    float x = x0;
                    for (int c = c1; c <= c2; c++)
                    {
                        var rc = new RectangleF(x, m.Top, ColW(c), 14);
                        g.FillRectangle(Brushes.Gainsboro, rc);
                        g.DrawRectangle(gridPen, rc.X, rc.Y, rc.Width, rc.Height);
                        TextRenderer.DrawText(g, CellAddress.ColumnName(c), headFont, Rectangle.Round(rc), Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                        x += ColW(c);
                    }
                    float y = y0;
                    for (int r = r1; r <= r2; r++)
                    {
                        var rr = new RectangleF(m.Left, y, 30, RowH(r));
                        g.FillRectangle(Brushes.Gainsboro, rr);
                        g.DrawRectangle(gridPen, rr.X, rr.Y, rr.Width, rr.Height);
                        TextRenderer.DrawText(g, (r + 1).ToString(), headFont, Rectangle.Round(rr), Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                        y += RowH(r);
                    }
                }

                float cy = y0;
                for (int r = r1; r <= r2; r++)
                {
                    float cx = x0, h = RowH(r);
                    for (int c = c1; c <= c2; c++)
                    {
                        float w = ColW(c);
                        var rect = new RectangleF(cx, cy, w, h);
                        var cell = _sheet.GetCell(r, c);
                        var st = cell != null ? cell.Style : CellStyle.Default;
                        if (!st.BackColor.IsEmpty) using (var b = new SolidBrush(st.BackColor)) g.FillRectangle(b, rect);
                        if (PrintGridLines) g.DrawRectangle(gridPen, rect.X, rect.Y, rect.Width, rect.Height);
                        if (cell != null && cell.Value != null)
                        {
                            var text = NumberFormatter.Format(cell.Value, st.NumberFormat);
                            var align = st.HAlign;
                            if (align == HAlign.General) align = cell.Value is double ? HAlign.Right : cell.Value is string ? HAlign.Left : HAlign.Center;
                            using (var f = new Font(st.FontName, st.FontSize, st.FontStyle))
                            using (var b = new SolidBrush(st.ForeColor.IsEmpty ? Color.Black : st.ForeColor))
                            using (var sf = new StringFormat())
                            {
                                sf.Alignment = align == HAlign.Right ? StringAlignment.Far : align == HAlign.Center ? StringAlignment.Center : StringAlignment.Near;
                                sf.LineAlignment = st.VAlign == VAlign.Top ? StringAlignment.Near : st.VAlign == VAlign.Center ? StringAlignment.Center : StringAlignment.Far;
                                if (!st.Wrap) sf.FormatFlags |= StringFormatFlags.NoWrap;
                                sf.Trimming = StringTrimming.None;
                                var tr = new RectangleF(rect.X + 1.5f, rect.Y + 0.5f, rect.Width - 3, rect.Height - 1);
                                // Text darf in leere Nachbarzellen rechts überlaufen
                                if (cell.Value is string && align == HAlign.Left && !st.Wrap)
                                {
                                    int nc = c + 1;
                                    float extra = 0;
                                    while (nc <= c2)
                                    {
                                        var n = _sheet.GetCell(r, nc);
                                        if (n != null && !n.IsEmpty) break;
                                        extra += ColW(nc); nc++;
                                    }
                                    tr.Width += extra;
                                }
                                var clip = g.Clip;
                                g.SetClip(tr);
                                g.DrawString(text, f, b, tr, sf);
                                g.Clip = clip;
                            }
                        }
                        if (st.Borders != Borders.None)
                        {
                            if ((st.Borders & Borders.Top) != 0) g.DrawLine(borderPen, rect.Left, rect.Top, rect.Right, rect.Top);
                            if ((st.Borders & Borders.Bottom) != 0) g.DrawLine(borderPen, rect.Left, rect.Bottom, rect.Right, rect.Bottom);
                            if ((st.Borders & Borders.Left) != 0) g.DrawLine(borderPen, rect.Left, rect.Top, rect.Left, rect.Bottom);
                            if ((st.Borders & Borders.Right) != 0) g.DrawLine(borderPen, rect.Right, rect.Top, rect.Right, rect.Bottom);
                        }
                        cx += w;
                    }
                    cy += h;
                }

                // Fußzeile
                using (var ff = new Font("Arial", 8f))
                {
                    var footer = "Seite " + (_pageIndex + 1) + " von " + _pages.Count;
                    var sz = g.MeasureString(footer, ff);
                    g.DrawString(footer, ff, Brushes.Black, m.Left + (m.Width - sz.Width) / 2, m.Bottom + 10);
                    g.DrawString(_sheet.Name, ff, Brushes.Black, m.Left, m.Top - 20);
                }
            }

            _pageIndex++;
            e.HasMorePages = _pageIndex < _pages.Count;
        }

        public void Dispose() { Document.Dispose(); }
    }
}
