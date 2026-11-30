using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using BenteOffice.Calc.Engine;
using BenteOffice.Calc.Model;
using BenteOffice.Common.Theming;

namespace BenteOffice.Calc.UI
{
    public class CommitEventArgs : EventArgs
    {
        public int Row, Col;
        public string Text;
    }

    /// <summary>
    /// Tabellenraster: DataGridView im VirtualMode mit eigener Bereichsauswahl und eigener Zeichnung
    /// im Stil von Office 2003 (256 Spalten × 65536 Zeilen).
    /// </summary>
    public class SheetView : DataGridView, IThemeable
    {
        private Sheet _sheet;
        private int _extRow, _extCol;     // gegenüberliegende Ecke der Auswahl
        private bool _suppressReset;
        private enum DragMode { None, Cells, Columns, Rows }
        private DragMode _drag;
        private readonly Timer _scrollTimer = new Timer { Interval = 60 };
        private bool _loadingLayout;
        private readonly List<int> _customRows = new List<int>();

        private static readonly Color GridLineColor = Color.FromArgb(208, 215, 229);
        private readonly Dictionary<string, Font> _fonts = new Dictionary<string, Font>();

        public event EventHandler SelectionRangeChanged;
        public event EventHandler<CommitEventArgs> CommitRequested;
        public event EventHandler DeleteRequested;
        public event EventHandler EditingStateChanged;

        public SheetView()
        {
            DoubleBuffered = true;
            VirtualMode = true;
            AllowUserToAddRows = false;
            AllowUserToDeleteRows = false;
            AllowUserToOrderColumns = false;
            AllowUserToResizeColumns = true;
            AllowUserToResizeRows = true;
            MultiSelect = false;
            SelectionMode = DataGridViewSelectionMode.CellSelect;
            EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
            StandardTab = false;
            ShowCellToolTips = false;
            ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable;
            ShowCellErrors = false;
            ShowRowErrors = false;
            EnableHeadersVisualStyles = false;
            BorderStyle = BorderStyle.None;
            CellBorderStyle = DataGridViewCellBorderStyle.None;
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            ColumnHeadersHeight = 18;
            RowHeadersWidthSizeMode = DataGridViewRowHeadersWidthSizeMode.DisableResizing;
            RowHeadersWidth = 44;
            RowTemplate.Height = Sheet.DefaultRowHeight;
            RowTemplate.Resizable = DataGridViewTriState.True;
            DefaultCellStyle.Font = new Font(CellStyle.DefaultFont, CellStyle.DefaultSize);
            DefaultCellStyle.WrapMode = DataGridViewTriState.False;

            var cols = new DataGridViewColumn[CellAddress.MaxCols];
            for (int c = 0; c < CellAddress.MaxCols; c++)
            {
                cols[c] = new DataGridViewTextBoxColumn
                {
                    HeaderText = CellAddress.ColumnName(c),
                    SortMode = DataGridViewColumnSortMode.NotSortable,
                    Width = Sheet.DefaultColWidth,
                    MinimumWidth = 2,
                    FillWeight = 1
                };
            }
            Columns.AddRange(cols);
            RowCount = CellAddress.MaxRows;

            _scrollTimer.Tick += ScrollTimerTick;
            ApplyTheme(ThemeManager.Current);
        }

        // ================= Eigenschaften =================

        public Workbook Book { get; set; }

        public Sheet Sheet
        {
            get { return _sheet; }
            set
            {
                if (IsCurrentCellInEditMode) EndEdit();
                _sheet = value;
                ApplySheetLayout();
                Invalidate();
            }
        }

        public int ActiveRow { get { return CurrentCell != null ? CurrentCell.RowIndex : 0; } }
        public int ActiveCol { get { return CurrentCell != null ? CurrentCell.ColumnIndex : 0; } }

        public CellRange Selection
        {
            get { return EffectiveSelection; }
        }

        public bool ShowGridLines { get { return _sheet == null || _sheet.ShowGridLines; } }

        /// <summary>Setzt Auswahl (aktive Zelle = r1/c1).</summary>
        public void Select(int r1, int c1, int r2, int c2)
        {
            r1 = Clamp(r1, CellAddress.MaxRows); r2 = Clamp(r2, CellAddress.MaxRows);
            c1 = Clamp(c1, CellAddress.MaxCols); c2 = Clamp(c2, CellAddress.MaxCols);
            _suppressReset = true;
            try
            {
                if (CurrentCell == null || CurrentCell.RowIndex != r1 || CurrentCell.ColumnIndex != c1)
                    CurrentCell = this[c1, r1];
            }
            finally { _suppressReset = false; }
            _extRow = r2; _extCol = c2;
            _explicit = null;
            Invalidate();
            RaiseSelection();
        }

