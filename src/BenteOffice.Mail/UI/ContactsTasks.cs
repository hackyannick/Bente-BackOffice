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
using EwsTask = Microsoft.Exchange.WebServices.Data.Task;

namespace BenteOffice.Mail.UI
{
    // =====================================================================
    // Kontakte
    // =====================================================================

    public class ContactsModule : IModuleView
    {
        private readonly MailContext _ctx;
        private readonly Panel _nav = new Panel { BackColor = SystemColors.Window };
        private readonly FolderTreeView _folders;
        private readonly Panel _view = new Panel();
        private readonly PaneHeader _header = new PaneHeader { Text = "Kontakte" };
        private readonly ListView _list = new ListView { Dock = DockStyle.Fill, View = System.Windows.Forms.View.Details, FullRowSelect = true, HideSelection = false, BorderStyle = BorderStyle.None };
        private readonly FlowLayoutPanel _letters = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 30, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        private readonly ToolStrip _tools;
        private readonly TextBox _filter = new TextBox();
        private List<Contact> _contacts = new List<Contact>();
        private MailFolderInfo _folder;
        private bool _loading;
        private bool _loaded;

        public event EventHandler StatusChanged;

        public ContactsModule(MailContext ctx)
        {
            _ctx = ctx;
            _folders = new FolderTreeView(f => f.Kind == FolderKind.Contacts) { Dock = DockStyle.Fill };
            _folders.AfterSelect += (s, e) =>
            {
                if (_folders.IsLoading) return;
                var f = _folders.SelectedFolder;
                if (f != null && !f.IsRoot && f.Kind == FolderKind.Contacts) { _folder = f; _header.Text = FolderTreeView.GermanName(f); Load(); }
            };
            var viewGroup = new Label { Text = "Aktuelle Ansicht", Dock = DockStyle.Top, Height = 22, Font = new Font("Tahoma", 8.25f, FontStyle.Bold), TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(4, 0, 0, 2) };
            var views = new Panel { Dock = DockStyle.Top, Height = 52, Padding = new Padding(8, 2, 0, 0) };
            var cards = new RadioButton { Text = "Adresskarten", Location = new Point(10, 4), AutoSize = true };
            var phone = new RadioButton { Text = "Telefonliste", Location = new Point(10, 26), AutoSize = true, Checked = true };
            cards.CheckedChanged += (s, e) => { _list.View = cards.Checked ? System.Windows.Forms.View.Tile : System.Windows.Forms.View.Details; };
            views.Controls.Add(cards); views.Controls.Add(phone);
            _nav.Controls.Add(_folders);
            _nav.Controls.Add(new Label { Text = "Meine Kontakte", Dock = DockStyle.Top, Height = 22, Font = new Font("Tahoma", 8.25f, FontStyle.Bold), TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(4, 0, 0, 2) });
            _nav.Controls.Add(views);
            _nav.Controls.Add(viewGroup);

            _list.Columns.Add("Name", 200);
            _list.Columns.Add("Firma", 150);
            _list.Columns.Add("E-Mail", 200);
            _list.Columns.Add("Telefon geschäftlich", 130);
            _list.Columns.Add("Mobiltelefon", 120);
            _list.Columns.Add("Telefon privat", 120);
            _list.SmallImageList = new ImageList { ColorDepth = ColorDepth.Depth32Bit };
            _list.SmallImageList.Images.Add("c", IconFactory.Get("contact"));
            _list.LargeImageList = new ImageList { ColorDepth = ColorDepth.Depth32Bit, ImageSize = new Size(32, 32) };
            _list.LargeImageList.Images.Add("c", IconFactory.Get("contact", 32));
            _list.TileSize = new Size(260, 60);
            _list.DoubleClick += (s, e) => OpenSelected();
            _list.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) DeleteSelected(); else if (e.KeyCode == Keys.Enter) OpenSelected(); };
            _list.ColumnClick += (s, e) => Sort(e.Column);
            var menu = new ContextMenuStrip();
            menu.Items.Add(OfficeForm.Item("Ö&ffnen", "open", Keys.None, (s, e) => OpenSelected()));
            menu.Items.Add(OfficeForm.Item("Neue &Nachricht an Kontakt", "newmail", Keys.None, (s, e) => MailToSelected()));
            menu.Items.Add(OfficeForm.Item("Neue &Besprechungsanfrage an Kontakt", "meeting", Keys.None, (s, e) => MeetingWithSelected()));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(OfficeForm.Item("&Löschen", "delete", Keys.None, (s, e) => DeleteSelected()));
            _list.ContextMenuStrip = menu;

            foreach (var l in new[] { "123", "ab", "cd", "ef", "gh", "ij", "kl", "m", "no", "pq", "r", "s", "t", "uv", "wx", "yz" })
            {
                var letters = l;
                var b = new Button { Text = l, Width = 26, Height = 20, FlatStyle = FlatStyle.Flat, Margin = new Padding(0, 0, 0, 1), Font = new Font("Tahoma", 7f) };
                b.FlatAppearance.BorderSize = 0;
                b.Click += (s, e) => JumpTo(letters);
                _letters.Controls.Add(b);
            }

