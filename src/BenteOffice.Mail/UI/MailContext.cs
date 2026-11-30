using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Mail.Exchange;
using Microsoft.Exchange.WebServices.Data;

namespace BenteOffice.Mail.UI
{
    /// <summary>Gemeinsamer Zustand für alle Fenster des Mail-Programms.</summary>
    public class MailContext
    {
        public MailContext(SettingsStore store, AccountSettings account)
        {
            Store = store;
            Account = account;
            Options = MailOptions.Load(store);
            Nicknames = new NicknameCache(store);
        }

        public SettingsStore Store { get; private set; }
        public AccountSettings Account { get; set; }
        public MailOptions Options { get; set; }
        public ExchangeClient Client { get; set; }
        public NicknameCache Nicknames { get; private set; }

        /// <summary>Wird ausgelöst, wenn sich der Inhalt eines Ordners geändert hat (Senden, Entwurf gespeichert ...).</summary>
        public event EventHandler<FolderChangedEventArgs> FolderChanged;

        public void RaiseFolderChanged(WellKnownFolderName folder)
        {
            var h = FolderChanged;
            if (h != null) h(this, new FolderChangedEventArgs(folder));
        }
    }

    public class FolderChangedEventArgs : EventArgs
    {
        public FolderChangedEventArgs(WellKnownFolderName f) { Folder = f; }
        public WellKnownFolderName Folder { get; private set; }
    }

    /// <summary>Speichert verwendete Adressen für die automatische Vervollständigung (wie die NK2-Datei von Outlook).</summary>
    public class NicknameCache
    {
        private readonly SettingsStore _store;
        private readonly List<string> _entries;

        public NicknameCache(SettingsStore store)
        {
            _store = store;
            _entries = store.GetList("Nicknames").ToList();
        }

        public void Add(EmailAddress a)
        {
            if (a == null || string.IsNullOrEmpty(a.Address) || !a.Address.Contains("@")) return;
            var text = Recipients.Format(a);
            _entries.RemoveAll(e => Recipients.Parse(e).Select(x => x.Address).FirstOrDefault() == a.Address);
            _entries.Insert(0, text);
            while (_entries.Count > 500) _entries.RemoveAt(_entries.Count - 1);
        }

        public void Save()
        {
            _store.SetList("Nicknames", _entries);
            try { _store.Save(); } catch { }
        }

        public IEnumerable<string> Search(string prefix)
        {
            if (string.IsNullOrWhiteSpace(prefix)) return Enumerable.Empty<string>();
            prefix = prefix.Trim();
            return _entries.Where(e => e.IndexOf(prefix, StringComparison.CurrentCultureIgnoreCase) >= 0).Take(12);
        }
    }

    /// <summary>Zerlegt und formatiert Empfängerzeilen ("Max Mustermann &lt;max@firma.de&gt;; anna@firma.de").</summary>
    public static class Recipients
    {
        private static readonly Regex AngleRx = new Regex(@"^\s*""?(?<name>[^""<\[]*?)""?\s*[<\[](?<addr>[^>\]]+)[>\]]\s*$");

        public static string Format(EmailAddress a)
        {
            if (string.IsNullOrEmpty(a.Name) || a.Name == a.Address) return a.Address;
            return a.Name + " <" + a.Address + ">";
        }

        public static string Format(IEnumerable<EmailAddress> list)
        {
            return string.Join("; ", list.Select(Format));
        }

        public static List<string> SplitTokens(string text)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(text)) return result;
            foreach (var part in text.Split(';'))
            {
                var p = part.Trim();
                if (p.Length == 0) continue;
                // "a@x.de, b@y.de" ebenfalls trennen, aber "Mustermann, Max" nicht
                var commaParts = p.Split(',');
                if (commaParts.Length > 1 && commaParts.All(c => c.Contains("@")))
                    result.AddRange(commaParts.Select(c => c.Trim()).Where(c => c.Length > 0));
                else
                    result.Add(p);
            }
            return result;
        }

        /// <summary>Zerlegt ohne Serverzugriff; nicht auflösbare Namen erhalten eine leere Adresse.</summary>
        public static List<EmailAddress> Parse(string text)
        {
            var list = new List<EmailAddress>();
            foreach (var t in SplitTokens(text))
            {
                var m = AngleRx.Match(t);
                if (m.Success) list.Add(new EmailAddress(m.Groups["name"].Value.Trim(), m.Groups["addr"].Value.Trim()));
                else if (t.Contains("@") && !t.Contains(" ")) list.Add(new EmailAddress(t));
                else list.Add(new EmailAddress(t, null));
            }
            return list;
        }

        /// <summary>
        /// Löst Namen ohne E-Mail-Adresse über das Exchange-Adressbuch auf (wie "Namen überprüfen" in Outlook).
        /// Gibt null zurück, wenn der Benutzer abbricht oder ein Name nicht gefunden wurde.
        /// </summary>
        public static List<EmailAddress> Resolve(IWin32Window owner, ExchangeClient client, string text)
        {
            var parsed = Parse(text);
            var result = new List<EmailAddress>();
            foreach (var a in parsed)
            {
                bool legacyDn = !string.IsNullOrEmpty(a.Address) && a.Address.StartsWith("/", StringComparison.Ordinal);
                if (!string.IsNullOrEmpty(a.Address) && !legacyDn) { result.Add(a); continue; }
                // Exchange-interne X.500-Adressen (/O=...) über das Adressbuch in SMTP umwandeln
                var query = legacyDn && !string.IsNullOrEmpty(a.Name) ? a.Name : (legacyDn ? "EX:" + a.Address : a.Name);
                List<EmailAddress> matches;
                try { matches = client.ResolveNames(query); }
                catch (Exception ex) { Ui.Error(owner, "Der Name \"" + a.Name + "\" konnte nicht überprüft werden.", ex); return null; }
                if (matches.Count == 1) { result.Add(matches[0]); continue; }
                if (matches.Count == 0)
                {
                    Ui.Error(owner, "Der Name \"" + a.Name + "\" wurde im Adressbuch nicht gefunden.");
                    return null;
                }
                using (var dlg = new ChooseNameDialog(a.Name, matches))
                {
                    if (dlg.ShowDialog(owner) != DialogResult.OK || dlg.Selected == null) return null;
                    result.Add(dlg.Selected);
                }
            }
            return result;
        }
    }
}
