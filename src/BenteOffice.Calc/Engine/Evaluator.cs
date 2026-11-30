using System;
using System.Globalization;
using BenteOffice.Calc.Model;

namespace BenteOffice.Calc.Engine
{
    /// <summary>Wertet einen Formelbaum im Kontext eines Tabellenblatts aus.</summary>
    public sealed class Evaluator
    {
        public readonly Workbook Book;
        public readonly Sheet Sheet;

        public Evaluator(Workbook book, Sheet sheet)
        {
            Book = book; Sheet = sheet;
        }

        /// <summary>Ergebnis einer Zellformel (Bereiche werden auf einen Wert reduziert).</summary>
        public object EvalTop(Node n)
        {
            var v = Eval(n);
            v = Scalar(v);
            if (v == null) return 0.0; // leerer Bezug ergibt 0
            if (v is double && (double.IsNaN((double)v) || double.IsInfinity((double)v))) return CalcError.Num;
            return v;
        }

        public object Eval(Node n)
        {
            if (n is NumberNode) return ((NumberNode)n).Value;
            if (n is StringNode) return ((StringNode)n).Value;
            if (n is BoolNode) return ((BoolNode)n).Value;
            if (n is ErrorNode) return ((ErrorNode)n).Error;
            if (n is ParenNode) return Eval(((ParenNode)n).Inner);
            if (n is NameNode) return ((NameNode)n).Text.Length == 0 ? null : (object)CalcError.Name;
            if (n is RefNode)
            {
                var r = (RefNode)n;
                var sh = ResolveSheet(r.Sheet);
                if (sh == null) return CalcError.Ref;
                if (r.WholeColumn) return new RangeValue { Sheet = sh, R1 = 0, R2 = CellAddress.MaxRows - 1, C1 = r.Col, C2 = r.Col };
                return CellValue(sh, r.Row, r.Col);
            }
            if (n is RangeNode)
            {
                var rg = (RangeNode)n;
                var sh = ResolveSheet(rg.Sheet);
                if (sh == null) return CalcError.Ref;
                var rv = new RangeValue
                {
                    Sheet = sh,
                    R1 = rg.From.WholeColumn ? 0 : Math.Min(rg.From.Row, rg.To.Row),
                    R2 = rg.From.WholeColumn ? CellAddress.MaxRows - 1 : Math.Max(rg.From.Row, rg.To.Row),
                    C1 = Math.Min(rg.From.Col, rg.To.Col),
                    C2 = Math.Max(rg.From.Col, rg.To.Col)
                };
                return rv;
            }
            if (n is UnaryNode)
            {
                var u = (UnaryNode)n;
                var v = Scalar(Eval(u.Operand));
                double d; CalcError e;
                if (!ToNumber(v, out d, out e)) return e;
                if (u.Op == '-') return -d;
                if (u.Op == '%') return d / 100.0;
                return d;
            }
            if (n is BinaryNode) return EvalBinary((BinaryNode)n);
            if (n is FuncNode) return Functions.Call((FuncNode)n, this);
            return CalcError.Value;
        }

        private Sheet ResolveSheet(string name)
        {
            return name == null ? Sheet : Book.GetSheet(name);
        }

        public object CellValue(Sheet sh, int row, int col)
        {
            var c = sh.GetCell(row, col);
            if (c == null) return null;
            if (c.Formula != null) return Book.EvaluateCell(sh, c);
            return c.Value;
        }

