using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common.Controls;
using BenteOffice.Presentation.Model;
using LE = BenteOffice.Presentation.Model.LayoutEngine;
using BenteOffice.Presentation.Rendering;

namespace BenteOffice.Presentation.UI
{
    /// <summary>Basis für Dialoge mit OK/Abbrechen.</summary>
    public class DialogBase : OfficeForm
    {
        protected readonly Button OkButton, CancelBtn;

        public DialogBase(string title, int width, int height)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(width, height + 40);
            OkButton = new Button { Text = "OK", DialogResult = DialogResult.OK, Size = new Size(80, 24), Location = new Point(width - 176, height + 8), Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            CancelBtn = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, Size = new Size(80, 24), Location = new Point(width - 88, height + 8), Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            AcceptButton = OkButton;
            CancelButton = CancelBtn;
            Controls.Add(OkButton);
            Controls.Add(CancelBtn);
        }

        protected static Label L(string text, int x, int y)
        {
            return new Label { Text = text, Location = new Point(x, y + 3), AutoSize = true };
        }

        protected static GroupBox Group(string text, int x, int y, int w, int h)
        {
            return new GroupBox { Text = text, Location = new Point(x, y), Size = new Size(w, h) };
        }

        protected static NumericUpDown Num(int x, int y, decimal min, decimal max, decimal value, int decimals = 2, int width = 70)
        {
            return new NumericUpDown { Location = new Point(x, y), Width = width, Minimum = min, Maximum = max, DecimalPlaces = decimals, Value = Math.Max(min, Math.Min(max, value)), Increment = decimals > 0 ? 0.1m : 1m };
        }
    }

    /// <summary>Schaltfläche zur Farbauswahl (Palette, "Keine", "Weitere Farben...").</summary>
    public class ColorPickButton : Button
    {
        private Color _color;
        private readonly bool _allowNone;
        private readonly string _noneText;

        public event EventHandler ColorChanged;

        public ColorPickButton(Color initial, bool allowNone, string noneText = "Keine")
        {
            _color = initial;
            _allowNone = allowNone;
            _noneText = noneText;
            Size = new Size(110, 24);
            TextAlign = ContentAlignment.MiddleRight;
            UpdateText();
        }

        public Color Color { get { return _color; } set { _color = value; UpdateText(); Invalidate(); } }

