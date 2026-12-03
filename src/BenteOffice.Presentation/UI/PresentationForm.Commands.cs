using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Linq;
using BenteOffice.Common;
using BenteOffice.Presentation.IO;
using BenteOffice.Presentation.Model;
using LE = BenteOffice.Presentation.Model.LayoutEngine;
using BenteOffice.Presentation.Rendering;

namespace BenteOffice.Presentation.UI
{
    public partial class PresentationForm
    {
        private const string ElementsFormat = "BentePraesentation.Elemente";
        private const string SlidesFormat = "BentePraesentation.Folien";
        private static string _fallbackElements, _fallbackSlides;
        private static int _pasteCount;

        // =====================================================================
        // Dokument und Folienanzeige
        // =====================================================================

        private void SetDocument(PresentationDocument doc, string path)
        {
            _editor.EndTextEdit(false);
            _doc = doc;
            _path = path;
            _modified = false;
            _undo.Clear();
            BindDocument(0);
            UpdateTitle();
        }

        /// <summary>Verbindet alle Ansichten mit dem (neuen) Dokumentobjekt.</summary>
        private void BindDocument(int slideIndex)
        {
            _editor.Document = _doc;
            _leftPane.Slides.Document = _doc;
            _leftPane.Outline.Document = _doc;
            _sorter.Document = _doc;
            _current = -1;
            ShowSlide(Math.Max(0, Math.Min(_doc.Slides.Count - 1, slideIndex)));
            _sorter.SetCurrent(_current);
        }

        private void ShowSlide(int index, bool updateList = true)
        {
            if (_doc.Slides.Count == 0) return;
            index = Math.Max(0, Math.Min(_doc.Slides.Count - 1, index));
            bool changed = index != _current || !ReferenceEquals(_editor.Slide, _doc.Slides[index]);
            _current = index;
            if (changed)
            {
                _editor.Slide = _doc.Slides[index];
                _notes.NotesText = _doc.Slides[index].Notes;
                _notesUndoPushed = false;
            }
            if (updateList && _leftPane.Slides.CurrentIndex != index || updateList && !_leftPane.Slides.SelectedIndices.Contains(index))
                _leftPane.Slides.SetCurrent(index);
            _leftPane.Outline.CurrentSlide = index;
            UpdateTaskPane();
            UpdateUi();
        }

        private void PushUndo(string description)
        {
            _undo.Limit = _settings.UndoLevels;
            _undo.Push(_doc, _current, description);
        }

        private void MarkModified(bool visual)
        {
            _modified = true;
            if (visual)
            {
                _leftPane.Slides.Invalidate();
                _sorter.Invalidate();
                if (_leftPane.OutlineActive) { _outlineTimer.Stop(); _outlineTimer.Start(); }
            }
            UpdateUndoUi();
            UpdateStatus();
        }

        /// <summary>Strukturelle Änderung (Folien hinzugefügt/entfernt/verschoben).</summary>
        private void AfterStructureChange(int current, IEnumerable<int> selection = null)
        {
            _modified = true;
            _leftPane.Slides.RefreshAll();
            _sorter.RefreshAll();
            _current = -1;
            ShowSlide(current, false);
            var sel = selection != null ? selection.ToList() : new List<int> { _current };
            _leftPane.Slides.SetSelection(sel, _current);
            _sorter.SetSelection(sel, _current);
            if (_leftPane.OutlineActive) _leftPane.Outline.RefreshContent();
            UpdateUi();
        }

        private void SetView(ViewMode mode)
        {
            _editor.EndTextEdit(true);
            _view = mode;
            bool sorter = mode == ViewMode.Sorter;
            _sorter.Visible = sorter;
            _splitLeft.Visible = !sorter;
            if (sorter)
            {
                _sorter.SetSelection(_leftPane.Slides.SelectedIndices, _current);
                _sorter.RefreshAll();
                _sorter.Focus();
            }
            else
            {
                _current = Math.Max(0, Math.Min(_doc.Slides.Count - 1, _sorter.CurrentIndex));
                var idx = _current;
                _current = -1;
                ShowSlide(idx);
                _editor.Focus();
            }
            UpdateUi();
        }

        private void SetTool(EditorTool tool)
        {
            if (_view != ViewMode.Normal) SetView(ViewMode.Normal);
            _editor.Tool = tool;
            _editor.Focus();
        }

        // =====================================================================
        // Folien
        // =====================================================================

