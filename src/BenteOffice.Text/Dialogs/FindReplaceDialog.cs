using System;
using System.Drawing;
using System.Windows.Forms;
using BenteOffice.Common.Controls;

namespace BenteOffice.Text.Dialogs
{
    /// <summary>Nicht modaler Dialog "Suchen und Ersetzen" mit den Registern Suchen, Ersetzen und Gehe zu.</summary>
    public class FindReplaceDialog : OfficeForm
    {
        private readonly RichTextBox _rtb;
        private readonly TabControl _tabs;
        private readonly TextBox _findFind, _findReplace, _replaceWith;
        private readonly CheckBox _matchCase, _wholeWord, _up;
        private readonly NumericUpDown _line;

        public FindReplaceDialog(RichTextBox rtb)
        {
            _rtb = rtb;
            Text = "Suchen und Ersetzen";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(470, 230);

            _tabs = new TabControl { Location = new Point(8, 8), Size = new Size(454, 180) };
            var tFind = new TabPage("Suchen");
            var tReplace = new TabPage("Ersetzen");
            var tGoto = new TabPage("Gehe zu");
            _tabs.TabPages.AddRange(new[] { tFind, tReplace, tGoto });

            tFind.Controls.Add(new Label { Text = "Suchen nach:", Location = new Point(10, 18), AutoSize = true });
            _findFind = new TextBox { Location = new Point(100, 15), Width = 330 };
            tFind.Controls.Add(_findFind);

            tReplace.Controls.Add(new Label { Text = "Suchen nach:", Location = new Point(10, 18), AutoSize = true });
            _findReplace = new TextBox { Location = new Point(100, 15), Width = 330 };
            tReplace.Controls.Add(new Label { Text = "Ersetzen durch:", Location = new Point(10, 50), AutoSize = true });
            _replaceWith = new TextBox { Location = new Point(100, 47), Width = 330 };
            tReplace.Controls.Add(_findReplace);
            tReplace.Controls.Add(_replaceWith);
            _findFind.TextChanged += (s, e) => { if (_findReplace.Text != _findFind.Text) _findReplace.Text = _findFind.Text; };
            _findReplace.TextChanged += (s, e) => { if (_findFind.Text != _findReplace.Text) _findFind.Text = _findReplace.Text; };

            tGoto.Controls.Add(new Label { Text = "Zeilennummer eingeben:", Location = new Point(10, 18), AutoSize = true });
            _line = new NumericUpDown { Location = new Point(160, 15), Width = 90, Minimum = 1, Maximum = 1000000 };
            tGoto.Controls.Add(_line);

            _matchCase = new CheckBox { Text = "Groß-/Kleinschreibung beachten", Location = new Point(10, 90), AutoSize = true };
            _wholeWord = new CheckBox { Text = "Nur ganzes Wort suchen", Location = new Point(10, 112), AutoSize = true };
            _up = new CheckBox { Text = "Nach oben suchen", Location = new Point(10, 134), AutoSize = true };
            _tabs.SelectedIndexChanged += (s, e) => MoveOptions();
            Controls.Add(_tabs);

            var btnNext = new Button { Text = "&Weitersuchen", Location = new Point(140, 196), Size = new Size(100, 25) };
            var btnReplace = new Button { Text = "&Ersetzen", Location = new Point(246, 196), Size = new Size(70, 25) };
            var btnAll = new Button { Text = "&Alle ersetzen", Location = new Point(322, 196), Size = new Size(90, 25) };
            var btnGo = new Button { Text = "&Gehe zu", Location = new Point(246, 196), Size = new Size(70, 25) };
            var btnClose = new Button { Text = "Schließen", Location = new Point(412 - 22, 196), Size = new Size(72, 25) };
            btnAll.Location = new Point(320, 196); btnAll.Size = new Size(66, 25); btnAll.Text = "&Alle";
            btnClose.Location = new Point(390, 196);
            btnNext.Click += (s, e) => FindNext();
            btnReplace.Click += (s, e) => ReplaceOne();
            btnAll.Click += (s, e) => ReplaceAll();
            btnGo.Click += (s, e) => GoToLine();
            btnClose.Click += (s, e) => Hide();
            Controls.AddRange(new Control[] { btnNext, btnReplace, btnAll, btnGo, btnClose });
            CancelButton = btnClose;
            AcceptButton = btnNext;

            EventHandler update = (s, e) =>
            {
                int i = _tabs.SelectedIndex;
                btnNext.Visible = i != 2;
                btnReplace.Visible = btnAll.Visible = i == 1;
                btnGo.Visible = i == 2;
                AcceptButton = i == 2 ? btnGo : btnNext;
            };
            _tabs.SelectedIndexChanged += update;
            update(null, null);
            MoveOptions();

            FormClosing += (s, e) =>
            {
                if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            };
        }

