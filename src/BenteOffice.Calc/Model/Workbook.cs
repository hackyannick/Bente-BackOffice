using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using BenteOffice.Calc.Engine;

namespace BenteOffice.Calc.Model
{
    public sealed class Workbook
    {
        public readonly List<Sheet> Sheets = new List<Sheet>();
        public bool HasCircularReference { get; private set; }

        public Workbook(int sheetCount = 3)
        {
            for (int i = 1; i <= sheetCount; i++) Sheets.Add(new Sheet(this, "Tabelle" + i));
        }

        public Sheet GetSheet(string name)
        {
            foreach (var s in Sheets) if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) return s;
            return null;
        }

        public string NewSheetName()
        {
            int i = Sheets.Count + 1;
            while (GetSheet("Tabelle" + i) != null) i++;
            return "Tabelle" + i;
        }

        // ================= Eingabe =================

        /// <summary>Übernimmt einen Eingabetext in eine Zelle (Konstante oder Formel).</summary>
        public void SetInput(Sheet sheet, int row, int col, string text)
        {
            var cell = sheet.GetCell(row, col);
            if (string.IsNullOrEmpty(text))
            {
                if (cell != null)
                {
                    cell.Input = null; cell.Formula = null; cell.Value = null;
                    sheet.RemoveIfEmpty(row, col);
                }
                return;
            }
            cell = sheet.GetOrCreate(row, col);
            ApplyInput(cell, text);
        }

        public static void ApplyInput(Cell cell, string text)
        {
            cell.Formula = null;
            cell.Input = text;
            if (text.Length > 1 && text[0] == '=' )
            {
                try
                {
                    cell.Formula = FormulaParser.Parse(text, FormulaDialect.Local);
                    cell.Input = "=" + FormulaPrinter.Print(cell.Formula, FormulaDialect.Local);
                    cell.Value = null;
                    if (cell.Style.NumberFormat == "General")
                    {
                        var f = cell.Formula as FuncNode;
                        if (f != null && f.Name == "TODAY") cell.Style = cell.Style.WithNumberFormat("dd.mm.yyyy");
                        if (f != null && f.Name == "NOW") cell.Style = cell.Style.WithNumberFormat("dd.mm.yyyy hh:mm");
                    }
                }
                catch (FormulaSyntaxException)
                {
                    throw;
                }
                return;
            }
            string fmt;
            cell.Value = ParseConstant(text, out fmt);
            if (fmt != null && cell.Style.NumberFormat == "General") cell.Style = cell.Style.WithNumberFormat(fmt);
        }

        private static readonly Regex DateRx = new Regex(@"^(\d{1,2})\.(\d{1,2})\.(\d{2}|\d{4})?$");
        private static readonly Regex TimeRx = new Regex(@"^(\d{1,2}):(\d{2})(:(\d{2}))?$");

        /// <summary>Erkennt Zahlen, Prozent, Währung, Datum, Uhrzeit und Wahrheitswerte.</summary>
        public static object ParseConstant(string text, out string format)
        {
            format = null;
            var t = text.Trim();
            if (text.StartsWith("'")) return text.Substring(1);
            if (t.Length == 0) return text;

            var up = t.ToUpperInvariant();
            if (up == "WAHR" || up == "TRUE") return true;
            if (up == "FALSCH" || up == "FALSE") return false;

            var err = CalcError.FromCode(t);
            if (err != null) return err;

            var m = DateRx.Match(t);
            if (m.Success)
            {
                int d = int.Parse(m.Groups[1].Value), mo = int.Parse(m.Groups[2].Value);
                int y = m.Groups[3].Success && m.Groups[3].Value.Length > 0 ? int.Parse(m.Groups[3].Value) : DateTime.Today.Year;
                if (y < 100) y += y < 30 ? 2000 : 1900;
                if (mo >= 1 && mo <= 12 && d >= 1 && d <= DateTime.DaysInMonth(y, mo))
                {
                    format = "dd.mm.yyyy";
                    return new DateTime(y, mo, d).ToOADate();
                }
            }
            m = TimeRx.Match(t);
            if (m.Success)
            {
                int h = int.Parse(m.Groups[1].Value), mi = int.Parse(m.Groups[2].Value);
                int s = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : 0;
                if (h < 24 && mi < 60 && s < 60)
                {
                    format = m.Groups[4].Success ? "hh:mm:ss" : "hh:mm";
                    return (h * 3600 + mi * 60 + s) / 86400.0;
                }
            }

