using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using BenteOffice.Presentation.IO;
using BenteOffice.Presentation.Model;
using LE = BenteOffice.Presentation.Model.LayoutEngine;
using BenteOffice.Presentation.Rendering;

namespace BenteOffice.Presentation.UI
{
    /// <summary>Formatierungszustand für die Symbolleisten.</summary>
    public sealed class FormatState
    {
        public string Font;
        public float Size;
        public bool Bold, Italic, Underline;
        public Color Color = Color.Empty;
        public TextAlign Align = TextAlign.Left;
        public BulletStyle Bullet = BulletStyle.None;
    }

    public partial class SlideEditor
    {
        private RichTextBox _rtb;
        private bool _editing;
        private ShapeElement _editElement;
        private string _editOriginal;
        private List<TextParagraph> _origParagraphs;
        private readonly HashSet<int> _justify = new HashSet<int>();
        private readonly HashSet<int> _numbered = new HashSet<int>();
        private bool _loading;
        private int _contentHeight;

        public static readonly float[] FontSteps = { 8, 9, 10, 10.5f, 11, 12, 14, 16, 18, 20, 24, 28, 32, 36, 40, 44, 48, 54, 60, 66, 72, 80, 88, 96 };

        public bool IsEditingText { get { return _editing; } }
        public ShapeElement EditingElement { get { return _editElement; } }
        public RichTextBox TextEditor { get { return _rtb; } }

        private void InitTextEditing()
        {
            _rtb = new RichTextBox
            {
                BorderStyle = BorderStyle.None,
                ScrollBars = RichTextBoxScrollBars.None,
                Multiline = true,
                AcceptsTab = true,
                DetectUrls = false,
                Visible = false,
                WordWrap = true,
                HideSelection = false,
                ShortcutsEnabled = true
            };
            _rtb.ContentsResized += (s, e) =>
            {
                if (!_editing) return;
                _contentHeight = e.NewRectangle.Height;
                PositionTextBox();
                LiveGrow();
            };
            _rtb.KeyDown += RtbKeyDown;
            _rtb.SelectionChanged += (s, e) => { if (!_loading) RaiseTextSelection(); };
            _rtb.TextChanged += (s, e) => { if (!_loading && _editing) { EstimateContentHeight(); PositionTextBox(); LiveGrow(); } };
            Controls.Add(_rtb);
        }

