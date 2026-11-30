using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BenteOffice.Calc.Model;

namespace BenteOffice.Calc.Engine
{
    /// <summary>Schreibweise einer Formel.</summary>
    public enum FormulaDialect
    {
        /// <summary>Deutsche Eingabe: Trennzeichen ';', Dezimalkomma (Punkt wird ebenfalls akzeptiert), deutsche Funktionsnamen.</summary>
        Local,
        /// <summary>Dateiformat (xlsx): Trennzeichen ',', Dezimalpunkt, englische Funktionsnamen.</summary>
        Invariant
    }

    public class FormulaSyntaxException : Exception
    {
        public FormulaSyntaxException(string msg) : base(msg) { }
    }

    /// <summary>Rekursiver Abstiegsparser für Formeln (ohne führendes '=').</summary>
    public class FormulaParser
    {
        private enum T { Number, String, Bool, Error, Ref, Range, Func, Name, Op, LParen, RParen, Sep, End }

        private struct Token
        {
            public T Type;
            public string Text;
            public double Number;
            public Node Node; // vorbereitete Bezugs-Knoten
        }

        private readonly string _s;
        private readonly FormulaDialect _dialect;
        private int _pos;
        private Token _tok;

        private FormulaParser(string s, FormulaDialect d)
        {
            _s = s; _dialect = d;
        }

        public static Node Parse(string formula, FormulaDialect dialect)
        {
            if (formula.StartsWith("=")) formula = formula.Substring(1);
            var p = new FormulaParser(formula, dialect);
            p.Next();
            if (p._tok.Type == T.End) throw new FormulaSyntaxException("Leere Formel");
            var n = p.ParseComparison();
            if (p._tok.Type != T.End) throw new FormulaSyntaxException("Unerwartetes Zeichen: " + p._tok.Text);
            return n;
        }

        // ---------------- Lexer ----------------

        private char Peek(int o = 0) { int i = _pos + o; return i < _s.Length ? _s[i] : '\0'; }

        private void Next()
        {
            while (_pos < _s.Length && char.IsWhiteSpace(_s[_pos])) _pos++;
            if (_pos >= _s.Length) { _tok = new Token { Type = T.End, Text = "" }; return; }
            char c = _s[_pos];

            if (c == '"')
            {
                var sb = new StringBuilder();
                _pos++;
                while (true)
                {
                    if (_pos >= _s.Length) throw new FormulaSyntaxException("Fehlendes Anführungszeichen");
                    if (_s[_pos] == '"')
                    {
                        if (Peek(1) == '"') { sb.Append('"'); _pos += 2; continue; }
                        _pos++;
                        break;
                    }
                    sb.Append(_s[_pos++]);
                }
                _tok = new Token { Type = T.String, Text = sb.ToString() };
                return;
            }

            if (c == '#')
            {
                foreach (var e in CalcError.All)
                {
                    foreach (var code in new[] { e.Code, e.EnglishCode })
                        if (string.Compare(_s, _pos, code, 0, code.Length, StringComparison.OrdinalIgnoreCase) == 0)
                        {
                            _pos += code.Length;
                            _tok = new Token { Type = T.Error, Text = code, Node = new ErrorNode(e) };
                            return;
                        }
                }
                throw new FormulaSyntaxException("Unbekannter Fehlerwert");
            }

            bool decimalStart = (c == '.' || (c == ',' && _dialect == FormulaDialect.Local)) && char.IsDigit(Peek(1));
            if (char.IsDigit(c) || decimalStart)
            {
                ReadNumber();
                return;
            }

            if (c == '(') { _pos++; _tok = new Token { Type = T.LParen, Text = "(" }; return; }
            if (c == ')') { _pos++; _tok = new Token { Type = T.RParen, Text = ")" }; return; }
            if (c == ';' || (c == ',' && _dialect == FormulaDialect.Invariant))
            {
                _pos++; _tok = new Token { Type = T.Sep, Text = c.ToString() }; return;
            }
            if (c == '<' || c == '>')
            {
                string op = c.ToString();
                if (Peek(1) == '=' || (c == '<' && Peek(1) == '>')) op += Peek(1);
                _pos += op.Length;
                _tok = new Token { Type = T.Op, Text = op };
                return;
            }
            if ("+-*/^&=%".IndexOf(c) >= 0) { _pos++; _tok = new Token { Type = T.Op, Text = c.ToString() }; return; }

            if (c == '\'')
            {
                // 'Blatt Name'!A1
                var sb = new StringBuilder();
                _pos++;
                while (true)
                {
                    if (_pos >= _s.Length) throw new FormulaSyntaxException("Fehlendes Hochkomma");
                    if (_s[_pos] == '\'')
                    {
                        if (Peek(1) == '\'') { sb.Append('\''); _pos += 2; continue; }
                        _pos++;
                        break;
                    }
                    sb.Append(_s[_pos++]);
                }
                if (Peek() != '!') throw new FormulaSyntaxException("'!' erwartet");
                _pos++;
                ReadReference(sb.ToString());
                return;
            }

            if (IsIdentChar(c))
            {
                int start = _pos;
                while (_pos < _s.Length && IsIdentChar(_s[_pos])) _pos++;
                string ident = _s.Substring(start, _pos - start);

                if (Peek() == '!')
                {
                    _pos++;
                    ReadReference(ident);
                    return;
                }
                // Funktion?
                int save = _pos;
                while (_pos < _s.Length && _s[_pos] == ' ') _pos++;
                if (Peek() == '(' && ident.IndexOf('$') < 0)
                {
                    _tok = new Token { Type = T.Func, Text = ident };
                    return;
                }
                _pos = save;

                var up = ident.ToUpperInvariant();
                if (up == "WAHR" || up == "TRUE") { _tok = new Token { Type = T.Bool, Text = ident, Node = new BoolNode(true) }; return; }
                if (up == "FALSCH" || up == "FALSE") { _tok = new Token { Type = T.Bool, Text = ident, Node = new BoolNode(false) }; return; }

                _pos = start;
                if (TryReadReference(null)) return;
                _pos = save;
                _tok = new Token { Type = T.Name, Text = ident, Node = new NameNode { Text = ident } };
                return;
            }

            throw new FormulaSyntaxException("Unerwartetes Zeichen '" + c + "'");
        }