        private void NewSlide()
        {
            _editor.EndTextEdit(true);
            var cur = CurrentSlide;
            PushUndo("Neue Folie");
            var layout = cur == null || cur.Layout == SlideLayout.TitleSlide ? SlideLayout.TitleAndText : cur.Layout;
            if (layout == SlideLayout.Blank && cur != null && cur.Elements.Count > 0) layout = SlideLayout.Blank;
            var s = new Slide { DesignKey = cur != null ? cur.DesignKey : _settings.DefaultDesign };
            if (cur != null) { s.Transition = cur.Transition; s.TransitionSpeed = cur.TransitionSpeed; }
            LE.ApplyLayout(_doc, s, layout);
            int at = Math.Min(_doc.Slides.Count, _current + 1);
            _doc.Slides.Insert(at, s);
            AfterStructureChange(at);
            if (_taskPane.Visible) ShowTaskPage(TaskPage.Layout);
            if (_view == ViewMode.Normal) _editor.Focus();
        }

        private void DuplicateSlides()
        {
            _editor.EndTextEdit(true);
            var sel = SelectedSlideIndices.OrderBy(i => i).ToList();
            if (sel.Count == 0) return;
            PushUndo("Folie duplizieren");
            int at = sel.Last() + 1;
            var copies = sel.Select(i => _doc.Slides[i].Clone()).ToList();
            _doc.Slides.InsertRange(at, copies);
            AfterStructureChange(at, Enumerable.Range(at, copies.Count));
        }

        private void DeleteSlides()
        {
            _editor.EndTextEdit(true);
            var sel = SelectedSlideIndices.OrderByDescending(i => i).ToList();
            if (sel.Count == 0) return;
            PushUndo(sel.Count == 1 ? "Folie löschen" : "Folien löschen");
            foreach (var i in sel) _doc.Slides.RemoveAt(i);
            if (_doc.Slides.Count == 0)
            {
                var s = new Slide { DesignKey = _settings.DefaultDesign };
                LE.ApplyLayout(_doc, s, SlideLayout.TitleSlide);
                _doc.Slides.Add(s);
            }
            AfterStructureChange(Math.Min(sel.Last(), _doc.Slides.Count - 1));
        }

        private void MoveSlides(IList<int> indices, int drop)
        {
            _editor.EndTextEdit(true);
            var sel = indices.OrderBy(i => i).Where(i => i >= 0 && i < _doc.Slides.Count).ToList();
            if (sel.Count == 0) return;
            PushUndo("Folien verschieben");
            var moving = sel.Select(i => _doc.Slides[i]).ToList();
            int before = sel.Count(i => i < drop);
            foreach (var s in moving) _doc.Slides.Remove(s);
            int at = Math.Max(0, Math.Min(_doc.Slides.Count, drop - before));
            _doc.Slides.InsertRange(at, moving);
            AfterStructureChange(at, Enumerable.Range(at, moving.Count));
        }

        private void ApplyLayoutToSelection(SlideLayout layout)
        {
            _editor.EndTextEdit(true);
            var sel = SelectedSlideIndices;
            PushUndo("Folienlayout");
            foreach (var i in sel) LE.ApplyLayout(_doc, _doc.Slides[i], layout);
            _editor.RefreshSlide();
            MarkModified(true);
            UpdateTaskPane();
            if (_leftPane.OutlineActive) _leftPane.Outline.RefreshContent();
        }

        private void ApplyDesign(string key, bool all)
        {
            _editor.EndTextEdit(true);
            var targets = all ? Enumerable.Range(0, _doc.Slides.Count).ToList() : SelectedSlideIndices.ToList();
            PushUndo("Foliendesign");
            foreach (var i in targets) LE.ApplyDesign(_doc, _doc.Slides[i], key);
            _editor.RefreshSlide();
            MarkModified(true);
            UpdateTaskPane();
            UpdateStatus();
        }

        private void BackgroundDialog()
        {
            var slide = CurrentSlide;
            if (slide == null) return;
            _editor.EndTextEdit(true);
            using (var dlg = new BackgroundDialog(_doc, slide))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                PushUndo("Hintergrund");
                var targets = dlg.ApplyToAll ? Enumerable.Range(0, _doc.Slides.Count).ToList() : SelectedSlideIndices.ToList();
                foreach (var i in targets) { _doc.Slides[i].Background = dlg.SelectedColor; _doc.Slides[i].Touch(); }
                _editor.RefreshSlide();
                MarkModified(true);
            }
        }

