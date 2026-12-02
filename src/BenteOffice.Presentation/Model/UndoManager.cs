using System;
using System.Collections.Generic;

namespace BenteOffice.Presentation.Model
{
    /// <summary>Rückgängig/Wiederholen über Momentaufnahmen der ganzen Präsentation.</summary>
    public sealed class UndoManager
    {
        public sealed class Snapshot
        {
            public PresentationDocument Document;
            public int SlideIndex;
            public string Description;
        }

        private readonly List<Snapshot> _undo = new List<Snapshot>();
        private readonly List<Snapshot> _redo = new List<Snapshot>();

        public int Limit { get; set; }

        public UndoManager() { Limit = 40; }

        public bool CanUndo { get { return _undo.Count > 0; } }
        public bool CanRedo { get { return _redo.Count > 0; } }

        public string UndoDescription { get { return _undo.Count > 0 ? _undo[_undo.Count - 1].Description : null; } }
        public string RedoDescription { get { return _redo.Count > 0 ? _redo[_redo.Count - 1].Description : null; } }

        /// <summary>Speichert den Zustand vor einer Änderung.</summary>
        public void Push(PresentationDocument current, int slideIndex, string description)
        {
            _undo.Add(new Snapshot { Document = current.Clone(), SlideIndex = slideIndex, Description = description });
            while (_undo.Count > Math.Max(1, Limit)) _undo.RemoveAt(0);
            _redo.Clear();
        }

        /// <summary>Entfernt die letzte Momentaufnahme (wenn sich doch nichts geändert hat).</summary>
        public void DropLast()
        {
            if (_undo.Count > 0) _undo.RemoveAt(_undo.Count - 1);
        }

        public Snapshot Undo(PresentationDocument current, int slideIndex)
        {
            if (_undo.Count == 0) return null;
            var s = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            _redo.Add(new Snapshot { Document = current.Clone(), SlideIndex = slideIndex, Description = s.Description });
            return s;
        }

        public Snapshot Redo(PresentationDocument current, int slideIndex)
        {
            if (_redo.Count == 0) return null;
            var s = _redo[_redo.Count - 1];
            _redo.RemoveAt(_redo.Count - 1);
            _undo.Add(new Snapshot { Document = current.Clone(), SlideIndex = slideIndex, Description = s.Description });
            return s;
        }

        public void Clear()
        {
            _undo.Clear();
            _redo.Clear();
        }
    }
}
