using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace BenteOffice.Text.Dialogs
{
    /// <summary>Extras → Wörter zählen.</summary>
    public class WordCountDialog : DialogBase
    {
        public WordCountDialog(RichTextBox rtb, int pages) : base("Wörter zählen", 300, 210, false)
        {
            bool sel = rtb.SelectionLength > 0;
            string text = sel ? rtb.SelectedText : rtb.Text;
            var stats = TextStats.Compute(text);
            AddLabel("Statistik" + (sel ? " (Markierung)" : "") + ":", 12, 10).Font = new Font(Font, FontStyle.Bold);
            string[,] rows =
            {
                { "Seiten", pages.ToString("N0") },
                { "Wörter", stats.Words.ToString("N0") },
                { "Zeichen (ohne Leerzeichen)", stats.CharsNoSpaces.ToString("N0") },
                { "Zeichen (mit Leerzeichen)", stats.Chars.ToString("N0") },
                { "Absätze", stats.Paragraphs.ToString("N0") },
                { "Zeilen", (sel ? text.Split('\n').Length : rtb.GetLineFromCharIndex(rtb.TextLength) + 1).ToString("N0") }
            };
            for (int i = 0; i < rows.GetLength(0); i++)
            {
                AddLabel(rows[i, 0], 24, 34 + i * 22);
                var v = AddLabel(rows[i, 1], 200, 34 + i * 22, 80);
                v.TextAlign = ContentAlignment.MiddleRight;
            }
        }
    }

    public struct TextStats
    {
        public int Words, Chars, CharsNoSpaces, Paragraphs;

        private static readonly Regex WordRx = new Regex(@"[\p{L}\p{N}][\p{L}\p{N}\-'’\.]*", RegexOptions.Compiled);

        public static TextStats Compute(string text)
        {
            var s = new TextStats();
            text = text ?? "";
            s.Words = WordRx.Matches(text).Count;
            int chars = 0, noSpace = 0;
            foreach (var ch in text)
            {
                if (ch == '\n' || ch == '\r') continue;
                chars++;
                if (!char.IsWhiteSpace(ch)) noSpace++;
            }
            s.Chars = chars;
            s.CharsNoSpaces = noSpace;
            s.Paragraphs = text.Split('\n').Count(l => l.Trim().Length > 0);
            return s;
        }
    }

    /// <summary>Format → Absatz.</summary>
    public class ParagraphDialog : DialogBase
    {
        private readonly ComboBox _align, _spacing;
        private readonly NumericUpDown _left, _right, _special, _before, _after, _spacingValue;
        private readonly ComboBox _specialKind;
        private const float PxPerCm = 96f / 2.54f;

        public ParagraphDialog(RichTextBoxEx rtb) : base("Absatz", 430, 330)
        {
            var g1 = AddGroup("Allgemein", 10, 8, 410, 52);
            g1.Controls.Add(new Label { Text = "Ausrichtung:", Location = new Point(10, 22), AutoSize = true });
            _align = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(110, 19), Width = 140 };
            _align.Items.AddRange(new object[] { "Links", "Zentriert", "Rechts", "Blocksatz" });
            g1.Controls.Add(_align);

            var g2 = AddGroup("Einzug", 10, 66, 410, 84);
            g2.Controls.Add(new Label { Text = "Links (cm):", Location = new Point(10, 24), AutoSize = true });
            g2.Controls.Add(new Label { Text = "Rechts (cm):", Location = new Point(10, 52), AutoSize = true });
            int first = rtb.SelectionIndent, hanging = rtb.SelectionHangingIndent;
            int leftPx = first + hanging;
            _left = Num(0, 30, (decimal)(leftPx / PxPerCm), 2, 0.25m); _left.Location = new Point(110, 21);
            _right = Num(0, 30, (decimal)(rtb.SelectionRightIndent / PxPerCm), 2, 0.25m); _right.Location = new Point(110, 49);
            g2.Controls.Add(_left); g2.Controls.Add(_right);
            g2.Controls.Add(new Label { Text = "Sondereinzug:", Location = new Point(205, 24), AutoSize = true });
            _specialKind = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(205, 49), Width = 110 };
            _specialKind.Items.AddRange(new object[] { "(ohne)", "Erste Zeile", "Hängend" });
            _special = Num(0, 30, (decimal)(Math.Abs(hanging) / PxPerCm), 2, 0.25m); _special.Location = new Point(322, 49);
            _specialKind.SelectedIndex = hanging == 0 ? 0 : hanging < 0 ? 1 : 2;
            g2.Controls.Add(_specialKind); g2.Controls.Add(_special);

            var g3 = AddGroup("Abstand", 10, 156, 410, 100);
            g3.Controls.Add(new Label { Text = "Vor (pt):", Location = new Point(10, 24), AutoSize = true });
            g3.Controls.Add(new Label { Text = "Nach (pt):", Location = new Point(10, 52), AutoSize = true });
            _before = Num(0, 500, (decimal)rtb.SelectionSpaceBefore, 0, 6); _before.Location = new Point(110, 21);
            _after = Num(0, 500, (decimal)rtb.SelectionSpaceAfter, 0, 6); _after.Location = new Point(110, 49);
            g3.Controls.Add(_before); g3.Controls.Add(_after);
            g3.Controls.Add(new Label { Text = "Zeilenabstand:", Location = new Point(205, 24), AutoSize = true });
            _spacing = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(205, 49), Width = 110 };
            _spacing.Items.AddRange(new object[] { "Einfach", "1,5 Zeilen", "Doppelt", "Mindestens", "Genau", "Mehrfach" });
            var rule = rtb.SelectionLineSpacingRule;
            _spacing.SelectedIndex = Math.Max(0, Math.Min(5, (int)rule));
            _spacingValue = Num(0, 500, (decimal)Math.Max(0, rtb.SelectionLineSpacingValue), 1, 0.5m); _spacingValue.Location = new Point(322, 49);
            if (rule < LineSpacingRule.AtLeast) _spacingValue.Value = 0;
            g3.Controls.Add(_spacing); g3.Controls.Add(_spacingValue);
            _spacing.SelectedIndexChanged += (s, e) =>
            {
                _spacingValue.Enabled = _spacing.SelectedIndex >= 3;
                if (_spacing.SelectedIndex == 5 && _spacingValue.Value == 0) _spacingValue.Value = 3;
                if ((_spacing.SelectedIndex == 3 || _spacing.SelectedIndex == 4) && _spacingValue.Value == 0) _spacingValue.Value = 12;
            };
            _spacingValue.Enabled = _spacing.SelectedIndex >= 3;

            if (rtb.SelectionJustified) _align.SelectedIndex = 3;
            else _align.SelectedIndex = rtb.SelectionAlignment == HorizontalAlignment.Center ? 1 : rtb.SelectionAlignment == HorizontalAlignment.Right ? 2 : 0;

            OkButton.Click += (s, e) => Apply(rtb);
        }

        private void Apply(RichTextBoxEx rtb)
        {
            switch (_align.SelectedIndex)
            {
                case 1: rtb.SelectionAlignment = HorizontalAlignment.Center; break;
                case 2: rtb.SelectionAlignment = HorizontalAlignment.Right; break;
                case 3: rtb.SelectionJustified = true; break;
                default: rtb.SelectionAlignment = HorizontalAlignment.Left; break;
            }
            int left = (int)Math.Round((float)_left.Value * PxPerCm);
            int special = (int)Math.Round((float)_special.Value * PxPerCm);
            int hanging = _specialKind.SelectedIndex == 1 ? -special : _specialKind.SelectedIndex == 2 ? special : 0;
            rtb.SelectionIndent = Math.Max(0, left - hanging);
            rtb.SelectionHangingIndent = hanging;
            rtb.SelectionRightIndent = (int)Math.Round((float)_right.Value * PxPerCm);
            rtb.SelectionSpaceBefore = (float)_before.Value;
            rtb.SelectionSpaceAfter = (float)_after.Value;
            var rule = (LineSpacingRule)_spacing.SelectedIndex;
            float v = (float)_spacingValue.Value;
            rtb.SetLineSpacing(rule, v);
        }
    }

    /// <summary>Einfügen → Tabelle.</summary>
    public class InsertTableDialog : DialogBase
    {
        private readonly NumericUpDown _cols, _rows;

        public InsertTableDialog() : base("Tabelle einfügen", 280, 140)
        {
            var g = AddGroup("Tabellengröße", 10, 8, 260, 82);
            g.Controls.Add(new Label { Text = "Spaltenanzahl:", Location = new Point(12, 24), AutoSize = true });
            g.Controls.Add(new Label { Text = "Zeilenanzahl:", Location = new Point(12, 52), AutoSize = true });
            _cols = Num(1, 30, 5, 0, 1); _cols.Location = new Point(150, 21);
            _rows = Num(1, 200, 2, 0, 1); _rows.Location = new Point(150, 49);
            g.Controls.Add(_cols); g.Controls.Add(_rows);
        }

        public int Columns { get { return (int)_cols.Value; } }
        public int Rows { get { return (int)_rows.Value; } }

        /// <summary>RTF-Fragment für eine Tabelle mit Rahmen über die gegebene Breite (Twips).</summary>
        public static string BuildRtf(int rows, int cols, int widthTwips)
        {
            var sb = new StringBuilder("{\\rtf1\\ansi\\deff0 ");
            int cell = widthTwips / Math.Max(1, cols);
            for (int r = 0; r < rows; r++)
            {
                sb.Append("\\trowd\\trgaph108\\trleft0");
                for (int c = 1; c <= cols; c++)
                    sb.Append("\\clbrdrt\\brdrs\\brdrw10\\clbrdrl\\brdrs\\brdrw10\\clbrdrb\\brdrs\\brdrw10\\clbrdrr\\brdrs\\brdrw10\\cellx").Append(cell * c);
                sb.Append("\\pard\\intbl ");
                for (int c = 0; c < cols; c++) sb.Append("\\cell ");
                sb.Append("\\row ");
            }
            sb.Append("\\pard\\par}");
            return sb.ToString();
        }
    }

    /// <summary>Einfügen → Datum und Uhrzeit.</summary>
    public class DateTimeDialog : DialogBase
    {
        private readonly ListBox _list;

        public DateTimeDialog() : base("Datum und Uhrzeit", 330, 300)
        {
            AddLabel("Verfügbare Formate:", 10, 6);
            _list = new ListBox { Location = new Point(10, 28), Size = new Size(310, 220), IntegralHeight = false };
            var de = new CultureInfo("de-DE");
            var now = DateTime.Now;
            string[] formats = { "d", "dddd, d. MMMM yyyy", "d. MMMM yyyy", "dd.MM.yy", "yyyy-MM-dd", "d. MMM. yy", "dd.MM.yyyy HH:mm", "dd.MM.yyyy HH:mm:ss", "HH:mm", "HH:mm:ss", "MMMM yy", "MMM. yy" };
            foreach (var f in formats) _list.Items.Add(now.ToString(f, de));
            _list.SelectedIndex = 0;
            _list.DoubleClick += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            Controls.Add(_list);
        }

        public string SelectedText { get { return _list.SelectedItem as string; } }
    }

    /// <summary>Einfügen → Symbol.</summary>
    public class SymbolDialog : DialogBase
    {
        private readonly ComboBox _font;
        private readonly FlowLayoutPanel _grid;
        private readonly Label _preview;
        private string _selected;

        private static readonly string Specials = "€£¥©®™§¶°±×÷µ¼½¾¹²³«»‹›„“”‚‘’–—…•·†‡‰←↑→↓↔⇒⇔∞≈≠≤≥√∑∏∫∂∆αβγδεπσΩ♠♣♥♦☺☼♪✓✗";

        public SymbolDialog(string currentFont) : base("Symbol", 470, 380)
        {
            AddLabel("Schriftart:", 10, 10);
            _font = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(80, 8), Width = 220 };
            _font.Items.Add("(normaler Text)");
            foreach (var f in FontFamily.Families) _font.Items.Add(f.Name);
            _font.SelectedIndex = 0;
            _grid = new FlowLayoutPanel { Location = new Point(10, 38), Size = new Size(450, 260), AutoScroll = true, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White };
            _preview = new Label { Location = new Point(10, 304), Size = new Size(60, 40), Font = new Font("Arial", 20f), TextAlign = ContentAlignment.MiddleCenter, BorderStyle = BorderStyle.FixedSingle };
            Controls.Add(_grid); Controls.Add(_font); Controls.Add(_preview);
            OkButton.Text = "Einfügen";
            _font.SelectedIndexChanged += (s, e) => Fill();
            Fill();
        }

        public string SelectedSymbol { get { return _selected; } }
        public string SelectedFont { get { return _font.SelectedIndex > 0 ? (string)_font.SelectedItem : null; } }

        private void Fill()
        {
            _grid.SuspendLayout();
            _grid.Controls.Clear();
            Font f;
            try { f = new Font(_font.SelectedIndex > 0 ? (string)_font.SelectedItem : "Arial", 12f); }
            catch { f = new Font("Arial", 12f); }
            var chars = new StringBuilder();
            chars.Append(Specials);
            for (int c = 0x21; c < 0x7F; c++) chars.Append((char)c);
            for (int c = 0xA1; c <= 0xFF; c++) if (Specials.IndexOf((char)c) < 0) chars.Append((char)c);
            foreach (var ch in chars.ToString())
            {
                var b = new Button { Text = ch.ToString(), Size = new Size(28, 28), Margin = new Padding(1), Font = f, FlatStyle = FlatStyle.Flat, UseMnemonic = false };
                b.FlatAppearance.BorderColor = Color.Silver;
                b.Click += (s, e) => { _selected = b.Text; _preview.Font = new Font(f.FontFamily, 20f); _preview.Text = b.Text; };
                b.DoubleClick += (s, e) => { _selected = b.Text; DialogResult = DialogResult.OK; Close(); };
                b.MouseDown += (s, e) => { if (e.Clicks == 2) { _selected = b.Text; DialogResult = DialogResult.OK; Close(); } };
                _grid.Controls.Add(b);
            }
            _grid.ResumeLayout();
        }
    }

    /// <summary>Format → Groß-/Kleinschreibung.</summary>
    public class ChangeCaseDialog : DialogBase
    {
        private readonly RadioButton[] _options;

        public ChangeCaseDialog() : base("Groß-/Kleinschreibung", 270, 190)
        {
            string[] labels = { "Satzanfang groß.", "kleinbuchstaben", "GROSSBUCHSTABEN", "Erster Buchstabe Im Wort Groß", "gROSS-/kLEINSCHREIBUNG umkehren" };
            _options = new RadioButton[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                _options[i] = new RadioButton { Text = labels[i], Location = new Point(16, 12 + i * 24), AutoSize = true, Checked = i == 0 };
                Controls.Add(_options[i]);
            }
        }

        public static string Convert(string s, int mode)
        {
            var de = new CultureInfo("de-DE");
            switch (mode)
            {
                case 1: return s.ToLower(de);
                case 2: return s.ToUpper(de);
                case 3:
                    {
                        var sb = new StringBuilder(s.Length);
                        bool start = true;
                        foreach (var ch in s)
                        {
                            sb.Append(start ? char.ToUpper(ch, de) : char.ToLower(ch, de));
                            start = !char.IsLetterOrDigit(ch);
                        }
                        return sb.ToString();
                    }
                case 4:
                    {
                        var sb = new StringBuilder(s.Length);
                        foreach (var ch in s) sb.Append(char.IsUpper(ch) ? char.ToLower(ch, de) : char.ToUpper(ch, de));
                        return sb.ToString();
                    }
                default:
                    {
                        var sb = new StringBuilder(s.Length);
                        bool start = true;
                        foreach (var ch in s)
                        {
                            if (char.IsLetter(ch)) { sb.Append(start ? char.ToUpper(ch, de) : char.ToLower(ch, de)); start = false; }
                            else { sb.Append(ch); if (ch == '.' || ch == '!' || ch == '?' || ch == '\n') start = true; }
                        }
                        return sb.ToString();
                    }
            }
        }

        public int Mode
        {
            get
            {
                for (int i = 0; i < _options.Length; i++) if (_options[i].Checked) return i;
                return 0;
            }
        }
    }

    /// <summary>Format → Nummerierung und Aufzählungszeichen.</summary>
    public class NumberingDialog : DialogBase
    {
        private readonly ListBox _list;

        public NumberingDialog(ListNumbering current) : base("Nummerierung und Aufzählungszeichen", 330, 260)
        {
            AddLabel("Format auswählen:", 10, 6);
            _list = new ListBox { Location = new Point(10, 28), Size = new Size(310, 180), IntegralHeight = false, Font = new Font("Tahoma", 10f) };
            _list.Items.AddRange(new object[] { "Ohne", "•  Aufzählungszeichen", "1.  2.  3.  Nummerierung", "a.  b.  c.  Kleinbuchstaben", "A.  B.  C.  Großbuchstaben", "i.  ii.  iii.  Römisch klein", "I.  II.  III.  Römisch groß" });
            _list.SelectedIndex = (int)current;
            _list.DoubleClick += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            Controls.Add(_list);
        }

        public ListNumbering Selected { get { return (ListNumbering)Math.Max(0, _list.SelectedIndex); } }
    }

    /// <summary>Ansicht → Zoom.</summary>
    public class ZoomDialog : DialogBase
    {
        private readonly NumericUpDown _percent;

        public ZoomDialog(int current) : base("Zoom", 260, 210)
        {
            var g = AddGroup("Zoom", 10, 8, 240, 150);
            int[] presets = { 200, 150, 100, 75, 50 };
            for (int i = 0; i < presets.Length; i++)
            {
                int p = presets[i];
                var rb = new RadioButton { Text = p + " %", Location = new Point(14, 20 + i * 24), AutoSize = true, Checked = p == current };
                rb.CheckedChanged += (s, e) => { if (rb.Checked) _percent.Value = p; };
                g.Controls.Add(rb);
            }
            g.Controls.Add(new Label { Text = "Prozent:", Location = new Point(120, 23), AutoSize = true });
            _percent = Num(10, 500, current, 0, 10);
            _percent.Location = new Point(120, 42);
            g.Controls.Add(_percent);
        }

        public int Percent { get { return (int)_percent.Value; } }
    }

    /// <summary>Extras → Optionen.</summary>
    public class OptionsDialog : DialogBase
    {
        private readonly ComboBox _font;
        private readonly NumericUpDown _size, _recent;
        private readonly CheckBox _taskPane, _ruler, _urls;

        public OptionsDialog(TextSettings s) : base("Optionen", 380, 260)
        {
            var g1 = AddGroup("Standardschrift für neue Dokumente", 10, 8, 360, 60);
            _font = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(12, 24), Width = 230 };
            foreach (var f in FontFamily.Families) _font.Items.Add(f.Name);
            _font.SelectedItem = s.DefaultFont;
            if (_font.SelectedIndex < 0 && _font.Items.Count > 0) _font.SelectedIndex = 0;
            _size = Num(6, 72, (decimal)s.DefaultSize, 1, 1); _size.Location = new Point(250, 24);
            g1.Controls.Add(_font); g1.Controls.Add(_size);

            var g2 = AddGroup("Allgemein", 10, 74, 360, 140);
            _taskPane = new CheckBox { Text = "Aufgabenbereich beim Start anzeigen", Location = new Point(12, 22), AutoSize = true, Checked = s.ShowTaskPane };
            _ruler = new CheckBox { Text = "Lineal anzeigen", Location = new Point(12, 46), AutoSize = true, Checked = s.ShowRuler };
            _urls = new CheckBox { Text = "Internetadressen automatisch erkennen", Location = new Point(12, 70), AutoSize = true, Checked = s.DetectUrls };
            g2.Controls.Add(new Label { Text = "Liste zuletzt verwendeter Dateien:", Location = new Point(12, 100), AutoSize = true });
            _recent = Num(0, 9, s.RecentCount, 0, 1); _recent.Location = new Point(210, 97); _recent.Width = 50;
            g2.Controls.AddRange(new Control[] { _taskPane, _ruler, _urls, _recent });

            OkButton.Click += (sender, e) =>
            {
                s.DefaultFont = (string)_font.SelectedItem ?? s.DefaultFont;
                s.DefaultSize = (float)_size.Value;
                s.ShowTaskPane = _taskPane.Checked;
                s.ShowRuler = _ruler.Checked;
                s.DetectUrls = _urls.Checked;
                s.RecentCount = (int)_recent.Value;
                s.Save();
            };
        }
    }
}
