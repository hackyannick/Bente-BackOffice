using System;
using System.Text;

namespace BenteOffice.Calc.Model
{
    /// <summary>Hilfsfunktionen für Zelladressen (A1-Schreibweise). Zeilen und Spalten sind 0-basiert.</summary>
    public static class CellAddress
    {
        public const int MaxRows = 65536;
        public const int MaxCols = 256;

        public static string ColumnName(int col)
        {
            var sb = new StringBuilder();
            col++;
            while (col > 0)
            {
                int m = (col - 1) % 26;
                sb.Insert(0, (char)('A' + m));
                col = (col - 1) / 26;
            }
            return sb.ToString();
        }

        /// <summary>Spaltenbuchstaben → Index; -1 bei ungültiger Angabe.</summary>
        public static int ColumnIndex(string letters)
        {
            if (string.IsNullOrEmpty(letters) || letters.Length > 3) return -1;
            int n = 0;
            foreach (var ch in letters.ToUpperInvariant())
            {
                if (ch < 'A' || ch > 'Z') return -1;
                n = n * 26 + (ch - 'A' + 1);
            }
            return n - 1;
        }

        public static string ToA1(int row, int col)
        {
            return ColumnName(col) + (row + 1);
        }

        public static bool TryParse(string text, out int row, out int col)
        {
            row = col = -1;
            if (string.IsNullOrWhiteSpace(text)) return false;
            text = text.Trim().Replace("$", "").ToUpperInvariant();
            int i = 0;
            while (i < text.Length && char.IsLetter(text[i])) i++;
            if (i == 0 || i == text.Length) return false;
            col = ColumnIndex(text.Substring(0, i));
            int r;
            if (!int.TryParse(text.Substring(i), out r)) return false;
            row = r - 1;
            return col >= 0 && col < MaxCols && row >= 0 && row < MaxRows;
        }

        /// <summary>Parst "A1" oder "A1:C5".</summary>
        public static bool TryParseRange(string text, out int r1, out int c1, out int r2, out int c2)
        {
            r1 = c1 = r2 = c2 = -1;
            if (text == null) return false;
            var parts = text.Split(':');
            if (parts.Length == 1)
            {
                if (!TryParse(parts[0], out r1, out c1)) return false;
                r2 = r1; c2 = c1;
                return true;
            }
            if (parts.Length != 2) return false;
            if (!TryParse(parts[0], out r1, out c1) || !TryParse(parts[1], out r2, out c2)) return false;
            if (r2 < r1) { var t = r1; r1 = r2; r2 = t; }
            if (c2 < c1) { var t = c1; c1 = c2; c2 = t; }
            return true;
        }

        public static long Key(int row, int col) { return ((long)row << 9) | (uint)col; }
        public static int KeyRow(long key) { return (int)(key >> 9); }
        public static int KeyCol(long key) { return (int)(key & 511); }
    }

    /// <summary>Rechteckiger Zellbereich (inklusive).</summary>
    public struct CellRange
    {
        public int R1, C1, R2, C2;

        public CellRange(int r1, int c1, int r2, int c2)
        {
            R1 = Math.Min(r1, r2); R2 = Math.Max(r1, r2);
            C1 = Math.Min(c1, c2); C2 = Math.Max(c1, c2);
        }

        public int Rows { get { return R2 - R1 + 1; } }
        public int Cols { get { return C2 - C1 + 1; } }
        public bool Contains(int r, int c) { return r >= R1 && r <= R2 && c >= C1 && c <= C2; }
        public bool IsSingle { get { return R1 == R2 && C1 == C2; } }

        public override string ToString()
        {
            return IsSingle ? CellAddress.ToA1(R1, C1) : CellAddress.ToA1(R1, C1) + ":" + CellAddress.ToA1(R2, C2);
        }
    }
}