            var filterBar = new GradientPanel { Dock = DockStyle.Top, Height = 28, Style = GradientPanel.GradientStyle.Toolbar };
            filterBar.Controls.Add(new Label { Text = "Suchen:", Location = new Point(6, 7), AutoSize = true, BackColor = Color.Transparent });
            _filter.Location = new Point(58, 3);
            _filter.Width = 220;
            _filter.TextChanged += (s, e) => Fill();
            filterBar.Controls.Add(_filter);

            _view.Controls.Add(_list);
            _view.Controls.Add(_letters);
            _view.Controls.Add(filterBar);
            _view.Controls.Add(_header);

            _tools = OfficeForm.CreateToolStrip(
                OfficeForm.Button("Neuer Kontakt", "contact", (s, e) => NewItem(), true),
                new ToolStripSeparator(),
                OfficeForm.Button("Neue Nachricht an Kontakt", "newmail", (s, e) => MailToSelected(), true),
                OfficeForm.Button("Besprechungsanfrage", "meeting", (s, e) => MeetingWithSelected()),
                new ToolStripSeparator(),
                OfficeForm.Button("Aktualisieren", "refresh", (s, e) => Load()));
        }

        public string Title { get { return "Kontakte"; } }
        public string IconName { get { return "contacts"; } }
        public Control NavigationContent { get { return _nav; } }
        public ToolStrip ModuleToolStrip { get { return _tools; } }
        public Control View { get { return _view; } }
        public string StatusText { get { return _loading ? "Kontakte werden geladen ..." : _list.Items.Count + " Elemente"; } }

        public void SetFolderTree(MailFolderInfo root)
        {
            _folders.LoadTree(root, _folder != null ? _folder.UniqueId : null);
            _folders.ExpandAll();
        }

        public void Activate()
        {
            if (!_loaded) Load();
            _list.Focus();
        }

        public void RefreshData() { Load(); }

        private FolderId FolderId() { return _folder != null ? _folder.Id : _ctx.Client.GetFolderId(WellKnownFolderName.Contacts); }

        private async void Load()
        {
            if (_ctx.Client == null) return;
            _loading = true;
            Raise();
            var client = _ctx.Client;
            var folder = FolderId();
            try
            {
                _contacts = await System.Threading.Tasks.Task.Run(() => client.FindContacts(folder));
                _loaded = true;
                Fill();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Die Kontakte konnten nicht geladen werden.", ex); }
            finally { _loading = false; Raise(); }
        }

        private void Raise()
        {
            var h = StatusChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private static string Get(Func<string> f) { try { return f() ?? ""; } catch { return ""; } }

        public static string Email(Contact c, EmailAddressKey key = EmailAddressKey.EmailAddress1)
        {
            try
            {
                EmailAddress a;
                return c.EmailAddresses.TryGetValue(key, out a) && a != null ? a.Address ?? "" : "";
            }
            catch { return ""; }
        }

        public static string Phone(Contact c, PhoneNumberKey key)
        {
            try
            {
                string p;
                return c.PhoneNumbers.TryGetValue(key, out p) ? p ?? "" : "";
            }
            catch { return ""; }
        }

        private void Fill()
        {
            var q = _filter.Text.Trim();
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var c in _contacts)
            {
                var name = Get(() => c.FileAs);
                if (name.Length == 0) name = Get(() => c.DisplayName);
                var company = Get(() => c.CompanyName);
                var mail = Email(c);
                if (q.Length > 0 && (name + " " + company + " " + mail).IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                var item = new ListViewItem(new[] { name, company, mail, Phone(c, PhoneNumberKey.BusinessPhone), Phone(c, PhoneNumberKey.MobilePhone), Phone(c, PhoneNumberKey.HomePhone) })
                {
                    Tag = c,
                    ImageKey = "c"
                };
                _list.Items.Add(item);
            }
            _list.EndUpdate();
            Raise();
        }

        private int _sortColumn;
        private bool _sortDesc;

        private void Sort(int column)
        {
            _sortDesc = column == _sortColumn && !_sortDesc;
            _sortColumn = column;
            _list.ListViewItemSorter = new ListViewComparer(column, _sortDesc);
        }

        private void JumpTo(string letters)
        {
            foreach (ListViewItem it in _list.Items)
            {
                var first = it.Text.Length > 0 ? char.ToLowerInvariant(it.Text[0]) : ' ';
                bool match = letters == "123" ? char.IsDigit(first) : letters.IndexOf(first) >= 0 || (letters.Contains("a") && first == 'ä') || (letters.Contains("o") && first == 'ö') || (letters.Contains("u") && first == 'ü');
                if (match)
                {
                    _list.SelectedItems.Clear();
                    it.Selected = true;
                    it.Focused = true;
                    it.EnsureVisible();
                    _list.Focus();
                    return;
                }
            }
        }

        private IEnumerable<Contact> Selected() { return _list.SelectedItems.Cast<ListViewItem>().Select(i => (Contact)i.Tag); }

        public void NewItem()
        {
            using (var f = new ContactForm(_ctx, FolderId(), null))
                if (f.ShowDialog(_view.FindForm()) == DialogResult.OK) Load();
        }

        private async void OpenSelected()
        {
            var c = Selected().FirstOrDefault();
            if (c == null) return;
            var client = _ctx.Client;
            try
            {
                var full = await Ui.RunAsync(_view, () => Contact.Bind(client.Service, c.Id, new PropertySet(BasePropertySet.FirstClassProperties) { RequestedBodyType = BodyType.Text }));
                using (var f = new ContactForm(_ctx, FolderId(), full))
                    if (f.ShowDialog(_view.FindForm()) == DialogResult.OK) Load();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Der Kontakt konnte nicht geöffnet werden.", ex); }
        }

        public async void DeleteSelected()
        {
            var sel = Selected().ToList();
            if (sel.Count == 0) return;
            if (!Ui.Confirm(_view.FindForm(), sel.Count == 1 ? "Den Kontakt \"" + Get(() => sel[0].DisplayName) + "\" löschen?" : sel.Count + " Kontakte löschen?")) return;
            var client = _ctx.Client;
            try
            {
                await Ui.RunAsync(_view, () => client.Delete(sel.Select(c => c.Id), false));
                Load();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Der Kontakt konnte nicht gelöscht werden.", ex); }
        }

        private List<EmailAddress> SelectedAddresses()
        {
            return Selected().Select(c => new EmailAddress(Get(() => c.DisplayName), Email(c))).Where(a => a.Address.Length > 0).ToList();
        }

        private void MailToSelected()
        {
            var a = SelectedAddresses();
            if (a.Count == 0) { Ui.Info(_view.FindForm(), "Der ausgewählte Kontakt hat keine E-Mail-Adresse."); return; }
            new ComposeForm(_ctx, ComposeMode.New, null, Recipients.Format(a)).Show();
        }

        private void MeetingWithSelected()
        {
            var a = SelectedAddresses();
            var s = DateTime.Now.Date.AddHours(DateTime.Now.Hour + 1);
            var f = new AppointmentForm(_ctx, _ctx.Client.GetFolderId(WellKnownFolderName.Calendar), s, s.AddMinutes(30), false, true);
            f.Shown += (x, y) =>
            {
                var box = FindRecipientBox(f);
                if (box != null) box.Text = Recipients.Format(a);
            };
            f.Show();
        }

        private static RecipientBox FindRecipientBox(Control root)
        {
            foreach (Control c in root.Controls)
            {
                var r = c as RecipientBox ?? FindRecipientBox(c);
                if (r != null) return r;
            }
            return null;
        }

        public void Print()
        {
            ListPrinter.Print(_view.FindForm(), "Kontakte", _list);
        }
    }

    /// <summary>Kontaktformular (Registerkarten "Allgemein" und "Details").</summary>
    public class ContactForm : OfficeForm
    {
        private readonly MailContext _ctx;
        private readonly FolderId _folder;
        private readonly Contact _contact;
        private readonly Dictionary<string, TextBox> _f = new Dictionary<string, TextBox>();
        private readonly DateTimePicker _birthday = new DateTimePicker { ShowCheckBox = true, Checked = false, Width = 160, Format = DateTimePickerFormat.Short };
        private readonly TextBox _notes = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, AcceptsReturn = true };

        public ContactForm(MailContext ctx, FolderId folder, Contact contact)
        {
            _ctx = ctx;
            _folder = folder;
            _contact = contact;
            Icon = IconFactory.GetIcon("contact");
            Text = contact == null ? "Unbenannt - Kontakt" : (SafeStr(() => contact.DisplayName) + " - Kontakt");
            ClientSize = new Size(640, 520);
            MinimumSize = new Size(560, 460);
            ShowInTaskbar = true;

            var tools = CreateToolStrip(
                Button("Speichern und schließen", "save", (s, e) => SaveAndClose(), true),
                new ToolStripSeparator(),
                Button("Neue Nachricht an Kontakt", "newmail", (s, e) => MailTo(), true));

            var tabs = new TabControl { Dock = DockStyle.Fill };
            var general = new TabPage("Allgemein");
            var details = new TabPage("Details");
            tabs.TabPages.Add(general);
            tabs.TabPages.Add(details);

            var g = Grid(general);
            AddField(g, "GivenName", "Vorname:");
            AddField(g, "Surname", "Nachname:");
            AddField(g, "CompanyName", "Firma:");
            AddField(g, "JobTitle", "Position:");
            AddField(g, "FileAs", "Speichern unter:");
            AddField(g, "Email1", "E-Mail:");
            AddField(g, "Email2", "E-Mail 2:");
            AddField(g, "Homepage", "Webseite:");
            AddField(g, "BusinessPhone", "Geschäftlich:");
            AddField(g, "HomePhone", "Privat:");
            AddField(g, "MobilePhone", "Mobiltelefon:");
            AddField(g, "BusinessFax", "Fax geschäftlich:");
            AddField(g, "Street", "Straße (gesch.):");
            AddField(g, "PostalCode", "PLZ:");
            AddField(g, "City", "Ort:");
            AddField(g, "Country", "Land:");

            var d = Grid(details);
            AddField(d, "Department", "Abteilung:");
            AddField(d, "OfficeLocation", "Büro:");
            AddField(d, "Manager", "Vorgesetzte(r):");
            AddField(d, "AssistantName", "Assistent(in):");
            AddField(d, "NickName", "Spitzname:");
            AddField(d, "SpouseName", "Partner(in):");
            d.Controls.Add(new Label { Text = "Geburtstag:", AutoSize = true, Margin = new Padding(0, 6, 0, 0) });
            d.Controls.Add(_birthday);
            d.Controls.Add(new Label { Text = "Notizen:", AutoSize = true, Margin = new Padding(0, 6, 0, 0) });
            var notesHost = new Panel { Height = 120, Dock = DockStyle.Fill };
            notesHost.Controls.Add(_notes);
            d.Controls.Add(notesHost);

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(4) };
            var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel };
            var ok = new Button { Text = "OK" };
            ok.Click += (s, e) => SaveAndClose();
            buttons.Controls.Add(cancel); buttons.Controls.Add(ok);
            CancelButton = cancel;

            Controls.Add(tabs);
            Controls.Add(buttons);
            Controls.Add(tools);

            _f["GivenName"].TextChanged += (s, e) => UpdateFileAs();
            _f["Surname"].TextChanged += (s, e) => UpdateFileAs();
            if (contact != null) LoadContact();
        }

        private static TableLayoutPanel Grid(TabPage page)
        {
            var g = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true, Padding = new Padding(8) };
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            page.Controls.Add(g);
            return g;
        }

        private void AddField(TableLayoutPanel g, string key, string label)
        {
            g.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 6, 0, 0) });
            var t = new TextBox { Dock = DockStyle.Fill };
            g.Controls.Add(t);
            _f[key] = t;
        }

        private bool _fileAsTouched;

        private void UpdateFileAs()
        {
            if (_fileAsTouched && _f["FileAs"].Text.Length > 0) return;
            var last = _f["Surname"].Text.Trim();
            var first = _f["GivenName"].Text.Trim();
            _f["FileAs"].Text = last.Length > 0 && first.Length > 0 ? last + ", " + first : last + first;
        }

        private static string SafeStr(Func<string> f) { try { return f() ?? ""; } catch { return ""; } }

        private void LoadContact()
        {
            var c = _contact;
            _f["GivenName"].Text = SafeStr(() => c.GivenName);
            _f["Surname"].Text = SafeStr(() => c.Surname);
            _f["CompanyName"].Text = SafeStr(() => c.CompanyName);
            _f["JobTitle"].Text = SafeStr(() => c.JobTitle);
            _f["FileAs"].Text = SafeStr(() => c.FileAs);
            _fileAsTouched = true;
            _f["Email1"].Text = ContactsModule.Email(c);
            _f["Email2"].Text = ContactsModule.Email(c, EmailAddressKey.EmailAddress2);
            _f["Homepage"].Text = SafeStr(() => c.BusinessHomePage);
            _f["BusinessPhone"].Text = ContactsModule.Phone(c, PhoneNumberKey.BusinessPhone);
            _f["HomePhone"].Text = ContactsModule.Phone(c, PhoneNumberKey.HomePhone);
            _f["MobilePhone"].Text = ContactsModule.Phone(c, PhoneNumberKey.MobilePhone);
            _f["BusinessFax"].Text = ContactsModule.Phone(c, PhoneNumberKey.BusinessFax);
            try
            {
                PhysicalAddressEntry a;
                if (c.PhysicalAddresses.TryGetValue(PhysicalAddressKey.Business, out a) && a != null)
                {
                    _f["Street"].Text = a.Street; _f["PostalCode"].Text = a.PostalCode; _f["City"].Text = a.City; _f["Country"].Text = a.CountryOrRegion;
                }
            }
            catch { }
            _f["Department"].Text = SafeStr(() => c.Department);
            _f["OfficeLocation"].Text = SafeStr(() => c.OfficeLocation);
            _f["Manager"].Text = SafeStr(() => c.Manager);
            _f["AssistantName"].Text = SafeStr(() => c.AssistantName);
            _f["NickName"].Text = SafeStr(() => c.NickName);
            _f["SpouseName"].Text = SafeStr(() => c.SpouseName);
            try { if (c.Birthday.HasValue) { _birthday.Value = c.Birthday.Value; _birthday.Checked = true; } } catch { }
            try { _notes.Text = c.Body != null ? (c.Body.BodyType == BodyType.HTML ? Util.HtmlUtil.HtmlToText(c.Body.Text) : c.Body.Text) : ""; } catch { }
        }

        private static string NullIfEmpty(string s) { return string.IsNullOrWhiteSpace(s) ? null : s.Trim(); }

        private void SetPhone(Contact c, PhoneNumberKey key, string value)
        {
            value = NullIfEmpty(value);
            if (value != null) c.PhoneNumbers[key] = value;
            else if (c.PhoneNumbers.Contains(key)) c.PhoneNumbers[key] = null;
        }

        private void SetEmail(Contact c, EmailAddressKey key, string value)
        {
            value = NullIfEmpty(value);
            if (value != null) c.EmailAddresses[key] = new EmailAddress(value);
            else if (c.EmailAddresses.Contains(key)) c.EmailAddresses[key] = null;
        }

        private async void SaveAndClose()
        {
            var c = _contact ?? new Contact(_ctx.Client.Service);
            bool isNew = _contact == null;
            try
            {
                c.GivenName = NullIfEmpty(_f["GivenName"].Text);
                c.Surname = NullIfEmpty(_f["Surname"].Text);
                c.CompanyName = NullIfEmpty(_f["CompanyName"].Text);
                c.JobTitle = NullIfEmpty(_f["JobTitle"].Text);
                c.FileAs = NullIfEmpty(_f["FileAs"].Text) ?? NullIfEmpty(_f["CompanyName"].Text) ?? "";
                c.DisplayName = string.Join(" ", new[] { _f["GivenName"].Text.Trim(), _f["Surname"].Text.Trim() }.Where(x => x.Length > 0));
                if (c.DisplayName.Length == 0) c.DisplayName = c.FileAs;
                SetEmail(c, EmailAddressKey.EmailAddress1, _f["Email1"].Text);
                SetEmail(c, EmailAddressKey.EmailAddress2, _f["Email2"].Text);
                c.BusinessHomePage = NullIfEmpty(_f["Homepage"].Text);
                SetPhone(c, PhoneNumberKey.BusinessPhone, _f["BusinessPhone"].Text);
                SetPhone(c, PhoneNumberKey.HomePhone, _f["HomePhone"].Text);
                SetPhone(c, PhoneNumberKey.MobilePhone, _f["MobilePhone"].Text);
                SetPhone(c, PhoneNumberKey.BusinessFax, _f["BusinessFax"].Text);
                if (_f["Street"].Text.Length + _f["City"].Text.Length + _f["PostalCode"].Text.Length + _f["Country"].Text.Length > 0)
                {
                    c.PhysicalAddresses[PhysicalAddressKey.Business] = new PhysicalAddressEntry
                    {
                        Street = _f["Street"].Text, PostalCode = _f["PostalCode"].Text, City = _f["City"].Text, CountryOrRegion = _f["Country"].Text
                    };
                }
                c.Department = NullIfEmpty(_f["Department"].Text);
                c.OfficeLocation = NullIfEmpty(_f["OfficeLocation"].Text);
                c.Manager = NullIfEmpty(_f["Manager"].Text);
                c.AssistantName = NullIfEmpty(_f["AssistantName"].Text);
                c.NickName = NullIfEmpty(_f["NickName"].Text);
                c.SpouseName = NullIfEmpty(_f["SpouseName"].Text);
                if (_birthday.Checked) c.Birthday = _birthday.Value.Date;
                c.Body = new MessageBody(BodyType.Text, _notes.Text);
                await Ui.RunAsync(this, () =>
                {
                    if (isNew) c.Save(_folder);
                    else c.Update(ConflictResolutionMode.AlwaysOverwrite);
                });
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { Ui.Error(this, "Der Kontakt konnte nicht gespeichert werden.", ex); }
        }

        private void MailTo()
        {
            var mail = _f["Email1"].Text.Trim();
            if (mail.Length == 0) return;
            var name = (_f["GivenName"].Text + " " + _f["Surname"].Text).Trim();
            new ComposeForm(_ctx, ComposeMode.New, null, Recipients.Format(new EmailAddress(name, mail))).Show();
        }
    }

    // =====================================================================
    // Aufgaben
    // =====================================================================

    public class TasksModule : IModuleView
    {
        private readonly MailContext _ctx;
        private readonly Panel _nav = new Panel { BackColor = SystemColors.Window };
        private readonly FolderTreeView _folders;
        private readonly Panel _view = new Panel();
        private readonly PaneHeader _header = new PaneHeader { Text = "Aufgaben" };
        private readonly ListView _list = new ListView { Dock = DockStyle.Fill, View = System.Windows.Forms.View.Details, FullRowSelect = true, HideSelection = false, CheckBoxes = true, BorderStyle = BorderStyle.None };
        private readonly TextBox _quick = new TextBox();
        private readonly ToolStrip _tools;
        private readonly CheckBox _hideDone = new CheckBox { Text = "Erledigte ausblenden", AutoSize = true, BackColor = Color.Transparent };
        private List<EwsTask> _tasks = new List<EwsTask>();
        private MailFolderInfo _folder;
        private bool _filling;
        private bool _loading;
        private bool _loaded;

        public event EventHandler StatusChanged;

        public TasksModule(MailContext ctx)
        {
            _ctx = ctx;
            _folders = new FolderTreeView(f => f.Kind == FolderKind.Tasks) { Dock = DockStyle.Fill };
            _folders.AfterSelect += (s, e) =>
            {
                if (_folders.IsLoading) return;
                var f = _folders.SelectedFolder;
                if (f != null && !f.IsRoot && f.Kind == FolderKind.Tasks) { _folder = f; _header.Text = FolderTreeView.GermanName(f); Load(); }
            };
            _nav.Controls.Add(_folders);
            _nav.Controls.Add(new Label { Text = "Meine Aufgaben", Dock = DockStyle.Top, Height = 22, Font = new Font("Tahoma", 8.25f, FontStyle.Bold), TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(4, 0, 0, 2) });

            _list.Columns.Add("Betreff", 320);
            _list.Columns.Add("Fällig am", 110);
            _list.Columns.Add("Status", 120);
            _list.Columns.Add("% erledigt", 80);
            _list.Columns.Add("Priorität", 80);
            _list.SmallImageList = new ImageList { ColorDepth = ColorDepth.Depth32Bit };
            _list.SmallImageList.Images.Add("t", IconFactory.Get("task"));
            _list.ItemChecked += OnItemChecked;
            _list.DoubleClick += (s, e) => OpenSelected();
            _list.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) DeleteSelected(); else if (e.KeyCode == Keys.Enter) OpenSelected(); };

            var quickBar = new GradientPanel { Dock = DockStyle.Top, Height = 28, Style = GradientPanel.GradientStyle.Toolbar };
            quickBar.Controls.Add(new Label { Text = "Hier klicken, um eine neue Aufgabe zu erstellen:", Location = new Point(6, 7), AutoSize = true, BackColor = Color.Transparent });
            _quick.Location = new Point(270, 3);
            _quick.Width = 280;
            _quick.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { QuickAdd(); e.SuppressKeyPress = true; } };
            _hideDone.Location = new Point(566, 6);
            _hideDone.CheckedChanged += (s, e) => Fill();
            quickBar.Controls.Add(_quick);
            quickBar.Controls.Add(_hideDone);

            _view.Controls.Add(_list);
            _view.Controls.Add(quickBar);
            _view.Controls.Add(_header);

            _tools = OfficeForm.CreateToolStrip(
                OfficeForm.Button("Neue Aufgabe", "task", (s, e) => NewItem(), true),
                new ToolStripSeparator(),
                OfficeForm.Button("Als erledigt markieren", "flagdone", (s, e) => MarkSelectedComplete(), true),
                OfficeForm.Button("Aktualisieren", "refresh", (s, e) => Load()));
        }

        public string Title { get { return "Aufgaben"; } }
        public string IconName { get { return "tasks"; } }
        public Control NavigationContent { get { return _nav; } }
        public ToolStrip ModuleToolStrip { get { return _tools; } }
        public Control View { get { return _view; } }
        public string StatusText { get { return _loading ? "Aufgaben werden geladen ..." : _list.Items.Count + " Elemente"; } }

        public void SetFolderTree(MailFolderInfo root)
        {
            _folders.LoadTree(root, _folder != null ? _folder.UniqueId : null);
            _folders.ExpandAll();
        }

        public void Activate() { if (!_loaded) Load(); _list.Focus(); }
        public void RefreshData() { Load(); }

        private FolderId FolderId() { return _folder != null ? _folder.Id : _ctx.Client.GetFolderId(WellKnownFolderName.Tasks); }

        private void Raise()
        {
            var h = StatusChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private async void Load()
        {
            if (_ctx.Client == null) return;
            _loading = true; Raise();
            var client = _ctx.Client;
            var folder = FolderId();
            try
            {
                _tasks = await System.Threading.Tasks.Task.Run(() => client.FindTasks(folder));
                _loaded = true;
                Fill();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Die Aufgaben konnten nicht geladen werden.", ex); }
            finally { _loading = false; Raise(); }
        }

        public static string StatusName(TaskStatus s)
        {
            switch (s)
            {
                case TaskStatus.NotStarted: return "Nicht begonnen";
                case TaskStatus.InProgress: return "In Bearbeitung";
                case TaskStatus.Completed: return "Erledigt";
                case TaskStatus.WaitingOnOthers: return "Wartet auf jemand anderen";
                case TaskStatus.Deferred: return "Zurückgestellt";
                default: return s.ToString();
            }
        }

        private static T Safe<T>(Func<T> f) { try { return f(); } catch { return default(T); } }

        private void Fill()
        {
            _filling = true;
            _list.BeginUpdate();
            _list.Items.Clear();
            using (var strike = new Font(_list.Font, FontStyle.Strikeout))
            {
                foreach (var t in _tasks)
                {
                    bool done = Safe(() => t.IsComplete);
                    if (done && _hideDone.Checked) continue;
                    var due = Safe(() => t.DueDate);
                    var imp = Safe(() => t.Importance);
                    var item = new ListViewItem(new[]
                    {
                        Safe(() => t.Subject) ?? "",
                        due.HasValue ? due.Value.ToString("ddd dd.MM.yyyy") : "Ohne",
                        StatusName(Safe(() => t.Status)),
                        Safe(() => t.PercentComplete).ToString("0") + "%",
                        imp == Importance.High ? "Hoch" : imp == Importance.Low ? "Niedrig" : "Normal"
                    }) { Tag = t, Checked = done, ImageKey = "t" };
                    if (done) { item.ForeColor = Color.Gray; item.Font = new Font(_list.Font, FontStyle.Strikeout); }
                    else if (due.HasValue && due.Value.Date < DateTime.Today) item.ForeColor = Color.Red;
                    _list.Items.Add(item);
                }
            }
            _list.EndUpdate();
            _filling = false;
            Raise();
        }

        private async void OnItemChecked(object sender, ItemCheckedEventArgs e)
        {
            if (_filling) return;
            var t = (EwsTask)e.Item.Tag;
            bool done = e.Item.Checked;
            try
            {
                await Ui.RunAsync(_view, () =>
                {
                    var full = EwsTask.Bind(_ctx.Client.Service, t.Id, new PropertySet(BasePropertySet.IdOnly, TaskSchema.Status, TaskSchema.PercentComplete));
                    if (done) full.Status = TaskStatus.Completed;
                    else { full.Status = TaskStatus.NotStarted; full.PercentComplete = 0; }
                    full.Update(ConflictResolutionMode.AutoResolve);
                });
                Load();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Die Aufgabe konnte nicht geändert werden.", ex); }
        }

        private void MarkSelectedComplete()
        {
            foreach (ListViewItem i in _list.SelectedItems) i.Checked = true;
        }

        private async void QuickAdd()
        {
            var subject = _quick.Text.Trim();
            if (subject.Length == 0) return;
            var folder = FolderId();
            try
            {
                await Ui.RunAsync(_view, () =>
                {
                    var t = new EwsTask(_ctx.Client.Service) { Subject = subject };
                    t.Save(folder);
                });
                _quick.Text = "";
                Load();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Die Aufgabe konnte nicht erstellt werden.", ex); }
        }

        public void NewItem()
        {
            using (var f = new TaskForm(_ctx, FolderId(), null))
                if (f.ShowDialog(_view.FindForm()) == DialogResult.OK) Load();
        }

        private async void OpenSelected()
        {
            if (_list.SelectedItems.Count == 0) return;
            var t = (EwsTask)_list.SelectedItems[0].Tag;
            try
            {
                var full = await Ui.RunAsync(_view, () => EwsTask.Bind(_ctx.Client.Service, t.Id, new PropertySet(BasePropertySet.FirstClassProperties) { RequestedBodyType = BodyType.Text }));
                using (var f = new TaskForm(_ctx, FolderId(), full))
                    if (f.ShowDialog(_view.FindForm()) == DialogResult.OK) Load();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Die Aufgabe konnte nicht geöffnet werden.", ex); }
        }

        public async void DeleteSelected()
        {
            var sel = _list.SelectedItems.Cast<ListViewItem>().Select(i => (EwsTask)i.Tag).ToList();
            if (sel.Count == 0 || !Ui.Confirm(_view.FindForm(), sel.Count + " Aufgabe(n) löschen?")) return;
            try
            {
                await Ui.RunAsync(_view, () => _ctx.Client.Delete(sel.Select(t => t.Id), false));
                Load();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Die Aufgabe konnte nicht gelöscht werden.", ex); }
        }

        public void Print() { ListPrinter.Print(_view.FindForm(), "Aufgaben", _list); }
    }

    public class TaskForm : OfficeForm
    {
        private readonly MailContext _ctx;
        private readonly FolderId _folder;
        private readonly EwsTask _task;
        private readonly TextBox _subject = new TextBox { Width = 440 };
        private readonly DateTimePicker _due = new DateTimePicker { ShowCheckBox = true, Checked = false, Width = 160 };
        private readonly DateTimePicker _start = new DateTimePicker { ShowCheckBox = true, Checked = false, Width = 160 };
        private readonly ComboBox _status = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
        private readonly ComboBox _priority = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
        private readonly NumericUpDown _percent = new NumericUpDown { Minimum = 0, Maximum = 100, Increment = 25, Width = 60 };
        private readonly CheckBox _reminder = new CheckBox { Text = "Erinnerung:", AutoSize = true };
        private readonly DateTimePicker _reminderAt = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy HH:mm", Width = 150 };
        private readonly TextBox _body = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, AcceptsReturn = true };

        private static readonly TaskStatus[] Statuses = { TaskStatus.NotStarted, TaskStatus.InProgress, TaskStatus.Completed, TaskStatus.WaitingOnOthers, TaskStatus.Deferred };

        public TaskForm(MailContext ctx, FolderId folder, EwsTask task)
        {
            _ctx = ctx; _folder = folder; _task = task;
            Icon = IconFactory.GetIcon("task");
            Text = task == null ? "Unbenannt - Aufgabe" : task.Subject + " - Aufgabe";
            ClientSize = new Size(560, 440);
            foreach (var s in Statuses) _status.Items.Add(TasksModule.StatusName(s));
            _priority.Items.AddRange(new object[] { "Niedrig", "Normal", "Hoch" });
            _status.SelectedIndex = 0; _priority.SelectedIndex = 1;
            _reminderAt.Value = DateTime.Today.AddDays(1).AddHours(8);

            var tools = CreateToolStrip(
                Button("Speichern und schließen", "save", (s, e) => SaveAndClose(), true),
                Button("Als erledigt markieren", "flagdone", (s, e) => { _status.SelectedIndex = 2; _percent.Value = 100; }, true));

            var g = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(8) };
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            Action<string, Control> row = (l, c) =>
            {
                g.Controls.Add(new Label { Text = l, AutoSize = true, Margin = new Padding(0, 6, 0, 0) });
                g.Controls.Add(c);
            };
            Func<Control[], FlowLayoutPanel> flow = cs => { var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty }; f.Controls.AddRange(cs); return f; };
            row("Betreff:", _subject);
            row("Fällig am:", flow(new Control[] { _due, new Label { Text = "Status:", AutoSize = true, Margin = new Padding(12, 6, 0, 0) }, _status }));
            row("Beginnt am:", flow(new Control[] { _start, new Label { Text = "Priorität:", AutoSize = true, Margin = new Padding(12, 6, 0, 0) }, _priority, new Label { Text = "% erledigt:", AutoSize = true, Margin = new Padding(12, 6, 0, 0) }, _percent }));
            row("", flow(new Control[] { _reminder, _reminderAt }));

            var bodyHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
            bodyHost.Controls.Add(_body);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(4) };
            var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel };
            var ok = new Button { Text = "OK" };
            ok.Click += (s, e) => SaveAndClose();
            buttons.Controls.Add(cancel); buttons.Controls.Add(ok);
            CancelButton = cancel;
            Controls.Add(bodyHost); Controls.Add(g); Controls.Add(buttons); Controls.Add(tools);

            if (task != null)
            {
                _subject.Text = task.Subject;
                try { if (task.DueDate.HasValue) { _due.Value = task.DueDate.Value; _due.Checked = true; } } catch { }
                try { if (task.StartDate.HasValue) { _start.Value = task.StartDate.Value; _start.Checked = true; } } catch { }
                try { _status.SelectedIndex = Math.Max(0, Array.IndexOf(Statuses, task.Status)); } catch { }
                try { _priority.SelectedIndex = (int)task.Importance; } catch { }
                try { _percent.Value = (decimal)Math.Min(100, Math.Max(0, task.PercentComplete)); } catch { }
                try { _reminder.Checked = task.IsReminderSet; if (task.IsReminderSet) _reminderAt.Value = task.ReminderDueBy; } catch { }
                try { _body.Text = task.Body != null ? task.Body.Text : ""; } catch { }
            }
        }

        private async void SaveAndClose()
        {
            if (_subject.Text.Trim().Length == 0) { Ui.Error(this, "Bitte geben Sie einen Betreff ein."); return; }
            var t = _task ?? new EwsTask(_ctx.Client.Service);
            bool isNew = _task == null;
            try
            {
                t.Subject = _subject.Text.Trim();
                t.DueDate = _due.Checked ? _due.Value.Date : (DateTime?)null;
                t.StartDate = _start.Checked ? _start.Value.Date : (DateTime?)null;
                t.Status = Statuses[_status.SelectedIndex];
                t.Importance = (Importance)_priority.SelectedIndex;
                if (t.Status != TaskStatus.Completed) t.PercentComplete = (double)_percent.Value;
                t.IsReminderSet = _reminder.Checked;
                if (_reminder.Checked) t.ReminderDueBy = _reminderAt.Value;
                t.Body = new MessageBody(BodyType.Text, _body.Text);
                await Ui.RunAsync(this, () =>
                {
                    if (isNew) t.Save(_folder); else t.Update(ConflictResolutionMode.AlwaysOverwrite);
                });
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { Ui.Error(this, "Die Aufgabe konnte nicht gespeichert werden.", ex); }
        }
    }

    internal class ListViewComparer : System.Collections.IComparer
    {
        private readonly int _col;
        private readonly bool _desc;
        public ListViewComparer(int col, bool desc) { _col = col; _desc = desc; }

        public int Compare(object x, object y)
        {
            var a = (ListViewItem)x; var b = (ListViewItem)y;
            var sa = _col < a.SubItems.Count ? a.SubItems[_col].Text : "";
            var sb = _col < b.SubItems.Count ? b.SubItems[_col].Text : "";
            int r = string.Compare(sa, sb, StringComparison.CurrentCultureIgnoreCase);
            return _desc ? -r : r;
        }
    }

    /// <summary>Druckt eine ListView als Tabelle.</summary>
    internal static class ListPrinter
    {
        public static void Print(IWin32Window owner, string title, ListView list)
        {
            var rows = list.Items.Cast<ListViewItem>().Select(i => i.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text).ToArray()).ToList();
            var cols = list.Columns.Cast<ColumnHeader>().Select(c => c.Text).ToArray();
            int index = 0;
            var doc = new System.Drawing.Printing.PrintDocument { DocumentName = title };
            doc.BeginPrint += (s, e) => index = 0;
            doc.PrintPage += (s, e) =>
            {
                var g = e.Graphics;
                var r = e.MarginBounds;
                using (var tf = new Font("Arial", 14f, FontStyle.Bold))
                using (var hf = new Font("Arial", 9f, FontStyle.Bold))
                using (var nf = new Font("Arial", 9f))
                {
                    g.DrawString(title, tf, Brushes.Black, r.X, r.Y);
                    float y = r.Y + 32;
                    float colW = r.Width / (float)Math.Max(1, cols.Length);
                    for (int c = 0; c < cols.Length; c++) g.DrawString(cols[c], hf, Brushes.Black, new RectangleF(r.X + c * colW, y, colW - 4, 16));
                    y += 18;
                    g.DrawLine(Pens.Black, r.X, y, r.Right, y);
                    y += 4;
                    while (index < rows.Count && y + 16 < r.Bottom)
                    {
                        for (int c = 0; c < cols.Length && c < rows[index].Length; c++)
                            g.DrawString(rows[index][c], nf, Brushes.Black, new RectangleF(r.X + c * colW, y, colW - 4, 16));
                        y += 17;
                        index++;
                    }
                    e.HasMorePages = index < rows.Count;
                }
            };
            using (var dlg = new PrintDialog { Document = doc, UseEXDialog = true })
                if (dlg.ShowDialog(owner) == DialogResult.OK) doc.Print();
        }
    }
}