        private static int Clamp(int v, int max) { return Math.Max(0, Math.Min(max - 1, v)); }

        private void RaiseSelection()
        {
            var h = SelectionRangeChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        public void ApplySheetLayout()
        {
            if (_sheet == null) return;
            _loadingLayout = true;
            try
            {
                SuspendLayout();
                for (int c = 0; c < CellAddress.MaxCols; c++)
                {
                    int w = _sheet.GetColWidth(c);
                    if (Columns[c].Width != w) Columns[c].Width = w;
                }
                foreach (var r in _customRows)
                    if (!_sheet.RowHeights.ContainsKey(r) && r < RowCount) Rows[r].Height = Sheet.DefaultRowHeight;
                _customRows.Clear();
                foreach (var kv in _sheet.RowHeights)
                {
                    if (kv.Key >= RowCount) continue;
                    Rows[kv.Key].Height = Math.Max(2, kv.Value);
                    _customRows.Add(kv.Key);
                }
                ResumeLayout();
            }
            finally { _loadingLayout = false; }
        }

        protected override void OnColumnWidthChanged(DataGridViewColumnEventArgs e)
        {
            base.OnColumnWidthChanged(e);
            if (_loadingLayout || _sheet == null) return;
            if (e.Column.Width == Sheet.DefaultColWidth) _sheet.ColWidths.Remove(e.Column.Index);
            else _sheet.ColWidths[e.Column.Index] = e.Column.Width;
            LayoutChanged();
        }

        protected override void OnRowHeightChanged(DataGridViewRowEventArgs e)
        {
            base.OnRowHeightChanged(e);
            if (_loadingLayout || _sheet == null) return;
            _sheet.RowHeights[e.Row.Index] = e.Row.Height;
            if (!_customRows.Contains(e.Row.Index)) _customRows.Add(e.Row.Index);
            LayoutChanged();
        }

        public event EventHandler LayoutModified;
        private void LayoutChanged()
        {
            var h = LayoutModified;
            if (h != null) h(this, EventArgs.Empty);
        }

        public void ApplyTheme(OfficeTheme theme)
        {
            BackgroundColor = theme.Workspace;
            GridColor = GridLineColor;
            ColumnHeadersDefaultCellStyle.BackColor = theme.ToolMiddle;
            RowHeadersDefaultCellStyle.BackColor = theme.ToolMiddle;
            Invalidate();
        }

        // ================= Virtueller Modus / Bearbeitung =================

        protected override void OnCellValueNeeded(DataGridViewCellValueEventArgs e)
        {
            base.OnCellValueNeeded(e);
            if (_sheet == null) return;
            var c = _sheet.GetCell(e.RowIndex, e.ColumnIndex);
            e.Value = c == null ? null : c.Input;
        }

        protected override void OnCellValuePushed(DataGridViewCellValueEventArgs e)
        {
            base.OnCellValuePushed(e);
            var h = CommitRequested;
            if (h != null) h(this, new CommitEventArgs { Row = e.RowIndex, Col = e.ColumnIndex, Text = e.Value as string ?? (e.Value == null ? "" : e.Value.ToString()) });
        }

        protected override void OnCellValidating(DataGridViewCellValidatingEventArgs e)
        {
            base.OnCellValidating(e);
            if (!IsCurrentCellInEditMode || !IsCurrentCellDirty) return;
            var text = e.FormattedValue as string;
            if (text != null && text.Length > 1 && text[0] == '=')
            {
                try { FormulaParser.Parse(text, FormulaDialect.Local); }
                catch (FormulaSyntaxException ex)
                {
                    MessageBox.Show(FindForm(), "Die eingegebene Formel enthält einen Fehler.\r\n\r\n" + ex.Message, "Bente Tabelle", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    e.Cancel = true;
                }
            }
        }

        protected override void OnCellBeginEdit(DataGridViewCellCancelEventArgs e)
        {
            base.OnCellBeginEdit(e);
            // Auswahl auf aktive Zelle reduzieren
            _extRow = e.RowIndex; _extCol = e.ColumnIndex;
            _explicit = null;
            RaiseEditingState();
        }

        protected override void OnCellEndEdit(DataGridViewCellEventArgs e)
        {
            base.OnCellEndEdit(e);
            RaiseEditingState();
        }

        private void RaiseEditingState()
        {
            var h = EditingStateChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnEditingControlShowing(DataGridViewEditingControlShowingEventArgs e)
        {
            base.OnEditingControlShowing(e);
            if (_sheet == null || CurrentCell == null) return;
            var st = _sheet.GetStyle(CurrentCell.RowIndex, CurrentCell.ColumnIndex);
            e.CellStyle.Font = GetFont(st);
            e.CellStyle.BackColor = st.BackColor.IsEmpty ? Color.White : st.BackColor;
            e.CellStyle.ForeColor = st.ForeColor.IsEmpty ? Color.Black : st.ForeColor;
            e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        }

        protected override void OnCurrentCellChanged(EventArgs e)
        {
            base.OnCurrentCellChanged(e);
            if (_suppressReset || CurrentCell == null) return;
            _explicit = null;
            _extRow = CurrentCell.RowIndex;
            _extCol = CurrentCell.ColumnIndex;
            Invalidate();
            RaiseSelection();
        }

        // ================= Tastatur =================

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            // Strg+Taste (ohne AltGr) darf keine Bearbeitung starten
            if (!IsCurrentCellInEditMode && (ModifierKeys & Keys.Control) == Keys.Control && (ModifierKeys & Keys.Alt) != Keys.Alt)
            {
                e.Handled = true;
                return;
            }
            base.OnKeyPress(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!IsCurrentCellInEditMode && e.Control && !e.Alt && e.KeyCode >= Keys.A && e.KeyCode <= Keys.Z)
            {
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override bool ProcessKeyEventArgs(ref Message m)
        {
            const int WM_CHAR = 0x0102;
            if (m.Msg == WM_CHAR && !IsCurrentCellInEditMode && (ModifierKeys & Keys.Control) == Keys.Control && (ModifierKeys & Keys.Alt) != Keys.Alt)
                return true;
            return base.ProcessKeyEventArgs(ref m);
        }

        protected override bool ProcessDataGridViewKey(KeyEventArgs e)
        {
            if (CurrentCell == null) return base.ProcessDataGridViewKey(e);
            bool shift = e.Shift, ctrl = e.Control;
            int dr = 0, dc = 0;
            switch (e.KeyCode)
            {
                case Keys.Up: dr = -1; break;
                case Keys.Down: dr = 1; break;
                case Keys.Left: dc = -1; break;
                case Keys.Right: dc = 1; break;
                case Keys.Delete:
                    if (!ctrl && !shift)
                    {
                        var h = DeleteRequested;
                        if (h != null) h(this, EventArgs.Empty);
                        return true;
                    }
                    break;
                case Keys.Home:
                    if (ctrl) { Select(0, 0, 0, 0); ScrollTo(0, 0); return true; }
                    if (shift) { _extCol = 0; ScrollTo(_extRow, 0); Invalidate(); RaiseSelection(); return true; }
                    Select(ActiveRow, 0, ActiveRow, 0); ScrollTo(ActiveRow, 0);
                    return true;
                case Keys.End:
                    if (ctrl && _sheet != null)
                    {
                        int r = Math.Max(0, _sheet.MaxRow), c = Math.Max(0, _sheet.MaxCol);
                        if (shift) { _extRow = r; _extCol = c; Invalidate(); RaiseSelection(); }
                        else Select(r, c, r, c);
                        ScrollTo(r, c);
                        return true;
                    }
                    break;
                case Keys.A:
                    if (ctrl) { SelectAllCells(); return true; }
                    break;
                case Keys.Space:
                    if (ctrl) { SelectColumns(ActiveCol, _extCol); return true; }
                    if (shift) { SelectRows(ActiveRow, _extRow); return true; }
                    break;
            }
            if (dr != 0 || dc != 0)
            {
                if (shift)
                {
                    _explicit = null;
                    int r = _extRow, c = _extCol;
                    if (ctrl) Jump(ref r, ref c, dr, dc); else { r += dr; c += dc; }
                    _extRow = Clamp(r, CellAddress.MaxRows);
                    _extCol = Clamp(c, CellAddress.MaxCols);
                    ScrollTo(_extRow, _extCol);
                    Invalidate();
                    RaiseSelection();
                    return true;
                }
                if (ctrl)
                {
                    int r = ActiveRow, c = ActiveCol;
                    Jump(ref r, ref c, dr, dc);
                    Select(r, c, r, c);
                    ScrollTo(r, c);
                    return true;
                }
            }
            if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Tab) && !Selection.IsSingle && !ctrl)
            {
                // Innerhalb der Auswahl weiterspringen
                var sel = Selection;
                int r = ActiveRow, c = ActiveCol;
                if (e.KeyCode == Keys.Enter)
                {
                    r += shift ? -1 : 1;
                    if (r > sel.R2) { r = sel.R1; c++; if (c > sel.C2) c = sel.C1; }
                    if (r < sel.R1) { r = sel.R2; c--; if (c < sel.C1) c = sel.C2; }
                }
                else
                {
                    c += shift ? -1 : 1;
                    if (c > sel.C2) { c = sel.C1; r++; if (r > sel.R2) r = sel.R1; }
                    if (c < sel.C1) { c = sel.C2; r--; if (r < sel.R1) r = sel.R2; }
                }
                MoveActiveWithin(sel, r, c);
                return true;
            }
            return base.ProcessDataGridViewKey(e);
        }

        /// <summary>Verschiebt die aktive Zelle, ohne die Auswahl aufzuheben.</summary>
        public void MoveActiveWithin(CellRange sel, int r, int c)
        {
            _suppressReset = true;
            try { CurrentCell = this[c, r]; } finally { _suppressReset = false; }
            _explicit = sel;
            ScrollTo(r, c);
            Invalidate();
            RaiseSelection();
        }

        private CellRange? _explicit;

        /// <summary>Auswahlbereich unter Berücksichtigung einer festgehaltenen Auswahl (Enter innerhalb der Auswahl).</summary>
        public CellRange EffectiveSelection
        {
            get
            {
                if (_explicit.HasValue && _explicit.Value.Contains(ActiveRow, ActiveCol)) return _explicit.Value;
                _explicit = null;
                return new CellRange(ActiveRow, ActiveCol, _extRow, _extCol);
            }
        }

        private void Jump(ref int r, ref int c, int dr, int dc)
        {
            if (_sheet == null) return;
            Func<int, int, bool> filled = (rr, cc) => { var x = _sheet.GetCell(rr, cc); return x != null && !x.IsEmpty; };
            int maxR = CellAddress.MaxRows - 1, maxC = CellAddress.MaxCols - 1;
            int nr = r + dr, nc = c + dc;
            if (nr < 0 || nr > maxR || nc < 0 || nc > maxC) return;
            bool cur = filled(r, c), next = filled(nr, nc);
            if (cur && next)
            {
                while (nr + dr >= 0 && nr + dr <= maxR && nc + dc >= 0 && nc + dc <= maxC && filled(nr + dr, nc + dc)) { nr += dr; nc += dc; }
            }
            else
            {
                // bis zur nächsten gefüllten Zelle oder an den Rand
                int limitR = dr > 0 ? Math.Min(maxR, Math.Max(_sheet.MaxRow, r) + 1) : 0;
                int limitC = dc > 0 ? Math.Min(maxC, Math.Max(_sheet.MaxCol, c) + 1) : 0;
                while (!filled(nr, nc))
                {
                    if ((dr != 0 && nr == (dr > 0 ? limitR : 0)) || (dc != 0 && nc == (dc > 0 ? limitC : 0)))
                    {
                        if (dr > 0 && nr >= _sheet.MaxRow) nr = maxR;
                        if (dc > 0 && nc >= _sheet.MaxCol) nc = maxC;
                        break;
                    }
                    nr += dr; nc += dc;
                }
            }
            r = nr; c = nc;
        }

        public void ScrollTo(int r, int c)
        {
            try
            {
                int visRows = DisplayedRowCount(false);
                if (r < FirstDisplayedScrollingRowIndex) FirstDisplayedScrollingRowIndex = r;
                else if (r >= FirstDisplayedScrollingRowIndex + visRows) FirstDisplayedScrollingRowIndex = Math.Max(0, r - visRows + 1);
                int visCols = DisplayedColumnCount(false);
                if (c < FirstDisplayedScrollingColumnIndex) FirstDisplayedScrollingColumnIndex = c;
                else if (c >= FirstDisplayedScrollingColumnIndex + visCols) FirstDisplayedScrollingColumnIndex = Math.Max(0, c - visCols + 1);
            }
            catch (InvalidOperationException) { }
        }

        public void SelectAllCells()
        {
            if (IsCurrentCellInEditMode) EndEdit();
            int fr = Math.Max(0, FirstDisplayedScrollingRowIndex), fc = Math.Max(0, FirstDisplayedScrollingColumnIndex);
            _suppressReset = true;
            try { CurrentCell = this[fc, fr]; } finally { _suppressReset = false; }
            // Aktive Zelle bleibt sichtbar, Auswahl umfasst alles
            _explicit = new CellRange(0, 0, CellAddress.MaxRows - 1, CellAddress.MaxCols - 1);
            _extRow = fr == 0 ? CellAddress.MaxRows - 1 : 0;
            _extCol = fc == 0 ? CellAddress.MaxCols - 1 : 0;
            Invalidate();
            RaiseSelection();
        }

        public void SelectColumns(int c1, int c2)
        {
            if (IsCurrentCellInEditMode) EndEdit();
            int fr = Math.Max(0, FirstDisplayedScrollingRowIndex);
            _suppressReset = true;
            try { CurrentCell = this[c1, fr]; } finally { _suppressReset = false; }
            _explicit = new CellRange(0, Math.Min(c1, c2), CellAddress.MaxRows - 1, Math.Max(c1, c2));
            _extRow = fr == 0 ? CellAddress.MaxRows - 1 : 0;
            _extCol = c2;
            Invalidate();
            RaiseSelection();
        }

        public void SelectRows(int r1, int r2)
        {
            if (IsCurrentCellInEditMode) EndEdit();
            int fc = Math.Max(0, FirstDisplayedScrollingColumnIndex);
            _suppressReset = true;
            try { CurrentCell = this[fc, r1]; } finally { _suppressReset = false; }
            _explicit = new CellRange(Math.Min(r1, r2), 0, Math.Max(r1, r2), CellAddress.MaxCols - 1);
            _extRow = r2;
            _extCol = fc == 0 ? CellAddress.MaxCols - 1 : 0;
            Invalidate();
            RaiseSelection();
        }

        public bool IsWholeColumnSelection { get { var s = EffectiveSelection; return s.R1 == 0 && s.R2 == CellAddress.MaxRows - 1; } }
        public bool IsWholeRowSelection { get { var s = EffectiveSelection; return s.C1 == 0 && s.C2 == CellAddress.MaxCols - 1; } }

        // ================= Maus =================

        private int _dragAnchorRow, _dragAnchorCol;

        protected override void OnMouseDown(MouseEventArgs e)
        {
            var hit = HitTest(e.X, e.Y);
            bool resizeCursor = Cursor == Cursors.SizeWE || Cursor == Cursors.SizeNS;
            if (e.Button == MouseButtons.Right && hit.Type == DataGridViewHitTestType.Cell)
            {
                // Rechtsklick: Auswahl nur ändern, wenn außerhalb
                if (!EffectiveSelection.Contains(hit.RowIndex, hit.ColumnIndex))
                {
                    if (IsCurrentCellInEditMode) EndEdit();
                    Select(hit.RowIndex, hit.ColumnIndex, hit.RowIndex, hit.ColumnIndex);
                }
                Focus();
                return;
            }
            if (e.Button != MouseButtons.Left || resizeCursor)
            {
                base.OnMouseDown(e);
                return;
            }
            Focus();
            switch (hit.Type)
            {
                case DataGridViewHitTestType.Cell:
                    _explicit = null;
                    if ((ModifierKeys & Keys.Shift) == Keys.Shift && !IsCurrentCellInEditMode)
                    {
                        _extRow = hit.RowIndex; _extCol = hit.ColumnIndex;
                        Invalidate();
                        RaiseSelection();
                        return;
                    }
                    base.OnMouseDown(e);
                    if (CurrentCell != null && CurrentCell.RowIndex == hit.RowIndex && CurrentCell.ColumnIndex == hit.ColumnIndex && !IsCurrentCellInEditMode)
                    {
                        _drag = DragMode.Cells;
                        _scrollTimer.Start();
                    }
                    return;
                case DataGridViewHitTestType.ColumnHeader:
                    if (IsCurrentCellInEditMode && !EndEdit()) return;
                    if ((ModifierKeys & Keys.Shift) == Keys.Shift) SelectColumns(ActiveCol, hit.ColumnIndex);
                    else SelectColumns(hit.ColumnIndex, hit.ColumnIndex);
                    _dragAnchorCol = ActiveCol;
                    _drag = DragMode.Columns;
                    return;
                case DataGridViewHitTestType.RowHeader:
                    if (IsCurrentCellInEditMode && !EndEdit()) return;
                    if ((ModifierKeys & Keys.Shift) == Keys.Shift) SelectRows(ActiveRow, hit.RowIndex);
                    else SelectRows(hit.RowIndex, hit.RowIndex);
                    _dragAnchorRow = ActiveRow;
                    _drag = DragMode.Rows;
                    return;
                case DataGridViewHitTestType.TopLeftHeader:
                    SelectAllCells();
                    return;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_drag != DragMode.None && (MouseButtons & MouseButtons.Left) == MouseButtons.Left)
            {
                var hit = HitTest(Math.Max(RowHeadersWidth + 1, Math.Min(e.X, ClientSize.Width - 20)), Math.Max(ColumnHeadersHeight + 1, Math.Min(e.Y, ClientSize.Height - 20)));
                if (_drag == DragMode.Cells && hit.RowIndex >= 0 && hit.ColumnIndex >= 0)
                {
                    if (hit.RowIndex != _extRow || hit.ColumnIndex != _extCol)
                    {
                        _extRow = hit.RowIndex; _extCol = hit.ColumnIndex;
                        Invalidate(); RaiseSelection();
                    }
                }
                else if (_drag == DragMode.Columns && hit.ColumnIndex >= 0)
                {
                    SelectColumns(_dragAnchorCol, hit.ColumnIndex);
                }
                else if (_drag == DragMode.Rows && hit.RowIndex >= 0)
                {
                    SelectRows(_dragAnchorRow, hit.RowIndex);
                }
                return;
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _drag = DragMode.None;
            _scrollTimer.Stop();
            base.OnMouseUp(e);
        }

        private void ScrollTimerTick(object sender, EventArgs e)
        {
            if (_drag != DragMode.Cells || (MouseButtons & MouseButtons.Left) == 0) { _scrollTimer.Stop(); _drag = DragMode.None; return; }
            var p = PointToClient(MousePosition);
            try
            {
                if (p.Y > ClientSize.Height - 18 && FirstDisplayedScrollingRowIndex < RowCount - 1) { FirstDisplayedScrollingRowIndex++; _extRow = Math.Min(RowCount - 1, _extRow + 1); Invalidate(); RaiseSelection(); }
                else if (p.Y < ColumnHeadersHeight && FirstDisplayedScrollingRowIndex > 0) { FirstDisplayedScrollingRowIndex--; _extRow = Math.Max(0, FirstDisplayedScrollingRowIndex); Invalidate(); RaiseSelection(); }
                if (p.X > ClientSize.Width - 18 && FirstDisplayedScrollingColumnIndex < ColumnCount - 1) { FirstDisplayedScrollingColumnIndex++; _extCol = Math.Min(ColumnCount - 1, _extCol + 1); Invalidate(); RaiseSelection(); }
                else if (p.X < RowHeadersWidth && FirstDisplayedScrollingColumnIndex > 0) { FirstDisplayedScrollingColumnIndex--; _extCol = Math.Max(0, FirstDisplayedScrollingColumnIndex); Invalidate(); RaiseSelection(); }
            }
            catch (InvalidOperationException) { }
        }

        protected override void OnCellDoubleClick(DataGridViewCellEventArgs e)
        {
            base.OnCellDoubleClick(e);
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && !IsCurrentCellInEditMode) BeginEdit(false);
        }

        // ================= Zeichnen =================

        public Font GetFont(CellStyle st)
        {
            var key = st.FontName + "|" + st.FontSize + "|" + (int)st.FontStyle;
            Font f;
            if (!_fonts.TryGetValue(key, out f))
            {
                try { f = new Font(st.FontName, st.FontSize, st.FontStyle); }
                catch { f = new Font(CellStyle.DefaultFont, st.FontSize, st.FontStyle); }
                _fonts[key] = f;
            }
            return f;
        }

        private struct Overflow
        {
            public int Col;
            public Rectangle Bounds;
            public string Text;
            public CellStyle Style;
        }

        private readonly Dictionary<int, List<Overflow>> _overflow = new Dictionary<int, List<Overflow>>();

        private Color SelectionTint
        {
            get { var t = ThemeManager.Current; return t.IsDark ? Color.FromArgb(205, 210, 222) : TaskTint(t.AccentLight); }
        }

        private static Color TaskTint(Color c) { return Color.FromArgb(c.R, c.G, c.B); }

        protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
        {
            base.OnCellPainting(e);
            var g = e.Graphics;
            var b = e.CellBounds;
            var theme = ThemeManager.Current;
            var sel = EffectiveSelection;

            if (e.RowIndex == -1 && e.ColumnIndex == -1)
            {
                PaintHeaderBack(g, b, false, theme);
                using (var br = new SolidBrush(theme.GripDark))
                    g.FillPolygon(br, new[] { new Point(b.Right - 4, b.Bottom - 12), new Point(b.Right - 4, b.Bottom - 4), new Point(b.Right - 12, b.Bottom - 4) });
                e.Handled = true;
                return;
            }
            if (e.RowIndex == -1)
            {
                bool hl = e.ColumnIndex >= sel.C1 && e.ColumnIndex <= sel.C2;
                PaintHeaderBack(g, b, hl, theme);
                TextRenderer.DrawText(g, CellAddress.ColumnName(e.ColumnIndex), Font, b, Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                e.Handled = true;
                return;
            }
            if (e.ColumnIndex == -1)
            {
                bool hl = e.RowIndex >= sel.R1 && e.RowIndex <= sel.R2;
                PaintHeaderBack(g, b, hl, theme);
                TextRenderer.DrawText(g, (e.RowIndex + 1).ToString(), Font, b, Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                e.Handled = true;
                return;
            }

            int r = e.RowIndex, c = e.ColumnIndex;
            if (c == FirstDisplayedScrollingColumnIndex || c == 0) _overflow.Remove(r);
            var cell = _sheet != null ? _sheet.GetCell(r, c) : null;
            var st = cell != null ? cell.Style : CellStyle.Default;

            bool active = CurrentCell != null && CurrentCell.RowIndex == r && CurrentCell.ColumnIndex == c;
            bool selected = sel.Contains(r, c) && !active && !sel.IsSingle;
            Color back = st.BackColor.IsEmpty ? Color.White : st.BackColor;
            if (selected) back = Blend(back, SelectionTint, 0.55f);
            using (var br = new SolidBrush(back)) g.FillRectangle(br, b);

            if (ShowGridLines && st.BackColor.IsEmpty)
                using (var p = new Pen(GridLineColor))
                {
                    g.DrawLine(p, b.Right - 1, b.Top, b.Right - 1, b.Bottom - 1);
                    g.DrawLine(p, b.Left, b.Bottom - 1, b.Right - 1, b.Bottom - 1);
                }

            // Inhalt
            if (cell != null && cell.Value != null && !(active && IsCurrentCellInEditMode))
            {
                string text = NumberFormatter.Format(cell.Value, st.NumberFormat);
                var font = GetFont(st);
                var align = st.HAlign;
                if (align == HAlign.General)
                    align = cell.Value is double ? HAlign.Right : (cell.Value is bool || cell.Value is CalcError) ? HAlign.Center : HAlign.Left;
                var fore = st.ForeColor.IsEmpty ? Color.Black : st.ForeColor;
                var flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                flags |= align == HAlign.Right ? TextFormatFlags.Right : align == HAlign.Center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left;
                flags |= st.VAlign == VAlign.Top ? TextFormatFlags.Top : st.VAlign == VAlign.Center ? TextFormatFlags.VerticalCenter : TextFormatFlags.Bottom;
                if (st.Wrap) flags |= TextFormatFlags.WordBreak; else flags |= TextFormatFlags.SingleLine;
                var tr = new Rectangle(b.X + 2, b.Y + 1, b.Width - 5, b.Height - 3);
                var size = TextRenderer.MeasureText(g, text, font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                if (!st.Wrap && size.Width > tr.Width)
                {
                    if (cell.Value is double)
                    {
                        var hash = TextRenderer.MeasureText("#", font, Size.Empty, TextFormatFlags.NoPadding).Width;
                        text = new string('#', Math.Max(1, tr.Width / Math.Max(1, hash)));
                    }
                    else if (cell.Value is string && align == HAlign.Left)
                    {
                        List<Overflow> list;
                        if (!_overflow.TryGetValue(r, out list)) { list = new List<Overflow>(); _overflow[r] = list; }
                        list.Add(new Overflow { Col = c, Bounds = b, Text = text, Style = st });
                        text = null;
                    }
                }
                if (text != null)
                {
                    var clip = g.Clip;
                    g.SetClip(b);
                    TextRenderer.DrawText(g, text, font, tr, fore, flags);
                    g.Clip = clip;
                }
            }

            // Rahmen
            if (st.Borders != Borders.None)
                using (var p = new Pen(Color.Black))
                {
                    if ((st.Borders & Borders.Top) != 0) g.DrawLine(p, b.Left - 1, b.Top - 1, b.Right - 1, b.Top - 1);
                    if ((st.Borders & Borders.Bottom) != 0) g.DrawLine(p, b.Left - 1, b.Bottom - 1, b.Right - 1, b.Bottom - 1);
                    if ((st.Borders & Borders.Left) != 0) g.DrawLine(p, b.Left - 1, b.Top - 1, b.Left - 1, b.Bottom - 1);
                    if ((st.Borders & Borders.Right) != 0) g.DrawLine(p, b.Right - 1, b.Top - 1, b.Right - 1, b.Bottom - 1);
                }

            PaintSelectionBorder(g, b, r, c, sel);
            e.Handled = true;
        }

        private void PaintSelectionBorder(Graphics g, Rectangle b, int r, int c, CellRange sel)
        {
            if (!sel.Contains(r, c)) return;
            using (var p = new Pen(Color.Black, 2f))
            {
                if (r == sel.R1) g.DrawLine(p, b.Left - 1, b.Top, b.Right, b.Top);
                if (r == sel.R2) g.DrawLine(p, b.Left - 1, b.Bottom - 1, b.Right, b.Bottom - 1);
                if (c == sel.C1) g.DrawLine(p, b.Left, b.Top - 1, b.Left, b.Bottom);
                if (c == sel.C2) g.DrawLine(p, b.Right - 1, b.Top - 1, b.Right - 1, b.Bottom);
            }
            // Ausfüllkästchen
            if (r == sel.R2 && c == sel.C2)
                using (var br = new SolidBrush(Color.Black))
                    g.FillRectangle(br, b.Right - 4, b.Bottom - 4, 5, 5);
        }

        protected override void OnRowPostPaint(DataGridViewRowPostPaintEventArgs e)
        {
            base.OnRowPostPaint(e);
            List<Overflow> list;
            if (!_overflow.TryGetValue(e.RowIndex, out list) || _sheet == null) return;
            _overflow.Remove(e.RowIndex);
            var sel = EffectiveSelection;
            foreach (var o in list)
            {
                var font = GetFont(o.Style);
                var width = TextRenderer.MeasureText(e.Graphics, o.Text, font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width + 6;
                var rect = o.Bounds;
                int c = o.Col + 1;
                while (rect.Width < width && c < ColumnCount)
                {
                    var n = _sheet.GetCell(e.RowIndex, c);
                    if (n != null && !n.IsEmpty) break;
                    if (CurrentCell != null && IsCurrentCellInEditMode && CurrentCell.RowIndex == e.RowIndex && CurrentCell.ColumnIndex == c) break;
                    rect.Width += Columns[c].Width;
                    c++;
                }
                var clip = e.Graphics.Clip;
                var clipRect = Rectangle.Intersect(rect, new Rectangle(RowHeadersWidth, ColumnHeadersHeight, ClientSize.Width, ClientSize.Height));
                e.Graphics.SetClip(clipRect);
                var fore = o.Style.ForeColor.IsEmpty ? Color.Black : o.Style.ForeColor;
                var flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.Left;
                flags |= o.Style.VAlign == VAlign.Top ? TextFormatFlags.Top : o.Style.VAlign == VAlign.Center ? TextFormatFlags.VerticalCenter : TextFormatFlags.Bottom;
                TextRenderer.DrawText(e.Graphics, o.Text, font, new Rectangle(rect.X + 2, rect.Y + 1, rect.Width - 4, rect.Height - 3), fore, flags);
                e.Graphics.Clip = clip;
                // Auswahlrahmen wiederherstellen
                for (int cc = o.Col; cc < c; cc++)
                {
                    var cb = GetCellDisplayRectangle(cc, e.RowIndex, false);
                    if (cb.Width > 0) PaintSelectionBorder(e.Graphics, cb, e.RowIndex, cc, sel);
                }
            }
        }

        private static void PaintHeaderBack(Graphics g, Rectangle b, bool highlight, OfficeTheme t)
        {
            if (b.Width <= 0 || b.Height <= 0) return;
            Color c1 = highlight ? t.HoverBegin : t.ToolBegin, c2 = highlight ? t.HoverEnd : t.ToolMiddle;
            using (var br = new LinearGradientBrush(b, c1, c2, 90f)) g.FillRectangle(br, b);
            using (var p = new Pen(highlight ? Color.FromArgb(242, 149, 54) : t.SeparatorDark))
            {
                g.DrawLine(p, b.Right - 1, b.Top + 1, b.Right - 1, b.Bottom - 1);
                g.DrawLine(p, b.Left, b.Bottom - 1, b.Right - 1, b.Bottom - 1);
            }
        }

        private static Color Blend(Color a, Color b, float amt)
        {
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * amt),
                (int)(a.G + (b.G - a.G) * amt),
                (int)(a.B + (b.B - a.B) * amt));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _scrollTimer.Dispose();
                foreach (var f in _fonts.Values) f.Dispose();
                _fonts.Clear();
            }
            base.Dispose(disposing);
        }
    }
}
