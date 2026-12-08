using System;
using System.Drawing;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Common.Controls;
using BenteOffice.Mail.Exchange;

namespace BenteOffice.Mail.UI
{
    /// <summary>Dialog "E-Mail-Konto (Microsoft Exchange) einrichten".</summary>
    public class AccountDialog : OfficeForm
    {
        private readonly TextBox _name = new TextBox();
        private readonly TextBox _email = new TextBox();
        private readonly TextBox _user = new TextBox();
        private readonly TextBox _domain = new TextBox();
        private readonly TextBox _password = new TextBox { UseSystemPasswordChar = true };
        private readonly CheckBox _windowsAuth = new CheckBox { Text = "Aktuelle Windows-Anmeldung verwenden (Domänen-PC)", AutoSize = true };
        private readonly CheckBox _autodiscover = new CheckBox { Text = "Server automatisch ermitteln (AutoErmittlung)", AutoSize = true };
        private readonly TextBox _url = new TextBox();
        private readonly ComboBox _version = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly CheckBox _ignoreCert = new CheckBox { Text = "Zertifikatsfehler ignorieren (selbstsigniertes Serverzertifikat)", AutoSize = true };
        private readonly CheckBox _trace = new CheckBox { Text = "Verbindungsprotokoll schreiben (Fehlersuche)", AutoSize = true };
        private readonly Label _status = new Label { AutoSize = false, ForeColor = Color.DarkBlue };
        private readonly Button _test = new Button { Text = "Kontoeinstellungen &testen", Width = 160, Height = 24 };
        private readonly CheckBox _preAuth = new CheckBox { Text = "Vor dem Zugriff am Webportal anmelden (z. B. Ory/SSO vor NGINX)", AutoSize = true };
        private readonly TextBox _preAuthUrl = new TextBox();
        private readonly TextBox _preAuthCookies = new TextBox();
        private readonly Button _portalLogin = new Button { Text = "Jetzt &anmelden...", Width = 120, Height = 23 };
        private readonly Button _portalLogout = new Button { Text = "A&bmelden", Width = 90, Height = 23 };
        private readonly Label _portalState = new Label { AutoSize = true, ForeColor = Color.DimGray };
        private readonly SettingsStore _store;
        private readonly ComboBox _auth = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };

        public AccountSettings Account { get; private set; }