        private void RaiseTextSelection()
        {
            var h = TextSelectionChanged; if (h != null) h(this, EventArgs.Empty);
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        private const int EM_REQUESTRESIZE = 0x0400 + 65;

        private void RequestResize()
        {
            try { if (_rtb.IsHandleCreated) SendMessage(_rtb.Handle, EM_REQUESTRESIZE, IntPtr.Zero, IntPtr.Zero); }
            catch { }
        }

        private static int Px(float pt) { return (int)Math.Round(pt * 96f / 72f); }

        private static string Serialize(ShapeElement s)
        {
            return BpxFormat.ElementToXml(s, null, false).ToString();
        }

        private Color EditBackColor(ShapeElement s)
        {
            Color c;
            if (!s.FillColor.IsEmpty) c = s.FillColor;
            else if (_cache != null && _slide != null)
            {
                // Hintergrundfarbe unter dem Textfeld aus dem Folienbild übernehmen
                try
                {
                    var r = ToScreen(SlideRenderer.TextRect(s));
                    var sr = SlideRect;
                    int x = (int)Math.Max(0, Math.Min(_cache.Width - 1, r.X + r.Width / 2 - sr.X));
                    int y = (int)Math.Max(0, Math.Min(_cache.Height - 1, r.Y + Math.Min(r.Height / 2, 6) - sr.Y));
                    c = _cache.GetPixel(x, y);
                }
                catch { c = _slide.Design.AverageBack(_slide.Background); }
            }
            else c = _slide.Design.AverageBack(_slide.Background);
            return Color.FromArgb(255, c.R, c.G, c.B);
        }

        /// <summary>Beginnt die Textbearbeitung direkt auf der Folie.</summary>
        public void BeginTextEdit(ShapeElement s, bool selectAll, Point? click, bool caretAtEnd = false)
        {
            if (s == null || !s.CanHoldText || _slide == null) return;
            if (_editing && ReferenceEquals(_editElement, s)) return;
            EndTextEdit(true);
            Tool = EditorTool.Select;
            if (!(_selection.Count == 1 && ReferenceEquals(_selection[0], s))) SelectOnly(s);
            EnsureCache(SlideRect);
            _rtb.BackColor = EditBackColor(s);

            _editElement = s;
            _editing = true;
            _editOriginal = Serialize(s);
            _origParagraphs = s.Paragraphs.Select(p => p.Clone()).ToList();
            BeginChange("Text bearbeiten");
            // erst sichtbar machen (Fensterhandle vorhanden), dann Inhalt und Formate laden
            _contentHeight = 0;
            PositionTextBox();
            _rtb.Visible = true;
            _rtb.CreateControl();
            LoadEditor(s);
            EstimateContentHeight();
            PositionTextBox();
            _rtb.Focus();
            RequestResize();

            if (selectAll) _rtb.SelectAll();
            else if (click.HasValue)
            {
                var p = _rtb.PointToClient(PointToScreen(click.Value));
                int idx = _rtb.GetCharIndexFromPosition(p);
                var last = _rtb.GetPositionFromCharIndex(Math.Max(0, _rtb.TextLength - 1));
                if (p.Y > last.Y + _rtb.Font.Height * 2 || idx < 0) idx = _rtb.TextLength;
                _rtb.Select(Math.Max(0, Math.Min(idx, _rtb.TextLength)), 0);
            }
            else _rtb.Select(caretAtEnd ? _rtb.TextLength : 0, 0);
            InvalidateCache();
            RaiseTextSelection();
        }

        private void LoadEditor(ShapeElement s)
        {
            _loading = true;
            try
            {
                var design = _slide.Design;
                _rtb.ZoomFactor = 1f;
                _rtb.Clear();
                _rtb.WordWrap = s.WordWrap;
                _justify.Clear();
                _numbered.Clear();
                var paras = s.Paragraphs.Count > 0 ? s.Paragraphs : new List<TextParagraph> { new TextParagraph("") };
                _rtb.Text = string.Join("\n", paras.Select(p => p.Text.Replace("\v", " ").Replace("\r", "")));
                int pos = 0;
                for (int i = 0; i < paras.Count; i++)
                {
                    var p = paras[i];
                    int start = pos;
                    if (p.Align == TextAlign.Justify) _justify.Add(i);
                    if (LE.EffectiveBullet(s, p) == BulletStyle.Number) _numbered.Add(i);
                    var firstRun = p.Runs.FirstOrDefault(r => r.Text.Length > 0) ?? p.Runs.FirstOrDefault();
                    foreach (var r in p.Runs)
                    {
                        int len = r.Text.Replace("\r", "").Length;
                        if (len == 0) continue;
                        _rtb.Select(pos, len);
                        ApplyFormatToRtb(LE.Resolve(design, s, p, r));
                        pos += len;
                    }
                    // Absatzmarke (bzw. Einfügemarke am Ende) wie der erste Abschnitt formatieren
                    var ff = LE.Resolve(design, s, p, firstRun);
                    _rtb.Select(pos, i < paras.Count - 1 ? 1 : 0);
                    ApplyFormatToRtb(ff);

                    _rtb.Select(start, Math.Max(0, pos - start));
                    _rtb.SelectionAlignment = p.Align == TextAlign.Center ? HorizontalAlignment.Center : p.Align == TextAlign.Right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                    var bullet = LE.EffectiveBullet(s, p);
                    float indent = p.Level * LE.LevelIndent;
                    _rtb.SelectionBullet = bullet != BulletStyle.None;
                    _rtb.SelectionIndent = Px(indent);
                    if (bullet != BulletStyle.None) _rtb.BulletIndent = Px(Math.Max(ff.Size * 0.85f, 18f));
                    pos += 1;
                }
                _rtb.Select(0, 0);
                _rtb.ClearUndo();
                _rtb.ZoomFactor = Math.Max(0.016f, Math.Min(63f, PixelScale * 0.75f));
            }
            finally { _loading = false; }
        }

        /// <summary>Ersatzschrift (vom System eingesetzter Name) → angeforderter Schriftname.</summary>
        private static readonly Dictionary<string, string> FontAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private void ApplyFormatToRtb(ResolvedFormat f)
        {
            Font font;
            try { font = new Font(f.Font, Math.Max(1f, f.Size), f.Style); }
            catch { font = new Font(FontFamily.GenericSansSerif, Math.Max(1f, f.Size), f.Style); }
            if (!string.IsNullOrEmpty(f.Font) && !string.Equals(font.Name, f.Font, StringComparison.OrdinalIgnoreCase))
                FontAliases[font.Name] = f.Font;
            _rtb.SelectionFont = font;
            _rtb.SelectionColor = Color.FromArgb(255, f.Color);
        }

        private static ResolvedFormat FromRtb(Font font, Color color, ResolvedFormat fallback)
        {
            var f = fallback;
            if (font != null)
            {
                string requested;
                f.Font = FontAliases.TryGetValue(font.Name, out requested) ? requested : font.Name;
                f.Size = (float)Math.Round(font.SizeInPoints * 2, MidpointRounding.AwayFromZero) / 2f;
                f.Bold = font.Bold;
                f.Italic = font.Italic;
                f.Underline = font.Underline;
            }
            if (!color.IsEmpty) f.Color = Color.FromArgb(color.R, color.G, color.B);
            return f;
        }

        private List<TextParagraph> ReadEditor(ShapeElement s)
        {
            var design = _slide.Design;
            var result = new List<TextParagraph>();
            var text = _rtb.Text.Replace("\r\n", "\n").Replace("\r", "\n");
            var lines = text.Split('\n');
            int pos = 0;
            int levelPx = Math.Max(1, Px(LE.LevelIndent));
            var defaultBullet = LE.IsBodyLike(s) ? BulletStyle.Bullet : BulletStyle.None;
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                var p = new TextParagraph();
                _rtb.Select(pos, line.Length);
                var align = _rtb.SelectionAlignment;
                p.Align = align == HorizontalAlignment.Center ? TextAlign.Center : align == HorizontalAlignment.Right ? TextAlign.Right : (_justify.Contains(i) ? TextAlign.Justify : TextAlign.Left);
                bool bullet = _rtb.SelectionBullet;
                p.Level = Math.Max(0, Math.Min(8, (int)Math.Round(_rtb.SelectionIndent / (double)levelPx)));
                var style = bullet ? (_numbered.Contains(i) ? BulletStyle.Number : BulletStyle.Bullet) : BulletStyle.None;
                p.Bullet = style == defaultBullet ? (BulletStyle?)null : style;

                var fallback = LE.Defaults(design, s, p.Level);
                if (line.Length == 0)
                {
                    var f = FromRtb(_rtb.SelectionFont, _rtb.SelectionColor, fallback);
                    var r = new TextRun();
                    LE.Store(design, s, p.Level, r, f);
                    p.Runs.Add(r);
                }
                else
                {
                    var whole = _rtb.SelectionFont;
                    var wholeColor = _rtb.SelectionColor;
                    if (whole != null && !wholeColor.IsEmpty)
                    {
                        var r = new TextRun(line);
                        LE.Store(design, s, p.Level, r, FromRtb(whole, wholeColor, fallback));
                        p.Runs.Add(r);
                    }
                    else
                    {
                        for (int j = 0; j < line.Length; j++)
                        {
                            _rtb.Select(pos + j, 1);
                            var f = FromRtb(_rtb.SelectionFont, _rtb.SelectionColor, fallback);
                            var r = new TextRun(line[j].ToString());
                            LE.Store(design, s, p.Level, r, f);
                            p.Runs.Add(r);
                        }
                    }
                }
                p.Normalize();
                result.Add(p);
                pos += line.Length + 1;
            }
            return result;
        }

