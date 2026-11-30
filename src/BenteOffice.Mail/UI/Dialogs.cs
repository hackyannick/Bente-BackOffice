using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Common.Controls;
using BenteOffice.Common.Icons;
using BenteOffice.Common.Theming;
using BenteOffice.Mail.Exchange;
using Microsoft.Exchange.WebServices.Data;

namespace BenteOffice.Mail.UI
{
    /// <summary>Extras → Optionen.</summary>
    public class OptionsDialog : OfficeForm
    {
        private readonly MailContext _ctx;
        private readonly NumericUpDown _poll = new NumericUpDown { Minimum = 1, Maximum = 120, Width = 60 };
        private readonly NumericUpDown _markRead = new NumericUpDown { Minimum = 0, Maximum = 60, Width = 60 };
        private readonly CheckBox _block = new CheckBox { Text = "Externe Bilder in HTML-Nachrichten blockieren", AutoSize = true };
        private readonly CheckBox _alert = new CheckBox { Text = "Desktopbenachrichtigung bei neuen Nachrichten anzeigen", AutoSize = true };
        private readonly CheckBox _confirmDelete = new CheckBox { Text = "Vor dem Löschen nachfragen", AutoSize = true };
        private readonly CheckBox _emptyOnExit = new CheckBox { Text = "Ordner \"Gelöschte Objekte\" beim Beenden leeren", AutoSize = true };
        private readonly ComboBox _font = new ComboBox { Width = 180 };
        private readonly NumericUpDown _size = new NumericUpDown { Minimum = 8, Maximum = 24, Width = 50 };
        private readonly TextBox _signature = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true, Height = 120, Width = 440 };
        private readonly CheckBox _sigReplies = new CheckBox { Text = "Signatur auch in Antworten und Weiterleitungen einfügen", AutoSize = true };
        private readonly ComboBox _theme = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };

        public OptionsDialog(MailContext ctx)
        {
            _ctx = ctx;
            Text = "Optionen";
            ClientSize = new Size(500, 420);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;

            var tabs = new TabControl { Dock = DockStyle.Fill };
            var t1 = new TabPage("Einstellungen");
            var t2 = new TabPage("E-Mail-Format");
            var t3 = new TabPage("Weitere");
            tabs.TabPages.AddRange(new[] { t1, t2, t3 });

            var o = ctx.Options;
            _poll.Value = Math.Max(1, Math.Min(120, o.PollMinutes));
            _markRead.Value = Math.Max(0, Math.Min(60, o.MarkReadSeconds));
            _block.Checked = o.BlockExternalImages;
            _alert.Checked = o.ShowDesktopAlert;
            _confirmDelete.Checked = o.ConfirmDelete;
            _emptyOnExit.Checked = o.EmptyDeletedOnExit;
            using (var fonts = new System.Drawing.Text.InstalledFontCollection())
                _font.Items.AddRange(fonts.Families.Select(f => (object)f.Name).ToArray());
            _font.Text = o.ComposeFont;
            _size.Value = Math.Max(8, Math.Min(24, o.ComposeFontSizePt));
            _signature.Text = o.SignatureHtml;
            _sigReplies.Checked = o.SignatureOnReplies;
            foreach (var th in OfficeTheme.All) _theme.Items.Add(th);
            _theme.SelectedItem = ThemeManager.Current;

            LayoutPage(t1, new Control[]
            {
                Row("Alle", _poll, "Minuten nach neuen Elementen suchen (Senden/Empfangen)"),
                Row("Elemente nach", _markRead, "Sekunden im Lesebereich als gelesen markieren"),
                _block, _alert, _confirmDelete, _emptyOnExit
            });
            LayoutPage(t2, new Control[]
            {
                Row("Schriftart für neue Nachrichten:", _font, ""),
                Row("Schriftgrad (pt):", _size, ""),
                new Label { Text = "Signatur:", AutoSize = true, Margin = new Padding(3, 10, 3, 0) },
                _signature, _sigReplies
            });
            var account = new Button { Text = "E-Mail-Konto bearbeiten...", AutoSize = true };
            account.Click += (s, e) => { DialogResult = DialogResult.Retry; Close(); };
            LayoutPage(t3, new Control[] { Row("Farbschema:", _theme, ""), account });

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(4) };
            var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel };
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK };
            buttons.Controls.Add(cancel); buttons.Controls.Add(ok);
            AcceptButton = ok; CancelButton = cancel;
            Controls.Add(tabs);
            Controls.Add(buttons);
            ok.Click += (s, e) => Apply();
        }

        private static void LayoutPage(TabPage page, Control[] controls)
        {
            var f = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(10), AutoScroll = true };
            foreach (var c in controls) { c.Margin = new Padding(3, 4, 3, 4); f.Controls.Add(c); }
            page.Controls.Add(f);
        }

        private static FlowLayoutPanel Row(string before, Control c, string after)
        {
            var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            f.Controls.Add(new Label { Text = before, AutoSize = true, Margin = new Padding(0, 5, 4, 0) });
            f.Controls.Add(c);
            if (after.Length > 0) f.Controls.Add(new Label { Text = after, AutoSize = true, Margin = new Padding(4, 5, 0, 0) });
            return f;
        }

        private void Apply()
        {
            var o = _ctx.Options;
            o.PollMinutes = (int)_poll.Value;
            o.MarkReadSeconds = (int)_markRead.Value;
            o.BlockExternalImages = _block.Checked;
            o.ShowDesktopAlert = _alert.Checked;
            o.ConfirmDelete = _confirmDelete.Checked;
            o.EmptyDeletedOnExit = _emptyOnExit.Checked;
            o.ComposeFont = _font.Text;
            o.ComposeFontSizePt = (int)_size.Value;
            o.SignatureHtml = _signature.Text;
            o.SignatureOnReplies = _sigReplies.Checked;
            o.Save(_ctx.Store);
            var th = _theme.SelectedItem as OfficeTheme;
            if (th != null && th != ThemeManager.Current) ThemeManager.SetTheme(th);
        }
    }

    /// <summary>Extras → Abwesenheits-Assistent (Exchange 2010 OOF).</summary>
    public class OutOfOfficeDialog : OfficeForm
    {
        private readonly MailContext _ctx;
        private readonly RadioButton _off = new RadioButton { Text = "Keine automatischen Antworten senden", AutoSize = true };
        private readonly RadioButton _on = new RadioButton { Text = "Automatische Antworten senden", AutoSize = true };
        private readonly CheckBox _scheduled = new CheckBox { Text = "Nur in diesem Zeitraum senden:", AutoSize = true };
        private readonly DateTimePicker _from = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy HH:mm", Width = 140 };
        private readonly DateTimePicker _to = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy HH:mm", Width = 140 };
        private readonly TextBox _internal = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, AcceptsReturn = true };
        private readonly TextBox _external = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, AcceptsReturn = true };
        private readonly ComboBox _audience = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
        private OofSettings _settings;

        public OutOfOfficeDialog(MailContext ctx)
        {
            _ctx = ctx;
            Text = "Abwesenheits-Assistent";
            Icon = IconFactory.GetIcon("outofoffice");
            ClientSize = new Size(560, 470);
            MinimumSize = new Size(500, 420);
            ShowInTaskbar = false;

            var top = new Panel { Dock = DockStyle.Top, Height = 104 };
            _off.Location = new Point(12, 10); _on.Location = new Point(12, 34);
            _scheduled.Location = new Point(32, 58);
            top.Controls.AddRange(new Control[] { _off, _on, _scheduled });
            top.Controls.Add(new Label { Text = "Von:", Location = new Point(52, 82), AutoSize = true });
            _from.Location = new Point(84, 78); top.Controls.Add(_from);
            top.Controls.Add(new Label { Text = "Bis:", Location = new Point(240, 82), AutoSize = true });
            _to.Location = new Point(268, 78); top.Controls.Add(_to);

            var tabs = new TabControl { Dock = DockStyle.Fill };
            var ti = new TabPage("Innerhalb meiner Organisation");
            var te = new TabPage("Außerhalb meiner Organisation");
            ti.Controls.Add(_internal);
            var extTop = new Panel { Dock = DockStyle.Top, Height = 30 };
            extTop.Controls.Add(new Label { Text = "Senden an:", Location = new Point(4, 8), AutoSize = true });
            _audience.Location = new Point(76, 4);
            _audience.Items.AddRange(new object[] { "Niemanden außerhalb", "Nur meine Kontakte", "Alle externen Absender" });
            extTop.Controls.Add(_audience);
            te.Controls.Add(_external);
            te.Controls.Add(extTop);
            tabs.TabPages.Add(ti); tabs.TabPages.Add(te);
            var tabsHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 0, 8, 0) };
            tabsHost.Controls.Add(tabs);

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(4) };
            var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel };
            var ok = new Button { Text = "OK" };
            buttons.Controls.Add(cancel); buttons.Controls.Add(ok);
            AcceptButton = ok; CancelButton = cancel;
            Controls.Add(tabsHost); Controls.Add(buttons); Controls.Add(top);

            _on.CheckedChanged += (s, e) => UpdateEnabled();
            _scheduled.CheckedChanged += (s, e) => UpdateEnabled();
            ok.Click += (s, e) => Save();
            Shown += (s, e) => LoadSettings();
            Enabled = false;
        }

        private void UpdateEnabled()
        {
            _scheduled.Enabled = _on.Checked;
            _from.Enabled = _to.Enabled = _on.Checked && _scheduled.Checked;
            _internal.Enabled = _external.Enabled = _audience.Enabled = _on.Checked;
        }

        private static string Text2(OofReply r)
        {
            if (r == null || r.Message == null) return "";
            return Util.HtmlUtil.HtmlToText(r.Message);
        }

        private async void LoadSettings()
        {
            try
            {
                _settings = await Ui.RunAsync(this, () => _ctx.Client.GetOof());
                _on.Checked = _settings.State != OofState.Disabled;
                _off.Checked = !_on.Checked;
                _scheduled.Checked = _settings.State == OofState.Scheduled;
                if (_settings.Duration != null)
                {
                    _from.Value = _settings.Duration.StartTime.ToLocalTime();
                    _to.Value = _settings.Duration.EndTime.ToLocalTime();
                }
                else { _from.Value = DateTime.Today.AddHours(DateTime.Now.Hour); _to.Value = _from.Value.AddDays(1); }
                _internal.Text = Text2(_settings.InternalReply);
                _external.Text = Text2(_settings.ExternalReply);
                _audience.SelectedIndex = (int)_settings.ExternalAudience;
                Enabled = true;
                UpdateEnabled();
            }
            catch (Exception ex)
            {
                Ui.Error(this, "Die Abwesenheitseinstellungen konnten nicht abgerufen werden.", ex);
                Close();
            }
        }

        private async void Save()
        {
            if (_settings == null) return;
            _settings.State = !_on.Checked ? OofState.Disabled : _scheduled.Checked ? OofState.Scheduled : OofState.Enabled;
            if (_scheduled.Checked)
            {
                if (_to.Value <= _from.Value) { Ui.Error(this, "Das Ende muss nach dem Beginn liegen."); return; }
                _settings.Duration = new TimeWindow(_from.Value.ToUniversalTime(), _to.Value.ToUniversalTime());
            }
            _settings.InternalReply = new OofReply(Util.HtmlUtil.TextToHtml(_internal.Text));
            _settings.ExternalReply = new OofReply(Util.HtmlUtil.TextToHtml(_external.Text));
            _settings.ExternalAudience = (OofExternalAudience)Math.Max(0, _audience.SelectedIndex);
            try
            {
                await Ui.RunAsync(this, () => _ctx.Client.SetOof(_settings));
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { Ui.Error(this, "Die Abwesenheitseinstellungen konnten nicht gespeichert werden.", ex); }
        }
    }

    /// <summary>Erinnerungsfenster für Termine.</summary>
    public class ReminderForm : OfficeForm
    {
        private readonly ListView _list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false };
        private readonly ComboBox _snooze = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
        private readonly Label _title = new Label { Dock = DockStyle.Top, Height = 44, Font = new Font("Tahoma", 10f, FontStyle.Bold), Padding = new Padding(44, 6, 4, 4) };
        private static readonly int[] SnoozeMinutes = { 5, 10, 15, 30, 60, 120, 240, 1440 };

        public event EventHandler<ReminderEventArgs> Dismissed;
        public event EventHandler<ReminderEventArgs> Snoozed;
        public event EventHandler<ReminderEventArgs> OpenRequested;

        public ReminderForm()
        {
            Text = "Erinnerung";
            Icon = IconFactory.GetIcon("outofoffice");
            ClientSize = new Size(460, 300);
            TopMost = true;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            _title.Image = IconFactory.Get("appointment", 32);
            _title.ImageAlign = ContentAlignment.MiddleLeft;
            _list.Columns.Add("Betreff", 260);
            _list.Columns.Add("Fällig in", 140);
            _list.DoubleClick += (s, e) => Raise(OpenRequested);
            _snooze.Items.AddRange(new object[] { "5 Minuten", "10 Minuten", "15 Minuten", "30 Minuten", "1 Stunde", "2 Stunden", "4 Stunden", "1 Tag" });
            _snooze.SelectedIndex = 0;

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 74 };
            var dismissAll = new Button { Text = "Alle schließen", Location = new Point(8, 8), Width = 100 };
            var open = new Button { Text = "Element öffnen", Location = new Point(240, 8), Width = 100 };
            var dismiss = new Button { Text = "Schließen", Location = new Point(348, 8), Width = 100 };
            bottom.Controls.Add(new Label { Text = "Klicken Sie auf \"Erneut erinnern\", um in folgendem Zeitraum erneut erinnert zu werden:", Location = new Point(8, 36), AutoSize = true, MaximumSize = new Size(440, 0) });
            _snooze.Location = new Point(8, 50); _snooze.Top = 48;
            var snooze = new Button { Text = "Erneut erinnern", Location = new Point(348, 46), Width = 100 };
            bottom.Controls.AddRange(new Control[] { dismissAll, open, dismiss, _snooze, snooze });
            Controls.Add(_list); Controls.Add(bottom); Controls.Add(_title);

            dismissAll.Click += (s, e) => { foreach (ListViewItem i in _list.Items.Cast<ListViewItem>().ToList()) Fire(Dismissed, i); };
            dismiss.Click += (s, e) => Raise(Dismissed);
            snooze.Click += (s, e) => Raise(Snoozed);
            open.Click += (s, e) => Raise(OpenRequested);
            ClientSize = new Size(460, 330);
            bottom.Height = 80;
        }

        public int SnoozeMinutesSelected { get { return SnoozeMinutes[Math.Max(0, _snooze.SelectedIndex)]; } }

        public void SetReminders(IList<CalItem> items)
        {
            var sel = _list.SelectedItems.Count > 0 ? ((CalItem)_list.SelectedItems[0].Tag).Raw.Id.UniqueId : null;
            _list.Items.Clear();
            foreach (var it in items.OrderBy(i => i.Start))
            {
                var due = it.Start - DateTime.Now;
                string dueText = due.TotalMinutes < 0 ? "Überfällig" : due.TotalMinutes < 60 ? Math.Ceiling(due.TotalMinutes) + " Minuten" : due.TotalHours < 24 ? Math.Round(due.TotalHours) + " Stunden" : Math.Round(due.TotalDays) + " Tage";
                var lvi = new ListViewItem(new[] { it.Subject, dueText }) { Tag = it };
                if (sel != null && it.Raw.Id.UniqueId == sel) lvi.Selected = true;
                _list.Items.Add(lvi);
            }
            if (_list.SelectedItems.Count == 0 && _list.Items.Count > 0) _list.Items[0].Selected = true;
            var first = _list.SelectedItems.Count > 0 ? (CalItem)_list.SelectedItems[0].Tag : null;
            _title.Text = first == null ? "" : first.Subject + Environment.NewLine + "Beginn: " + first.Start.ToString("dddd, d. MMMM yyyy HH:mm");
            if (_list.Items.Count == 0) Hide();
        }

        private void Raise(EventHandler<ReminderEventArgs> h)
        {
            if (_list.SelectedItems.Count == 0) return;
            Fire(h, _list.SelectedItems[0]);
        }

        private void Fire(EventHandler<ReminderEventArgs> h, ListViewItem item)
        {
            if (h != null) h(this, new ReminderEventArgs((CalItem)item.Tag, SnoozeMinutesSelected));
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }
    }

    public class ReminderEventArgs : EventArgs
    {
        public ReminderEventArgs(CalItem item, int snooze) { Item = item; SnoozeMinutes = snooze; }
        public CalItem Item { get; private set; }
        public int SnoozeMinutes { get; private set; }
    }
}
