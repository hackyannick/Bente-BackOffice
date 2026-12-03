using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Common.Controls;
using BenteOffice.Common.Icons;
using BenteOffice.Common.Theming;
using BenteOffice.Presentation.Model;
using LE = BenteOffice.Presentation.Model.LayoutEngine;

namespace BenteOffice.Presentation.UI
{
    /// <summary>Hauptfenster von Bente Präsentation (ein Fenster je Präsentation).</summary>
    public partial class PresentationForm : OfficeForm
    {
        public const string Product = "Bente Präsentation";
        private static int _untitledCounter;

        private enum ViewMode { Normal, Sorter }
        private enum FocusArea { Editor, Slides, Notes }

        private readonly PresentationSettings _settings = PresentationSettings.Instance;
        private readonly UndoManager _undo = new UndoManager();
        private PresentationDocument _doc;
        private string _path;
        private readonly string _untitledName;
        private bool _modified;
        private int _current;
        private ViewMode _view = ViewMode.Normal;
        private FocusArea _focus = FocusArea.Editor;
        private bool _updatingUi;
        private bool _notesUndoPushed;

        // Steuerelemente
        private readonly MenuStrip _menu;
        private readonly ToolbarHost _topBars, _bottomBars;
        private ToolStrip _std, _fmt, _draw;
        private readonly StatusStrip _status;
        private readonly Panel _main;
        private readonly ThemedSplitContainer _splitLeft, _splitNotes;
        private readonly LeftPane _leftPane;
        private readonly SlideEditor _editor;
        private readonly NotesPane _notes;
        private readonly SlideListView _sorter;
        private readonly PresentationTaskPane _taskPane;
        private readonly Timer _outlineTimer = new Timer { Interval = 500 };

        private ToolStripComboBox _fontBox, _sizeBox, _zoomBox;
        private ToolStripButton _bBold, _bItalic, _bUnderline, _bLeft, _bCenter, _bRight, _bBullets, _bNumbers;
        private ToolStripButton _bUndo, _bRedo, _bCut, _bCopy, _bSelect, _bLine, _bArrow, _bRect, _bEllipse, _bTextBox;
        private ToolStripColorButton _fontColor, _fillColor, _lineColor;
        private ToolStripMenuItem _miFile, _miUndo, _miRedo, _miNormal, _miSorter, _miTaskPane, _miStd, _miFmt, _miDraw, _miStatus, _miSnap, _miLeftPane, _miWindow;
        private ToolStripStatusLabel _lblSlide, _lblDesign, _lblLang;

        public PresentationForm()
        {
            _untitledName = "Präsentation" + (++_untitledCounter);
            Text = Product;
            Icon = IconFactory.GetIcon("app_present");
            Size = new Size(1100, 780);
            MinimumSize = new Size(640, 480);
            StartPosition = FormStartPosition.WindowsDefaultLocation;
            KeyPreview = true;
            _undo.Limit = _settings.UndoLevels;

            _editor = new SlideEditor { Dock = DockStyle.Fill, SnapToGrid = _settings.SnapToGrid, GridSize = Math.Max(1, _settings.GridSize) };
            _notes = new NotesPane { Dock = DockStyle.Fill };
            _leftPane = new LeftPane { Dock = DockStyle.Fill };
            _sorter = new SlideListView { Dock = DockStyle.Fill, GridMode = true, Visible = false };

            _splitNotes = new ThemedSplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, FixedPanel = FixedPanel.Panel2 };
            _splitNotes.Panel1.Controls.Add(_editor);
            _splitNotes.Panel2.Controls.Add(_notes);
            _splitLeft = new ThemedSplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, FixedPanel = FixedPanel.Panel1 };
            _splitLeft.Panel1.Controls.Add(_leftPane);
            _splitLeft.Panel2.Controls.Add(_splitNotes);
            _main = new Panel { Dock = DockStyle.Fill };
            _main.Controls.Add(_splitLeft);
            _main.Controls.Add(_sorter);

            _taskPane = new PresentationTaskPane { Dock = DockStyle.Right, Visible = _settings.ShowTaskPane };
            _taskPane.VisibleChanged += (s, e) => { if (_miTaskPane != null) _miTaskPane.Checked = _taskPane.Visible; };

            _menu = BuildMenu();
            _std = BuildStandardBar();
            _fmt = BuildFormatBar();
            _draw = BuildDrawingBar();
            _topBars = new ToolbarHost();
            _topBars.SetToolStrips(_std, _fmt);
            _bottomBars = new ToolbarHost { Dock = DockStyle.Bottom };
            _bottomBars.SetToolStrips(_draw);
            _std.Visible = _settings.ShowStandardBar;
            _fmt.Visible = _settings.ShowFormatBar;
            _draw.Visible = _settings.ShowDrawingBar;
            _bottomBars.Visible = _draw.Visible;
            _status = BuildStatusBar();
            _status.Visible = _settings.ShowStatusBar;

            Controls.Add(_main);
            Controls.Add(_taskPane);
            Controls.Add(_bottomBars);
            Controls.Add(_topBars);
            Controls.Add(_menu);
            Controls.Add(_status);
            MainMenuStrip = _menu;

            WireEvents();
            SetDocument(PresentationDocument.CreateNew(_settings.DefaultDesign), null);

