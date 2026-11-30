using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Printing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Common.Controls;
using BenteOffice.Common.Icons;
using BenteOffice.Common.Theming;
using BenteOffice.Common.Spelling;
using BenteOffice.Text.Dialogs;
using BenteOffice.Text.Spelling;

namespace BenteOffice.Text
{
    /// <summary>Dokumentfenster von Bente Text.</summary>
    public class DocumentForm : OfficeForm
    {
        private const string Product = "Bente Text";
        private static int _untitledCounter;

        private readonly TextSettings _settings = TextSettings.Instance;
        private readonly PageView _view;
        private readonly RichTextBoxEx _rtb;
        private readonly Ruler _ruler;
        private readonly TaskPane _taskPane;
        private readonly MenuStrip _menu;
        private readonly ToolbarHost _toolPanel;
        private readonly ToolStrip _std, _fmt;
        private readonly StatusStrip _status;
        private readonly PrintDocument _printDoc = new PrintDocument();
        private readonly Timer _statusTimer = new Timer { Interval = 400 };

        private string _path;
        private string _untitledName;
        private bool _overtype;
        private bool _updatingUi;
        private int _printPos;
        private FindReplaceDialog _find;

        // Steuerelemente, deren Zustand der Markierung folgt
        private ToolStripComboBox _fontBox, _sizeBox, _zoomBox;
        private ToolStripButton _bBold, _bItalic, _bUnderline, _bLeft, _bCenter, _bRight, _bJustify, _bBullets, _bNumbers;
        private ToolStripButton _bUndo, _bRedo, _bCut, _bCopy;
        private ToolStripColorButton _fontColor, _highlight;
        private ToolStripMenuItem _miUndo, _miRedo, _miCut, _miCopy, _miRuler, _miStd, _miFmt, _miTaskPane, _miStatus, _miFile;
        private ToolStripStatusLabel _lblPage, _lblSection, _lblPages, _lblLine, _lblCol, _lblOvr, _lblWords, _lblLang, _lblSpell;
        private SpellingController _spelling;
        private ToolStripMenuItem _miSpellAsYouType, _miLanguage;

        public DocumentForm(bool showTaskPane)
        {
            Text = Product;
            Icon = IconFactory.GetIcon("app_text");
            Size = new Size(1000, 760);
            StartPosition = FormStartPosition.WindowsDefaultLocation;
            KeyPreview = true;
            _untitledName = "Dokument" + (++_untitledCounter);

            _view = new PageView { Dock = DockStyle.Fill };
            _rtb = _view.Editor;
            _rtb.Font = CreateDefaultFont();
            _rtb.DetectUrls = _settings.DetectUrls;
            SpellChecker.IgnoreUppercase = _settings.SpellIgnoreUppercase;
            SpellChecker.IgnoreWordsWithDigits = _settings.SpellIgnoreDigits;
            _spelling = new SpellingController(_rtb) { CheckAsYouType = _settings.SpellAsYouType };
            _spelling.ErrorsChanged += (s, e) => UpdateSpellStatus();
            FormClosed += (s, e) => _spelling.Dispose();
            _rtb.ContextMenuStrip = BuildEditorMenu();
            _ruler = new Ruler(_view) { Visible = _settings.ShowRuler };

            var docArea = new Panel { Dock = DockStyle.Fill };
            docArea.Controls.Add(_view);
            docArea.Controls.Add(_ruler);

            _taskPane = new TaskPane { Dock = DockStyle.Right, Title = "Erste Schritte", Visible = showTaskPane };
            _taskPane.VisibleChanged += (s, e) => { if (_miTaskPane != null) _miTaskPane.Checked = _taskPane.Visible; };

            _menu = BuildMenu();
            _std = BuildStandardBar();
            _fmt = BuildFormatBar();
            _toolPanel = new ToolbarHost();
            _toolPanel.AddToolStrip(_std);
            _toolPanel.AddToolStrip(_fmt);
            _std.Visible = _settings.ShowStandardBar;
            _fmt.Visible = _settings.ShowFormatBar;
            _status = BuildStatusBar();
            _status.Visible = _settings.ShowStatusBar;

            Controls.Add(docArea);
            Controls.Add(_taskPane);
            Controls.Add(_toolPanel);
            Controls.Add(_menu);
            Controls.Add(_status);
            MainMenuStrip = _menu;

            _printDoc.BeginPrint += (s, e) => _printPos = 0;
            _printDoc.PrintPage += PrintPage;
            _printDoc.EndPrint += (s, e) => _rtb.FormatRangeDone();

            _rtb.SelectionChanged += (s, e) => { UpdateUi(); _statusTimer.Stop(); _statusTimer.Start(); };
            _rtb.TextChanged += (s, e) => { _statusTimer.Stop(); _statusTimer.Start(); };
            _rtb.KeyDown += EditorKeyDown;
            _rtb.LinkClicked += (s, e) => OpenLink(e.LinkText);
            _rtb.ModifiedChanged += (s, e) => UpdateTitle();
            _statusTimer.Tick += (s, e) => { _statusTimer.Stop(); UpdateStatus(); };
            _view.ZoomChanged += (s, e) => UpdateZoomBox();

            BuildTaskPane();
            UpdateTitle();
            SetSpellLanguage(SpellChecker.FindLanguage(_settings.SpellLanguage), false);
            Shown += (s, e) =>
            {
                _view.Zoom = Math.Max(10, _settings.Zoom) / 100f;
                UpdateZoomBox();
                _rtb.Focus();
                UpdateUi();
                UpdateStatus();
            };
            FormClosing += OnFormClosing;
        }

        // =====================================================================
        // Eigenschaften
        // =====================================================================

        public string FilePath { get { return _path; } }

        /// <summary>Leeres, unverändertes und unbenanntes Dokument (kann beim Öffnen wiederverwendet werden).</summary>
        public bool IsPristine { get { return _path == null && !_rtb.Modified && _rtb.TextLength == 0; } }

        private string DocumentName { get { return _path != null ? Path.GetFileName(_path) : _untitledName; } }

        private Font CreateDefaultFont()
        {
            try { return new Font(_settings.DefaultFont, _settings.DefaultSize); }
            catch { return new Font("Times New Roman", 12f); }
        }

        public override void ApplyTheme(OfficeTheme theme)
        {
            _view.ApplyTheme(theme);
            _ruler.Invalidate();
            _toolPanel.Invalidate();
        }

        // =====================================================================
        // Menüs und Symbolleisten
        // =====================================================================

