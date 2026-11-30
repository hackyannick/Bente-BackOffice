using System;
using System.Collections.Generic;
using System.Linq;

namespace BenteOffice.Calc.Model
{
    public interface IUndoAction
    {
        string Name { get; }
        void Undo();
        void Redo();
    }

    /// <summary>Änderung einzelner Zellen eines Blatts (vorher/nachher).</summary>
    public sealed class CellsUndoAction : IUndoAction
    {
        private readonly Sheet _sheet;
        private readonly Dictionary<long, Cell> _before = new Dictionary<long, Cell>();
        private readonly Dictionary<long, Cell> _after = new Dictionary<long, Cell>();
        private readonly HashSet<long> _keys = new HashSet<long>();

        public string Name { get; private set; }
        public Sheet Sheet { get { return _sheet; } }

        /// <summary>Merkt sich den Zustand aller vorhandenen Zellen im Bereich.</summary>
        public CellsUndoAction(Sheet sheet, string name, IEnumerable<CellRange> ranges)
        {
            _sheet = sheet;
            Name = name;
            var list = ranges.ToList();
            foreach (var kv in sheet.AllCells)
            {
                int r = CellAddress.KeyRow(kv.Key), c = CellAddress.KeyCol(kv.Key);
                if (list.Any(x => x.Contains(r, c)))
                {
                    _keys.Add(kv.Key);
                    _before[kv.Key] = kv.Value.Clone();
                }
            }
            // kleine Bereiche vollständig registrieren (für neu angelegte Zellen)
            foreach (var rg in list)
            {
                if ((long)rg.Rows * rg.Cols > 200000) continue;
                for (int r = rg.R1; r <= rg.R2; r++)
                    for (int c = rg.C1; c <= rg.C2; c++)
                        _keys.Add(CellAddress.Key(r, c));
            }
        }

        public CellsUndoAction(Sheet sheet, string name, CellRange range) : this(sheet, name, new[] { range }) { }

        /// <summary>Nach der Änderung aufrufen.</summary>
        public void Complete()
        {
            foreach (var k in _keys)
            {
                var c = _sheet.GetCell(CellAddress.KeyRow(k), CellAddress.KeyCol(k));
                if (c != null) _after[k] = c.Clone();
            }
            // nachträglich angelegte Zellen außerhalb bekannter Schlüssel ignorieren
        }

        private void Apply(Dictionary<long, Cell> state)
        {
            foreach (var k in _keys)
            {
                Cell c;
                state.TryGetValue(k, out c);
                _sheet.SetCell(CellAddress.KeyRow(k), CellAddress.KeyCol(k), c == null ? null : c.Clone());
            }
        }

        public void Undo() { Apply(_before); }
        public void Redo() { Apply(_after); }
    }

    /// <summary>Vollständiger Schnappschuss der Arbeitsmappe (für Strukturänderungen).</summary>
    public sealed class SnapshotUndoAction : IUndoAction
    {
        private readonly Workbook _book;
        private readonly List<SheetSnapshot> _before;
        private List<SheetSnapshot> _after;
        public string Name { get; private set; }

        public SnapshotUndoAction(Workbook book, string name)
        {
            _book = book;
            Name = name;
            _before = book.Snapshot();
        }

        public void Complete() { _after = _book.Snapshot(); }
        public void Undo() { _book.Restore(_before); }
        public void Redo() { _book.Restore(_after); }
    }

    public sealed class UndoManager
    {
        private readonly Stack<IUndoAction> _undo = new Stack<IUndoAction>();
        private readonly Stack<IUndoAction> _redo = new Stack<IUndoAction>();
        public const int MaxDepth = 100;

        public event EventHandler Changed;

        public bool CanUndo { get { return _undo.Count > 0; } }
        public bool CanRedo { get { return _redo.Count > 0; } }
        public string UndoName { get { return CanUndo ? _undo.Peek().Name : null; } }
        public string RedoName { get { return CanRedo ? _redo.Peek().Name : null; } }

        public void Push(IUndoAction a)
        {
            _undo.Push(a);
            _redo.Clear();
            if (_undo.Count > MaxDepth)
            {
                var keep = _undo.Take(MaxDepth).Reverse().ToList();
                _undo.Clear();
                foreach (var k in keep) _undo.Push(k);
            }
            Raise();
        }

        public IUndoAction Undo()
        {
            if (!CanUndo) return null;
            var a = _undo.Pop();
            a.Undo();
            _redo.Push(a);
            Raise();
            return a;
        }

        public IUndoAction Redo()
        {
            if (!CanRedo) return null;
            var a = _redo.Pop();
            a.Redo();
            _undo.Push(a);
            Raise();
            return a;
        }

        public void Clear() { _undo.Clear(); _redo.Clear(); Raise(); }

        private void Raise()
        {
            var h = Changed;
            if (h != null) h(this, EventArgs.Empty);
        }
    }
}
