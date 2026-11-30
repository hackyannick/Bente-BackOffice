using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Common.Icons;
using BenteOffice.Common.Spelling;
using BenteOffice.Text.Spelling;

namespace BenteOffice.Text.Dialogs
{
    /// <summary>Dialog "Rechtschreibung" (F7) im Stil von Word 2003.</summary>
    public class SpellingDialog : DialogBase
    {
        private readonly RichTextBoxEx _rtb;
        private readonly SpellingController _ctl;
        private readonly TextSettings _settings;
        private readonly RichTextBox _context = new RichTextBox { ReadOnly = true, BackColor = Color.White, ScrollBars = RichTextBoxScrollBars.Vertical, DetectUrls = false, Font = new Font("Tahoma", 9f) };
        private readonly TextBox _changeTo = new TextBox();
        private readonly ListBox _suggestions = new ListBox { IntegralHeight = false, Font = new Font("Tahoma", 9f) };
        private readonly ComboBox _language = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly Button _ignoreOnce, _ignoreAll, _add, _change, _changeAll, _options;
        private readonly Label _notFound = new Label { AutoSize = true, Text = "Nicht im Wörterbuch:" };
        private readonly Dictionary<string, string> _autoChange = new Dictionary<string, string>(StringComparer.Ordinal);

        private SpellToken _current;
        private int _pos, _startPos;
        private bool _wrapped, _changedSomething;

        public SpellingDialog(RichTextBoxEx rtb, SpellingController ctl, TextSettings settings)
            : base("Rechtschreibung", 590, 360, false)
        {
            _rtb = rtb;
            _ctl = ctl;
            _settings = settings;
            Icon = IconFactory.GetIcon("spell");
            OkButton.Text = "Abbrechen";
            OkButton.DialogResult = DialogResult.Cancel;

            _notFound.Location = new Point(12, 12);
            _context.SetBounds(12, 30, 390, 74);
            var changeLbl = new Label { Text = "Ändern &in:", AutoSize = true, Location = new Point(12, 114) };
            _changeTo.SetBounds(80, 111, 322, 22);
            var sugLbl = new Label { Text = "&Vorschläge:", AutoSize = true, Location = new Point(12, 142) };
            _suggestions.SetBounds(12, 160, 390, 132);
            var langLbl = new Label { Text = "Wörterbuchsprache:", AutoSize = true, Location = new Point(12, 305) };
            _language.SetBounds(130, 301, 200, 22);

            Func<string, int, Button> btn = (text, y) => { var b = new Button { Text = text, Location = new Point(414, y), Size = new Size(164, 24) }; Controls.Add(b); return b; };
            _ignoreOnce = btn("&Einmal ignorieren", 30);
            _ignoreAll = btn("&Alle ignorieren", 58);
            _add = btn("Zum &Wörterbuch hinzufügen", 86);
            _change = btn("Ä&ndern", 160);
            _changeAll = btn("Alle ä&ndern", 188);
            _options = btn("&Optionen...", 262);
            OkButton.SetBounds(414, 324, 164, 24);

            Controls.AddRange(new Control[] { _notFound, _context, changeLbl, _changeTo, sugLbl, _suggestions, langLbl, _language });
            AcceptButton = _change;

            foreach (var l in SpellChecker.AvailableLanguages) _language.Items.Add(l);
            _language.SelectedItem = _ctl.Language;

            _suggestions.SelectedIndexChanged += (s, e) =>
            {
                if (_suggestions.SelectedItem is string) _changeTo.Text = (string)_suggestions.SelectedItem;
            };
            _suggestions.DoubleClick += (s, e) => Change(false);
            _ignoreOnce.Click += (s, e) => { _pos = _current.End; FindNext(); };
            _ignoreAll.Click += (s, e) => { SpellChecker.IgnoreAll(_current.Text); _pos = _current.End; FindNext(); };
            _add.Click += (s, e) => { SpellChecker.AddToUserDictionary(_current.Text); _pos = _current.End; FindNext(); };
            _change.Click += (s, e) => Change(false);
            _changeAll.Click += (s, e) => Change(true);
            _options.Click += (s, e) =>
            {
                using (var dlg = new SpellingOptionsDialog(_settings, _ctl)) dlg.ShowDialog(this);
                FindNext();
            };
            _language.SelectedIndexChanged += async (s, e) =>
            {
                var lang = _language.SelectedItem as SpellLanguage;
                if (lang == null || lang == _ctl.Language) return;
                _settings.SpellLanguage = lang.Code;
                _settings.Save();
                await _ctl.SetLanguageAsync(lang);
                Text = "Rechtschreibung: " + lang.DisplayName;
                FindNext();
            };

            _pos = _startPos = rtb.SelectionStart;
            Text = "Rechtschreibung: " + (_ctl.Language != null ? _ctl.Language.DisplayName : "");
            Shown += (s, e) => FindNext();
        }

