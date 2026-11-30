using System;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Calc.Engine;
using BenteOffice.Calc.Model;
using BenteOffice.Common.Controls;

namespace BenteOffice.Calc.UI
{
    public enum BorderPreset { Unchanged, None, Outline, All, Custom }

    /// <summary>Dialog "Zellen formatieren" (Strg+1).</summary>
    public class FormatCellsDialog : OfficeForm
    {
        private readonly CellStyle _orig;
        private readonly object _sample;

        private bool _numDirty, _alignDirty, _fontDirty, _fillDirty;
        private BorderPreset _borderPreset = BorderPreset.Unchanged;

        // Zahlen
        private ListBox _category;
        private NumericUpDown _decimals;
        private CheckBox _thousands;
        private ComboBox _dateFormats;
        private TextBox _customFormat;
        private Label _numPreview;
        private Label _decLabel;
        // Ausrichtung
        private ComboBox _hAlign, _vAlign;
        private CheckBox _wrap;
        // Schrift
        private ListBox _fontList, _styleList, _sizeList;
        private CheckBox _underline;
        private Button _fontColor;
        private Color _fontColorValue;
        private Label _fontPreview;
        // Rahmen
        private CheckBox _bTop, _bBottom, _bLeft, _bRight;
        private Panel _borderPreview;
        // Muster
        private Color _fill;
        private Panel _fillPreview;

        private string _numberFormat;
        private Font _previewFont;

