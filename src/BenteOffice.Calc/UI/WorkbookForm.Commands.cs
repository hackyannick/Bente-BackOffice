using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using BenteOffice.Calc.Engine;
using BenteOffice.Calc.IO;
using BenteOffice.Calc.Model;
using BenteOffice.Common;

namespace BenteOffice.Calc.UI
{
    public partial class WorkbookForm
    {
        // ================= Dateien =================

        private const string OpenFilter = "Alle Tabellen (*.xlsx;*.csv;*.txt)|*.xlsx;*.xlsm;*.csv;*.txt|Excel-Arbeitsmappe (*.xlsx)|*.xlsx;*.xlsm|CSV (Trennzeichen-getrennt) (*.csv)|*.csv|Text (Tabstopp-getrennt) (*.txt)|*.txt|Alle Dateien (*.*)|*.*";

        private void OpenFile()
        {
            using (var dlg = new OpenFileDialog { Filter = OpenFilter, Title = "Öffnen" })
            {
                if (_path != null) dlg.InitialDirectory = Path.GetDirectoryName(_path);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                OpenPath(dlg.FileName);
            }
        }

        private void OpenPath(string path)
        {
            // Bereits geöffnet?
            foreach (var w in Program.Windows)
                if (w._path != null && string.Equals(Path.GetFullPath(w._path), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                {
                    w.Activate();
                    return;
                }
            if (IsPristine) LoadFile(path);
            else Program.OpenWindow(path);
        }

        /// <summary>Lädt eine Datei in dieses Fenster.</summary>
        public bool LoadFile(string path)
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                Workbook book;
                var ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext == ".csv" || ext == ".txt") book = CsvIO.Load(path);
                else book = XlsxIO.Load(path);
                SetWorkbook(book, path);
                Program.Recent.Add(path);
                _taskPane.Visible = false;
                BuildTaskPane();
                return true;
            }
            catch (Exception ex)
            {
                Ui.Error(this, "Die Datei „" + Path.GetFileName(path) + "“ konnte nicht geöffnet werden.", ex);
                return false;
            }
            finally { Cursor = Cursors.Default; }
        }

        private bool Save()
        {
            if (_path == null) return SaveAs();
            return SaveTo(_path);
        }

        private bool SaveAs()
        {
            using (var dlg = new SaveFileDialog
            {
                Filter = "Excel-Arbeitsmappe (*.xlsx)|*.xlsx|CSV (Trennzeichen-getrennt) (*.csv)|*.csv",
                FileName = _path != null ? Path.GetFileNameWithoutExtension(_path) : _untitledName,
                Title = "Speichern unter",
                OverwritePrompt = true
            })
            {
                if (_path != null)
                {
                    dlg.InitialDirectory = Path.GetDirectoryName(_path);
                    if (Path.GetExtension(_path).Equals(".csv", StringComparison.OrdinalIgnoreCase)) dlg.FilterIndex = 2;
                }
                if (dlg.ShowDialog(this) != DialogResult.OK) return false;
                return SaveTo(dlg.FileName);
            }
        }