        private static bool IsIdentChar(char c)
        {
            return char.IsLetterOrDigit(c) || c == '_' || c == '$' || c == '.';
        }

        private void ReadNumber()
        {
            var sb = new StringBuilder();
            while (char.IsDigit(Peek())) sb.Append(_s[_pos++]);
            char dec = Peek();
            bool isDec = dec == '.' || (dec == ',' && _dialect == FormulaDialect.Local);
            if (isDec && char.IsDigit(Peek(1)))
            {
                sb.Append('.'); _pos++;
                while (char.IsDigit(Peek())) sb.Append(_s[_pos++]);
            }
            else if (isDec && _dialect == FormulaDialect.Invariant && dec == '.')
            {
                _pos++; // "5."
            }
            if ((Peek() == 'E' || Peek() == 'e') && (char.IsDigit(Peek(1)) || ((Peek(1) == '+' || Peek(1) == '-') && char.IsDigit(Peek(2)))))
            {
                sb.Append('E'); _pos++;
                if (Peek() == '+' || Peek() == '-') sb.Append(_s[_pos++]);
                while (char.IsDigit(Peek())) sb.Append(_s[_pos++]);
            }
            double v = double.Parse(sb.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture);
            _tok = new Token { Type = T.Number, Number = v, Text = sb.ToString(), Node = new NumberNode(v) };
        }

        private void ReadReference(string sheet)
        {
            if (!TryReadReference(sheet)) throw new FormulaSyntaxException("Ungültiger Bezug");
        }

        /// <summary>Liest A1, $A$1, A1:B2 oder A:B ab _pos.</summary>
        private bool TryReadReference(string sheet)
        {
            int start = _pos;
            RefNode a = ReadCell(sheet, true);
            if (a == null) { _pos = start; return false; }
            if (Peek() == ':')
            {
                int save = _pos;
                _pos++;
                // Blattname kann sich wiederholen: Tabelle1!A1:Tabelle1!B2 – selten, nicht unterstützt
                RefNode b = ReadCell(sheet, a.WholeColumn);
                if (b != null && b.WholeColumn == a.WholeColumn)
                {
                    _tok = new Token { Type = T.Range, Text = _s.Substring(start, _pos - start), Node = new RangeNode { From = a, To = b } };
                    return true;
                }
                _pos = save;
            }
            if (a.WholeColumn) { _pos = start; return false; }
            _tok = new Token { Type = T.Ref, Text = _s.Substring(start, _pos - start), Node = a };
            return true;
        }