        /// <summary>Beendet die Textbearbeitung und übernimmt den Text (oder verwirft ihn).</summary>
        public void EndTextEdit(bool commit)
        {
            if (!_editing) return;
            var s = _editElement;
            bool changed = false;
            if (commit && _slide != null && _slide.Elements.Contains(s))
            {
                var paras = ReadEditor(s);
                var probe = (ShapeElement)s.Clone();
                probe.Paragraphs = paras;
                if (Serialize(probe) != _editOriginal)
                {
                    s.Paragraphs = paras;
                    changed = true;
                }
            }
            else if (!commit) s.Paragraphs = _origParagraphs;

            _editing = false;
            _editElement = null;
            _rtb.Visible = false;
            bool hadFocus = _rtb.Focused;

            bool removeEmpty = s.Placeholder == PlaceholderKind.None && s.Kind == ShapeKind.TextBox && !s.HasText && _slide != null && _slide.Elements.Contains(s);
            if (removeEmpty)
            {
                _slide.Elements.Remove(s);
                _selection.Remove(s);
                changed = true;
            }
            if (changed)
            {
                if (s.AutoGrow) FitAutoGrow(s);
                EndChange();
            }
            else AbortChange();
            if (hadFocus) Focus();
            InvalidateCache();
            RaiseSelectionChanged();
        }

