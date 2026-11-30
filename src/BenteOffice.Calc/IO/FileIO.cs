using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BenteOffice.Calc.Engine;
using BenteOffice.Calc.Model;
using ClosedXML.Excel;

namespace BenteOffice.Calc.IO
{
    public static class XlsxIO
    {
        // Excel-Spaltenbreite (Zeichen) ↔ Pixel (Arial 10 ≈ 7 px pro Zeichen + 5 px Rand)
        private static int WidthToPixels(double w) { return (int)Math.Round(w * 7 + 5); }
        private static double PixelsToWidth(int px) { return Math.Round(Math.Max(0, px - 5) / 7.0, 2); }

        public static Workbook Load(string path)
        {
            var book = new Workbook(0);
            using (var xl = new XLWorkbook(path))
            {
                foreach (var ws in xl.Worksheets)
                {
                    var sheet = new Sheet(book, ws.Name);
                    book.Sheets.Add(sheet);
                    sheet.ShowGridLines = ws.ShowGridLines;

                    foreach (var col in ws.ColumnsUsed())
                    {
                        if (col.ColumnNumber() > CellAddress.MaxCols) continue;
                        if (Math.Abs(col.Width - ws.ColumnWidth) > 0.05) sheet.ColWidths[col.ColumnNumber() - 1] = WidthToPixels(col.Width);
                    }

                    foreach (var xc in ws.CellsUsed(XLCellsUsedOptions.All))
                    {
                        int r = xc.Address.RowNumber - 1, c = xc.Address.ColumnNumber - 1;
                        if (r >= CellAddress.MaxRows || c >= CellAddress.MaxCols) continue;
                        var cell = new Cell();
                        try { cell.Style = ReadStyle(xc.Style); } catch { }
                        try
                        {
                            if (xc.HasFormula)
                            {
                                var f = xc.FormulaA1;
                                try
                                {
                                    cell.Formula = FormulaParser.Parse(f, FormulaDialect.Invariant);
                                    cell.Input = "=" + FormulaPrinter.Print(cell.Formula, FormulaDialect.Local);
                                }
                                catch (FormulaSyntaxException)
                                {
                                    cell.Formula = null;
                                    cell.Input = "'=" + f;
                                    cell.Value = "=" + f;
                                }
                            }
                            else
                            {
                                var v = xc.Value;
                                if (v is string && ((string)v).Length == 0) v = null;
                                if (v is DateTime) cell.Value = ((DateTime)v).ToOADate();
                                else if (v is TimeSpan) cell.Value = ((TimeSpan)v).TotalDays;
                                else if (v is bool) cell.Value = v;
                                else if (v is string) cell.Value = v;
                                else if (v != null) cell.Value = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                                cell.Input = InputFor(cell.Value, cell.Style);
                            }
                        }
                        catch
                        {
                            cell.Value = null;
                        }
                        if (!cell.IsEmpty || !cell.Style.IsDefault) sheet.SetCell(r, c, cell);
                    }
                    // Zeilenhöhen nur für benutzerdefinierte Zeilen
                    foreach (var row in ws.RowsUsed())
                    {
                        int rn = row.RowNumber() - 1;
                        if (rn >= CellAddress.MaxRows) continue;
                        var h = (int)Math.Round(row.Height * 96 / 72.0);
                        if (h > 0 && Math.Abs(row.Height - ws.RowHeight) > 0.5) sheet.RowHeights[rn] = h;
                    }
                }
            }
            if (book.Sheets.Count == 0) book.Sheets.Add(new Sheet(book, "Tabelle1"));
            book.Recalculate();
            return book;
        }

