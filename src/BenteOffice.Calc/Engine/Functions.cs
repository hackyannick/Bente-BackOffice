using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace BenteOffice.Calc.Engine
{
    /// <summary>Beschreibung einer Tabellenfunktion für den Dialog "Funktion einfügen".</summary>
    public sealed class FunctionInfo
    {
        public string Name;      // kanonisch (englisch)
        public string German;
        public string Category;
        public string Syntax;    // deutsch
        public string Description;
    }

    public static class Functions
    {
        private static readonly Dictionary<string, string> ToCanonical = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> ToGerman = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static readonly List<FunctionInfo> Catalog = new List<FunctionInfo>();

        private static void Def(string en, string de, string cat, string syntax, string desc, params string[] aliases)
        {
            ToCanonical[en] = en;
            ToCanonical[de] = en;
            foreach (var a in aliases) ToCanonical[a] = en;
            ToGerman[en] = de;
            Catalog.Add(new FunctionInfo { Name = en, German = de, Category = cat, Syntax = de + "(" + syntax + ")", Description = desc });
        }

        static Functions()
        {
            const string M = "Math. & Trigonom.", S = "Statistik", L = "Logik", T = "Text", D = "Datum & Zeit", V = "Matrix", I = "Information";
            Def("SUM", "SUMME", M, "Zahl1;Zahl2;...", "Addiert die Argumente.");
            Def("AVERAGE", "MITTELWERT", S, "Zahl1;Zahl2;...", "Gibt den Mittelwert der Argumente zurück.");
            Def("MIN", "MIN", S, "Zahl1;Zahl2;...", "Gibt den kleinsten Wert zurück.");
            Def("MAX", "MAX", S, "Zahl1;Zahl2;...", "Gibt den größten Wert zurück.");
            Def("COUNT", "ANZAHL", S, "Wert1;Wert2;...", "Zählt die Zahlen in der Argumentliste.");
            Def("COUNTA", "ANZAHL2", S, "Wert1;Wert2;...", "Zählt die nicht leeren Werte.");
            Def("COUNTBLANK", "ANZAHLLEEREZELLEN", S, "Bereich", "Zählt die leeren Zellen eines Bereichs.");
            Def("MEDIAN", "MEDIAN", S, "Zahl1;Zahl2;...", "Gibt den Median der Zahlen zurück.");
            Def("IF", "WENN", L, "Prüfung;Dann_Wert;Sonst_Wert", "Gibt je nach Bedingung einen von zwei Werten zurück.");
            Def("IFERROR", "WENNFEHLER", L, "Wert;Wert_falls_Fehler", "Gibt einen anderen Wert zurück, falls ein Fehler vorliegt.");
            Def("AND", "UND", L, "Wahrheitswert1;...", "WAHR, wenn alle Argumente WAHR sind.");
            Def("OR", "ODER", L, "Wahrheitswert1;...", "WAHR, wenn mindestens ein Argument WAHR ist.");
            Def("NOT", "NICHT", L, "Wahrheitswert", "Kehrt den Wahrheitswert um.");
            Def("ROUND", "RUNDEN", M, "Zahl;Anzahl_Stellen", "Rundet eine Zahl kaufmännisch.");
            Def("ROUNDUP", "AUFRUNDEN", M, "Zahl;Anzahl_Stellen", "Rundet eine Zahl auf.");
            Def("ROUNDDOWN", "ABRUNDEN", M, "Zahl;Anzahl_Stellen", "Rundet eine Zahl ab.");
            Def("ABS", "ABS", M, "Zahl", "Absolutwert einer Zahl.");
            Def("SQRT", "WURZEL", M, "Zahl", "Quadratwurzel.");
            Def("POWER", "POTENZ", M, "Zahl;Potenz", "Potenziert eine Zahl.");
            Def("MOD", "REST", M, "Zahl;Divisor", "Rest einer Division.");
            Def("INT", "GANZZAHL", M, "Zahl", "Rundet auf die nächstkleinere ganze Zahl ab.");
            Def("PI", "PI", M, "", "Die Zahl Pi.");
            Def("PRODUCT", "PRODUKT", M, "Zahl1;Zahl2;...", "Multipliziert die Argumente.");
            Def("SUMIF", "SUMMEWENN", M, "Bereich;Suchkriterien;Summe_Bereich", "Summiert Zellen, die einem Kriterium entsprechen.");
            Def("COUNTIF", "ZÄHLENWENN", S, "Bereich;Suchkriterien", "Zählt Zellen, die einem Kriterium entsprechen.", "ZAEHLENWENN");
            Def("AVERAGEIF", "MITTELWERTWENN", S, "Bereich;Kriterien;Mittelwert_Bereich", "Mittelwert der Zellen, die einem Kriterium entsprechen.");
            Def("TODAY", "HEUTE", D, "", "Aktuelles Datum.");
            Def("NOW", "JETZT", D, "", "Aktuelles Datum mit Uhrzeit.");
            Def("DATE", "DATUM", D, "Jahr;Monat;Tag", "Erzeugt ein Datum.");
            Def("YEAR", "JAHR", D, "Zahl", "Jahr eines Datums.");
            Def("MONTH", "MONAT", D, "Zahl", "Monat eines Datums.");
            Def("DAY", "TAG", D, "Zahl", "Tag eines Datums.");
            Def("CONCATENATE", "VERKETTEN", T, "Text1;Text2;...", "Verbindet mehrere Texte.");
            Def("LEN", "LÄNGE", T, "Text", "Anzahl der Zeichen.", "LAENGE");
            Def("LEFT", "LINKS", T, "Text;Anzahl_Zeichen", "Erste Zeichen eines Textes.");
            Def("RIGHT", "RECHTS", T, "Text;Anzahl_Zeichen", "Letzte Zeichen eines Textes.");
            Def("MID", "TEIL", T, "Text;Erstes_Zeichen;Anzahl_Zeichen", "Teil eines Textes.");
            Def("UPPER", "GROSS", T, "Text", "Wandelt in Großbuchstaben um.", "GROß");
            Def("LOWER", "KLEIN", T, "Text", "Wandelt in Kleinbuchstaben um.");
            Def("TRIM", "GLÄTTEN", T, "Text", "Entfernt überflüssige Leerzeichen.", "GLAETTEN");
            Def("TEXT", "TEXT", T, "Wert;Textformat", "Formatiert eine Zahl als Text.");
            Def("VLOOKUP", "SVERWEIS", V, "Suchkriterium;Matrix;Spaltenindex;Bereich_Verweis", "Sucht in der ersten Spalte und gibt einen Wert derselben Zeile zurück.");
            Def("HLOOKUP", "WVERWEIS", V, "Suchkriterium;Matrix;Zeilenindex;Bereich_Verweis", "Sucht in der ersten Zeile und gibt einen Wert derselben Spalte zurück.");
            Def("MATCH", "VERGLEICH", V, "Suchkriterium;Suchmatrix;Vergleichstyp", "Position eines Wertes in einem Bereich.");
            Def("INDEX", "INDEX", V, "Matrix;Zeile;Spalte", "Wert an einer Position eines Bereichs.");
            Def("ISBLANK", "ISTLEER", I, "Wert", "WAHR, wenn die Zelle leer ist.");
            Def("ISNUMBER", "ISTZAHL", I, "Wert", "WAHR, wenn der Wert eine Zahl ist.");
            Def("ISTEXT", "ISTTEXT", I, "Wert", "WAHR, wenn der Wert ein Text ist.");
            Def("ISERROR", "ISTFEHLER", I, "Wert", "WAHR, wenn der Wert ein Fehler ist.");
        }

        /// <summary>Kanonischer Name; unbekannte Namen bleiben (in Großbuchstaben) erhalten.</summary>
        public static string Canonical(string name)
        {
            string c;
            return ToCanonical.TryGetValue(name, out c) ? c : name.ToUpperInvariant();
        }

        public static string LocalName(string canonical)
        {
            string g;
            return ToGerman.TryGetValue(canonical, out g) ? g : canonical;
        }

        public static bool IsKnown(string canonical) { return ToGerman.ContainsKey(canonical); }

        // ================= Hilfsfunktionen =================

        /// <summary>Alle Werte eines Arguments (Bereiche werden aufgelöst, auf belegten Bereich begrenzt).</summary>
        private static IEnumerable<object> Values(object v, Evaluator ev, bool includeEmpty = false)
        {
            var rv = v as RangeValue;
            if (rv == null) { yield return v; yield break; }
            int r2 = Math.Min(rv.R2, includeEmpty ? rv.R2 : rv.Sheet.MaxRow);
            int c2 = Math.Min(rv.C2, includeEmpty ? rv.C2 : rv.Sheet.MaxCol);
            for (int r = rv.R1; r <= r2; r++)
                for (int c = rv.C1; c <= c2; c++)
                    yield return ev.CellValue(rv.Sheet, r, c);
        }

        /// <summary>Zahlen aus den Argumenten (Text in Bereichen wird ignoriert, direkter Text umgewandelt).</summary>
        private static bool Numbers(FuncNode f, Evaluator ev, List<double> list, out CalcError err)
        {
            err = null;
            foreach (var a in f.Args)
            {
                var v = ev.Eval(a);
                if (v is RangeValue)
                {
                    foreach (var x in Values(v, ev))
                    {
                        if (x is CalcError) { err = (CalcError)x; return false; }
                        if (x is double) list.Add((double)x);
                    }
                }
                else
                {
                    if (a is NameNode && ((NameNode)a).Text.Length == 0) continue;
                    double d;
                    if (!Evaluator.ToNumber(v, out d, out err)) return false;
                    list.Add(d);
                }
            }
            return true;
        }

        private static object Arg(FuncNode f, Evaluator ev, int i)
        {
            if (i >= f.Args.Count) return null;
            return ev.Scalar(ev.Eval(f.Args[i]));
        }

        private static bool Missing(FuncNode f, int i)
        {
            return i >= f.Args.Count || (f.Args[i] is NameNode && ((NameNode)f.Args[i]).Text.Length == 0);
        }

        private static bool Num(FuncNode f, Evaluator ev, int i, out double d, out CalcError err)
        {
            return Evaluator.ToNumber(Arg(f, ev, i), out d, out err);
        }

        private static bool Str(FuncNode f, Evaluator ev, int i, out string s, out CalcError err)
        {
            var v = Arg(f, ev, i);
            err = v as CalcError;
            s = err == null ? Evaluator.ToText(v) : null;
            return err == null;
        }

        private static double RoundTo(double x, double digits, int mode)
        {
            var factor = Math.Pow(10, Math.Truncate(digits));
            var y = x * factor;
            y = Math.Round(y, 10); // Gleitkommarauschen entfernen
            switch (mode)
            {
                case 0: y = Math.Round(y, MidpointRounding.AwayFromZero); break;
                case 1: y = y < 0 ? Math.Floor(y) : Math.Ceiling(y); break;
                default: y = Math.Truncate(y); break;
            }
            return y / factor;
        }

        // ================= Kriterien (ZÄHLENWENN usw.) =================

        private sealed class Criterion
        {
            private readonly string _op;
            private readonly object _val;
            private readonly Regex _pattern;

            public Criterion(object crit)
            {
                _op = "=";
                if (!(crit is string)) { _val = crit; return; }
                var s = (string)crit;
                foreach (var op in new[] { "<=", ">=", "<>", "<", ">", "=" })
                    if (s.StartsWith(op)) { _op = op; s = s.Substring(op.Length); break; }
                string fmt;
                var parsed = s.Length == 0 ? (object)"" : Model.Workbook.ParseConstant(s, out fmt);
                _val = parsed;
                if (parsed is string && (_op == "=" || _op == "<>") && (s.Contains("*") || s.Contains("?")))
                {
                    var rx = "^" + Regex.Escape(s).Replace("\\*", ".*").Replace("\\?", ".").Replace("~.*", "\\*").Replace("~.", "\\?") + "$";
                    _pattern = new Regex(rx, RegexOptions.IgnoreCase | RegexOptions.Singleline);
                }
            }

            public bool Match(object v)
            {
                if (_pattern != null)
                {
                    bool m = v is string && _pattern.IsMatch((string)v);
                    return _op == "=" ? m : !m;
                }
                if (_val is string && ((string)_val).Length == 0)
                {
                    bool empty = v == null || (v is string && ((string)v).Length == 0);
                    return _op == "=" ? empty : _op == "<>" ? !empty : false;
                }
                if (v == null) return _op == "<>";
                // Typen müssen zusammenpassen (außer bei <>)
                bool sameType = (v is double && _val is double) || (v is string && _val is string) || (v is bool && _val is bool);
                if (!sameType) return _op == "<>";
                int c = Evaluator.Compare(v, _val);
                switch (_op)
                {
                    case "=": return c == 0;
                    case "<>": return c != 0;
                    case "<": return c < 0;
                    case ">": return c > 0;
                    case "<=": return c <= 0;
                    default: return c >= 0;
                }
            }
        }

        private static object ConditionalAggregate(FuncNode f, Evaluator ev, string kind)
        {
            if (f.Args.Count < 2) return CalcError.Value;
            var range = ev.Eval(f.Args[0]) as RangeValue;
            if (range == null) return CalcError.Value;
            var critVal = Arg(f, ev, 1);
            if (critVal is CalcError) return critVal;
            var crit = new Criterion(critVal);
            RangeValue target = range;
            if (kind != "count" && !Missing(f, 2))
            {
                target = ev.Eval(f.Args[2]) as RangeValue;
                if (target == null) return CalcError.Value;
            }
            double sum = 0; int count = 0;
            int r2 = Math.Min(range.R2, range.Sheet.MaxRow);
            int c2 = Math.Min(range.C2, range.Sheet.MaxCol);
            // Für leere Zellen als Kriterium auch über den belegten Bereich hinaus zählen
            for (int r = range.R1; r <= r2; r++)
                for (int c = range.C1; c <= c2; c++)
                {
                    var v = ev.CellValue(range.Sheet, r, c);
                    if (!crit.Match(v)) continue;
                    if (kind == "count") { count++; continue; }
                    var tv = ev.CellValue(target.Sheet, target.R1 + (r - range.R1), target.C1 + (c - range.C1));
                    if (tv is CalcError) return tv;
                    if (tv is double) { sum += (double)tv; count++; }
                }
            if (kind == "count")
            {
                // leere Zellen außerhalb des belegten Bereichs
                if (crit.Match(null))
                {
                    long total = (long)range.Rows * range.Cols;
                    long scanned = (long)Math.Max(0, r2 - range.R1 + 1) * Math.Max(0, c2 - range.C1 + 1);
                    count += (int)Math.Min(int.MaxValue - count, total - scanned);
                }
                return (double)count;
            }
            if (kind == "sum") return sum;
            return count == 0 ? (object)CalcError.Div0 : sum / count;
        }

        private static object Lookup(FuncNode f, Evaluator ev, bool vertical)
        {
            if (f.Args.Count < 3) return CalcError.Value;
            var key = Arg(f, ev, 0);
            if (key is CalcError) return key;
            var table = ev.Eval(f.Args[1]) as RangeValue;
            if (table == null) return CalcError.Value;
            double idx; CalcError err;
            if (!Num(f, ev, 2, out idx, out err)) return err;
            int index = (int)idx;
            bool approx = true;
            if (!Missing(f, 3))
            {
                bool b;
                if (!Evaluator.ToBool(Arg(f, ev, 3), out b, out err)) return err;
                approx = b;
            }
            if (index < 1) return CalcError.Value;
            if (vertical ? index > table.Cols : index > table.Rows) return CalcError.Ref;

            int count = vertical ? Math.Min(table.Rows, table.Sheet.MaxRow - table.R1 + 1) : Math.Min(table.Cols, table.Sheet.MaxCol - table.C1 + 1);
            int found = -1;
            for (int i = 0; i < count; i++)
            {
                var v = vertical ? ev.CellValue(table.Sheet, table.R1 + i, table.C1) : ev.CellValue(table.Sheet, table.R1, table.C1 + i);
                if (v == null) continue;
                if (!approx)
                {
                    if (key is string && v is string && ((string)key).IndexOfAny(new[] { '*', '?' }) >= 0)
                    {
                        if (new Criterion(key).Match(v)) { found = i; break; }
                    }
                    else if (Evaluator.Compare(v, key) == 0 && SameKind(v, key)) { found = i; break; }
                }
                else
                {
                    if (!SameKind(v, key)) continue;
                    int c = Evaluator.Compare(v, key);
                    if (c <= 0) found = i;
                    if (c > 0) break;
                }
            }
            if (found < 0) return CalcError.NA;
            var res = vertical ? ev.CellValue(table.Sheet, table.R1 + found, table.C1 + index - 1)
                               : ev.CellValue(table.Sheet, table.R1 + index - 1, table.C1 + found);
            return res ?? 0.0;
        }

        private static bool SameKind(object a, object b)
        {
            return (a is double && b is double) || (a is string && b is string) || (a is bool && b is bool);
        }

        // ================= Aufruf =================

        public static object Call(FuncNode f, Evaluator ev)
        {
            var list = new List<double>();
            CalcError err;
            double x, y;
            string s;
            switch (f.Name)
            {
                case "SUM":
                    if (!Numbers(f, ev, list, out err)) return err;
                    return list.Sum();
                case "AVERAGE":
                    if (!Numbers(f, ev, list, out err)) return err;
                    return list.Count == 0 ? (object)CalcError.Div0 : list.Average();
                case "MIN":
                    if (!Numbers(f, ev, list, out err)) return err;
                    return list.Count == 0 ? 0.0 : list.Min();
                case "MAX":
                    if (!Numbers(f, ev, list, out err)) return err;
                    return list.Count == 0 ? 0.0 : list.Max();
                case "PRODUCT":
                    if (!Numbers(f, ev, list, out err)) return err;
                    return list.Count == 0 ? 0.0 : list.Aggregate(1.0, (a, b) => a * b);
                case "MEDIAN":
                    {
                        if (!Numbers(f, ev, list, out err)) return err;
                        if (list.Count == 0) return CalcError.Num;
                        list.Sort();
                        int m = list.Count / 2;
                        return list.Count % 2 == 1 ? list[m] : (list[m - 1] + list[m]) / 2;
                    }
                case "COUNT":
                    {
                        int n = 0;
                        foreach (var a in f.Args)
                        {
                            var v = ev.Eval(a);
                            if (v is RangeValue) n += Values(v, ev).Count(o => o is double);
                            else
                            {
                                double d; CalcError e;
                                if (!(v is CalcError) && v != null && Evaluator.ToNumber(v, out d, out e)) n++;
                            }
                        }
                        return (double)n;
                    }
                case "COUNTA":
                    {
                        int n = 0;
                        foreach (var a in f.Args)
                        {
                            var v = ev.Eval(a);
                            if (v is RangeValue) n += Values(v, ev).Count(o => o != null);
                            else if (!(a is NameNode && ((NameNode)a).Text.Length == 0)) n++;
                        }
                        return (double)n;
                    }
                case "COUNTBLANK":
                    {
                        var rv = f.Args.Count > 0 ? ev.Eval(f.Args[0]) as RangeValue : null;
                        if (rv == null) return CalcError.Value;
                        long total = (long)rv.Rows * rv.Cols;
                        long filled = Values(rv, ev).Count(o => o != null && !(o is string && ((string)o).Length == 0));
                        return (double)(total - filled);
                    }
                case "IF":
                    {
                        if (f.Args.Count < 1) return CalcError.Value;
                        bool b;
                        if (!Evaluator.ToBool(Arg(f, ev, 0), out b, out err)) return err;
                        if (b) return Missing(f, 1) ? (f.Args.Count > 1 ? (object)0.0 : true) : ev.Eval(f.Args[1]);
                        if (f.Args.Count < 3) return false;
                        return Missing(f, 2) ? (object)0.0 : ev.Eval(f.Args[2]);
                    }
                case "IFERROR":
                    {
                        var v = Arg(f, ev, 0);
                        if (v is CalcError) return Missing(f, 1) ? (object)0.0 : Arg(f, ev, 1);
                        return v;
                    }
                case "AND":
                case "OR":
                    {
                        bool any = false, all = true, seen = false;
                        foreach (var a in f.Args)
                        {
                            foreach (var v in Values(ev.Eval(a), ev))
                            {
                                if (v is CalcError) return v;
                                if (v == null || v is string) continue;
                                bool b; CalcError e;
                                Evaluator.ToBool(v, out b, out e);
                                seen = true;
                                any |= b; all &= b;
                            }
                        }
                        if (!seen) return CalcError.Value;
                        return f.Name == "AND" ? all : any;
                    }
                case "NOT":
                    {
                        bool b;
                        if (!Evaluator.ToBool(Arg(f, ev, 0), out b, out err)) return err;
                        return !b;
                    }
                case "ROUND":
                case "ROUNDUP":
                case "ROUNDDOWN":
                    if (!Num(f, ev, 0, out x, out err)) return err;
                    if (!Num(f, ev, 1, out y, out err)) return err;
                    return RoundTo(x, y, f.Name == "ROUND" ? 0 : f.Name == "ROUNDUP" ? 1 : 2);
                case "ABS":
                    if (!Num(f, ev, 0, out x, out err)) return err;
                    return Math.Abs(x);
                case "SQRT":
                    if (!Num(f, ev, 0, out x, out err)) return err;
                    return x < 0 ? (object)CalcError.Num : Math.Sqrt(x);
                case "POWER":
                    if (!Num(f, ev, 0, out x, out err)) return err;
                    if (!Num(f, ev, 1, out y, out err)) return err;
                    {
                        var p = Math.Pow(x, y);
                        return double.IsNaN(p) || double.IsInfinity(p) ? (object)CalcError.Num : p;
                    }
                case "MOD":
                    if (!Num(f, ev, 0, out x, out err)) return err;
                    if (!Num(f, ev, 1, out y, out err)) return err;
                    if (y == 0) return CalcError.Div0;
                    return x - y * Math.Floor(x / y);
                case "INT":
                    if (!Num(f, ev, 0, out x, out err)) return err;
                    return Math.Floor(x);
                case "PI":
                    return Math.PI;
                case "TODAY":
                    return DateTime.Today.ToOADate();
                case "NOW":
                    return DateTime.Now.ToOADate();
                case "DATE":
                    {
                        double d;
                        if (!Num(f, ev, 0, out x, out err) || !Num(f, ev, 1, out y, out err) || !Num(f, ev, 2, out d, out err)) return err;
                        int yr = (int)x;
                        if (yr < 1900) yr += 1900;
                        try
                        {
                            var dt = new DateTime(yr, 1, 1).AddMonths((int)y - 1).AddDays((int)d - 1);
                            return dt.ToOADate();
                        }
                        catch { return CalcError.Num; }
                    }
                case "YEAR":
                case "MONTH":
                case "DAY":
                    {
                        if (!Num(f, ev, 0, out x, out err)) return err;
                        DateTime dt;
                        try { dt = DateTime.FromOADate(x); } catch { return CalcError.Num; }
                        return (double)(f.Name == "YEAR" ? dt.Year : f.Name == "MONTH" ? dt.Month : dt.Day);
                    }
                case "CONCATENATE":
                    {
                        var sb = new StringBuilder();
                        for (int i = 0; i < f.Args.Count; i++)
                        {
                            var v = Arg(f, ev, i);
                            if (v is CalcError) return v;
                            sb.Append(Evaluator.ToText(v));
                        }
                        return sb.ToString();
                    }
                case "LEN":
                    if (!Str(f, ev, 0, out s, out err)) return err;
                    return (double)s.Length;
                case "LEFT":
                case "RIGHT":
                    {
                        if (!Str(f, ev, 0, out s, out err)) return err;
                        double n = 1;
                        if (!Missing(f, 1) && !Num(f, ev, 1, out n, out err)) return err;
                        if (n < 0) return CalcError.Value;
                        int k = (int)Math.Min(n, s.Length);
                        return f.Name == "LEFT" ? s.Substring(0, k) : s.Substring(s.Length - k);
                    }
                case "MID":
                    {
                        if (!Str(f, ev, 0, out s, out err)) return err;
                        if (!Num(f, ev, 1, out x, out err) || !Num(f, ev, 2, out y, out err)) return err;
                        if (x < 1 || y < 0) return CalcError.Value;
                        int start = (int)x - 1;
                        if (start >= s.Length) return "";
                        return s.Substring(start, (int)Math.Min(y, s.Length - start));
                    }
                case "UPPER":
                    if (!Str(f, ev, 0, out s, out err)) return err;
                    return s.ToUpper(CultureInfo.CurrentCulture);
                case "LOWER":
                    if (!Str(f, ev, 0, out s, out err)) return err;
                    return s.ToLower(CultureInfo.CurrentCulture);
                case "TRIM":
                    if (!Str(f, ev, 0, out s, out err)) return err;
                    return Regex.Replace(s.Trim(' '), " {2,}", " ");
                case "TEXT":
                    {
                        var v = Arg(f, ev, 0);
                        if (v is CalcError) return v;
                        string fmt;
                        if (!Str(f, ev, 1, out fmt, out err)) return err;
                        double d; CalcError e;
                        if (v is string && Evaluator.ToNumber(v, out d, out e)) v = d;
                        return NumberFormatter.Format(v, NumberFormatter.LocalToExcelFormat(fmt));
                    }
                case "SUMIF": return ConditionalAggregate(f, ev, "sum");
                case "COUNTIF": return ConditionalAggregate(f, ev, "count");
                case "AVERAGEIF": return ConditionalAggregate(f, ev, "avg");
                case "VLOOKUP": return Lookup(f, ev, true);
                case "HLOOKUP": return Lookup(f, ev, false);
                case "MATCH":
                    {
                        var key = Arg(f, ev, 0);
                        if (key is CalcError) return key;
                        var rv = f.Args.Count > 1 ? ev.Eval(f.Args[1]) as RangeValue : null;
                        if (rv == null) return CalcError.NA;
                        double type = 1;
                        if (!Missing(f, 2) && !Num(f, ev, 2, out type, out err)) return err;
                        var vals = Values(rv, ev, true).Take(Math.Max(rv.Rows, rv.Cols) == rv.Rows ? Math.Min(rv.Rows, rv.Sheet.MaxRow - rv.R1 + 1) : Math.Min(rv.Cols, rv.Sheet.MaxCol - rv.C1 + 1)).ToList();
                        int found = -1;
                        for (int i = 0; i < vals.Count; i++)
                        {
                            var v = vals[i];
                            if (v == null || !SameKind(v, key)) continue;
                            int c = Evaluator.Compare(v, key);
                            if (type == 0) { if (c == 0) { found = i; break; } }
                            else if (type > 0) { if (c <= 0) found = i; else break; }
                            else { if (c >= 0) found = i; else break; }
                        }
                        return found < 0 ? (object)CalcError.NA : (double)(found + 1);
                    }
                case "INDEX":
                    {
                        var rv = f.Args.Count > 0 ? ev.Eval(f.Args[0]) as RangeValue : null;
                        if (rv == null) return CalcError.Value;
                        double row = 1, col = 1;
                        if (!Missing(f, 1) && !Num(f, ev, 1, out row, out err)) return err;
                        if (!Missing(f, 2) && !Num(f, ev, 2, out col, out err)) return err;
                        if (rv.Rows == 1 && Missing(f, 2) && f.Args.Count == 2) { col = row; row = 1; }
                        if (row < 1 || col < 1 || row > rv.Rows || col > rv.Cols) return CalcError.Ref;
                        return ev.CellValue(rv.Sheet, rv.R1 + (int)row - 1, rv.C1 + (int)col - 1) ?? 0.0;
                    }
                case "ISBLANK": return Arg(f, ev, 0) == null;
                case "ISNUMBER": return Arg(f, ev, 0) is double;
                case "ISTEXT": return Arg(f, ev, 0) is string;
                case "ISERROR": return Arg(f, ev, 0) is CalcError;
            }
            return CalcError.Name;
        }
    }
}