        private void SetTransition(Action<Slide> change, string description)
        {
            var sel = SelectedSlideIndices;
            if (sel.Count == 0) return;
            PushUndo(description);
            foreach (var i in sel) change(_doc.Slides[i]);
            MarkModified(true);
        }

        private void ApplyTransitionToAll()
        {
            var src = CurrentSlide;
            if (src == null) return;
            PushUndo("Folienübergang für alle Folien");
            foreach (var s in _doc.Slides)
            {
                s.Transition = src.Transition;
                s.TransitionSpeed = src.TransitionSpeed;
                s.AdvanceOnClick = src.AdvanceOnClick;
                s.AdvanceAfter = src.AdvanceAfter;
            }
            MarkModified(true);
        }

        private void PlayTransitionPreview()
        {
            var s = CurrentSlide;
            if (s == null || _view != ViewMode.Normal) return;
            var r = _editor.SlideRect;
            int w = Math.Max(2, (int)r.Width), h = Math.Max(2, (int)r.Height);
            Bitmap from;
            if (_current > 0) from = SlideRenderer.RenderBitmap(_doc, _doc.Slides[_current - 1], w, h);
            else
            {
                from = new Bitmap(w, h);
                using (var g = Graphics.FromImage(from)) g.Clear(Color.Black);
            }
            var to = SlideRenderer.RenderBitmap(_doc, s, w, h);
            _editor.PlayTransitionPreview(from, to, s.Transition == TransitionKind.None ? TransitionKind.None : s.Transition, s.TransitionSpeed);
        }

        private void StartShow(int from)
        {
            _editor.EndTextEdit(true);
            if (_doc.Slides.Count == 0) return;
            var screen = Screen.FromControl(this).Bounds;
            using (var show = new SlideShowForm(_doc, from, screen, _settings.EndWithBlackSlide))
            {
                show.ShowDialog(this);
                if (_view == ViewMode.Normal) ShowSlide(show.LastIndex);
                else { _current = show.LastIndex; _sorter.SetCurrent(_current); }
            }
        }

        // =====================================================================
        // Rückgängig / Zwischenablage
        // =====================================================================

        private void Undo()
        {
            if (_editor.EditorUndo()) return;
            _editor.EndTextEdit(true);
            var snap = _undo.Undo(_doc, _current);
            if (snap == null) return;
            RestoreSnapshot(snap);
        }

        private void Redo()
        {
            _editor.EndTextEdit(true);
            var snap = _undo.Redo(_doc, _current);
            if (snap == null) return;
            RestoreSnapshot(snap);
        }

        private void RestoreSnapshot(UndoManager.Snapshot snap)
        {
            _doc = snap.Document;
            var view = _view;
            BindDocument(snap.SlideIndex);
            _modified = true;
            if (view == ViewMode.Sorter) _sorter.SetCurrent(_current);
            UpdateUi();
        }

        private bool SlidesContext { get { return _view == ViewMode.Sorter || _focus == FocusArea.Slides; } }

        private void Copy()
        {
            if (_editor.IsEditingText) { _editor.EditorCopy(); return; }
            if (_focus == FocusArea.Notes && _notes.Box.Focused) { _notes.Box.Copy(); return; }
            if (SlidesContext)
            {
                var root = new XElement("slides", SelectedSlideIndices.OrderBy(i => i).Select(i => BpxFormat.SlideToXml(_doc.Slides[i], null, false)));
                _fallbackSlides = root.ToString();
                _fallbackElements = null;
                SetClipboard(SlidesFormat, _fallbackSlides, string.Join(Environment.NewLine, SelectedSlideIndices.Select(i => _doc.Slides[i].TitleText)));
                return;
            }
            if (_editor.Selection.Count == 0) return;
            var x = new XElement("elements", _editor.Selection.Select(e => BpxFormat.ElementToXml(e, null, false)));
            _fallbackElements = x.ToString();
            _fallbackSlides = null;
            _pasteCount = 0;
            var text = string.Join(Environment.NewLine, _editor.Selection.OfType<ShapeElement>().Where(s => s.HasText).Select(s => s.PlainText.Replace("\n", Environment.NewLine)));
            Image img = null;
            var pic = _editor.Selection.Count == 1 ? _editor.Selection[0] as PictureElement : null;
            if (pic != null) img = pic.Image;
            SetClipboard(ElementsFormat, _fallbackElements, text, img);
        }

        private static void SetClipboard(string format, string xml, string text, Image image = null)
        {
            try
            {
                var data = new DataObject();
                data.SetData(format, xml);
                if (!string.IsNullOrEmpty(text)) data.SetText(text);
                if (image != null) data.SetImage(image);
                Clipboard.SetDataObject(data, true);
            }
            catch { }
        }

