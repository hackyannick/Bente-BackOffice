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
using BenteOffice.Mail.Util;
using Microsoft.Exchange.WebServices.Data;

namespace BenteOffice.Mail.UI
{
    /// <summary>Hauptfenster im Stil von Outlook 2003.</summary>
    public class MainForm : OfficeForm
    {
        private readonly MailContext _ctx;
        private readonly string _pendingMailto;
        private readonly MenuStrip _menu = new MenuStrip();
        private readonly ToolbarHost _toolPanel = new ToolbarHost();
        private readonly ToolStrip _standard;
        private readonly NavigationPane _nav = new NavigationPane { Dock = DockStyle.Fill };
        private readonly ThemedSplitContainer _main = new ThemedSplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
        private readonly Panel _host = new Panel { Dock = DockStyle.Fill };
        private readonly StatusStrip _status = new StatusStrip();
        private readonly ToolStripStatusLabel _statusItems = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        private readonly ToolStripStatusLabel _statusConn = new ToolStripStatusLabel { TextAlign = ContentAlignment.MiddleRight };
        private readonly NotifyIcon _tray = new NotifyIcon();
        private readonly Timer _poll = new Timer();
        private readonly Timer _reminderTimer = new Timer { Interval = 30000 };

        private readonly MailModule _mail;
        private readonly CalendarModule _calendar;
        private readonly ContactsModule _contacts;
        private readonly TasksModule _tasks;
        private readonly Dictionary<NavigationPage, IModuleView> _modules = new Dictionary<NavigationPage, IModuleView>();
        private IModuleView _active;
        private MailFolderInfo _root;
        private DateTime _lastNewMailTime = DateTime.Now;
        private bool _connected;
        private bool _polling;
        private ReminderForm _reminderForm;
        private readonly HashSet<string> _dismissed = new HashSet<string>();
        private readonly Dictionary<string, DateTime> _snoozed = new Dictionary<string, DateTime>();
        private List<CalItem> _upcoming = new List<CalItem>();
        private ToolStripMenuItem _paneRight, _paneBottom, _paneOff;

        public MainForm(SettingsStore store, AccountSettings account, string mailto)
        {
            _ctx = new MailContext(store, account);
            _pendingMailto = mailto;
            Text = "Bente Mail";
            Icon = IconFactory.GetIcon("app_mail");
            StartPosition = FormStartPosition.Manual;
            RestoreWindow(store);

            _mail = new MailModule(_ctx);
            _calendar = new CalendarModule(_ctx);
            _contacts = new ContactsModule(_ctx);
            _tasks = new TasksModule(_ctx);
            _mail.StatusChanged += (s, e) => UpdateStatus();
            _mail.FoldersChanged += (s, e) => ReloadFolders();
            _calendar.StatusChanged += (s, e) => UpdateStatus();
            _contacts.StatusChanged += (s, e) => UpdateStatus();
            _tasks.StatusChanged += (s, e) => UpdateStatus();
            _ctx.FolderChanged += OnFolderChanged;

            AddModule(_mail);
            AddModule(_calendar);
            AddModule(_contacts);
            AddModule(_tasks);
            _nav.SelectedPageChanged += (s, e) => ActivateModule(_modules[_nav.SelectedPage]);

            BuildMenu();
            _standard = BuildStandardToolbar();

            _main.Panel1.Controls.Add(_nav);
            _main.Panel2.Controls.Add(_host);
            _status.Items.Add(_statusItems);
            _status.Items.Add(_statusConn);
            Controls.Add(_main);
            Controls.Add(_toolPanel);
            Controls.Add(_menu);
            Controls.Add(_status);
            MainMenuStrip = _menu;

            _tray.Icon = IconFactory.GetIcon("app_mail", 16);
            _tray.Text = "Bente Mail";
            _tray.Visible = true;
            _tray.DoubleClick += (s, e) => { Show(); if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); };
            _tray.BalloonTipClicked += (s, e) => { Show(); WindowState = FormWindowState.Normal; Activate(); _nav.SelectedPage = _nav.Pages[0]; _mail.SelectWellKnown(WellKnownFolderName.Inbox); };
            var trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("Bente Mail öffnen", null, (s, e) => { Show(); WindowState = FormWindowState.Normal; Activate(); });
            trayMenu.Items.Add("Neue E-Mail-Nachricht", IconFactory.Get("newmail"), (s, e) => _mail.NewItem());
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Beenden", null, (s, e) => Close());
            _tray.ContextMenuStrip = trayMenu;