        public AccountDialog(AccountSettings account, bool firstRun, SettingsStore store = null)
        {
            _store = store;
            Account = account.Clone();
            Text = "E-Mail-Konto – Microsoft Exchange Server";
            Icon = Common.Icons.IconFactory.GetIcon("app_mail");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = firstRun ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
            ClientSize = new Size(560, 750);
            ShowInTaskbar = firstRun;

            var head = new GradientPanel { Dock = DockStyle.Top, Height = 58, Style = GradientPanel.GradientStyle.Header };
            head.Controls.Add(new Label { Text = "Exchange Server-Einstellungen", Font = new Font("Tahoma", 11f, FontStyle.Bold), ForeColor = Color.White, BackColor = Color.Transparent, AutoSize = true, Location = new Point(12, 9) });
            head.Controls.Add(new Label { Text = "Geben Sie die Daten für Ihr Exchange 2010-Postfach ein (Verbindung über Exchange Web Services).", ForeColor = Color.White, BackColor = Color.Transparent, AutoSize = true, Location = new Point(14, 34) });

            int y = 72;
            Func<string, Control, int, Control> row = (label, ctl, w) =>
            {
                Controls.Add(new Label { Text = label, Location = new Point(16, y + 3), AutoSize = true });
                ctl.Location = new Point(190, y);
                ctl.Width = w;
                Controls.Add(ctl);
                y += 28;
                return ctl;
            };

            Controls.Add(Group("Benutzerinformationen", 8, y - 6, 540, 70));
            y += 14;
            row("Ihr Name:", _name, 340);
            row("E-Mail-Adresse:", _email, 340);
            y += 16;

            Controls.Add(Group("Anmeldeinformationen", 8, y - 6, 540, 164));
            y += 14;
            row("Benutzername:", _user, 340);
            Controls.Add(new Label { Text = "z. B. FIRMA\\max oder max@firma.local", Location = new Point(190, y - 6), AutoSize = true, ForeColor = Color.Gray });
            y += 10;
            row("Domäne (optional):", _domain, 160);
            row("Kennwort:", _password, 200);
            row("Anmeldeverfahren:", _auth, 300);
            _windowsAuth.Location = new Point(190, y); Controls.Add(_windowsAuth); y += 34;

            Controls.Add(Group("Server", 8, y - 6, 540, 150));
            y += 14;
            _autodiscover.Location = new Point(190, y); Controls.Add(_autodiscover); y += 26;
            row("Server / EWS-URL:", _url, 340);
            Controls.Add(new Label { Text = "z. B. mail.firma.de oder https://mail.firma.de/EWS/Exchange.asmx", Location = new Point(190, y - 6), AutoSize = true, ForeColor = Color.Gray });
            y += 12;
            row("Exchange-Version:", _version, 220);
            _ignoreCert.Location = new Point(190, y); Controls.Add(_ignoreCert); y += 22;
            _trace.Location = new Point(190, y); Controls.Add(_trace); y += 36;

            Controls.Add(Group("Vorab-Anmeldung (Webportal)", 8, y - 6, 540, 132));
            y += 14;
            _preAuth.Location = new Point(16, y); Controls.Add(_preAuth); y += 26;
            row("Anmeldeadresse:", _preAuthUrl, 340);
            Controls.Add(new Label { Text = "leer = https://<Server>/owa/ (Weiterleitung zum Portal)", Location = new Point(190, y - 6), AutoSize = true, ForeColor = Color.Gray });
            y += 12;
            row("Cookie-Namen (optional):", _preAuthCookies, 220);
            _portalLogin.Location = new Point(190, y - 2);
            _portalLogout.Location = new Point(316, y - 2);
            _portalState.Location = new Point(412, y + 3);
            Controls.Add(_portalLogin); Controls.Add(_portalLogout); Controls.Add(_portalState);
            y += 40;

            _test.Location = new Point(16, y);
            var diag = new Button { Text = "&Diagnose...", Width = 160, Height = 24, Location = new Point(16, y + 28) };
            Controls.Add(diag);
            diag.Click += async (s, e) =>
            {
                if (!Collect()) return;
                diag.Enabled = false;
                try
                {
                    var acc = Account;
                    var report = await Ui.RunAsync(this, () => ConnectionDiagnostics.Run(acc));
                    ConnectionDiagnostics.Show(this, report);
                }
                catch (Exception ex) { Ui.Error(this, "Die Diagnose ist fehlgeschlagen.", ex); }
                finally { diag.Enabled = true; }
            };
            _status.Location = new Point(190, y - 2);
            _status.Size = new Size(350, 36);
            Controls.Add(_test);
            Controls.Add(_status);

            var ok = new Button { Text = "OK", Size = new Size(80, 24), Location = new Point(370, ClientSize.Height - 34), DialogResult = DialogResult.None };
            var cancel = new Button { Text = "Abbrechen", Size = new Size(80, 24), Location = new Point(460, ClientSize.Height - 34), DialogResult = DialogResult.Cancel };
            Controls.Add(ok); Controls.Add(cancel);
            Controls.Add(head);
            AcceptButton = ok; CancelButton = cancel;

            _version.Items.AddRange(new object[] { "Automatisch erkennen", "Exchange 2010", "Exchange 2010 SP1", "Exchange 2010 SP2 / SP3", "Exchange 2013 oder neuer" });

            _name.Text = account.DisplayName;
            _email.Text = account.EmailAddress;
            _user.Text = account.UserName;
            _domain.Text = account.Domain;
            _password.Text = account.Password;
            _windowsAuth.Checked = account.UseWindowsCredentials;
            _autodiscover.Checked = account.UseAutodiscover || (string.IsNullOrEmpty(account.EwsUrl) && !account.IsConfigured);
            _url.Text = account.EwsUrl;
            _version.SelectedIndex = (int)account.Version;
            _ignoreCert.Checked = account.IgnoreCertificateErrors;
            _trace.Checked = account.EnableTrace;
            _auth.Items.AddRange(new object[] { "Automatisch (Negotiate, bei Bedarf NTLM)", "NTLM", "Standard (Basic, nur über HTTPS)" });
            _auth.SelectedIndex = Math.Max(0, Math.Min(2, (int)account.AuthMethod));
            new ToolTip().SetToolTip(_auth, "„Automatisch“ weicht auf NTLM aus, wenn Windows keinen Domänencontroller der Exchange-Domäne erreicht.");
            _preAuth.Checked = account.PreAuthEnabled;
            _preAuthUrl.Text = account.PreAuthUrl;
            _preAuthCookies.Text = account.PreAuthCookieNames;
            new ToolTip().SetToolTip(_preAuthCookies, "Name(n) des Sitzungs-Cookies, z. B. ory_kratos_session. Ist er gesetzt, wird die Anmeldung automatisch erkannt.");
            UpdatePortalState();
            _preAuth.CheckedChanged += (s, e) => UpdateEnabled();
            _portalLogin.Click += (s, e) =>
            {
                if (!Collect()) return;
                if (PortalLogin.Login(this, Account, _store)) UpdatePortalState();
            };
            _portalLogout.Click += async (s, e) =>
            {
                if (_store != null) PreAuth.Clear(_store);
                else PreAuth.Set(new System.Net.Cookie[0]);
                string v;
                if (BrowserForm.IsRuntimeAvailable(out v)) { try { await BrowserForm.ClearBrowserCookies(); } catch { } }
                UpdatePortalState();
            };

            foreach (var g in new System.Collections.Generic.List<Control>(System.Linq.Enumerable.OfType<GroupBox>(Controls))) g.SendToBack();

            _windowsAuth.CheckedChanged += (s, e) => UpdateEnabled();
            _autodiscover.CheckedChanged += (s, e) => UpdateEnabled();
            UpdateEnabled();

            _test.Click += async (s, e) =>
            {
                if (!Collect()) return;
                if (Account.PreAuthEnabled && !PortalLogin.HasSession(Account) && !PortalLogin.Login(this, Account, _store)) return;
                UpdatePortalState();
                _test.Enabled = false;
                _status.ForeColor = Color.DarkBlue;
                var client = new ExchangeClient(Account);
                try
                {
                    await Ui.RunAsync(this, () => client.Connect(msg => BeginInvoke((Action)(() => _status.Text = msg))));
                    _url.Text = Account.EwsUrl;
                    _status.ForeColor = Color.DarkGreen;
                    _status.Text = "Verbindung erfolgreich: " + client.MailboxDisplayName + Environment.NewLine + "Server: " + client.Service.Url.Host + " (" + client.Version + ")";
                    if (string.IsNullOrEmpty(_name.Text)) _name.Text = client.MailboxDisplayName;
                }
                catch (Exception ex)
                {
                    _status.ForeColor = Color.DarkRed;
                    _status.Text = "Verbindung fehlgeschlagen.";
                    Ui.Error(this, "Die Verbindung zum Exchange-Server ist fehlgeschlagen.", ex);
                }
                finally { _test.Enabled = true; }
            };

            ok.Click += (s, e) =>
            {
                if (!Collect()) return;
                DialogResult = DialogResult.OK;
                Close();
            };
        }