        private void Cut()
        {
            if (_editor.IsEditingText) { _editor.EditorCut(); return; }
            if (_focus == FocusArea.Notes && _notes.Box.Focused) { _notes.Box.Cut(); return; }
            Copy();
            if (SlidesContext) DeleteSlides();
            else _editor.DeleteSelection();
        }

        private static string ClipboardString(string format, string fallback)
        {
            try
            {
                if (Clipboard.ContainsData(format)) return Clipboard.GetData(format) as string;
                // fremde Daten in der Zwischenablage haben Vorrang vor der internen Kopie
                if (Clipboard.ContainsText() || Clipboard.ContainsImage()) return null;
            }
            catch { }
            return fallback;
        }

        private void Paste()
        {
            if (_editor.IsEditingText) { _editor.EditorPaste(); return; }
            if (_focus == FocusArea.Notes && _notes.Box.Focused) { _notes.Box.Paste(); return; }
            var slidesXml = ClipboardString(SlidesFormat, _fallbackSlides);
            var elemXml = ClipboardString(ElementsFormat, _fallbackElements);
            if (slidesXml != null && (SlidesContext || elemXml == null))
            {
                try
                {
                    var slides = XElement.Parse(slidesXml).Elements("slide").Select(x => BpxFormat.SlideFromXml(x, null)).ToList();
                    if (slides.Count == 0) return;
                    PushUndo("Folien einfügen");
                    int at = Math.Min(_doc.Slides.Count, _current + 1);
                    _doc.Slides.InsertRange(at, slides);
                    AfterStructureChange(at, Enumerable.Range(at, slides.Count));
                }
                catch (Exception ex) { Ui.Error(this, "Die Folien konnten nicht eingefügt werden.", ex); }
                return;
            }
            if (_view == ViewMode.Sorter) return;
            if (elemXml != null)
            {
                try
                {
                    var els = XElement.Parse(elemXml).Elements().Select(x => BpxFormat.ElementFromXml(x, null)).Where(e => e != null).ToList();
                    var slide = CurrentSlide;
                    // gleiche Position wie vorhandene Elemente: versetzt einfügen
                    bool overlap = els.Any(e => slide.Elements.Any(o => o.Bounds == e.Bounds));
                    if (overlap) _pasteCount++;
                    float off = overlap ? 12 * _pasteCount : 0;
                    foreach (var e in els)
                    {
                        e.Bounds = new RectangleF(e.Bounds.X + off, e.Bounds.Y + off, e.Bounds.Width, e.Bounds.Height);
                        var sh = e as ShapeElement;
                        if (sh != null && sh.IsPlaceholder && slide.FindPlaceholder(sh.Placeholder) != null) sh.Placeholder = PlaceholderKind.None;
                    }
                    _editor.InsertElements(els, "Einfügen");
                }
                catch (Exception ex) { Ui.Error(this, "Der Inhalt konnte nicht eingefügt werden.", ex); }
                return;
            }
            try
            {
                if (Clipboard.ContainsImage())
                {
                    using (var img = Clipboard.GetImage())
                    using (var ms = new MemoryStream())
                    {
                        img.Save(ms, ImageFormat.Png);
                        InsertPicture(ms.ToArray(), img.Size, 96f);
                    }
                    return;
                }
                if (Clipboard.ContainsText()) _editor.InsertText(Clipboard.GetText(), "Text einfügen");
            }
            catch (Exception ex) { Ui.Error(this, "Der Inhalt der Zwischenablage konnte nicht eingefügt werden.", ex); }
        }

        private void Duplicate()
        {
            if (_editor.IsEditingText) return;
            if (SlidesContext) { DuplicateSlides(); return; }
            if (_editor.Selection.Count == 0) return;
            var copies = _editor.Selection.Select(e =>
            {
                var c = e.Clone();
                c.Bounds = new RectangleF(c.Bounds.X + 12, c.Bounds.Y + 12, c.Bounds.Width, c.Bounds.Height);
                var sh = c as ShapeElement;
                if (sh != null) sh.Placeholder = PlaceholderKind.None;
                return c;
            }).ToList();
            _editor.InsertElements(copies, "Duplizieren");
        }

        private void DeleteCommand()
        {
            if (_editor.IsEditingText) { _editor.TextEditor.SelectedText = ""; return; }
            if (SlidesContext) DeleteSlides();
            else _editor.DeleteSelection();
        }