        private MenuStrip BuildMenu()
        {
            var menu = new MenuStrip { RenderMode = ToolStripRenderMode.ManagerRenderMode };

            _miFile = MenuOf("&Datei",
                Item("&Neu...", "new", Keys.Control | Keys.N, (s, e) => TextAppContext.Current.NewDocument(null, false)),
                Item("Ö&ffnen...", "open", Keys.Control | Keys.O, (s, e) => OpenDialog()),
                Item("S&chließen", null, Keys.Control | Keys.W, (s, e) => Close()),
                Sep(),
                Item("&Speichern", "save", Keys.Control | Keys.S, (s, e) => Save()),
                Item("Speichern &unter...", "saveas", Keys.F12, (s, e) => SaveAs()),
                Sep(),
                Item("Seite ein&richten...", "pagesetup", Keys.None, (s, e) => PageSetup()),
                Item("Seitenan&sicht", "printpreview", Keys.Control | Keys.F2, (s, e) => PrintPreview()),
                Item("&Drucken...", "print", Keys.Control | Keys.P, (s, e) => Print()),
                new ToolStripSeparator { Tag = "recent-start" },
                new ToolStripSeparator { Tag = "recent-end" },
                Item("&Beenden", "exit", Keys.None, (s, e) => TextAppContext.Current.ExitAll()));
            _miFile.DropDownOpening += (s, e) => RebuildRecentMenu();

            _miUndo = Item("&Rückgängig", "undo", Keys.Control | Keys.Z, (s, e) => { if (_rtb.CanUndo) _rtb.Undo(); });
            _miRedo = Item("&Wiederholen", "redo", Keys.Control | Keys.Y, (s, e) => { if (_rtb.CanRedo) _rtb.Redo(); });
            _miCut = Item("&Ausschneiden", "cut", Keys.Control | Keys.X, (s, e) => _rtb.Cut());
            _miCopy = Item("&Kopieren", "copy", Keys.Control | Keys.C, (s, e) => _rtb.Copy());
            var edit = MenuOf("&Bearbeiten",
                _miUndo, _miRedo, Sep(),
                _miCut, _miCopy,
                Item("&Einfügen", "paste", Keys.Control | Keys.V, (s, e) => _rtb.Paste()),
                Item("Unformatierten Text ein&fügen", null, Keys.Control | Keys.Shift | Keys.V, (s, e) => PastePlain()),
                Item("&Löschen", "delete", Keys.None, (s, e) => { if (_rtb.SelectionLength > 0) _rtb.SelectedText = ""; }),
                Item("Alles mar&kieren", null, Keys.Control | Keys.A, (s, e) => _rtb.SelectAll()),
                Sep(),
                Item("&Suchen...", "find", Keys.Control | Keys.F, (s, e) => ShowFind(0)),
                Item("Erse&tzen...", "replace", Keys.Control | Keys.H, (s, e) => ShowFind(1)),
                Item("&Gehe zu...", null, Keys.Control | Keys.G, (s, e) => ShowFind(2)));
            edit.DropDownOpening += (s, e) => UpdateUi();

            _miRuler = Item("&Lineal", (s, e) => { _ruler.Visible = !_ruler.Visible; _settings.ShowRuler = _ruler.Visible; _settings.Save(); });
            _miStd = Item("&Standard", (s, e) => { _std.Visible = !_std.Visible; _settings.ShowStandardBar = _std.Visible; _settings.Save(); });
            _miFmt = Item("&Format", (s, e) => { _fmt.Visible = !_fmt.Visible; _settings.ShowFormatBar = _fmt.Visible; _settings.Save(); });
            _miTaskPane = Item("&Aufgabenbereich", null, Keys.Control | Keys.F1, (s, e) => { _taskPane.Visible = !_taskPane.Visible; });
            _miStatus = Item("Status&leiste", (s, e) => { _status.Visible = !_status.Visible; _settings.ShowStatusBar = _status.Visible; _settings.Save(); });
            var view = MenuOf("&Ansicht",
                _miTaskPane,
                MenuOf("&Symbolleisten", _miStd, _miFmt),
                _miRuler, _miStatus,
                Sep(),
                Item("&Zoom...", "zoom", Keys.None, (s, e) => ZoomDialog()));
            view.DropDownOpening += (s, e) =>
            {
                _miRuler.Checked = _ruler.Visible;
                _miStd.Checked = _std.Visible;
                _miFmt.Checked = _fmt.Visible;
                _miTaskPane.Checked = _taskPane.Visible;
                _miStatus.Checked = _status.Visible;
            };

            var insert = MenuOf("&Einfügen",
                Item("Manueller &Seitenumbruch", "pagebreak", Keys.Control | Keys.Enter, (s, e) => InsertPageBreak()),
                Item("&Datum und Uhrzeit...", "date", Keys.None, (s, e) => InsertDateTime()),
                Item("S&ymbol...", null, Keys.None, (s, e) => InsertSymbol()),
                Sep(),
                MenuOf("&Grafik", Item("&Aus Datei...", "image", Keys.None, (s, e) => InsertImage())),
                Item("&Tabelle...", "table", Keys.None, (s, e) => InsertTable()),
                Item("&Hyperlink...", "link", Keys.Control | Keys.K, (s, e) => InsertHyperlink()));

            var format = MenuOf("F&ormat",
                Item("&Zeichen...", "font", Keys.Control | Keys.D, (s, e) => FontDialog()),
                Item("&Absatz...", null, Keys.None, (s, e) => ParagraphDialog()),
                Item("&Nummerierung und Aufzählungszeichen...", "numbering", Keys.None, (s, e) => NumberingDialog()),
                Sep(),
                Item("&Groß-/Kleinschreibung...", null, Keys.Shift | Keys.F3, (s, e) => ChangeCase()),
                Sep(),
                Item("Schrift &vergrößern", null, Keys.Control | Keys.Shift | Keys.Oemcomma, (s, e) => _rtb.GrowFont(true)),
                Item("Schrift ver&kleinern", null, Keys.Control | Keys.OemMinus, (s, e) => _rtb.GrowFont(false)));

            var table = MenuOf("T&abelle",
                Item("&Tabelle einfügen...", "table", Keys.None, (s, e) => InsertTable()));

            _miSpellAsYouType = Item("Rechtschreibung während der &Eingabe prüfen", null, Keys.None, (s, e) => ToggleSpellAsYouType());
            _miLanguage = Item("&Sprache", null, Keys.None, null);
            _miLanguage.DropDownOpening += (s, e) => FillLanguageMenu();
            _miLanguage.DropDownItems.Add("(wird geladen)");
            var tools = MenuOf("E&xtras",
                Item("&Rechtschreibung...", "spell", Keys.F7, (s, e) => ShowSpellingDialog()),
                _miLanguage,
                _miSpellAsYouType,
                Item("Rechtschreib&optionen...", null, Keys.None, (s, e) => ShowSpellingOptions()),
                Sep(),
                Item("&Wörter zählen...", null, Keys.None, (s, e) => new WordCountDialog(_rtb, _view.PageCount).ShowDialog(this)),
                Sep(),
                ThemeManager.CreateThemeMenu(),
                Sep(),
                Item("&Optionen...", "options", Keys.None, (s, e) => OptionsDialog()));

            tools.DropDownOpening += (s, e) => _miSpellAsYouType.Checked = _spelling.CheckAsYouType;
            var help = MenuOf("&?",
                Item("&Info über Bente Text", "help", Keys.None, (s, e) =>
                {
                    using (var dlg = new AboutDialog(Product, "app_text", "Textverarbeitung im Stil von Office 2003.\nUnterstützte Formate: RTF, DOCX, TXT."))
                        dlg.ShowDialog(this);
                }));

            menu.Items.AddRange(new ToolStripItem[] { _miFile, edit, view, insert, format, tools, table, help });
            return menu;
        }