        /// <summary>Eingabetext, wie ihn ein Benutzer für diesen Wert eintippen würde.</summary>
        public static string InputFor(object value, CellStyle st)
        {
            if (value == null) return null;
            if (value is string)
            {
                var s = (string)value;
                string fmt;
                var parsed = Workbook.ParseConstant(s, out fmt);
                return parsed is string && !s.StartsWith("=") ? s : "'" + s;
            }
            if (value is bool) return (bool)value ? "WAHR" : "FALSCH";
            if (value is double)
            {
                var d = (double)value;
                if (NumberFormatter.IsDateFormat(st.NumberFormat))
                {
                    try
                    {
                        var dt = DateTime.FromOADate(d);
                        if (dt.TimeOfDay == TimeSpan.Zero) return dt.ToString("dd.MM.yyyy", CultureInfo.CurrentCulture);
                        if (d < 1) return dt.ToString("HH:mm:ss", CultureInfo.CurrentCulture);
                        return dt.ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.CurrentCulture);
                    }
                    catch { }
                }
                if (st.NumberFormat.Contains("%")) return (d * 100).ToString("R", CultureInfo.CurrentCulture) + "%";
                return d.ToString("R", CultureInfo.CurrentCulture);
            }
            var e = value as CalcError;
            return e != null ? e.Code : value.ToString();
        }

        private static CellStyle ReadStyle(IXLStyle s)
        {
            var st = CellStyle.Default;
            if (!string.IsNullOrEmpty(s.Font.FontName)) st = st.WithFont(s.Font.FontName);
            if (s.Font.FontSize > 0) st = st.WithSize((float)s.Font.FontSize);
            if (s.Font.Bold) st = st.WithBold(true);
            if (s.Font.Italic) st = st.WithItalic(true);
            if (s.Font.Underline != XLFontUnderlineValues.None) st = st.WithUnderline(true);
            var fc = ToColor(s.Font.FontColor);
            if (!fc.IsEmpty && fc.ToArgb() != Color.Black.ToArgb()) st = st.WithForeColor(fc);
            if (s.Fill.PatternType != XLFillPatternValues.None)
            {
                var bc = ToColor(s.Fill.BackgroundColor);
                if (bc.IsEmpty || bc.ToArgb() == Color.White.ToArgb()) bc = ToColor(s.Fill.PatternColor);
                if (!bc.IsEmpty && bc.A > 0) st = st.WithBackColor(Color.FromArgb(255, bc));
            }
            switch (s.Alignment.Horizontal)
            {
                case XLAlignmentHorizontalValues.Left: st = st.WithHAlign(HAlign.Left); break;
                case XLAlignmentHorizontalValues.Center:
                case XLAlignmentHorizontalValues.CenterContinuous: st = st.WithHAlign(HAlign.Center); break;
                case XLAlignmentHorizontalValues.Right: st = st.WithHAlign(HAlign.Right); break;
            }
            switch (s.Alignment.Vertical)
            {
                case XLAlignmentVerticalValues.Top: st = st.WithVAlign(VAlign.Top); break;
                case XLAlignmentVerticalValues.Center: st = st.WithVAlign(VAlign.Center); break;
            }
            if (s.Alignment.WrapText) st = st.WithWrap(true);
            var nf = s.NumberFormat.Format;
            if (string.IsNullOrEmpty(nf)) nf = BuiltInFormat(s.NumberFormat.NumberFormatId);
            if (!string.IsNullOrEmpty(nf)) st = st.WithNumberFormat(nf);
            var b = Borders.None;
            if (s.Border.TopBorder != XLBorderStyleValues.None) b |= Borders.Top;
            if (s.Border.BottomBorder != XLBorderStyleValues.None) b |= Borders.Bottom;
            if (s.Border.LeftBorder != XLBorderStyleValues.None) b |= Borders.Left;
            if (s.Border.RightBorder != XLBorderStyleValues.None) b |= Borders.Right;
            if (b != Borders.None) st = st.WithBorders(b);
            return st;
        }

        private static string BuiltInFormat(int id)
        {
            switch (id)
            {
                case 1: return "0";
                case 2: return "0.00";
                case 3: return "#,##0";
                case 4: return "#,##0.00";
                case 5: case 7: return "#,##0.00 €";
                case 6: case 8: return "#,##0.00 €";
                case 9: return "0%";
                case 10: return "0.00%";
                case 11: return "0.00E+00";
                case 14: return "dd.mm.yyyy";
                case 15: return "dd. mmm yy";
                case 16: return "dd. mmm";
                case 17: return "mmm yy";
                case 18: return "h:mm AM/PM";
                case 20: return "hh:mm";
                case 21: return "hh:mm:ss";
                case 22: return "dd.mm.yyyy hh:mm";
                case 49: return "@";
                default: return "General";
            }
        }

