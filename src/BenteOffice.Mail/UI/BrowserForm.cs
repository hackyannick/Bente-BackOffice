using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Common.Controls;
using BenteOffice.Common.Icons;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace BenteOffice.Mail.UI
{
    /// <summary>
    /// Kleiner Webbrowser auf Basis von Microsoft Edge WebView2.
    /// Im Anmeldemodus meldet sich der Benutzer an einem Webportal (z. B. Ory) an; danach werden
    /// die Sitzungs-Cookies für den Exchange-Server übernommen, damit NGINX die EWS-Anfragen durchlässt.
    /// </summary>
    public class BrowserForm : OfficeForm
    {
        private readonly WebView2 _web = new WebView2 { Dock = DockStyle.Fill };
        private readonly TextBox _address = new TextBox { Dock = DockStyle.Fill, Font = new Font("Tahoma", 9.5f) };
        private readonly ToolStripButton _back, _forward, _reload, _home;
        private readonly ToolStripStatusLabel _status = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        private readonly ToolStripProgressBar _progress = new ToolStripProgressBar { Style = ProgressBarStyle.Marquee, Visible = false, Width = 90 };
        private readonly Panel _loginBar;
        private readonly string _homeUrl;

        // Anmeldemodus
        private readonly bool _loginMode;
        private readonly Uri _serverUrl;
        private readonly string[] _requiredCookies;
        private bool _leftServerHost;
        private bool _finishing;

        /// <summary>Im Anmeldemodus: die übernommenen Cookies für den Exchange-Server.</summary>
        public List<Cookie> CapturedCookies { get; private set; }

        private static Task<CoreWebView2Environment> _environment;
        private static bool _loaderInitialized;

        public BrowserForm(string startUrl) : this(startUrl, null, null) { }

        /// <param name="serverUrl">Exchange-Server; wenn gesetzt, läuft der Browser im Anmeldemodus.</param>
        /// <param name="requiredCookies">Optional: Namen der Cookies, die eine erfolgreiche Anmeldung anzeigen (z. B. ory_kratos_session).</param>
        public BrowserForm(string startUrl, Uri serverUrl, string[] requiredCookies)
        {
            _homeUrl = string.IsNullOrWhiteSpace(startUrl) ? "about:blank" : startUrl.Trim();
            _serverUrl = serverUrl;
            _loginMode = serverUrl != null;
            _requiredCookies = (requiredCookies ?? new string[0]).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).ToArray();

            Text = _loginMode ? "Anmeldung am Webportal - Bente Browser" : "Bente Browser";
            Icon = IconFactory.GetIcon("browser");
            StartPosition = _loginMode ? FormStartPosition.CenterParent : FormStartPosition.WindowsDefaultLocation;
            Size = _loginMode ? new Size(980, 760) : new Size(1100, 800);
            ShowInTaskbar = true;

            _back = Button("Zurück", "back", (s, e) => { if (Core != null && Core.CanGoBack) Core.GoBack(); });
            _forward = Button("Vorwärts", "forwardnav", (s, e) => { if (Core != null && Core.CanGoForward) Core.GoForward(); });
            _reload = Button("Aktualisieren", "refresh", (s, e) => { if (Core != null) Core.Reload(); });
            _home = Button("Startseite", "home", (s, e) => Navigate(_homeUrl));
            var nav = CreateToolStrip(_back, _forward, _reload, _home);
            nav.Dock = DockStyle.Left;
            nav.GripStyle = ToolStripGripStyle.Hidden;
            nav.AutoSize = true;

            var go = new Button { Text = "Wechseln zu", Dock = DockStyle.Right, Width = 90, FlatStyle = FlatStyle.System };
            go.Click += (s, e) => Navigate(_address.Text);
            _address.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { Navigate(_address.Text); e.SuppressKeyPress = true; } };
            var addrHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(4, 4, 4, 3), BackColor = Color.Transparent };
            addrHost.Controls.Add(_address);
            var addressLabel = new Label { Text = "Adresse", Dock = DockStyle.Left, AutoSize = false, Width = 52, TextAlign = ContentAlignment.MiddleRight, BackColor = Color.Transparent };
            var bar = new GradientPanel { Dock = DockStyle.Top, Height = 30, Style = GradientPanel.GradientStyle.Toolbar };
            bar.Controls.Add(addrHost);
            bar.Controls.Add(go);
            bar.Controls.Add(addressLabel);
            bar.Controls.Add(nav);

            var statusStrip = new StatusStrip();
            statusStrip.Items.Add(_status);
            statusStrip.Items.Add(_progress);

            Controls.Add(_web);
            if (_loginMode)
            {
                _loginBar = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = Color.FromArgb(255, 255, 225), Padding = new Padding(8, 6, 8, 6) };
                var info = new Label
                {
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Text = "Melden Sie sich am Portal an. Bente Mail übernimmt die Anmeldung automatisch, sobald der Exchange-Server " +
                           serverUrl.Host + " erreichbar ist. Falls nicht, klicken Sie danach auf „Anmeldung übernehmen“.",
                    Image = IconFactory.Get("user"),
                    ImageAlign = ContentAlignment.MiddleLeft,
                    Padding = new Padding(22, 0, 0, 0)
                };
                var done = new Button { Text = "Anmeldung übernehmen", Dock = DockStyle.Right, Width = 160, FlatStyle = FlatStyle.System };
                done.Click += async (s, e) => await FinishLogin(true);
                _loginBar.Controls.Add(info);
                _loginBar.Controls.Add(done);
                Controls.Add(_loginBar);
            }
            Controls.Add(bar);
            Controls.Add(statusStrip);
            UpdateButtons();
        }

        private CoreWebView2 Core { get { return _web.CoreWebView2; } }

        // ------------------------------------------------------------------
        // WebView2 initialisieren
        // ------------------------------------------------------------------

        /// <summary>Teilt WebView2 mit, wo WebView2Loader.dll für die aktuelle Prozessarchitektur liegt.</summary>
        private static void InitializeLoader()
        {
            if (_loaderInitialized) return;
            _loaderInitialized = true;
            try
            {
                var arch = Environment.Is64BitProcess ? "win-x64" : "win-x86";
                var dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "runtimes", arch, "native");
                if (File.Exists(Path.Combine(dir, "WebView2Loader.dll")))
                    CoreWebView2Environment.SetLoaderDllFolderPath(dir);
            }
            catch
            {
                // Loader liegt evtl. neben der EXE oder wurde bereits geladen
            }
        }

        /// <summary>Gemeinsame Browser-Umgebung; Profil unter %LOCALAPPDATA%\BenteOffice\WebView2.</summary>
        private static Task<CoreWebView2Environment> GetEnvironment()
        {
            if (_environment == null || _environment.IsFaulted)
            {
                InitializeLoader();
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BenteOffice", "WebView2");
                Directory.CreateDirectory(folder);
                var options = new CoreWebView2EnvironmentOptions { Language = "de-DE" };
                _environment = CoreWebView2Environment.CreateAsync(null, folder, options);
            }
            return _environment;
        }

        /// <summary>Prüft, ob die WebView2-Laufzeit (Microsoft Edge) installiert ist.</summary>
        public static bool IsRuntimeAvailable(out string version)
        {
            version = null;
            try
            {
                InitializeLoader();
                version = CoreWebView2Environment.GetAvailableBrowserVersionString();
                return !string.IsNullOrEmpty(version);
            }
            catch
            {
                return false;
            }
        }

        public static void ShowRuntimeMissing(IWin32Window owner)
        {
            if (MessageBox.Show(owner,
                    "Für den integrierten Browser wird die „Microsoft Edge WebView2-Runtime“ benötigt.\n\n" +
                    "Unter Windows 10 und 11 ist sie meist bereits installiert. Soll die Download-Seite von Microsoft geöffnet werden?",
                    "Bente Browser", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            {
                try { System.Diagnostics.Process.Start("https://go.microsoft.com/fwlink/p/?LinkId=2124703"); } catch { }
            }
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                var env = await GetEnvironment();
                await _web.EnsureCoreWebView2Async(env);
            }
            catch (WebView2RuntimeNotFoundException)
            {
                ShowRuntimeMissing(this);
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }
            catch (Exception ex)
            {
                Ui.Error(this, "Der Browser konnte nicht gestartet werden.", ex);
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }

            Core.Settings.IsStatusBarEnabled = false;
            Core.Settings.AreDevToolsEnabled = true;
            Core.NewWindowRequested += (s, a) => { a.Handled = true; Core.Navigate(a.Uri); };
            Core.DocumentTitleChanged += (s, a) => Text = (string.IsNullOrEmpty(Core.DocumentTitle) ? "" : Core.DocumentTitle + " - ") + (_loginMode ? "Anmeldung am Webportal - Bente Browser" : "Bente Browser");
            Core.SourceChanged += (s, a) => { if (!_address.Focused) _address.Text = Core.Source; };
            Core.NavigationStarting += (s, a) =>
            {
                _progress.Visible = true;
                _status.Text = "Seite wird geladen: " + a.Uri;
            };
            Core.NavigationCompleted += async (s, a) =>
            {
                _progress.Visible = false;
                _status.Text = a.IsSuccess ? "Fertig" : "Die Seite konnte nicht geladen werden (" + a.WebErrorStatus + ").";
                UpdateButtons();
                if (_loginMode) await CheckLogin();
            };
            Navigate(_homeUrl);
        }

        public void Navigate(string url)
        {
            if (Core == null || string.IsNullOrWhiteSpace(url)) return;
            url = url.Trim();
            if (!url.Contains("://") && !url.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
                url = (url.Contains(".") && !url.Contains(" ")) ? "https://" + url : "https://www.bing.com/search?q=" + Uri.EscapeDataString(url);
            try { Core.Navigate(url); }
            catch (Exception ex) { _status.Text = "Ungültige Adresse: " + ex.Message; }
        }

        private void UpdateButtons()
        {
            _back.Enabled = Core != null && Core.CanGoBack;
            _forward.Enabled = Core != null && Core.CanGoForward;
        }

        // ------------------------------------------------------------------
        // Anmeldemodus
        // ------------------------------------------------------------------

        private async Task CheckLogin()
        {
            if (_finishing || Core == null) return;
            Uri current;
            if (!Uri.TryCreate(Core.Source, UriKind.Absolute, out current)) return;
            bool onServer = string.Equals(current.Host, _serverUrl.Host, StringComparison.OrdinalIgnoreCase);
            if (!onServer) { _leftServerHost = true; return; }

            var cookies = await Core.CookieManager.GetCookiesAsync(_serverUrl.GetLeftPart(UriPartial.Authority) + "/");
            bool ok;
            if (_requiredCookies.Length > 0)
                ok = _requiredCookies.All(n => cookies.Any(c => string.Equals(c.Name, n, StringComparison.OrdinalIgnoreCase)));
            else
                ok = _leftServerHost && cookies.Count > 0; // zur Anmeldeseite umgeleitet und zurückgekehrt
            if (ok) await FinishLogin(false);
        }

        private async Task FinishLogin(bool manual)
        {
            if (Core == null || _finishing) return;
            _finishing = true;
            try
            {
                var list = await Core.CookieManager.GetCookiesAsync(_serverUrl.GetLeftPart(UriPartial.Authority) + "/");
                var result = new List<Cookie>();
                foreach (var c in list)
                {
                    try
                    {
                        var domain = string.IsNullOrEmpty(c.Domain) ? _serverUrl.Host : c.Domain;
                        var ck = new Cookie(c.Name, c.Value, string.IsNullOrEmpty(c.Path) ? "/" : c.Path, domain)
                        {
                            Secure = c.IsSecure,
                            HttpOnly = c.IsHttpOnly
                        };
                        if (!c.IsSession && c.Expires > DateTime.Now) ck.Expires = c.Expires;
                        result.Add(ck);
                    }
                    catch
                    {
                        // Cookie mit ungewöhnlichem Format überspringen
                    }
                }
                if (result.Count == 0)
                {
                    if (manual)
                        Ui.Info(this, "Für " + _serverUrl.Host + " wurden noch keine Cookies gesetzt.\n\nBitte schließen Sie zuerst die Anmeldung im Portal ab.");
                    _finishing = false;
                    return;
                }
                CapturedCookies = result;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                _finishing = false;
                Ui.Error(this, "Die Anmeldedaten konnten nicht übernommen werden.", ex);
            }
        }

        /// <summary>Löscht alle Cookies des integrierten Browsers (Abmelden vom Portal).</summary>
        public static async Task ClearBrowserCookies()
        {
            using (var f = new BrowserForm("about:blank") { Opacity = 0, ShowInTaskbar = false })
            {
                f.Show();
                for (int i = 0; i < 50 && f.Core == null; i++) await Task.Delay(100);
                if (f.Core != null) f.Core.CookieManager.DeleteAllCookies();
                f.Close();
            }
        }
    }
}