        private ToolStrip BuildStandardBar()
        {
            _bUndo = Button("Rückgängig", "undo", (s, e) => { if (_rtb.CanUndo) _rtb.Undo(); });
            _bRedo = Button("Wiederholen", "redo", (s, e) => { if (_rtb.CanRedo) _rtb.Redo(); });
            _bCut = Button("Ausschneiden", "cut", (s, e) => _rtb.Cut());
            _bCopy = Button("Kopieren", "copy", (s, e) => _rtb.Copy());

            _zoomBox = new ToolStripComboBox { AutoSize = false, Width = 70, ToolTipText = "Zoom", FlatStyle = FlatStyle.Standard };
            _zoomBox.Items.AddRange(new object[] { "500%", "200%", "150%", "100%", "75%", "50%", "25%", "Seitenbreite" });
            _zoomBox.SelectedIndexChanged += (s, e) => { if (!_updatingUi) ApplyZoomText(_zoomBox.Text); };
            _zoomBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { ApplyZoomText(_zoomBox.Text); e.SuppressKeyPress = true; } };

            return CreateToolStrip(
                Button("Neues leeres Dokument", "new", (s, e) => TextAppContext.Current.NewDocument(null, false)),
                Button("Öffnen", "open", (s, e) => OpenDialog()),
                Button("Speichern", "save", (s, e) => Save()),
                new ToolStripSeparator(),
                Button("Drucken", "print", (s, e) => PrintDirect()),
                Button("Seitenansicht", "printpreview", (s, e) => PrintPreview()),
                Button("Rechtschreibung (F7)", "spell", (s, e) => ShowSpellingDialog()),
                new ToolStripSeparator(),
                _bCut, _bCopy,
                Button("Einfügen", "paste", (s, e) => _rtb.Paste()),
                new ToolStripSeparator(),
                _bUndo, _bRedo,
                new ToolStripSeparator(),
                Button("Hyperlink einfügen", "link", (s, e) => InsertHyperlink()),
                Button("Tabelle einfügen", "table", (s, e) => InsertTable()),
                Button("Grafik einfügen", "image", (s, e) => InsertImage()),
                new ToolStripSeparator(),
                _zoomBox,
                new ToolStripSeparator(),
                Button("Aufgabenbereich", "properties", (s, e) => _taskPane.Visible = !_taskPane.Visible),
                Button("Info über Bente Text", "help", (s, e) =>
                {
                    using (var dlg = new AboutDialog(Product, "app_text", "Textverarbeitung im Stil von Office 2003.\nUnterstützte Formate: RTF, DOCX, TXT."))
                        dlg.ShowDialog(this);
                }));
        }

        private ToolStrip BuildFormatBar()
        {
            _fontBox = new ToolStripComboBox { AutoSize = false, Width = 160, ToolTipText = "Schriftart", FlatStyle = FlatStyle.Standard, MaxDropDownItems = 20 };
            foreach (var f in FontFamily.Families) _fontBox.Items.Add(f.Name);
            _fontBox.ComboBox.DrawMode = DrawMode.OwnerDrawFixed;
            _fontBox.ComboBox.ItemHeight = 18;
            _fontBox.ComboBox.DropDownWidth = 240;
            _fontBox.ComboBox.DrawItem += DrawFontItem;
            _fontBox.SelectedIndexChanged += (s, e) => { if (!_updatingUi && _fontBox.ComboBox.DroppedDown == false) ApplyFontName(); };
            _fontBox.DropDownClosed += (s, e) => { if (!_updatingUi) ApplyFontName(); };
            _fontBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { ApplyFontName(); e.SuppressKeyPress = true; } };