        private void EstimateContentHeight()
        {
            if (!_editing || _slide == null) return;
            try
            {
                var paras = ReadEditorQuick();
                var probe = (ShapeElement)_editElement.Clone();
                probe.Paragraphs = paras;
                float h = SlideRenderer.MeasureTextHeight(_slide.Design, probe, probe.Bounds.Width) - 2 * SlideRenderer.InsetY;
                _contentHeight = (int)Math.Ceiling(h * PixelScale) + 2;
            }
            catch { }
        }

        /// <summary>Grobe Rücklesung (nur Text und Ebenen) für die Höhenschätzung.</summary>
        private List<TextParagraph> ReadEditorQuick()
        {
            var lines = _rtb.Text.Replace("\r", "").Split('\n');
            var res = new List<TextParagraph>();
            for (int i = 0; i < lines.Length; i++)
            {
                var src = _editElement.Paragraphs.Count > 0 ? _editElement.Paragraphs[Math.Min(i, _editElement.Paragraphs.Count - 1)] : new TextParagraph();
                var p = src.Clone();
                var run = p.Runs.FirstOrDefault(r => r.Text.Length > 0) ?? p.Runs.FirstOrDefault() ?? new TextRun();
                run = run.Clone();
                run.Text = lines[i];
                p.Runs = new List<TextRun> { run };
                res.Add(p);
            }
            return res;
        }

        private void PositionTextBox()
        {
            if (!_editing || _editElement == null || _slide == null) return;
            var tr = ToScreen(SlideRenderer.TextRect(_editElement));
            int ch = Math.Max(_contentHeight, (int)(_rtb.Font.Height * PixelScale));
            float top = tr.Top, height = Math.Max(tr.Height, ch);
            if (ch < tr.Height)
            {
                if (_editElement.Anchor == VerticalAnchor.Middle) { top = tr.Top + (tr.Height - ch) / 2; height = ch; }
                else if (_editElement.Anchor == VerticalAnchor.Bottom) { top = tr.Bottom - ch; height = ch; }
                else height = Math.Max(ch, tr.Height);
            }
            var b = new Rectangle((int)Math.Round(tr.X), (int)Math.Round(top), Math.Max(8, (int)Math.Round(tr.Width) + 2), Math.Max(8, (int)Math.Ceiling(height) + 2));
            if (_rtb.Bounds != b) _rtb.Bounds = b;
        }

        private void LiveGrow()
        {
            var s = _editElement;
            if (s == null || !s.AutoGrow) return;
            float h = _contentHeight / PixelScale + 2 * SlideRenderer.InsetY;
            if (Math.Abs(h - s.Bounds.Height) > 0.5f)
            {
                s.Bounds = new RectangleF(s.Bounds.X, s.Bounds.Y, s.Bounds.Width, Math.Max(10, h));
                PositionTextBox();
                Invalidate();
            }
        }

