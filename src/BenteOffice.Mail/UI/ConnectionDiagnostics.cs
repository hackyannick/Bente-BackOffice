using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Common.Controls;
using BenteOffice.Common.Icons;
using BenteOffice.Mail.Exchange;

namespace BenteOffice.Mail.UI
{
    /// <summary>
    /// Verbindungsdiagnose: schickt Testanfragen an den Exchange-Server (ohne Anmeldung, Basic, NTLM,
    /// Negotiate) und protokolliert Status, angebotene Anmeldeverfahren und Antwort-Header.
    /// Damit lässt sich erkennen, ob ein vorgeschalteter Proxy (NGINX/Ory) die Anmeldung verhindert.
    /// </summary>
    public static class ConnectionDiagnostics
    {
        private const string SoapGetInbox =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
            "<soap:Envelope xmlns:soap=\"http://schemas.xmlsoap.org/soap/envelope/\" xmlns:t=\"http://schemas.microsoft.com/exchange/services/2006/types\" xmlns:m=\"http://schemas.microsoft.com/exchange/services/2006/messages\">" +
            "<soap:Header><t:RequestServerVersion Version=\"Exchange2010\"/></soap:Header>" +
            "<soap:Body><m:GetFolder><m:FolderShape><t:BaseShape>IdOnly</t:BaseShape></m:FolderShape>" +
            "<m:FolderIds><t:DistinguishedFolderId Id=\"inbox\"/></m:FolderIds></m:GetFolder></soap:Body></soap:Envelope>";

