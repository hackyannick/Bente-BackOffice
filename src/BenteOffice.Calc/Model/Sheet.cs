using System;
using System.Collections.Generic;
using System.Linq;
using BenteOffice.Calc.Engine;

namespace BenteOffice.Calc.Model
{
    public sealed class Cell
    {
        /// <summary>Eingabetext (Konstante wie eingegeben oder Formel mit '=').</summary>
        public string Input;
        /// <summary>Syntaxbaum bei Formeln, sonst null.</summary>
        public Node Formula;
        /// <summary>Wert: double, string, bool, CalcError oder null.</summary>
        public object Value;
        public CellStyle Style = CellStyle.Default;

        // Berechnungsstatus: 0 = offen, 1 = in Arbeit, 2 = fertig
        internal int CalcState;

        public bool IsFormula { get { return Formula != null; } }
        public bool IsEmpty { get { return Formula == null && Value == null; } }

        public Cell Clone()
        {
            return new Cell { Input = Input, Formula = Formula == null ? null : Formula.Clone(), Value = Value, Style = Style };
        }
    }

    public sealed class Sheet
    {
        public const int DefaultColWidth = 64;
        public const int DefaultRowHeight = 17;

        private readonly Dictionary<long, Cell> _cells = new Dictionary<long, Cell>();
        public Dictionary<int, int> ColWidths = new Dictionary<int, int>();
        public Dictionary<int, int> RowHeights = new Dictionary<int, int>();
        public bool ShowGridLines = true;

        private int _maxRow = -1, _maxCol = -1;
        private bool _boundsDirty = true;

        public Sheet(Workbook book, string name) { Book = book; Name = name; }

        public Workbook Book { get; private set; }
        public string Name { get; set; }

        public IEnumerable<KeyValuePair<long, Cell>> AllCells { get { return _cells; } }
        public int CellCount { get { return _cells.Count; } }

        public Cell GetCell(int row, int col)
        {
            Cell c;
            _cells.TryGetValue(CellAddress.Key(row, col), out c);
            return c;
        }

        public Cell GetOrCreate(int row, int col)
        {
            var key = CellAddress.Key(row, col);
            Cell c;
            if (!_cells.TryGetValue(key, out c))
            {
                c = new Cell();
                _cells[key] = c;
                _boundsDirty = true;
            }
            return c;
        }

        public void SetCell(int row, int col, Cell cell)
        {
            var key = CellAddress.Key(row, col);
            if (cell == null || (cell.IsEmpty && cell.Style.IsDefault)) _cells.Remove(key);
            else _cells[key] = cell;
            _boundsDirty = true;
        }

        public void RemoveIfEmpty(int row, int col)
        {
            var c = GetCell(row, col);
            if (c != null && c.IsEmpty && c.Style.IsDefault) { _cells.Remove(CellAddress.Key(row, col)); _boundsDirty = true; }
        }

        public object GetValue(int row, int col)
        {
            var c = GetCell(row, col);
            return c == null ? null : c.Value;
        }

        public CellStyle GetStyle(int row, int col)
        {
            var c = GetCell(row, col);
            return c == null ? CellStyle.Default : c.Style;
        }

        private void UpdateBounds()
        {
            if (!_boundsDirty) return;
            _maxRow = -1; _maxCol = -1;
            foreach (var k in _cells.Keys)
            {
                int r = CellAddress.KeyRow(k), c = CellAddress.KeyCol(k);
                if (r > _maxRow) _maxRow = r;
                if (c > _maxCol) _maxCol = c;
            }
            _boundsDirty = false;
        }

        /// <summary>Letzte belegte Zeile (−1 wenn leer).</summary>
        public int MaxRow { get { UpdateBounds(); return _maxRow; } }
        public int MaxCol { get { UpdateBounds(); return _maxCol; } }

        /// <summary>Bereich mit Inhalt (ohne reine Formatzellen am Rand zu ignorieren).</summary>
        public CellRange? UsedRange
        {
            get
            {
                int minR = int.MaxValue, minC = int.MaxValue, maxR = -1, maxC = -1;
                foreach (var kv in _cells)
                {
                    if (kv.Value.IsEmpty && kv.Value.Style.BackColor.IsEmpty && kv.Value.Style.Borders == Borders.None) continue;
                    int r = CellAddress.KeyRow(kv.Key), c = CellAddress.KeyCol(kv.Key);
                    minR = Math.Min(minR, r); minC = Math.Min(minC, c);
                    maxR = Math.Max(maxR, r); maxC = Math.Max(maxC, c);
                }
                if (maxR < 0) return null;
                return new CellRange(0, 0, maxR, maxC);
            }
        }

        public int GetColWidth(int col) { int w; return ColWidths.TryGetValue(col, out w) ? w : DefaultColWidth; }
        public int GetRowHeight(int row) { int h; return RowHeights.TryGetValue(row, out h) ? h : DefaultRowHeight; }

        // ------------- Strukturänderungen (ohne Bezugsanpassung) -------------

        internal void ShiftCells(Func<int, int, long?> map)
        {
            var old = _cells.ToList();
            _cells.Clear();
            foreach (var kv in old)
            {
                var nk = map(CellAddress.KeyRow(kv.Key), CellAddress.KeyCol(kv.Key));
                if (nk.HasValue) _cells[nk.Value] = kv.Value;
            }
            _boundsDirty = true;
        }

        internal static Dictionary<int, int> ShiftDict(Dictionary<int, int> d, int at, int count)
        {
            var res = new Dictionary<int, int>();
            foreach (var kv in d)
            {
                if (kv.Key < at) res[kv.Key] = kv.Value;
                else if (count > 0) res[kv.Key + count] = kv.Value;
                else if (kv.Key >= at - count) res[kv.Key + count] = kv.Value;
            }
            return res;
        }

        // ------------- Schnappschuss für Rückgängig -------------

        public SheetSnapshot Snapshot()
        {
            var s = new SheetSnapshot
            {
                Owner = this,
                Name = Name,
                Cells = _cells.ToDictionary(k => k.Key, v => v.Value.Clone()),
                ColWidths = new Dictionary<int, int>(ColWidths),
                RowHeights = new Dictionary<int, int>(RowHeights),
                ShowGridLines = ShowGridLines
            };
            return s;
        }

        public void Restore(SheetSnapshot s)
        {
            Name = s.Name;
            _cells.Clear();
            foreach (var kv in s.Cells) _cells[kv.Key] = kv.Value.Clone();
            ColWidths = new Dictionary<int, int>(s.ColWidths);
            RowHeights = new Dictionary<int, int>(s.RowHeights);
            ShowGridLines = s.ShowGridLines;
            _boundsDirty = true;
        }
    }

    public sealed class SheetSnapshot
    {
        public Sheet Owner;
        public string Name;
        public Dictionary<long, Cell> Cells;
        public Dictionary<int, int> ColWidths, RowHeights;
        public bool ShowGridLines;
    }
}