        private bool SaveTo(string path)
        {
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();
            if (_formulaBarEditing) CommitFormulaBar(false);
            try
            {
                Cursor = Cursors.WaitCursor;
                var ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext == ".csv" || ext == ".txt")
                {
                    if (_book.Sheets.Count > 1 && !Ui.Confirm(this, "Das CSV-Format speichert nur das aktive Tabellenblatt („" + ActiveSheet.Name + "“) und keine Formatierungen.\r\n\r\nTrotzdem fortfahren?"))
                        return false;
                    CsvIO.Save(ActiveSheet, path);
                }
                else XlsxIO.Save(_book, path);
                _path = path;
                _dirty = false;
                UpdateTitle();
                Program.Recent.Add(path);
                return true;
            }
            catch (Exception ex)
            {
                Ui.Error(this, "Die Datei konnte nicht gespeichert werden.", ex);
                return false;
            }
            finally { Cursor = Cursors.Default; }
        }

        // ================= Drucken =================

        private PageSettings PageSettingsOrDefault
        {
            get
            {
                if (_pageSettings == null)
                {
                    _pageSettings = new PageSettings { Margins = new Margins(70, 70, 90, 90) };
                    try { _pageSettings.PaperSize = _pageSettings.PrinterSettings.PaperSizes.Cast<PaperSize>().FirstOrDefault(p => p.Kind == PaperKind.A4) ?? _pageSettings.PaperSize; }
                    catch { }
                }
                return _pageSettings;
            }
        }

        private void PageSetup()
        {
            try
            {
                using (var opt = new PrintOptionsDialog(_printGrid, _printHeadings, false) { Text = "Seite einrichten – Tabelle" })
                {
                    if (opt.ShowDialog(this) != DialogResult.OK) return;
                    _printGrid = opt.GridLines.Checked;
                    _printHeadings = opt.Headings.Checked;
                }
                using (var dlg = new PageSetupDialog { PageSettings = PageSettingsOrDefault, EnableMetric = true })
                    dlg.ShowDialog(this);
            }
            catch (Exception ex) { Ui.Error(this, "Seite einrichten ist nicht möglich (kein Drucker installiert?).", ex); }
        }

        private SheetPrinter CreatePrinter(bool selectionOnly)
        {
            var p = new SheetPrinter(ActiveSheet, _grid, PageSettingsOrDefault) { PrintGridLines = _printGrid, PrintHeadings = _printHeadings };
            if (selectionOnly) p.PrintRange = ClampToUsed(_grid.Selection);
            p.Document.DocumentName = DocumentName + " – " + ActiveSheet.Name;
            return p;
        }

        private void PrintPreview()
        {
            try
            {
                using (var p = CreatePrinter(false))
                using (var dlg = new PrintPreviewDialog { Document = p.Document, Width = 900, Height = 700, UseAntiAlias = true, Text = "Seitenansicht" })
                    dlg.ShowDialog(this);
            }
            catch (Exception ex) { Ui.Error(this, "Die Seitenansicht konnte nicht angezeigt werden.", ex); }
        }

        private void Print()
        {
            try
            {
                bool selOnly;
                using (var opt = new PrintOptionsDialog(_printGrid, _printHeadings, !_grid.Selection.IsSingle))
                {
                    if (opt.ShowDialog(this) != DialogResult.OK) return;
                    _printGrid = opt.GridLines.Checked;
                    _printHeadings = opt.Headings.Checked;
                    selOnly = opt.SelectionOnly.Checked;
                }
                using (var p = CreatePrinter(selOnly))
                using (var dlg = new PrintDialog { Document = p.Document, UseEXDialog = true })
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK) p.Document.Print();
                }
            }
            catch (Exception ex) { Ui.Error(this, "Drucken ist fehlgeschlagen.", ex); }
        }

        private void QuickPrint()
        {
            try
            {
                using (var p = CreatePrinter(false)) p.Document.Print();
            }
            catch (Exception ex) { Ui.Error(this, "Drucken ist fehlgeschlagen.", ex); }
        }

        // ================= Hilfen für Bereiche =================

        /// <summary>Begrenzt eine (evtl. riesige) Auswahl auf den belegten Bereich.</summary>
        private CellRange? ClampToUsed(CellRange sel)
        {
            int maxR = ActiveSheet.MaxRow, maxC = ActiveSheet.MaxCol;
            if (maxR < 0) return null;
            if (sel.R1 > maxR || sel.C1 > maxC) return null;
            return new CellRange(sel.R1, sel.C1, Math.Min(sel.R2, maxR), Math.Min(sel.C2, maxC));
        }

        /// <summary>Begrenzt eine Auswahl für Formatierungen auf belegten + sichtbaren Bereich.</summary>
        private CellRange ClampForFormat(CellRange sel)
        {
            int visR = _grid.FirstDisplayedScrollingRowIndex + _grid.DisplayedRowCount(true);
            int visC = _grid.FirstDisplayedScrollingColumnIndex + _grid.DisplayedColumnCount(true);
            int maxR = Math.Max(ActiveSheet.MaxRow, visR), maxC = Math.Max(ActiveSheet.MaxCol, visC);
            return new CellRange(sel.R1, sel.C1, Math.Max(sel.R1, Math.Min(sel.R2, maxR)), Math.Max(sel.C1, Math.Min(sel.C2, maxC)));
        }

        private void AfterChange(bool recalc = true)
        {
            if (recalc)
            {
                try { _book.Recalculate(); }
                catch (Exception ex) { Ui.Error(this, "Fehler bei der Berechnung.", ex); }
            }
            _grid.Invalidate();
            SetDirty();
            UpdateFormulaBar();
            UpdateStatusSum();
            SyncToolbar();
        }

        private void PushUndo(CellsUndoAction a) { a.Complete(); _undo.Push(a); }
        private void PushUndo(SnapshotUndoAction a) { a.Complete(); _undo.Push(a); }

        // ================= Eingabe =================

        private void GridCommit(object sender, CommitEventArgs e)
        {
            SetCellInput(e.Row, e.Col, e.Text);
        }

        private void SetCellInput(int row, int col, string text)
        {
            var old = ActiveSheet.GetCell(row, col);
            var oldInput = old == null ? null : old.Input;
            if ((oldInput ?? "") == (text ?? "")) return;
            var act = new CellsUndoAction(ActiveSheet, "Eingabe in " + CellAddress.ToA1(row, col), new CellRange(row, col, row, col));
            try { _book.SetInput(ActiveSheet, row, col, text); }
            catch (FormulaSyntaxException ex)
            {
                Ui.Error(this, "Die eingegebene Formel enthält einen Fehler.", ex);
                return;
            }
            PushUndo(act);
            AfterChange();
        }

        // ================= Rückgängig =================

        private void DoUndo()
        {
            var tb = FocusedTextBox();
            if (tb != null) { tb.Undo(); return; }
            var a = _undo.Undo();
            if (a != null) AfterUndoRedo(a);
        }

        private void DoRedo()
        {
            if (FocusedTextBox() != null) return;
            var a = _undo.Redo();
            if (a != null) AfterUndoRedo(a);
        }

        private void AfterUndoRedo(IUndoAction a)
        {
            var ca = a as CellsUndoAction;
            if (ca != null && ca.Sheet != ActiveSheet)
            {
                int idx = _book.Sheets.IndexOf(ca.Sheet);
                if (idx >= 0) ShowSheet(idx);
            }
            if (a is SnapshotUndoAction)
            {
                var current = _book.Sheets.Contains(ActiveSheet) ? _book.Sheets.IndexOf(ActiveSheet) : 0;
                RefreshTabs(current);
                var s = _book.Sheets[current];
                _grid.Sheet = s;
                _grid.ApplySheetLayout();
            }
            AfterChange();
        }

        // ================= Zwischenablage =================

        private sealed class ClipData
        {
            public Sheet Source;
            public CellRange Range;
            public Cell[,] Cells;
            public bool Cut;
            public string Text;
        }

        private static ClipData _clip;

        private void CutCopy(bool cut)
        {
            var tb = FocusedTextBox();
            if (tb != null) { if (cut) tb.Cut(); else tb.Copy(); return; }
            if (_nameBox.Focused) return;
            var sel = _grid.Selection;
            var used = ClampToUsed(sel) ?? new CellRange(sel.R1, sel.C1, sel.R1, sel.C1);
            // Bereich darf nicht über die Auswahl hinaus gehen
            var range = new CellRange(sel.R1, sel.C1, Math.Max(sel.R1, Math.Min(sel.R2, used.R2)), Math.Max(sel.C1, Math.Min(sel.C2, used.C2)));
            var cells = new Cell[range.Rows, range.Cols];
            var sb = new StringBuilder();
            for (int r = 0; r < range.Rows; r++)
            {
                for (int c = 0; c < range.Cols; c++)
                {
                    var cell = ActiveSheet.GetCell(range.R1 + r, range.C1 + c);
                    cells[r, c] = cell == null ? null : cell.Clone();
                    if (c > 0) sb.Append('\t');
                    if (cell != null && cell.Value != null)
                    {
                        var t = NumberFormatter.Format(cell.Value, cell.Style.NumberFormat);
                        if (t.IndexOfAny(new[] { '\t', '\n', '"' }) >= 0) t = "\"" + t.Replace("\"", "\"\"") + "\"";
                        sb.Append(t);
                    }
                }
                sb.Append("\r\n");
            }
            _clip = new ClipData { Source = ActiveSheet, Range = range, Cells = cells, Cut = cut, Text = sb.ToString() };
            try { Clipboard.SetText(_clip.Text.Length > 0 ? _clip.Text : " "); } catch { }
            _statusMode.Text = cut ? "Markieren Sie den Zielbereich und drücken Sie die Eingabetaste oder wählen Sie Einfügen." : "Markieren Sie den Zielbereich und wählen Sie Einfügen.";
        }

        private void Paste(bool valuesOnly)
        {
            var tb = FocusedTextBox();
            if (tb != null) { tb.Paste(); return; }
            if (_nameBox.Focused) return;
            string text = null;
            try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); } catch { }
            var sel = _grid.Selection;
            int r0 = sel.R1, c0 = sel.C1;

            if (_clip != null && text != null && (text == _clip.Text || (text == " " && _clip.Text.Length == 0)))
            {
                var clip = _clip;
                int rows = clip.Range.Rows, cols = clip.Range.Cols;
                // Einzelne Zelle in größere Auswahl: Auswahl füllen
                int repR = 1, repC = 1;
                if (!sel.IsSingle && sel.Rows % rows == 0 && sel.Cols % cols == 0 && !clip.Cut)
                {
                    repR = Math.Min(sel.Rows / rows, 10000); repC = Math.Min(sel.Cols / cols, 256);
                }
                var dest = new CellRange(r0, c0, Math.Min(CellAddress.MaxRows - 1, r0 + rows * repR - 1), Math.Min(CellAddress.MaxCols - 1, c0 + cols * repC - 1));
                SnapshotUndoAction snap = null;
                CellsUndoAction cellsUndo = null;
                if (clip.Cut) snap = new SnapshotUndoAction(_book, "Verschieben");
                else cellsUndo = new CellsUndoAction(ActiveSheet, valuesOnly ? "Werte einfügen" : "Einfügen", dest);

                if (clip.Cut && _book.Sheets.Contains(clip.Source))
                {
                    // Quelle leeren
                    for (int r = 0; r < rows; r++)
                        for (int c = 0; c < cols; c++)
                            clip.Source.SetCell(clip.Range.R1 + r, clip.Range.C1 + c, null);
                }
                for (int rr = 0; rr < repR; rr++)
                    for (int rc = 0; rc < repC; rc++)
                        for (int r = 0; r < rows; r++)
                            for (int c = 0; c < cols; c++)
                            {
                                int tr = r0 + rr * rows + r, tc = c0 + rc * cols + c;
                                if (tr >= CellAddress.MaxRows || tc >= CellAddress.MaxCols) continue;
                                var src = clip.Cells[r, c];
                                Cell nc;
                                if (src == null) nc = null;
                                else if (valuesOnly)
                                {
                                    var existing = ActiveSheet.GetCell(tr, tc);
                                    nc = new Cell { Value = src.Value, Style = existing != null ? existing.Style : CellStyle.Default };
                                    nc.Input = XlsxIO.InputFor(src.Value, src.Style);
                                    if (src.Value is double && src.Style.NumberFormat != "General" && nc.Style.NumberFormat == "General") nc.Style = nc.Style.WithNumberFormat(src.Style.NumberFormat);
                                }
                                else if (clip.Cut) nc = src.Clone();
                                else nc = Workbook.CopyCellTo(src, tr - (clip.Range.R1 + r), tc - (clip.Range.C1 + c));
                                ActiveSheet.SetCell(tr, tc, nc);
                            }
                if (clip.Cut)
                {
                    _clip = null;
                    PushUndo(snap);
                }
                else PushUndo(cellsUndo);
                _grid.Select(dest.R1, dest.C1, dest.R2, dest.C2);
                AfterChange();
                return;
            }

            if (string.IsNullOrEmpty(text)) return;
            // Externer Text (Tabulator-getrennt)
            var lines = CsvIO.Parse(text.TrimEnd('\r', '\n'), '\t').ToList();
            int maxCols = lines.Count == 0 ? 0 : lines.Max(l => l.Count);
            if (lines.Count == 0) return;
            var range = new CellRange(r0, c0, Math.Min(CellAddress.MaxRows - 1, r0 + lines.Count - 1), Math.Min(CellAddress.MaxCols - 1, c0 + Math.Max(1, maxCols) - 1));
            var act = new CellsUndoAction(ActiveSheet, "Einfügen", range);
            for (int r = 0; r < lines.Count && r0 + r < CellAddress.MaxRows; r++)
                for (int c = 0; c < lines[r].Count && c0 + c < CellAddress.MaxCols; c++)
                {
                    var v = lines[r][c];
                    try { _book.SetInput(ActiveSheet, r0 + r, c0 + c, valuesOnly && v.StartsWith("=") ? "'" + v : v); }
                    catch (FormulaSyntaxException) { _book.SetInput(ActiveSheet, r0 + r, c0 + c, "'" + v); }
                }
            PushUndo(act);
            _grid.Select(range.R1, range.C1, range.R2, range.C2);
            AfterChange();
        }

        // ================= Ausfüllen / Löschen =================

        private void FillDown()
        {
            if (TextFocused) return;
            var sel = ClampForFormat(_grid.Selection);
            int srcRow = sel.Rows == 1 ? sel.R1 - 1 : sel.R1;
            if (srcRow < 0) return;
            int firstTarget = sel.Rows == 1 ? sel.R1 : sel.R1 + 1;
            var act = new CellsUndoAction(ActiveSheet, "Ausfüllen", new CellRange(firstTarget, sel.C1, sel.R2, sel.C2));
            for (int c = sel.C1; c <= sel.C2; c++)
            {
                var src = ActiveSheet.GetCell(srcRow, c);
                for (int r = firstTarget; r <= sel.R2; r++)
                    ActiveSheet.SetCell(r, c, src == null ? null : Workbook.CopyCellTo(src, r - srcRow, 0));
            }
            PushUndo(act);
            AfterChange();
        }

        private void FillRight()
        {
            if (TextFocused) return;
            var sel = ClampForFormat(_grid.Selection);
            int srcCol = sel.Cols == 1 ? sel.C1 - 1 : sel.C1;
            if (srcCol < 0) return;
            int firstTarget = sel.Cols == 1 ? sel.C1 : sel.C1 + 1;
            var act = new CellsUndoAction(ActiveSheet, "Ausfüllen", new CellRange(sel.R1, firstTarget, sel.R2, sel.C2));
            for (int r = sel.R1; r <= sel.R2; r++)
            {
                var src = ActiveSheet.GetCell(r, srcCol);
                for (int c = firstTarget; c <= sel.C2; c++)
                    ActiveSheet.SetCell(r, c, src == null ? null : Workbook.CopyCellTo(src, 0, c - srcCol));
            }
            PushUndo(act);
            AfterChange();
        }

        private void ClearContents()
        {
            var tb = FocusedTextBox();
            if (tb != null) return;
            ClearRange(true, false);
        }

        private void ClearRange(bool contents, bool formats)
        {
            if (TextFocused) return;
            var sel = ClampToUsed(_grid.Selection);
            if (sel == null) return;
            var range = sel.Value;
            var act = new CellsUndoAction(ActiveSheet, contents && formats ? "Alles löschen" : contents ? "Inhalte löschen" : "Formate löschen", range);
            var keys = ActiveSheet.AllCells.Where(kv => range.Contains(CellAddress.KeyRow(kv.Key), CellAddress.KeyCol(kv.Key))).Select(kv => kv.Key).ToList();
            foreach (var k in keys)
            {
                int r = CellAddress.KeyRow(k), c = CellAddress.KeyCol(k);
                var cell = ActiveSheet.GetCell(r, c);
                if (contents) { cell.Input = null; cell.Formula = null; cell.Value = null; }
                if (formats) cell.Style = CellStyle.Default;
                ActiveSheet.RemoveIfEmpty(r, c);
            }
            PushUndo(act);
            AfterChange();
        }

        // ================= Formatierung =================

        private void ApplyStyle(Func<CellStyle, CellStyle> f, string name)
        {
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();
            var range = ClampForFormat(_grid.Selection);
            var act = new CellsUndoAction(ActiveSheet, name, range);
            for (int r = range.R1; r <= range.R2; r++)
                for (int c = range.C1; c <= range.C2; c++)
                {
                    var cell = ActiveSheet.GetCell(r, c);
                    var st = f(cell == null ? CellStyle.Default : cell.Style);
                    if (cell == null)
                    {
                        if (st.IsDefault) continue;
                        cell = ActiveSheet.GetOrCreate(r, c);
                    }
                    cell.Style = st.IsDefault ? CellStyle.Default : st;
                    ActiveSheet.RemoveIfEmpty(r, c);
                }
            PushUndo(act);
            AfterChange(false);
        }

        private CellStyle ActiveStyle { get { return ActiveSheet.GetStyle(_grid.ActiveRow, _grid.ActiveCol); } }

        private void ToggleBold() { var v = !ActiveStyle.Bold; ApplyStyle(s => s.WithBold(v), "Fett"); }
        private void ToggleItalic() { var v = !ActiveStyle.Italic; ApplyStyle(s => s.WithItalic(v), "Kursiv"); }
        private void ToggleUnderline() { var v = !ActiveStyle.Underline; ApplyStyle(s => s.WithUnderline(v), "Unterstrichen"); }

        private void ToggleAlign(HAlign a)
        {
            var v = ActiveStyle.HAlign == a ? HAlign.General : a;
            ApplyStyle(s => s.WithHAlign(v), "Ausrichtung");
        }

        private void ApplyFontName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            ApplyStyle(s => s.WithFont(name.Trim()), "Schriftart");
        }

        private void ApplyFontSize(string text)
        {
            float size;
            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out size) || size < 1 || size > 409)
            {
                Ui.Error(this, "Die Zahl muss zwischen 1 und 409 liegen.");
                return;
            }
            ApplyStyle(s => s.WithSize(size), "Schriftgrad");
            AutoFitRowsForFont();
        }

        /// <summary>Passt Zeilenhöhen an größere Schriften an (wie Excel automatisch).</summary>
        private void AutoFitRowsForFont()
        {
            var range = ClampForFormat(_grid.Selection);
            bool changed = false;
            for (int r = range.R1; r <= range.R2 && r <= ActiveSheet.MaxRow; r++)
            {
                int needed = Sheet.DefaultRowHeight;
                for (int c = range.C1; c <= range.C2; c++)
                {
                    var st = ActiveSheet.GetStyle(r, c);
                    if (st.FontSize > CellStyle.DefaultSize) needed = Math.Max(needed, (int)Math.Ceiling(st.FontSize * 96 / 72 * 1.25) + 2);
                }
                if (needed > ActiveSheet.GetRowHeight(r)) { ActiveSheet.RowHeights[r] = needed; changed = true; }
            }
            if (changed) _grid.ApplySheetLayout();
        }

        private void ChangeDecimals(int delta)
        {
            var cell = ActiveSheet.GetCell(_grid.ActiveRow, _grid.ActiveCol);
            double sample = cell != null && cell.Value is double ? (double)cell.Value : 0;
            var baseFmt = ActiveStyle.NumberFormat;
            var newFmt = NumberFormatter.ChangeDecimals(baseFmt, sample, delta);
            ApplyStyle(s => s.WithNumberFormat(newFmt), delta > 0 ? "Dezimalstelle hinzufügen" : "Dezimalstelle löschen");
        }

        private void ApplyBorders(BorderPreset preset, Borders custom)
        {
            var range = ClampForFormat(_grid.Selection);
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();
            var act = new CellsUndoAction(ActiveSheet, "Rahmen", range);
            for (int r = range.R1; r <= range.R2; r++)
                for (int c = range.C1; c <= range.C2; c++)
                {
                    var cell = ActiveSheet.GetCell(r, c);
                    var cur = cell == null ? CellStyle.Default : cell.Style;
                    Borders b;
                    switch (preset)
                    {
                        case BorderPreset.None: b = Borders.None; break;
                        case BorderPreset.All: b = Borders.All; break;
                        case BorderPreset.Outline:
                            b = cur.Borders;
                            if (r == range.R1) b |= Borders.Top;
                            if (r == range.R2) b |= Borders.Bottom;
                            if (c == range.C1) b |= Borders.Left;
                            if (c == range.C2) b |= Borders.Right;
                            break;
                        default: b = custom; break;
                    }
                    if (cell == null && b == Borders.None) continue;
                    cell = cell ?? ActiveSheet.GetOrCreate(r, c);
                    cell.Style = cur.WithBorders(b);
                    ActiveSheet.RemoveIfEmpty(r, c);
                }
            PushUndo(act);
            AfterChange(false);
        }

        private void ApplyBorderSide(Borders side)
        {
            var range = ClampForFormat(_grid.Selection);
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();
            var act = new CellsUndoAction(ActiveSheet, "Rahmen", range);
            for (int r = range.R1; r <= range.R2; r++)
                for (int c = range.C1; c <= range.C2; c++)
                {
                    bool edge = (side == Borders.Top && r == range.R1) || (side == Borders.Bottom && r == range.R2) ||
                                (side == Borders.Left && c == range.C1) || (side == Borders.Right && c == range.C2);
                    if (!edge) continue;
                    var cell = ActiveSheet.GetOrCreate(r, c);
                    cell.Style = cell.Style.WithBorders(cell.Style.Borders | side);
                }
            PushUndo(act);
            AfterChange(false);
        }

        private void FormatCells(int tab)
        {
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();
            var cell = ActiveSheet.GetCell(_grid.ActiveRow, _grid.ActiveCol);
            using (var dlg = new FormatCellsDialog(ActiveStyle, cell != null ? cell.Value : null, tab))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var range = ClampForFormat(_grid.Selection);
                var snap = new SnapshotUndoAction(_book, "Zellen formatieren");
                for (int r = range.R1; r <= range.R2; r++)
                    for (int c = range.C1; c <= range.C2; c++)
                    {
                        var cl = ActiveSheet.GetCell(r, c);
                        var st = dlg.Apply(cl == null ? CellStyle.Default : cl.Style);
                        if (cl == null && st.IsDefault) continue;
                        cl = cl ?? ActiveSheet.GetOrCreate(r, c);
                        cl.Style = st;
                        ActiveSheet.RemoveIfEmpty(r, c);
                    }
                PushUndoQuiet(snap);
                if (dlg.BorderMode != BorderPreset.Unchanged)
                {
                    var b = dlg.BorderMode;
                    var custom = dlg.CustomBorders;
                    ApplyBordersNoUndo(range, b, custom);
                }
                snap.Complete();
                AutoFitRowsForFont();
                AfterChange();
            }
        }

        private void PushUndoQuiet(SnapshotUndoAction snap)
        {
            _undo.Push(snap);
        }

        private void ApplyBordersNoUndo(CellRange range, BorderPreset preset, Borders custom)
        {
            for (int r = range.R1; r <= range.R2; r++)
                for (int c = range.C1; c <= range.C2; c++)
                {
                    var cell = ActiveSheet.GetCell(r, c);
                    var cur = cell == null ? CellStyle.Default : cell.Style;
                    Borders b;
                    switch (preset)
                    {
                        case BorderPreset.None: b = Borders.None; break;
                        case BorderPreset.All: b = Borders.All; break;
                        case BorderPreset.Outline:
                            b = Borders.None;
                            if (r == range.R1) b |= Borders.Top;
                            if (r == range.R2) b |= Borders.Bottom;
                            if (c == range.C1) b |= Borders.Left;
                            if (c == range.C2) b |= Borders.Right;
                            break;
                        default: b = custom; break;
                    }
                    if (cell == null && b == Borders.None) continue;
                    cell = cell ?? ActiveSheet.GetOrCreate(r, c);
                    cell.Style = cur.WithBorders(b);
                    ActiveSheet.RemoveIfEmpty(r, c);
                }
        }

        // ================= Zeilen / Spalten =================

        private void InsertRows()
        {
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();
            var sel = _grid.Selection;
            int n = Math.Min(sel.Rows, 1000);
            var snap = new SnapshotUndoAction(_book, "Zeilen einfügen");
            _book.InsertRows(ActiveSheet, sel.R1, n);
            PushUndo(snap);
            _grid.ApplySheetLayout();
            AfterChange();
        }

        private void InsertColumns()
        {
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();
            var sel = _grid.Selection;
            int n = Math.Min(sel.Cols, 255);
            var snap = new SnapshotUndoAction(_book, "Spalten einfügen");
            _book.InsertColumns(ActiveSheet, sel.C1, n);
            PushUndo(snap);
            _grid.ApplySheetLayout();
            AfterChange();
        }

        private void DeleteRows()
        {
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();
            var sel = _grid.Selection;
            var snap = new SnapshotUndoAction(_book, "Zeilen löschen");
            _book.DeleteRows(ActiveSheet, sel.R1, sel.Rows);
            PushUndo(snap);
            _grid.ApplySheetLayout();
            _grid.Select(sel.R1, sel.C1, sel.R1, sel.C1);
            AfterChange();
        }

        private void DeleteColumns()
        {
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();
            var sel = _grid.Selection;
            var snap = new SnapshotUndoAction(_book, "Spalten löschen");
            _book.DeleteColumns(ActiveSheet, sel.C1, sel.Cols);
            PushUndo(snap);
            _grid.ApplySheetLayout();
            _grid.Select(sel.R1, sel.C1, sel.R1, sel.C1);
            AfterChange();
        }

        private IEnumerable<int> SelectedColumns()
        {
            var sel = _grid.Selection;
            for (int c = sel.C1; c <= sel.C2; c++) yield return c;
        }

        private void SetColumnWidth()
        {
            var cur = ActiveSheet.GetColWidth(_grid.ActiveCol);
            var s = InputDialog.Ask(this, "Spaltenbreite", "Spaltenbreite (Zeichen):", ((cur - 5) / 7.0).ToString("0.##", CultureInfo.CurrentCulture));
            double w;
            if (s == null || !double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out w) || w < 0 || w > 255) return;
            var snap = new SnapshotUndoAction(_book, "Spaltenbreite");
            foreach (var c in SelectedColumns()) ActiveSheet.ColWidths[c] = Math.Max(2, (int)Math.Round(w * 7 + 5));
            PushUndo(snap);
            _grid.ApplySheetLayout();
            AfterChange(false);
        }

        private void ResetColumnWidth()
        {
            var snap = new SnapshotUndoAction(_book, "Standardbreite");
            foreach (var c in SelectedColumns()) ActiveSheet.ColWidths.Remove(c);
            PushUndo(snap);
            _grid.ApplySheetLayout();
            AfterChange(false);
        }

        private void AutoFitColumns()
        {
            var snap = new SnapshotUndoAction(_book, "Optimale Breite");
            using (var g = _grid.CreateGraphics())
            {
                foreach (var c in SelectedColumns())
                {
                    int max = 0;
                    foreach (var kv in ActiveSheet.AllCells)
                    {
                        if (CellAddress.KeyCol(kv.Key) != c || kv.Value.Value == null) continue;
                        var text = NumberFormatter.Format(kv.Value.Value, kv.Value.Style.NumberFormat);
                        max = Math.Max(max, TextRenderer.MeasureText(g, text, _grid.GetFont(kv.Value.Style)).Width);
                    }
                    if (max > 0) ActiveSheet.ColWidths[c] = Math.Min(1500, max + 6);
                }
            }
            PushUndo(snap);
            _grid.ApplySheetLayout();
            AfterChange(false);
        }

        private void SetRowHeight()
        {
            var cur = ActiveSheet.GetRowHeight(_grid.ActiveRow);
            var s = InputDialog.Ask(this, "Zeilenhöhe", "Zeilenhöhe (Punkt):", (cur * 72.0 / 96.0).ToString("0.##", CultureInfo.CurrentCulture));
            double h;
            if (s == null || !double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out h) || h < 0 || h > 409) return;
            var sel = _grid.Selection;
            var snap = new SnapshotUndoAction(_book, "Zeilenhöhe");
            for (int r = sel.R1; r <= Math.Min(sel.R2, sel.R1 + 5000); r++) ActiveSheet.RowHeights[r] = Math.Max(2, (int)Math.Round(h * 96 / 72));
            PushUndo(snap);
            _grid.ApplySheetLayout();
            AfterChange(false);
        }

        private void ResetRowHeight()
        {
            var sel = _grid.Selection;
            var snap = new SnapshotUndoAction(_book, "Standardhöhe");
            foreach (var r in ActiveSheet.RowHeights.Keys.Where(k => k >= sel.R1 && k <= sel.R2).ToList()) ActiveSheet.RowHeights.Remove(r);
            PushUndo(snap);
            _grid.ApplySheetLayout();
            AfterChange(false);
        }

        private void AutoFitRows()
        {
            var sel = ClampToUsed(_grid.Selection);
            if (sel == null) return;
            var snap = new SnapshotUndoAction(_book, "Optimale Höhe");
            using (var g = _grid.CreateGraphics())
            {
                for (int r = sel.Value.R1; r <= sel.Value.R2; r++)
                {
                    int h = Sheet.DefaultRowHeight;
                    for (int c = 0; c <= ActiveSheet.MaxCol; c++)
                    {
                        var cell = ActiveSheet.GetCell(r, c);
                        if (cell == null || cell.Value == null) continue;
                        var text = NumberFormatter.Format(cell.Value, cell.Style.NumberFormat);
                        var flags = TextFormatFlags.NoPadding | (cell.Style.Wrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine);
                        var size = TextRenderer.MeasureText(g, text, _grid.GetFont(cell.Style), new Size(ActiveSheet.GetColWidth(c) - 5, 0), flags);
                        h = Math.Max(h, size.Height + 4);
                    }
                    if (h == Sheet.DefaultRowHeight) ActiveSheet.RowHeights.Remove(r); else ActiveSheet.RowHeights[r] = h;
                }
            }
            PushUndo(snap);
            _grid.ApplySheetLayout();
            AfterChange(false);
        }

        // ================= Tabellenblätter =================

        private void InsertSheet()
        {
            var snap = new SnapshotUndoAction(_book, "Blatt einfügen");
            int idx = _book.Sheets.IndexOf(ActiveSheet);
            var s = new Sheet(_book, _book.NewSheetName());
            _book.Sheets.Insert(idx, s);
            PushUndo(snap);
            RefreshTabs(idx);
            _grid.Sheet = null;
            ShowSheet(idx);
            SetDirty();
        }

        private void DeleteSheet()
        {
            if (_book.Sheets.Count <= 1)
            {
                Ui.Info(this, "Eine Arbeitsmappe muss mindestens ein sichtbares Tabellenblatt enthalten.");
                return;
            }
            if (ActiveSheet.CellCount > 0 && !Ui.Confirm(this, "Das Blatt „" + ActiveSheet.Name + "“ wird endgültig gelöscht. Fortfahren?")) return;
            var snap = new SnapshotUndoAction(_book, "Blatt löschen");
            int idx = _book.Sheets.IndexOf(ActiveSheet);
            _book.DeleteSheet(ActiveSheet);
            PushUndo(snap);
            idx = Math.Min(idx, _book.Sheets.Count - 1);
            RefreshTabs(idx);
            _grid.Sheet = null;
            ShowSheet(idx);
            AfterChange();
        }

        private void RenameSheet()
        {
            var name = InputDialog.Ask(this, "Blatt umbenennen", "Neuer Name für „" + ActiveSheet.Name + "“:", ActiveSheet.Name);
            if (name == null) return;
            name = name.Trim();
            if (name.Length == 0 || name.Length > 31 || name.IndexOfAny(new[] { ':', '\\', '/', '?', '*', '[', ']' }) >= 0)
            {
                Ui.Error(this, "Der Blattname ist ungültig. Er darf höchstens 31 Zeichen lang sein und keines der Zeichen : \\ / ? * [ ] enthalten.");
                return;
            }
            var other = _book.GetSheet(name);
            if (other != null && other != ActiveSheet)
            {
                Ui.Error(this, "Dieser Name wird bereits verwendet.");
                return;
            }
            var snap = new SnapshotUndoAction(_book, "Blatt umbenennen");
            _book.RenameSheet(ActiveSheet, name);
            PushUndo(snap);
            RefreshTabs(_book.Sheets.IndexOf(ActiveSheet));
            AfterChange();
        }

        private void MoveSheet(int delta)
        {
            int idx = _book.Sheets.IndexOf(ActiveSheet);
            int n = idx + delta;
            if (n < 0 || n >= _book.Sheets.Count) return;
            var snap = new SnapshotUndoAction(_book, "Blatt verschieben");
            _book.Sheets.RemoveAt(idx);
            _book.Sheets.Insert(n, ActiveSheet);
            PushUndo(snap);
            RefreshTabs(n);
            SetDirty();
        }

        private void CopySheet()
        {
            var snap = new SnapshotUndoAction(_book, "Blatt kopieren");
            var src = ActiveSheet;
            var baseName = src.Name + " (2)";
            int i = 2;
            while (_book.GetSheet(baseName) != null) baseName = src.Name + " (" + (++i) + ")";
            var s = new Sheet(_book, baseName);
            var snapData = src.Snapshot();
            snapData.Owner = null;
            snapData.Name = baseName;
            s.Restore(snapData);
            int idx = _book.Sheets.IndexOf(src) + 1;
            _book.Sheets.Insert(idx, s);
            PushUndo(snap);
            RefreshTabs(idx);
            ShowSheet(idx);
            AfterChange();
        }

        // ================= Suchen =================

        private void ShowFind(bool replace)
        {
            if (_findDialog == null)
            {
                _findDialog = new FindReplaceDialog();
                _findDialog.FindNext += (s, e) => FindNext();
                _findDialog.ReplaceOne += (s, e) => ReplaceOne();
                _findDialog.ReplaceAll += (s, e) => ReplaceAll();
            }
            _findDialog.ShowMode(this, replace);
        }

        private bool Matches(Cell cell, out string haystack)
        {
            haystack = null;
            if (cell == null || cell.IsEmpty) return false;
            haystack = _findDialog.InFormulas ? (cell.Input ?? "") : NumberFormatter.Format(cell.Value, cell.Style.NumberFormat);
            var needle = _findDialog.FindText;
            if (needle.Length == 0) return false;
            var cmp = _findDialog.MatchCase ? StringComparison.CurrentCulture : StringComparison.CurrentCultureIgnoreCase;
            if (_findDialog.WholeCell) return string.Equals(haystack, needle, cmp);
            return haystack.IndexOf(needle, cmp) >= 0;
        }

        private bool FindNext()
        {
            // Zeilenweise ab aktueller Zelle suchen, am Ende von vorne beginnen
            var keys = ActiveSheet.AllCells.Select(kv => kv.Key).OrderBy(k => k).ToList();
            long cur = CellAddress.Key(_grid.ActiveRow, _grid.ActiveCol);
            foreach (var k in keys.Where(k => k > cur).Concat(keys.Where(k => k <= cur)))
            {
                string hay;
                if (Matches(ActiveSheet.GetCell(CellAddress.KeyRow(k), CellAddress.KeyCol(k)), out hay))
                {
                    int r = CellAddress.KeyRow(k), c = CellAddress.KeyCol(k);
                    _grid.Select(r, c, r, c);
                    _grid.ScrollTo(r, c);
                    return true;
                }
            }
            Ui.Info(_findDialog, "Die gesuchten Daten wurden nicht gefunden.");
            return false;
        }

        private string ReplaceIn(string s)
        {
            var needle = _findDialog.FindText;
            if (_findDialog.WholeCell) return _findDialog.ReplaceText;
            var cmp = _findDialog.MatchCase ? StringComparison.CurrentCulture : StringComparison.CurrentCultureIgnoreCase;
            var sb = new StringBuilder();
            int i = 0;
            while (true)
            {
                int j = s.IndexOf(needle, i, cmp);
                if (j < 0) { sb.Append(s.Substring(i)); break; }
                sb.Append(s, i, j - i).Append(_findDialog.ReplaceText);
                i = j + needle.Length;
            }
            return sb.ToString();
        }

        private void ReplaceOne()
        {
            var cell = ActiveSheet.GetCell(_grid.ActiveRow, _grid.ActiveCol);
            string hay;
            if (Matches(cell, out hay) && _findDialog.InFormulas)
            {
                try { SetCellInput(_grid.ActiveRow, _grid.ActiveCol, ReplaceIn(cell.Input ?? "")); }
                catch (FormulaSyntaxException) { }
            }
            FindNext();
        }

        private void ReplaceAll()
        {
            if (!_findDialog.InFormulas) { Ui.Info(_findDialog, "Ersetzen ist nur bei Suche in Formeln möglich."); return; }
            var act = new CellsUndoAction(ActiveSheet, "Ersetzen", new[] { new CellRange(0, 0, Math.Max(0, ActiveSheet.MaxRow), Math.Max(0, ActiveSheet.MaxCol)) });
            int count = 0;
            foreach (var kv in ActiveSheet.AllCells.ToList())
            {
                string hay;
                if (!Matches(kv.Value, out hay)) continue;
                var newText = ReplaceIn(kv.Value.Input ?? "");
                try
                {
                    Workbook.ApplyInput(kv.Value, newText);
                    count++;
                }
                catch (FormulaSyntaxException) { }
            }
            PushUndo(act);
            AfterChange();
            Ui.Info(_findDialog, count + " Ersetzung(en) vorgenommen.");
        }

        private void GoTo()
        {
            var s = InputDialog.Ask(this, "Gehe zu", "Bezug (z. B. B12, A1:C20 oder Tabelle2!A1):", CellAddress.ToA1(_grid.ActiveRow, _grid.ActiveCol));
            if (s == null) return;
            if (!GoToAddress(s)) Ui.Error(this, "Der Bezug ist ungültig.");
        }

        // ================= Funktionen / AutoSumme =================

        private void InsertFunction()
        {
            using (var dlg = new InsertFunctionDialog())
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.SelectedFunction == null) return;
                if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();
                var cur = _formulaBar.Text;
                string text = cur.StartsWith("=") && _formulaBarEditing ? cur + dlg.SelectedFunction + "(" : "=" + dlg.SelectedFunction + "(";
                _formulaBar.Focus();
                _formulaBar.Text = text;
                _formulaBarEditing = true;
                _formulaBar.SelectionStart = text.Length;
                UpdateStatusMode();
            }
        }

        private static bool IsNumberCell(Sheet s, int r, int c)
        {
            var cell = s.GetCell(r, c);
            return cell != null && cell.Value is double;
        }

        private void AutoSum(string func)
        {
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();
            var name = Functions.LocalName(func);
            var sel = _grid.Selection;
            var sheet = ActiveSheet;
            if (sel.IsSingle)
            {
                int r = sel.R1, c = sel.C1;
                string range = null;
                if (r > 0 && IsNumberCell(sheet, r - 1, c))
                {
                    int top = r - 1;
                    while (top > 0 && IsNumberCell(sheet, top - 1, c)) top--;
                    range = CellAddress.ToA1(top, c) + ":" + CellAddress.ToA1(r - 1, c);
                }
                else if (c > 0 && IsNumberCell(sheet, r, c - 1))
                {
                    int left = c - 1;
                    while (left > 0 && IsNumberCell(sheet, r, left - 1)) left--;
                    range = CellAddress.ToA1(r, left) + ":" + CellAddress.ToA1(r, c - 1);
                }
                if (range == null)
                {
                    // Formel zum Ausfüllen in die Bearbeitungsleiste
                    _formulaBar.Focus();
                    _formulaBar.Text = "=" + name + "()";
                    _formulaBarEditing = true;
                    _formulaBar.SelectionStart = _formulaBar.Text.Length - 1;
                    UpdateStatusMode();
                    return;
                }
                SetCellInput(r, c, "=" + name + "(" + range + ")");
                return;
            }
            // Mehrere Zellen: Ergebnis unter jede Spalte
            var used = ClampToUsed(sel);
            if (used == null) return;
            var u = used.Value;
            int targetRow = u.R2 + 1;
            // Leere letzte Zeile in der Auswahl als Ziel verwenden
            bool lastEmpty = true;
            for (int c = u.C1; c <= u.C2; c++) if (sheet.GetCell(sel.R2, c) != null && !sheet.GetCell(sel.R2, c).IsEmpty) lastEmpty = false;
            int dataEnd = u.R2;
            if (lastEmpty && sel.R2 > sel.R1 && sel.R2 < CellAddress.MaxRows) { targetRow = sel.R2; dataEnd = sel.R2 - 1; }
            if (targetRow >= CellAddress.MaxRows) return;
            var act = new CellsUndoAction(sheet, "AutoSumme", new CellRange(targetRow, u.C1, targetRow, u.C2));
            for (int c = u.C1; c <= u.C2; c++)
            {
                bool any = false;
                for (int r = sel.R1; r <= dataEnd; r++) if (IsNumberCell(sheet, r, c)) { any = true; break; }
                if (!any) continue;
                _book.SetInput(sheet, targetRow, c, "=" + name + "(" + CellAddress.ToA1(sel.R1, c) + ":" + CellAddress.ToA1(dataEnd, c) + ")");
            }
            PushUndo(act);
            AfterChange();
        }

        // ================= Sortieren =================

        private CellRange CurrentRegion(int row, int col)
        {
            var s = ActiveSheet;
            int r1 = row, r2 = row, c1 = col, c2 = col;
            Func<int, int, bool> filled = (r, c) => r >= 0 && c >= 0 && r < CellAddress.MaxRows && c < CellAddress.MaxCols && s.GetCell(r, c) != null && !s.GetCell(r, c).IsEmpty;
            bool grown = true;
            while (grown)
            {
                grown = false;
                for (int c = c1 - 1; c <= c2 + 1; c++) { if (filled(r1 - 1, c)) { r1--; grown = true; break; } }
                for (int c = c1 - 1; c <= c2 + 1; c++) { if (filled(r2 + 1, c)) { r2++; grown = true; break; } }
                for (int r = r1 - 1; r <= r2 + 1; r++) { if (filled(r, c1 - 1)) { c1--; grown = true; break; } }
                for (int r = r1 - 1; r <= r2 + 1; r++) { if (filled(r, c2 + 1)) { c2++; grown = true; break; } }
            }
            return new CellRange(r1, c1, r2, c2);
        }

        private void Sort(bool ascending)
        {
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();
            var sel = _grid.Selection;
            int keyCol = _grid.ActiveCol;
            CellRange range;
            bool header = false;
            if (!sel.IsSingle && !_grid.IsWholeColumnSelection && !_grid.IsWholeRowSelection)
            {
                var u = ClampToUsed(sel);
                if (u == null) return;
                range = u.Value;
            }
            else
            {
                range = CurrentRegion(_grid.ActiveRow, _grid.ActiveCol);
                if (range.Rows < 2) return;
                // Überschrift erkennen: erste Zeile Text, zweite Zeile enthält Zahlen in Schlüsselspalte, oder alle Überschriften fett
                var first = ActiveSheet.GetCell(range.R1, keyCol);
                var second = ActiveSheet.GetCell(range.R1 + 1, keyCol);
                if (first != null && first.Value is string && second != null && !(second.Value is string)) header = true;
                else if (first != null && first.Style.Bold && (second == null || !second.Style.Bold)) header = true;
            }
            if (keyCol < range.C1 || keyCol > range.C2) keyCol = range.C1;
            int start = header ? range.R1 + 1 : range.R1;
            if (range.R2 <= start) return;

            var rows = new List<KeyValuePair<int, Cell[]>>();
            for (int r = start; r <= range.R2; r++)
            {
                var arr = new Cell[range.Cols];
                for (int c = 0; c < range.Cols; c++)
                {
                    var cell = ActiveSheet.GetCell(r, range.C1 + c);
                    arr[c] = cell == null ? null : cell.Clone();
                }
                rows.Add(new KeyValuePair<int, Cell[]>(r, arr));
            }
            int k = keyCol - range.C1;
            Comparison<KeyValuePair<int, Cell[]>> cmp = (a, b) =>
            {
                var va = a.Value[k] == null ? null : a.Value[k].Value;
                var vb = b.Value[k] == null ? null : b.Value[k].Value;
                // Leere Zellen immer ans Ende
                if (va == null && vb == null) return a.Key.CompareTo(b.Key);
                if (va == null) return 1;
                if (vb == null) return -1;
                if (va is CalcError || vb is CalcError) return (va is CalcError ? 1 : 0) - (vb is CalcError ? 1 : 0);
                int res = Evaluator.Compare(va, vb);
                if (!ascending) res = -res;
                return res != 0 ? res : a.Key.CompareTo(b.Key);
            };
            var sorted = rows.ToList();
            sorted.Sort(cmp);

            var act = new CellsUndoAction(ActiveSheet, "Sortieren", new CellRange(start, range.C1, range.R2, range.C2));
            for (int i = 0; i < sorted.Count; i++)
            {
                int destRow = start + i;
                int srcRow = sorted[i].Key;
                for (int c = 0; c < range.Cols; c++)
                {
                    var src = sorted[i].Value[c];
                    ActiveSheet.SetCell(destRow, range.C1 + c, src == null ? null : Workbook.CopyCellTo(src, destRow - srcRow, 0));
                }
            }
            PushUndo(act);
            AfterChange();
        }

        // ================= Diagramm =================

        private void InsertChart()
        {
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();
            var sel = _grid.Selection;
            CellRange range;
            if (sel.IsSingle)
            {
                range = CurrentRegion(sel.R1, sel.C1);
            }
            else
            {
                var u = ClampToUsed(sel);
                if (u == null) { Ui.Info(this, "Markieren Sie zuerst die Daten für das Diagramm."); return; }
                range = u.Value;
            }
            var s = ActiveSheet;
            Func<int, int, object> val = (r, c) => s.GetValue(r, c);
            bool headerRow = false, headerCol = false;
            for (int c = range.C1; c <= range.C2; c++) if (val(range.R1, c) is string) headerRow = true;
            for (int r = range.R1 + (headerRow ? 1 : 0); r <= range.R2; r++) if (val(r, range.C1) is string) headerCol = true;
            if (range.Rows == 1) headerRow = false;
            if (range.Cols == 1) headerCol = false;

            int dataR1 = range.R1 + (headerRow ? 1 : 0), dataC1 = range.C1 + (headerCol ? 1 : 0);
            if (dataR1 > range.R2 || dataC1 > range.C2) { Ui.Info(this, "Der markierte Bereich enthält keine Zahlen."); return; }
            int nSeries = range.C2 - dataC1 + 1, nCat = range.R2 - dataR1 + 1;
            var cats = new string[nCat];
            for (int i = 0; i < nCat; i++)
                cats[i] = headerCol ? Evaluator.ToText(val(dataR1 + i, range.C1)) : (i + 1).ToString();
            var names = new string[nSeries];
            var values = new double[nSeries][];
            bool anyNumber = false;
            for (int sIdx = 0; sIdx < nSeries; sIdx++)
            {
                int c = dataC1 + sIdx;
                names[sIdx] = headerRow ? Evaluator.ToText(val(range.R1, c)) : "Reihe " + (sIdx + 1);
                values[sIdx] = new double[nCat];
                for (int i = 0; i < nCat; i++)
                {
                    var v = val(dataR1 + i, c);
                    if (v is double) { values[sIdx][i] = (double)v; anyNumber = true; }
                }
            }
            if (!anyNumber) { Ui.Info(this, "Der markierte Bereich enthält keine Zahlen."); return; }
            var title = headerRow && headerCol ? Evaluator.ToText(val(range.R1, range.C1)) : "";
            if (string.IsNullOrEmpty(title)) title = s.Name + " " + range;
            var form = new ChartForm(title, cats, names, values);
            form.Show(this);
        }
    }
}