        private void SelectAllCommand()
        {
            if (_focus == FocusArea.Notes && _notes.Box.Focused) { _notes.Box.SelectAll(); return; }
            if (SlidesContext)
            {
                var all = Enumerable.Range(0, _doc.Slides.Count).ToList();
                if (_view == ViewMode.Sorter) _sorter.SetSelection(all, _current);
                else _leftPane.Slides.SetSelection(all, _current);
                return;
            }
            _editor.SelectAll();
        }

        // =====================================================================
        // Einfügen
        // =====================================================================

        private void InsertDateTime()
        {
            using (var dlg = new DateTimeDialog())
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SelectedText != null)
                    _editor.InsertText(dlg.SelectedText, "Datum und Uhrzeit einfügen");
        }

        private void InsertPictureDialog()
        {
            if (_view != ViewMode.Normal) SetView(ViewMode.Normal);
            using (var dlg = new OpenFileDialog { Title = "Grafik einfügen", Filter = "Alle Grafiken|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tif;*.tiff;*.emf;*.wmf|Alle Dateien|*.*" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var data = File.ReadAllBytes(dlg.FileName);
                    using (var img = Image.FromStream(new MemoryStream(data)))
                        InsertPicture(data, img.Size, img.HorizontalResolution);
                }
                catch (Exception ex) { Ui.Error(this, "Die Grafik konnte nicht eingefügt werden.", ex); }
            }
        }

        private void InsertPicture(byte[] data, Size pixels, float dpi)
        {
            if (dpi <= 1) dpi = 96;
            float w = pixels.Width / dpi * 72f, h = pixels.Height / dpi * 72f;
            float max = Math.Min(_doc.Width * 0.8f / w, _doc.Height * 0.8f / h);
            if (max < 1) { w *= max; h *= max; }
            var pic = new PictureElement { Data = data, Bounds = new RectangleF((_doc.Width - w) / 2, (_doc.Height - h) / 2, w, h) };
            _editor.InsertElement(pic, "Grafik einfügen");
        }

        // =====================================================================
        // Formatierung
        // =====================================================================

        private void ApplyFontName()
        {
            var name = _fontBox.Text;
            if (string.IsNullOrWhiteSpace(name)) return;
            if (!_fontBox.Items.Cast<string>().Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
            {
                Ui.Info(this, "Die Schriftart \"" + name + "\" ist nicht installiert.");
                return;
            }
            _editor.ApplyFontName(name);
            UpdateFormatUi();
        }

        private void ApplyFontSize()
        {
            float size;
            if (!float.TryParse(_sizeBox.Text.Replace('.', ','), NumberStyles.Float, CultureInfo.GetCultureInfo("de-DE"), out size) || size < 1 || size > 4000)
            {
                Ui.Info(this, "Die Zahl muss zwischen 1 und 4000 liegen.");
                return;
            }
            _editor.ApplyFontSize(size);
            UpdateFormatUi();
        }

        private void ApplyFontColor(Color c)
        {
            if (c.IsEmpty)
            {
                var s = CurrentSlide;
                var sh = _editor.EditingElement ?? _editor.SingleTextShape;
                c = s != null && sh != null ? LE.Defaults(s.Design, sh, 0).Color : Color.Black;
            }
            _editor.ApplyTextColor(c);
        }

        private void FontDialogShow()
        {
            var f = _editor.CurrentFormat();
            if (f == null) { Ui.Info(this, "Markieren Sie zuerst ein Textfeld oder Text."); return; }
            using (var dlg = new FontDialog { ShowColor = true, ShowEffects = true, FontMustExist = true })
            {
                try { dlg.Font = new Font(f.Font ?? "Arial", f.Size > 0 ? f.Size : 18f, (f.Bold ? FontStyle.Bold : 0) | (f.Italic ? FontStyle.Italic : 0) | (f.Underline ? FontStyle.Underline : 0)); } catch { }
                dlg.Color = f.Color.IsEmpty ? Color.Black : f.Color;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var font = dlg.Font;
                var color = dlg.Color;
                _editor.ApplyCharFormat("Zeichen", r =>
                {
                    r.Font = font.Name;
                    r.Size = (float)Math.Round(font.SizeInPoints * 2) / 2f;
                    r.Bold = font.Bold; r.Italic = font.Italic; r.Underline = font.Underline;
                    r.Color = color;
                    return r;
                });
                UpdateFormatUi();
            }
        }

        private void FormatShapeDialog()
        {
            _editor.EndTextEdit(true);
            if (_editor.Selection.Count == 0) { Ui.Info(this, "Markieren Sie zuerst eine AutoForm, eine Linie oder eine Grafik."); return; }
            var first = _editor.Selection[0];
            using (var dlg = new ShapeFormatDialog(first))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var single = _editor.Selection.Count == 1;
                _editor.ModifySelection("AutoForm formatieren", el =>
                {
                    var sh = el as ShapeElement;
                    var pic = el as PictureElement;
                    if (sh != null)
                    {
                        if (dlg.FillChanged && !sh.IsLine) sh.FillColor = dlg.FillColor;
                        if (dlg.LineChanged) { sh.LineColor = dlg.LineColor; sh.LineWidth = dlg.LineWidth; }
                        if (!sh.IsLine) sh.Anchor = dlg.Anchor2;
                    }
                    if (pic != null && dlg.LineChanged) { pic.LineColor = dlg.LineColor; pic.LineWidth = dlg.LineWidth; }
                    if (single) el.Bounds = dlg.Bounds2;
                    if (sh != null && sh.AutoGrow) _editor.FitAutoGrow(sh);
                });
            }
        }

        // =====================================================================
        // Ansicht / Extras
        // =====================================================================

        private void ApplyZoomText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            if (text.StartsWith("Anpassen", StringComparison.OrdinalIgnoreCase)) { _editor.ZoomFit = true; return; }
            int percent;
            if (int.TryParse(text.Replace("%", "").Trim(), out percent) && percent >= 10 && percent <= 400) _editor.Zoom = percent / 100f;
            else UpdateZoomBox();
            _editor.Focus();
        }

        private void ZoomDialogShow()
        {
            using (var dlg = new ZoomDialog(_editor.ZoomFit, (int)Math.Round(_editor.Zoom * 100)))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (dlg.Fit) _editor.ZoomFit = true; else _editor.Zoom = dlg.Percent / 100f;
            }
        }

        private void OptionsDialogShow()
        {
            using (var dlg = new OptionsDialog(_settings))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _editor.SnapToGrid = _settings.SnapToGrid;
                _editor.GridSize = Math.Max(1, _settings.GridSize);
                _undo.Limit = _settings.UndoLevels;
                _settings.Recent.Max = _settings.RecentCount;
                _status.Visible = _settings.ShowStatusBar;
            }
        }

        private void PropertiesDialog()
        {
            using (var dlg = new DialogBase("Eigenschaften von " + DocumentName, 360, 90))
            {
                var lt = new Label { Text = "Titel:", Location = new Point(12, 16), AutoSize = true };
                var tt = new TextBox { Location = new Point(90, 12), Width = 258, Text = _doc.Title };
                var la = new Label { Text = "Autor:", Location = new Point(12, 50), AutoSize = true };
                var ta = new TextBox { Location = new Point(90, 46), Width = 258, Text = _doc.Author };
                dlg.Controls.AddRange(new Control[] { lt, tt, la, ta });
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (tt.Text == _doc.Title && ta.Text == _doc.Author) return;
                PushUndo("Eigenschaften");
                _doc.Title = tt.Text;
                _doc.Author = ta.Text;
                MarkModified(false);
            }
        }

        private void PageSetup()
        {
            _editor.EndTextEdit(true);
            using (var dlg = new PageSetupDialog(_doc.SlideSize))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var size = dlg.SlideSize;
                if (Math.Abs(size.Width - _doc.Width) < 0.5f && Math.Abs(size.Height - _doc.Height) < 0.5f) return;
                PushUndo("Seite einrichten");
                LE.ChangeSlideSize(_doc, size);
                BindDocument(_current);
                _modified = true;
                UpdateUi();
            }
        }

        // =====================================================================
        // Dateien
        // =====================================================================

        private const string OpenFilter = "Alle Präsentationen (*.bpx;*.pptx)|*.bpx;*.pptx|Bente-Präsentation (*.bpx)|*.bpx|PowerPoint-Präsentation (*.pptx)|*.pptx|Alle Dateien (*.*)|*.*";
        private const string SaveFilter = "Bente-Präsentation (*.bpx)|*.bpx|PowerPoint-Präsentation (*.pptx)|*.pptx|PNG-Grafiken (*.png)|*.png";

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
            if (!File.Exists(path)) { Ui.Error(this, "Die Datei \"" + path + "\" wurde nicht gefunden."); return; }
            PresentationAppContext.Current.Open(path, this);
        }

        /// <summary>Lädt eine Datei (BPX oder PPTX) in dieses Fenster.</summary>
        public bool LoadDocument(string path)
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                var doc = LoadFile(path);
                SetDocument(doc, path);
                _settings.Recent.Add(path);
                if (_taskPane.Visible && _taskPane.Page == TaskPage.Layout && doc.Slides.Count > 1) _taskPane.Visible = false;
                return true;
            }
            catch (Exception ex)
            {
                Ui.Error(this, "Die Datei \"" + Path.GetFileName(path) + "\" konnte nicht geöffnet werden.", ex);
                return false;
            }
            finally { Cursor = Cursors.Default; }
        }

        public static PresentationDocument LoadFile(string path)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".ppt" || ext == ".pps" || ext == ".pot")
                throw new InvalidDataException("Das ältere PowerPoint-Binärformat (.ppt) wird nicht unterstützt. Bitte speichern Sie die Datei als .pptx.");
            if (ext == ".bpx" || BpxFormat.LooksLikeBpx(path)) return BpxFormat.Load(path);
            return PptxImporter.Load(path);
        }

        private bool Save()
        {
            _editor.EndTextEdit(true);
            var ext = _path != null ? Path.GetExtension(_path).ToLowerInvariant() : null;
            if (_path == null || (ext != ".bpx" && ext != ".pptx")) return SaveAs();
            return SaveTo(_path);
        }

        private bool SaveAs()
        {
            _editor.EndTextEdit(true);
            using (var dlg = new SaveFileDialog { Filter = SaveFilter, Title = "Speichern unter", AddExtension = true, OverwritePrompt = true })
            {
                dlg.FileName = _path != null ? Path.GetFileNameWithoutExtension(_path) : SuggestFileName();
                if (_path != null)
                {
                    try { dlg.InitialDirectory = Path.GetDirectoryName(_path); } catch { }
                    dlg.FilterIndex = Path.GetExtension(_path).ToLowerInvariant() == ".pptx" ? 2 : 1;
                }
                if (dlg.ShowDialog(this) != DialogResult.OK) return false;
                var path = dlg.FileName;
                var ext = Path.GetExtension(path).ToLowerInvariant();
                if (dlg.FilterIndex == 3 || ext == ".png")
                {
                    if (ext != ".png") path += ".png";
                    ExportImages(path);
                    return false;
                }
                if (ext != ".bpx" && ext != ".pptx") path += dlg.FilterIndex == 2 ? ".pptx" : ".bpx";
                if (!SaveTo(path)) return false;
                _path = path;
                UpdateTitle();
                return true;
            }
        }

        private string SuggestFileName()
        {
            var t = _doc.Slides.Count > 0 ? _doc.Slides[0].TitleText : "";
            if (string.IsNullOrWhiteSpace(t)) return _untitledName;
            foreach (var c in Path.GetInvalidFileNameChars()) t = t.Replace(c.ToString(), "");
            return t.Length > 40 ? t.Substring(0, 40) : t;
        }

        private bool SaveTo(string path)
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                if (Path.GetExtension(path).ToLowerInvariant() == ".pptx") PptxExporter.Save(_doc, path);
                else BpxFormat.Save(_doc, path);
                _modified = false;
                _settings.Recent.Add(path);
                return true;
            }
            catch (Exception ex)
            {
                Ui.Error(this, "Die Datei konnte nicht gespeichert werden.", ex);
                return false;
            }
            finally { Cursor = Cursors.Default; }
        }

        /// <summary>Speichern unter als PNG: Folien in einen Ordner mit dem Dateinamen exportieren.</summary>
        private void ExportImages(string pngPath)
        {
            var answer = MessageBox.Show(this, "Möchten Sie alle Folien der Präsentation exportieren oder nur die aktuelle Folie?\n\nJa = Alle Folien, Nein = Nur diese Folie",
                Product, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel) return;
            try
            {
                Cursor = Cursors.WaitCursor;
                if (answer == DialogResult.No)
                {
                    using (var bmp = SlideRenderer.RenderBitmap(_doc, CurrentSlide, Math.Max(160, _settings.ExportWidth)))
                        bmp.Save(pngPath, ImageFormat.Png);
                    Ui.Info(this, "Die Folie wurde als \"" + pngPath + "\" gespeichert.");
                    return;
                }
                var folder = Path.Combine(Path.GetDirectoryName(pngPath) ?? "", Path.GetFileNameWithoutExtension(pngPath));
                int n = ExportSlides(_doc, folder, _settings.ExportWidth);
                Ui.Info(this, "Es wurden " + n + " Folien als separate Dateien im Ordner \"" + folder + "\" gespeichert.");
            }
            catch (Exception ex) { Ui.Error(this, "Die Folien konnten nicht exportiert werden.", ex); }
            finally { Cursor = Cursors.Default; }
        }

        public static int ExportSlides(PresentationDocument doc, string folder, int width)
        {
            Directory.CreateDirectory(folder);
            for (int i = 0; i < doc.Slides.Count; i++)
                using (var bmp = SlideRenderer.RenderBitmap(doc, doc.Slides[i], Math.Max(160, width)))
                    bmp.Save(Path.Combine(folder, "Folie" + (i + 1) + ".png"), ImageFormat.Png);
            return doc.Slides.Count;
        }

        private void ExportImagesDialog()
        {
            _editor.EndTextEdit(true);
            using (var dlg = new FolderBrowserDialog { Description = "Ordner für die Foliengrafiken (PNG) wählen:", ShowNewFolderButton = true })
            {
                if (_path != null) try { dlg.SelectedPath = Path.GetDirectoryName(_path); } catch { }
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    Cursor = Cursors.WaitCursor;
                    int n = ExportSlides(_doc, dlg.SelectedPath, _settings.ExportWidth);
                    Ui.Info(this, "Es wurden " + n + " Folien im Ordner \"" + dlg.SelectedPath + "\" gespeichert.");
                }
                catch (Exception ex) { Ui.Error(this, "Die Folien konnten nicht exportiert werden.", ex); }
                finally { Cursor = Cursors.Default; }
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            _editor.EndTextEdit(true);
            if (_modified)
            {
                var answer = Ui.YesNoCancel(this, "Möchten Sie die Änderungen in \"" + DocumentName + "\" speichern?");
                if (answer == DialogResult.Cancel) { e.Cancel = true; return; }
                if (answer == DialogResult.Yes && !Save()) { e.Cancel = true; return; }
            }
            try
            {
                if (!_splitLeft.Panel1Collapsed) _settings.LeftPaneWidth = _splitLeft.SplitterDistance;
                _settings.NotesHeight = Math.Max(30, _splitNotes.Height - _splitNotes.SplitterDistance - _splitNotes.SplitterWidth);
                _settings.ShowTaskPane = _taskPane.Visible;
                _settings.Save();
            }
            catch { }
        }

        // =====================================================================
        // Drucken
        // =====================================================================

        private PresentationPrinter _printer;

        private PresentationPrinter FreshPrinter()
        {
            var old = _printer;
            var p = new PresentationPrinter(_doc);
            if (old != null)
            {
                p.What = old.What; p.HandoutsPerPage = old.HandoutsPerPage; p.Frame = old.Frame; p.Grayscale = old.Grayscale;
                try { p.Document.PrinterSettings = old.Document.PrinterSettings; } catch { }
                old.Dispose();
            }
            p.CurrentIndex = _current;
            p.Title = DocumentName;
            _printer = p;
            if (old == null) FormClosed += (s, e) => { if (_printer != null) _printer.Dispose(); };
            return p;
        }

        private void PrintDialogShow()
        {
            _editor.EndTextEdit(true);
            try
            {
                var p = FreshPrinter();
                using (var dlg = new PrintOptionsDialog(p))
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    if (dlg.PreviewRequested) ShowPreview(p);
                    else p.Document.Print();
                }
            }
            catch (Exception ex) { Ui.Error(this, "Die Präsentation konnte nicht gedruckt werden (ist ein Drucker installiert?).", ex); }
        }

        private void PrintDirect()
        {
            _editor.EndTextEdit(true);
            try { FreshPrinter().Document.Print(); }
            catch (Exception ex) { Ui.Error(this, "Die Präsentation konnte nicht gedruckt werden (ist ein Drucker installiert?).", ex); }
        }

        private void PrintPreview()
        {
            _editor.EndTextEdit(true);
            try { ShowPreview(FreshPrinter()); }
            catch (Exception ex) { Ui.Error(this, "Die Seitenansicht konnte nicht angezeigt werden (ist ein Drucker installiert?).", ex); }
        }

        private void ShowPreview(PresentationPrinter p)
        {
            using (var dlg = new PrintPreviewDialog { Document = p.Document, UseAntiAlias = true, WindowState = FormWindowState.Maximized, Text = "Seitenansicht - " + DocumentName })
            {
                dlg.Icon = Icon;
                dlg.ShowDialog(this);
            }
        }
    }
}