        public static string Run(AccountSettings a)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Bente Mail – Verbindungsdiagnose " + DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss"));
            sb.AppendLine("Version " + typeof(ConnectionDiagnostics).Assembly.GetName().Version);
            ExchangeClient.ConfigureNetwork(a.IgnoreCertificateErrors);

            Uri ews;
            try { ews = ExchangeClient.NormalizeEwsUrl(string.IsNullOrWhiteSpace(a.EwsUrl) ? "" : a.EwsUrl); }
            catch { sb.AppendLine("Keine gültige EWS-URL eingetragen."); return sb.ToString(); }

            string user = a.UserName, domain = a.Domain;
            if (string.IsNullOrEmpty(user)) user = a.EmailAddress;
            var bs = user.IndexOf('\\');
            if (bs > 0 && string.IsNullOrEmpty(domain)) { domain = user.Substring(0, bs); user = user.Substring(bs + 1); }
            var nc = string.IsNullOrEmpty(domain) ? new NetworkCredential(user, a.Password ?? "") : new NetworkCredential(user, a.Password ?? "", domain);

            sb.AppendLine("EWS-URL: " + ews);
            sb.AppendLine("Benutzer: " + (string.IsNullOrEmpty(domain) ? "" : domain + "\\") + user + (a.UseWindowsCredentials ? " (Windows-Anmeldung)" : ""));
            sb.AppendLine("Portal-Anmeldung: " + (a.PreAuthEnabled ? "ein, " + PreAuth.CountFor(ews) + " Cookie(s) für " + ews.Host + (PreAuth.CountFor(ews) > 0 ? " (" + string.Join(", ", PreAuth.Container.GetCookies(ews).Cast<Cookie>().Select(c => c.Name)) + ")" : "") : "aus"));
            sb.AppendLine();

            Probe(sb, "1) EWS ohne Anmeldung", ews, "POST", null, null, a);
            Probe(sb, "2) EWS mit Basic", ews, "POST", nc, "Basic", a);
            Probe(sb, "3) EWS mit NTLM", ews, "POST", nc, "NTLM", a);
            Probe(sb, "4) EWS mit Negotiate", ews, "POST", nc, "Negotiate", a);
            Probe(sb, "5) OWA (GET /owa/)", new Uri(ews, "/owa/"), "GET", null, null, a);

            sb.AppendLine("Hinweise zur Auswertung:");
            sb.AppendLine("- \"WWW-Authenticate\" bei 1) zeigt, welche Verfahren beim Client ankommen. Fehlt NTLM/Negotiate, filtert der Proxy den Header.");
            sb.AppendLine("- Kommt bei 2) wieder 401 mit \"Basic\" im Header, erreicht das Kennwort Exchange nicht (Proxy ersetzt den Authorization-Header) oder es ist falsch.");
            sb.AppendLine("- Kein \"Basic\" in WWW-Authenticate: Standardauthentifizierung ist für das EWS-Verzeichnis nicht aktiviert.");
            sb.AppendLine("- Scheitert nur 3)/4): NTLM/Kerberos braucht eine dauerhafte Verbindung; NGINX benötigt dafür keepalive zum Upstream bzw. NGINX Plus \"ntlm\".");
            sb.AppendLine("- \"Server: nginx\" ohne IIS-Header (X-Powered-By/X-FEServer) bedeutet: die Antwort stammt vom Proxy, nicht von Exchange.");
            sb.AppendLine("- 404 bei EWS: Der Pfad ist im Proxy gesperrt (Blockliste). 401 ohne WWW-Authenticate: die Gate-Sitzung fehlt oder ist abgelaufen.");
            return sb.ToString();
        }

        private static void Probe(StringBuilder sb, string title, Uri url, string method, NetworkCredential nc, string scheme, AccountSettings a)
        {
            sb.AppendLine("== " + title);
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = method;
                req.AllowAutoRedirect = false;
                req.Timeout = 30000;
                req.UserAgent = "BenteMail-Diagnose/1.0";
                req.KeepAlive = true;
                req.UnsafeAuthenticatedConnectionSharing = scheme == "NTLM";
                if (a.PreAuthEnabled) req.CookieContainer = PreAuth.Container;
                if (nc != null)
                {
                    if (scheme == "Basic")
                    {
                        // Basic direkt mitsenden (ohne vorherige 401-Rückfrage)
                        var raw = (string.IsNullOrEmpty(nc.Domain) ? "" : nc.Domain + "\\") + nc.UserName + ":" + nc.Password;
                        req.Headers[HttpRequestHeader.Authorization] = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(raw));
                    }
                    else
                    {
                        req.Credentials = new SchemeCredentials(a.UseWindowsCredentials ? CredentialCache.DefaultNetworkCredentials : nc, scheme);
                    }
                }
                if (method == "POST")
                {
                    req.ContentType = "text/xml; charset=utf-8";
                    var body = Encoding.UTF8.GetBytes(SoapGetInbox);
                    req.ContentLength = body.Length;
                    using (var s = req.GetRequestStream()) s.Write(body, 0, body.Length);
                }
                HttpWebResponse resp;
                try { resp = (HttpWebResponse)req.GetResponse(); }
                catch (WebException we) when (we.Response is HttpWebResponse) { resp = (HttpWebResponse)we.Response; }
                using (resp) Describe(sb, resp);
            }
            catch (Exception ex)
            {
                sb.AppendLine("   Fehler: " + Flatten(ex));
            }
            sb.AppendLine();
        }

        private static void Describe(StringBuilder sb, HttpWebResponse resp)
        {
            sb.AppendLine("   Status: " + (int)resp.StatusCode + " " + resp.StatusDescription);
            foreach (var h in new[] { "Server", "X-Powered-By", "X-FEServer", "X-BEServer", "X-AspNet-Version", "Location", "Content-Type", "Connection", "Proxy-Support", "Persistent-Auth" })
            {
                var v = resp.Headers[h];
                if (!string.IsNullOrEmpty(v)) sb.AppendLine("   " + h + ": " + v);
            }
            var auth = resp.Headers.GetValues("WWW-Authenticate");
            if (auth != null && auth.Length > 0)
                foreach (var v in auth) sb.AppendLine("   WWW-Authenticate: " + (v.Length > 60 ? v.Substring(0, 60) + "…" : v));
            else if ((int)resp.StatusCode == 401) sb.AppendLine("   WWW-Authenticate: (keiner – wird vom Proxy entfernt?)");
            var cookies = resp.Headers.GetValues("Set-Cookie");
            if (cookies != null) sb.AppendLine("   Set-Cookie: " + string.Join(", ", cookies.Select(c => c.Split('=')[0])));
            try
            {
                using (var s = resp.GetResponseStream())
                using (var r = new StreamReader(s ?? Stream.Null))
                {
                    var text = r.ReadToEnd();
                    if ((int)resp.StatusCode == 200 && text.Contains("NoError")) sb.AppendLine("   Ergebnis: Exchange-Antwort erfolgreich (Posteingang gefunden).");
                    else if (text.Length > 0)
                    {
                        var snippet = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ");
                        if (snippet.Length > 200) snippet = snippet.Substring(0, 200) + "…";
                        sb.AppendLine("   Inhalt: " + snippet);
                    }
                }
            }
            catch { }
        }

        private static string Flatten(Exception ex)
        {
            var parts = new List<string>();
            for (var e = ex; e != null; e = e.InnerException) if (!parts.Contains(e.Message)) parts.Add(e.Message);
            return string.Join(" -> ", parts);
        }

        /// <summary>Zeigt den Bericht mit "Kopieren" und speichert ihn unter %APPDATA%\BenteOffice\diagnose.txt.</summary>
        public static void Show(IWin32Window owner, string report)
        {
            var path = Path.Combine(AppPaths.DataDirectory, "diagnose.txt");
            try { File.WriteAllText(path, report, new UTF8Encoding(true)); } catch { }
            using (var f = new OfficeForm { Text = "Verbindungsdiagnose", ClientSize = new Size(760, 560), ShowInTaskbar = false, Icon = IconFactory.GetIcon("app_mail") })
            {
                var box = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, Font = new Font("Consolas", 9f), Text = report.Replace("\n", "\r\n").Replace("\r\r\n", "\r\n"), BackColor = Color.White };
                var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 38, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(4) };
                var close = new Button { Text = "Schließen", DialogResult = DialogResult.OK, Width = 90 };
                var copy = new Button { Text = "In Zwischenablage kopieren", AutoSize = true };
                copy.Click += (s, e) => { try { Clipboard.SetText(box.Text); } catch { } };
                bar.Controls.Add(close); bar.Controls.Add(copy);
                bar.Controls.Add(new Label { Text = "Gespeichert unter " + path, AutoSize = true, Margin = new Padding(3, 9, 12, 0), ForeColor = Color.DimGray });
                f.Controls.Add(box); f.Controls.Add(bar);
                f.AcceptButton = close;
                f.ShowDialog(owner);
            }
        }
    }
}
