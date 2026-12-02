using System;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Mail.Exchange;

namespace BenteOffice.Mail.UI
{
    /// <summary>Ablauf der Portal-Anmeldung (Ory o. ä.) vor dem Exchange-Zugriff.</summary>
    public static class PortalLogin
    {
        /// <summary>Basisadresse des Exchange-Servers, für die die Cookies gelten müssen.</summary>
        public static Uri ServerRoot(AccountSettings a)
        {
            Uri u;
            if (!string.IsNullOrWhiteSpace(a.EwsUrl))
            {
                try { u = ExchangeClient.NormalizeEwsUrl(a.EwsUrl); return new Uri(u.GetLeftPart(UriPartial.Authority) + "/"); } catch { }
            }
            if (!string.IsNullOrWhiteSpace(a.PreAuthUrl) && Uri.TryCreate(a.PreAuthUrl.Trim(), UriKind.Absolute, out u))
                return new Uri(u.GetLeftPart(UriPartial.Authority) + "/");
            return null;
        }

        public static string StartUrl(AccountSettings a, Uri server)
        {
            return string.IsNullOrWhiteSpace(a.PreAuthUrl) ? new Uri(server, "/owa/").ToString() : a.PreAuthUrl.Trim();
        }

        /// <summary>Öffnet den Anmeldebrowser. Gibt true zurück, wenn Cookies übernommen wurden.</summary>
        public static bool Login(IWin32Window owner, AccountSettings a, SettingsStore store)
        {
            var server = ServerRoot(a);
            if (server == null)
            {
                Ui.Error(owner, "Für die Portal-Anmeldung wird die Adresse des Exchange-Servers benötigt.\n\nBitte tragen Sie in den Kontoeinstellungen den Server bzw. die EWS-URL ein.");
                return false;
            }
            string version;
            if (!BrowserForm.IsRuntimeAvailable(out version))
            {
                BrowserForm.ShowRuntimeMissing(owner);
                return false;
            }
            var names = (a.PreAuthCookieNames ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            using (var f = new BrowserForm(StartUrl(a, server), server, names))
            {
                if (f.ShowDialog(owner) != DialogResult.OK || f.CapturedCookies == null || f.CapturedCookies.Count == 0) return false;
                PreAuth.Set(f.CapturedCookies);
                PreAuth.ServerUrl = server;
                if (store != null) PreAuth.Save(store);
                return true;
            }
        }

        /// <summary>Gespeicherte Cookies für den Server vorhanden?</summary>
        public static bool HasSession(AccountSettings a)
        {
            var server = ServerRoot(a);
            return server != null && PreAuth.CountFor(server) > 0;
        }
    }
}