        private RefNode ReadCell(string sheet, bool allowWholeColumn)
        {
            int p = _pos;
            bool absCol = false, absRow = false;
            if (p < _s.Length && _s[p] == '$') { absCol = true; p++; }
            int ls = p;
            while (p < _s.Length && p - ls < 3 && IsAsciiLetter(_s[p])) p++;
            if (p == ls) return null;
            string letters = _s.Substring(ls, p - ls);
            if (p < _s.Length && IsAsciiLetter(_s[p])) return null;
            int col = CellAddress.ColumnIndex(letters);
            if (col < 0 || col >= CellAddress.MaxCols) return null;

            if (p < _s.Length && _s[p] == '$') { absRow = true; p++; }
            int ds = p;
            while (p < _s.Length && char.IsDigit(_s[p])) p++;
            if (p == ds)
            {
                // ganze Spalte, nur in Bereichen
                if (absRow || !allowWholeColumn) return null;
                if (p < _s.Length && (char.IsLetterOrDigit(_s[p]) || _s[p] == '_')) return null;
                if (!(p < _s.Length && _s[p] == ':') && !(_pos > 0 && _s[_pos - 1] == ':')) return null;
                _pos = p;
                return new RefNode { Sheet = sheet, Col = col, Row = 0, AbsCol = absCol, WholeColumn = true };
            }
            if (p < _s.Length && (char.IsLetterOrDigit(_s[p]) || _s[p] == '_' || _s[p] == '(')) return null;
            int row;
            if (!int.TryParse(_s.Substring(ds, p - ds), out row) || row < 1 || row > CellAddress.MaxRows) return null;
            _pos = p;
            return new RefNode { Sheet = sheet, Col = col, Row = row - 1, AbsCol = absCol, AbsRow = absRow };
        }

        private static bool IsAsciiLetter(char c) { return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'); }

        // ---------------- Parser ----------------

        private bool IsOp(string op) { return _tok.Type == T.Op && _tok.Text == op; }

        private Node ParseComparison()
        {
            var left = ParseConcat();
            while (_tok.Type == T.Op && (_tok.Text == "=" || _tok.Text == "<>" || _tok.Text == "<" || _tok.Text == ">" || _tok.Text == "<=" || _tok.Text == ">="))
            {
                var op = _tok.Text; Next();
                left = new BinaryNode { Op = op, Left = left, Right = ParseConcat() };
            }
            return left;
        }

        private Node ParseConcat()
        {
            var left = ParseAdditive();
            while (IsOp("&"))
            {
                Next();
                left = new BinaryNode { Op = "&", Left = left, Right = ParseAdditive() };
            }
            return left;
        }

        private Node ParseAdditive()
        {
            var left = ParseMultiplicative();
            while (IsOp("+") || IsOp("-"))
            {
                var op = _tok.Text; Next();
                left = new BinaryNode { Op = op, Left = left, Right = ParseMultiplicative() };
            }
            return left;
        }

        private Node ParseMultiplicative()
        {
            var left = ParsePower();
            while (IsOp("*") || IsOp("/"))
            {
                var op = _tok.Text; Next();
                left = new BinaryNode { Op = op, Left = left, Right = ParsePower() };
            }
            return left;
        }

        private Node ParsePower()
        {
            var left = ParseUnary();
            while (IsOp("^"))
            {
                Next();
                left = new BinaryNode { Op = "^", Left = left, Right = ParseUnary() };
            }
            return left;
        }

        private Node ParseUnary()
        {
            if (IsOp("-") || IsOp("+"))
            {
                var op = _tok.Text[0]; Next();
                return new UnaryNode { Op = op, Operand = ParseUnary() };
            }
            return ParsePostfix();
        }

        private Node ParsePostfix()
        {
            var n = ParsePrimary();
            while (IsOp("%"))
            {
                Next();
                n = new UnaryNode { Op = '%', Operand = n };
            }
            return n;
        }

        private Node ParsePrimary()
        {
            var t = _tok;
            switch (t.Type)
            {
                case T.Number:
                case T.Bool:
                case T.Error:
                case T.Ref:
                case T.Range:
                case T.Name:
                    Next();
                    return t.Node;
                case T.String:
                    Next();
                    return new StringNode(t.Text);
                case T.LParen:
                    {
                        Next();
                        var inner = ParseComparison();
                        if (_tok.Type != T.RParen) throw new FormulaSyntaxException("')' fehlt");
                        Next();
                        return new ParenNode { Inner = inner };
                    }
                case T.Func:
                    {
                        Next(); // Name
                        if (_tok.Type != T.LParen) throw new FormulaSyntaxException("'(' erwartet");
                        Next();
                        var f = new FuncNode { Name = Functions.Canonical(t.Text) };
                        if (_tok.Type != T.RParen)
                        {
                            while (true)
                            {
                                if (_tok.Type == T.Sep || _tok.Type == T.RParen)
                                    f.Args.Add(new NameNode { Text = "" }); // ausgelassenes Argument
                                else
                                    f.Args.Add(ParseComparison());
                                if (_tok.Type == T.Sep) { Next(); continue; }
                                break;
                            }
                        }
                        if (_tok.Type != T.RParen) throw new FormulaSyntaxException("')' fehlt");
                        Next();
                        return f;
                    }
                case T.End:
                    throw new FormulaSyntaxException("Formel unvollständig");
                default:
                    throw new FormulaSyntaxException("Unerwartetes Zeichen: " + t.Text);
            }
        }
    }