        private static Color ToColor(XLColor c)
        {
            try
            {
                if (c == null) return Color.Empty;
                if (c.ColorType == XLColorType.Color) return c.Color;
                if (c.ColorType == XLColorType.Indexed)
                {
                    if (c.Indexed == 64) return Color.Empty; // System-Vordergrund
                    return c.Color;
                }
                return Color.Empty; // Designfarben werden nicht aufgelöst
            }
            catch
            {
                return Color.Empty;
            }
        }

        public static void Save(Workbook book, string path)
        {
            using (var xl = new XLWorkbook())
            {
                foreach (var sheet in book.Sheets)
                {
                    var ws = xl.Worksheets.Add(sheet.Name);
                    ws.ShowGridLines = sheet.ShowGridLines;
                    foreach (var kv in sheet.ColWidths) ws.Column(kv.Key + 1).Width = PixelsToWidth(kv.Value);
                    foreach (var kv in sheet.RowHeights) ws.Row(kv.Key + 1).Height = kv.Value * 72.0 / 96.0;

                    foreach (var kv in sheet.AllCells)
                    {
                        int r = CellAddress.KeyRow(kv.Key), c = CellAddress.KeyCol(kv.Key);
                        var cell = kv.Value;
                        var xc = ws.Cell(r + 1, c + 1);
                        if (cell.Formula != null)
                        {
                            xc.FormulaA1 = FormulaPrinter.Print(cell.Formula, FormulaDialect.Invariant);
                        }
                        else if (cell.Value is double) xc.Value = (double)cell.Value;
                        else if (cell.Value is bool) xc.Value = (bool)cell.Value;
                        else if (cell.Value is string)
                        {
                            xc.SetValue((string)cell.Value);
                            xc.DataType = XLDataType.Text;
                        }
                        else if (cell.Value is CalcError) xc.Value = ((CalcError)cell.Value).EnglishCode;
                        WriteStyle(xc.Style, cell.Style);
                    }
                }
                xl.SaveAs(path);
            }
        }