            var culture = CultureInfo.CurrentCulture;
            string numText = t;
            bool percent = false, currency = false;
            if (numText.EndsWith("%")) { percent = true; numText = numText.Substring(0, numText.Length - 1).Trim(); }
            else if (numText.EndsWith("€")) { currency = true; numText = numText.Substring(0, numText.Length - 1).Trim(); }
            else if (numText.StartsWith("€")) { currency = true; numText = numText.Substring(1).Trim(); }

            double v;
            if (TryParseNumber(numText, out v))
            {
                if (percent) { v /= 100; format = Math.Abs(v * 100 - Math.Round(v * 100)) > 1e-9 ? "0.00%" : "0%"; }
                else if (currency) format = "#,##0.00 €";
                else if (Regex.IsMatch(numText, @"^[-+]?\d{1,3}(" + Regex.Escape(culture.NumberFormat.NumberGroupSeparator) + @"\d{3})+(" + Regex.Escape(culture.NumberFormat.NumberDecimalSeparator) + @"\d*)?$"))
                    format = numText.Contains(culture.NumberFormat.NumberDecimalSeparator) ? "#,##0.00" : "#,##0";
                return v;
            }
            return text;
        }

        public static bool TryParseNumber(string s, out double v)
        {
            var culture = CultureInfo.CurrentCulture;
            var nf = culture.NumberFormat;
            // Punkt als Dezimaltrennzeichen zusätzlich zulassen (z. B. "3.14"), sofern es keine Tausendergruppe ist
            if (nf.NumberDecimalSeparator != "." && s.IndexOf('.') >= 0 && s.IndexOf(nf.NumberDecimalSeparator, StringComparison.Ordinal) < 0 && s.Count(ch => ch == '.') == 1)
            {
                var parts = s.Split('.');
                if (parts[1].Length != 3 || parts[0].TrimStart('-', '+').Length == 0 || parts[0].TrimStart('-', '+') == "0")
                    return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
            }
            return double.TryParse(s, NumberStyles.Float | NumberStyles.AllowThousands, culture, out v);
        }

        // ================= Berechnung =================

        public object EvaluateCell(Sheet sheet, Cell cell)
        {
            if (cell.Formula == null) return cell.Value;
            if (cell.CalcState == 2) return cell.Value;
            if (cell.CalcState == 1)
            {
                HasCircularReference = true;
                return CalcError.Circular;
            }
            cell.CalcState = 1;
            object v;
            try
            {
                v = new Evaluator(this, sheet).EvalTop(cell.Formula);
            }
            catch (Exception)
            {
                v = CalcError.Value;
            }
            cell.Value = v;
            cell.CalcState = 2;
            return v;
        }

        /// <summary>Berechnet alle Formeln neu (in einem Thread mit großem Stack, damit lange Bezugsketten funktionieren).</summary>
        public void Recalculate()
        {
            Exception error = null;
            var th = new Thread(() =>
            {
                try { RecalcCore(); }
                catch (Exception ex) { error = ex; }
            }, 256 * 1024 * 1024);
            th.CurrentCulture = Thread.CurrentThread.CurrentCulture;
            th.Start();
            th.Join();
            if (error != null) throw new InvalidOperationException("Fehler bei der Berechnung", error);
        }

        private void RecalcCore()
        {
            HasCircularReference = false;
            var work = new List<KeyValuePair<Sheet, List<KeyValuePair<long, Cell>>>>();
            foreach (var s in Sheets)
            {
                var list = s.AllCells.Where(kv => kv.Value.Formula != null).OrderBy(kv => kv.Key).ToList();
                foreach (var kv in list) kv.Value.CalcState = 0;
                work.Add(new KeyValuePair<Sheet, List<KeyValuePair<long, Cell>>>(s, list));
            }
            foreach (var w in work)
                foreach (var kv in w.Value)
                    EvaluateCell(w.Key, kv.Value);
        }

        // ================= Bezugsanpassungen =================

        /// <summary>Wendet eine Umschreibung auf alle Formeln aller Blätter an.</summary>
        private void RewriteAll(Func<Sheet, Node, Node> rewrite)
        {
            foreach (var s in Sheets)
                foreach (var kv in s.AllCells)
                {
                    var c = kv.Value;
                    if (c.Formula == null) continue;
                    var sheet = s;
                    var n = AstWalker.Rewrite(c.Formula, node => rewrite(sheet, node));
                    c.Formula = n;
                    c.Input = "=" + FormulaPrinter.Print(n, FormulaDialect.Local);
                }
        }

        private static bool Targets(RefNode r, Sheet owner, Sheet target)
        {
            if (r.Sheet == null) return owner == target;
            return string.Equals(r.Sheet, target.Name, StringComparison.OrdinalIgnoreCase);
        }

