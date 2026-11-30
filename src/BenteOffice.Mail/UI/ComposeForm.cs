using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Common.Controls;
using BenteOffice.Common.Icons;
using BenteOffice.Common.Theming;
using BenteOffice.Mail.Util;
using Microsoft.Exchange.WebServices.Data;

namespace BenteOffice.Mail.UI
{
    public enum ComposeMode { New, Reply, ReplyAll, Forward, OpenDraft }

    /// <summary>Fenster zum Verfassen einer Nachricht (Neu, Antworten, Allen antworten, Weiterleiten, Entwurf).</summary>
    public class ComposeForm : OfficeForm
    {
        private readonly MailContext _ctx;
        private readonly ComposeMode _mode;
        private readonly ItemId _sourceId;

        private readonly RecipientBox _to, _cc, _bcc;
        private readonly TextBox _subject = new TextBox();
        private readonly Label _bccLabel;
        private readonly Button _bccButton;
        private readonly TableLayoutPanel _fields;
        private readonly FlowLayoutPanel _attachPanel;
        private readonly HtmlEditor _editor = new HtmlEditor { Dock = DockStyle.Fill };
        private readonly ToolStripButton _highImportance, _lowImportance;
        private readonly ToolStripStatusLabel _status = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

        private EmailMessage _draft;
        private bool _temporaryDraft;
        private string _originalHead = "";
        private bool _dirty;
        private bool _sending;
        private bool _closed;
        private bool _readReceipt, _deliveryReceipt;
        private readonly List<Attachment> _existingAttachments = new List<Attachment>();
        private readonly List<Attachment> _removedAttachments = new List<Attachment>();
        private readonly List<string> _newFiles = new List<string>();