        private void RtbKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                EndTextEdit(true);
                Focus();
                e.Handled = e.SuppressKeyPress = true;
                return;
            }
            if (e.KeyCode == Keys.Tab && !e.Control && !e.Alt)
            {
                var s = _editElement;
                bool multi = _rtb.SelectedText.Contains("\n");
                if (s != null && (LE.IsBodyLike(s) || _rtb.SelectionBullet || multi || CaretAtParagraphStart()))
                {
                    ChangeLevelInEditor(e.Shift ? -1 : 1);
                    e.Handled = e.SuppressKeyPress = true;
                }
            }
            if (e.Alt && e.Shift && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right))
            {
                ChangeLevelInEditor(e.KeyCode == Keys.Left ? -1 : 1);
                e.Handled = e.SuppressKeyPress = true;
            }
        }

        private bool CaretAtParagraphStart()
        {
            int pos = _rtb.SelectionStart;
            return pos == 0 || (pos <= _rtb.TextLength && _rtb.Text[pos - 1] == '\n');
        }

        /// <summary>Absätze, die von der aktuellen Markierung im Editor berührt werden (Index, Start, Länge).</summary>
        private List<Tuple<int, int, int>> SelectedEditorParagraphs()
        {
            var text = _rtb.Text;
            int selStart = _rtb.SelectionStart, selEnd = selStart + _rtb.SelectionLength;
            var list = new List<Tuple<int, int, int>>();
            int pos = 0, idx = 0;
            foreach (var line in text.Split('\n'))
            {
                int end = pos + line.Length;
                if (end >= selStart && pos <= selEnd) list.Add(Tuple.Create(idx, pos, line.Length));
                if (pos > selEnd) break;
                pos = end + 1;
                idx++;
            }
            return list;
        }

        private void WithEditorParagraphs(Action<int, int, int> action)
        {
            int ss = _rtb.SelectionStart, sl = _rtb.SelectionLength;
            _loading = true;
            try
            {
                foreach (var p in SelectedEditorParagraphs())
                {
                    _rtb.Select(p.Item2, p.Item3);
                    action(p.Item1, p.Item2, p.Item3);
                }
            }
            finally
            {
                _rtb.Select(ss, sl);
                _loading = false;
            }
            EstimateContentHeight();
            PositionTextBox();
            RaiseTextSelection();
        }

        private void ChangeLevelInEditor(int delta)
        {
            var s = _editElement;
            if (s == null) return;
            int levelPx = Math.Max(1, Px(LE.LevelIndent));
            var design = _slide.Design;
            WithEditorParagraphs((idx, start, len) =>
            {
                int oldLevel = Math.Max(0, Math.Min(8, (int)Math.Round(_rtb.SelectionIndent / (double)levelPx)));
                int newLevel = Math.Max(0, Math.Min(8, oldLevel + delta));
                if (newLevel == oldLevel) return;
                bool bullet = _rtb.SelectionBullet;
                _rtb.SelectionIndent = newLevel * levelPx;
                if (bullet) _rtb.SelectionBullet = true;
                if (LE.IsBodyLike(s))
                {
                    float oldSize = LE.Defaults(design, s, oldLevel).Size, newSize = LE.Defaults(design, s, newLevel).Size;
                    for (int j = 0; j <= len; j++)
                    {
                        if (start + j > _rtb.TextLength) break;
                        _rtb.Select(start + j, j < len ? 1 : 0);
                        var f = _rtb.SelectionFont;
                        if (f != null && Math.Abs(f.SizeInPoints - oldSize) < 0.3f)
                            _rtb.SelectionFont = new Font(f.FontFamily, newSize, f.Style);
                    }
                }
            });
        }

        // =====================================================================
        // Formatierung (Bearbeitungsmodus und markierte Objekte)
        // =====================================================================

        public FormatState CurrentFormat()
        {
            try { return CurrentFormatCore(); }
            catch { return null; }
        }

        private FormatState CurrentFormatCore()
        {
            if (_slide == null) return null;
            if (_editing)
            {
                var st = new FormatState();
                var f = _rtb.SelectionFont;
                if (f != null)
                {
                    st.Font = f.Name; st.Size = (float)Math.Round(f.SizeInPoints * 2) / 2f;
                    st.Bold = f.Bold; st.Italic = f.Italic; st.Underline = f.Underline;
                }
                st.Color = _rtb.SelectionColor;
                var a = _rtb.SelectionAlignment;
                var paras = SelectedEditorParagraphs();
                int pi = paras.Count > 0 ? paras[0].Item1 : 0;
                st.Align = a == HorizontalAlignment.Center ? TextAlign.Center : a == HorizontalAlignment.Right ? TextAlign.Right : _justify.Contains(pi) ? TextAlign.Justify : TextAlign.Left;
                st.Bullet = _rtb.SelectionBullet ? (_numbered.Contains(pi) ? BulletStyle.Number : BulletStyle.Bullet) : BulletStyle.None;
                return st;
            }
            var sh = _selection.OfType<ShapeElement>().FirstOrDefault(s => s.CanHoldText);
            if (sh == null) return null;
            var p = sh.Paragraphs.FirstOrDefault() ?? new TextParagraph();
            var run = p.Runs.FirstOrDefault(r => r.Text.Length > 0) ?? p.Runs.FirstOrDefault();
            var rf = LE.Resolve(_slide.Design, sh, p, run);
            return new FormatState
            {
                Font = rf.Font, Size = rf.Size, Bold = rf.Bold, Italic = rf.Italic, Underline = rf.Underline, Color = rf.Color,
                Align = p.Align, Bullet = LE.EffectiveBullet(sh, p)
            };
        }

        /// <summary>Ändert die Zeichenformatierung der Markierung im Text bzw. aller markierten Textobjekte.</summary>
        public void ApplyCharFormat(string description, Func<ResolvedFormat, ResolvedFormat> change)
        {
            if (_slide == null) return;
            if (_editing)
            {
                var design = _slide.Design;
                var fallback = LE.Defaults(design, _editElement, 0);
                int ss = _rtb.SelectionStart, sl = _rtb.SelectionLength;
                _loading = true;
                try
                {
                    if (sl == 0)
                    {
                        ApplyFormatToRtb(change(FromRtb(_rtb.SelectionFont, _rtb.SelectionColor, fallback)));
                    }
                    else
                    {
                        int i = ss;
                        while (i < ss + sl)
                        {
                            // gleichartig formatierte Folge bestimmen
                            _rtb.Select(i, 1);
                            var f0 = _rtb.SelectionFont; var c0 = _rtb.SelectionColor;
                            int j = i + 1;
                            while (j < ss + sl)
                            {
                                _rtb.Select(j, 1);
                                var f1 = _rtb.SelectionFont; var c1 = _rtb.SelectionColor;
                                if (f1 == null || f0 == null || !f1.Equals(f0) || c1.ToArgb() != c0.ToArgb()) break;
                                j++;
                            }
                            _rtb.Select(i, j - i);
                            ApplyFormatToRtb(change(FromRtb(f0, c0, fallback)));
                            i = j;
                        }
                    }
                }
                finally
                {
                    _rtb.Select(ss, sl);
                    _loading = false;
                }
                EstimateContentHeight();
                PositionTextBox();
                LiveGrow();
                RaiseTextSelection();
                _rtb.Focus();
                return;
            }
            var targets = _selection.OfType<ShapeElement>().Where(s => s.CanHoldText).ToList();
            if (targets.Count == 0) return;
            BeginChange(description);
            foreach (var s in targets)
            {
                if (s.Paragraphs.Count == 0) s.Paragraphs.Add(new TextParagraph(""));
                foreach (var p in s.Paragraphs)
                    foreach (var r in p.Runs)
                        LE.Store(_slide.Design, s, p.Level, r, change(LE.Resolve(_slide.Design, s, p, r)));
                FitAutoGrow(s);
            }
            EndChange();
        }

        public void ToggleStyle(FontStyle style)
        {
            var cur = CurrentFormat();
            bool on = cur == null || !(style == FontStyle.Bold ? cur.Bold : style == FontStyle.Italic ? cur.Italic : cur.Underline);
            ApplyCharFormat(style == FontStyle.Bold ? "Fett" : style == FontStyle.Italic ? "Kursiv" : "Unterstrichen", f =>
            {
                if (style == FontStyle.Bold) f.Bold = on;
                else if (style == FontStyle.Italic) f.Italic = on;
                else f.Underline = on;
                return f;
            });
        }

        public void ApplyFontName(string name)
        {
            ApplyCharFormat("Schriftart", f => { f.Font = name; return f; });
        }

        public void ApplyFontSize(float size)
        {
            ApplyCharFormat("Schriftgrad", f => { f.Size = size; return f; });
        }

        public void ApplyTextColor(Color c)
        {
            ApplyCharFormat("Schriftfarbe", f => { f.Color = c; return f; });
        }

        public void GrowFont(bool up)
        {
            ApplyCharFormat(up ? "Schriftgrad vergrößern" : "Schriftgrad verkleinern", f =>
            {
                float next = f.Size;
                if (up) { next = FontSteps.FirstOrDefault(v => v > f.Size + 0.01f); if (next <= 0) next = f.Size + 8; }
                else { next = FontSteps.LastOrDefault(v => v < f.Size - 0.01f); if (next <= 0) next = Math.Max(1, f.Size - 1); }
                f.Size = next;
                return f;
            });
        }

        public void SetAlignment(TextAlign align)
        {
            if (_editing)
            {
                WithEditorParagraphs((idx, start, len) =>
                {
                    _rtb.SelectionAlignment = align == TextAlign.Center ? HorizontalAlignment.Center : align == TextAlign.Right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                    if (align == TextAlign.Justify) _justify.Add(idx); else _justify.Remove(idx);
                });
                _rtb.Focus();
                return;
            }
            var targets = _selection.OfType<ShapeElement>().Where(s => s.CanHoldText).ToList();
            if (targets.Count == 0) return;
            BeginChange("Ausrichtung");
            foreach (var s in targets) foreach (var p in s.Paragraphs) p.Align = align;
            EndChange();
        }

        public void ToggleBullets(BulletStyle style)
        {
            if (_editing)
            {
                var cur = CurrentFormat();
                bool on = cur == null || cur.Bullet != style;
                var s = _editElement;
                WithEditorParagraphs((idx, start, len) =>
                {
                    _rtb.SelectionBullet = on;
                    if (on)
                    {
                        var f = _rtb.SelectionFont;
                        _rtb.BulletIndent = Px(Math.Max((f != null ? f.SizeInPoints : 18f) * 0.85f, 18f));
                    }
                    if (on && style == BulletStyle.Number) _numbered.Add(idx); else _numbered.Remove(idx);
                });
                _rtb.Focus();
                return;
            }
            var targets = _selection.OfType<ShapeElement>().Where(s => s.CanHoldText).ToList();
            if (targets.Count == 0) return;
            bool allOn = targets.All(s => s.Paragraphs.All(p => LE.EffectiveBullet(s, p) == style));
            BeginChange(style == BulletStyle.Number ? "Nummerierung" : "Aufzählungszeichen");
            foreach (var s in targets)
                foreach (var p in s.Paragraphs)
                {
                    var wanted = allOn ? BulletStyle.None : style;
                    var def = LE.IsBodyLike(s) ? BulletStyle.Bullet : BulletStyle.None;
                    p.Bullet = wanted == def ? (BulletStyle?)null : wanted;
                }
            foreach (var s in targets) FitAutoGrow(s);
            EndChange();
        }

        public void ChangeLevel(int delta)
        {
            if (_editing) { ChangeLevelInEditor(delta); _rtb.Focus(); return; }
            var targets = _selection.OfType<ShapeElement>().Where(s => s.CanHoldText).ToList();
            if (targets.Count == 0) return;
            BeginChange(delta > 0 ? "Tiefer stufen" : "Höher stufen");
            foreach (var s in targets)
            {
                foreach (var p in s.Paragraphs) p.Level = Math.Max(0, Math.Min(8, p.Level + delta));
                FitAutoGrow(s);
            }
            EndChange();
        }

        /// <summary>Fügt Text an der Einfügemarke ein (oder als neues Textfeld).</summary>
        public void InsertText(string text, string description)
        {
            if (string.IsNullOrEmpty(text) || _slide == null) return;
            if (_editing)
            {
                _rtb.SelectedText = text.Replace("\r\n", "\n");
                _rtb.Focus();
                return;
            }
            var sh = SingleTextShape;
            if (sh != null)
            {
                BeginTextEdit(sh, false, null, true);
                _rtb.SelectedText = text.Replace("\r\n", "\n");
                return;
            }
            var box = new ShapeElement { Kind = ShapeKind.TextBox, AutoGrow = true, WordWrap = true };
            box.SetPlainText(text);
            float w = Math.Min(_doc.Width * 0.8f, Math.Max(120, SlideRenderer.MeasureTextWidth(_slide.Design, box) + 4));
            box.Bounds = new RectangleF((_doc.Width - w) / 2, _doc.Height * 0.4f, w, 30);
            FitAutoGrow(box);
            InsertElement(box, description);
        }

        public void EditorCopy() { if (_editing) _rtb.Copy(); }
        public void EditorCut() { if (_editing) _rtb.Cut(); }

        public void EditorPaste()
        {
            if (!_editing) return;
            try
            {
                if (Clipboard.ContainsText()) _rtb.SelectedText = Clipboard.GetText().Replace("\r\n", "\n");
            }
            catch { }
        }

        public bool EditorUndo()
        {
            if (!_editing) return false;
            if (_rtb.CanUndo) { _rtb.Undo(); return true; }
            return false;
        }
    }
}
