using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Forms.DataVisualization.Charting;
using BenteOffice.Calc.Engine;
using BenteOffice.Common;
using BenteOffice.Common.Controls;
using BenteOffice.Common.Icons;

namespace BenteOffice.Calc.UI
{
    /// <summary>Einfacher Eingabedialog.</summary>
    public class InputDialog : OfficeForm
    {
        private readonly TextBox _box;

        public InputDialog(string title, string prompt, string value)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(320, 110);
            var lbl = new Label { Text = prompt, Location = new Point(10, 10), Size = new Size(300, 18) };
            _box = new TextBox { Text = value, Location = new Point(10, 32), Width = 300 };
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(154, 72), Size = new Size(75, 24) };
            var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, Location = new Point(235, 72), Size = new Size(75, 24) };
            AcceptButton = ok; CancelButton = cancel;
            Controls.AddRange(new Control[] { lbl, _box, ok, cancel });
        }

        public string Value { get { return _box.Text; } }

        public static string Ask(IWin32Window owner, string title, string prompt, string value)
        {
            using (var d = new InputDialog(title, prompt, value))
                return d.ShowDialog(owner) == DialogResult.OK ? d.Value : null;
        }
    }

    /// <summary>Suchen und Ersetzen (nicht modal).</summary>
    public class FindReplaceDialog : OfficeForm
    {
        private readonly TextBox _find, _replace;
        private readonly CheckBox _matchCase, _wholeCell, _inFormulas;
        private readonly Label _replaceLbl;
        private readonly Button _replaceBtn, _replaceAllBtn;

        public event EventHandler FindNext;
        public event EventHandler ReplaceOne;
        public event EventHandler ReplaceAll;

        public FindReplaceDialog()
        {
            Text = "Suchen und Ersetzen";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(430, 160);
            Controls.Add(new Label { Text = "Suchen nach:", Location = new Point(10, 14), AutoSize = true });
            _find = new TextBox { Location = new Point(110, 11), Width = 210 };
            _replaceLbl = new Label { Text = "Ersetzen durch:", Location = new Point(10, 44), AutoSize = true };
            _replace = new TextBox { Location = new Point(110, 41), Width = 210 };
            _matchCase = new CheckBox { Text = "Groß-/Kleinschreibung beachten", Location = new Point(10, 76), AutoSize = true };
            _wholeCell = new CheckBox { Text = "Gesamten Zellinhalt vergleichen", Location = new Point(10, 98), AutoSize = true };
            _inFormulas = new CheckBox { Text = "In Formeln suchen", Location = new Point(10, 120), AutoSize = true, Checked = true };
            var next = new Button { Text = "Weitersuchen", Location = new Point(330, 10), Size = new Size(92, 24) };
            _replaceBtn = new Button { Text = "Ersetzen", Location = new Point(330, 40), Size = new Size(92, 24) };
            _replaceAllBtn = new Button { Text = "Alle ersetzen", Location = new Point(330, 70), Size = new Size(92, 24) };
            var close = new Button { Text = "Schließen", Location = new Point(330, 126), Size = new Size(92, 24), DialogResult = DialogResult.Cancel };
            next.Click += (s, e) => Raise(FindNext);
            _replaceBtn.Click += (s, e) => Raise(ReplaceOne);
            _replaceAllBtn.Click += (s, e) => Raise(ReplaceAll);
            close.Click += (s, e) => Hide();
            AcceptButton = next;
            CancelButton = close;
            Controls.AddRange(new Control[] { _find, _replaceLbl, _replace, _matchCase, _wholeCell, _inFormulas, next, _replaceBtn, _replaceAllBtn, close });
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }

        public void ShowMode(IWin32Window owner, bool replace)
        {
            Text = replace ? "Ersetzen" : "Suchen";
            _replace.Visible = _replaceLbl.Visible = _replaceBtn.Visible = _replaceAllBtn.Visible = replace;
            if (!Visible) Show(owner);
            Activate();
            _find.Focus();
            _find.SelectAll();
        }

        private void Raise(EventHandler h) { if (h != null) h(this, EventArgs.Empty); }

        public string FindText { get { return _find.Text; } }
        public string ReplaceText { get { return _replace.Text; } }
        public bool MatchCase { get { return _matchCase.Checked; } }
        public bool WholeCell { get { return _wholeCell.Checked; } }
        public bool InFormulas { get { return _inFormulas.Checked; } }
    }

    /// <summary>Dialog "Funktion einfügen".</summary>
    public class InsertFunctionDialog : OfficeForm
    {
        private readonly ComboBox _cat;
        private readonly ListBox _list;
        private readonly Label _syntax, _desc;

        public InsertFunctionDialog()
        {
            Text = "Funktion einfügen";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(420, 340);
            Controls.Add(new Label { Text = "Kategorie auswählen:", Location = new Point(10, 12), AutoSize = true });
            _cat = new ComboBox { Location = new Point(140, 9), Width = 270, DropDownStyle = ComboBoxStyle.DropDownList };
            _cat.Items.Add("Alle");
            foreach (var c in Functions.Catalog.Select(f => f.Category).Distinct()) _cat.Items.Add(c);
            Controls.Add(new Label { Text = "Funktion auswählen:", Location = new Point(10, 42), AutoSize = true });
            _list = new ListBox { Location = new Point(10, 60), Size = new Size(400, 180), IntegralHeight = false };
            _syntax = new Label { Location = new Point(10, 248), Size = new Size(400, 18), Font = new Font(Font, FontStyle.Bold) };
            _desc = new Label { Location = new Point(10, 268), Size = new Size(400, 34) };
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(254, 308), Size = new Size(75, 24) };
            var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, Location = new Point(335, 308), Size = new Size(75, 24) };
            AcceptButton = ok; CancelButton = cancel;
            Controls.AddRange(new Control[] { _cat, _list, _syntax, _desc, ok, cancel });
            _cat.SelectedIndexChanged += (s, e) => Fill();
            _list.SelectedIndexChanged += (s, e) =>
            {
                var f = _list.SelectedItem as FunctionItem;
                _syntax.Text = f != null ? f.Info.Syntax : "";
                _desc.Text = f != null ? f.Info.Description : "";
            };
            _list.DoubleClick += (s, e) => { if (_list.SelectedItem != null) { DialogResult = DialogResult.OK; Close(); } };
            _cat.SelectedIndex = 0;
        }

        private class FunctionItem
        {
            public FunctionInfo Info;
            public override string ToString() { return Info.German; }
        }

        private void Fill()
        {
            _list.Items.Clear();
            var cat = _cat.SelectedItem as string;
            foreach (var f in Functions.Catalog.Where(x => cat == "Alle" || x.Category == cat).OrderBy(x => x.German))
                _list.Items.Add(new FunctionItem { Info = f });
            if (_list.Items.Count > 0) _list.SelectedIndex = 0;
        }

        public string SelectedFunction
        {
            get { var f = _list.SelectedItem as FunctionItem; return f == null ? null : f.Info.German; }
        }
    }

    /// <summary>Diagrammfenster (Säulen, Balken, Linie, Kreis).</summary>
    public class ChartForm : OfficeForm
    {
        private readonly Chart _chart;
        private readonly ToolStripComboBox _type;

        public ChartForm(string title, string[] categories, string[] seriesNames, double[][] values)
        {
            Text = "Diagramm – " + title;
            Icon = IconFactory.GetIcon("chart", 32);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(680, 460);
            ShowInTaskbar = true;

            _chart = new Chart { Dock = DockStyle.Fill, BackColor = Color.White };
            var area = new ChartArea("main");
            area.AxisX.MajorGrid.LineColor = Color.Gainsboro;
            area.AxisY.MajorGrid.LineColor = Color.Gainsboro;
            area.AxisX.Interval = 1;
            _chart.ChartAreas.Add(area);
            _chart.Legends.Add(new Legend("legend") { Docking = Docking.Right });
            _chart.Titles.Add(new Title(title, Docking.Top, new Font("Arial", 12f, FontStyle.Bold), Color.Black));
            _chart.Palette = ChartColorPalette.None;
            _chart.PaletteCustomColors = new[]
            {
                Color.FromArgb(153, 153, 255), Color.FromArgb(153, 51, 102), Color.FromArgb(255, 255, 204), Color.FromArgb(204, 255, 255),
                Color.FromArgb(102, 0, 102), Color.FromArgb(255, 128, 128), Color.FromArgb(0, 102, 204), Color.FromArgb(204, 204, 255)
            };
            for (int s = 0; s < seriesNames.Length; s++)
            {
                var series = new Series(seriesNames[s]) { ChartArea = "main", Legend = "legend", BorderColor = Color.Black, BorderWidth = 1 };
                for (int i = 0; i < categories.Length; i++) series.Points.AddXY(categories[i], values[s][i]);
                _chart.Series.Add(series);
            }

            _type = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
            _type.Items.AddRange(new object[] { "Säulen", "Balken", "Linie", "Kreis", "Fläche", "Punkte" });
            _type.SelectedIndexChanged += (s, e) => ApplyType();
            var ts = CreateToolStrip(
                new ToolStripLabel("Diagrammtyp:"), _type, Sep(),
                Button("Kopieren", "copy", (s, e) => CopyToClipboard(), true),
                Button("Als Bild speichern...", "save", (s, e) => SaveImage(), true),
                Sep(),
                Button("Drucken", "print", (s, e) => _chart.Printing.Print(true), true));
            Controls.Add(_chart);
            Controls.Add(ts);
            _type.SelectedIndex = 0;
        }

        private void ApplyType()
        {
            SeriesChartType t;
            switch (_type.SelectedIndex)
            {
                case 1: t = SeriesChartType.Bar; break;
                case 2: t = SeriesChartType.Line; break;
                case 3: t = SeriesChartType.Pie; break;
                case 4: t = SeriesChartType.Area; break;
                case 5: t = SeriesChartType.Point; break;
                default: t = SeriesChartType.Column; break;
            }
            for (int i = 0; i < _chart.Series.Count; i++)
            {
                var s = _chart.Series[i];
                s.ChartType = t;
                s.BorderWidth = t == SeriesChartType.Line ? 3 : 1;
                s.MarkerStyle = t == SeriesChartType.Line || t == SeriesChartType.Point ? MarkerStyle.Circle : MarkerStyle.None;
                s.MarkerSize = 7;
                s.Enabled = t != SeriesChartType.Pie || i == 0;
                s.IsValueShownAsLabel = t == SeriesChartType.Pie;
                if (t == SeriesChartType.Pie) s.Legend = "legend";
            }
            _chart.Legends[0].Enabled = true;
        }

        private void CopyToClipboard()
        {
            using (var ms = new MemoryStream())
            {
                _chart.SaveImage(ms, ChartImageFormat.Png);
                ms.Position = 0;
                using (var img = Image.FromStream(ms))
                    Clipboard.SetImage(new Bitmap(img));
            }
        }

        private void SaveImage()
        {
            using (var dlg = new SaveFileDialog { Filter = "PNG-Bild (*.png)|*.png|JPEG-Bild (*.jpg)|*.jpg|Bitmap (*.bmp)|*.bmp", FileName = "Diagramm.png" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var fmt = dlg.FilterIndex == 2 ? ChartImageFormat.Jpeg : dlg.FilterIndex == 3 ? ChartImageFormat.Bmp : ChartImageFormat.Png;
                try { _chart.SaveImage(dlg.FileName, fmt); }
                catch (Exception ex) { Ui.Error(this, "Das Bild konnte nicht gespeichert werden.", ex); }
            }
        }
    }

    /// <summary>Dialog "Seite einrichten" mit Optionen für Gitternetz und Überschriften.</summary>
    public class PrintOptionsDialog : OfficeForm
    {
        public readonly CheckBox GridLines, Headings, SelectionOnly;

        public PrintOptionsDialog(bool grid, bool headings, bool hasSelection)
        {
            Text = "Drucken – Optionen";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(300, 140);
            GridLines = new CheckBox { Text = "Gitternetzlinien drucken", Checked = grid, Location = new Point(12, 12), AutoSize = true };
            Headings = new CheckBox { Text = "Zeilen- und Spaltenüberschriften", Checked = headings, Location = new Point(12, 36), AutoSize = true };
            SelectionOnly = new CheckBox { Text = "Nur Markierung drucken", Enabled = hasSelection, Location = new Point(12, 60), AutoSize = true };
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(134, 104), Size = new Size(75, 24) };
            var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, Location = new Point(215, 104), Size = new Size(75, 24) };
            AcceptButton = ok; CancelButton = cancel;
            Controls.AddRange(new Control[] { GridLines, Headings, SelectionOnly, ok, cancel });
        }
    }
}