        public ComposeForm(MailContext ctx, ComposeMode mode, ItemId sourceId, string to = null, string subject = null, string bodyText = null)
        {
            _ctx = ctx;
            _mode = mode;
            _sourceId = sourceId;
            Icon = IconFactory.GetIcon("newmail");
            StartPosition = FormStartPosition.WindowsDefaultLocation;
            Size = new Size(820, 640);
            Text = "Unbenannt - Nachricht";

            _to = new RecipientBox(ctx.Nicknames) { Dock = DockStyle.Fill };
            _cc = new RecipientBox(ctx.Nicknames) { Dock = DockStyle.Fill };
            _bcc = new RecipientBox(ctx.Nicknames) { Dock = DockStyle.Fill };
            _subject.Dock = DockStyle.Fill;
            _editor.SetDefaultFont(ctx.Options.ComposeFont, ctx.Options.ComposeFontSizePt);

            // ---------------- Menü ----------------
            var menu = new MenuStrip();
            menu.Items.Add(MenuOf("&Datei",
                Item("&Senden", "send", Keys.Alt | Keys.S, (s, e) => Send()),
                Item("&Speichern", "save", Keys.Control | Keys.S, (s, e) => SaveDraft(true)),
                Sep(),
                Item("Datei &anfügen...", "attachment", Keys.None, (s, e) => AttachFiles()),
                Sep(),
                Item("S&chließen", "close", Keys.None, (s, e) => Close())));
            menu.Items.Add(MenuOf("&Bearbeiten",
                Item("&Rückgängig", "undo", Keys.Control | Keys.Z, (s, e) => _editor.Exec("Undo")),
                Item("&Wiederholen", "redo", Keys.Control | Keys.Y, (s, e) => _editor.Exec("Redo")),
                Sep(),
                Item("&Ausschneiden", "cut", Keys.None, (s, e) => EditCommand("Cut")),
                Item("&Kopieren", "copy", Keys.None, (s, e) => EditCommand("Copy")),
                Item("E&infügen", "paste", Keys.None, (s, e) => EditCommand("Paste")),
                Sep(),
                Item("Alles &markieren", null, Keys.None, (s, e) => EditCommand("SelectAll"))));
            var showBcc = Item("&Bcc-Feld", null, Keys.None, null);
            showBcc.CheckOnClick = true;
            var showFormat = Item("&Format-Symbolleiste", null, Keys.None, null);
            showFormat.CheckOnClick = true;
            showFormat.Checked = true;
            showFormat.CheckedChanged += (s, e) => _editor.FormatToolStrip.Visible = showFormat.Checked;
            menu.Items.Add(MenuOf("&Ansicht", showBcc, showFormat));
            menu.Items.Add(MenuOf("&Einfügen",
                Item("&Datei...", "attachment", Keys.None, (s, e) => AttachFiles()),
                Item("&Signatur", null, Keys.None, (s, e) => _editor.InsertHtml(SignatureHtml(false))),
                Item("&Hyperlink...", "link", Keys.Control | Keys.K | Keys.Shift, (s, e) => _editor.Exec("CreateLink")),
                Item("Datum und &Uhrzeit", "date", Keys.None, (s, e) => _editor.InsertHtml(HtmlUtil.Encode(DateTime.Now.ToString("dddd, d. MMMM yyyy HH:mm"))))));
            menu.Items.Add(MenuOf("E&xtras",
                Item("&Namen überprüfen", "user", Keys.Control | Keys.K, (s, e) => CheckNames()),
                Item("&Adressbuch...", "addressbook", Keys.Control | Keys.Shift | Keys.B, (s, e) => OpenAddressBook()),
                Sep(),
                Item("&Optionen...", "options", Keys.None, (s, e) => ShowOptions()),
                ThemeManager.CreateThemeMenu()));
            menu.Items.Add(MenuOf("&?", Item("&Info", "help", Keys.None, (s, e) => new AboutDialog("Bente Mail", "app_mail", "E-Mail und Kalender für Microsoft Exchange 2010.").ShowDialog(this))));

            // ---------------- Symbolleiste ----------------
            var send = Button("Senden", "send", (s, e) => Send(), true);
            _highImportance = Button("Wichtigkeit: Hoch", "priorityhigh", null);
            _highImportance.CheckOnClick = true;
            _lowImportance = Button("Wichtigkeit: Niedrig", "prioritylow", null);
            _lowImportance.CheckOnClick = true;
            _highImportance.CheckedChanged += (s, e) => { if (_highImportance.Checked) _lowImportance.Checked = false; _dirty = true; };
            _lowImportance.CheckedChanged += (s, e) => { if (_lowImportance.Checked) _highImportance.Checked = false; _dirty = true; };
            var tools = CreateToolStrip(
                send, new ToolStripSeparator(),
                Button("Speichern", "save", (s, e) => SaveDraft(true)),
                Button("Datei einfügen", "attachment", (s, e) => AttachFiles()),
                Button("Namen überprüfen", "user", (s, e) => CheckNames()),
                Button("Adressbuch", "addressbook", (s, e) => OpenAddressBook()),
                new ToolStripSeparator(),
                _highImportance, _lowImportance, new ToolStripSeparator(),
                Button("Optionen...", "options", (s, e) => ShowOptions(), true));

            // ---------------- Kopffelder ----------------
            _fields = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true, Padding = new Padding(4, 4, 6, 2), BackColor = SystemColors.Control };
            _fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78));
            _fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            AddField("An...", _to, () => OpenAddressBook());
            AddField("Cc...", _cc, () => OpenAddressBook());
            _bccButton = AddField("Bcc...", _bcc, () => OpenAddressBook());
            _bccLabel = new Label();
            AddLabelField("Betreff:", _subject);
            SetBccVisible(false);
            showBcc.CheckedChanged += (s, e) => SetBccVisible(showBcc.Checked);

            _attachPanel = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, MaximumSize = new Size(4000, 70), AutoScroll = true, Padding = new Padding(82, 0, 6, 4), Visible = false, BackColor = SystemColors.Control };

            var statusStrip = new StatusStrip();
            statusStrip.Items.Add(_status);

            Controls.Add(_editor);
            Controls.Add(_attachPanel);
            Controls.Add(_fields);
            Controls.Add(tools);
            Controls.Add(menu);
            Controls.Add(statusStrip);
            MainMenuStrip = menu;

            // Dateien per Drag & Drop anfügen
            AllowDrop = true;
            DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += (s, e) =>
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null) AddFiles(files);
            };

            EventHandler dirty = (s, e) => _dirty = true;
            _to.TextChanged += dirty; _cc.TextChanged += dirty; _bcc.TextChanged += dirty;
            _subject.TextChanged += (s, e) => { _dirty = true; Text = (_subject.Text.Length == 0 ? "Unbenannt" : _subject.Text) + " - Nachricht"; };
            _editor.ContentChanged += dirty;

            if (mode == ComposeMode.New)
            {
                _to.Text = to ?? "";
                _subject.Text = subject ?? "";
                var body = string.IsNullOrEmpty(bodyText) ? "<div><br></div>" : "<div>" + HtmlUtil.TextToHtml(bodyText) + "</div>";
                _editor.BodyHtml = body + SignatureHtml(false);
                _dirty = false;
            }
            else
            {
                _fields.Enabled = false;
                _status.Text = "Nachricht wird vorbereitet ...";
            }
        }

        private Button AddField(string text, RecipientBox box, Action click)
        {
            var b = new Button { Text = text, Width = 70, Height = 22, Margin = new Padding(0, 1, 4, 1), FlatStyle = FlatStyle.System };
            b.Click += (s, e) => click();
            _fields.Controls.Add(b);
            _fields.Controls.Add(box);
            return b;
        }

        private void AddLabelField(string text, Control c)
        {
            _fields.Controls.Add(new Label { Text = text, AutoSize = false, Width = 70, Height = 22, TextAlign = ContentAlignment.MiddleLeft });
            _fields.Controls.Add(c);
        }

        private void SetBccVisible(bool visible)
        {
            _bccButton.Visible = visible;
            _bcc.Visible = visible;
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_mode == ComposeMode.New) { _to.Focus(); return; }
            try
            {
                var client = _ctx.Client;
                var mode = _mode;
                var sourceId = _sourceId;
                var draft = await Ui.RunAsync(this, () =>
                {
                    ItemId draftId = sourceId;
                    if (mode != ComposeMode.OpenDraft)
                    {
                        var orig = EmailMessage.Bind(client.Service, sourceId, PropertySet.IdOnly);
                        ResponseMessage resp = mode == ComposeMode.Forward ? orig.CreateForward() : orig.CreateReply(mode == ComposeMode.ReplyAll);
                        var saved = resp.Save(client.GetFolderId(WellKnownFolderName.Drafts));
                        draftId = saved.Id;
                    }
                    var props = new PropertySet(BasePropertySet.FirstClassProperties) { RequestedBodyType = BodyType.HTML };
                    return EmailMessage.Bind(client.Service, draftId, props);
                });
                if (_closed || IsDisposed)
                {
                    // Fenster wurde geschlossen, bevor der Entwurf fertig war
                    if (mode != ComposeMode.OpenDraft)
                    {
                        var id = draft.Id;
                        var _ = System.Threading.Tasks.Task.Run(() => { try { client.Delete(new[] { id }, true); } catch { } });
                    }
                    return;
                }
                _draft = draft;
                _temporaryDraft = _mode != ComposeMode.OpenDraft;
                _to.Text = Recipients.Format(draft.ToRecipients);
                _cc.Text = Recipients.Format(draft.CcRecipients);
                _bcc.Text = Recipients.Format(draft.BccRecipients);
                if (draft.BccRecipients.Count > 0) SetBccVisible(true);
                _subject.Text = draft.Subject ?? "";
                _highImportance.Checked = draft.Importance == Importance.High;
                _lowImportance.Checked = draft.Importance == Importance.Low;
                _readReceipt = SafeBool(() => draft.IsReadReceiptRequested);
                _deliveryReceipt = SafeBool(() => draft.IsDeliveryReceiptRequested);

                var html = draft.Body != null ? draft.Body.Text ?? "" : "";
                if (draft.Body != null && draft.Body.BodyType == BodyType.Text) html = HtmlUtil.TextToHtml(html);
                _originalHead = ExtractHeadStyles(html);
                var inner = HtmlUtil.Sanitize(HtmlUtil.ExtractBody(html));
                if (_mode == ComposeMode.OpenDraft) _editor.BodyHtml = inner;
                else _editor.BodyHtml = "<div><br></div>" + SignatureHtml(true) + inner;

                foreach (var a in draft.Attachments) _existingAttachments.Add(a);
                RefreshAttachments();
                _fields.Enabled = true;
                _status.Text = "";
                _dirty = _mode != ComposeMode.OpenDraft;
                if (_mode == ComposeMode.Forward) _to.Focus(); else _editor.FocusEditor();
            }
            catch (Exception ex)
            {
                Ui.Error(this, "Die Nachricht konnte nicht vorbereitet werden.", ex);
                _dirty = false;
                Close();
            }
        }

        private static bool SafeBool(Func<bool> f) { try { return f(); } catch { return false; } }

        private static string ExtractHeadStyles(string html)
        {
            var m = System.Text.RegularExpressions.Regex.Matches(html, @"<style\b[^>]*>.*?</style>", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Singleline);
            return string.Concat(m.Cast<System.Text.RegularExpressions.Match>().Select(x => x.Value));
        }

        private string SignatureHtml(bool reply)
        {
            var sig = _ctx.Options.SignatureHtml;
            if (string.IsNullOrWhiteSpace(sig) || (reply && !_ctx.Options.SignatureOnReplies)) return reply ? "<div><br></div>" : "";
            return "<div><br></div><div>" + HtmlUtil.TextToHtml(sig) + "</div><div><br></div>";
        }

        private void EditCommand(string cmd)
        {
            var tb = ActiveControl as TextBox;
            if (tb == null && _fields.ContainsFocus) tb = _fields.Controls.OfType<TextBox>().FirstOrDefault(t => t.Focused);
            if (tb != null)
            {
                switch (cmd)
                {
                    case "Cut": tb.Cut(); break;
                    case "Copy": tb.Copy(); break;
                    case "Paste": tb.Paste(); break;
                    case "SelectAll": tb.SelectAll(); break;
                }
                return;
            }
            _editor.Exec(cmd);
        }

        // ------------------------------------------------------------------
        // Anlagen
        // ------------------------------------------------------------------

        private void AttachFiles()
        {
            using (var dlg = new OpenFileDialog { Multiselect = true, Title = "Datei einfügen", Filter = "Alle Dateien (*.*)|*.*" })
                if (dlg.ShowDialog(this) == DialogResult.OK) AddFiles(dlg.FileNames);
        }

        private void AddFiles(IEnumerable<string> files)
        {
            foreach (var f in files)
            {
                if (Directory.Exists(f)) continue;
                var info = new FileInfo(f);
                if (info.Length > 20 * 1024 * 1024 &&
                    !Ui.Confirm(this, "Die Datei \"" + info.Name + "\" ist " + Ui.FormatSize(info.Length) + " groß. Exchange 2010 erlaubt standardmäßig nur ca. 10 MB pro Nachricht.\n\nTrotzdem anfügen?"))
                    continue;
                _newFiles.Add(f);
            }
            _dirty = true;
            RefreshAttachments();
        }

        private void RefreshAttachments()
        {
            _attachPanel.SuspendLayout();
            _attachPanel.Controls.Clear();
            foreach (var a in _existingAttachments)
            {
                var att = a;
                AddAttachmentLink(MessageRenderer.AttachmentLabel(a), a is ItemAttachment ? "mail" : "attachment", () =>
                {
                    _existingAttachments.Remove(att);
                    _removedAttachments.Add(att);
                });
            }
            foreach (var f in _newFiles)
            {
                var file = f;
                long size = 0;
                try { size = new FileInfo(f).Length; } catch { }
                AddAttachmentLink(Path.GetFileName(f) + " (" + Ui.FormatSize(size) + ")", "attachment", () => _newFiles.Remove(file));
            }
            _attachPanel.Visible = _attachPanel.Controls.Count > 0;
            _attachPanel.ResumeLayout();
        }

        private void AddAttachmentLink(string text, string icon, Action remove)
        {
            var lbl = new Label { Text = text, AutoSize = true, Image = IconFactory.Get(icon), ImageAlign = ContentAlignment.MiddleLeft, Padding = new Padding(18, 2, 6, 2), BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White, Margin = new Padding(2) };
            var menu = new ContextMenuStrip();
            menu.Items.Add("Entfernen", IconFactory.Get("delete"), (s, e) => { remove(); _dirty = true; RefreshAttachments(); });
            lbl.ContextMenuStrip = menu;
            _attachPanel.Controls.Add(lbl);
        }

        // ------------------------------------------------------------------
        // Adressen
        // ------------------------------------------------------------------

        private void OpenAddressBook()
        {
            using (var dlg = new AddressBookDialog(_ctx, _to.Text, _cc.Text, _bcc.Text))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _to.Text = dlg.ToText;
                _cc.Text = dlg.CcText;
                _bcc.Text = dlg.BccText;
                if (_bcc.Text.Trim().Length > 0) SetBccVisible(true);
            }
        }

        private bool CheckNames()
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                foreach (var box in new[] { _to, _cc, _bcc })
                {
                    if (box.Text.Trim().Length == 0) continue;
                    var resolved = Recipients.Resolve(this, _ctx.Client, box.Text);
                    if (resolved == null) { box.Focus(); return false; }
                    box.Text = Recipients.Format(resolved);
                }
                return true;
            }
            finally { Cursor = Cursors.Default; }
        }

        private void ShowOptions()
        {
            using (var f = new OfficeForm { Text = "Nachrichtenoptionen", ClientSize = new Size(360, 150), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false })
            {
                var read = new CheckBox { Text = "Das Lesen dieser Nachricht bestätigen", Checked = _readReceipt, Location = new Point(16, 16), AutoSize = true };
                var deliv = new CheckBox { Text = "Die Übermittlung dieser Nachricht bestätigen", Checked = _deliveryReceipt, Location = new Point(16, 44), AutoSize = true };
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(180, 110) };
                var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, Location = new Point(264, 110) };
                f.Controls.AddRange(new Control[] { read, deliv, ok, cancel });
                f.AcceptButton = ok; f.CancelButton = cancel;
                if (f.ShowDialog(this) == DialogResult.OK)
                {
                    _readReceipt = read.Checked;
                    _deliveryReceipt = deliv.Checked;
                    _dirty = true;
                }
            }
        }

        // ------------------------------------------------------------------
        // Senden / Speichern
        // ------------------------------------------------------------------

        /// <summary>
        /// Überträgt den Inhalt in den Entwurf auf dem Server (legt ihn bei Bedarf an) und lädt neue Anlagen hoch.
        /// Läuft im Hintergrund; nach Erfolg sind keine Anlagen mehr ausstehend, ein erneuter Versuch dupliziert nichts.
        /// </summary>
        private EmailMessage PersistDraft(List<EmailAddress> to, List<EmailAddress> cc, List<EmailAddress> bcc, string html)
        {
            var msg = _draft ?? new EmailMessage(_ctx.Client.Service);
            msg.Subject = _subject.Text;
            msg.Body = new MessageBody(BodyType.HTML, html);
            msg.ToRecipients.Clear(); msg.ToRecipients.AddRange(to);
            msg.CcRecipients.Clear(); msg.CcRecipients.AddRange(cc);
            msg.BccRecipients.Clear(); msg.BccRecipients.AddRange(bcc);
            msg.Importance = _highImportance.Checked ? Importance.High : _lowImportance.Checked ? Importance.Low : Importance.Normal;
            msg.IsReadReceiptRequested = _readReceipt;
            msg.IsDeliveryReceiptRequested = _deliveryReceipt;
            if (msg.IsNew)
            {
                msg.Save(_ctx.Client.GetFolderId(WellKnownFolderName.Drafts));
                _draft = msg;
            }
            foreach (var a in _removedAttachments) msg.Attachments.Remove(a);
            var files = _newFiles.ToList();
            foreach (var f in files) msg.Attachments.AddFileAttachment(Path.GetFileName(f), File.ReadAllBytes(f));
            msg.Update(ConflictResolutionMode.AlwaysOverwrite);
            _removedAttachments.Clear();
            foreach (var f in files) _newFiles.Remove(f);
            return msg;
        }

        private void SyncAttachmentsFromDraft()
        {
            _existingAttachments.Clear();
            if (_draft != null) _existingAttachments.AddRange(_draft.Attachments);
            RefreshAttachments();
        }

        private string BuildHtml()
        {
            return "<html><head><meta http-equiv=\"Content-Type\" content=\"text/html; charset=utf-8\">" + _originalHead +
                   "<style>body{font-family:'" + _ctx.Options.ComposeFont + "',sans-serif;font-size:" + _ctx.Options.ComposeFontSizePt + "pt;} p{margin:0;}</style></head><body>" +
                   _editor.BodyHtml + "</body></html>";
        }

        private async void Send()
        {
            if (_sending) return;
            if (!CheckNames()) return;
            var to = Recipients.Parse(_to.Text);
            var cc = Recipients.Parse(_cc.Text);
            var bcc = Recipients.Parse(_bcc.Text);
            if (to.Count + cc.Count + bcc.Count == 0)
            {
                Ui.Error(this, "Es muss mindestens ein Name im Feld \"An\", \"Cc\" oder \"Bcc\" angegeben werden.");
                return;
            }
            if (_subject.Text.Trim().Length == 0 && !Ui.Confirm(this, "Diese Nachricht hat keinen Betreff. Trotzdem senden?")) return;

            _sending = true;
            UseWaitCursor = true;
            _status.Text = "Nachricht wird gesendet ...";
            var html = BuildHtml();
            bool wasNew = _draft == null;
            bool sent = false;
            try
            {
                await System.Threading.Tasks.Task.Run(() =>
                {
                    var msg = PersistDraft(to, cc, bcc, html);
                    msg.SendAndSaveCopy(_ctx.Client.GetFolderId(WellKnownFolderName.SentItems));
                });
                sent = true;
                foreach (var a in to.Concat(cc).Concat(bcc)) _ctx.Nicknames.Add(a);
                _ctx.Nicknames.Save();
                _dirty = false;
                _temporaryDraft = false;
                _ctx.RaiseFolderChanged(WellKnownFolderName.SentItems);
                _ctx.RaiseFolderChanged(WellKnownFolderName.Drafts);
            }
            catch (Exception ex)
            {
                _status.Text = "";
                // Ein beim Senden angelegter Entwurf wird beim Verwerfen wieder gelöscht
                if (wasNew && _draft != null) _temporaryDraft = true;
                SyncAttachmentsFromDraft();
                Ui.Error(this, "Die Nachricht konnte nicht gesendet werden.", ex);
            }
            finally
            {
                _sending = false;
                if (!IsDisposed) UseWaitCursor = false;
            }
            if (sent) Close();
        }

        private bool SaveDraft(bool showStatus)
        {
            var to = Recipients.Parse(_to.Text).Where(a => !string.IsNullOrEmpty(a.Address)).ToList();
            var cc = Recipients.Parse(_cc.Text).Where(a => !string.IsNullOrEmpty(a.Address)).ToList();
            var bcc = Recipients.Parse(_bcc.Text).Where(a => !string.IsNullOrEmpty(a.Address)).ToList();
            var html = BuildHtml();
            Cursor = Cursors.WaitCursor;
            try
            {
                PersistDraft(to, cc, bcc, html);
                _temporaryDraft = false;
                SyncAttachmentsFromDraft();
                _dirty = false;
                if (showStatus) _status.Text = "Gespeichert um " + DateTime.Now.ToString("HH:mm") + " (Ordner Entwürfe)";
                _ctx.RaiseFolderChanged(WellKnownFolderName.Drafts);
                return true;
            }
            catch (Exception ex)
            {
                SyncAttachmentsFromDraft();
                Ui.Error(this, "Der Entwurf konnte nicht gespeichert werden.", ex);
                return false;
            }
            finally { Cursor = Cursors.Default; }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel || _sending) { if (_sending) e.Cancel = true; return; }
            _closed = true;
            if (_dirty)
            {
                var r = Ui.YesNoCancel(this, "Möchten Sie die Änderungen speichern?");
                if (r == DialogResult.Cancel) { e.Cancel = true; _closed = false; return; }
                if (r == DialogResult.Yes)
                {
                    if (!SaveDraft(false)) { e.Cancel = true; _closed = false; }
                    return;
                }
            }
            if (_temporaryDraft && _draft != null && _draft.Id != null)
            {
                // automatisch angelegten Antwort-Entwurf wieder entfernen
                var id = _draft.Id;
                var client = _ctx.Client;
                System.Threading.Tasks.Task.Run(() =>
                {
                    try { client.Delete(new[] { id }, true); } catch { }
                });
            }
        }
    }
}