        private void UpdateText() { Text = _color.IsEmpty ? _noneText + "  ▼" : "▼"; }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!_color.IsEmpty)
            {
                var r = new Rectangle(6, 5, Width - 34, Height - 10);
                using (var b = new SolidBrush(_color)) e.Graphics.FillRectangle(b, r);
                e.Graphics.DrawRectangle(Pens.Gray, r);
            }
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            var menu = new ContextMenuStrip();
            if (_allowNone) menu.Items.Add(new ToolStripMenuItem(_noneText, null, (s, a) => Pick(Color.Empty)));
            var palette = new[]
            {
                Color.Black, Color.White, Color.FromArgb(128, 128, 128), Color.FromArgb(192, 192, 192),
                Color.FromArgb(192, 0, 0), Color.FromArgb(255, 0, 0), Color.FromArgb(255, 153, 0), Color.FromArgb(255, 204, 0),
                Color.FromArgb(255, 255, 0), Color.FromArgb(153, 204, 0), Color.FromArgb(0, 128, 0), Color.FromArgb(51, 153, 102),
                Color.FromArgb(0, 176, 240), Color.FromArgb(51, 102, 255), Color.FromArgb(0, 0, 128), Color.FromArgb(128, 0, 128),
                Color.FromArgb(187, 224, 227), Color.FromArgb(153, 204, 255), Color.FromArgb(255, 204, 153), Color.FromArgb(204, 255, 204)
            };
            var host = new ToolStripMenuItem("Farben");
            foreach (var c in palette)
            {
                var col = c;
                var bmp = new Bitmap(16, 16);
                using (var g = Graphics.FromImage(bmp)) { using (var b = new SolidBrush(c)) g.FillRectangle(b, 1, 1, 14, 14); g.DrawRectangle(Pens.Gray, 1, 1, 13, 13); }
                menu.Items.Add(new ToolStripMenuItem(ColorName(c), bmp, (s, a) => Pick(col)));
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Weitere Farben...", null, (s, a) =>
            {
                using (var dlg = new ColorDialog { FullOpen = true, Color = _color.IsEmpty ? Color.White : _color })
                    if (dlg.ShowDialog(FindForm()) == DialogResult.OK) Pick(dlg.Color);
            }));
            menu.Show(this, new Point(0, Height));
        }

        private static string ColorName(Color c)
        {
            var known = new Dictionary<int, string>
            {
                { Color.Black.ToArgb(), "Schwarz" }, { Color.White.ToArgb(), "Weiß" }, { Color.FromArgb(128, 128, 128).ToArgb(), "Grau" },
                { Color.FromArgb(192, 192, 192).ToArgb(), "Hellgrau" }, { Color.FromArgb(192, 0, 0).ToArgb(), "Dunkelrot" }, { Color.FromArgb(255, 0, 0).ToArgb(), "Rot" },
                { Color.FromArgb(255, 153, 0).ToArgb(), "Orange" }, { Color.FromArgb(255, 204, 0).ToArgb(), "Gold" }, { Color.FromArgb(255, 255, 0).ToArgb(), "Gelb" },
                { Color.FromArgb(153, 204, 0).ToArgb(), "Hellgrün" }, { Color.FromArgb(0, 128, 0).ToArgb(), "Grün" }, { Color.FromArgb(51, 153, 102).ToArgb(), "Meergrün" },
                { Color.FromArgb(0, 176, 240).ToArgb(), "Himmelblau" }, { Color.FromArgb(51, 102, 255).ToArgb(), "Blau" }, { Color.FromArgb(0, 0, 128).ToArgb(), "Marineblau" },
                { Color.FromArgb(128, 0, 128).ToArgb(), "Violett" }, { Color.FromArgb(187, 224, 227).ToArgb(), "Hellblaugrün" }, { Color.FromArgb(153, 204, 255).ToArgb(), "Hellblau" },
                { Color.FromArgb(255, 204, 153).ToArgb(), "Hellorange" }, { Color.FromArgb(204, 255, 204).ToArgb(), "Blassgrün" }
            };
            string n;
            return known.TryGetValue(c.ToArgb(), out n) ? n : "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
        }

        private void Pick(Color c)
        {
            Color = c;
            var h = ColorChanged; if (h != null) h(this, EventArgs.Empty);
        }
    }

    // =====================================================================

    /// <summary>Seite einrichten: Foliengröße und Ausrichtung.</summary>
    public class PageSetupDialog : DialogBase
    {
        private readonly ComboBox _format;
        private readonly NumericUpDown _width, _height;
        private readonly RadioButton _landscape, _portrait;
        private bool _updating;

        private static readonly Tuple<string, SizeF>[] Formats =
        {
            Tuple.Create("Bildschirmpräsentation (4:3)", new SizeF(720, 540)),
            Tuple.Create("Bildschirmpräsentation (16:9)", new SizeF(960, 540)),
            Tuple.Create("Bildschirmpräsentation (16:10)", new SizeF(864, 540)),
            Tuple.Create("A4-Papier (210 x 297 mm)", new SizeF(780, 540)),
            Tuple.Create("Overhead", new SizeF(720, 540)),
            Tuple.Create("Benutzerdefiniert", SizeF.Empty)
        };

        private const float PtPerCm = 72f / 2.54f;

        public SizeF SlideSize { get; private set; }

        public PageSetupDialog(SizeF current) : base("Seite einrichten", 380, 190)
        {
            Controls.Add(L("Papierformat für Folien:", 12, 12));
            _format = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(12, 34), Width = 230 };
            foreach (var f in Formats) _format.Items.Add(f.Item1);
            Controls.Add(_format);
            Controls.Add(L("Breite:", 12, 70));
            _width = Num(80, 70, 2.54m, 142.24m, (decimal)(current.Width / PtPerCm));
            Controls.Add(_width);
            Controls.Add(L("cm", 155, 70));
            Controls.Add(L("Höhe:", 12, 102));
            _height = Num(80, 102, 2.54m, 142.24m, (decimal)(current.Height / PtPerCm));
            Controls.Add(_height);
            Controls.Add(L("cm", 155, 102));

            var g = Group("Ausrichtung (Folien)", 252, 60, 116, 74);
            _landscape = new RadioButton { Text = "Querformat", Location = new Point(10, 20), AutoSize = true };
            _portrait = new RadioButton { Text = "Hochformat", Location = new Point(10, 44), AutoSize = true };
            g.Controls.Add(_landscape);
            g.Controls.Add(_portrait);
            Controls.Add(g);
            Controls.Add(L("Die Positionen der Objekte werden an die neue Größe angepasst.", 12, 150));

            int idx = Array.FindIndex(Formats, f => Math.Abs(f.Item2.Width - current.Width) < 1 && Math.Abs(f.Item2.Height - current.Height) < 1);
            if (idx < 0)
                idx = Array.FindIndex(Formats, f => Math.Abs(f.Item2.Height - current.Width) < 1 && Math.Abs(f.Item2.Width - current.Height) < 1);
            _updating = true;
            _format.SelectedIndex = idx < 0 ? Formats.Length - 1 : idx;
            _landscape.Checked = current.Width >= current.Height;
            _portrait.Checked = !_landscape.Checked;
            _updating = false;

            _format.SelectedIndexChanged += (s, e) => ApplyFormat();
            _landscape.CheckedChanged += (s, e) => { if (!_updating && _landscape.Checked) SwapIfNeeded(true); };
            _portrait.CheckedChanged += (s, e) => { if (!_updating && _portrait.Checked) SwapIfNeeded(false); };
            EventHandler custom = (s, e) =>
            {
                if (_updating) return;
                _updating = true;
                _format.SelectedIndex = Formats.Length - 1;
                _landscape.Checked = _width.Value >= _height.Value;
                _portrait.Checked = !_landscape.Checked;
                _updating = false;
            };
            _width.ValueChanged += custom;
            _height.ValueChanged += custom;
            OkButton.Click += (s, e) => SlideSize = new SizeF((float)_width.Value * PtPerCm, (float)_height.Value * PtPerCm);
        }

        private void ApplyFormat()
        {
            if (_updating) return;
            var f = Formats[_format.SelectedIndex].Item2;
            if (f.IsEmpty) return;
            _updating = true;
            bool portrait = _portrait.Checked;
            float w = portrait ? f.Height : f.Width, h = portrait ? f.Width : f.Height;
            _width.Value = (decimal)Math.Round(w / PtPerCm, 2);
            _height.Value = (decimal)Math.Round(h / PtPerCm, 2);
            _updating = false;
        }

        private void SwapIfNeeded(bool landscape)
        {
            _updating = true;
            if (landscape != (_width.Value >= _height.Value))
            {
                var w = _width.Value;
                _width.Value = _height.Value;
                _height.Value = w;
            }
            _updating = false;
        }
    }

    /// <summary>AutoForm formatieren: Füllung, Linie, Größe und Position.</summary>
    public class ShapeFormatDialog : DialogBase
    {
        private readonly ColorPickButton _fill, _line;
        private readonly NumericUpDown _lineWidth, _x, _y, _w, _h;
        private readonly CheckBox _aspect;
        private readonly ComboBox _anchor;
        private readonly bool _hasFill;
        private const float PtPerCm = 72f / 2.54f;

        public Color FillColor { get { return _fill.Color; } }
        public Color LineColor { get { return _line.Color; } }
        public float LineWidth { get { return (float)_lineWidth.Value; } }
        public RectangleF Bounds2 { get; private set; }
        public VerticalAnchor Anchor2 { get { return (VerticalAnchor)_anchor.SelectedIndex; } }
        public bool FillChanged { get; private set; }
        public bool LineChanged { get; private set; }

        public ShapeFormatDialog(SlideElement el) : base("AutoForm formatieren", 400, 270)
        {
            var sh = el as ShapeElement;
            var pic = el as PictureElement;
            _hasFill = sh != null && !sh.IsLine;
            if (pic != null) Text = "Grafik formatieren";

            var g1 = Group("Ausfüllen", 10, 8, 380, 56);
            g1.Controls.Add(L("Farbe:", 10, 22));
            _fill = new ColorPickButton(sh != null ? sh.FillColor : Color.Empty, true, "Keine Füllung") { Location = new Point(90, 22), Width = 150, Enabled = _hasFill };
            _fill.ColorChanged += (s, e) => FillChanged = true;
            g1.Controls.Add(_fill);
            Controls.Add(g1);

            var g2 = Group("Linie", 10, 70, 380, 56);
            g2.Controls.Add(L("Farbe:", 10, 22));
            _line = new ColorPickButton(sh != null ? sh.LineColor : pic != null ? pic.LineColor : Color.Empty, true, "Keine Linie") { Location = new Point(90, 22), Width = 150 };
            _line.ColorChanged += (s, e) => LineChanged = true;
            g2.Controls.Add(_line);
            g2.Controls.Add(L("Stärke:", 252, 22));
            _lineWidth = Num(300, 22, 0.25m, 50m, (decimal)(sh != null ? sh.LineWidth : pic != null ? pic.LineWidth : 0.75f), 2, 56);
            _lineWidth.Increment = 0.25m;
            _lineWidth.ValueChanged += (s, e) => LineChanged = true;
            g2.Controls.Add(_lineWidth);
            g2.Controls.Add(L("pt", 358, 22));
            Controls.Add(g2);

            var g3 = Group("Größe und Position (cm)", 10, 132, 380, 92);
            var b = el.Bounds;
            g3.Controls.Add(L("Breite:", 10, 22));
            _w = Num(60, 22, 0, 200, (decimal)(b.Width / PtPerCm)); g3.Controls.Add(_w);
            g3.Controls.Add(L("Höhe:", 140, 22));
            _h = Num(190, 22, 0, 200, (decimal)(b.Height / PtPerCm)); g3.Controls.Add(_h);
            g3.Controls.Add(L("Links:", 10, 56));
            _x = Num(60, 56, -200, 200, (decimal)(b.X / PtPerCm)); g3.Controls.Add(_x);
            g3.Controls.Add(L("Oben:", 140, 56));
            _y = Num(190, 56, -200, 200, (decimal)(b.Y / PtPerCm)); g3.Controls.Add(_y);
            _aspect = new CheckBox { Text = "Seitenverhältnis sperren", Location = new Point(270, 20), Size = new Size(106, 34), Checked = pic != null };
            g3.Controls.Add(_aspect);
            Controls.Add(g3);
            float ratio = b.Height > 0 ? b.Width / b.Height : 1;
            bool sync = false;
            _w.ValueChanged += (s, e) => { if (sync || !_aspect.Checked || ratio <= 0) return; sync = true; _h.Value = Math.Max(_h.Minimum, Math.Min(_h.Maximum, _w.Value / (decimal)ratio)); sync = false; };
            _h.ValueChanged += (s, e) => { if (sync || !_aspect.Checked) return; sync = true; _w.Value = Math.Max(_w.Minimum, Math.Min(_w.Maximum, _h.Value * (decimal)ratio)); sync = false; };

            Controls.Add(L("Text verankern:", 12, 236));
            _anchor = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(110, 233), Width = 100, Enabled = _hasFill };
            _anchor.Items.AddRange(new object[] { "Oben", "Mitte", "Unten" });
            _anchor.SelectedIndex = sh != null ? (int)sh.Anchor : 0;
            Controls.Add(_anchor);

            OkButton.Click += (s, e) => Bounds2 = new RectangleF((float)_x.Value * PtPerCm, (float)_y.Value * PtPerCm, (float)_w.Value * PtPerCm, (float)_h.Value * PtPerCm);
        }
    }

    /// <summary>Hintergrund einer Folie (Farbe oder Hintergrund des Designs).</summary>
    public class BackgroundDialog : OfficeForm
    {
        private readonly ColorPickButton _color;
        private readonly Panel _preview;
        private readonly PresentationDocument _doc;
        private readonly Slide _probe;

        public Color SelectedColor { get { return _color.Color; } }
        public bool ApplyToAll { get; private set; }

        public BackgroundDialog(PresentationDocument doc, Slide slide)
        {
            _doc = doc;
            _probe = slide.Clone();
            Text = "Hintergrund";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(420, 210);
            var g = new GroupBox { Text = "Hintergrundfüllung", Location = new Point(10, 8), Size = new Size(290, 192) };
            _preview = new Panel { Location = new Point(14, 22), Size = new Size(200, (int)(200 * doc.Height / doc.Width)), BorderStyle = BorderStyle.FixedSingle };
            _preview.Paint += (s, e) => SlideRenderer.Render(e.Graphics, _doc, _probe, new RectangleF(0, 0, _preview.ClientSize.Width, _preview.ClientSize.Height));
            g.Controls.Add(_preview);
            _color = new ColorPickButton(slide.Background, true, "Wie Design") { Location = new Point(14, 22 + _preview.Height + 8), Width = 200 };
            _color.ColorChanged += (s, e) => { _probe.Background = _color.Color; _probe.Touch(); _preview.Invalidate(); };
            g.Controls.Add(_color);
            Controls.Add(g);
            var all = new Button { Text = "Für alle übernehmen", Location = new Point(310, 16), Size = new Size(100, 36), DialogResult = DialogResult.OK };
            all.Click += (s, e) => ApplyToAll = true;
            var one = new Button { Text = "Übernehmen", Location = new Point(310, 58), Size = new Size(100, 24), DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Abbrechen", Location = new Point(310, 88), Size = new Size(100, 24), DialogResult = DialogResult.Cancel };
            var reset = new Button { Text = "Wie Design", Location = new Point(310, 130), Size = new Size(100, 24) };
            reset.Click += (s, e) => { _color.Color = Color.Empty; _probe.Background = Color.Empty; _probe.Touch(); _preview.Invalidate(); };
            Controls.AddRange(new Control[] { all, one, cancel, reset });
            AcceptButton = one;
            CancelButton = cancel;
        }
    }

    /// <summary>Zoom-Dialog.</summary>
    public class ZoomDialog : DialogBase
    {
        private readonly RadioButton _fit;
        private readonly NumericUpDown _percent;
        private readonly List<Tuple<RadioButton, int>> _presets = new List<Tuple<RadioButton, int>>();

        public bool Fit { get { return _fit.Checked; } }
        public int Percent { get { return (int)_percent.Value; } }

        public ZoomDialog(bool fit, int percent) : base("Zoom", 260, 200)
        {
            var g = Group("Zoom", 10, 8, 240, 184);
            _fit = new RadioButton { Text = "Anpassen", Location = new Point(12, 20), AutoSize = true, Checked = fit };
            g.Controls.Add(_fit);
            int[] values = { 400, 200, 100, 66, 50, 33 };
            for (int i = 0; i < values.Length; i++)
            {
                var rb = new RadioButton { Text = values[i] + " %", Location = new Point(12 + (i / 3) * 110, 46 + (i % 3) * 24), AutoSize = true, Checked = !fit && values[i] == percent };
                int v = values[i];
                rb.CheckedChanged += (s, e) => { if (rb.Checked) _percent.Value = v; };
                _presets.Add(Tuple.Create(rb, v));
                g.Controls.Add(rb);
            }
            g.Controls.Add(new Label { Text = "Prozent:", Location = new Point(12, 126), AutoSize = true });
            _percent = Num(80, 122, 10, 400, percent, 0);
            _percent.ValueChanged += (s, e) => { if (!_presets.Any(p => p.Item1.Checked && p.Item2 == (int)_percent.Value)) _fit.Checked = false; };
            g.Controls.Add(_percent);
            Controls.Add(g);
        }
    }

    /// <summary>Datum und Uhrzeit einfügen.</summary>
    public class DateTimeDialog : DialogBase
    {
        private readonly ListBox _list;
        public string SelectedText { get { return _list.SelectedItem as string; } }

        public DateTimeDialog() : base("Datum und Uhrzeit", 300, 230)
        {
            Controls.Add(L("Verfügbare Formate:", 10, 8));
            _list = new ListBox { Location = new Point(10, 30), Size = new Size(280, 200), IntegralHeight = false };
            var now = DateTime.Now;
            var de = CultureInfo.GetCultureInfo("de-DE");
            foreach (var f in new[] { "dd.MM.yyyy", "dddd, d. MMMM yyyy", "d. MMMM yyyy", "dd.MM.yy", "yyyy-MM-dd", "d. MMM. yy", "MMMM yy", "dd.MM.yyyy HH:mm", "dd.MM.yyyy HH:mm:ss", "HH:mm", "HH:mm:ss" })
                _list.Items.Add(now.ToString(f, de));
            _list.SelectedIndex = 0;
            _list.DoubleClick += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            Controls.Add(_list);
        }
    }

    /// <summary>Optionen.</summary>
    public class OptionsDialog : DialogBase
    {
        private readonly PresentationSettings _settings;
        private readonly NumericUpDown _undo, _recent, _grid, _export;
        private readonly CheckBox _snap, _black, _status;
        private readonly ComboBox _design;

        public OptionsDialog(PresentationSettings settings) : base("Optionen", 400, 286)
        {
            _settings = settings;
            var g1 = Group("Allgemein", 10, 8, 380, 106);
            g1.Controls.Add(L("Liste zuletzt geöffneter Dateien:", 10, 22));
            _recent = Num(250, 20, 0, 9, settings.RecentCount, 0, 50); g1.Controls.Add(_recent);
            g1.Controls.Add(L("Anzahl der Rückgängig-Schritte:", 10, 48));
            _undo = Num(250, 46, 3, 150, settings.UndoLevels, 0, 50); g1.Controls.Add(_undo);
            g1.Controls.Add(L("Design neuer Präsentationen:", 10, 74));
            _design = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(200, 72), Width = 170 };
            foreach (var d in DesignCatalog.All) _design.Items.Add(d.Name);
            _design.SelectedIndex = Math.Max(0, DesignCatalog.All.ToList().FindIndex(d => d.Key == settings.DefaultDesign));
            g1.Controls.Add(_design);
            Controls.Add(g1);

            var g2 = Group("Bearbeiten", 10, 120, 380, 54);
            _snap = new CheckBox { Text = "Objekte am Raster ausrichten, Abstand:", Location = new Point(10, 22), AutoSize = true, Checked = settings.SnapToGrid };
            g2.Controls.Add(_snap);
            _grid = Num(250, 20, 1, 72, settings.GridSize, 0, 50); g2.Controls.Add(_grid);
            g2.Controls.Add(L("pt", 305, 22));
            Controls.Add(g2);

            var g3 = Group("Bildschirmpräsentation und Export", 10, 180, 380, 100);
            _black = new CheckBox { Text = "Mit schwarzer Folie beenden", Location = new Point(10, 20), AutoSize = true, Checked = settings.EndWithBlackSlide };
            g3.Controls.Add(_black);
            g3.Controls.Add(L("Breite beim Export als Grafik:", 10, 46));
            _export = Num(250, 44, 160, 8000, settings.ExportWidth, 0, 70); g3.Controls.Add(_export);
            g3.Controls.Add(L("Pixel", 325, 46));
            _status = new CheckBox { Text = "Statusleiste anzeigen", Location = new Point(10, 72), AutoSize = true, Checked = settings.ShowStatusBar };
            g3.Controls.Add(_status);
            Controls.Add(g3);

            OkButton.Click += (s, e) =>
            {
                _settings.RecentCount = (int)_recent.Value;
                _settings.UndoLevels = (int)_undo.Value;
                _settings.SnapToGrid = _snap.Checked;
                _settings.GridSize = (int)_grid.Value;
                _settings.EndWithBlackSlide = _black.Checked;
                _settings.ExportWidth = (int)_export.Value;
                _settings.ShowStatusBar = _status.Checked;
                _settings.DefaultDesign = DesignCatalog.All[Math.Max(0, _design.SelectedIndex)].Key;
                _settings.Save();
            };
        }
    }

    public enum PrintWhat { Slides, Handouts, Notes, Outline }

    /// <summary>Druckoptionen (Drucker, Bereich, Folien/Handzettel/Notizenseiten).</summary>
    public class PrintOptionsDialog : DialogBase
    {
        private readonly ComboBox _printer, _what, _perPage;
        private readonly RadioButton _all, _current, _range;
        private readonly TextBox _rangeText;
        private readonly NumericUpDown _copies;
        private readonly CheckBox _frame, _gray;

        public bool PreviewRequested { get; private set; }

        public PrintOptionsDialog(PresentationPrinter printer) : base("Drucken", 440, 290)
        {
            var g1 = Group("Drucker", 10, 8, 420, 54);
            g1.Controls.Add(L("Name:", 10, 22));
            _printer = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(60, 20), Width = 260 };
            try { foreach (string p in PrinterSettings.InstalledPrinters) _printer.Items.Add(p); } catch { }
            var current = printer.Document.PrinterSettings.PrinterName;
            if (_printer.Items.Count > 0) _printer.SelectedItem = _printer.Items.Contains(current) ? current : _printer.Items[0];
            g1.Controls.Add(_printer);
            var props = new Button { Text = "Eigenschaften", Location = new Point(326, 19), Size = new Size(86, 24) };
            props.Click += (s, e) =>
            {
                try
                {
                    using (var dlg = new PrintDialog { Document = printer.Document, UseEXDialog = true })
                    {
                        if (_printer.SelectedItem != null) printer.Document.PrinterSettings.PrinterName = (string)_printer.SelectedItem;
                        if (dlg.ShowDialog(this) == DialogResult.OK && _printer.Items.Contains(printer.Document.PrinterSettings.PrinterName))
                            _printer.SelectedItem = printer.Document.PrinterSettings.PrinterName;
                    }
                }
                catch { }
            };
            g1.Controls.Add(props);
            Controls.Add(g1);

            var g2 = Group("Druckbereich", 10, 68, 250, 100);
            _all = new RadioButton { Text = "Alle", Location = new Point(10, 20), AutoSize = true, Checked = printer.Range == null && !printer.CurrentOnly };
            _current = new RadioButton { Text = "Aktuelle Folie", Location = new Point(10, 44), AutoSize = true, Checked = printer.CurrentOnly };
            _range = new RadioButton { Text = "Folien:", Location = new Point(10, 68), AutoSize = true };
            _rangeText = new TextBox { Location = new Point(80, 66), Width = 150 };
            _rangeText.TextChanged += (s, e) => _range.Checked = true;
            g2.Controls.AddRange(new Control[] { _all, _current, _range, _rangeText });
            Controls.Add(g2);

            var g3 = Group("Exemplare", 270, 68, 160, 100);
            g3.Controls.Add(L("Anzahl:", 10, 22));
            _copies = Num(70, 20, 1, 99, 1, 0, 56);
            g3.Controls.Add(_copies);
            Controls.Add(g3);

            var g4 = Group("Drucken", 10, 174, 420, 110);
            g4.Controls.Add(L("Drucken:", 10, 22));
            _what = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(80, 20), Width = 150 };
            _what.Items.AddRange(new object[] { "Folien", "Handzettel", "Notizenseiten", "Gliederungsansicht" });
            _what.SelectedIndex = (int)printer.What;
            g4.Controls.Add(_what);
            g4.Controls.Add(L("Folien pro Seite:", 246, 22));
            _perPage = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(350, 20), Width = 56 };
            _perPage.Items.AddRange(new object[] { "1", "2", "3", "4", "6", "9" });
            _perPage.SelectedItem = printer.HandoutsPerPage.ToString();
            if (_perPage.SelectedIndex < 0) _perPage.SelectedIndex = 4;
            g4.Controls.Add(_perPage);
            _what.SelectedIndexChanged += (s, e) => _perPage.Enabled = _what.SelectedIndex == 1;
            _perPage.Enabled = _what.SelectedIndex == 1;
            _frame = new CheckBox { Text = "Folien mit Rahmen versehen", Location = new Point(10, 52), AutoSize = true, Checked = printer.Frame };
            _gray = new CheckBox { Text = "Graustufen", Location = new Point(10, 76), AutoSize = true, Checked = printer.Grayscale };
            g4.Controls.Add(_frame);
            g4.Controls.Add(_gray);
            Controls.Add(g4);

            var preview = new Button { Text = "Vorschau", Location = new Point(10, 298), Size = new Size(80, 24), DialogResult = DialogResult.OK };
            preview.Click += (s, e) => PreviewRequested = true;
            Controls.Add(preview);

            FormClosing += (s, e) =>
            {
                if (DialogResult != DialogResult.OK) return;
                if (_range.Checked)
                {
                    var r = PresentationPrinter.ParseRange(_rangeText.Text, printer.SlideCount);
                    if (r == null || r.Count == 0)
                    {
                        MessageBox.Show(this, "Bitte geben Sie gültige Foliennummern ein, z. B. 1;3;5-12.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        e.Cancel = true;
                        return;
                    }
                    printer.Range = r;
                }
                else printer.Range = null;
                printer.CurrentOnly = _current.Checked;
                printer.What = (PrintWhat)_what.SelectedIndex;
                printer.HandoutsPerPage = int.Parse((string)_perPage.SelectedItem);
                printer.Frame = _frame.Checked;
                printer.Grayscale = _gray.Checked;
                printer.Document.PrinterSettings.Copies = (short)_copies.Value;
                if (_printer.SelectedItem != null) printer.Document.PrinterSettings.PrinterName = (string)_printer.SelectedItem;
            };
        }
    }
}