        private void FindNext()
        {
            var checker = _ctl.Checker;
            if (checker == null)
            {
                Ui.Error(this, "Für die gewählte Sprache ist kein Wörterbuch verfügbar.");
                Close();
                return;
            }
            var text = _rtb.Text;
            List<SpellToken> errors;
            Cursor = Cursors.WaitCursor;
            try { errors = checker.FindErrors(text); }
            finally { Cursor = Cursors.Default; }

            while (true)
            {
                var candidate = errors.Where(t => t.Start >= _pos && (!_wrapped || t.Start < _startPos)).OrderBy(t => t.Start).Cast<SpellToken?>().FirstOrDefault();
                if (candidate.HasValue)
                {
                    string replacement;
                    if (_autoChange.TryGetValue(candidate.Value.Text, out replacement))
                    {
                        // "Alle ändern" gilt auch für spätere Vorkommen
                        Replace(candidate.Value, replacement);
                        text = _rtb.Text;
                        errors = checker.FindErrors(text);
                        continue;
                    }
                    Show(candidate.Value, text);
                    return;
                }
                if (!_wrapped && _startPos > 0)
                {
                    _wrapped = true;
                    _pos = 0;
                    continue;
                }
                break;
            }
            Ui.Info(this, "Die Rechtschreibprüfung ist abgeschlossen.");
            DialogResult = DialogResult.OK;
            Close();
        }

        private void Show(SpellToken token, string text)
        {
            _current = token;
            _rtb.Select(token.Start, token.Length);

            // Satz um das Wort herum als Kontext
            int s = token.Start, e = token.End;
            while (s > 0 && token.Start - s < 160 && ".!?\n\r".IndexOf(text[s - 1]) < 0) s--;
            while (e < text.Length && e - token.End < 160 && ".!?\n\r".IndexOf(text[e]) < 0) e++;
            if (e < text.Length && ".!?".IndexOf(text[e]) >= 0) e++;
            var sentence = text.Substring(s, e - s).TrimStart();
            int offset = token.Start - s - (text.Substring(s, e - s).Length - sentence.Length);
            _context.Text = sentence;
            _context.SelectAll();
            _context.SelectionColor = Color.Black;
            _context.SelectionFont = new Font("Tahoma", 9f);
            if (offset >= 0 && offset + token.Length <= sentence.Length)
            {
                _context.Select(offset, token.Length);
                _context.SelectionColor = Color.Red;
                _context.SelectionFont = new Font("Tahoma", 9f, FontStyle.Bold);
            }
            _context.Select(0, 0);

            _suggestions.Items.Clear();
            List<string> sugg;
            Cursor = Cursors.WaitCursor;
            try { sugg = _ctl.Checker.Suggest(token.Text, 10); }
            finally { Cursor = Cursors.Default; }
            if (sugg.Count == 0)
            {
                _suggestions.Items.Add("(Keine Vorschläge)");
                _changeTo.Text = token.Text;
            }
            else
            {
                foreach (var x in sugg) _suggestions.Items.Add(x);
                _suggestions.SelectedIndex = 0;
            }
            _changeTo.Focus();
            _changeTo.SelectAll();
        }

        private int Replace(SpellToken token, string replacement)
        {
            _ctl.Replace(token, replacement);
            int delta = replacement.Length - token.Length;
            if (token.Start < _startPos) _startPos += delta;
            _changedSomething = true;
            OkButton.Text = "Schließen";
            return delta;
        }

        private void Change(bool all)
        {
            var replacement = _changeTo.Text;
            if (replacement.Length == 0 || replacement == _current.Text) { _pos = _current.End; FindNext(); return; }
            if (!all)
            {
                Replace(_current, replacement);
                _pos = _current.Start + replacement.Length;
                FindNext();
                return;
            }
            _autoChange[_current.Text] = replacement;
            // alle Vorkommen von hinten nach vorne ersetzen, damit die Positionen stimmen
            var text = _rtb.Text;
            var matches = SpellChecker.Tokenize(text).Where(t => t.Text == _current.Text).OrderByDescending(t => t.Start).ToList();
            int shiftBefore = 0;
            foreach (var m in matches)
            {
                var d = Replace(m, replacement);
                if (m.Start < _current.Start) shiftBefore += d;
            }
            _pos = _current.Start + shiftBefore + replacement.Length;
            FindNext();
        }