        private object EvalBinary(BinaryNode b)
        {
            var l = Scalar(Eval(b.Left));
            var r = Scalar(Eval(b.Right));
            if (b.Op == "&")
            {
                if (l is CalcError) return l;
                if (r is CalcError) return r;
                return ToText(l) + ToText(r);
            }
            if (b.Op == "=" || b.Op == "<>" || b.Op == "<" || b.Op == ">" || b.Op == "<=" || b.Op == ">=")
            {
                if (l is CalcError) return l;
                if (r is CalcError) return r;
                int c = Compare(l, r);
                switch (b.Op)
                {
                    case "=": return c == 0;
                    case "<>": return c != 0;
                    case "<": return c < 0;
                    case ">": return c > 0;
                    case "<=": return c <= 0;
                    default: return c >= 0;
                }
            }
            double x, y; CalcError e;
            if (!ToNumber(l, out x, out e)) return e;
            if (!ToNumber(r, out y, out e)) return e;
            switch (b.Op)
            {
                case "+": return x + y;
                case "-": return x - y;
                case "*": return x * y;
                case "/": return y == 0 ? (object)CalcError.Div0 : x / y;
                case "^":
                    if (x == 0 && y == 0) return CalcError.Num;
                    var p = Math.Pow(x, y);
                    return double.IsNaN(p) ? (object)CalcError.Num : p;
            }
            return CalcError.Value;
        }

        // ================= Typumwandlung =================

        /// <summary>Reduziert einen Bereich auf einen Einzelwert (1×1-Bereich), sonst #WERT!.</summary>
        public object Scalar(object v)
        {
            var rv = v as RangeValue;
            if (rv == null) return v;
            if (rv.R1 == rv.R2 && rv.C1 == rv.C2) return CellValue(rv.Sheet, rv.R1, rv.C1);
            return CalcError.Value;
        }

        public static bool ToNumber(object v, out double d, out CalcError err)
        {
            err = null; d = 0;
            if (v == null) return true;
            if (v is double) { d = (double)v; return true; }
            if (v is bool) { d = (bool)v ? 1 : 0; return true; }
            if (v is CalcError) { err = (CalcError)v; return false; }
            var s = v as string;
            if (s != null)
            {
                if (s.Trim().Length == 0) { err = CalcError.Value; return false; }
                string fmt;
                var parsed = Workbook.ParseConstant(s, out fmt);
                if (parsed is double) { d = (double)parsed; return true; }
                err = CalcError.Value;
                return false;
            }
            err = CalcError.Value;
            return false;
        }

        public static string ToText(object v)
        {
            if (v == null) return "";
            if (v is string) return (string)v;
            if (v is bool) return (bool)v ? "WAHR" : "FALSCH";
            if (v is double) return NumberFormatter.General((double)v);
            if (v is CalcError) return ((CalcError)v).Code;
            return v.ToString();
        }

        public static bool ToBool(object v, out bool b, out CalcError err)
        {
            err = null; b = false;
            if (v == null) return true;
            if (v is bool) { b = (bool)v; return true; }
            if (v is double) { b = (double)v != 0; return true; }
            if (v is CalcError) { err = (CalcError)v; return false; }
            var s = ((string)v).Trim().ToUpperInvariant();
            if (s == "WAHR" || s == "TRUE") { b = true; return true; }
            if (s == "FALSCH" || s == "FALSE") { b = false; return true; }
            err = CalcError.Value;
            return false;
        }

        /// <summary>Vergleich nach Excel-Regeln: Zahlen &lt; Text &lt; Wahrheitswerte; Text ohne Groß/Klein.</summary>
        public static int Compare(object a, object b)
        {
            if (a == null) a = b is string ? (object)"" : b is bool ? (object)false : 0.0;
            if (b == null) b = a is string ? (object)"" : a is bool ? (object)false : 0.0;
            int ra = Rank(a), rb = Rank(b);
            if (ra != rb) return ra.CompareTo(rb);
            if (a is double) return ((double)a).CompareTo((double)b);
            if (a is bool) return ((bool)a).CompareTo((bool)b);
            return string.Compare((string)a, (string)b, CultureInfo.CurrentCulture, CompareOptions.IgnoreCase);
        }

        private static int Rank(object v)
        {
            if (v is double) return 0;
            if (v is string) return 1;
            if (v is bool) return 2;
            return 3;
        }
    }
}
