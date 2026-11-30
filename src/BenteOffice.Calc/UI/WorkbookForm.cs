using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Calc.Engine;
using BenteOffice.Calc.Model;
using BenteOffice.Common;
using BenteOffice.Common.Controls;
using BenteOffice.Common.Icons;
using BenteOffice.Common.Theming;

namespace BenteOffice.Calc.UI
{
    /// <summary>Hauptfenster einer Arbeitsmappe (ein Fenster je Mappe wie in Office 2003).</summary>
    public partial class WorkbookForm : OfficeForm
    {
        private static int _untitledCounter;

        private Workbook _book;
        private string _path;
        private string _untitledName;
        private bool _dirty;
        private readonly UndoManager _undo = new UndoManager();

        private SheetView _grid;
        private SheetTabBar _tabs;
        private TextBox _formulaBar;
        private ComboBox _nameBox;
        private Button _fxButton;
        private Panel _formulaPanel;
        private StatusStrip _status;
        private ToolStripStatusLabel _statusMode, _statusSum;
        private TaskPane _taskPane;
        private MenuStrip _menu;
        private ToolbarHost _toolPanel;
        private ToolStrip _stdBar, _fmtBar;

        private ToolStripComboBox _fontCombo, _sizeCombo;
        private ToolStripButton _btnBold, _btnItalic, _btnUnderline, _btnLeft, _btnCenter, _btnRight;
        private ToolStripButton _btnUndo, _btnRedo;
        private ToolStripColorButton _fontColor, _fillColor;
        private ToolStripMenuItem _miUndo, _miRedo, _miWindow, _miRecentSep, _miFile;
        private ToolStripMenuItem _miFormulaBar, _miStatusBar, _miTaskPane, _miGridLines;
        private FindReplaceDialog _findDialog;
        private Control _editingControl;
        private bool _syncingToolbar;
        private bool _formulaBarEditing;

        private PageSettings _pageSettings;
        private bool _printGrid = true, _printHeadings;

        public WorkbookForm()
        {
            _untitledName = "Mappe" + (++_untitledCounter);
            Icon = IconFactory.GetIcon("app_calc", 32);
            StartPosition = FormStartPosition.WindowsDefaultLocation;
            Size = new Size(1000, 700);
            KeyPreview = true;
            BuildUi();
            SetWorkbook(new Workbook(), null);
            _taskPane.Visible = Program.Settings.GetBool("ShowTaskPane", true);
            _undo.Changed += (s, e) => UpdateUndoState();
            UpdateUndoState();
        }

        public bool IsPristine { get { return _path == null && !_dirty; } }
        public string DocumentName { get { return _path != null ? Path.GetFileName(_path) : _untitledName; } }

        private Sheet ActiveSheet { get { return _grid.Sheet; } }

        // ================= Aufbau =================