        private void MoveOptions()
        {
            var page = _tabs.SelectedTab;
            if (_tabs.SelectedIndex == 2)
            {
                foreach (var c in new Control[] { _matchCase, _wholeWord, _up }) if (c.Parent != null) c.Parent.Controls.Remove(c);
                return;
            }
            page.Controls.Add(_matchCase);
            page.Controls.Add(_wholeWord);
            page.Controls.Add(_up);
        }

        public void ShowTab(int index, IWin32Window owner)
        {
            _tabs.SelectedIndex = index;
            if (_rtb.SelectionLength > 0 && _rtb.SelectionLength < 100 && !_rtb.SelectedText.Contains("\n"))
                _findFind.Text = _rtb.SelectedText;
            if (!Visible) Show(owner);
            Activate();
            if (index == 2) { _line.Select(0, 10); _line.Focus(); }
            else if (index == 1) _findReplace.Focus();
            else _findFind.Focus();
        }

        private RichTextBoxFinds Options
        {
            get
            {
                var o = RichTextBoxFinds.None;
                if (_matchCase.Checked) o |= RichTextBoxFinds.MatchCase;
                if (_wholeWord.Checked) o |= RichTextBoxFinds.WholeWord;
                if (_up.Checked) o |= RichTextBoxFinds.Reverse;
                return o;
            }
        }

        public bool FindNext()
        {
            var what = _findFind.Text;
            if (string.IsNullOrEmpty(what)) return false;
            int idx;
            if (_up.Checked)
                idx = _rtb.SelectionStart > 0 ? _rtb.Find(what, 0, _rtb.SelectionStart, Options) : -1;
            else
            {
                int start = _rtb.SelectionStart + _rtb.SelectionLength;
                idx = start < _rtb.TextLength ? _rtb.Find(what, start, Options) : -1;
            }
            if (idx < 0)
            {
                MessageBox.Show(this, "Das Dokument wurde durchsucht. Das Suchelement wurde nicht gefunden.", "Bente Text", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            _rtb.ScrollToCaret();
            return true;
        }

        private bool SelectionMatches()
        {
            var sel = _rtb.SelectedText;
            return sel.Length > 0 && string.Equals(sel, _findFind.Text, _matchCase.Checked ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
        }

        private void ReplaceOne()
        {
            if (SelectionMatches()) _rtb.SelectedText = _replaceWith.Text;
            FindNext();
        }

        private void ReplaceAll()
        {
            var what = _findFind.Text;
            if (string.IsNullOrEmpty(what)) return;
            int count = 0, pos = 0;
            var opts = Options & ~RichTextBoxFinds.Reverse;
            while (pos <= _rtb.TextLength)
            {
                int idx = _rtb.Find(what, pos, opts);
                if (idx < 0) break;
                _rtb.SelectedText = _replaceWith.Text;
                pos = idx + _replaceWith.Text.Length;
                count++;
                if (pos >= _rtb.TextLength) break;
            }
            MessageBox.Show(this, "Bente Text hat den Suchvorgang beendet und " + count + " Ersetzung(en) vorgenommen.", "Bente Text", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void GoToLine()
        {
            int line = (int)_line.Value - 1;
            int idx = _rtb.GetFirstCharIndexFromLine(line);
            if (idx < 0)
            {
                MessageBox.Show(this, "Diese Zeile gibt es im Dokument nicht.", "Bente Text", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            _rtb.Select(idx, 0);
            _rtb.ScrollToCaret();
            _rtb.Focus();
        }
    }
}