        public void InsertRows(Sheet sheet, int at, int count)
        {
            sheet.ShiftCells((r, c) => r >= at ? (r + count < CellAddress.MaxRows ? (long?)CellAddress.Key(r + count, c) : null) : CellAddress.Key(r, c));
            sheet.RowHeights = Sheet.ShiftDict(sheet.RowHeights, at, count);
            RewriteAll((owner, n) => ShiftLines(owner, n, sheet, at, count, true));
        }

        public void DeleteRows(Sheet sheet, int at, int count)
        {
            sheet.ShiftCells((r, c) => r < at ? CellAddress.Key(r, c) : r >= at + count ? (long?)CellAddress.Key(r - count, c) : null);
            sheet.RowHeights = Sheet.ShiftDict(sheet.RowHeights, at, -count);
            RewriteAll((owner, n) => ShiftLines(owner, n, sheet, at, -count, true));
        }

        public void InsertColumns(Sheet sheet, int at, int count)
        {
            sheet.ShiftCells((r, c) => c >= at ? (c + count < CellAddress.MaxCols ? (long?)CellAddress.Key(r, c + count) : null) : CellAddress.Key(r, c));
            sheet.ColWidths = Sheet.ShiftDict(sheet.ColWidths, at, count);
            RewriteAll((owner, n) => ShiftLines(owner, n, sheet, at, count, false));
        }

        public void DeleteColumns(Sheet sheet, int at, int count)
        {
            sheet.ShiftCells((r, c) => c < at ? CellAddress.Key(r, c) : c >= at + count ? (long?)CellAddress.Key(r, c - count) : null);
            sheet.ColWidths = Sheet.ShiftDict(sheet.ColWidths, at, -count);
            RewriteAll((owner, n) => ShiftLines(owner, n, sheet, at, -count, false));
        }

        /// <summary>Verschiebt Zeilen (rows=true) bzw. Spalten ab 'at' um 'delta' (negativ = Löschen).</summary>
        private static Node ShiftLines(Sheet owner, Node n, Sheet target, int at, int delta, bool rows)
        {
            int max = rows ? CellAddress.MaxRows : CellAddress.MaxCols;
            var r = n as RefNode;
            if (r != null)
            {
                if (!Targets(r, owner, target)) return n;
                if (rows && r.WholeColumn) return n;
                int v = rows ? r.Row : r.Col;
                if (delta > 0)
                {
                    if (v >= at) v += delta;
                    if (v >= max) return new ErrorNode(CalcError.Ref);
                }
                else
                {
                    int cnt = -delta;
                    if (v >= at && v < at + cnt) return new ErrorNode(CalcError.Ref);
                    if (v >= at + cnt) v -= cnt;
                }
                var nr = (RefNode)r.Clone();
                if (rows) nr.Row = v; else nr.Col = v;
                return nr;
            }
            var rg = n as RangeNode;
            if (rg != null)
            {
                if (!Targets(rg.From, owner, target)) return n;
                if (rows && rg.From.WholeColumn) return n;
                int a = rows ? rg.From.Row : rg.From.Col;
                int b = rows ? rg.To.Row : rg.To.Col;
                if (delta > 0)
                {
                    if (a >= at) a += delta;
                    if (b >= at) b += delta;
                    if (b >= max) b = max - 1;
                    if (a >= max) return new ErrorNode(CalcError.Ref);
                }
                else
                {
                    int cnt = -delta, end = at + cnt - 1;
                    if (a >= at && a <= end) a = at; else if (a > end) a -= cnt;
                    if (b >= at && b <= end) b = at - 1; else if (b > end) b -= cnt;
                    if (b < a) return new ErrorNode(CalcError.Ref);
                }
                var nrg = (RangeNode)rg.Clone();
                if (rows) { nrg.From.Row = a; nrg.To.Row = b; } else { nrg.From.Col = a; nrg.To.Col = b; }
                return nrg;
            }
            return n;
        }

        public void RenameSheet(Sheet sheet, string newName)
        {
            var old = sheet.Name;
            RewriteAll((owner, n) =>
            {
                var r = n as RefNode;
                if (r != null && r.Sheet != null && string.Equals(r.Sheet, old, StringComparison.OrdinalIgnoreCase))
                {
                    var nr = (RefNode)r.Clone(); nr.Sheet = newName; return nr;
                }
                var rg = n as RangeNode;
                if (rg != null && rg.From.Sheet != null && string.Equals(rg.From.Sheet, old, StringComparison.OrdinalIgnoreCase))
                {
                    var nrg = (RangeNode)rg.Clone(); nrg.From.Sheet = newName; nrg.To.Sheet = newName; return nrg;
                }
                return n;
            });
            sheet.Name = newName;
        }

