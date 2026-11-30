using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace BenteOffice.Calc.Engine
{
    /// <summary>Formatiert Zellwerte nach Excel-Zahlenformaten (Teilmenge).</summary>
    public static class NumberFormatter
    {
        private static readonly Dictionary<string, string> Cache = new Dictionary<string, string>();

        public static string Format(object value, string excelFormat)
        {
            if (value == null) return "";
            if (value is string) return (string)value;
            if (value is bool) return (bool)value ? "WAHR" : "FALSCH";
            var err = value as CalcError;
            if (err != null) return err.Code;
            if (!(value is double)) return value.ToString();
            double d = (double)value;
            if (string.IsNullOrEmpty(excelFormat) || excelFormat.Equals("General", StringComparison.OrdinalIgnoreCase) || excelFormat == "@")
                return General(d);
            try
            {
                if (IsDateFormat(excelFormat))
                {
                    if (d < -657434 || d > 2958465) return new string('#', 8);
                    var dt = DateTime.FromOADate(d);
                    return dt.ToString(ToNetDateFormat(StripSection(excelFormat)), CultureInfo.CurrentCulture);
                }
                return d.ToString(ToNetNumberFormat(excelFormat), CultureInfo.CurrentCulture);
            }
            catch
            {
                return General(d);
            }
        }

        /// <summary>"Standard"-Darstellung: max. 10 signifikante Stellen.</summary>
        public static string General(double d)
        {
            if (d == 0) return "0";
            double abs = Math.Abs(d);
            if (abs >= 1e11 || abs < 1e-9)
                return d.ToString("0.#####E+00", CultureInfo.CurrentCulture);
            var s = d.ToString("G10", CultureInfo.CurrentCulture);
            if (s.Contains("E")) s = d.ToString("0.#########", CultureInfo.CurrentCulture);
            return s;
        }

        private static string StripSection(string f)
        {
            int i = IndexOutsideQuotes(f, ';');
            return i >= 0 ? f.Substring(0, i) : f;
        }

        private static int IndexOutsideQuotes(string s, char ch)
        {
            bool q = false;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '"') q = !q;
                else if (s[i] == '\\') i++;
                else if (!q && s[i] == ch) return i;
            }
            return -1;
        }

        public static bool IsDateFormat(string f)
        {
            bool q = false, br = false;
            for (int i = 0; i < f.Length; i++)
            {
                char c = f[i];
                if (c == '"') { q = !q; continue; }
                if (q) continue;
                if (c == '\\') { i++; continue; }
                if (c == '[') { br = true; continue; }
                if (c == ']') { br = false; continue; }
                if (br) continue;
                char l = char.ToLowerInvariant(c);
                if (l == 'd' || l == 'y' || l == 'h' || l == 's' || l == 'm') return true;
                if (l == 'e' && i + 1 < f.Length && (f[i + 1] == '+' || f[i + 1] == '-')) return false;
            }
            return false;
        }

        private static string ToNetDateFormat(string f)
        {
            string key = "D|" + f;
            lock (Cache)
            {
                string cached;
                if (Cache.TryGetValue(key, out cached)) return cached;
            }
            f = Regex.Replace(f, @"\[[^\]]*\]", "");
            var tokens = new List<string>();
            int i = 0;
            while (i < f.Length)
            {
                char c = f[i];
                if (c == '"')
                {
                    int e = f.IndexOf('"', i + 1);
                    if (e < 0) e = f.Length - 1;
                    tokens.Add("'" + f.Substring(i + 1, e - i - 1) + "'");
                    i = e + 1;
                    continue;
                }
                if (c == '\\' && i + 1 < f.Length) { tokens.Add("\\" + f[i + 1]); i += 2; continue; }
                char l = char.ToLowerInvariant(c);
                if ("dmyhs".IndexOf(l) >= 0)
                {
                    int j = i;
                    while (j < f.Length && char.ToLowerInvariant(f[j]) == l) j++;
                    tokens.Add(new string(l, j - i));
                    i = j;
                    continue;
                }
                if (f.Substring(i).StartsWith("AM/PM", StringComparison.OrdinalIgnoreCase)) { tokens.Add("tt"); i += 5; continue; }
                if (c == '.' || c == ':' || c == '/' || c == ' ' || c == '-' || c == ',') { tokens.Add(c == '/' ? "'/'" : c == ':' ? ":" : c.ToString()); i++; continue; }
                if (c == '0') { tokens.Add("f"); i++; continue; }
                tokens.Add("'" + c + "'");
                i++;
            }
            bool ampm = tokens.Contains("tt");
            var sb = new StringBuilder();
            for (int t = 0; t < tokens.Count; t++)
            {
                var tok = tokens[t];
                switch (tok[0])
                {
                    case 'm':
                        {
                            // Minuten, wenn nach Stunden oder vor Sekunden
                            bool minutes = false;
                            for (int k = t - 1; k >= 0; k--) { if (tokens[k][0] == 'h') { minutes = true; break; } if ("dmy".IndexOf(tokens[k][0]) >= 0) break; }
                            for (int k = t + 1; k < tokens.Count && !minutes; k++) { if (tokens[k][0] == 's') { minutes = true; break; } if ("dmyh".IndexOf(tokens[k][0]) >= 0) break; }
                            if (minutes) sb.Append(tok.Length >= 2 ? "mm" : "m");
                            else sb.Append(tok.Length >= 4 ? "MMMM" : tok.Replace('m', 'M'));
                            break;
                        }
                    case 'h': sb.Append(ampm ? (tok.Length >= 2 ? "hh" : "h") : (tok.Length >= 2 ? "HH" : "H")); break;
                    case 'd': sb.Append(tok.Length > 4 ? "dddd" : tok); break;
                    case 'y': sb.Append(tok.Length <= 2 ? "yy" : "yyyy"); break;
                    case 's': sb.Append(tok.Length >= 2 ? "ss" : "s"); break;
                    case '.': sb.Append("'.'"); break;
                    case ',': sb.Append("','"); break;
                    default: sb.Append(tok); break;
                }
            }
            var res = sb.ToString();
            if (res.Length == 1) res = "%" + res;
            lock (Cache) Cache[key] = res;
            return res;
        }

        private static string ToNetNumberFormat(string f)
        {
            string key = "N|" + f;
            lock (Cache)
            {
                string cached;
                if (Cache.TryGetValue(key, out cached)) return cached;
            }
            var s = f;
            // [$€-407] → €, Farbangaben/Bedingungen entfernen
            s = Regex.Replace(s, @"\[\$([^\]\-]*)(-[^\]]*)?\]", m => "\"" + m.Groups[1].Value + "\"");
            s = Regex.Replace(s, @"\[[^\]]*\]", "");
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"')
                {
                    int e = s.IndexOf('"', i + 1);
                    if (e < 0) e = s.Length - 1;
                    sb.Append('\'').Append(s.Substring(i + 1, e - i - 1).Replace("'", "\\'")).Append('\'');
                    i = e;
                }
                else if (c == '_') { sb.Append(' '); i++; }
                else if (c == '*') { i++; }
                else if (c == '\\' && i + 1 < s.Length) { sb.Append('\\').Append(s[i + 1]); i++; }
                else if (c == '?') sb.Append('#');
                else if (c == '@') { }
                else if (c == '€' || c == '$') sb.Append('\'').Append(c).Append('\'');
                else sb.Append(c);
            }
            var res = sb.ToString().Trim();
            if (res.Length == 0) res = "G";
            lock (Cache) Cache[key] = res;
            return res;
        }

        /// <summary>Wandelt ein deutsches Formatmuster (TEXT-Funktion, Dialog) in Excel-Schreibweise.</summary>
        public static string LocalToExcelFormat(string f)
        {
            if (string.IsNullOrEmpty(f)) return "General";
            var sb = new StringBuilder();
            bool q = false;
            bool german = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator == ",";
            bool date = Regex.IsMatch(f, "[TtJjMmDdYyhs]");
            foreach (var c in f)
            {
                if (c == '"') { q = !q; sb.Append(c); continue; }
                if (q) { sb.Append(c); continue; }
                if (c == 'T' || c == 't') sb.Append('d');
                else if (c == 'J' || c == 'j') sb.Append('y');
                else if (c == 'M') sb.Append('m');
                else if (german && !date && c == '.') sb.Append(',');
                else if (german && !date && c == ',') sb.Append('.');
                else sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>Anzahl der Nachkommastellen eines Formats (für +/- Dezimalstelle).</summary>
        public static string ChangeDecimals(string fmt, double sampleValue, int delta)
        {
            if (string.IsNullOrEmpty(fmt) || fmt == "General")
            {
                // aus aktueller Darstellung ableiten
                var g = General(sampleValue);
                int sep = g.IndexOf(CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator, StringComparison.Ordinal);
                int decimals = sep < 0 ? 0 : g.Length - sep - 1;
                decimals = Math.Max(0, decimals + delta);
                return decimals == 0 ? "0" : "0." + new string('0', decimals);
            }
            if (IsDateFormat(fmt)) return fmt;
            // Jeden Abschnitt anpassen
            var sections = fmt.Split(';');
            for (int i = 0; i < sections.Length; i++)
            {
                var sct = sections[i];
                // letzte Ziffernfolge suchen
                var all = Regex.Matches(sct, @"[0#](\.0+)?");
                if (all.Count == 0) continue;
                var last = all[all.Count - 1];
                string repl;
                int curDec = last.Groups[1].Success ? last.Groups[1].Value.Length - 1 : 0;
                int nd = Math.Max(0, curDec + delta);
                repl = last.Value.Substring(0, 1) + (nd > 0 ? "." + new string('0', nd) : "");
                sections[i] = sct.Substring(0, last.Index) + repl + sct.Substring(last.Index + last.Length);
            }
            return string.Join(";", sections);
        }
    }
}