        public bool ChangedSomething { get { return _changedSomething; } }
    }

    /// <summary>Optionen der Rechtschreibprüfung.</summary>
    public class SpellingOptionsDialog : DialogBase
    {
        private readonly CheckBox _asYouType = new CheckBox { Text = "Rechtschreibung während der &Eingabe überprüfen", AutoSize = true };
        private readonly CheckBox _upper = new CheckBox { Text = "Wörter in &GROSSBUCHSTABEN ignorieren", AutoSize = true };
        private readonly CheckBox _digits = new CheckBox { Text = "Wörter mit &Zahlen ignorieren", AutoSize = true };
        private readonly ComboBox _language = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };

        public SpellingOptionsDialog(TextSettings settings, SpellingController ctl) : base("Rechtschreibung – Optionen", 400, 250)
        {
            Icon = IconFactory.GetIcon("spell");
            var group = new GroupBox { Text = "Rechtschreibung", Location = new Point(12, 10), Size = new Size(376, 110) };
            _asYouType.Location = new Point(12, 22);
            _upper.Location = new Point(12, 48);
            _digits.Location = new Point(12, 74);
            group.Controls.AddRange(new Control[] { _asYouType, _upper, _digits });

            var langLbl = new Label { Text = "Wörterbuchsprache:", AutoSize = true, Location = new Point(14, 135) };
            _language.Location = new Point(130, 131);
            foreach (var l in SpellChecker.AvailableLanguages) _language.Items.Add(l);
            _language.SelectedItem = ctl.Language ?? SpellChecker.FindLanguage(settings.SpellLanguage);

            var userDict = new Button { Text = "&Benutzerwörterbuch...", Location = new Point(12, 168), Size = new Size(150, 24) };
            userDict.Click += (s, e) => { using (var d = new UserDictionaryDialog()) d.ShowDialog(this); };
            Controls.AddRange(new Control[] { group, langLbl, _language, userDict });

            _asYouType.Checked = settings.SpellAsYouType;
            _upper.Checked = settings.SpellIgnoreUppercase;
            _digits.Checked = settings.SpellIgnoreDigits;

            OkButton.Click += async (s, e) =>
            {
                settings.SpellAsYouType = _asYouType.Checked;
                settings.SpellIgnoreUppercase = _upper.Checked;
                settings.SpellIgnoreDigits = _digits.Checked;
                SpellChecker.IgnoreUppercase = _upper.Checked;
                SpellChecker.IgnoreWordsWithDigits = _digits.Checked;
                var lang = _language.SelectedItem as SpellLanguage;
                if (lang != null) settings.SpellLanguage = lang.Code;
                settings.Save();
                ctl.CheckAsYouType = _asYouType.Checked;
                if (lang != null && lang != ctl.Language) await ctl.SetLanguageAsync(lang);
                else ctl.Recheck();
            };
        }
    }

    /// <summary>Eigene Wörter verwalten (%APPDATA%\BenteOffice\benutzer.dic).</summary>
    public class UserDictionaryDialog : DialogBase
    {
        private readonly ListBox _list = new ListBox { Sorted = true, IntegralHeight = false };
        private readonly TextBox _word = new TextBox();

        public UserDictionaryDialog() : base("Benutzerwörterbuch", 360, 340, false)
        {
            Icon = IconFactory.GetIcon("spell");
            var lbl = new Label { Text = "&Wort:", AutoSize = true, Location = new Point(12, 14) };
            _word.SetBounds(60, 11, 186, 22);
            var add = new Button { Text = "&Hinzufügen", Location = new Point(254, 10), Size = new Size(94, 24) };
            _list.SetBounds(12, 44, 234, 250);
            var del = new Button { Text = "&Löschen", Location = new Point(254, 44), Size = new Size(94, 24) };
            Controls.AddRange(new Control[] { lbl, _word, add, _list, del });
            AcceptButton = add;
            Fill();
            add.Click += (s, e) =>
            {
                var w = _word.Text.Trim();
                if (w.Length == 0) return;
                SpellChecker.AddToUserDictionary(w);
                _word.Text = "";
                Fill();
            };
            del.Click += (s, e) =>
            {
                foreach (var w in _list.SelectedItems.Cast<string>().ToList()) SpellChecker.RemoveFromUserDictionary(w);
                Fill();
            };
            _list.SelectionMode = SelectionMode.MultiExtended;
            _list.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) del.PerformClick(); };
        }

        private void Fill()
        {
            _list.Items.Clear();
            foreach (var w in SpellChecker.UserWords) _list.Items.Add(w);
        }
    }
}