        private void BuildUi()
        {
            SuspendLayout();
            _menu = BuildMenu();
            _stdBar = BuildStandardBar();
            _fmtBar = BuildFormatBar();
            _toolPanel = new ToolbarHost();
            _toolPanel.SetToolStrips(_stdBar, _fmtBar);

            // Bearbeitungsleiste
            _formulaPanel = new FormulaBarPanel { Dock = DockStyle.Top, Height = 26, Padding = new Padding(3, 2, 3, 2) };
            _nameBox = new ComboBox { Dock = DockStyle.Left, Width = 90, DropDownStyle = ComboBoxStyle.DropDown, Font = new Font("Arial", 9f) };
            _nameBox.KeyDown += NameBoxKeyDown;
            _fxButton = new Button { Dock = DockStyle.Left, Width = 30, FlatStyle = FlatStyle.Flat, Image = IconFactory.Get("function"), Margin = Padding.Empty };
            _fxButton.FlatAppearance.BorderSize = 0;
            _fxButton.Click += (s, e) => InsertFunction();
            new ToolTip().SetToolTip(_fxButton, "Funktion einfügen");
            var spacer = new Panel { Dock = DockStyle.Left, Width = 4, BackColor = Color.Transparent };
            _formulaBar = new TextBox { Dock = DockStyle.Fill, Font = new Font("Arial", 9.75f), BorderStyle = BorderStyle.FixedSingle };
            _formulaBar.KeyDown += FormulaBarKeyDown;
            _formulaBar.TextChanged += (s, e) => { if (_formulaBar.Focused) { _formulaBarEditing = true; UpdateStatusMode(); } };
            _formulaBar.Leave += (s, e) => { if (_formulaBarEditing) CommitFormulaBar(false); };
            _formulaPanel.Controls.Add(_formulaBar);
            _formulaPanel.Controls.Add(_fxButton);
            _formulaPanel.Controls.Add(spacer);
            _formulaPanel.Controls.Add(_nameBox);

            // Raster + Register
            _grid = new SheetView { Dock = DockStyle.Fill };
            _grid.SelectionRangeChanged += (s, e) => OnSelectionChanged();
            _grid.CommitRequested += GridCommit;
            _grid.DeleteRequested += (s, e) => ClearContents();
            _grid.EditingStateChanged += (s, e) =>
            {
                if (!_grid.IsCurrentCellInEditMode) UpdateFormulaBar();
                UpdateStatusMode();
            };
            _grid.LayoutModified += (s, e) => SetDirty();
            _grid.EditingControlShowing += GridEditingControlShowing;
            _grid.ContextMenuStrip = BuildContextMenu();
            _grid.MouseUp += (s, e) => OnSelectionChanged();

            _tabs = new SheetTabBar { Dock = DockStyle.Bottom };
            _tabs.SelectedIndexChanged += (s, e) => ShowSheet(_tabs.SelectedIndex);
            _tabs.TabDoubleClick += (s, e) => RenameSheet();
            _tabs.TabRightClick += (s, e) => BuildTabMenu().Show(_tabs, e.Location);

            var gridHost = new BorderPanel { Dock = DockStyle.Fill };
            gridHost.Controls.Add(_grid);
            gridHost.Controls.Add(_tabs);

            _taskPane = new TaskPane { Dock = DockStyle.Right, Title = "Erste Schritte" };
            _taskPane.VisibleChanged += (s, e) => { if (_miTaskPane != null) _miTaskPane.Checked = _taskPane.Visible; };
            BuildTaskPane();

            var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 2, 0, 0) };
            body.Controls.Add(gridHost);
            body.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 3 });
            body.Controls.Add(_taskPane);

            _status = new StatusStrip { RenderMode = ToolStripRenderMode.ManagerRenderMode, SizingGrip = true };
            _statusMode = new ToolStripStatusLabel("Bereit") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
            _statusSum = new ToolStripStatusLabel("") { TextAlign = ContentAlignment.MiddleRight };
            _status.Items.Add(_statusMode);
            _status.Items.Add(_statusSum);

            Controls.Add(body);
            Controls.Add(_formulaPanel);
            Controls.Add(_toolPanel);
            Controls.Add(_menu);
            Controls.Add(_status);
            MainMenuStrip = _menu;
            ResumeLayout();
        }

        private sealed class FormulaBarPanel : Panel, IThemeable
        {
            public FormulaBarPanel() { DoubleBuffered = true; ResizeRedraw = true; }
            public void ApplyTheme(OfficeTheme theme) { BackColor = theme.MenuBarEnd; Invalidate(); }
            protected override void OnPaintBackground(PaintEventArgs e)
            {
                var t = ThemeManager.Current;
                if (Width <= 0 || Height <= 0) return;
                using (var br = new LinearGradientBrush(ClientRectangle, t.MenuBarEnd, t.MenuBarBegin, 90f)) e.Graphics.FillRectangle(br, ClientRectangle);
            }
        }

        public override void ApplyTheme(OfficeTheme theme)
        {
            base.ApplyTheme(theme);
            BackColor = theme.MenuBarEnd;
            if (_fxButton != null) { _fxButton.BackColor = Color.Transparent; _fxButton.FlatAppearance.MouseOverBackColor = theme.HoverEnd; }
        }

        private MenuStrip BuildMenu()
        {
            var ms = new MenuStrip { RenderMode = ToolStripRenderMode.ManagerRenderMode };

            _miFile = MenuOf("&Datei",
                Item("&Neu...", "new", Keys.Control | Keys.N, (s, e) => Program.OpenWindow(null)),
                Item("Ö&ffnen...", "open", Keys.Control | Keys.O, (s, e) => OpenFile()),
                Item("S&chließen", null, Keys.Control | Keys.W, (s, e) => Close()),
                Sep(),
                Item("&Speichern", "save", Keys.Control | Keys.S, (s, e) => Save()),
                Item("Speichern &unter...", "saveas", Keys.F12, (s, e) => SaveAs()),
                Sep(),
                Item("Seite ein&richten...", "pagesetup", Keys.None, (s, e) => PageSetup()),
                Item("Seiten&ansicht", "printpreview", Keys.None, (s, e) => PrintPreview()),
                Item("&Drucken...", "print", Keys.Control | Keys.P, (s, e) => Print()),
                Sep());
            _miRecentSep = new ToolStripMenuItem { Visible = false };
            _miFile.DropDownItems.Add(_miRecentSep);
            _miFile.DropDownItems.Add(Item("&Beenden", "exit", Keys.None, (s, e) => Program.ExitAll()));
            _miFile.DropDownOpening += (s, e) => BuildRecentMenu();

            _miUndo = Item("&Rückgängig", "undo", Keys.Control | Keys.Z, (s, e) => DoUndo());
            _miRedo = Item("&Wiederholen", "redo", Keys.Control | Keys.Y, (s, e) => DoRedo());
            var clearAll = Item("&Alles", (s, e) => ClearRange(true, true));
            var clearFormats = Item("&Formate", (s, e) => ClearRange(false, true));
            var clearContents = Item("&Inhalte", (s, e) => ClearContents());
            clearContents.ShortcutKeyDisplayString = "Entf";
            var edit = MenuOf("&Bearbeiten",
                _miUndo, _miRedo, Sep(),
                Item("&Ausschneiden", "cut", Keys.Control | Keys.X, (s, e) => CutCopy(true)),
                Item("&Kopieren", "copy", Keys.Control | Keys.C, (s, e) => CutCopy(false)),
                Item("E&infügen", "paste", Keys.Control | Keys.V, (s, e) => Paste(false)),
                Item("Nur &Werte einfügen", null, Keys.Control | Keys.Shift | Keys.V, (s, e) => Paste(true)),
                Sep(),
                MenuOf("A&usfüllen",
                    Item("Nach &unten", null, Keys.Control | Keys.U, (s, e) => FillDown()),
                    Item("Nach &rechts", null, Keys.Control | Keys.R, (s, e) => FillRight())),
                MenuOf("&Löschen", clearAll, clearFormats, clearContents),
                Item("&Zeilen löschen", "deleterow", Keys.None, (s, e) => DeleteRows()),
                Item("&Spalten löschen", "deletecol", Keys.None, (s, e) => DeleteColumns()),
                Item("&Blatt löschen", null, Keys.None, (s, e) => DeleteSheet()),
                Sep(),
                Item("&Suchen...", "find", Keys.Control | Keys.F, (s, e) => ShowFind(false)),
                Item("Erse&tzen...", "replace", Keys.Control | Keys.H, (s, e) => ShowFind(true)),
                Item("&Gehe zu...", null, Keys.Control | Keys.G, (s, e) => GoTo()));

            _miFormulaBar = Item("&Bearbeitungsleiste", (s, e) => { _formulaPanel.Visible = !_formulaPanel.Visible; _miFormulaBar.Checked = _formulaPanel.Visible; });
            _miFormulaBar.Checked = true;
            _miStatusBar = Item("&Statusleiste", (s, e) => { _status.Visible = !_status.Visible; _miStatusBar.Checked = _status.Visible; });
            _miStatusBar.Checked = true;
            _miTaskPane = Item("&Aufgabenbereich", null, Keys.Control | Keys.F1, (s, e) => ToggleTaskPane());
            _miGridLines = Item("&Gitternetzlinien", (s, e) =>
            {
                ActiveSheet.ShowGridLines = !ActiveSheet.ShowGridLines;
                _miGridLines.Checked = ActiveSheet.ShowGridLines;
                _grid.Invalidate();
                SetDirty();
            });
            var stdToggle = Item("&Standard", (s, e) => _stdBar.Visible = !_stdBar.Visible);
            var fmtToggle = Item("&Format", (s, e) => _fmtBar.Visible = !_fmtBar.Visible);
            var toolbars = MenuOf("S&ymbolleisten", stdToggle, fmtToggle);
            toolbars.DropDownOpening += (s, e) => { stdToggle.Checked = _stdBar.Visible; fmtToggle.Checked = _fmtBar.Visible; };
            var view = MenuOf("&Ansicht", _miTaskPane, toolbars, Sep(), _miFormulaBar, _miStatusBar, _miGridLines);

            var insert = MenuOf("&Einfügen",
                Item("&Zeilen", "insertrow", Keys.None, (s, e) => InsertRows()),
                Item("&Spalten", "insertcol", Keys.None, (s, e) => InsertColumns()),
                Item("&Tabellenblatt", "sheet", Keys.Shift | Keys.F11, (s, e) => InsertSheet()),
                Item("&Diagramm...", "chart", Keys.None, (s, e) => InsertChart()),
                Sep(),
                Item("&Funktion...", "function", Keys.Shift | Keys.F3, (s, e) => InsertFunction()));

            var format = MenuOf("Forma&t",
                Item("&Zellen...", null, Keys.Control | Keys.D1, (s, e) => FormatCells(0)),
                MenuOf("Ze&ile",
                    Item("&Höhe...", (s, e) => SetRowHeight()),
                    Item("&Optimale Höhe", (s, e) => AutoFitRows()),
                    Item("&Standardhöhe", (s, e) => ResetRowHeight())),
                MenuOf("&Spalte",
                    Item("&Breite...", (s, e) => SetColumnWidth()),
                    Item("&Optimale Breite festlegen", (s, e) => AutoFitColumns()),
                    Item("&Standardbreite", (s, e) => ResetColumnWidth())),
                MenuOf("&Blatt",
                    Item("&Umbenennen...", (s, e) => RenameSheet())),
                Sep(),
                Item("&Fett", "bold", Keys.Control | Keys.Shift | Keys.F, (s, e) => ToggleBold()),
                Item("&Kursiv", "italic", Keys.Control | Keys.Shift | Keys.K, (s, e) => ToggleItalic()),
                Item("&Unterstrichen", "underline", Keys.Control | Keys.Shift | Keys.U, (s, e) => ToggleUnderline()));

            var tools = MenuOf("E&xtras",
                Item("&Neu berechnen", "refresh", Keys.F9, (s, e) => { _book.Recalculate(); _grid.Invalidate(); UpdateStatusSum(); }));
            tools.DropDownItems.Add(Sep());
            tools.DropDownItems.Add(ThemeManager.CreateThemeMenu());

            var data = MenuOf("Da&ten",
                Item("&Aufsteigend sortieren", "sortasc", Keys.None, (s, e) => Sort(true)),
                Item("Ab&steigend sortieren", "sortdesc", Keys.None, (s, e) => Sort(false)));

            _miWindow = MenuOf("&Fenster");
            _miWindow.DropDownOpening += (s, e) => BuildWindowMenu();
            _miWindow.DropDownItems.Add(new ToolStripMenuItem("(leer)"));

            var help = MenuOf("&?",
                Item("&Info über Bente Tabelle", "help", Keys.None, (s, e) =>
                {
                    using (var d = new AboutDialog("Bente Tabelle", "app_calc", "Tabellenkalkulation im Stil von Office 2003.\r\nÖffnet und speichert Excel-Arbeitsmappen (.xlsx) und CSV-Dateien."))
                        d.ShowDialog(this);
                }));

            ms.Items.AddRange(new ToolStripItem[] { _miFile, edit, view, insert, format, tools, data, _miWindow, help });
            return ms;
        }

        private ToolStrip BuildStandardBar()
        {
            _btnUndo = Button("Rückgängig", "undo", (s, e) => DoUndo());
            _btnRedo = Button("Wiederholen", "redo", (s, e) => DoRedo());
            var autoSum = new ToolStripSplitButton("AutoSumme") { Image = IconFactory.Get("sum"), DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = "AutoSumme" };
            autoSum.ButtonClick += (s, e) => AutoSum("SUM");
            autoSum.DropDownItems.Add("Summe", null, (s, e) => AutoSum("SUM"));
            autoSum.DropDownItems.Add("Mittelwert", null, (s, e) => AutoSum("AVERAGE"));
            autoSum.DropDownItems.Add("Anzahl", null, (s, e) => AutoSum("COUNT"));
            autoSum.DropDownItems.Add("Max", null, (s, e) => AutoSum("MAX"));
            autoSum.DropDownItems.Add("Min", null, (s, e) => AutoSum("MIN"));
            autoSum.DropDownItems.Add(new ToolStripSeparator());
            autoSum.DropDownItems.Add("Weitere Funktionen...", null, (s, e) => InsertFunction());

            var ts = CreateToolStrip(
                Button("Neu", "new", (s, e) => Program.OpenWindow(null)),
                Button("Öffnen", "open", (s, e) => OpenFile()),
                Button("Speichern", "save", (s, e) => Save()),
                Sep(),
                Button("Drucken", "print", (s, e) => QuickPrint()),
                Button("Seitenansicht", "printpreview", (s, e) => PrintPreview()),
                Sep(),
                Button("Ausschneiden", "cut", (s, e) => CutCopy(true)),
                Button("Kopieren", "copy", (s, e) => CutCopy(false)),
                Button("Einfügen", "paste", (s, e) => Paste(false)),
                Sep(),
                _btnUndo, _btnRedo,
                Sep(),
                autoSum,
                Button("Funktion einfügen", "function", (s, e) => InsertFunction()),
                Button("Aufsteigend sortieren", "sortasc", (s, e) => Sort(true)),
                Button("Absteigend sortieren", "sortdesc", (s, e) => Sort(false)),
                Sep(),
                Button("Diagramm-Assistent", "chart", (s, e) => InsertChart()),
                Sep(),
                Button("Hilfe", "help", (s, e) =>
                {
                    using (var d = new AboutDialog("Bente Tabelle", "app_calc", "Tabellenkalkulation im Stil von Office 2003."))
                        d.ShowDialog(this);
                }));
            return ts;
        }

        private ToolStrip BuildFormatBar()
        {
            _fontCombo = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 140, AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems, ToolTipText = "Schriftart" };
            using (var fonts = new InstalledFontCollection())
                foreach (var f in fonts.Families) _fontCombo.Items.Add(f.Name);
            _fontCombo.Text = CellStyle.DefaultFont;
            _fontCombo.SelectedIndexChanged += (s, e) => { if (!_syncingToolbar && _fontCombo.SelectedItem != null) ApplyFontName((string)_fontCombo.SelectedItem); };
            _fontCombo.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { ApplyFontName(_fontCombo.Text); _grid.Focus(); e.SuppressKeyPress = true; } };

            _sizeCombo = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 45, ToolTipText = "Schriftgrad" };
            foreach (var s in new[] { 6, 8, 9, 10, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72 }) _sizeCombo.Items.Add(s.ToString());
            _sizeCombo.Text = "10";
            _sizeCombo.SelectedIndexChanged += (s, e) => { if (!_syncingToolbar) ApplyFontSize(_sizeCombo.Text); };
            _sizeCombo.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { ApplyFontSize(_sizeCombo.Text); _grid.Focus(); e.SuppressKeyPress = true; } };

            _btnBold = Button("Fett", "bold", (s, e) => ToggleBold());
            _btnItalic = Button("Kursiv", "italic", (s, e) => ToggleItalic());
            _btnUnderline = Button("Unterstrichen", "underline", (s, e) => ToggleUnderline());
            _btnLeft = Button("Linksbündig", "alignleft", (s, e) => ToggleAlign(HAlign.Left));
            _btnCenter = Button("Zentriert", "aligncenter", (s, e) => ToggleAlign(HAlign.Center));
            _btnRight = Button("Rechtsbündig", "alignright", (s, e) => ToggleAlign(HAlign.Right));

            var borders = new ToolStripSplitButton("Rahmen") { Image = IconFactory.Get("borders"), DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = "Rahmen" };
            borders.ButtonClick += (s, e) => ApplyBorders(BorderPreset.All, Borders.None);
            borders.DropDownItems.Add("Kein Rahmen", null, (s, e) => ApplyBorders(BorderPreset.None, Borders.None));
            borders.DropDownItems.Add("Alle Rahmenlinien", null, (s, e) => ApplyBorders(BorderPreset.All, Borders.None));
            borders.DropDownItems.Add("Rahmenlinien außen", null, (s, e) => ApplyBorders(BorderPreset.Outline, Borders.None));
            borders.DropDownItems.Add(new ToolStripSeparator());
            borders.DropDownItems.Add("Rahmenlinie unten", null, (s, e) => ApplyBorderSide(Borders.Bottom));
            borders.DropDownItems.Add("Rahmenlinie oben", null, (s, e) => ApplyBorderSide(Borders.Top));
            borders.DropDownItems.Add("Rahmenlinie links", null, (s, e) => ApplyBorderSide(Borders.Left));
            borders.DropDownItems.Add("Rahmenlinie rechts", null, (s, e) => ApplyBorderSide(Borders.Right));

            _fillColor = new ToolStripColorButton("fillcolor", Color.Yellow, "Keine Füllung") { ToolTipText = "Füllfarbe" };
            _fillColor.ColorSelected += (s, e) => ApplyStyle(st => st.WithBackColor(_fillColor.SelectedColor), "Füllfarbe");
            _fontColor = new ToolStripColorButton("fontcolor", Color.Red, "Automatisch") { ToolTipText = "Schriftfarbe" };
            _fontColor.ColorSelected += (s, e) => ApplyStyle(st => st.WithForeColor(_fontColor.SelectedColor), "Schriftfarbe");

            var ts = CreateToolStrip(
                _fontCombo, _sizeCombo, Sep(),
                _btnBold, _btnItalic, _btnUnderline, Sep(),
                _btnLeft, _btnCenter, _btnRight, Sep(),
                Button("Währung", "currency", (s, e) => ApplyStyle(st => st.WithNumberFormat("#,##0.00 €;-#,##0.00 €"), "Währung")),
                Button("Prozent", "percent", (s, e) => ApplyStyle(st => st.WithNumberFormat("0%"), "Prozent")),
                Button("1.000er-Trennzeichen", "thousands", (s, e) => ApplyStyle(st => st.WithNumberFormat("#,##0.00"), "1.000er-Trennzeichen")),
                Button("Dezimalstelle hinzufügen", "decinc", (s, e) => ChangeDecimals(1)),
                Button("Dezimalstelle löschen", "decdec", (s, e) => ChangeDecimals(-1)),
                Sep(),
                borders, _fillColor, _fontColor);
            return ts;
        }

        private ContextMenuStrip BuildContextMenu()
        {
            var cm = new ContextMenuStrip();
            cm.Items.Add(Item("Ausschneiden", "cut", Keys.None, (s, e) => CutCopy(true)));
            cm.Items.Add(Item("Kopieren", "copy", Keys.None, (s, e) => CutCopy(false)));
            cm.Items.Add(Item("Einfügen", "paste", Keys.None, (s, e) => Paste(false)));
            cm.Items.Add(Item("Nur Werte einfügen", null, Keys.None, (s, e) => Paste(true)));
            cm.Items.Add(Sep());
            cm.Items.Add(Item("Zeilen einfügen", "insertrow", Keys.None, (s, e) => InsertRows()));
            cm.Items.Add(Item("Spalten einfügen", "insertcol", Keys.None, (s, e) => InsertColumns()));
            cm.Items.Add(Item("Zeilen löschen", "deleterow", Keys.None, (s, e) => DeleteRows()));
            cm.Items.Add(Item("Spalten löschen", "deletecol", Keys.None, (s, e) => DeleteColumns()));
            cm.Items.Add(Item("Inhalte löschen", null, Keys.None, (s, e) => ClearContents()));
            cm.Items.Add(Sep());
            cm.Items.Add(Item("Zellen formatieren...", null, Keys.None, (s, e) => FormatCells(0)));
            return cm;
        }

        private ContextMenuStrip BuildTabMenu()
        {
            var cm = new ContextMenuStrip();
            cm.Items.Add(Item("Einfügen...", "sheet", Keys.None, (s, e) => InsertSheet()));
            cm.Items.Add(Item("Löschen", "delete", Keys.None, (s, e) => DeleteSheet()));
            cm.Items.Add(Item("Umbenennen", null, Keys.None, (s, e) => RenameSheet()));
            cm.Items.Add(Sep());
            cm.Items.Add(Item("Nach links verschieben", null, Keys.None, (s, e) => MoveSheet(-1)));
            cm.Items.Add(Item("Nach rechts verschieben", null, Keys.None, (s, e) => MoveSheet(1)));
            cm.Items.Add(Item("Blatt kopieren", "copy", Keys.None, (s, e) => CopySheet()));
            return cm;
        }

        private void BuildTaskPane()
        {
            _taskPane.Clear();
            _taskPane.AddSection("Öffnen");
            foreach (var f in Program.Recent.Items)
            {
                var path = f;
                var link = _taskPane.AddLink(Path.GetFileName(path), "sheet", () => OpenPath(path));
                new ToolTip().SetToolTip(link, path);
            }
            _taskPane.AddLink("Weitere...", "open", OpenFile);
            _taskPane.AddSection("Neu");
            _taskPane.AddLink("Leere Arbeitsmappe", "new", () => Program.OpenWindow(null));
            _taskPane.AddSection("Tipps");
            _taskPane.AddText("Formeln beginnen mit „=“, z. B. =SUMME(A1:A10).");
            _taskPane.AddText("Strg+1 öffnet „Zellen formatieren“.");
        }

        private void BuildRecentMenu()
        {
            // alte Einträge entfernen
            var items = _miFile.DropDownItems;
            for (int i = items.Count - 1; i >= 0; i--)
                if ("recent".Equals(items[i].Tag)) items.RemoveAt(i);
            int idx = items.IndexOf(_miRecentSep);
            int n = 1;
            foreach (var f in Program.Recent.Items)
            {
                var path = f;
                var mi = new ToolStripMenuItem("&" + n + " " + path) { Tag = "recent" };
                mi.Click += (s, e) => OpenPath(path);
                items.Insert(idx + n - 1, mi);
                n++;
            }
            if (n > 1) items.Insert(idx + n - 1, new ToolStripSeparator { Tag = "recent" });
        }

        private void BuildWindowMenu()
        {
            _miWindow.DropDownItems.Clear();
            int i = 1;
            foreach (var w in Program.Windows)
            {
                var win = w;
                var mi = new ToolStripMenuItem("&" + i + " " + win.DocumentName) { Checked = win == this };
                mi.Click += (s, e) => { if (win.WindowState == FormWindowState.Minimized) win.WindowState = FormWindowState.Normal; win.Activate(); };
                _miWindow.DropDownItems.Add(mi);
                i++;
            }
        }

        private void ToggleTaskPane()
        {
            _taskPane.Visible = !_taskPane.Visible;
            Program.Settings.SetBool("ShowTaskPane", _taskPane.Visible);
            try { Program.Settings.Save(); } catch { }
        }

        // ================= Arbeitsmappe =================

        private void SetWorkbook(Workbook book, string path)
        {
            _book = book;
            _path = path;
            _dirty = false;
            _undo.Clear();
            _grid.Book = book;
            RefreshTabs(0);
            ShowSheet(0);
            UpdateTitle();
        }

        private void RefreshTabs(int selected)
        {
            _tabs.SetTabs(_book.Sheets.Select(s => s.Name), selected);
        }

        private void ShowSheet(int index)
        {
            if (index < 0 || index >= _book.Sheets.Count) return;
            var sheet = _book.Sheets[index];
            if (_grid.Sheet == sheet) return;
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();
            _grid.Sheet = sheet;
            if (_tabs.SelectedIndex != index) RefreshTabs(index);
            _grid.Select(0, 0, 0, 0);
            _grid.ScrollTo(0, 0);
            _miGridLines.Checked = sheet.ShowGridLines;
            OnSelectionChanged();
        }

        private void UpdateTitle()
        {
            Text = "Bente Tabelle - " + DocumentName + (_dirty ? " *" : "");
        }

        private void SetDirty()
        {
            if (_dirty) return;
            _dirty = true;
            UpdateTitle();
        }

        private void UpdateUndoState()
        {
            _miUndo.Enabled = _btnUndo.Enabled = _undo.CanUndo;
            _miRedo.Enabled = _btnRedo.Enabled = _undo.CanRedo;
            _miUndo.Text = _undo.CanUndo ? "&Rückgängig: " + _undo.UndoName : "&Rückgängig";
            _miRedo.Text = _undo.CanRedo ? "&Wiederholen: " + _undo.RedoName : "&Wiederholen";
            _btnUndo.ToolTipText = _miUndo.Text.Replace("&", "");
            _btnRedo.ToolTipText = _miRedo.Text.Replace("&", "");
        }

        // ================= Auswahl / Bearbeitungsleiste =================

        private void OnSelectionChanged()
        {
            if (ActiveSheet == null) return;
            var sel = _grid.Selection;
            if (!_nameBox.Focused)
                _nameBox.Text = sel.IsSingle || (Control.MouseButtons & MouseButtons.Left) == 0
                    ? CellAddress.ToA1(_grid.ActiveRow, _grid.ActiveCol)
                    : sel.Rows + "Z x " + sel.Cols + "S";
            UpdateFormulaBar();
            SyncToolbar();
            UpdateStatusSum();
        }

        private void UpdateFormulaBar()
        {
            if (_formulaBar.Focused && _formulaBarEditing) return;
            var cell = ActiveSheet.GetCell(_grid.ActiveRow, _grid.ActiveCol);
            _formulaBar.Text = cell == null ? "" : cell.Input ?? "";
            _formulaBarEditing = false;
            UpdateStatusMode();
        }

        private void UpdateStatusMode()
        {
            bool editing = _grid.IsCurrentCellInEditMode || (_formulaBar.Focused && _formulaBarEditing);
            _statusMode.Text = editing ? "Eingeben" : "Bereit";
            if (_book != null && _book.HasCircularReference && !editing) _statusMode.Text = "Bereit    Zirkelbezug";
        }

        private void UpdateStatusSum()
        {
            var sel = ClampToUsed(_grid.Selection);
            if (_grid.Selection.IsSingle || sel == null) { _statusSum.Text = ""; return; }
            double sum = 0; int count = 0;
            var r = sel.Value;
            foreach (var kv in ActiveSheet.AllCells)
            {
                int row = CellAddress.KeyRow(kv.Key), col = CellAddress.KeyCol(kv.Key);
                if (!r.Contains(row, col)) continue;
                if (kv.Value.Value is double) { sum += (double)kv.Value.Value; count++; }
            }
            _statusSum.Text = count > 0
                ? "Summe=" + NumberFormatter.General(sum) + "    Mittelwert=" + NumberFormatter.General(sum / count) + "    Anzahl=" + count
                : "";
        }

        private void SyncToolbar()
        {
            _syncingToolbar = true;
            try
            {
                var st = ActiveSheet.GetStyle(_grid.ActiveRow, _grid.ActiveCol);
                if (!_fontCombo.Focused) _fontCombo.Text = st.FontName;
                if (!_sizeCombo.Focused) _sizeCombo.Text = st.FontSize.ToString(CultureInfo.CurrentCulture);
                _btnBold.Checked = st.Bold;
                _btnItalic.Checked = st.Italic;
                _btnUnderline.Checked = st.Underline;
                _btnLeft.Checked = st.HAlign == HAlign.Left;
                _btnCenter.Checked = st.HAlign == HAlign.Center;
                _btnRight.Checked = st.HAlign == HAlign.Right;
            }
            finally { _syncingToolbar = false; }
        }

        private void GridEditingControlShowing(object sender, DataGridViewEditingControlShowingEventArgs e)
        {
            if (_editingControl != null) _editingControl.TextChanged -= EditingTextChanged;
            _editingControl = e.Control;
            _editingControl.TextChanged += EditingTextChanged;
            var tb = e.Control as TextBox;
            if (tb != null) tb.BorderStyle = BorderStyle.None;
        }

        private void EditingTextChanged(object sender, EventArgs e)
        {
            if (_grid.IsCurrentCellInEditMode) _formulaBar.Text = _editingControl.Text;
            UpdateStatusMode();
        }

        private void FormulaBarKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (CommitFormulaBar(true))
                {
                    _grid.Focus();
                    int r = Math.Min(CellAddress.MaxRows - 1, _grid.ActiveRow + (e.Shift ? -1 : 1));
                    if (r < 0) r = 0;
                    _grid.Select(r, _grid.ActiveCol, r, _grid.ActiveCol);
                    _grid.ScrollTo(r, _grid.ActiveCol);
                }
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                _formulaBarEditing = false;
                UpdateFormulaBar();
                _grid.Focus();
            }
        }

        private bool CommitFormulaBar(bool showErrors)
        {
            if (!_formulaBarEditing) return true;
            _formulaBarEditing = false;
            var text = _formulaBar.Text;
            if (text.Length > 1 && text[0] == '=')
            {
                try { FormulaParser.Parse(text, FormulaDialect.Local); }
                catch (FormulaSyntaxException ex)
                {
                    if (showErrors)
                    {
                        Ui.Error(this, "Die eingegebene Formel enthält einen Fehler.", ex);
                        _formulaBarEditing = true;
                        return false;
                    }
                    UpdateFormulaBar();
                    return false;
                }
            }
            SetCellInput(_grid.ActiveRow, _grid.ActiveCol, text);
            UpdateStatusMode();
            return true;
        }

        private void NameBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; OnSelectionChanged(); _grid.Focus(); return; }
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            if (GoToAddress(_nameBox.Text)) _grid.Focus();
            else System.Media.SystemSounds.Beep.Play();
        }

        private bool GoToAddress(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            text = text.Trim();
            int bang = text.LastIndexOf('!');
            if (bang > 0)
            {
                var sheetName = text.Substring(0, bang).Trim('\'');
                var idx = _book.Sheets.FindIndex(s => string.Equals(s.Name, sheetName, StringComparison.OrdinalIgnoreCase));
                if (idx < 0) return false;
                ShowSheet(idx);
                text = text.Substring(bang + 1);
            }
            int r1, c1, r2, c2;
            if (!CellAddress.TryParseRange(text, out r1, out c1, out r2, out c2)) return false;
            _grid.Select(r1, c1, r2, c2);
            _grid.ScrollTo(r1, c1);
            return true;
        }

        // ================= Tastatur =================

        /// <summary>Textfeld, das gerade bearbeitet wird (Zelleditor, Bearbeitungsleiste, Namenfeld).</summary>
        private TextBoxBase FocusedTextBox()
        {
            if (_grid.IsCurrentCellInEditMode && _grid.EditingControl is TextBoxBase) return (TextBoxBase)_grid.EditingControl;
            if (_formulaBar.Focused) return _formulaBar;
            return null;
        }

        private bool TextFocused
        {
            get
            {
                return FocusedTextBox() != null || _nameBox.Focused || _fontCombo.Focused || _sizeCombo.Focused ||
                       (_findDialog != null && _findDialog.ContainsFocus);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F5) { GoTo(); return true; }
            if (keyData == (Keys.Control | Keys.PageDown)) { if (_tabs.SelectedIndex < _book.Sheets.Count - 1) _tabs.SelectedIndex++; return true; }
            if (keyData == (Keys.Control | Keys.PageUp)) { if (_tabs.SelectedIndex > 0) _tabs.SelectedIndex--; return true; }
            if (keyData == (Keys.Control | Keys.B) || keyData == (Keys.Control | Keys.I))
            {
                if (TextFocused) return base.ProcessCmdKey(ref msg, keyData);
                if (keyData == (Keys.Control | Keys.B)) ToggleBold(); else ToggleItalic();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Oemplus) || keyData == (Keys.Control | Keys.Add))
            {
                if (!TextFocused) { if (_grid.IsWholeColumnSelection) InsertColumns(); else InsertRows(); return true; }
            }
            if (keyData == (Keys.Control | Keys.OemMinus) || keyData == (Keys.Control | Keys.Subtract))
            {
                if (!TextFocused) { if (_grid.IsWholeColumnSelection) DeleteColumns(); else DeleteRows(); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();
            if (_formulaBarEditing) CommitFormulaBar(false);
            if (_dirty && !e.Cancel)
            {
                Activate();
                var r = Ui.YesNoCancel(this, "Möchten Sie die Änderungen in „" + DocumentName + "“ speichern?");
                if (r == DialogResult.Cancel) { e.Cancel = true; return; }
                if (r == DialogResult.Yes && !Save()) { e.Cancel = true; return; }
            }
            if (_findDialog != null) { _findDialog.Dispose(); _findDialog = null; }
            base.OnFormClosing(e);
        }
    }
}