            _poll.Tick += (s, e) => SendReceive(false);
            _reminderTimer.Tick += (s, e) => CheckReminders();
            ThemeManager.ThemeChanged += OnThemeChanged;
        }

        private void RestoreWindow(SettingsStore s)
        {
            var w = s.GetInt("Window.Width", 1180);
            var h = s.GetInt("Window.Height", 780);
            var x = s.GetInt("Window.X", -1);
            var y = s.GetInt("Window.Y", -1);
            var screen = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(w, screen.Width), Math.Min(h, screen.Height));
            if (x < 0 || y < 0 || !Screen.AllScreens.Any(sc => sc.WorkingArea.Contains(x + 50, y + 20)))
                Location = new Point(screen.X + (screen.Width - Width) / 2, screen.Y + (screen.Height - Height) / 2);
            else Location = new Point(x, y);
            if (s.GetBool("Window.Maximized", false)) WindowState = FormWindowState.Maximized;
        }

        private void AddModule(IModuleView m)
        {
            var page = _nav.AddPage(m.Title, m.IconName, m.NavigationContent);
            _modules[page] = m;
        }

        // ------------------------------------------------------------------
        // Menüs und Symbolleisten
        // ------------------------------------------------------------------

        private void BuildMenu()
        {
            var newMenu = Item("&Neu", "new", Keys.None, null);
            newMenu.DropDownItems.AddRange(NewItems());

            var folderMenu = Item("&Ordner", "folder", Keys.None, null);
            folderMenu.DropDownItems.AddRange(new ToolStripItem[]
            {
                Item("&Neuer Ordner...", "folder", Keys.Control | Keys.Shift | Keys.E, (s, e) => _mail.NewFolder()),
                Item("Ordner &umbenennen...", null, Keys.None, (s, e) => _mail.RenameFolder()),
                Item("Ordner &löschen", "delete", Keys.None, (s, e) => _mail.DeleteFolder())
            });

            _menu.Items.Add(MenuOf("&Datei",
                newMenu,
                Item("Ö&ffnen", "open", Keys.Control | Keys.O, (s, e) => { if (_active == _mail) _mail.OpenSelected(); }),
                folderMenu,
                Sep(),
                Item("Speichern &unter...", "saveas", Keys.None, (s, e) => _mail.SaveSelectedAs()),
                Sep(),
                Item("Seiten&ansicht", "printpreview", Keys.None, (s, e) => { if (_active == _mail) _mail.PrintPreview(); else _active.Print(); }),
                Item("&Drucken...", "print", Keys.Control | Keys.P, (s, e) => _active.Print()),
                Sep(),
                Item("&Beenden", "exit", Keys.None, (s, e) => Close())));

            _menu.Items.Add(MenuOf("&Bearbeiten",
                Item("&Löschen", "delete", Keys.Control | Keys.D, (s, e) => _active.DeleteSelected()),
                Item("In Ordner &verschieben...", "move", Keys.Control | Keys.Shift | Keys.V, (s, e) => _mail.MoveSelected(false)),
                Item("In Ordner &kopieren...", "copy", Keys.None, (s, e) => _mail.MoveSelected(true)),
                Sep(),
                Item("Alles &markieren", null, Keys.Control | Keys.A, (s, e) => { if (_active == _mail && _mail.List.ContainsFocus) _mail.List.SelectAll(); }),
                Sep(),
                Item("Als &gelesen markieren", "markread", Keys.Control | Keys.Q, (s, e) => _mail.MarkRead(true)),
                Item("Als &ungelesen markieren", "markunread", Keys.Control | Keys.U, (s, e) => _mail.MarkRead(false)),
                Item("&Alle als gelesen markieren", null, Keys.None, (s, e) => _mail.MarkAllRead())));

            var arrange = Item("&Anordnen nach", null, Keys.None, null);
            foreach (ArrangeBy a in Enum.GetValues(typeof(ArrangeBy)))
            {
                var arr = a;
                var names = new Dictionary<ArrangeBy, string> { { ArrangeBy.Date, "&Datum" }, { ArrangeBy.From, "&Von" }, { ArrangeBy.Subject, "&Betreff" }, { ArrangeBy.Importance, "&Wichtigkeit" }, { ArrangeBy.Flag, "&Kennzeichnung" }, { ArrangeBy.Attachments, "&Anlagen" } };
                var it = Item(names[a], (s, e) => _mail.List.Arrange = arr);
                arrange.DropDownItems.Add(it);
            }
            arrange.DropDownOpening += (s, e) =>
            {
                int i = 0;
                foreach (ArrangeBy a in Enum.GetValues(typeof(ArrangeBy))) ((ToolStripMenuItem)arrange.DropDownItems[i++]).Checked = _mail.List.Arrange == a;
            };

            var pane = Item("&Lesebereich", null, Keys.None, null);
            _paneRight = Item("&Rechts", (s, e) => SetPane(ReadingPanePosition.Right));
            _paneBottom = Item("&Unten", (s, e) => SetPane(ReadingPanePosition.Bottom));
            _paneOff = Item("&Aus", (s, e) => SetPane(ReadingPanePosition.Off));
            pane.DropDownItems.AddRange(new ToolStripItem[] { _paneRight, _paneBottom, _paneOff });
            pane.DropDownOpening += (s, e) =>
            {
                _paneRight.Checked = _mail.ReadingPanePosition == ReadingPanePosition.Right;
                _paneBottom.Checked = _mail.ReadingPanePosition == ReadingPanePosition.Bottom;
                _paneOff.Checked = _mail.ReadingPanePosition == ReadingPanePosition.Off;
            };
            var navPane = Item("&Navigationsbereich", null, Keys.Alt | Keys.F1, (s, e) => _main.Panel1Collapsed = !_main.Panel1Collapsed);
            var statusBar = Item("&Statusleiste", (s, e) => _status.Visible = !_status.Visible);
            var viewMenu = MenuOf("&Ansicht", arrange, Sep(), navPane, pane, statusBar, Sep(),
                Item("&Aktualisieren", "refresh", Keys.F5, (s, e) => _active.RefreshData()));
            viewMenu.DropDownOpening += (s, e) => { navPane.Checked = !_main.Panel1Collapsed; statusBar.Checked = _status.Visible; };
            _menu.Items.Add(viewMenu);

            _menu.Items.Add(MenuOf("&Wechseln zu",
                Item("&E-Mail", "mail", Keys.Control | Keys.D1, (s, e) => _nav.SelectedPage = _nav.Pages[0]),
                Item("&Kalender", "calendar", Keys.Control | Keys.D2, (s, e) => _nav.SelectedPage = _nav.Pages[1]),
                Item("K&ontakte", "contacts", Keys.Control | Keys.D3, (s, e) => _nav.SelectedPage = _nav.Pages[2]),
                Item("&Aufgaben", "tasks", Keys.Control | Keys.D4, (s, e) => _nav.SelectedPage = _nav.Pages[3]),
                Sep(),
                Item("&Posteingang", "inbox", Keys.Control | Keys.Shift | Keys.I, (s, e) => { _nav.SelectedPage = _nav.Pages[0]; _mail.SelectWellKnown(WellKnownFolderName.Inbox); }),
                Item("&Postausgang", "outbox", Keys.Control | Keys.Shift | Keys.O, (s, e) => { _nav.SelectedPage = _nav.Pages[0]; _mail.SelectWellKnown(WellKnownFolderName.Outbox); })));

            _menu.Items.Add(MenuOf("E&xtras",
                Item("&Senden/Empfangen", "sendreceive", Keys.F9, (s, e) => SendReceive(true)),
                Item("&Suchen", "find", Keys.Control | Keys.E, (s, e) => { _nav.SelectedPage = _nav.Pages[0]; _mail.ToggleSearch(); }),
                Item("&Adressbuch...", "addressbook", Keys.Control | Keys.Shift | Keys.B, (s, e) => new AddressBookDialog(_ctx, "", "", "", true).Show(this)),
                Sep(),
                Item("Ordner \"&Gelöschte Objekte\" leeren", "trash", Keys.None, (s, e) => _mail.EmptyFolder(_mail.FindFolder(WellKnownFolderName.DeletedItems))),
                Item("&Abwesenheits-Assistent...", "outofoffice", Keys.None, (s, e) => { using (var d = new OutOfOfficeDialog(_ctx)) d.ShowDialog(this); }),
                Sep(),
                Item("&Webbrowser...", "browser", Keys.None, (s, e) => OpenBrowser()),
                Item("&Verbindungsdiagnose...", "options", Keys.None, async (s, e) =>
                {
                    try
                    {
                        var acc = _ctx.Account;
                        var report = await Ui.RunAsync(this, () => ConnectionDiagnostics.Run(acc));
                        ConnectionDiagnostics.Show(this, report);
                    }
                    catch (Exception ex) { Ui.Error(this, "Die Diagnose ist fehlgeschlagen.", ex); }
                }),
                Item("Am Webportal &anmelden...", "user", Keys.None, (s, e) =>
                {
                    if (!_ctx.Account.PreAuthEnabled) { Ui.Info(this, "Die Vorab-Anmeldung am Webportal ist nicht aktiviert.\n\nSie können sie unter Extras → E-Mail-Konten einschalten."); return; }
                    RenewPortalSession(false);
                }),
                Sep(),
                Item("E-Mail-&Konten...", "mailbox", Keys.None, (s, e) => EditAccount()),
                Item("&Optionen...", "options", Keys.None, (s, e) => ShowOptions()),
                ThemeManager.CreateThemeMenu()));

            _menu.Items.Add(MenuOf("A&ktionen",
                Item("Neue &E-Mail-Nachricht", "newmail", Keys.Control | Keys.N, (s, e) => _mail.NewItem()),
                Sep(),
                Item("&Antworten", "reply", Keys.Control | Keys.R, (s, e) => _mail.Respond(ComposeMode.Reply)),
                Item("Allen a&ntworten", "replyall", Keys.Control | Keys.Shift | Keys.R, (s, e) => _mail.Respond(ComposeMode.ReplyAll)),
                Item("&Weiterleiten", "forward", Keys.Control | Keys.F, (s, e) => _mail.Respond(ComposeMode.Forward)),
                Sep(),
                Item("&Zur Nachverfolgung", "flag", Keys.Control | Keys.Shift | Keys.G, (s, e) => _mail.ToggleFlag(_mail.List.SelectedItems))));

            _menu.Items.Add(MenuOf("&?",
                Item("&Hilfe zu Bente Mail", "help", Keys.F1, (s, e) => ShowHelp()),
                Sep(),
                Item("&Info", null, Keys.None, (s, e) => { using (var d = new AboutDialog("Bente Mail", "app_mail", "E-Mail, Kalender, Kontakte und Aufgaben für Microsoft Exchange Server 2010 (Exchange Web Services).")) d.ShowDialog(this); })));
        }

        private ToolStripItem[] NewItems()
        {
            return new ToolStripItem[]
            {
                Item("&E-Mail-Nachricht", "newmail", Keys.None, (s, e) => _mail.NewItem()),
                Item("&Termin", "appointment", Keys.Control | Keys.Shift | Keys.A, (s, e) => { _calendar.NewItem(); }),
                Item("&Besprechungsanfrage", "meeting", Keys.Control | Keys.Shift | Keys.Q, (s, e) => _calendar.NewMeeting()),
                Item("&Kontakt", "contact", Keys.Control | Keys.Shift | Keys.C, (s, e) => _contacts.NewItem()),
                Item("&Aufgabe", "task", Keys.Control | Keys.Shift | Keys.K, (s, e) => _tasks.NewItem()),
                new ToolStripSeparator(),
                Item("&Ordner...", "folder", Keys.None, (s, e) => _mail.NewFolder())
            };
        }

        private ToolStrip BuildStandardToolbar()
        {
            var newButton = new ToolStripSplitButton("Neu") { Image = IconFactory.Get("newmail"), DisplayStyle = ToolStripItemDisplayStyle.ImageAndText, ToolTipText = "Neu" };
            newButton.DropDownItems.AddRange(NewItems());
            newButton.ButtonClick += (s, e) => _active.NewItem();

            var ts = CreateToolStrip(
                newButton,
                Button("Drucken", "print", (s, e) => _active.Print()),
                Button("Löschen", "delete", (s, e) => _active.DeleteSelected()),
                new ToolStripSeparator(),
                Button("Senden/Empfangen", "sendreceive", (s, e) => SendReceive(true), true),
                Button("Adressbuch", "addressbook", (s, e) => new AddressBookDialog(_ctx, "", "", "", true).Show(this)),
                new ToolStripSeparator(),
                Button("Hilfe", "help", (s, e) => ShowHelp()));
            ts.Tag = newButton;
            return ts;
        }

        private void UpdateToolbars()
        {
            _toolPanel.SetToolStrips(_standard, _active != null ? _active.ModuleToolStrip : null);
            var newBtn = _standard.Tag as ToolStripSplitButton;
            if (newBtn != null && _active != null)
            {
                string icon = _active == _mail ? "newmail" : _active == _calendar ? "appointment" : _active == _contacts ? "contact" : "task";
                newBtn.Image = IconFactory.Get(icon);
            }
        }

        private void SetPane(ReadingPanePosition p)
        {
            _mail.SetReadingPane(p);
        }

        private void ShowHelp()
        {
            Ui.Info(this,
                "Tastenkombinationen:\n\n" +
                "Strg+N\tNeue Nachricht\nStrg+R\tAntworten\nStrg+Umschalt+R\tAllen antworten\nStrg+F\tWeiterleiten\n" +
                "Strg+Q / Strg+U\tAls gelesen / ungelesen markieren\nStrg+E\tSuchen\nF9\tSenden/Empfangen\nF5\tAktualisieren\n" +
                "Strg+1 … 4\tE-Mail, Kalender, Kontakte, Aufgaben\nEntf\tLöschen (Umschalt+Entf: endgültig)\n\n" +
                "Nachrichten können per Drag & Drop in Ordner verschoben werden (Strg: kopieren).");
        }

        // ------------------------------------------------------------------
        // Start und Verbindung
        // ------------------------------------------------------------------

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            _main.SplitterDistance = _ctx.Store.GetInt("Window.NavWidth", 230);
            _nav.SelectedPage = _nav.Pages[0];
            _active = _mail;
            ShowModuleView(_mail);
            UpdateToolbars();
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            await Connect();
        }

        private async System.Threading.Tasks.Task Connect(bool portalRetried = false)
        {
            _statusConn.Text = "Verbindung wird hergestellt ...";
            _statusConn.Image = IconFactory.Get("sendreceive");

            // Webportal (Ory/NGINX): ohne gültige Sitzungs-Cookies zuerst im Browser anmelden
            if (_ctx.Account.PreAuthEnabled)
            {
                PreAuth.ServerUrl = PortalLogin.ServerRoot(_ctx.Account);
                if (!PortalLogin.HasSession(_ctx.Account))
                {
                    SplashScreen.Close();
                    _statusConn.Text = "Anmeldung am Webportal ...";
                    if (!PortalLogin.Login(this, _ctx.Account, _ctx.Store))
                    {
                        _statusConn.Text = "Nicht am Webportal angemeldet – Extras → Am Webportal anmelden";
                        _statusConn.Image = IconFactory.Get("delete");
                        return;
                    }
                    portalRetried = true;
                }
            }

            var client = new ExchangeClient(_ctx.Account);
            try
            {
                await Ui.RunAsync(this, () => client.Connect(msg => BeginInvoke((Action)(() => _statusConn.Text = msg))));
                _ctx.Client = client;
                _ctx.Account.Save(_ctx.Store);
                _connected = true;
                Text = "Posteingang - Bente Mail";
                _statusConn.Text = "Verbunden mit Microsoft Exchange Server (" + client.Service.Url.Host + ")";
                _statusConn.Image = null;
                try { _lastNewMailTime = await System.Threading.Tasks.Task.Run(() => client.NewestInboxTime()); } catch { }
                await LoadFolders();
                _mail.SelectWellKnown(WellKnownFolderName.Inbox);
                _poll.Interval = Math.Max(1, _ctx.Options.PollMinutes) * 60000;
                _poll.Start();
                _reminderTimer.Start();
                LoadUpcoming();
                if (_pendingMailto != null)
                {
                    var p = MailtoParser.Parse(_pendingMailto);
                    new ComposeForm(_ctx, ComposeMode.New, null, p.To, p.Subject, p.Body).Show();
                }
            }
            catch (Exception ex)
            {
                _connected = false;
                _statusConn.Text = "Getrennt";
                _statusConn.Image = IconFactory.Get("delete");
                SplashScreen.Close();
                if (_ctx.Account.PreAuthEnabled && !portalRetried && PreAuth.IsPortalBlock(ex))
                {
                    // Sitzung am Portal abgelaufen oder ungültig – neu anmelden und noch einmal versuchen
                    if (PortalLogin.Login(this, _ctx.Account, _ctx.Store)) { await Connect(true); return; }
                }
                var r = MessageBox.Show(this,
                    "Die Verbindung zum Exchange-Server konnte nicht hergestellt werden.\n\n" + Flatten(ex) +
                    "\n\nMöchten Sie die Kontoeinstellungen überprüfen?\n(Ja = Einstellungen, Nein = erneut versuchen, Abbrechen = offline bleiben)\n\nTipp: Extras → Verbindungsdiagnose zeigt, wo die Anmeldung scheitert.",
                    "Bente Mail", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
                if (r == DialogResult.Yes) EditAccount();
                else if (r == DialogResult.No) await Connect();
            }
        }

        private static string Flatten(Exception ex)
        {
            var parts = new List<string>();
            for (var e = ex; e != null; e = e.InnerException)
            {
                if (e is AggregateException) continue;
                if (!parts.Contains(e.Message)) parts.Add(e.Message);
            }
            return string.Join("\n", parts);
        }

        private void EditAccount()
        {
            using (var dlg = new AccountDialog(_ctx.Account, false, _ctx.Store))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _ctx.Account = dlg.Account;
                _ctx.Account.DetectedVersion = ServerVersionChoice.Auto;
                _ctx.Account.Save(_ctx.Store);
            }
            _poll.Stop();
            var _ = Connect();
        }

        private void OpenBrowser()
        {
            string version;
            if (!BrowserForm.IsRuntimeAvailable(out version)) { BrowserForm.ShowRuntimeMissing(this); return; }
            var server = PortalLogin.ServerRoot(_ctx.Account);
            var home = _ctx.Account.PreAuthEnabled && server != null ? PortalLogin.StartUrl(_ctx.Account, server) : (server != null ? new Uri(server, "/owa/").ToString() : "about:blank");
            new BrowserForm(home).Show();
        }

        private void ShowOptions()
        {
            using (var dlg = new OptionsDialog(_ctx))
            {
                var r = dlg.ShowDialog(this);
                if (r == DialogResult.Retry) { EditAccount(); return; }
                if (r == DialogResult.OK && _connected)
                {
                    _poll.Interval = Math.Max(1, _ctx.Options.PollMinutes) * 60000;
                }
            }
        }

        private async System.Threading.Tasks.Task LoadFolders()
        {
            var client = _ctx.Client;
            _root = await Ui.RunAsync(this, () => client.LoadFolderTree());
            _mail.SetFolderTree(_root);
            _calendar.SetFolderTree(_root);
            _contacts.SetFolderTree(_root);
            _tasks.SetFolderTree(_root);
            UpdateTrayIcon();
        }

        private async void ReloadFolders()
        {
            if (!_connected) return;
            try { await LoadFolders(); }
            catch (Exception ex) { Ui.Error(this, "Die Ordnerliste konnte nicht aktualisiert werden.", ex); }
        }

        private void OnFolderChanged(object sender, FolderChangedEventArgs e)
        {
            if (!_connected) return;
            if (e.Folder == WellKnownFolderName.Calendar)
            {
                if (_active == _calendar) _calendar.RefreshData();
                LoadUpcoming();
                return;
            }
            var cur = _mail.CurrentFolder;
            if (cur != null && cur.WellKnown == e.Folder) _mail.RefreshData();
            RefreshCounts();
        }

        // ------------------------------------------------------------------
        // Senden / Empfangen, neue Nachrichten, Erinnerungen
        // ------------------------------------------------------------------

        private async void SendReceive(bool manual)
        {
            if (!_connected)
            {
                if (manual) await Connect();
                return;
            }
            if (_polling) return;
            _polling = true;
            _statusConn.Text = "Senden/Empfangen ...";
            var client = _ctx.Client;
            var since = _lastNewMailTime;
            try
            {
                var newMail = await System.Threading.Tasks.Task.Run(() => client.FindNewUnread(since));
                if (newMail.Count > 0) _lastNewMailTime = newMail.Max(m => m.Received);
                await RefreshCountsAsync();
                if (newMail.Count > 0)
                {
                    var cur = _mail.CurrentFolder;
                    if (cur != null && cur.WellKnown == WellKnownFolderName.Inbox) _mail.RefreshData();
                    if (_ctx.Options.ShowDesktopAlert)
                    {
                        var m = newMail[0];
                        _tray.BalloonTipTitle = newMail.Count == 1 ? (m.FromName ?? "Neue Nachricht") : newMail.Count + " neue Nachrichten";
                        _tray.BalloonTipText = newMail.Count == 1 ? (string.IsNullOrEmpty(m.Subject) ? "(Kein Betreff)" : m.Subject) : string.Join("\n", newMail.Take(3).Select(x => x.FromName + ": " + x.Subject));
                        _tray.BalloonTipIcon = ToolTipIcon.Info;
                        _tray.ShowBalloonTip(7000);
                    }
                }
                else if (manual && _active == _mail) _mail.RefreshData();
                if (manual && _active != _mail) _active.RefreshData();
                LoadUpcoming();
                _statusConn.Text = "Alle Ordner sind auf dem neuesten Stand. Verbunden mit Microsoft Exchange Server.";
            }
            catch (Exception ex)
            {
                _statusConn.Text = "Fehler bei Senden/Empfangen: " + ex.Message;
                if (_ctx.Account.PreAuthEnabled && PreAuth.IsPortalBlock(ex))
                {
                    _polling = false;
                    RenewPortalSession(true);
                    return;
                }
                if (manual) Ui.Error(this, "Senden/Empfangen ist fehlgeschlagen.", ex);
            }
            finally { _polling = false; }
        }

        private bool _renewingPortal;

        /// <summary>Neue Anmeldung am Webportal (abgelaufene Ory-Sitzung).</summary>
        private void RenewPortalSession(bool ask)
        {
            if (_renewingPortal) return;
            _renewingPortal = true;
            _poll.Stop();
            try
            {
                if (ask && !Ui.Confirm(this, "Die Anmeldung am Webportal ist abgelaufen – der Exchange-Server ist nicht mehr erreichbar.\n\nJetzt neu anmelden?"))
                {
                    _statusConn.Text = "Webportal-Sitzung abgelaufen – Extras → Am Webportal anmelden";
                    return;
                }
                if (PortalLogin.Login(this, _ctx.Account, _ctx.Store))
                {
                    _statusConn.Text = "Am Webportal angemeldet.";
                    if (_connected) { _poll.Start(); SendReceive(true); }
                    else { var _ = Connect(true); }
                }
            }
            finally { _renewingPortal = false; }
        }

        private async void RefreshCounts()
        {
            try { await RefreshCountsAsync(); } catch { }
        }

        private async System.Threading.Tasks.Task RefreshCountsAsync()
        {
            var client = _ctx.Client;
            var counts = await System.Threading.Tasks.Task.Run(() => client.LoadUnreadCounts());
            _mail.UpdateCounts(counts);
            UpdateTrayIcon();
        }

        private void UpdateTrayIcon()
        {
            var inbox = _mail.FindFolder(WellKnownFolderName.Inbox);
            int unread = inbox != null ? inbox.UnreadCount : 0;
            _tray.Icon = IconFactory.GetIcon(unread > 0 ? "newmail" : "app_mail", 16);
            _tray.Text = unread > 0 ? "Bente Mail - " + unread + " ungelesene Nachricht(en)" : "Bente Mail";
        }

        private async void LoadUpcoming()
        {
            if (!_connected) return;
            var client = _ctx.Client;
            try
            {
                var items = await System.Threading.Tasks.Task.Run(() => client.FindAppointments(client.GetFolderId(WellKnownFolderName.Calendar), DateTime.Now.AddHours(-12), DateTime.Now.AddDays(8)));
                _upcoming = items.Select(CalItem.From).ToList();
                CheckReminders();
            }
            catch
            {
                // Erinnerungen sind nicht kritisch
            }
        }

        private static string ReminderKey(CalItem i) { return i.Raw.Id.UniqueId + "|" + i.Start.Ticks; }

        private void CheckReminders()
        {
            var now = DateTime.Now;
            var due = _upcoming.Where(i => i.HasReminder && i.End > now && i.Start.AddMinutes(-i.ReminderMinutes) <= now)
                .Where(i => !_dismissed.Contains(ReminderKey(i)))
                .Where(i => { DateTime until; return !_snoozed.TryGetValue(ReminderKey(i), out until) || until <= now; })
                .ToList();
            if (due.Count == 0)
            {
                if (_reminderForm != null && _reminderForm.Visible) _reminderForm.SetReminders(due);
                return;
            }
            if (_reminderForm == null)
            {
                _reminderForm = new ReminderForm();
                _reminderForm.Dismissed += (s, e) => { _dismissed.Add(ReminderKey(e.Item)); CheckReminders(); };
                _reminderForm.Snoozed += (s, e) => { _snoozed[ReminderKey(e.Item)] = DateTime.Now.AddMinutes(e.SnoozeMinutes); CheckReminders(); };
                _reminderForm.OpenRequested += (s, e) => { _nav.SelectedPage = _nav.Pages[1]; _calendar.Calendar.Date = e.Item.Start.Date; };
            }
            _reminderForm.SetReminders(due);
            if (!_reminderForm.Visible)
            {
                _reminderForm.Show();
                System.Media.SystemSounds.Asterisk.Play();
            }
        }

        // ------------------------------------------------------------------
        // Bereiche
        // ------------------------------------------------------------------

        private void ActivateModule(IModuleView m)
        {
            _active = m;
            ShowModuleView(m);
            UpdateToolbars();
            if (_connected) m.Activate();
            UpdateStatus();
            var folder = m == _mail && _mail.CurrentFolder != null ? FolderTreeView.GermanName(_mail.CurrentFolder) : m.Title;
            Text = folder + " - Bente Mail";
        }

        private void ShowModuleView(IModuleView m)
        {
            _host.SuspendLayout();
            _host.Controls.Clear();
            m.View.Dock = DockStyle.Fill;
            _host.Controls.Add(m.View);
            _host.ResumeLayout();
            ThemeManager.Apply(m.View);
        }

        private void UpdateStatus()
        {
            if (_active != null) _statusItems.Text = _active.StatusText;
            if (_active == _mail && _mail.CurrentFolder != null) Text = FolderTreeView.GermanName(_mail.CurrentFolder) + " - Bente Mail";
        }

        private void OnThemeChanged(object sender, EventArgs e)
        {
            foreach (var m in _modules.Values)
            {
                ThemeManager.Apply(m.View);
                ThemeManager.Apply(m.NavigationContent);
                if (m.ModuleToolStrip != null) m.ModuleToolStrip.Invalidate();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized && _ctx != null && _ctx.Store.GetBool("Window.MinimizeToTray", false)) Hide();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            var openCompose = Application.OpenForms.OfType<ComposeForm>().ToList();
            foreach (var f in openCompose)
            {
                f.Close();
                if (!f.IsDisposed && f.Visible) { e.Cancel = true; return; }
            }
            var s = _ctx.Store;
            s.SetBool("Window.Maximized", WindowState == FormWindowState.Maximized);
            if (WindowState == FormWindowState.Normal)
            {
                s.SetInt("Window.Width", Width); s.SetInt("Window.Height", Height);
                s.SetInt("Window.X", Left); s.SetInt("Window.Y", Top);
            }
            s.SetInt("Window.NavWidth", _main.SplitterDistance);
            try { s.Save(); } catch { }

            if (_connected && _ctx.Options.EmptyDeletedOnExit)
            {
                var del = _mail.FindFolder(WellKnownFolderName.DeletedItems);
                if (del != null)
                {
                    try { Cursor = Cursors.WaitCursor; _ctx.Client.EmptyFolder(del.Id); } catch { }
                }
            }
            if (_ctx.Account.PreAuthEnabled) PreAuth.Save(_ctx.Store);
            _tray.Visible = false;
            _tray.Dispose();
            ThemeManager.ThemeChanged -= OnThemeChanged;
            MessageRenderer.CleanupTemp();
        }
    }
}
