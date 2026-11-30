using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Common.Controls;
using BenteOffice.Common.Icons;
using BenteOffice.Mail.Exchange;
using Microsoft.Exchange.WebServices.Data;

namespace BenteOffice.Mail.UI
{
    /// <summary>Auswahl bei mehrdeutigen Namen ("Namen überprüfen").</summary>
    public class ChooseNameDialog : OfficeForm
    {
        private readonly ListView _list = new ListView { View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false, Dock = DockStyle.Fill };

        public EmailAddress Selected { get; private set; }

        public ChooseNameDialog(string name, List<EmailAddress> matches)
        {
            Text = "Namen überprüfen";
            ClientSize = new Size(460, 300);
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            var lbl = new Label { Text = "Es wurden mehrere Übereinstimmungen für \"" + name + "\" gefunden. Bitte wählen Sie einen Eintrag:", Dock = DockStyle.Top, Height = 32, Padding = new Padding(6) };
            _list.Columns.Add("Name", 200);
            _list.Columns.Add("E-Mail-Adresse", 230);
            foreach (var m in matches) _list.Items.Add(new ListViewItem(new[] { m.Name, m.Address }) { Tag = m, ImageKey = "u" });
            _list.SmallImageList = new ImageList();
            _list.SmallImageList.Images.Add("u", IconFactory.Get("user"));
            if (_list.Items.Count > 0) _list.Items[0].Selected = true;
            _list.DoubleClick += (s, e) => Accept();

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(4) };
            var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel };
            var ok = new Button { Text = "OK" };
            ok.Click += (s, e) => Accept();
            buttons.Controls.Add(cancel); buttons.Controls.Add(ok);
            AcceptButton = ok; CancelButton = cancel;