        public FormatCellsDialog(CellStyle current, object sample, int initialTab = 0)
        {
            _orig = current;
            _sample = sample is double ? sample : 1234.5678;
            _numberFormat = current.NumberFormat;
            _fontColorValue = current.ForeColor;
            _fill = current.BackColor;

            Text = "Zellen formatieren";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(470, 400);

            var tabs = new TabControl { Location = new Point(8, 8), Size = new Size(454, 350) };
            tabs.TabPages.Add(BuildNumberTab());
            tabs.TabPages.Add(BuildAlignTab());
            tabs.TabPages.Add(BuildFontTab());
            tabs.TabPages.Add(BuildBorderTab());
            tabs.TabPages.Add(BuildFillTab());
            tabs.SelectedIndex = Math.Max(0, Math.Min(4, initialTab));

            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(300, 366), Size = new Size(75, 24) };
            var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, Location = new Point(386, 366), Size = new Size(75, 24) };
            AcceptButton = ok; CancelButton = cancel;
            Controls.AddRange(new Control[] { tabs, ok, cancel });
            LoadNumberState();
        }

        // ================= Ergebnis =================

        public BorderPreset BorderMode { get { return _borderPreset; } }

        public Borders CustomBorders
        {
            get
            {
                var b = Borders.None;
                if (_bTop.Checked) b |= Borders.Top;
                if (_bBottom.Checked) b |= Borders.Bottom;
                if (_bLeft.Checked) b |= Borders.Left;
                if (_bRight.Checked) b |= Borders.Right;
                return b;
            }
        }

        /// <summary>Wendet die geänderten Eigenschaften auf ein bestehendes Format an.</summary>
        public CellStyle Apply(CellStyle st)
        {
            if (_numDirty) st = st.WithNumberFormat(_numberFormat);
            if (_alignDirty)
            {
                st = st.WithHAlign((HAlign)_hAlign.SelectedIndex).WithVAlign((VAlign)(2 - _vAlign.SelectedIndex)).WithWrap(_wrap.Checked);
            }
            if (_fontDirty)
            {
                if (_fontList.SelectedItem != null) st = st.WithFont((string)_fontList.SelectedItem);
                float size;
                if (_sizeList.SelectedItem != null && float.TryParse((string)_sizeList.SelectedItem, out size)) st = st.WithSize(size);
                int si = Math.Max(0, _styleList.SelectedIndex);
                st = st.WithItalic(si == 1 || si == 3).WithBold(si >= 2).WithUnderline(_underline.Checked).WithForeColor(_fontColorValue);
            }
            if (_fillDirty) st = st.WithBackColor(_fill);
            return st;
        }

        // ================= Zahlen =================

        private static readonly string[] Categories = { "Standard", "Zahl", "Währung", "Datum", "Uhrzeit", "Prozent", "Wissenschaft", "Text", "Benutzerdefiniert" };
        private static readonly string[] DateFormats = { "dd.mm.yyyy", "dd.mm.yy", "d. mmmm yyyy", "dddd, d. mmmm yyyy", "mmm yy", "dd.mm.yyyy hh:mm" };
        private static readonly string[] TimeFormats = { "hh:mm", "hh:mm:ss", "h:mm AM/PM" };

        private TabPage BuildNumberTab()
        {
            var page = new TabPage("Zahlen");
            page.Controls.Add(new Label { Text = "Kategorie:", Location = new Point(10, 10), AutoSize = true });
            _category = new ListBox { Location = new Point(10, 28), Size = new Size(140, 280), IntegralHeight = false };
            _category.Items.AddRange(Categories);
            _numPreview = new Label { Location = new Point(165, 28), Size = new Size(270, 36), BorderStyle = BorderStyle.FixedSingle, TextAlign = ContentAlignment.MiddleLeft, Text = "" };
            page.Controls.Add(new Label { Text = "Beispiel", Location = new Point(165, 10), AutoSize = true });
            _decLabel = new Label { Text = "Dezimalstellen:", Location = new Point(165, 80), AutoSize = true };
            _decimals = new NumericUpDown { Location = new Point(270, 77), Width = 50, Minimum = 0, Maximum = 15, Value = 2 };
            _thousands = new CheckBox { Text = "1000er-Trennzeichen (.) verwenden", Location = new Point(165, 110), AutoSize = true };
            _dateFormats = new ComboBox { Location = new Point(165, 80), Width = 270, DropDownStyle = ComboBoxStyle.DropDownList };
            _customFormat = new TextBox { Location = new Point(165, 100), Width = 270 };
            var customLbl = new Label { Text = "Typ:", Location = new Point(165, 82), AutoSize = true, Name = "customLbl" };
            page.Controls.AddRange(new Control[] { _category, _numPreview, _decLabel, _decimals, _thousands, _dateFormats, _customFormat, customLbl });

            _category.SelectedIndexChanged += (s, e) => { UpdateNumberControls(); BuildFormatFromControls(); };
            _decimals.ValueChanged += (s, e) => BuildFormatFromControls();
            _thousands.CheckedChanged += (s, e) => BuildFormatFromControls();
            _dateFormats.SelectedIndexChanged += (s, e) => BuildFormatFromControls();
            _customFormat.TextChanged += (s, e) =>
            {
                if (_category.SelectedIndex == 8 && !_loadingNumber) { _numberFormat = _customFormat.Text; _numDirty = true; UpdatePreview(); }
            };
            return page;
        }

        private bool _loadingNumber;

        private void LoadNumberState()
        {
            _loadingNumber = true;
            var f = _numberFormat ?? "General";
            int cat;
            if (f == "General") cat = 0;
            else if (f == "@") cat = 7;
            else if (f.Contains("E+")) cat = 6;
            else if (f.Contains("%")) cat = 5;
            else if (f.Contains("€")) cat = 2;
            else if (NumberFormatter.IsDateFormat(f)) cat = TimeFormats.Contains(f) ? 4 : 3;
            else if (System.Text.RegularExpressions.Regex.IsMatch(f, @"^(#,##)?0(\.0+)?$")) cat = 1;
            else cat = 8;
            var m = System.Text.RegularExpressions.Regex.Match(f, @"\.(0+)");
            _decimals.Value = m.Success ? Math.Min(15, m.Groups[1].Value.Length) : 0;
            _thousands.Checked = f.Contains("#,##");
            _category.SelectedIndex = cat;
            UpdateNumberControls();
            if (cat == 3 || cat == 4)
            {
                var idx = _dateFormats.Items.IndexOf(f);
                if (idx < 0) { _dateFormats.Items.Add(f); idx = _dateFormats.Items.Count - 1; }
                _dateFormats.SelectedIndex = idx;
            }
            _customFormat.Text = f;
            _loadingNumber = false;
            _numDirty = false;
            UpdatePreview();
        }

        private void UpdateNumberControls()
        {
            int cat = _category.SelectedIndex;
            bool dec = cat == 1 || cat == 2 || cat == 5 || cat == 6;
            _decimals.Visible = _decLabel.Visible = dec;
            _thousands.Visible = cat == 1;
            _dateFormats.Visible = cat == 3 || cat == 4;
            _customFormat.Visible = cat == 8;
            foreach (Control c in _customFormat.Parent.Controls) if (c.Name == "customLbl") c.Visible = cat == 8;
            if (cat == 3 || cat == 4)
            {
                _dateFormats.Items.Clear();
                _dateFormats.Items.AddRange(cat == 3 ? DateFormats : TimeFormats);
                _dateFormats.SelectedIndex = 0;
            }
        }

        private void BuildFormatFromControls()
        {
            if (_loadingNumber) return;
            int d = (int)_decimals.Value;
            string dec = d > 0 ? "." + new string('0', d) : "";
            switch (_category.SelectedIndex)
            {
                case 0: _numberFormat = "General"; break;
                case 1: _numberFormat = (_thousands.Checked ? "#,##0" : "0") + dec; break;
                case 2: _numberFormat = "#,##0" + dec + " €;-#,##0" + dec + " €"; break;
                case 3:
                case 4: _numberFormat = _dateFormats.SelectedItem as string ?? "dd.mm.yyyy"; break;
                case 5: _numberFormat = "0" + dec + "%"; break;
                case 6: _numberFormat = "0" + dec + "E+00"; break;
                case 7: _numberFormat = "@"; break;
                case 8: _numberFormat = _customFormat.Text; break;
            }
            _numDirty = true;
            if (_category.SelectedIndex != 8) { _loadingNumber = true; _customFormat.Text = _numberFormat; _loadingNumber = false; }
            UpdatePreview();
        }

        private void UpdatePreview()
        {
            _numPreview.Text = NumberFormatter.Format(_sample, _numberFormat);
        }

        // ================= Ausrichtung =================

        private TabPage BuildAlignTab()
        {
            var page = new TabPage("Ausrichtung");
            var grp = new GroupBox { Text = "Textausrichtung", Location = new Point(10, 10), Size = new Size(260, 110) };
            grp.Controls.Add(new Label { Text = "Horizontal:", Location = new Point(10, 24), AutoSize = true });
            _hAlign = new ComboBox { Location = new Point(10, 42), Width = 230, DropDownStyle = ComboBoxStyle.DropDownList };
            _hAlign.Items.AddRange(new object[] { "Standard", "Links (Einzug)", "Zentriert", "Rechts" });
            _hAlign.SelectedIndex = (int)_orig.HAlign;
            grp.Controls.Add(_hAlign);
            grp.Controls.Add(new Label { Text = "Vertikal:", Location = new Point(10, 68), AutoSize = true });
            _vAlign = new ComboBox { Location = new Point(70, 66), Width = 170, DropDownStyle = ComboBoxStyle.DropDownList };
            _vAlign.Items.AddRange(new object[] { "Oben", "Zentriert", "Unten" });
            _vAlign.SelectedIndex = 2 - (int)_orig.VAlign;
            grp.Controls.Add(_vAlign);
            var grp2 = new GroupBox { Text = "Textsteuerung", Location = new Point(10, 130), Size = new Size(260, 60) };
            _wrap = new CheckBox { Text = "Zeilenumbruch", Checked = _orig.Wrap, Location = new Point(10, 24), AutoSize = true };
            grp2.Controls.Add(_wrap);
            page.Controls.Add(grp);
            page.Controls.Add(grp2);
            EventHandler dirty = (s, e) => _alignDirty = true;
            _hAlign.SelectedIndexChanged += dirty;
            _vAlign.SelectedIndexChanged += dirty;
            _wrap.CheckedChanged += dirty;
            return page;
        }

        // ================= Schrift =================

        private TabPage BuildFontTab()
        {
            var page = new TabPage("Schrift");
            page.Controls.Add(new Label { Text = "Schriftart:", Location = new Point(10, 8), AutoSize = true });
            page.Controls.Add(new Label { Text = "Schriftschnitt:", Location = new Point(200, 8), AutoSize = true });
            page.Controls.Add(new Label { Text = "Schriftgrad:", Location = new Point(330, 8), AutoSize = true });
            _fontList = new ListBox { Location = new Point(10, 26), Size = new Size(180, 140), IntegralHeight = false };
            using (var fonts = new InstalledFontCollection())
                foreach (var fam in fonts.Families) _fontList.Items.Add(fam.Name);
            if (!_fontList.Items.Contains(_orig.FontName)) _fontList.Items.Insert(0, _orig.FontName);
            _fontList.SelectedItem = _orig.FontName;
            _styleList = new ListBox { Location = new Point(200, 26), Size = new Size(120, 140), IntegralHeight = false };
            _styleList.Items.AddRange(new object[] { "Standard", "Kursiv", "Fett", "Fett Kursiv" });
            _styleList.SelectedIndex = (_orig.Bold ? 2 : 0) + (_orig.Italic ? 1 : 0);
            _sizeList = new ListBox { Location = new Point(330, 26), Size = new Size(100, 140), IntegralHeight = false };
            foreach (var s in new[] { 6, 8, 9, 10, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72 }) _sizeList.Items.Add(s.ToString());
            var sizeStr = _orig.FontSize.ToString();
            if (!_sizeList.Items.Contains(sizeStr)) _sizeList.Items.Add(sizeStr);
            _sizeList.SelectedItem = sizeStr;
            _underline = new CheckBox { Text = "Unterstrichen", Location = new Point(10, 176), AutoSize = true, Checked = _orig.Underline };
            page.Controls.Add(new Label { Text = "Farbe:", Location = new Point(200, 178), AutoSize = true });
            _fontColor = new Button { Location = new Point(245, 173), Size = new Size(110, 24), Text = "Automatisch" };
            UpdateColorButton();
            _fontColor.Click += (s, e) =>
            {
                using (var dlg = new ColorDialog { Color = _fontColorValue.IsEmpty ? Color.Black : _fontColorValue })
                    if (dlg.ShowDialog(this) == DialogResult.OK) { _fontColorValue = dlg.Color; _fontDirty = true; UpdateColorButton(); UpdateFontPreview(); }
            };
            _fontPreview = new Label { Location = new Point(10, 210), Size = new Size(420, 90), BorderStyle = BorderStyle.FixedSingle, TextAlign = ContentAlignment.MiddleCenter, Text = "AaBbCcYyZz", BackColor = Color.White };
            page.Controls.AddRange(new Control[] { _fontList, _styleList, _sizeList, _underline, _fontColor, _fontPreview });
            EventHandler ch = (s, e) => { _fontDirty = true; UpdateFontPreview(); };
            _fontList.SelectedIndexChanged += ch;
            _styleList.SelectedIndexChanged += ch;
            _sizeList.SelectedIndexChanged += ch;
            _underline.CheckedChanged += ch;
            UpdateFontPreview();
            _fontDirty = false;
            return page;
        }

        private void UpdateColorButton()
        {
            _fontColor.Text = _fontColorValue.IsEmpty ? "Automatisch" : "";
            _fontColor.BackColor = _fontColorValue.IsEmpty ? SystemColors.Control : _fontColorValue;
        }

        private void UpdateFontPreview()
        {
            try
            {
                int si = Math.Max(0, _styleList.SelectedIndex);
                var fs = FontStyle.Regular;
                if (si == 1 || si == 3) fs |= FontStyle.Italic;
                if (si >= 2) fs |= FontStyle.Bold;
                if (_underline.Checked) fs |= FontStyle.Underline;
                float size;
                if (_sizeList.SelectedItem == null || !float.TryParse((string)_sizeList.SelectedItem, out size)) size = 10;
                var old = _previewFont;
                _previewFont = new Font((string)_fontList.SelectedItem ?? "Arial", Math.Min(size, 36), fs);
                _fontPreview.Font = _previewFont;
                _fontPreview.ForeColor = _fontColorValue.IsEmpty ? Color.Black : _fontColorValue;
                if (old != null) old.Dispose();
            }
            catch { }
        }

        // ================= Rahmen =================

        private TabPage BuildBorderTab()
        {
            var page = new TabPage("Rahmen");
            page.Controls.Add(new Label { Text = "Voreinstellungen", Location = new Point(10, 10), AutoSize = true });
            var none = new Button { Text = "Keine", Location = new Point(10, 30), Size = new Size(80, 26) };
            var outline = new Button { Text = "Außen", Location = new Point(100, 30), Size = new Size(80, 26) };
            var all = new Button { Text = "Alle", Location = new Point(190, 30), Size = new Size(80, 26) };
            _bTop = new CheckBox { Text = "Oben", Location = new Point(10, 80), AutoSize = true, Checked = (_orig.Borders & Borders.Top) != 0 };
            _bBottom = new CheckBox { Text = "Unten", Location = new Point(10, 105), AutoSize = true, Checked = (_orig.Borders & Borders.Bottom) != 0 };
            _bLeft = new CheckBox { Text = "Links", Location = new Point(10, 130), AutoSize = true, Checked = (_orig.Borders & Borders.Left) != 0 };
            _bRight = new CheckBox { Text = "Rechts", Location = new Point(10, 155), AutoSize = true, Checked = (_orig.Borders & Borders.Right) != 0 };
            _borderPreview = new Panel { Location = new Point(150, 80), Size = new Size(200, 120), BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            _borderPreview.Paint += (s, e) =>
            {
                var r = new Rectangle(30, 25, 140, 70);
                using (var light = new Pen(Color.LightGray) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot })
                    e.Graphics.DrawRectangle(light, r);
                TextRenderer.DrawText(e.Graphics, "Text", Font, r, Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                using (var p = new Pen(Color.Black, 2))
                {
                    if (_bTop.Checked) e.Graphics.DrawLine(p, r.Left, r.Top, r.Right, r.Top);
                    if (_bBottom.Checked) e.Graphics.DrawLine(p, r.Left, r.Bottom, r.Right, r.Bottom);
                    if (_bLeft.Checked) e.Graphics.DrawLine(p, r.Left, r.Top, r.Left, r.Bottom);
                    if (_bRight.Checked) e.Graphics.DrawLine(p, r.Right, r.Top, r.Right, r.Bottom);
                }
            };
            Action<bool> setAll = v => { _bTop.Checked = _bBottom.Checked = _bLeft.Checked = _bRight.Checked = v; };
            none.Click += (s, e) => { setAll(false); _borderPreset = BorderPreset.None; _borderPreview.Invalidate(); };
            outline.Click += (s, e) => { setAll(true); _borderPreset = BorderPreset.Outline; _borderPreview.Invalidate(); };
            all.Click += (s, e) => { setAll(true); _borderPreset = BorderPreset.All; _borderPreview.Invalidate(); };
            EventHandler custom = (s, e) => { if (((CheckBox)s).Focused) _borderPreset = BorderPreset.Custom; _borderPreview.Invalidate(); };
            _bTop.CheckedChanged += custom; _bBottom.CheckedChanged += custom; _bLeft.CheckedChanged += custom; _bRight.CheckedChanged += custom;
            page.Controls.AddRange(new Control[] { none, outline, all, _bTop, _bBottom, _bLeft, _bRight, _borderPreview });
            page.Controls.Add(new Label { Text = "„Außen“ umrandet den gesamten markierten Bereich, „Alle“ jede einzelne Zelle.", Location = new Point(10, 215), Size = new Size(420, 40) });
            return page;
        }

        // ================= Muster =================

        private TabPage BuildFillTab()
        {
            var page = new TabPage("Muster");
            page.Controls.Add(new Label { Text = "Zellschattierung – Farbe:", Location = new Point(10, 10), AutoSize = true });
            var noColor = new Button { Text = "Keine Farbe", Location = new Point(10, 30), Size = new Size(200, 24) };
            noColor.Click += (s, e) => { _fill = Color.Empty; _fillDirty = true; _fillPreview.Invalidate(); };
            page.Controls.Add(noColor);
            var pal = ToolStripColorButton.Palette;
            for (int i = 0; i < pal.Length; i++)
            {
                var col = pal[i];
                var b = new Button { Location = new Point(10 + (i % 8) * 25, 62 + (i / 8) * 25), Size = new Size(22, 22), BackColor = col, FlatStyle = FlatStyle.Flat };
                b.FlatAppearance.BorderColor = Color.Gray;
                b.Click += (s, e) => { _fill = col; _fillDirty = true; _fillPreview.Invalidate(); };
                page.Controls.Add(b);
            }
            var more = new Button { Text = "Weitere Farben...", Location = new Point(10, 194), Size = new Size(200, 24) };
            more.Click += (s, e) =>
            {
                using (var dlg = new ColorDialog { FullOpen = true, Color = _fill.IsEmpty ? Color.White : _fill })
                    if (dlg.ShowDialog(this) == DialogResult.OK) { _fill = dlg.Color; _fillDirty = true; _fillPreview.Invalidate(); }
            };
            page.Controls.Add(more);
            page.Controls.Add(new Label { Text = "Beispiel", Location = new Point(250, 10), AutoSize = true });
            _fillPreview = new Panel { Location = new Point(250, 30), Size = new Size(180, 120), BorderStyle = BorderStyle.FixedSingle };
            _fillPreview.Paint += (s, e) =>
            {
                using (var br = new SolidBrush(_fill.IsEmpty ? Color.White : _fill)) e.Graphics.FillRectangle(br, _fillPreview.ClientRectangle);
            };
            page.Controls.Add(_fillPreview);
            return page;
        }
    }
}