    /// <summary>Wandelt einen Syntaxbaum wieder in Formeltext um.</summary>
    public static class FormulaPrinter
    {
        public static string Print(Node n, FormulaDialect d)
        {
            var sb = new StringBuilder();
            Write(sb, n, d);
            return sb.ToString();
        }

        private static void Write(StringBuilder sb, Node n, FormulaDialect d)
        {
            if (n is NumberNode)
            {
                var v = ((NumberNode)n).Value;
                var s = v.ToString("R", CultureInfo.InvariantCulture);
                if (d == FormulaDialect.Local)
                    s = s.Replace(".", CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator == "," ? "," : ".");
                sb.Append(s);
            }
            else if (n is StringNode) sb.Append('"').Append(((StringNode)n).Value.Replace("\"", "\"\"")).Append('"');
            else if (n is BoolNode)
            {
                bool b = ((BoolNode)n).Value;
                sb.Append(d == FormulaDialect.Local ? (b ? "WAHR" : "FALSCH") : (b ? "TRUE" : "FALSE"));
            }
            else if (n is ErrorNode) sb.Append(d == FormulaDialect.Local ? ((ErrorNode)n).Error.Code : ((ErrorNode)n).Error.EnglishCode);
            else if (n is NameNode) sb.Append(((NameNode)n).Text);
            else if (n is RefNode) WriteRef(sb, (RefNode)n, true);
            else if (n is RangeNode)
            {
                var r = (RangeNode)n;
                WriteRef(sb, r.From, true);
                sb.Append(':');
                WriteRef(sb, r.To, false);
            }
            else if (n is ParenNode)
            {
                sb.Append('(');
                Write(sb, ((ParenNode)n).Inner, d);
                sb.Append(')');
            }
            else if (n is UnaryNode)
            {
                var u = (UnaryNode)n;
                if (u.Op == '%') { Write(sb, u.Operand, d); sb.Append('%'); }
                else { sb.Append(u.Op); Write(sb, u.Operand, d); }
            }
            else if (n is BinaryNode)
            {
                var b = (BinaryNode)n;
                Write(sb, b.Left, d);
                sb.Append(b.Op);
                Write(sb, b.Right, d);
            }
            else if (n is FuncNode)
            {
                var f = (FuncNode)n;
                sb.Append(d == FormulaDialect.Local ? Functions.LocalName(f.Name) : f.Name);
                sb.Append('(');
                for (int i = 0; i < f.Args.Count; i++)
                {
                    if (i > 0) sb.Append(d == FormulaDialect.Local ? ";" : ",");
                    Write(sb, f.Args[i], d);
                }
                sb.Append(')');
            }
        }

        private static void WriteRef(StringBuilder sb, RefNode r, bool withSheet)
        {
            if (withSheet && r.Sheet != null) sb.Append(QuoteSheet(r.Sheet)).Append('!');
            if (r.Row < 0 || r.Col < 0) { sb.Append(CalcError.Ref.Code); return; }
            if (r.AbsCol) sb.Append('$');
            sb.Append(CellAddress.ColumnName(r.Col));
            if (r.WholeColumn) return;
            if (r.AbsRow) sb.Append('$');
            sb.Append(r.Row + 1);
        }

        public static string QuoteSheet(string name)
        {
            bool simple = name.Length > 0 && !char.IsDigit(name[0]);
            foreach (var c in name) if (!(char.IsLetterOrDigit(c) || c == '_' || c == '.')) simple = false;
            // Namen, die wie Zellbezüge aussehen, müssen ebenfalls in Hochkommas
            int r, cc;
            if (CellAddress.TryParse(name, out r, out cc)) simple = false;
            return simple ? name : "'" + name.Replace("'", "''") + "'";
        }
    }
}