            var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6, 0, 6, 0) };
            body.Controls.Add(_list);
            Controls.Add(body);
            Controls.Add(buttons);
            Controls.Add(lbl);
        }

        private void Accept()
        {
            if (_list.SelectedItems.Count == 0) return;
            Selected = (EmailAddress)_list.SelectedItems[0].Tag;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    /// <summary>Adressbuch: Suche in der globalen Adressliste und in den Kontakten.</summary>
    public class AddressBookDialog : OfficeForm
    {
        private readonly MailContext _ctx;
        private readonly TextBox _search = new TextBox { Width = 220 };
        private readonly ComboBox _source = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        private readonly ListView _list = new ListView { View = View.Details, FullRowSelect = true, HideSelection = false, Dock = DockStyle.Fill };
        private readonly TextBox _to = new TextBox(), _cc = new TextBox(), _bcc = new TextBox();
        private List<EmailAddress> _contacts;
        private readonly bool _pickOnly;

        public string ToText { get { return _to.Text; } }
        public string CcText { get { return _cc.Text; } }
        public string BccText { get { return _bcc.Text; } }

        /// <param name="pickOnly">Nur Adressbuch durchsuchen (ohne Empfängerfelder).</param>
        public AddressBookDialog(MailContext ctx, string to, string cc, string bcc, bool pickOnly = false)
        {
            _ctx = ctx;
            _pickOnly = pickOnly;
            Text = pickOnly ? "Adressbuch" : "Namen auswählen";
            Icon = IconFactory.GetIcon("addressbook");
            ClientSize = new Size(640, pickOnly ? 420 : 480);
            MinimumSize = new Size(500, 360);
            ShowInTaskbar = pickOnly;

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(4, 6, 4, 0) };
            top.Controls.Add(new Label { Text = "Name eingeben oder auswählen:", AutoSize = true, Margin = new Padding(3, 4, 3, 0) });
            top.Controls.Add(_search);
            var find = new Button { Text = "Suchen", Height = 22 };
            top.Controls.Add(find);
            top.Controls.Add(new Label { Text = "Adressbuch:", AutoSize = true, Margin = new Padding(12, 4, 3, 0) });
            top.Controls.Add(_source);
            _source.Items.AddRange(new object[] { "Globale Adressliste", "Kontakte" });
            _source.SelectedIndex = 1;

            _list.Columns.Add("Name", 250);
            _list.Columns.Add("E-Mail-Adresse", 300);
            _list.SmallImageList = new ImageList();
            _list.SmallImageList.Images.Add("u", IconFactory.Get("user"));

            var listPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6, 2, 6, 2) };
            listPanel.Controls.Add(_list);

            var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = pickOnly ? 40 : 136, ColumnCount = 2, Padding = new Padding(6) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            if (!pickOnly)
            {
                AddRow(bottom, "An ->", _to, to);
                AddRow(bottom, "Cc ->", _cc, cc);
                AddRow(bottom, "Bcc ->", _bcc, bcc);
            }
            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Height = 30 };
            var cancel = new Button { Text = pickOnly ? "Schließen" : "Abbrechen", DialogResult = DialogResult.Cancel };
            buttons.Controls.Add(cancel);
            if (!pickOnly)
            {
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK };
                buttons.Controls.Add(ok);
                AcceptButton = ok;
            }
            else
            {
                var newMail = new Button { Text = "Neue Nachricht", AutoSize = true };
                newMail.Click += (s, e) =>
                {
                    var sel = Selected().ToList();
                    if (sel.Count == 0) return;
                    new ComposeForm(_ctx, ComposeMode.New, null, Recipients.Format(sel)).Show();
                };
                buttons.Controls.Add(newMail);
            }
            CancelButton = cancel;
            bottom.Controls.Add(buttons, 1, pickOnly ? 0 : 3);
            if (!pickOnly) bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));

            Controls.Add(listPanel);
            Controls.Add(bottom);
            Controls.Add(top);

            find.Click += (s, e) => DoSearch();
            _search.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { DoSearch(); e.SuppressKeyPress = true; } };
            _source.SelectedIndexChanged += (s, e) => DoSearch();
            _list.DoubleClick += (s, e) => { if (!_pickOnly) AddTo(_to); };
            Shown += (s, e) => DoSearch();
        }

        private void AddRow(TableLayoutPanel t, string text, TextBox box, string value)
        {
            var b = new Button { Text = text, Width = 80 };
            b.Click += (s, e) => AddTo(box);
            box.Dock = DockStyle.Fill;
            box.Text = value;
            t.Controls.Add(b);
            t.Controls.Add(box);
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        }

        private IEnumerable<EmailAddress> Selected()
        {
            return _list.SelectedItems.Cast<ListViewItem>().Select(i => (EmailAddress)i.Tag);
        }

        private void AddTo(TextBox box)
        {
            var sel = Selected().ToList();
            if (sel.Count == 0) return;
            var existing = box.Text.Trim().TrimEnd(';');
            box.Text = (existing.Length > 0 ? existing + "; " : "") + Recipients.Format(sel) + "; ";
        }

        private async void DoSearch()
        {
            var query = _search.Text.Trim();
            var source = _source.SelectedIndex;
            _list.Items.Clear();
            try
            {
                List<EmailAddress> results;
                if (source == 0)
                {
                    if (query.Length == 0)
                    {
                        _list.Items.Add(new ListViewItem("Geben Sie einen Namen ein und klicken Sie auf \"Suchen\".") { ForeColor = Color.Gray });
                        return;
                    }
                    results = await Ui.RunAsync(this, () => _ctx.Client.ResolveNames(query, true));
                }
                else
                {
                    if (_contacts == null)
                    {
                        var client = _ctx.Client;
                        _contacts = await Ui.RunAsync(this, () =>
                        {
                            var list = new List<EmailAddress>();
                            foreach (var c in client.FindContacts(client.GetFolderId(WellKnownFolderName.Contacts)))
                            {
                                foreach (var key in new[] { EmailAddressKey.EmailAddress1, EmailAddressKey.EmailAddress2, EmailAddressKey.EmailAddress3 })
                                {
                                    EmailAddress addr;
                                    if (c.EmailAddresses.TryGetValue(key, out addr) && addr != null && !string.IsNullOrEmpty(addr.Address))
                                        list.Add(new EmailAddress(c.DisplayName, addr.Address));
                                }
                            }
                            return list;
                        });
                    }
                    results = _contacts.Where(c => query.Length == 0 ||
                                                   (c.Name ?? "").IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                                                   (c.Address ?? "").IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
                }
                _list.BeginUpdate();
                foreach (var r in results.OrderBy(r => r.Name))
                    _list.Items.Add(new ListViewItem(new[] { r.Name, r.Address }) { Tag = r, ImageKey = "u" });
                _list.EndUpdate();
                if (results.Count == 0)
                    _list.Items.Add(new ListViewItem("Keine Einträge gefunden.") { ForeColor = Color.Gray });
            }
            catch (Exception ex)
            {
                Ui.Error(this, "Die Suche im Adressbuch ist fehlgeschlagen.", ex);
            }
        }
    }

    /// <summary>Empfängerfeld mit automatischer Vervollständigung aus zuletzt verwendeten Adressen.</summary>
    public class RecipientBox : TextBox
    {
        private readonly NicknameCache _cache;
        private readonly ListBox _suggest = new ListBox { IntegralHeight = true, BorderStyle = BorderStyle.FixedSingle };
        private readonly ToolStripDropDown _popup;
        private bool _inserting;

        public RecipientBox(NicknameCache cache)
        {
            _cache = cache;
            var host = new ToolStripControlHost(_suggest) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false };
            _popup = new ToolStripDropDown { AutoClose = true, Padding = Padding.Empty, DropShadowEnabled = true };
            _popup.Items.Add(host);
            _suggest.Click += (s, e) => Accept();
            _suggest.Height = 120;
        }

        private string CurrentToken(out int start)
        {
            var text = Text.Substring(0, Math.Min(SelectionStart, Text.Length));
            start = text.LastIndexOf(';') + 1;
            return text.Substring(start).Trim();
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            if (_inserting || !Focused) return;
            int start;
            var token = CurrentToken(out start);
            var matches = token.Length >= 2 ? _cache.Search(token).ToList() : new List<string>();
            if (matches.Count == 0) { _popup.Close(); return; }
            _suggest.Items.Clear();
            foreach (var m in matches) _suggest.Items.Add(m);
            _suggest.SelectedIndex = 0;
            _suggest.Width = Math.Max(Width, 300);
            _suggest.Height = Math.Min(10, matches.Count) * _suggest.ItemHeight + 4;
            ((ToolStripControlHost)_popup.Items[0]).Size = _suggest.Size;
            if (!_popup.Visible) _popup.Show(this, new System.Drawing.Point(0, Height));
            Focus();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_popup.Visible)
            {
                if (e.KeyCode == Keys.Down) { _suggest.SelectedIndex = Math.Min(_suggest.Items.Count - 1, _suggest.SelectedIndex + 1); e.Handled = true; return; }
                if (e.KeyCode == Keys.Up) { _suggest.SelectedIndex = Math.Max(0, _suggest.SelectedIndex - 1); e.Handled = true; return; }
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Tab) { Accept(); e.Handled = true; e.SuppressKeyPress = true; return; }
                if (e.KeyCode == Keys.Escape) { _popup.Close(); e.Handled = true; return; }
            }
            base.OnKeyDown(e);
        }

        protected override void OnLeave(EventArgs e)
        {
            base.OnLeave(e);
            if (!_suggest.Focused) _popup.Close();
        }

        private void Accept()
        {
            if (_suggest.SelectedItem == null) return;
            int start;
            CurrentToken(out start);
            var before = Text.Substring(0, start);
            var after = SelectionStart < Text.Length ? Text.Substring(SelectionStart) : "";
            var nextSep = after.IndexOf(';');
            after = nextSep >= 0 ? after.Substring(nextSep + 1) : "";
            _inserting = true;
            var insert = (before.Length > 0 ? " " : "") + _suggest.SelectedItem + "; ";
            Text = before + insert + after.TrimStart();
            SelectionStart = before.Length + insert.Length;
            _inserting = false;
            _popup.Close();
            Focus();
        }
    }
}
