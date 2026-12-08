using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Xml;
using BenteOffice.Common;

namespace BenteOffice.Mail.Exchange
{
    /// <summary>
    /// Vorab-Anmeldung über ein Webportal (z. B. Ory Kratos/Oathkeeper vor NGINX):
    /// Die nach der Anmeldung im integrierten Browser gesetzten Sitzungs-Cookies werden hier
    /// gehalten, mit jeder EWS-Anfrage mitgesendet und verschlüsselt (DPAPI) gespeichert.
    /// </summary>
    public static class PreAuth
    {
        private const string StoreKey = "PreAuth.Cookies";
        private static CookieContainer _container = new CookieContainer();
        private static readonly object Lock = new object();

        /// <summary>Gemeinsamer Cookie-Speicher für alle EWS-Anfragen (wird von Set-Cookie-Antworten aktualisiert).</summary>
        public static CookieContainer Container { get { return _container; } }

        /// <summary>Adresse des Exchange-Servers (für das Auslesen der aktuellen Cookies).</summary>
        public static Uri ServerUrl { get; set; }

        public static void Load(SettingsStore store)
        {
            lock (Lock)
            {
                _container = new CookieContainer();
                var raw = store.GetSecret(StoreKey);
                if (string.IsNullOrEmpty(raw)) return;
                foreach (var line in raw.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = line.Split('\t');
                    if (p.Length < 7) continue;
                    try
                    {
                        var c = new Cookie(Unescape(p[0]), Unescape(p[1]), p[3], p[2]) { Secure = p[5] == "1", HttpOnly = p[6] == "1" };
                        long ticks;
                        if (long.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks) && ticks > 0)
                        {
                            c.Expires = new DateTime(ticks, DateTimeKind.Utc).ToLocalTime();
                            if (c.Expires <= DateTime.Now) continue;
                        }
                        _container.Add(c);
                    }
                    catch
                    {
                        // ungültigen Eintrag überspringen
                    }
                }
            }
        }

        /// <summary>Speichert die aktuellen Cookies (auch Sitzungs-Cookies, damit ein Neustart keine neue Anmeldung erfordert).</summary>
        public static void Save(SettingsStore store)
        {
            var sb = new StringBuilder();
            foreach (var c in AllCookies())
            {
                if (c.Expired) continue;
                long ticks = c.Expires == DateTime.MinValue ? 0 : c.Expires.ToUniversalTime().Ticks;
                sb.Append(Escape(c.Name)).Append('\t').Append(Escape(c.Value)).Append('\t').Append(c.Domain).Append('\t')
                  .Append(string.IsNullOrEmpty(c.Path) ? "/" : c.Path).Append('\t').Append(ticks.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(c.Secure ? "1" : "0").Append('\t').Append(c.HttpOnly ? "1" : "0").Append('\n');
            }
            store.SetSecret(StoreKey, sb.Length == 0 ? null : sb.ToString());
            try { store.Save(); } catch { }
        }

        /// <summary>Ersetzt alle Cookies durch die aus dem Browser übernommenen.</summary>
        public static void Set(IEnumerable<Cookie> cookies)
        {
            lock (Lock)
            {
                var c = new CookieContainer();
                foreach (var ck in cookies)
                {
                    try { c.Add(ck); } catch { }
                }
                _container = c;
            }
        }

        public static void Clear(SettingsStore store)
        {
            lock (Lock) _container = new CookieContainer();
            store.SetSecret(StoreKey, null);
            try { store.Save(); } catch { }
        }

        public static int CountFor(Uri url)
        {
            if (url == null) return 0;
            try { return _container.GetCookies(url).Count; } catch { return 0; }
        }

        /// <summary>Alle Cookies des Containers (CookieContainer bietet dafür keine öffentliche Methode).</summary>
        public static List<Cookie> AllCookies()
        {
            var result = new List<Cookie>();
            try
            {
                var table = (System.Collections.Hashtable)typeof(CookieContainer).InvokeMember("m_domainTable",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.GetField | System.Reflection.BindingFlags.Instance, null, _container, null);
                foreach (var value in table.Values)
                {
                    var list = (System.Collections.SortedList)value.GetType().InvokeMember("m_list",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.GetField | System.Reflection.BindingFlags.Instance, null, value, null);
                    foreach (CookieCollection col in list.Values)
                        foreach (Cookie c in col) result.Add(c);
                }
            }
            catch
            {
                result.Clear();
            }
            if (result.Count == 0 && ServerUrl != null)
            {
                try { foreach (Cookie c in _container.GetCookies(ServerUrl)) result.Add(c); } catch { }
            }
            return result;
        }

        /// <summary>
        /// Erkennt, ob ein Fehler darauf hindeutet, dass der vorgeschaltete Proxy (NGINX/Ory) die Anfrage
        /// abgewiesen oder auf eine Anmeldeseite umgeleitet hat.
        /// </summary>
        public static bool IsPortalBlock(Exception ex)
        {
            // Kerberos/Domänencontroller-Fehler kommt von Windows, nicht vom Portal
            if (ExchangeClient.IsNoAuthorityError(ex)) return false;
            for (var e = ex; e != null; e = e.InnerException)
            {
                var we = e as WebException;
                var resp = we != null ? we.Response as HttpWebResponse : null;
                if (resp != null)
                {
                    int code = (int)resp.StatusCode;
                    if (code == 302 || code == 303 || code == 307 || code == 403) return true;
                    if (code == 401)
                    {
                        // Exchange schickt bei 401 immer WWW-Authenticate (Anmeldung fehlgeschlagen).
                        // Ein 401 ohne diesen Header stammt vom Gate (z. B. nginx "@gate_expired").
                        string auth = null;
                        try { auth = resp.Headers["WWW-Authenticate"]; } catch { }
                        return string.IsNullOrEmpty(auth);
                    }
                }
                if (e is XmlException) return true;
                var m = e.Message ?? "";
                if (m.Contains("(302)") || m.Contains("(303)") || m.Contains("(307)") || m.Contains("(403)") ||
                    m.IndexOf("gate_session_expired", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    m.IndexOf("valid XML", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("gültige XML", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    m.IndexOf("Content type", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("text/html", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    m.IndexOf("application/json", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static string Escape(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\n", "\\n"); }

        private static string Unescape(string s)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    sb.Append(n == 't' ? '\t' : n == 'n' ? '\n' : n);
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }
    }
}