        private static GroupBox Group(string text, int x, int y, int w, int h)
        {
            return new GroupBox { Text = text, Location = new Point(x, y), Size = new Size(w, h) };
        }

        private void UpdateEnabled()
        {
            _user.Enabled = _domain.Enabled = _password.Enabled = !_windowsAuth.Checked;
            _url.Enabled = !_autodiscover.Checked;
            _preAuthUrl.Enabled = _preAuthCookies.Enabled = _portalLogin.Enabled = _portalLogout.Enabled = _preAuth.Checked;
        }

        private void UpdatePortalState()
        {
            var server = PortalLogin.ServerRoot(Account);
            int n = server != null ? PreAuth.CountFor(server) : 0;
            _portalState.Text = n > 0 ? "angemeldet (" + n + " Cookies)" : "nicht angemeldet";
        }

        private bool Collect()
        {
            if (string.IsNullOrWhiteSpace(_email.Text) || !_email.Text.Contains("@"))
            {
                Ui.Error(this, "Bitte geben Sie eine gültige E-Mail-Adresse ein.");
                return false;
            }
            if (!_autodiscover.Checked && string.IsNullOrWhiteSpace(_url.Text))
            {
                Ui.Error(this, "Bitte geben Sie den Servernamen oder die EWS-URL ein oder aktivieren Sie die AutoErmittlung.");
                return false;
            }
            Account.DisplayName = _name.Text.Trim();
            Account.EmailAddress = _email.Text.Trim();
            Account.UserName = _user.Text.Trim();
            Account.Domain = _domain.Text.Trim();
            Account.Password = _password.Text;
            Account.UseWindowsCredentials = _windowsAuth.Checked;
            Account.UseAutodiscover = _autodiscover.Checked;
            Account.EwsUrl = _url.Text.Trim();
            if (!Account.UseAutodiscover)
            {
                try { Account.EwsUrl = ExchangeClient.NormalizeEwsUrl(Account.EwsUrl).ToString(); }
                catch { Ui.Error(this, "Die Server-Adresse ist ungültig."); return false; }
            }
            Account.Version = (ServerVersionChoice)_version.SelectedIndex;
            Account.IgnoreCertificateErrors = _ignoreCert.Checked;
            Account.EnableTrace = _trace.Checked;
            var auth = (AuthChoice)Math.Max(0, _auth.SelectedIndex);
            if (auth != Account.AuthMethod) Account.NtlmFallback = false;
            Account.AuthMethod = auth;
            Account.PreAuthEnabled = _preAuth.Checked;
            Account.PreAuthUrl = _preAuthUrl.Text.Trim();
            Account.PreAuthCookieNames = _preAuthCookies.Text.Trim();
            return true;
        }
    }
}