            _sizeBox = new ToolStripComboBox { AutoSize = false, Width = 45, ToolTipText = "Schriftgrad", FlatStyle = FlatStyle.Standard };
            _sizeBox.Items.AddRange(new object[] { "8", "9", "10", "10,5", "11", "12", "14", "16", "18", "20", "22", "24", "26", "28", "36", "48", "72" });
            _sizeBox.SelectedIndexChanged += (s, e) => { if (!_updatingUi) ApplyFontSize(); };
            _sizeBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { ApplyFontSize(); e.SuppressKeyPress = true; } };

            _bBold = Button("Fett (Strg+Umschalt+F)", "bold", (s, e) => ToggleStyle(FontStyle.Bold));
            _bItalic = Button("Kursiv (Strg+Umschalt+K)", "italic", (s, e) => ToggleStyle(FontStyle.Italic));
            _bUnderline = Button("Unterstrichen (Strg+Umschalt+U)", "underline", (s, e) => ToggleStyle(FontStyle.Underline));
            _bLeft = Button("Linksbündig (Strg+L)", "alignleft", (s, e) => SetAlign(0));
            _bCenter = Button("Zentriert (Strg+E)", "aligncenter", (s, e) => SetAlign(1));
            _bRight = Button("Rechtsbündig (Strg+R)", "alignright", (s, e) => SetAlign(2));
            _bJustify = Button("Blocksatz (Strg+J)", "justify", (s, e) => SetAlign(3));
            _bNumbers = Button("Nummerierung", "numbering", (s, e) => ToggleNumbering(ListNumbering.Arabic));
            _bBullets = Button("Aufzählungszeichen", "bullets", (s, e) => ToggleNumbering(ListNumbering.Bullet));

            _highlight = new ToolStripColorButton("highlight", Color.Yellow, "Keine Farbe") { ToolTipText = "Hervorheben" };
            _highlight.ColorSelected += (s, e) =>
            {
                _rtb.SelectionBackColor = _highlight.SelectedColor.IsEmpty ? _rtb.BackColor : _highlight.SelectedColor;
                _rtb.Focus();
            };
            _fontColor = new ToolStripColorButton("fontcolor", Color.Red, "Automatisch") { ToolTipText = "Schriftfarbe" };
            _fontColor.ColorSelected += (s, e) =>
            {
                _rtb.SelectionColor = _fontColor.SelectedColor.IsEmpty ? Color.Black : _fontColor.SelectedColor;
                _rtb.Focus();
            };

            return CreateToolStrip(
                _fontBox, _sizeBox,
                new ToolStripSeparator(),
                _bBold, _bItalic, _bUnderline,
                new ToolStripSeparator(),
                _bLeft, _bCenter, _bRight, _bJustify,
                new ToolStripSeparator(),
                _bNumbers, _bBullets,
                Button("Einzug verkleinern", "outdent", (s, e) => ChangeIndent(-1)),
                Button("Einzug vergrößern", "indent", (s, e) => ChangeIndent(1)),
                new ToolStripSeparator(),
                _highlight, _fontColor);
        }

        private readonly System.Collections.Generic.Dictionary<string, Font> _fontPreviewCache = new System.Collections.Generic.Dictionary<string, Font>();

        private void DrawFontItem(object sender, DrawItemEventArgs e)
        {
            e.DrawBackground();
            if (e.Index < 0) return;
            var name = (string)_fontBox.Items[e.Index];
            Font f;
            if (!_fontPreviewCache.TryGetValue(name, out f))
            {
                try
                {
                    var fam = new FontFamily(name);
                    f = fam.IsStyleAvailable(FontStyle.Regular) ? new Font(fam, 10f) : e.Font;
                    if (name.IndexOf("Symbol", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("dings", StringComparison.OrdinalIgnoreCase) >= 0) f = e.Font;
                }
                catch { f = e.Font; }
                _fontPreviewCache[name] = f;
            }
            bool inEdit = (e.State & DrawItemState.ComboBoxEdit) != 0;
            TextRenderer.DrawText(e.Graphics, name, inEdit ? e.Font : f, e.Bounds, (e.State & DrawItemState.Selected) != 0 ? SystemColors.HighlightText : SystemColors.WindowText,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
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
            _lblPage = L("Seite 1", 60);
            _lblSection = L("Ab 1", 40);
            _lblPages = L("1/1", 50);
            _lblLine = L("Ze 1", 55);
            _lblCol = L("Sp 1", 55);
            var mak = L("MAK", 34); mak.Enabled = false;
            var aend = L("ÄND", 34); aend.Enabled = false;
            var erw = L("ERW", 34); erw.Enabled = false;
            _lblOvr = L("ÜB", 28); _lblOvr.Enabled = false;
            _lblOvr.DoubleClickEnabled = true;
            _lblOvr.DoubleClick += (s, e) => { _rtb.Focus(); SendKeys.Send("{INSERT}"); };
            _lblLang = L("Deutsch (Deutschland)", 0);
            _lblLang.DoubleClickEnabled = true;
            _lblLang.DoubleClick += (s, e) => ShowSpellingOptions();
            _lblSpell = L("", 0);
            _lblSpell.Image = IconFactory.Get("spell");
            _lblSpell.DoubleClickEnabled = true;
            _lblSpell.ToolTipText = "Rechtschreibstatus – Doppelklick springt zum nächsten Fehler";
            _lblSpell.DoubleClick += (s, e) => GoToNextSpellingError();
            _lblWords = new ToolStripStatusLabel("Wörter: 0") { Spring = true, TextAlign = ContentAlignment.MiddleRight };
            st.Items.AddRange(new ToolStripItem[] { _lblPage, _lblSection, _lblPages, _lblLine, _lblCol, mak, aend, erw, _lblOvr, _lblLang, _lblSpell, _lblWords });
            return st;
        }

        private void BuildTaskPane()
        {
            _taskPane.Clear();
            _taskPane.AddSection("Öffnen");
            foreach (var file in _settings.Recent.Items.Take(Math.Max(1, _settings.RecentCount)))
            {
                var f = file;
                var link = _taskPane.AddLink(Path.GetFileName(f), "doc", () => OpenFile(f));
                new ToolTip().SetToolTip(link, f);
            }
            _taskPane.AddLink("Weitere...", "open", OpenDialog);
            _taskPane.AddSection("Neu");
            _taskPane.AddLink("Neues leeres Dokument", "new", () => TextAppContext.Current.NewDocument(null, false));
            _taskPane.AddSection("Hinweise");
            _taskPane.AddText("Gespeichert werden kann als RTF, Word-Dokument (DOCX) oder Nur-Text.");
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

        // =====================================================================
        // Zustand der Oberfläche
        // =====================================================================

        private void UpdateTitle()
        {
            Text = DocumentName + " - " + Product;
        }

        private void UpdateUi()
        {
            _updatingUi = true;
            try
            {
                _bBold.Checked = _rtb.SelectionHasStyle(FontStyle.Bold);
                _bItalic.Checked = _rtb.SelectionHasStyle(FontStyle.Italic);
                _bUnderline.Checked = _rtb.SelectionHasStyle(FontStyle.Underline);

                bool justify = _rtb.SelectionJustified;
                var align = _rtb.SelectionAlignment;
                _bJustify.Checked = justify;
                _bLeft.Checked = !justify && align == HorizontalAlignment.Left;
                _bCenter.Checked = !justify && align == HorizontalAlignment.Center;
                _bRight.Checked = !justify && align == HorizontalAlignment.Right;

                var num = _rtb.SelectionNumbering;
                _bBullets.Checked = num == ListNumbering.Bullet;
                _bNumbers.Checked = num >= ListNumbering.Arabic;

                if (!_fontBox.Focused)
                {
                    var name = _rtb.SelectionFontName;
                    _fontBox.Text = name ?? "";
                }
                if (!_sizeBox.Focused)
                {
                    float size = _rtb.SelectionFontSize;
                    _sizeBox.Text = size > 0 ? size.ToString("0.#", CultureInfo.GetCultureInfo("de-DE")) : "";
                }

                bool hasSel = _rtb.SelectionLength > 0;
                _bCut.Enabled = _bCopy.Enabled = _miCut.Enabled = _miCopy.Enabled = hasSel;
                _bUndo.Enabled = _miUndo.Enabled = _rtb.CanUndo;
                _bRedo.Enabled = _miRedo.Enabled = _rtb.CanRedo;
            }
            finally
            {
                _updatingUi = false;
            }
        }

        private void UpdateStatus()
        {
            int pages = _view.PageCount;
            int page = Math.Min(pages, _view.CurrentPage);
            int pos = _rtb.SelectionStart;
            int line = _rtb.GetLineFromCharIndex(pos);
            int col = pos - _rtb.GetFirstCharIndexFromLine(line);
            _lblPage.Text = "Seite " + page;
            _lblPages.Text = page + "/" + pages;
            _lblLine.Text = "Ze " + (line + 1);
            _lblCol.Text = "Sp " + (col + 1);
            _lblOvr.Enabled = _overtype;
            _lblWords.Text = "Wörter: " + TextStats.Compute(_rtb.Text).Words.ToString("N0");
        }

        private void UpdateZoomBox()
        {
            _updatingUi = true;
            try { _zoomBox.Text = (int)Math.Round(_view.Zoom * 100) + "%"; }
            finally { _updatingUi = false; }
        }

        // =====================================================================
        // Formatierung
        // =====================================================================

        private void ToggleStyle(FontStyle style)
        {
            _rtb.ToggleSelectionStyle(style);
            _rtb.Focus();
            UpdateUi();
        }

        private void SetAlign(int mode)
        {
            switch (mode)
            {
                case 1: _rtb.SelectionAlignment = HorizontalAlignment.Center; break;
                case 2: _rtb.SelectionAlignment = HorizontalAlignment.Right; break;
                case 3: _rtb.SelectionJustified = true; break;
                default: _rtb.SelectionAlignment = HorizontalAlignment.Left; break;
            }
            _rtb.Focus();
            UpdateUi();
        }

        private void ToggleNumbering(ListNumbering kind)
        {
            var current = _rtb.SelectionNumbering;
            bool active = kind == ListNumbering.Bullet ? current == ListNumbering.Bullet : current >= ListNumbering.Arabic;
            _rtb.SelectionNumbering = active ? ListNumbering.None : kind;
            _rtb.Focus();
            UpdateUi();
        }

        private void ChangeIndent(int direction)
        {
            const int step = 47; // ca. 1,25 cm
            int indent = Math.Max(0, _rtb.SelectionIndent + direction * step);
            _rtb.SelectionIndent = indent;
            _rtb.Focus();
            _ruler.Invalidate();
        }

        private void ApplyFontName()
        {
            var name = _fontBox.Text;
            if (string.IsNullOrWhiteSpace(name)) return;
            if (!_fontBox.Items.Cast<string>().Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
            {
                Ui.Info(this, "Die Schriftart \"" + name + "\" ist nicht installiert.");
                return;
            }
            _rtb.SelectionFontName = name;
            _rtb.Focus();
        }

        private void ApplyFontSize()
        {
            float size;
            var text = _sizeBox.Text.Replace('.', ',');
            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.GetCultureInfo("de-DE"), out size) || size < 1 || size > 1638)
            {
                Ui.Info(this, "Die Zahl muss zwischen 1 und 1638 liegen.");
                return;
            }
            _rtb.SelectionFontSize = size;
            _rtb.Focus();
        }

        private void FontDialog()
        {
            using (var dlg = new FontDialog { ShowColor = true, ShowEffects = true, FontMustExist = true })
            {
                dlg.Font = _rtb.SelectionFont ?? _rtb.Font;
                dlg.Color = _rtb.SelectionColor.IsEmpty ? Color.Black : _rtb.SelectionColor;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _rtb.SelectionFont = dlg.Font;
                    _rtb.SelectionColor = dlg.Color;
                    UpdateUi();
                }
            }
        }

        private void ParagraphDialog()
        {
            using (var dlg = new ParagraphDialog(_rtb))
                if (dlg.ShowDialog(this) == DialogResult.OK) { UpdateUi(); _ruler.Invalidate(); }
        }

        private void NumberingDialog()
        {
            using (var dlg = new NumberingDialog(_rtb.SelectionNumbering))
                if (dlg.ShowDialog(this) == DialogResult.OK) { _rtb.SelectionNumbering = dlg.Selected; UpdateUi(); }
        }

        private void ChangeCase()
        {
            if (_rtb.SelectionLength == 0)
            {
                // ganzes Wort an der Einfügemarke markieren
                int pos = _rtb.SelectionStart, start = pos, end = pos;
                var text = _rtb.Text;
                while (start > 0 && char.IsLetterOrDigit(text[start - 1])) start--;
                while (end < text.Length && char.IsLetterOrDigit(text[end])) end++;
                if (end <= start) return;
                _rtb.Select(start, end - start);
            }
            using (var dlg = new ChangeCaseDialog())
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                int selStart = _rtb.SelectionStart, selLen = _rtb.SelectionLength;
                var converted = ChangeCaseDialog.Convert(_rtb.SelectedText, dlg.Mode);
                if (selLen <= 5000)
                {
                    // zeichenweise ersetzen, damit Formatierungen erhalten bleiben
                    var original = _rtb.SelectedText;
                    for (int i = 0; i < Math.Min(original.Length, converted.Length); i++)
                    {
                        if (original[i] == converted[i]) continue;
                        _rtb.Select(selStart + i, 1);
                        _rtb.SelectedText = converted[i].ToString();
                    }
                }
                else _rtb.SelectedText = converted;
                _rtb.Select(selStart, selLen);
            }
        }

        // =====================================================================
        // Einfügen
        // =====================================================================

        private void PastePlain()
        {
            try
            {
                if (Clipboard.ContainsText()) _rtb.SelectedText = Clipboard.GetText().Replace("\r\n", "\n");
            }
            catch (Exception ex) { Ui.Error(this, "Einfügen nicht möglich.", ex); }
        }

        private void InsertPageBreak()
        {
            try { _rtb.SelectedRtf = @"{\rtf1\ansi \page \par}"; }
            catch { _rtb.SelectedText = "\n"; }
        }

        private void InsertDateTime()
        {
            using (var dlg = new DateTimeDialog())
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SelectedText != null)
                    _rtb.SelectedText = dlg.SelectedText;
        }

        private void InsertSymbol()
        {
            using (var dlg = new SymbolDialog(_rtb.SelectionFontName))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || string.IsNullOrEmpty(dlg.SelectedSymbol)) return;
                int pos = _rtb.SelectionStart;
                _rtb.SelectedText = dlg.SelectedSymbol;
                if (dlg.SelectedFont != null)
                {
                    _rtb.Select(pos, dlg.SelectedSymbol.Length);
                    _rtb.SelectionFontName = dlg.SelectedFont;
                    _rtb.Select(pos + dlg.SelectedSymbol.Length, 0);
                }
            }
        }

        private void InsertImage()
        {
            using (var dlg = new OpenFileDialog
            {
                Title = "Grafik einfügen",
                Filter = "Alle Grafiken|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tif;*.tiff;*.emf;*.wmf|Alle Dateien|*.*"
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    using (var img = Image.FromFile(dlg.FileName))
                    {
                        int maxW = Math.Max(50, _view.PageWidthPx - _view.MarginLeftPx - _view.MarginRightPx);
                        maxW = (int)(maxW / _view.Zoom);
                        Image toInsert = img;
                        if (img.Width > maxW)
                        {
                            int h = (int)(img.Height * (maxW / (double)img.Width));
                            toInsert = new Bitmap(img, new Size(maxW, Math.Max(1, h)));
                        }
                        InsertImageViaClipboard(toInsert);
                        if (!ReferenceEquals(toInsert, img)) toInsert.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    Ui.Error(this, "Die Grafik konnte nicht eingefügt werden.", ex);
                }
            }
        }

        /// <summary>Fügt ein Bild über die Zwischenablage ein und stellt deren Inhalt danach wieder her.</summary>
        private void InsertImageViaClipboard(Image image)
        {
            DataObject backup = null;
            try
            {
                var old = Clipboard.GetDataObject();
                if (old != null)
                {
                    backup = new DataObject();
                    foreach (var fmt in new[] { DataFormats.UnicodeText, DataFormats.Rtf, DataFormats.Html, DataFormats.Bitmap })
                        if (old.GetDataPresent(fmt)) backup.SetData(fmt, old.GetData(fmt));
                }
            }
            catch { backup = null; }

            Clipboard.SetImage(image);
            _rtb.Paste(DataFormats.GetFormat(DataFormats.Bitmap));

            try
            {
                if (backup != null && backup.GetFormats().Length > 0) Clipboard.SetDataObject(backup, true);
                else Clipboard.Clear();
            }
            catch { }
        }

        private void InsertTable()
        {
            using (var dlg = new InsertTableDialog())
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                int textPx = (int)((_view.PageWidthPx - _view.MarginLeftPx - _view.MarginRightPx) / _view.Zoom);
                int twips = textPx * 15 - _rtb.SelectionIndent * 15;
                try { _rtb.SelectedRtf = InsertTableDialog.BuildRtf(dlg.Rows, dlg.Columns, Math.Max(1000, twips)); }
                catch (Exception ex) { Ui.Error(this, "Die Tabelle konnte nicht eingefügt werden.", ex); }
            }
        }

        private void InsertHyperlink()
        {
            using (var dlg = new DialogBase("Hyperlink einfügen", 420, 130))
            {
                var lText = new Label { Text = "Anzuzeigender Text:", Location = new Point(10, 14), AutoSize = true };
                var tText = new TextBox { Location = new Point(130, 11), Width = 280, Text = _rtb.SelectedText };
                var lUrl = new Label { Text = "Adresse:", Location = new Point(10, 44), AutoSize = true };
                var tUrl = new TextBox { Location = new Point(130, 41), Width = 280, Text = "http://" };
                dlg.Controls.AddRange(new Control[] { lText, tText, lUrl, tUrl });
                dlg.Shown += (s, e) => { tUrl.Focus(); tUrl.SelectAll(); };
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var url = tUrl.Text.Trim();
                if (url.Length == 0 || url == "http://") return;
                var text = string.IsNullOrWhiteSpace(tText.Text) ? url : tText.Text;
                if (text == url)
                {
                    _rtb.SelectedText = url + " ";
                    return;
                }
                try
                {
                    var rtf = "{\\rtf1\\ansi{\\field{\\*\\fldinst{HYPERLINK \"" + url.Replace("\\", "\\\\").Replace("\"", "%22") + "\"}}{\\fldrslt{\\ul\\cf1 " +
                              RtfBuilder.Escape(text) + "}}}}";
                    rtf = rtf.Insert(rtf.IndexOf("{\\field", StringComparison.Ordinal), "{\\colortbl ;\\red0\\green0\\blue255;}");
                    _rtb.SelectedRtf = rtf;
                }
                catch
                {
                    _rtb.SelectedText = text + " (" + url + ")";
                }
            }
        }

        private void OpenLink(string link)
        {
            if (string.IsNullOrWhiteSpace(link)) return;
            var target = link;
            int hash = link.LastIndexOf('#');
            if (hash > 0 && link.IndexOf("://", hash, StringComparison.Ordinal) > 0) target = link.Substring(hash + 1);
            try { Process.Start(target); }
            catch (Exception ex) { Ui.Error(this, "Der Hyperlink konnte nicht geöffnet werden.", ex); }
        }

        // =====================================================================
        // Ansicht
        // =====================================================================

        private void ApplyZoomText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            if (text.StartsWith("Seitenbreite", StringComparison.OrdinalIgnoreCase))
            {
                float pageAt100 = _view.PageWidthPx / _view.Zoom;
                SetZoom((_view.ClientSize.Width - 40) / pageAt100);
                return;
            }
            int percent;
            if (int.TryParse(text.Replace("%", "").Trim(), out percent) && percent >= 10 && percent <= 500)
                SetZoom(percent / 100f);
            else UpdateZoomBox();
        }

        private void SetZoom(float zoom)
        {
            _view.Zoom = zoom;
            _settings.Zoom = (int)Math.Round(_view.Zoom * 100);
            _settings.Save();
            UpdateZoomBox();
            _rtb.Focus();
        }

        private void ZoomDialog()
        {
            using (var dlg = new ZoomDialog((int)Math.Round(_view.Zoom * 100)))
                if (dlg.ShowDialog(this) == DialogResult.OK) SetZoom(dlg.Percent / 100f);
        }

        private void ShowFind(int tab)
        {
            if (_find == null || _find.IsDisposed) _find = new FindReplaceDialog(_rtb);
            _find.ShowTab(tab, this);
        }

        // ---------------------- Rechtschreibung ----------------------

        private async void SetSpellLanguage(SpellLanguage lang, bool save)
        {
            if (lang == null)
            {
                _lblLang.Text = "Kein Wörterbuch";
                _lblSpell.Text = "";
                return;
            }
            _lblLang.Text = lang.DisplayName;
            _lblSpell.Text = "Wörterbuch wird geladen ...";
            if (save) { _settings.SpellLanguage = lang.Code; _settings.Save(); }
            await _spelling.SetLanguageAsync(lang);
            UpdateSpellStatus();
        }

        private void UpdateSpellStatus()
        {
            if (_lblSpell == null) return;
            if (!_spelling.IsReady) { _lblSpell.Text = SpellChecker.AvailableLanguages.Count == 0 ? "Kein Wörterbuch" : _lblSpell.Text; return; }
            if (!_spelling.CheckAsYouType) { _lblSpell.Text = "Prüfung aus"; return; }
            int n = _spelling.Errors.Count;
            _lblSpell.Text = n == 0 ? "Keine Fehler" : n == 1 ? "1 Fehler" : n.ToString("N0") + " Fehler";
        }

        private void FillLanguageMenu()
        {
            _miLanguage.DropDownItems.Clear();
            var langs = SpellChecker.AvailableLanguages;
            if (langs.Count == 0) { _miLanguage.DropDownItems.Add(new ToolStripMenuItem("(keine Wörterbücher gefunden)") { Enabled = false }); return; }
            foreach (var l in langs)
            {
                var lang = l;
                var item = new ToolStripMenuItem(l.DisplayName) { Checked = _spelling.Language != null && _spelling.Language.Code == l.Code };
                item.Click += (s, e) => SetSpellLanguage(lang, true);
                _miLanguage.DropDownItems.Add(item);
            }
        }

        private void ToggleSpellAsYouType()
        {
            _spelling.CheckAsYouType = !_spelling.CheckAsYouType;
            _settings.SpellAsYouType = _spelling.CheckAsYouType;
            _settings.Save();
            UpdateSpellStatus();
        }

        private void ShowSpellingDialog()
        {
            if (!_spelling.IsReady)
            {
                if (SpellChecker.AvailableLanguages.Count == 0)
                    Ui.Error(this, "Es wurde kein Wörterbuch gefunden.\n\nErwarteter Ordner: " + SpellChecker.DictionaryFolder);
                else
                    Ui.Info(this, "Das Wörterbuch wird noch geladen. Bitte versuchen Sie es gleich noch einmal.");
                return;
            }
            using (var dlg = new SpellingDialog(_rtb, _spelling, _settings)) dlg.ShowDialog(this);
            _lblLang.Text = _spelling.Language != null ? _spelling.Language.DisplayName : _lblLang.Text;
            _spelling.Recheck();
            _rtb.Focus();
        }

        private void ShowSpellingOptions()
        {
            using (var dlg = new SpellingOptionsDialog(_settings, _spelling)) dlg.ShowDialog(this);
            if (_spelling.Language != null) _lblLang.Text = _spelling.Language.DisplayName;
            UpdateSpellStatus();
        }

        private void GoToNextSpellingError()
        {
            var next = _spelling.NextError(_rtb.SelectionStart + _rtb.SelectionLength);
            if (!next.HasValue) { Ui.Info(this, "Es wurden keine Rechtschreibfehler gefunden."); return; }
            _rtb.Select(next.Value.Start, next.Value.Length);
            _rtb.Focus();
        }

        /// <summary>Kontextmenü des Editors: Rechtschreibvorschläge sowie Ausschneiden, Kopieren, Einfügen.</summary>
        private ContextMenuStrip BuildEditorMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("-");
            menu.Opening += (s, e) =>
            {
                menu.Items.Clear();
                var pt = _rtb.PointToClient(Cursor.Position);
                int idx = _rtb.GetCharIndexFromPosition(pt);
                var err = _spelling.CheckAsYouType && _spelling.IsReady ? _spelling.ErrorAt(idx) : null;
                if (err.HasValue)
                {
                    var tok = err.Value;
                    List<string> suggestions;
                    Cursor = Cursors.WaitCursor;
                    try { suggestions = _spelling.Checker.Suggest(tok.Text, 6); }
                    finally { Cursor = Cursors.Default; }
                    if (suggestions.Count == 0)
                        menu.Items.Add(new ToolStripMenuItem("(Keine Rechtschreibvorschläge)") { Enabled = false });
                    foreach (var sug in suggestions)
                    {
                        var replacement = sug;
                        var item = new ToolStripMenuItem(sug) { Font = new Font(menu.Font, FontStyle.Bold) };
                        item.Click += (s2, e2) => _spelling.Replace(tok, replacement);
                        menu.Items.Add(item);
                    }
                    menu.Items.Add(new ToolStripSeparator());
                    menu.Items.Add(Item("&Alle ignorieren", null, Keys.None, (s2, e2) => SpellChecker.IgnoreAll(tok.Text)));
                    menu.Items.Add(Item("Zum &Wörterbuch hinzufügen", null, Keys.None, (s2, e2) => SpellChecker.AddToUserDictionary(tok.Text)));
                    menu.Items.Add(Item("&Rechtschreibung...", "spell", Keys.None, (s2, e2) => { _rtb.Select(tok.Start, 0); ShowSpellingDialog(); }));
                    menu.Items.Add(new ToolStripSeparator());
                }
                bool hasSel = _rtb.SelectionLength > 0;
                var cut = Item("&Ausschneiden", "cut", Keys.None, (s2, e2) => _rtb.Cut()); cut.Enabled = hasSel;
                var copy = Item("&Kopieren", "copy", Keys.None, (s2, e2) => _rtb.Copy()); copy.Enabled = hasSel;
                var paste = Item("&Einfügen", "paste", Keys.None, (s2, e2) => _rtb.Paste());
                try { paste.Enabled = Clipboard.ContainsText() || Clipboard.ContainsImage() || Clipboard.ContainsData(DataFormats.Rtf); } catch { }
                menu.Items.AddRange(new ToolStripItem[]
                {
                    cut, copy, paste, new ToolStripSeparator(),
                    Item("&Zeichen...", "font", Keys.None, (s2, e2) => FontDialog()),
                    Item("A&bsatz...", null, Keys.None, (s2, e2) => ParagraphDialog()),
                    Item("&Nummerierung und Aufzählungszeichen...", "numbering", Keys.None, (s2, e2) => NumberingDialog()),
                    new ToolStripSeparator(),
                    Item("&Hyperlink...", "link", Keys.None, (s2, e2) => InsertHyperlink())
                });
                e.Cancel = false;
            };
            return menu;
        }

        private void OptionsDialog()
        {
            using (var dlg = new OptionsDialog(_settings))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _rtb.DetectUrls = _settings.DetectUrls;
                _ruler.Visible = _settings.ShowRuler;
                BuildTaskPane();
            }
        }

        // =====================================================================
        // Tastatur
        // =====================================================================

        private void EditorKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Insert && e.Modifiers == Keys.None)
            {
                _overtype = !_overtype;
                UpdateStatus();
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_rtb.Focused || ActiveControl == _view)
            {
                switch (keyData)
                {
                    case Keys.Control | Keys.Shift | Keys.F:
                    case Keys.Control | Keys.B:
                        ToggleStyle(FontStyle.Bold); return true;
                    case Keys.Control | Keys.Shift | Keys.K:
                    case Keys.Control | Keys.I:
                        ToggleStyle(FontStyle.Italic); return true;
                    case Keys.Control | Keys.Shift | Keys.U:
                    case Keys.Control | Keys.U:
                        ToggleStyle(FontStyle.Underline); return true;
                    case Keys.Control | Keys.L: SetAlign(0); return true;
                    case Keys.Control | Keys.E: SetAlign(1); return true;
                    case Keys.Control | Keys.R: SetAlign(2); return true;
                    case Keys.Control | Keys.J: SetAlign(3); return true;
                    case Keys.Control | Keys.Oemplus:
                        _rtb.SelectionCharOffset = _rtb.SelectionCharOffset < 0 ? 0 : -3; return true;
                    case Keys.Control | Keys.Shift | Keys.Oemplus:
                        _rtb.SelectionCharOffset = _rtb.SelectionCharOffset > 0 ? 0 : 5; return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // =====================================================================
        // Dateien
        // =====================================================================

        private const string OpenFilter = "Alle Dokumente (*.rtf;*.docx;*.txt)|*.rtf;*.docx;*.txt;*.doc|Rich Text Format (*.rtf)|*.rtf|Word-Dokument (*.docx)|*.docx|Nur Text (*.txt)|*.txt|Alle Dateien (*.*)|*.*";
        private const string SaveFilter = "Rich Text Format (*.rtf)|*.rtf|Word-Dokument (*.docx)|*.docx|Nur Text (*.txt)|*.txt";

        private void OpenDialog()
        {
            using (var dlg = new OpenFileDialog { Filter = OpenFilter, Title = "Öffnen", Multiselect = true })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                foreach (var f in dlg.FileNames) OpenFile(f);
            }
        }

        private void OpenFile(string path)
        {
            if (!File.Exists(path))
            {
                Ui.Error(this, "Die Datei \"" + path + "\" wurde nicht gefunden.");
                return;
            }
            TextAppContext.Current.Open(path, this);
        }

        /// <summary>Lädt eine Datei in dieses Fenster.</summary>
        public bool LoadDocument(string path)
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                var ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext == ".docx")
                {
                    _rtb.Rtf = DocxConverter.LoadAsRtf(path);
                }
                else if (ext == ".txt" || ext == ".csv" || ext == ".log" || ext == ".ini")
                {
                    LoadPlainText(path);
                }
                else
                {
                    var head = ReadHead(path);
                    if (head.StartsWith("{\\rtf", StringComparison.Ordinal))
                        _rtb.LoadFile(path, RichTextBoxStreamType.RichText);
                    else if (head.StartsWith("PK", StringComparison.Ordinal))
                        _rtb.Rtf = DocxConverter.LoadAsRtf(path);
                    else if (ext == ".doc" || head.StartsWith("ÐÏ", StringComparison.Ordinal))
                    {
                        Ui.Error(this, "Das ältere Word-Binärformat (.doc) wird nicht unterstützt.\nBitte speichern Sie die Datei als .docx oder .rtf.");
                        return false;
                    }
                    else LoadPlainText(path);
                }
                _path = path;
                _rtb.Modified = false;
                _rtb.ClearUndo();
                _rtb.Select(0, 0);
                _view.ReapplyZoom();
                _settings.Recent.Add(path);
                BuildTaskPane();
                UpdateTitle();
                UpdateUi();
                UpdateStatus();
                return true;
            }
            catch (Exception ex)
            {
                Ui.Error(this, "Die Datei \"" + Path.GetFileName(path) + "\" konnte nicht geöffnet werden.", ex);
                return false;
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private static string ReadHead(string path)
        {
            using (var fs = File.OpenRead(path))
            {
                var buf = new byte[8];
                int n = fs.Read(buf, 0, buf.Length);
                return Encoding.GetEncoding(1252).GetString(buf, 0, n);
            }
        }

        private void LoadPlainText(string path)
        {
            // Kodierung erkennen: BOM, sonst gültiges UTF-8, sonst Windows-1252 (ANSI)
            var bytes = File.ReadAllBytes(path);
            string text;
            if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)) ||
                bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                using (var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, true)) text = reader.ReadToEnd();
            }
            else
            {
                try { text = new UTF8Encoding(false, true).GetString(bytes); }
                catch (DecoderFallbackException) { text = Encoding.GetEncoding(1252).GetString(bytes); }
            }
            _rtb.Clear();
            _rtb.Font = CreateDefaultFont();
            _rtb.Text = text.Replace("\r\n", "\n");
        }

        private bool Save()
        {
            if (_path == null || Path.GetExtension(_path).ToLowerInvariant() == ".doc") return SaveAs();
            return SaveTo(_path);
        }

        private bool SaveAs()
        {
            using (var dlg = new SaveFileDialog { Filter = SaveFilter, Title = "Speichern unter", AddExtension = true, OverwritePrompt = true })
            {
                dlg.FileName = _path != null ? Path.GetFileNameWithoutExtension(_path) : SuggestFileName();
                if (_path != null)
                {
                    try { dlg.InitialDirectory = Path.GetDirectoryName(_path); } catch { }
                    var ext = Path.GetExtension(_path).ToLowerInvariant();
                    dlg.FilterIndex = ext == ".docx" ? 2 : ext == ".txt" ? 3 : 1;
                }
                if (dlg.ShowDialog(this) != DialogResult.OK) return false;
                var path = dlg.FileName;
                if (Path.GetExtension(path).Length == 0)
                    path += dlg.FilterIndex == 2 ? ".docx" : dlg.FilterIndex == 3 ? ".txt" : ".rtf";
                if (!SaveTo(path)) return false;
                _path = path;
                UpdateTitle();
                return true;
            }
        }

        private string SuggestFileName()
        {
            // Wie Word: erste Zeile des Dokuments als Dateiname vorschlagen
            var first = (_rtb.Text ?? "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
            if (string.IsNullOrEmpty(first)) return _untitledName;
            foreach (var c in Path.GetInvalidFileNameChars()) first = first.Replace(c.ToString(), "");
            return first.Length > 40 ? first.Substring(0, 40) : first;
        }

        private bool SaveTo(string path)
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                var ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext == ".txt")
                {
                    File.WriteAllText(path, _rtb.Text.Replace("\n", "\r\n"), new UTF8Encoding(true));
                }
                else if (ext == ".docx")
                {
                    var tmp = path + ".tmp";
                    if (File.Exists(tmp)) File.Delete(tmp);
                    DocxConverter.Save(_rtb, tmp, _view.PageFormat);
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(tmp, path);
                }
                else
                {
                    _rtb.SaveFile(path, RichTextBoxStreamType.RichText);
                }
                _rtb.Modified = false;
                _settings.Recent.Add(path);
                BuildTaskPane();
                return true;
            }
            catch (Exception ex)
            {
                Ui.Error(this, "Die Datei konnte nicht gespeichert werden.", ex);
                return false;
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_rtb.Modified)
            {
                var answer = Ui.YesNoCancel(this, "Möchten Sie die Änderungen in \"" + DocumentName + "\" speichern?");
                if (answer == DialogResult.Cancel) { e.Cancel = true; return; }
                if (answer == DialogResult.Yes && !Save()) { e.Cancel = true; return; }
            }
            if (_find != null && !_find.IsDisposed) _find.Dispose();
            _statusTimer.Dispose();
        }

        // =====================================================================
        // Drucken
        // =====================================================================

        private void PreparePrintDocument()
        {
            _printDoc.DocumentName = DocumentName;
            _view.PageFormat.ApplyTo(_printDoc.DefaultPageSettings);
        }

        private void PrintPage(object sender, PrintPageEventArgs e)
        {
            int length = _rtb.TextLength;
            _printPos = _rtb.FormatRange(false, e, _printPos, length);
            e.HasMorePages = _printPos < length;
        }

        private void PageSetup()
        {
            try
            {
                PreparePrintDocument();
                using (var dlg = new PageSetupDialog { Document = _printDoc, EnableMetric = true, AllowPrinter = true })
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    _view.PageFormat.ReadFrom(_printDoc.DefaultPageSettings);
                    _view.UpdatePageLayout();
                    _rtb.Modified = true;
                }
            }
            catch (Exception ex)
            {
                Ui.Error(this, "Die Seiteneinrichtung ist nicht verfügbar (ist ein Drucker installiert?).", ex);
            }
        }

        private void PrintPreview()
        {
            try
            {
                PreparePrintDocument();
                using (var dlg = new PrintPreviewDialog { Document = _printDoc, UseAntiAlias = true, WindowState = FormWindowState.Maximized, Text = "Seitenansicht - " + DocumentName })
                {
                    dlg.Icon = Icon;
                    dlg.ShowDialog(this);
                }
            }
            catch (Exception ex)
            {
                Ui.Error(this, "Die Seitenansicht konnte nicht angezeigt werden (ist ein Drucker installiert?).", ex);
            }
        }

        private void Print()
        {
            try
            {
                PreparePrintDocument();
                using (var dlg = new PrintDialog { Document = _printDoc, UseEXDialog = true, AllowSomePages = false, AllowSelection = false })
                    if (dlg.ShowDialog(this) == DialogResult.OK) _printDoc.Print();
            }
            catch (Exception ex)
            {
                Ui.Error(this, "Das Dokument konnte nicht gedruckt werden.", ex);
            }
        }

        private void PrintDirect()
        {
            try
            {
                PreparePrintDocument();
                _printDoc.Print();
            }
            catch (Exception ex)
            {
                Ui.Error(this, "Das Dokument konnte nicht gedruckt werden.", ex);
            }
        }
    }
}