        private static void WriteStyle(IXLStyle s, CellStyle st)
        {
            if (st.IsDefault) return;
            if (st.FontName != CellStyle.DefaultFont) s.Font.FontName = st.FontName;
            if (st.FontSize != CellStyle.DefaultSize) s.Font.FontSize = st.FontSize;
            if (st.Bold) s.Font.Bold = true;
            if (st.Italic) s.Font.Italic = true;
            if (st.Underline) s.Font.Underline = XLFontUnderlineValues.Single;
            if (!st.ForeColor.IsEmpty) s.Font.FontColor = XLColor.FromColor(st.ForeColor);
            if (!st.BackColor.IsEmpty) s.Fill.BackgroundColor = XLColor.FromColor(st.BackColor);
            switch (st.HAlign)
            {
                case HAlign.Left: s.Alignment.Horizontal = XLAlignmentHorizontalValues.Left; break;
                case HAlign.Center: s.Alignment.Horizontal = XLAlignmentHorizontalValues.Center; break;
                case HAlign.Right: s.Alignment.Horizontal = XLAlignmentHorizontalValues.Right; break;
            }
            switch (st.VAlign)
            {
                case VAlign.Top: s.Alignment.Vertical = XLAlignmentVerticalValues.Top; break;
                case VAlign.Center: s.Alignment.Vertical = XLAlignmentVerticalValues.Center; break;
            }
            if (st.Wrap) s.Alignment.WrapText = true;
            if (st.NumberFormat != "General") s.NumberFormat.Format = st.NumberFormat;
            if ((st.Borders & Borders.Top) != 0) s.Border.TopBorder = XLBorderStyleValues.Thin;
            if ((st.Borders & Borders.Bottom) != 0) s.Border.BottomBorder = XLBorderStyleValues.Thin;
            if ((st.Borders & Borders.Left) != 0) s.Border.LeftBorder = XLBorderStyleValues.Thin;
            if ((st.Borders & Borders.Right) != 0) s.Border.RightBorder = XLBorderStyleValues.Thin;
        }
    }

    public static class CsvIO
    {
        public static Workbook Load(string path)
        {
            var book = new Workbook(1);
            var sheet = book.Sheets[0];
            sheet.Name = SafeSheetName(Path.GetFileNameWithoutExtension(path));
            var text = File.ReadAllText(path, DetectEncoding(path));
            char sep = DetectSeparator(text);
            int row = 0;
            foreach (var fields in Parse(text, sep))
            {
                if (row >= CellAddress.MaxRows) break;
                for (int c = 0; c < fields.Count && c < CellAddress.MaxCols; c++)
                {
                    var f = fields[c];
                    if (f.Length == 0) continue;
                    try { book.SetInput(sheet, row, c, f); }
                    catch (FormulaSyntaxException) { book.SetInput(sheet, row, c, "'" + f); }
                }
                row++;
            }
            book.Recalculate();
            return book;
        }

        private static Encoding DetectEncoding(string path)
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return Encoding.UTF8;
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode;
            // gültiges UTF-8?
            try
            {
                new UTF8Encoding(false, true).GetString(bytes);
                return Encoding.UTF8;
            }
            catch (DecoderFallbackException)
            {
                return Encoding.GetEncoding(1252);
            }
        }

        public static string SafeSheetName(string n)
        {
            foreach (var ch in new[] { ':', '\\', '/', '?', '*', '[', ']' }) n = n.Replace(ch, '_');
            if (n.Length > 31) n = n.Substring(0, 31);
            return n.Length == 0 ? "Tabelle1" : n;
        }

        private static char DetectSeparator(string text)
        {
            var firstLine = text.Split('\n')[0];
            int semi = firstLine.Count(c => c == ';'), comma = firstLine.Count(c => c == ','), tab = firstLine.Count(c => c == '\t');
            if (tab > semi && tab > comma) return '\t';
            if (comma > semi && CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator != ",") return ',';
            if (comma > 0 && semi == 0) return ',';
            return ';';
        }

        public static IEnumerable<List<string>> Parse(string text, char sep)
        {
            var fields = new List<string>();
            var sb = new StringBuilder();
            bool quoted = false;
            int i = 0;
            while (i < text.Length)
            {
                char ch = text[i];
                if (quoted)
                {
                    if (ch == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i += 2; continue; }
                        quoted = false; i++; continue;
                    }
                    sb.Append(ch); i++; continue;
                }
                if (ch == '"' && sb.Length == 0) { quoted = true; i++; continue; }
                if (ch == sep) { fields.Add(sb.ToString()); sb.Clear(); i++; continue; }
                if (ch == '\r' || ch == '\n')
                {
                    fields.Add(sb.ToString()); sb.Clear();
                    yield return fields;
                    fields = new List<string>();
                    if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    i++;
                    continue;
                }
                sb.Append(ch); i++;
            }
            if (sb.Length > 0 || fields.Count > 0)
            {
                fields.Add(sb.ToString());
                yield return fields;
            }
        }

        /// <summary>Speichert das Blatt als CSV (Semikolon, UTF-8 mit BOM). Formeln werden als Werte gespeichert.</summary>
        public static void Save(Sheet sheet, string path)
        {
            var sb = new StringBuilder();
            int maxR = sheet.MaxRow, maxC = sheet.MaxCol;
            for (int r = 0; r <= maxR; r++)
            {
                for (int c = 0; c <= maxC; c++)
                {
                    if (c > 0) sb.Append(';');
                    var cell = sheet.GetCell(r, c);
                    if (cell == null || cell.Value == null) continue;
                    sb.Append(Quote(NumberFormatter.Format(cell.Value, cell.Style.NumberFormat)));
                }
                sb.Append("\r\n");
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        public static string Quote(string s)
        {
            if (s.IndexOfAny(new[] { ';', '"', '\n', '\r' }) < 0) return s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
    }
}