            Shown += (s, e) =>
            {
                try
                {
                    _splitLeft.SplitterDistance = Math.Max(80, Math.Min(_splitLeft.Width - 200, _settings.LeftPaneWidth));
                    _splitNotes.SplitterDistance = Math.Max(100, _splitNotes.Height - Math.Max(30, _settings.NotesHeight) - _splitNotes.SplitterWidth);
                }
                catch { }
                _editor.Focus();
                UpdateUi();
            };
            FormClosing += OnFormClosing;
        }

        // =====================================================================
        // Eigenschaften
        // =====================================================================

        public string FilePath { get { return _path; } }

        public PresentationDocument Document { get { return _doc; } }

        /// <summary>Unveränderte, leere neue Präsentation (kann beim Öffnen wiederverwendet werden).</summary>
        public bool IsPristine
        {
            get
            {
                return _path == null && !_modified && _doc.Slides.Count == 1 &&
                       !_doc.Slides[0].Elements.Any(e => e is PictureElement || e.HasText || (e is ShapeElement && !((ShapeElement)e).IsPlaceholder));
            }
        }

        private string DocumentName { get { return _path != null ? Path.GetFileName(_path) : _untitledName; } }

        private Slide CurrentSlide { get { return _doc.Slides.Count > 0 ? _doc.Slides[Math.Max(0, Math.Min(_current, _doc.Slides.Count - 1))] : null; } }

        /// <summary>Markierte Folien (Foliensortierung bzw. Folienbereich).</summary>
        private IList<int> SelectedSlideIndices
        {
            get
            {
                if (_view == ViewMode.Sorter) return _sorter.SelectedIndices;
                if (_splitLeft.Panel1Collapsed) return new List<int> { _current };
                var sel = _leftPane.Slides.SelectedIndices;
                return sel.Contains(_current) ? sel : new List<int> { _current };
            }
        }

        public override void ApplyTheme(OfficeTheme theme)
        {
            _topBars.Invalidate();
            _bottomBars.Invalidate();
        }

        // =====================================================================
        // Ereignisse verdrahten
        // =====================================================================

        private void WireEvents()
        {
            _editor.ChangeStarting += desc => PushUndo(desc);
            _editor.ChangeAborted += (s, e) => _undo.DropLast();
            _editor.Changed += (s, e) => MarkModified(true);
            _editor.SelectionChanged += (s, e) => UpdateUi();
            _editor.TextSelectionChanged += (s, e) => UpdateFormatUi();
            _editor.ToolChanged += (s, e) => UpdateToolButtons();
            _editor.ZoomChanged += (s, e) => UpdateZoomBox();
            _editor.WheelSlide += (s, d) => ShowSlide(_current + d);
            _editor.FormatRequested += (s, e) => FormatShapeDialog();
            _editor.Enter += (s, e) => _focus = FocusArea.Editor;
            _editor.TextEditor.Enter += (s, e) => _focus = FocusArea.Editor;
            _editor.ContextMenuStrip = BuildEditorMenu();

            var list = _leftPane.Slides;
            list.CurrentChanged += (s, e) => ShowSlide(list.CurrentIndex, false);
            list.SelectionChanged += (s, e) => UpdateUi();
            list.MoveRequested += (idx, drop) => MoveSlides(idx, drop);
            list.DeleteRequested += (s, e) => DeleteSlides();
            list.NewSlideRequested += (s, e) => NewSlide();
            list.Enter += (s, e) => _focus = FocusArea.Slides;
            list.ContextMenuStrip = BuildSlideMenu();
            _leftPane.Outline.SlideClicked += (s, i) => ShowSlide(i);
            _leftPane.CloseRequested += (s, e) => ToggleLeftPane();

            _sorter.CurrentChanged += (s, e) => { _current = _sorter.CurrentIndex; UpdateStatus(); UpdateTaskPane(); };
            _sorter.SelectionChanged += (s, e) => UpdateUi();
            _sorter.MoveRequested += (idx, drop) => MoveSlides(idx, drop);
            _sorter.DeleteRequested += (s, e) => DeleteSlides();
            _sorter.ItemActivated += (s, e) => SetView(ViewMode.Normal);
            _sorter.Enter += (s, e) => _focus = FocusArea.Slides;
            _sorter.ContextMenuStrip = BuildSlideMenu();

            _notes.NotesEditStarted += (s, e) => { _focus = FocusArea.Notes; _notesUndoPushed = false; };
            _notes.NotesChanged += (s, e) =>
            {
                var slide = CurrentSlide;
                if (slide == null) return;
                if (!_notesUndoPushed) { PushUndo("Notizen"); _notesUndoPushed = true; }
                slide.Notes = _notes.NotesText;
                MarkModified(false);
            };

            _taskPane.LayoutChosen += l => ApplyLayoutToSelection(l);
            _taskPane.DesignChosen += (key, all) => ApplyDesign(key, all);
            _taskPane.BackgroundRequested += (s, e) => BackgroundDialog();
            _taskPane.TransitionChosen += k => SetTransition(sl => sl.Transition = k, "Folienübergang");
            _taskPane.SpeedChosen += sp => SetTransition(sl => sl.TransitionSpeed = sp, "Übergangsgeschwindigkeit");
            _taskPane.AdvanceChanged += (click, secs) => SetTransition(sl => { sl.AdvanceOnClick = click; sl.AdvanceAfter = secs; }, "Nächste Folie");
            _taskPane.ApplyTransitionToAll += (s, e) => ApplyTransitionToAll();
            _taskPane.PlayRequested += (s, e) => PlayTransitionPreview();
            _taskPane.ShowRequested += (s, e) => StartShow(_current);

            _outlineTimer.Tick += (s, e) => { _outlineTimer.Stop(); if (_leftPane.OutlineActive) _leftPane.Outline.RefreshContent(); };
            ThemeManager.ThemeChanged += OnThemeChanged;
            FormClosed += (s, e) => { ThemeManager.ThemeChanged -= OnThemeChanged; _outlineTimer.Dispose(); };
        }

        private void OnThemeChanged(object sender, EventArgs e)
        {
            _editor.ApplyTheme(ThemeManager.Current);
            _leftPane.Slides.Invalidate();
            _sorter.Invalidate();
        }

        // =====================================================================
        // Menüs
        // =====================================================================

        private MenuStrip BuildMenu()
        {
            var menu = new MenuStrip { RenderMode = ToolStripRenderMode.ManagerRenderMode };

            _miFile = MenuOf("&Datei",
                Item("&Neu...", "new", Keys.Control | Keys.N, (s, e) => PresentationAppContext.Current.NewDocument(null, false)),
                Item("Ö&ffnen...", "open", Keys.Control | Keys.O, (s, e) => OpenDialog()),
                Item("S&chließen", null, Keys.Control | Keys.W, (s, e) => Close()),
                Sep(),
                Item("&Speichern", "save", Keys.Control | Keys.S, (s, e) => Save()),
                Item("Speichern &unter...", "saveas", Keys.F12, (s, e) => SaveAs()),
                Item("Als &Grafiken exportieren...", "exportimages", Keys.None, (s, e) => ExportImagesDialog()),
                Sep(),
                Item("Seite ein&richten...", "pagesetup", Keys.None, (s, e) => PageSetup()),
                Item("Seitenan&sicht", "printpreview", Keys.None, (s, e) => PrintPreview()),
                Item("&Drucken...", "print", Keys.Control | Keys.P, (s, e) => PrintDialogShow()),
                Sep(),
                Item("&Eigenschaften...", "properties", Keys.None, (s, e) => PropertiesDialog()),
                new ToolStripSeparator { Tag = "recent-start" },
                new ToolStripSeparator { Tag = "recent-end" },
                Item("&Beenden", "exit", Keys.None, (s, e) => PresentationAppContext.Current.ExitAll()));
            _miFile.DropDownOpening += (s, e) => RebuildRecentMenu();

            _miUndo = Item("&Rückgängig", "undo", Keys.Control | Keys.Z, (s, e) => Undo());
            _miRedo = Item("&Wiederholen", "redo", Keys.Control | Keys.Y, (s, e) => Redo());
            var del = Item("&Löschen", "delete", Keys.None, (s, e) => DeleteCommand());
            del.ShortcutKeyDisplayString = "Entf";
            var edit = MenuOf("&Bearbeiten",
                _miUndo, _miRedo, Sep(),
                Item("&Ausschneiden", "cut", Keys.Control | Keys.X, (s, e) => Cut()),
                Item("&Kopieren", "copy", Keys.Control | Keys.C, (s, e) => Copy()),
                Item("&Einfügen", "paste", Keys.Control | Keys.V, (s, e) => Paste()),
                Sep(),
                Item("&Duplizieren", "duplicate", Keys.Control | Keys.D, (s, e) => Duplicate()),
                del,
                Item("Alles mar&kieren", null, Keys.Control | Keys.A, (s, e) => SelectAllCommand()),
                Sep(),
                Item("Folie l&öschen", "deleteslide", Keys.None, (s, e) => DeleteSlides()));
            edit.DropDownOpening += (s, e) => UpdateUndoUi();

            _miNormal = Item("&Normal", "normalview", Keys.None, (s, e) => SetView(ViewMode.Normal));
            _miSorter = Item("&Foliensortierung", "slidesorter", Keys.None, (s, e) => SetView(ViewMode.Sorter));
            _miTaskPane = Item("&Aufgabenbereich", null, Keys.Control | Keys.F1, (s, e) => _taskPane.Visible = !_taskPane.Visible);
            _miStd = Item("&Standard", (s, e) => ToggleBar(_std, v => _settings.ShowStandardBar = v));
            _miFmt = Item("&Format", (s, e) => ToggleBar(_fmt, v => _settings.ShowFormatBar = v));
            _miDraw = Item("&Zeichnen", (s, e) => { ToggleBar(_draw, v => _settings.ShowDrawingBar = v); _bottomBars.Visible = _draw.Visible; });
            _miStatus = Item("Status&leiste", (s, e) => { _status.Visible = !_status.Visible; _settings.ShowStatusBar = _status.Visible; _settings.Save(); });
            _miLeftPane = Item("Folien&bereich", (s, e) => ToggleLeftPane());
            _miSnap = Item("Am &Raster ausrichten", (s, e) => ToggleSnap());
            var view = MenuOf("&Ansicht",
                _miNormal, _miSorter,
                Item("&Bildschirmpräsentation", "slideshow", Keys.None, (s, e) => StartShow(0)),
                Sep(),
                _miTaskPane,
                MenuOf("&Symbolleisten", _miStd, _miFmt, _miDraw),
                _miLeftPane, _miStatus, _miSnap,
                Sep(),
                Item("&Zoom...", "zoom", Keys.None, (s, e) => ZoomDialogShow()));
            view.DropDownOpening += (s, e) =>
            {
                _miNormal.Checked = _view == ViewMode.Normal;
                _miSorter.Checked = _view == ViewMode.Sorter;
                _miTaskPane.Checked = _taskPane.Visible;
                _miStd.Checked = _std.Visible;
                _miFmt.Checked = _fmt.Visible;
                _miDraw.Checked = _draw.Visible;
                _miStatus.Checked = _status.Visible;
                _miLeftPane.Checked = !_splitLeft.Panel1Collapsed;
                _miSnap.Checked = _editor.SnapToGrid;
            };

            var insert = MenuOf("&Einfügen",
                Item("&Neue Folie...", "newslide", Keys.Control | Keys.M, (s, e) => NewSlide()),
                Item("Folie d&uplizieren", "duplicateslide", Keys.None, (s, e) => DuplicateSlides()),
                Sep(),
                Item("Folien&nummer", "slidenumber", Keys.None, (s, e) => _editor.InsertText((_current + 1).ToString(), "Foliennummer einfügen")),
                Item("&Datum und Uhrzeit...", "date", Keys.None, (s, e) => InsertDateTime()),
                Sep(),
                MenuOf("&Grafik",
                    Item("&Aus Datei...", "image", Keys.None, (s, e) => InsertPictureDialog()),
                    Item("Auto&Formen", "autoshapes", Keys.None, null)),
                Item("Te&xtfeld", "textbox", Keys.None, (s, e) => SetTool(EditorTool.TextBox)));
            var autoShapes = (ToolStripMenuItem)((ToolStripMenuItem)insert.DropDownItems[6]).DropDownItems[1];
            foreach (var mi in ShapeToolItems()) autoShapes.DropDownItems.Add(mi);

            var format = MenuOf("F&ormat",
                Item("&Zeichen...", "font", Keys.None, (s, e) => FontDialogShow()),
                MenuOf("&Ausrichtung",
                    Item("&Linksbündig", "alignleft", Keys.None, (s, e) => _editor.SetAlignment(TextAlign.Left)),
                    Item("&Zentriert", "aligncenter", Keys.None, (s, e) => _editor.SetAlignment(TextAlign.Center)),
                    Item("&Rechtsbündig", "alignright", Keys.None, (s, e) => _editor.SetAlignment(TextAlign.Right)),
                    Item("&Blocksatz", "justify", Keys.None, (s, e) => _editor.SetAlignment(TextAlign.Justify))),
                MenuOf("Aufzählungszeichen und &Nummerierung",
                    Item("&Aufzählungszeichen", "bullets", Keys.None, (s, e) => _editor.ToggleBullets(BulletStyle.Bullet)),
                    Item("&Nummerierung", "numbering", Keys.None, (s, e) => _editor.ToggleBullets(BulletStyle.Number))),
                Item("Schriftgrad ver&größern", "fontgrow", Keys.None, (s, e) => _editor.GrowFont(true)),
                Item("Schriftgrad ver&kleinern", "fontshrink", Keys.None, (s, e) => _editor.GrowFont(false)),
                Sep(),
                Item("Folien&design...", "design", Keys.None, (s, e) => ShowTaskPage(TaskPage.Design)),
                Item("Folien&layout...", "layout", Keys.None, (s, e) => ShowTaskPage(TaskPage.Layout)),
                Item("&Hintergrund...", "background", Keys.None, (s, e) => BackgroundDialog()),
                Sep(),
                Item("Auto&Form formatieren...", "shapeformat", Keys.None, (s, e) => FormatShapeDialog()));

            var tools = MenuOf("E&xtras",
                ThemeManager.CreateThemeMenu(),
                Sep(),
                Item("&Optionen...", "options", Keys.None, (s, e) => OptionsDialogShow()));

            var show = MenuOf("Bildschirm&präsentation",
                Item("&Bildschirmpräsentation vorführen", "slideshow", Keys.F5, (s, e) => StartShow(0)),
                Item("Ab &aktueller Folie", null, Keys.Shift | Keys.F5, (s, e) => StartShow(_current)),
                Sep(),
                Item("Folien&übergang...", "transition", Keys.None, (s, e) => ShowTaskPage(TaskPage.Transition)),
                Item("Mit schwarzer Folie &beenden", null, Keys.None, (s, e) => { _settings.EndWithBlackSlide = !_settings.EndWithBlackSlide; _settings.Save(); }));
            show.DropDownOpening += (s, e) => ((ToolStripMenuItem)show.DropDownItems[4]).Checked = _settings.EndWithBlackSlide;

            _miWindow = MenuOf("&Fenster", new ToolStripMenuItem("(leer)"));
            _miWindow.DropDownOpening += (s, e) => RebuildWindowMenu();

            var help = MenuOf("&?",
                Item("&Info über Bente Präsentation", "help", Keys.None, (s, e) => ShowAbout()));

            menu.Items.AddRange(new ToolStripItem[] { _miFile, edit, view, insert, format, tools, show, _miWindow, help });
            return menu;
        }

        private IEnumerable<ToolStripItem> ShapeToolItems()
        {
            yield return Item("&Rechteck", "shape_rect", Keys.None, (s, e) => SetTool(EditorTool.Rectangle));
            yield return Item("&Abgerundetes Rechteck", "shape_roundrect", Keys.None, (s, e) => SetTool(EditorTool.RoundedRectangle));
            yield return Item("&Ellipse", "shape_ellipse", Keys.None, (s, e) => SetTool(EditorTool.Ellipse));
            yield return Item("&Dreieck", "shape_triangle", Keys.None, (s, e) => SetTool(EditorTool.Triangle));
            yield return Item("&Blockpfeil", "shape_blockarrow", Keys.None, (s, e) => SetTool(EditorTool.BlockArrow));
            yield return Sep();
            yield return Item("&Linie", "shape_line", Keys.None, (s, e) => SetTool(EditorTool.Line));
            yield return Item("&Pfeil", "shape_arrow", Keys.None, (s, e) => SetTool(EditorTool.Arrow));
        }

        private void ShowAbout()
        {
            using (var dlg = new AboutDialog(Product, "app_present", "Präsentationsprogramm im Stil von Office 2003.\nUnterstützte Formate: Bente-Präsentation (BPX), PowerPoint (PPTX)."))
                dlg.ShowDialog(this);
        }

        private void ToggleBar(ToolStrip bar, Action<bool> save)
        {
            bar.Visible = !bar.Visible;
            save(bar.Visible);
            _settings.Save();
            _topBars.PerformLayout();
        }

        private void ToggleSnap()
        {
            _editor.SnapToGrid = !_editor.SnapToGrid;
            _settings.SnapToGrid = _editor.SnapToGrid;
            _settings.Save();
        }

        private void ToggleLeftPane()
        {
            _splitLeft.Panel1Collapsed = !_splitLeft.Panel1Collapsed;
        }

        private ContextMenuStrip BuildEditorMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Opening += (s, e) =>
            {
                menu.Items.Clear();
                bool hasSel = _editor.Selection.Count > 0 || _editor.IsEditingText;
                var cut = Item("&Ausschneiden", "cut", Keys.None, (s2, e2) => Cut()); cut.Enabled = hasSel;
                var copy = Item("&Kopieren", "copy", Keys.None, (s2, e2) => Copy()); copy.Enabled = hasSel;
                menu.Items.AddRange(new ToolStripItem[] { cut, copy, Item("&Einfügen", "paste", Keys.None, (s2, e2) => Paste()) });
                if (_editor.IsEditingText || _editor.Selection.OfType<ShapeElement>().Any(x => x.CanHoldText))
                {
                    menu.Items.Add(new ToolStripSeparator());
                    menu.Items.Add(Item("&Zeichen...", "font", Keys.None, (s2, e2) => FontDialogShow()));
                    menu.Items.Add(Item("Aufzählungszeichen", "bullets", Keys.None, (s2, e2) => _editor.ToggleBullets(BulletStyle.Bullet)));
                }
                if (!_editor.IsEditingText && _editor.Selection.Count > 0)
                {
                    menu.Items.Add(new ToolStripSeparator());
                    menu.Items.Add(MenuOf("&Reihenfolge",
                        Item("In den &Vordergrund", "bringfront", Keys.None, (s2, e2) => _editor.ChangeZOrder(SlideEditor.ZOrder.Front)),
                        Item("In den &Hintergrund", "sendback", Keys.None, (s2, e2) => _editor.ChangeZOrder(SlideEditor.ZOrder.Back)),
                        Item("Eine Ebene nach &vorne", "bringforward", Keys.None, (s2, e2) => _editor.ChangeZOrder(SlideEditor.ZOrder.Forward)),
                        Item("Eine Ebene nach &hinten", "sendbackward", Keys.None, (s2, e2) => _editor.ChangeZOrder(SlideEditor.ZOrder.Backward))));
                    menu.Items.Add(Item("&Duplizieren", "duplicate", Keys.None, (s2, e2) => Duplicate()));
                    menu.Items.Add(Item("&Löschen", "delete", Keys.None, (s2, e2) => _editor.DeleteSelection()));
                    menu.Items.Add(new ToolStripSeparator());
                    menu.Items.Add(Item("AutoForm &formatieren...", "shapeformat", Keys.None, (s2, e2) => FormatShapeDialog()));
                }
                else if (!_editor.IsEditingText)
                {
                    menu.Items.Add(new ToolStripSeparator());
                    menu.Items.Add(Item("Folien&design...", "design", Keys.None, (s2, e2) => ShowTaskPage(TaskPage.Design)));
                    menu.Items.Add(Item("Folien&layout...", "layout", Keys.None, (s2, e2) => ShowTaskPage(TaskPage.Layout)));
                    menu.Items.Add(Item("&Hintergrund...", "background", Keys.None, (s2, e2) => BackgroundDialog()));
                    menu.Items.Add(Item("Folien&übergang...", "transition", Keys.None, (s2, e2) => ShowTaskPage(TaskPage.Transition)));
                }
                e.Cancel = false;
            };
            return menu;
        }

        private ContextMenuStrip BuildSlideMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Items.AddRange(new ToolStripItem[]
            {
                Item("&Ausschneiden", "cut", Keys.None, (s, e) => { _focus = FocusArea.Slides; Cut(); }),
                Item("&Kopieren", "copy", Keys.None, (s, e) => { _focus = FocusArea.Slides; Copy(); }),
                Item("&Einfügen", "paste", Keys.None, (s, e) => { _focus = FocusArea.Slides; Paste(); }),
                Sep(),
                Item("&Neue Folie", "newslide", Keys.None, (s, e) => NewSlide()),
                Item("Folie d&uplizieren", "duplicateslide", Keys.None, (s, e) => DuplicateSlides()),
                Item("Folie &löschen", "deleteslide", Keys.None, (s, e) => DeleteSlides()),
                Sep(),
                Item("Folien&design...", "design", Keys.None, (s, e) => ShowTaskPage(TaskPage.Design)),
                Item("Folien&layout...", "layout", Keys.None, (s, e) => ShowTaskPage(TaskPage.Layout)),
                Item("&Hintergrund...", "background", Keys.None, (s, e) => BackgroundDialog()),
                Item("Folien&übergang...", "transition", Keys.None, (s, e) => ShowTaskPage(TaskPage.Transition))
            });
            return menu;
        }

        // =====================================================================
        // Symbolleisten
        // =====================================================================

        private ToolStrip BuildStandardBar()
        {
            _bUndo = Button("Rückgängig", "undo", (s, e) => Undo());
            _bRedo = Button("Wiederholen", "redo", (s, e) => Redo());
            _bCut = Button("Ausschneiden", "cut", (s, e) => Cut());
            _bCopy = Button("Kopieren", "copy", (s, e) => Copy());
            _zoomBox = new ToolStripComboBox { AutoSize = false, Width = 86, ToolTipText = "Zoom", FlatStyle = FlatStyle.Standard };
            _zoomBox.Items.AddRange(new object[] { "400%", "200%", "150%", "100%", "75%", "66%", "50%", "33%", "25%", "Anpassen" });
            _zoomBox.SelectedIndexChanged += (s, e) => { if (!_updatingUi) ApplyZoomText(_zoomBox.Text); };
            _zoomBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { ApplyZoomText(_zoomBox.Text); e.SuppressKeyPress = true; } };
            return CreateToolStrip(
                Button("Neue Präsentation", "new", (s, e) => PresentationAppContext.Current.NewDocument(null, false)),
                Button("Öffnen", "open", (s, e) => OpenDialog()),
                Button("Speichern", "save", (s, e) => Save()),
                new ToolStripSeparator(),
                Button("Drucken", "print", (s, e) => PrintDirect()),
                Button("Seitenansicht", "printpreview", (s, e) => PrintPreview()),
                new ToolStripSeparator(),
                _bCut, _bCopy,
                Button("Einfügen", "paste", (s, e) => Paste()),
                new ToolStripSeparator(),
                _bUndo, _bRedo,
                new ToolStripSeparator(),
                Button("Grafik einfügen", "image", (s, e) => InsertPictureDialog()),
                Button("Neue Folie (Strg+M)", "newslide", (s, e) => NewSlide()),
                new ToolStripSeparator(),
                Button("Normalansicht", "normalview", (s, e) => SetView(ViewMode.Normal)),
                Button("Foliensortierung", "slidesorter", (s, e) => SetView(ViewMode.Sorter)),
                Button("Bildschirmpräsentation ab aktueller Folie (Umschalt+F5)", "slideshow", (s, e) => StartShow(_current)),
                new ToolStripSeparator(),
                _zoomBox,
                new ToolStripSeparator(),
                Button("Info über Bente Präsentation", "help", (s, e) => ShowAbout()));
        }

        private ToolStrip BuildFormatBar()
        {
            _fontBox = new ToolStripComboBox { AutoSize = false, Width = 150, ToolTipText = "Schriftart", FlatStyle = FlatStyle.Standard, MaxDropDownItems = 20 };
            foreach (var f in FontFamily.Families) _fontBox.Items.Add(f.Name);
            _fontBox.SelectedIndexChanged += (s, e) => { if (!_updatingUi && !_fontBox.ComboBox.DroppedDown) ApplyFontName(); };
            _fontBox.DropDownClosed += (s, e) => { if (!_updatingUi) ApplyFontName(); };
            _fontBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { ApplyFontName(); e.SuppressKeyPress = true; } };

            _sizeBox = new ToolStripComboBox { AutoSize = false, Width = 46, ToolTipText = "Schriftgrad", FlatStyle = FlatStyle.Standard };
            foreach (var v in SlideEditor.FontSteps) _sizeBox.Items.Add(v.ToString("0.#", CultureInfo.GetCultureInfo("de-DE")));
            _sizeBox.SelectedIndexChanged += (s, e) => { if (!_updatingUi) ApplyFontSize(); };
            _sizeBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { ApplyFontSize(); e.SuppressKeyPress = true; } };

            _bBold = Button("Fett (Strg+Umschalt+F)", "bold", (s, e) => _editor.ToggleStyle(FontStyle.Bold));
            _bItalic = Button("Kursiv (Strg+Umschalt+K)", "italic", (s, e) => _editor.ToggleStyle(FontStyle.Italic));
            _bUnderline = Button("Unterstrichen (Strg+Umschalt+U)", "underline", (s, e) => _editor.ToggleStyle(FontStyle.Underline));
            _bLeft = Button("Linksbündig (Strg+L)", "alignleft", (s, e) => _editor.SetAlignment(TextAlign.Left));
            _bCenter = Button("Zentriert (Strg+E)", "aligncenter", (s, e) => _editor.SetAlignment(TextAlign.Center));
            _bRight = Button("Rechtsbündig (Strg+R)", "alignright", (s, e) => _editor.SetAlignment(TextAlign.Right));
            _bNumbers = Button("Nummerierung", "numbering", (s, e) => _editor.ToggleBullets(BulletStyle.Number));
            _bBullets = Button("Aufzählungszeichen", "bullets", (s, e) => _editor.ToggleBullets(BulletStyle.Bullet));
            _fontColor = new ToolStripColorButton("fontcolor", Color.Red, "Automatisch") { ToolTipText = "Schriftfarbe" };
            _fontColor.ColorSelected += (s, e) => ApplyFontColor(_fontColor.SelectedColor);

            return CreateToolStrip(
                _fontBox, _sizeBox,
                new ToolStripSeparator(),
                _bBold, _bItalic, _bUnderline,
                new ToolStripSeparator(),
                _bLeft, _bCenter, _bRight,
                new ToolStripSeparator(),
                _bNumbers, _bBullets,
                Button("Schriftgrad vergrößern", "fontgrow", (s, e) => _editor.GrowFont(true)),
                Button("Schriftgrad verkleinern", "fontshrink", (s, e) => _editor.GrowFont(false)),
                Button("Höher stufen (Umschalt+Tab)", "outdent", (s, e) => _editor.ChangeLevel(-1)),
                Button("Tiefer stufen (Tab)", "indent", (s, e) => _editor.ChangeLevel(1)),
                new ToolStripSeparator(),
                _fontColor,
                new ToolStripSeparator(),
                Button("Entwurf", "design", (s, e) => ShowTaskPage(TaskPage.Design), true),
                Button("Neue Folie", "newslide", (s, e) => NewSlide(), true));
        }

        private ToolStrip BuildDrawingBar()
        {
            var drawMenu = new ToolStripDropDownButton("Zeichnen") { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Zeichnen" };
            drawMenu.DropDownItems.AddRange(new ToolStripItem[]
            {
                MenuOf("&Reihenfolge",
                    Item("In den &Vordergrund", "bringfront", Keys.None, (s, e) => _editor.ChangeZOrder(SlideEditor.ZOrder.Front)),
                    Item("In den &Hintergrund", "sendback", Keys.None, (s, e) => _editor.ChangeZOrder(SlideEditor.ZOrder.Back)),
                    Item("Eine Ebene nach &vorne", "bringforward", Keys.None, (s, e) => _editor.ChangeZOrder(SlideEditor.ZOrder.Forward)),
                    Item("Eine Ebene nach &hinten", "sendbackward", Keys.None, (s, e) => _editor.ChangeZOrder(SlideEditor.ZOrder.Backward))),
                MenuOf("&Ausrichten oder verteilen",
                    Item("&Linksbündig", "alignleft", Keys.None, (s, e) => _editor.AlignSelection(SlideEditor.AlignMode.Left)),
                    Item("&Zentriert", "aligncenter", Keys.None, (s, e) => _editor.AlignSelection(SlideEditor.AlignMode.Center)),
                    Item("&Rechtsbündig", "alignright", Keys.None, (s, e) => _editor.AlignSelection(SlideEditor.AlignMode.Right)),
                    Sep(),
                    Item("&Oben ausrichten", null, Keys.None, (s, e) => _editor.AlignSelection(SlideEditor.AlignMode.Top)),
                    Item("&Mittig ausrichten", null, Keys.None, (s, e) => _editor.AlignSelection(SlideEditor.AlignMode.Middle)),
                    Item("&Unten ausrichten", null, Keys.None, (s, e) => _editor.AlignSelection(SlideEditor.AlignMode.Bottom))),
                Item("Am &Raster ausrichten", null, Keys.None, (s, e) => ToggleSnap()),
                Sep(),
                Item("AutoForm &formatieren...", "shapeformat", Keys.None, (s, e) => FormatShapeDialog())
            });

            _bSelect = Button("Objekte markieren", "pointer", (s, e) => SetTool(EditorTool.Select));
            var auto = new ToolStripDropDownButton("AutoFormen") { DisplayStyle = ToolStripItemDisplayStyle.ImageAndText, Image = IconFactory.Get("autoshapes"), ToolTipText = "AutoFormen" };
            foreach (var mi in ShapeToolItems()) auto.DropDownItems.Add(mi);
            _bLine = Button("Linie", "shape_line", (s, e) => SetTool(EditorTool.Line));
            _bArrow = Button("Pfeil", "shape_arrow", (s, e) => SetTool(EditorTool.Arrow));
            _bRect = Button("Rechteck", "shape_rect", (s, e) => SetTool(EditorTool.Rectangle));
            _bEllipse = Button("Ellipse", "shape_ellipse", (s, e) => SetTool(EditorTool.Ellipse));
            _bTextBox = Button("Textfeld", "textbox", (s, e) => SetTool(EditorTool.TextBox));

            _fillColor = new ToolStripColorButton("fillcolor", Color.FromArgb(153, 204, 255), "Keine Füllung") { ToolTipText = "Füllfarbe" };
            _fillColor.ColorSelected += (s, e) => _editor.ModifySelection("Füllfarbe", el => { var sh = el as ShapeElement; if (sh != null && !sh.IsLine) sh.FillColor = _fillColor.SelectedColor; });
            _lineColor = new ToolStripColorButton("linecolor", Color.Black, "Keine Linie") { ToolTipText = "Linienfarbe" };
            _lineColor.ColorSelected += (s, e) => _editor.ModifySelection("Linienfarbe", el =>
            {
                var sh = el as ShapeElement; if (sh != null) sh.LineColor = _lineColor.SelectedColor;
                var pic = el as PictureElement; if (pic != null) pic.LineColor = _lineColor.SelectedColor;
            });
            var drawFontColor = new ToolStripColorButton("fontcolor", Color.Red, "Automatisch") { ToolTipText = "Schriftfarbe" };
            drawFontColor.ColorSelected += (s, e) => ApplyFontColor(drawFontColor.SelectedColor);

            var lineStyle = new ToolStripDropDownButton { Image = IconFactory.Get("linewidth"), DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = "Linienart" };
            foreach (var w in new[] { 0.25f, 0.5f, 0.75f, 1f, 1.5f, 2.25f, 3f, 4.5f, 6f })
            {
                float width = w;
                var bmp = new Bitmap(60, 12);
                using (var g = Graphics.FromImage(bmp))
                using (var p = new Pen(Color.Black, Math.Max(1f, w * 96f / 72f)))
                    g.DrawLine(p, 2, 6, 58, 6);
                var mi = new ToolStripMenuItem(w.ToString("0.##", CultureInfo.GetCultureInfo("de-DE")) + " pt", bmp, (s, e) => _editor.ModifySelection("Linienstärke", el =>
                {
                    var sh = el as ShapeElement; if (sh != null) { sh.LineWidth = width; if (sh.LineColor.IsEmpty) sh.LineColor = Color.Black; }
                    var pic = el as PictureElement; if (pic != null) { pic.LineWidth = width; if (pic.LineColor.IsEmpty) pic.LineColor = Color.Black; }
                })) { ImageScaling = ToolStripItemImageScaling.None };
                lineStyle.DropDownItems.Add(mi);
            }

            return CreateToolStrip(
                drawMenu,
                new ToolStripSeparator(),
                _bSelect,
                new ToolStripSeparator(),
                auto, _bLine, _bArrow, _bRect, _bEllipse,
                new ToolStripSeparator(),
                _bTextBox,
                Button("Grafik aus Datei einfügen", "image", (s, e) => InsertPictureDialog()),
                new ToolStripSeparator(),
                _fillColor, _lineColor, drawFontColor,
                new ToolStripSeparator(),
                lineStyle);
        }

        private StatusStrip BuildStatusBar()
        {
            var st = new StatusStrip { RenderMode = ToolStripRenderMode.ManagerRenderMode, SizingGrip = true };
            Func<string, int, ToolStripStatusLabel> L = (text, w) => new ToolStripStatusLabel(text)
            {
                AutoSize = w <= 0,
                Width = Math.Max(0, w),
                TextAlign = ContentAlignment.MiddleLeft,
                BorderSides = ToolStripStatusLabelBorderSides.Right,
                BorderStyle = Border3DStyle.Etched
            };
            _lblSlide = L("Folie 1 von 1", 120);
            _lblDesign = L("Standarddesign", 170);
            _lblDesign.DoubleClickEnabled = true;
            _lblDesign.DoubleClick += (s, e) => ShowTaskPage(TaskPage.Design);
            _lblLang = L("Deutsch (Deutschland)", 0);
            var spring = new ToolStripStatusLabel("") { Spring = true };
            st.Items.AddRange(new ToolStripItem[] { _lblSlide, _lblDesign, _lblLang, spring });
            return st;
        }

        // =====================================================================
        // Zustand der Oberfläche
        // =====================================================================

        private void UpdateTitle()
        {
            Text = DocumentName + " - " + Product;
        }

        private void UpdateUi()
        {
            UpdateUndoUi();
            UpdateFormatUi();
            UpdateToolButtons();
            UpdateStatus();
        }

        private void UpdateUndoUi()
        {
            bool canUndo = _undo.CanUndo || (_editor.IsEditingText && _editor.TextEditor.CanUndo);
            _bUndo.Enabled = _miUndo.Enabled = canUndo;
            _bRedo.Enabled = _miRedo.Enabled = _undo.CanRedo;
            _miUndo.Text = _undo.UndoDescription != null && !_editor.IsEditingText ? "&Rückgängig: " + _undo.UndoDescription : "&Rückgängig";
            _miRedo.Text = _undo.RedoDescription != null ? "&Wiederholen: " + _undo.RedoDescription : "&Wiederholen";
            bool sel = _editor.Selection.Count > 0 || _view == ViewMode.Sorter || _focus == FocusArea.Slides;
            _bCut.Enabled = _bCopy.Enabled = sel || _editor.IsEditingText;
        }

        private void UpdateFormatUi()
        {
            _updatingUi = true;
            try
            {
                var f = _view == ViewMode.Normal ? _editor.CurrentFormat() : null;
                bool has = f != null;
                foreach (var b in new ToolStripItem[] { _bBold, _bItalic, _bUnderline, _bLeft, _bCenter, _bRight, _bBullets, _bNumbers }) b.Enabled = has;
                _bBold.Checked = has && f.Bold;
                _bItalic.Checked = has && f.Italic;
                _bUnderline.Checked = has && f.Underline;
                _bLeft.Checked = has && f.Align == TextAlign.Left;
                _bCenter.Checked = has && f.Align == TextAlign.Center;
                _bRight.Checked = has && f.Align == TextAlign.Right;
                _bBullets.Checked = has && f.Bullet == BulletStyle.Bullet;
                _bNumbers.Checked = has && f.Bullet == BulletStyle.Number;
                if (!_fontBox.Focused) _fontBox.Text = has ? f.Font ?? "" : "";
                if (!_sizeBox.Focused) _sizeBox.Text = has && f.Size > 0 ? f.Size.ToString("0.#", CultureInfo.GetCultureInfo("de-DE")) : "";
            }
            finally { _updatingUi = false; }
        }

        private void UpdateToolButtons()
        {
            var t = _editor.Tool;
            _bSelect.Checked = t == EditorTool.Select;
            _bLine.Checked = t == EditorTool.Line;
            _bArrow.Checked = t == EditorTool.Arrow;
            _bRect.Checked = t == EditorTool.Rectangle;
            _bEllipse.Checked = t == EditorTool.Ellipse;
            _bTextBox.Checked = t == EditorTool.TextBox;
        }

        private void UpdateStatus()
        {
            var slide = CurrentSlide;
            if (_view == ViewMode.Sorter) _lblSlide.Text = "Foliensortierung";
            else _lblSlide.Text = "Folie " + (_current + 1) + " von " + _doc.Slides.Count;
            _lblDesign.Text = slide != null ? slide.Design.Name : "";
        }

        private void UpdateZoomBox()
        {
            _updatingUi = true;
            try { _zoomBox.Text = _editor.ZoomFit ? "Anpassen" : (int)Math.Round(_editor.Zoom * 100) + "%"; }
            finally { _updatingUi = false; }
        }

        private void UpdateTaskPane()
        {
            var s = CurrentSlide;
            if (s != null) _taskPane.UpdateState(s);
        }

        private void ShowTaskPage(TaskPage page)
        {
            _taskPane.Page = page;
            _taskPane.Visible = true;
            UpdateTaskPane();
        }

        private void RebuildRecentMenu()
        {
            var items = _miFile.DropDownItems;
            int start = -1, end = -1;
            for (int i = 0; i < items.Count; i++)
            {
                if ("recent-start".Equals(items[i].Tag)) start = i;
                if ("recent-end".Equals(items[i].Tag)) end = i;
            }
            if (start < 0 || end < 0) return;
            for (int i = end - 1; i > start; i--) items.RemoveAt(i);
            var recent = _settings.Recent.Items.Take(_settings.RecentCount).ToList();
            for (int i = 0; i < recent.Count; i++)
            {
                var path = recent[i];
                var mi = new ToolStripMenuItem("&" + (i + 1) + " " + ShortenPath(path));
                mi.Click += (s, e) => OpenFile(path);
                items.Insert(start + 1 + i, mi);
            }
            foreach (ToolStripItem it in items)
                if ("recent-end".Equals(it.Tag)) it.Visible = recent.Count > 0;
        }

        private static string ShortenPath(string path)
        {
            if (path.Length <= 50) return path;
            return Path.GetPathRoot(path) + "...\\" + Path.GetFileName(path);
        }

        private void RebuildWindowMenu()
        {
            _miWindow.DropDownItems.Clear();
            var forms = PresentationAppContext.Current.Forms;
            for (int i = 0; i < forms.Count; i++)
            {
                var f = forms[i];
                var mi = new ToolStripMenuItem("&" + (i + 1) + " " + f.DocumentName) { Checked = f == this };
                mi.Click += (s, e) => { if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal; f.Activate(); };
                _miWindow.DropDownItems.Add(mi);
            }
        }

        // =====================================================================
        // Tastatur
        // =====================================================================

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            bool editorArea = _view == ViewMode.Normal && (_editor.ContainsFocus || _editor.Focused);
            if (editorArea)
            {
                switch (keyData)
                {
                    case Keys.Control | Keys.Shift | Keys.F:
                    case Keys.Control | Keys.B:
                        _editor.ToggleStyle(FontStyle.Bold); return true;
                    case Keys.Control | Keys.Shift | Keys.K:
                    case Keys.Control | Keys.I:
                        _editor.ToggleStyle(FontStyle.Italic); return true;
                    case Keys.Control | Keys.Shift | Keys.U:
                    case Keys.Control | Keys.U:
                        _editor.ToggleStyle(FontStyle.Underline); return true;
                    case Keys.Control | Keys.L: _editor.SetAlignment(TextAlign.Left); return true;
                    case Keys.Control | Keys.E: _editor.SetAlignment(TextAlign.Center); return true;
                    case Keys.Control | Keys.R: _editor.SetAlignment(TextAlign.Right); return true;
                    case Keys.Control | Keys.J: _editor.SetAlignment(TextAlign.Justify); return true;
                }
            }
            if (keyData == (Keys.Control | Keys.Shift | Keys.D) && editorArea) { Duplicate(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
