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

        // ------------------------------------------------------------------
        // WebView2Loader.dll selbst laden
        // ------------------------------------------------------------------
        // Schlägt das interne Laden der WebView2-Bibliothek fehl, greift Windows auf irgendeine
        // WebView2Loader.dll im Suchpfad zurück (z. B. eine 32-Bit-Datei eines anderen Programms)
        // -> BadImageFormatException. Deshalb wird die passende Datei vorab mit vollem Pfad geladen.

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string name);

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern uint GetModuleFileName(IntPtr module, System.Text.StringBuilder name, int size);

        private const uint LOAD_WITH_ALTERED_SEARCH_PATH = 0x00000008;
        private static bool _loaderPrepared;
        private static string _loaderInfo = "";

        private static string ProcessArch
        {
            get
            {
                try
                {
                    switch (System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture)
                    {
                        case System.Runtime.InteropServices.Architecture.X86: return "x86";
                        case System.Runtime.InteropServices.Architecture.Arm64: return "arm64";
                        default: return Environment.Is64BitProcess ? "x64" : "x86";
                    }
                }
                catch { return Environment.Is64BitProcess ? "x64" : "x86"; }
            }
        }

        /// <summary>Prozessorarchitektur einer DLL laut PE-Kopf.</summary>
        private static string DllMachine(string path)
        {
            try
            {
                using (var fs = File.OpenRead(path))
                using (var br = new BinaryReader(fs))
                {
                    fs.Seek(0x3C, SeekOrigin.Begin);
                    var pe = br.ReadInt32();
                    fs.Seek(pe + 4, SeekOrigin.Begin);
                    var m = br.ReadUInt16();
                    return m == 0x14C ? "x86" : m == 0x8664 ? "x64" : m == 0xAA64 ? "arm64" : "0x" + m.ToString("X");
                }
            }
            catch (Exception ex) { return "nicht lesbar (" + ex.Message + ")"; }
        }

        private static void PrepareLoader()
        {
            if (_loaderPrepared) return;
            _loaderPrepared = true;
            var arch = ProcessArch;
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var dir = Path.Combine(baseDir, "runtimes", "win-" + arch, "native");
            var path = Path.Combine(dir, "WebView2Loader.dll");
            var info = new List<string> { "Prozess " + arch };

            // Falsche Dateien im Suchpfad protokollieren (häufigste Ursache für BadImageFormatException)
            try
            {
                var dirs = new List<string> { baseDir, Environment.SystemDirectory, Environment.CurrentDirectory };
                dirs.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'));
                foreach (var d in dirs.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    string f;
                    try { f = Path.Combine(d.Trim().Trim('"'), "WebView2Loader.dll"); } catch { continue; }
                    if (File.Exists(f)) info.Add("im Suchpfad: " + f + " (" + DllMachine(f) + ")");
                }
            }
            catch { }

            if (!File.Exists(path))
            {
                info.Add("FEHLT: " + path);
                // Ersatz: passende Datei direkt im Programmordner
                var alt = Path.Combine(baseDir, "WebView2Loader.dll");
                if (File.Exists(alt) && DllMachine(alt) == arch) { path = alt; dir = baseDir.TrimEnd('\\'); info.Add("verwende " + alt); }
            }
            if (!File.Exists(path))
            {
                info.Add("kein passender WebView2Loader (" + arch + ") – bitte Bente Office neu installieren");
            }
            else
            {
                info.Add("Loader " + path + " (" + DllMachine(path) + ")");
                var h = LoadLibraryEx(path, IntPtr.Zero, LOAD_WITH_ALTERED_SEARCH_PATH);
                if (h == IntPtr.Zero)
                {
                    int err = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                    info.Add("LoadLibrary fehlgeschlagen: Fehler " + err + " – " + new System.ComponentModel.Win32Exception(err).Message);
                }
                else
                {
                    info.Add("geladen");
                    try { CoreWebView2Environment.SetLoaderDllFolderPath(dir); } catch (Exception ex) { info.Add("SetLoaderDllFolderPath: " + ex.Message); }
                }
            }
            try
            {
                var mod = GetModuleHandle("WebView2Loader.dll");
                if (mod != IntPtr.Zero)
                {
                    var sb = new System.Text.StringBuilder(1024);
                    GetModuleFileName(mod, sb, sb.Capacity);
                    info.Add("aktives Modul: " + sb);
                }
            }
            catch { }
            _loaderInfo = string.Join("; ", info);
            Log("WebView2Loader: " + _loaderInfo);
        }

        private static string LogPath { get { return Path.Combine(AppPaths.DataDirectory, "webview2.log"); } }

        /// <summary>Protokoll für die Fehlersuche (%APPDATA%\BenteOffice\webview2.log).</summary>
        private static void Log(string text)
        {
            try
            {
                var fi = new FileInfo(LogPath);
                if (fi.Exists && fi.Length > 512 * 1024) fi.Delete();
                File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + Environment.NewLine);
            }
            catch { }
        }

        private static string Describe(Exception ex)
        {
            var parts = new List<string>();
            for (var e = ex; e != null; e = e.InnerException)
                parts.Add(e.GetType().Name + " (0x" + e.HResult.ToString("X8") + "): " + e.Message);
            var top = ex.StackTrace ?? "";
            var firstFrame = top.Split('\n').FirstOrDefault(l => l.Trim().Length > 0);
            return string.Join(" -> ", parts) + (firstFrame != null ? " [" + firstFrame.Trim() + "]" : "");
        }

        private static string Environment64Info
        {
            get
            {
                string arch;
                try { arch = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(); } catch { arch = Environment.Is64BitProcess ? "64-Bit" : "32-Bit"; }
                return "Prozess " + arch + ", Windows " + Environment.OSVersion.Version + ", Ordner " + AppDomain.CurrentDomain.BaseDirectory;
            }
        }

        /// <summary>Gemeinsame Browser-Umgebung; Profil unter %LOCALAPPDATA%\BenteOffice\WebView2.</summary>
        private static Task<CoreWebView2Environment> GetEnvironment()
        {
            if (_environment == null || _environment.IsFaulted || _environment.IsCanceled)
            {
                PrepareLoader();
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BenteOffice", "WebView2");
                Directory.CreateDirectory(folder);
                Log("Browser-Umgebung wird erstellt. " + Environment64Info + ", Profil " + folder);
                var options = new CoreWebView2EnvironmentOptions { Language = "de-DE" };
                _environment = CoreWebView2Environment.CreateAsync(null, folder, options);
            }
            return _environment;
        }

        /// <summary>Installierte WebView2-Version laut Registrierung (unabhängig von der Bibliothek).</summary>
        private static string RegistryRuntimeVersion()
        {
            const string key = @"Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
            var candidates = new[]
            {
                new { Hive = Microsoft.Win32.RegistryHive.LocalMachine, View = Microsoft.Win32.RegistryView.Registry32, Path = @"SOFTWARE\" + key },
                new { Hive = Microsoft.Win32.RegistryHive.LocalMachine, View = Microsoft.Win32.RegistryView.Registry64, Path = @"SOFTWARE\" + key },
                new { Hive = Microsoft.Win32.RegistryHive.CurrentUser, View = Microsoft.Win32.RegistryView.Default, Path = @"Software\" + key }
            };
            foreach (var c in candidates)
            {
                try
                {
                    using (var root = Microsoft.Win32.RegistryKey.OpenBaseKey(c.Hive, c.View))
                    using (var k = root.OpenSubKey(c.Path))
                    {
                        var pv = k != null ? k.GetValue("pv") as string : null;
                        if (!string.IsNullOrEmpty(pv) && pv != "0.0.0.0") return pv;
                    }
                }
                catch { }
            }
            return null;
        }

        private static string _lastError;

        /// <summary>
        /// Prüft, ob die WebView2-Laufzeit (Microsoft Edge) vorhanden ist. Gibt nur dann false zurück,
        /// wenn sie sicher fehlt; bei anderen Fehlern wird der Start trotzdem versucht, damit die
        /// eigentliche Fehlermeldung sichtbar wird.
        /// </summary>
        public static bool IsRuntimeAvailable(out string version)
        {
            version = null;
            _lastError = null;
            var regVersion = RegistryRuntimeVersion();
            PrepareLoader();
            try
            {
                version = CoreWebView2Environment.GetAvailableBrowserVersionString();
                Log("WebView2-Version laut Bibliothek: " + (version ?? "(leer)") + ", laut Registrierung: " + (regVersion ?? "(keine)") + ". " + Environment64Info);
                if (!string.IsNullOrEmpty(version)) return true;
                version = regVersion;
                return regVersion != null;
            }
            catch (WebView2RuntimeNotFoundException ex)
            {
                Log("WebView2 laut Bibliothek nicht gefunden: " + Describe(ex) + ". Registrierung: " + (regVersion ?? "(keine)"));
                _lastError = Describe(ex);
                version = regVersion;
                // Registrierung meldet eine Installation: trotzdem versuchen (Fehler wird dann angezeigt)
                return regVersion != null;
            }
            catch (Exception ex)
            {
                // z. B. WebView2Loader.dll nicht ladbar – nicht als "fehlt" melden, sondern Start versuchen
                Log("Fehler bei der WebView2-Prüfung: " + Describe(ex) + ". Registrierung: " + (regVersion ?? "(keine)") + ". " + Environment64Info);
                _lastError = Describe(ex);
                version = regVersion;
                return true;
            }
        }

        public static void ShowRuntimeMissing(IWin32Window owner)
        {
            var text = "Für den integrierten Browser wird die „Microsoft Edge WebView2-Runtime“ benötigt; sie wurde nicht gefunden.\n\n";
            if (_lastError != null) text += "Technische Angabe: " + _lastError + "\n\n";
            text += "Soll die Download-Seite von Microsoft geöffnet werden?\n\n(Protokoll: " + LogPath + ")";
            if (MessageBox.Show(owner, text, "Bente Browser", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            {
                try { System.Diagnostics.Process.Start("https://go.microsoft.com/fwlink/p/?LinkId=2124703"); } catch { }
            }
        }

        private static void ShowStartError(IWin32Window owner, Exception ex)
        {
            Log("Browser konnte nicht gestartet werden: " + Describe(ex) + ". " + Environment64Info);
            MessageBox.Show(owner,
                "Der integrierte Browser konnte nicht gestartet werden.\n\n" + Describe(ex) +
                "\n\nInstallierte WebView2-Version laut Registrierung: " + (RegistryRuntimeVersion() ?? "keine") +
                "\n\nLoader: " + _loaderInfo +
                "\n\nProtokoll: " + LogPath,
                "Bente Browser", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                var env = await GetEnvironment();
                await _web.EnsureCoreWebView2Async(env);
            }
            catch (WebView2RuntimeNotFoundException ex)
            {
                _lastError = Describe(ex);
                Log("Start: WebView2 nicht gefunden: " + _lastError);
                if (RegistryRuntimeVersion() != null) ShowStartError(this, ex);
                else ShowRuntimeMissing(this);
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }
            catch (Exception ex)
            {
                ShowStartError(this, ex);
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }
            Log("Browser gestartet (WebView2 " + _web.CoreWebView2.Environment.BrowserVersionString + ").");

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