        public void DeleteSheet(Sheet sheet)
        {
            Sheets.Remove(sheet);
            var name = sheet.Name;
            RewriteAll((owner, n) =>
            {
                var r = n as RefNode;
                if (r != null && r.Sheet != null && string.Equals(r.Sheet, name, StringComparison.OrdinalIgnoreCase)) return new ErrorNode(CalcError.Ref);
                var rg = n as RangeNode;
                if (rg != null && rg.From.Sheet != null && string.Equals(rg.From.Sheet, name, StringComparison.OrdinalIgnoreCase)) return new ErrorNode(CalcError.Ref);
                return n;
            });
        }

        /// <summary>Kopie einer Formel, relativ verschoben um dr/dc (für Kopieren/Ausfüllen).</summary>
        public static Node ShiftFormula(Node formula, int dr, int dc)
        {
            return AstWalker.Rewrite(formula.Clone(), n =>
            {
                var r = n as RefNode;
                if (r != null) return ShiftRef(r, dr, dc) ?? (Node)new ErrorNode(CalcError.Ref);
                var rg = n as RangeNode;
                if (rg != null)
                {
                    var a = ShiftRef(rg.From, dr, dc);
                    var b = ShiftRef(rg.To, dr, dc);
                    if (a == null || b == null) return new ErrorNode(CalcError.Ref);
                    return new RangeNode { From = a, To = b };
                }
                return n;
            });
        }

        private static RefNode ShiftRef(RefNode r, int dr, int dc)
        {
            var n = (RefNode)r.Clone();
            if (!n.AbsRow && !n.WholeColumn) n.Row += dr;
            if (!n.AbsCol) n.Col += dc;
            if (n.Row < 0 || n.Row >= CellAddress.MaxRows || n.Col < 0 || n.Col >= CellAddress.MaxCols) return null;
            return n;
        }

        /// <summary>Kopiert eine Zelle an eine neue Position und passt relative Bezüge an.</summary>
        public static Cell CopyCellTo(Cell src, int dr, int dc)
        {
            var c = src.Clone();
            if (c.Formula != null)
            {
                c.Formula = ShiftFormula(src.Formula, dr, dc);
                c.Input = "=" + FormulaPrinter.Print(c.Formula, FormulaDialect.Local);
                c.Value = null;
            }
            return c;
        }

        // ================= Schnappschüsse =================

        public List<SheetSnapshot> Snapshot()
        {
            return Sheets.Select(s => s.Snapshot()).ToList();
        }

        public void Restore(List<SheetSnapshot> snap)
        {
            Sheets.Clear();
            foreach (var s in snap)
            {
                var sh = s.Owner ?? new Sheet(this, s.Name);
                sh.Restore(s);
                Sheets.Add(sh);
            }
        }
    }

    public static class AstWalker
    {
        /// <summary>Durchläuft den Baum (Kinder zuerst) und ersetzt Knoten durch das Ergebnis von <paramref name="f"/>.</summary>
        public static Node Rewrite(Node n, Func<Node, Node> f)
        {
            if (n is UnaryNode)
            {
                var u = (UnaryNode)n;
                u.Operand = Rewrite(u.Operand, f);
            }
            else if (n is BinaryNode)
            {
                var b = (BinaryNode)n;
                b.Left = Rewrite(b.Left, f);
                b.Right = Rewrite(b.Right, f);
            }
            else if (n is FuncNode)
            {
                var fn = (FuncNode)n;
                for (int i = 0; i < fn.Args.Count; i++) fn.Args[i] = Rewrite(fn.Args[i], f);
            }
            else if (n is ParenNode)
            {
                var p = (ParenNode)n;
                p.Inner = Rewrite(p.Inner, f);
            }
            return f(n);
        }

        public static IEnumerable<Node> All(Node n)
        {
            yield return n;
            IEnumerable<Node> children = null;
            if (n is UnaryNode) children = new[] { ((UnaryNode)n).Operand };
            else if (n is BinaryNode) children = new[] { ((BinaryNode)n).Left, ((BinaryNode)n).Right };
            else if (n is FuncNode) children = ((FuncNode)n).Args;
            else if (n is ParenNode) children = new[] { ((ParenNode)n).Inner };
            if (children != null)
                foreach (var c in children)
                    foreach (var x in All(c)) yield return x;
        }
    }
}
