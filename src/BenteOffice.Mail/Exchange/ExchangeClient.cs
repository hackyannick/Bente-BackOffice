using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using BenteOffice.Common;
using Microsoft.Exchange.WebServices.Data;

namespace BenteOffice.Mail.Exchange
{
    public enum FolderKind { Mail, Calendar, Contacts, Tasks, Notes, Other }

    /// <summary>Ein Ordner im Postfach (Baumknoten).</summary>
    public class MailFolderInfo
    {
        public FolderId Id { get; set; }
        public string UniqueId { get; set; }
        public string ParentUniqueId { get; set; }
        public string DisplayName { get; set; }
        public int UnreadCount { get; set; }
        public int TotalCount { get; set; }
        public string FolderClass { get; set; }
        public WellKnownFolderName? WellKnown { get; set; }
        public List<MailFolderInfo> Children { get; private set; }
        public MailFolderInfo Parent { get; set; }
        public bool IsRoot { get; set; }

        public MailFolderInfo() { Children = new List<MailFolderInfo>(); }

        public FolderKind Kind
        {
            get
            {
                var c = FolderClass ?? "";
                if (c.Length == 0 || c.StartsWith("IPF.Note", StringComparison.OrdinalIgnoreCase)) return FolderKind.Mail;
                if (c.StartsWith("IPF.Appointment", StringComparison.OrdinalIgnoreCase)) return FolderKind.Calendar;
                if (c.StartsWith("IPF.Contact", StringComparison.OrdinalIgnoreCase)) return FolderKind.Contacts;
                if (c.StartsWith("IPF.Task", StringComparison.OrdinalIgnoreCase)) return FolderKind.Tasks;
                if (c.StartsWith("IPF.StickyNote", StringComparison.OrdinalIgnoreCase)) return FolderKind.Notes;
                return FolderKind.Other;
            }
        }

        public IEnumerable<MailFolderInfo> Descendants()
        {
            foreach (var c in Children)
            {
                yield return c;
                foreach (var d in c.Descendants()) yield return d;
            }
        }

        public override string ToString() { return DisplayName; }
    }

    /// <summary>Zusammenfassung einer Nachricht für die Nachrichtenliste.</summary>
    public class MessageSummary
    {
        public Item Raw { get; set; }
        public ItemId Id { get { return Raw.Id; } }
        public string Subject { get; set; }
        public string FromName { get; set; }
        public string FromAddress { get; set; }
        public string DisplayTo { get; set; }
        public DateTime Received { get; set; }
        public DateTime Sent { get; set; }
        public bool IsRead { get; set; }
        public bool HasAttachments { get; set; }
        public Importance Importance { get; set; }
        public int Size { get; set; }
        public string ItemClass { get; set; }
        public int FlagStatus { get; set; }
        public int LastVerb { get; set; }

        public bool IsMeeting { get { return ItemClass != null && ItemClass.StartsWith("IPM.Schedule.Meeting", StringComparison.OrdinalIgnoreCase); } }
    }

    /// <summary>
    /// Kapselt die Verbindung zu Exchange 2010 über die Exchange Web Services (EWS Managed API 2.2).
    /// Alle Methoden sind blockierend und sollten im Hintergrund aufgerufen werden.
    /// </summary>
    public class ExchangeClient
    {
        // MAPI-Eigenschaften, die in Exchange 2010 nicht als EWS-Eigenschaft verfügbar sind
        public static readonly ExtendedPropertyDefinition PrFlagStatus = new ExtendedPropertyDefinition(0x1090, MapiPropertyType.Integer);
        public static readonly ExtendedPropertyDefinition PrFlagCompleteTime = new ExtendedPropertyDefinition(0x1091, MapiPropertyType.SystemTime);
        public static readonly ExtendedPropertyDefinition PrFlagIcon = new ExtendedPropertyDefinition(0x1095, MapiPropertyType.Integer);
        public static readonly ExtendedPropertyDefinition PrLastVerbExecuted = new ExtendedPropertyDefinition(0x1081, MapiPropertyType.Integer);
        public static readonly ExtendedPropertyDefinition PrAttrHidden = new ExtendedPropertyDefinition(0x10F4, MapiPropertyType.Boolean);
        public static readonly ExtendedPropertyDefinition PidLidFlagRequest = new ExtendedPropertyDefinition(DefaultExtendedPropertySet.Common, 0x8530, MapiPropertyType.String);

        private static bool _ignoreCertErrors;
        private static bool _networkConfigured;

        public ExchangeService Service { get; private set; }
        public AccountSettings Account { get; private set; }
        public string MailboxDisplayName { get; private set; }
        public ExchangeVersion Version { get; private set; }
        public Dictionary<WellKnownFolderName, string> WellKnownIds { get; private set; }

        public ExchangeClient(AccountSettings account)
        {
            Account = account;
            WellKnownIds = new Dictionary<WellKnownFolderName, string>();
        }

        // ------------------------------------------------------------------
        // Verbindung
        // ------------------------------------------------------------------

        public static void ConfigureNetwork(bool ignoreCertificateErrors)
        {
            _ignoreCertErrors = ignoreCertificateErrors;
            if (_networkConfigured) return;
            _networkConfigured = true;
            // Exchange 2010 auf Windows Server 2008 (R2) spricht oft nur TLS 1.0 – alle Versionen zulassen.
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls12;
            ServicePointManager.Expect100Continue = false;
            ServicePointManager.ServerCertificateValidationCallback = ValidateCertificate;
        }

        private static bool ValidateCertificate(object sender, X509Certificate certificate, X509Chain chain, SslPolicyErrors errors)
        {
            if (errors == SslPolicyErrors.None) return true;
            return _ignoreCertErrors;
        }

        private static ExchangeVersion ToEws(ServerVersionChoice v)
        {
            switch (v)
            {
                case ServerVersionChoice.Exchange2010: return ExchangeVersion.Exchange2010;
                case ServerVersionChoice.Exchange2010SP1: return ExchangeVersion.Exchange2010_SP1;
                case ServerVersionChoice.Exchange2013: return ExchangeVersion.Exchange2013;
                default: return ExchangeVersion.Exchange2010_SP2;
            }
        }

        private static ServerVersionChoice FromEws(ExchangeVersion v)
        {
            switch (v)
            {
                case ExchangeVersion.Exchange2010: return ServerVersionChoice.Exchange2010;
                case ExchangeVersion.Exchange2010_SP1: return ServerVersionChoice.Exchange2010SP1;
                case ExchangeVersion.Exchange2013: return ServerVersionChoice.Exchange2013;
                default: return ServerVersionChoice.Exchange2010SP2;
            }
        }

        private ExchangeService CreateService(ExchangeVersion version, Uri url)
        {
            var s = new ExchangeService(version, TimeZoneInfo.Local)
            {
                UserAgent = "BenteMail/1.0",
                Timeout = 120000,
                PreAuthenticate = false
            };
            // Anmeldeverfahren: "Automatisch" = Negotiate, nach Kerberos-Fehler ("kein Domänencontroller") NTLM
            // "Automatisch" nach Kerberos-Fehler: alles außer Negotiate erlauben (NTLM oder Basic,
            // je nachdem was der Server bzw. ein vorgeschalteter Proxy anbietet).
            string[] schemes = null;
            if (Account.AuthMethod == AuthChoice.Ntlm) schemes = new[] { "NTLM" };
            else if (Account.AuthMethod == AuthChoice.Basic) schemes = new[] { "Basic" };
            else if (Account.NtlmFallback) schemes = new[] { "NTLM", "Basic" };

            // Basic nach der ersten erfolgreichen Anmeldung gleich mitsenden (spart je Anfrage
            // eine 401-Rückfrage); für NTLM/Negotiate ignoriert .NET diese Einstellung.
            s.PreAuthenticate = true;

            if (Account.UseWindowsCredentials)
            {
                // Mit der Windows-Anmeldung ist nur NTLM/Negotiate möglich (kein Kennwort für Basic)
                if (schemes != null && schemes.Contains("NTLM")) s.Credentials = new WebCredentials(new SchemeCredentials(CredentialCache.DefaultNetworkCredentials, "NTLM"));
                else s.UseDefaultCredentials = true;
            }
            else
            {
                string user = Account.UserName, domain = Account.Domain;
                if (string.IsNullOrEmpty(user)) user = Account.EmailAddress;
                var bs = user.IndexOf('\\');
                if (bs > 0 && string.IsNullOrEmpty(domain))
                {
                    domain = user.Substring(0, bs);
                    user = user.Substring(bs + 1);
                }
                var nc = string.IsNullOrEmpty(domain)
                    ? new NetworkCredential(user, Account.Password ?? "")
                    : new NetworkCredential(user, Account.Password ?? "", domain);
                s.Credentials = schemes == null ? new WebCredentials(nc) : new WebCredentials(new SchemeCredentials(nc, schemes));
            }
            if (Account.EnableTrace)
            {
                s.TraceListener = new FileTraceListener(Path.Combine(AppPaths.DataDirectory, "ews-trace.log"));
                s.TraceFlags = TraceFlags.EwsRequest | TraceFlags.EwsResponse | TraceFlags.AutodiscoverRequest | TraceFlags.AutodiscoverResponse | TraceFlags.AutodiscoverConfiguration;
                s.TraceEnabled = true;
            }
            if (Account.PreAuthEnabled)
            {
                // Sitzungs-Cookies des Webportals mitsenden (NGINX/Ory lässt sonst nichts durch)
                s.CookieContainer = PreAuth.Container;
            }
            if (url != null) s.Url = url;
            return s;
        }

        /// <summary>Verbindet mit Exchange (Autodiscover oder feste URL) und ermittelt die Serverversion.</summary>
        public void Connect(Action<string> progress = null)
        {
            try
            {
                ConnectCore(progress);
            }
            catch (Exception ex) when (Account.AuthMethod == AuthChoice.Auto && !Account.NtlmFallback && IsNoAuthorityError(ex))
            {
                // Negotiate wollte Kerberos nutzen, der Domänencontroller der Exchange-Domäne ist aber
                // nicht erreichbar (z. B. Zugriff von außen über einen Proxy) -> wie Outlook auf NTLM ausweichen
                Report(progress, "Kerberos nicht möglich – Anmeldung mit NTLM ...");
                Account.NtlmFallback = true;
                Service = null;
                ConnectCore(progress);
            }
        }

        /// <summary>SEC_E_NO_AUTHENTICATING_AUTHORITY: kein Domänencontroller für die Anmeldung erreichbar.</summary>
        public static bool IsNoAuthorityError(Exception ex)
        {
            for (var e = ex; e != null; e = e.InnerException)
            {
                var w = e as System.ComponentModel.Win32Exception;
                if (w != null && (w.NativeErrorCode == unchecked((int)0x80090311) || w.ErrorCode == unchecked((int)0x80090311))) return true;
                if (e.HResult == unchecked((int)0x80090311)) return true;
                var m = e.Message ?? "";
                if (m.IndexOf("Domänencontroller", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    m.IndexOf("domain controller", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    m.IndexOf("authority could be contacted", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    m.IndexOf("Autorität", StringComparison.OrdinalIgnoreCase) >= 0 && m.IndexOf("Authentifizierung", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private void ConnectCore(Action<string> progress)
        {
            ConfigureNetwork(Account.IgnoreCertificateErrors);

            Uri url = null;
            bool fromCache = false;
            if (!string.IsNullOrWhiteSpace(Account.EwsUrl))
            {
                url = NormalizeEwsUrl(Account.EwsUrl);
                fromCache = Account.UseAutodiscover;
            }
            if (url == null) url = Autodiscover(progress);

            try
            {
                ConnectTo(url, progress);
            }
            catch (Exception ex) when (fromCache && !IsAuthError(ex))
            {
                // zwischengespeicherte URL ungültig geworden – AutoErmittlung erneut ausführen
                url = Autodiscover(progress);
                ConnectTo(url, progress);
            }

            Report(progress, "Ordner werden geladen ...");
            LoadWellKnownIds();
            MailboxDisplayName = Account.DisplayName;
            if (string.IsNullOrEmpty(MailboxDisplayName))
            {
                try
                {
                    var res = Service.ResolveName(Account.EmailAddress, ResolveNameSearchLocation.DirectoryOnly, false);
                    if (res.Count > 0 && !string.IsNullOrEmpty(res[0].Mailbox.Name)) MailboxDisplayName = res[0].Mailbox.Name;
                }
                catch { }
            }
            if (string.IsNullOrEmpty(MailboxDisplayName)) MailboxDisplayName = Account.EmailAddress;
        }

        private Uri Autodiscover(Action<string> progress)
        {
            Report(progress, "Server wird gesucht (AutoErmittlung) ...");
            var probe = CreateService(ExchangeVersion.Exchange2010, null);
            probe.AutodiscoverUrl(Account.EmailAddress, u => u.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
            Account.EwsUrl = probe.Url.ToString();
            return probe.Url;
        }

        private void ConnectTo(Uri url, Action<string> progress)
        {
            Report(progress, "Anmeldung an " + url.Host + " ...");
            if (Account.Version != ServerVersionChoice.Auto)
            {
                var fixedVersion = ToEws(Account.Version);
                var s = CreateService(fixedVersion, url);
                try
                {
                    Folder.Bind(s, WellKnownFolderName.Inbox, PropertySet.IdOnly);
                }
                catch (Exception ex) when (IsVersionError(ex))
                {
                    throw new InvalidOperationException("Der Server unterstützt die eingestellte Exchange-Version nicht. Wählen Sie in den Kontoeinstellungen \"Automatisch erkennen\".", ex);
                }
                Service = s;
                Version = fixedVersion;
                return;
            }

            // Automatisch: mit der kleinsten Version anmelden (versteht jeder Exchange 2010) und die
            // tatsächliche Serverversion aus der Antwort lesen: 14.0 = RTM, 14.1 = SP1, 14.2/14.3 = SP2/SP3.
            var probe = CreateService(ExchangeVersion.Exchange2010, url);
            Folder.Bind(probe, WellKnownFolderName.Inbox, PropertySet.IdOnly);
            var info = probe.ServerInfo;
            ExchangeVersion detected = ExchangeVersion.Exchange2010;
            if (info != null)
            {
                if (info.MajorVersion > 14) detected = ExchangeVersion.Exchange2010_SP2;
                else if (info.MajorVersion == 14 && info.MinorVersion >= 2) detected = ExchangeVersion.Exchange2010_SP2;
                else if (info.MajorVersion == 14 && info.MinorVersion == 1) detected = ExchangeVersion.Exchange2010_SP1;
            }
            Service = detected == ExchangeVersion.Exchange2010 ? probe : CreateService(detected, url);
            Version = detected;
            Account.DetectedVersion = FromEws(detected);
        }

        private static bool IsAuthError(Exception ex)
        {
            for (var e = ex; e != null; e = e.InnerException)
            {
                var we = e as WebException;
                var resp = we != null ? we.Response as HttpWebResponse : null;
                if (resp != null && (resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden)) return true;
                if (e.Message.Contains("(401)") || e.Message.Contains("(403)")) return true;
            }
            return false;
        }

        private static void Report(Action<string> p, string text) { if (p != null) p(text); }

        public static Uri NormalizeEwsUrl(string input)
        {
            var s = input.Trim();
            if (!s.Contains("://")) s = "https://" + s;
            var u = new Uri(s);
            if (u.AbsolutePath == "/" || u.AbsolutePath.Length == 0)
                u = new Uri(u, "/EWS/Exchange.asmx");
            return u;
        }

        private static bool IsVersionError(Exception ex)
        {
            var sre = ex as ServiceResponseException;
            if (sre != null && sre.ErrorCode == ServiceError.ErrorInvalidServerVersion) return true;
            if (ex is ServiceVersionException) return true;
            if (sre != null && sre.ErrorCode == ServiceError.ErrorSchemaValidation) return true;
            var msg = ex.ToString();
            return msg.IndexOf("InvalidServerVersion", StringComparison.OrdinalIgnoreCase) >= 0
                || msg.IndexOf("RequestServerVersion", StringComparison.OrdinalIgnoreCase) >= 0
                || msg.IndexOf("ExchangeVersionType", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static readonly WellKnownFolderName[] KnownFolders =
        {
            WellKnownFolderName.Inbox, WellKnownFolderName.Drafts, WellKnownFolderName.SentItems,
            WellKnownFolderName.DeletedItems, WellKnownFolderName.Outbox, WellKnownFolderName.JunkEmail,
            WellKnownFolderName.Calendar, WellKnownFolderName.Contacts, WellKnownFolderName.Tasks,
            WellKnownFolderName.Notes, WellKnownFolderName.Journal, WellKnownFolderName.MsgFolderRoot
        };

        private void LoadWellKnownIds()
        {
            WellKnownIds.Clear();
            foreach (var wk in KnownFolders)
            {
                try
                {
                    var f = Folder.Bind(Service, wk, PropertySet.IdOnly);
                    WellKnownIds[wk] = f.Id.UniqueId;
                }
                catch
                {
                    // Ordner existiert evtl. nicht (z. B. Junk-E-Mail bei älteren Postfächern)
                }
            }
        }

        public WellKnownFolderName? GetWellKnown(string uniqueId)
        {
            foreach (var kv in WellKnownIds)
                if (kv.Value == uniqueId) return kv.Key;
            return null;
        }

        public FolderId GetFolderId(WellKnownFolderName wk)
        {
            string id;
            return WellKnownIds.TryGetValue(wk, out id) ? new FolderId(id) : new FolderId(wk);
        }

        // ------------------------------------------------------------------
        // Ordner
        // ------------------------------------------------------------------

        /// <summary>Lädt den kompletten Ordnerbaum unterhalb von "Oberste Ebene des Informationsspeichers".</summary>
        public MailFolderInfo LoadFolderTree()
        {
            var root = new MailFolderInfo
            {
                IsRoot = true,
                DisplayName = "Postfach - " + MailboxDisplayName,
                Id = GetFolderId(WellKnownFolderName.MsgFolderRoot),
                WellKnown = WellKnownFolderName.MsgFolderRoot
            };
            string rootId;
            WellKnownIds.TryGetValue(WellKnownFolderName.MsgFolderRoot, out rootId);
            root.UniqueId = rootId;

            var all = new List<MailFolderInfo>();
            var props = new PropertySet(BasePropertySet.IdOnly, FolderSchema.DisplayName, FolderSchema.ParentFolderId,
                FolderSchema.UnreadCount, FolderSchema.TotalCount, FolderSchema.FolderClass, PrAttrHidden);
            int offset = 0;
            while (true)
            {
                var view = new FolderView(500, offset) { Traversal = FolderTraversal.Deep, PropertySet = props };
                var res = Service.FindFolders(root.Id, view);
                foreach (var f in res.Folders)
                {
                    bool hidden;
                    if (f.TryGetProperty(PrAttrHidden, out hidden) && hidden) continue;
                    var info = new MailFolderInfo
                    {
                        Id = f.Id,
                        UniqueId = f.Id.UniqueId,
                        ParentUniqueId = f.ParentFolderId != null ? f.ParentFolderId.UniqueId : null,
                        DisplayName = f.DisplayName,
                        UnreadCount = SafeUnread(f),
                        TotalCount = f.TotalCount,
                        FolderClass = f.FolderClass
                    };
                    info.WellKnown = GetWellKnown(info.UniqueId);
                    all.Add(info);
                }
                if (!res.MoreAvailable) break;
                offset = res.NextPageOffset ?? (offset + res.Folders.Count);
            }

            var byId = all.ToDictionary(f => f.UniqueId);
            foreach (var f in all)
            {
                MailFolderInfo parent;
                if (f.ParentUniqueId != null && byId.TryGetValue(f.ParentUniqueId, out parent)) { parent.Children.Add(f); f.Parent = parent; }
                else { root.Children.Add(f); f.Parent = root; }
            }
            SortChildren(root);
            return root;
        }

        private static int SafeUnread(Folder f)
        {
            try { return f.UnreadCount; } catch { return 0; }
        }

        private static readonly WellKnownFolderName[] DisplayOrder =
        {
            WellKnownFolderName.Inbox, WellKnownFolderName.Drafts, WellKnownFolderName.SentItems, WellKnownFolderName.Outbox,
            WellKnownFolderName.DeletedItems, WellKnownFolderName.JunkEmail, WellKnownFolderName.Calendar,
            WellKnownFolderName.Contacts, WellKnownFolderName.Tasks, WellKnownFolderName.Notes, WellKnownFolderName.Journal
        };

        private static void SortChildren(MailFolderInfo f)
        {
            f.Children.Sort((a, b) =>
            {
                int ia = a.WellKnown.HasValue ? Array.IndexOf(DisplayOrder, a.WellKnown.Value) : -1;
                int ib = b.WellKnown.HasValue ? Array.IndexOf(DisplayOrder, b.WellKnown.Value) : -1;
                if (ia < 0) ia = 100; if (ib < 0) ib = 100;
                if (ia != ib) return ia.CompareTo(ib);
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase);
            });
            foreach (var c in f.Children) SortChildren(c);
        }

        public Dictionary<string, int> LoadUnreadCounts()
        {
            var result = new Dictionary<string, int>();
            var props = new PropertySet(BasePropertySet.IdOnly, FolderSchema.UnreadCount, FolderSchema.TotalCount);
            int offset = 0;
            while (true)
            {
                var view = new FolderView(500, offset) { Traversal = FolderTraversal.Deep, PropertySet = props };
                var res = Service.FindFolders(GetFolderId(WellKnownFolderName.MsgFolderRoot), view);
                foreach (var f in res.Folders) result[f.Id.UniqueId] = SafeUnread(f);
                if (!res.MoreAvailable) break;
                offset = res.NextPageOffset ?? (offset + res.Folders.Count);
            }
            return result;
        }

        public void CreateFolder(FolderId parent, string name, string folderClass)
        {
            var f = new Folder(Service) { DisplayName = name, FolderClass = folderClass ?? "IPF.Note" };
            f.Save(parent);
        }

        public void RenameFolder(FolderId id, string name)
        {
            var f = Folder.Bind(Service, id, PropertySet.IdOnly);
            f.DisplayName = name;
            f.Update();
        }

        public void DeleteFolder(FolderId id)
        {
            var f = Folder.Bind(Service, id, PropertySet.IdOnly);
            f.Delete(DeleteMode.MoveToDeletedItems);
        }

        /// <summary>Leert einen Ordner endgültig (Folder.Empty erst ab Exchange 2010 SP1).</summary>
        public void EmptyFolder(FolderId id)
        {
            try
            {
                if (Version >= ExchangeVersion.Exchange2010_SP1)
                {
                    var f = Folder.Bind(Service, id, PropertySet.IdOnly);
                    f.Empty(DeleteMode.HardDelete, true);
                    return;
                }
            }
            catch (ServiceResponseException) { }

            while (true)
            {
                var res = Service.FindItems(id, new ItemView(200) { PropertySet = PropertySet.IdOnly });
                if (res.Items.Count == 0) break;
                Check(Service.DeleteItems(res.Items.Select(i => i.Id), DeleteMode.HardDelete, SendCancellationsMode.SendToNone, AffectedTaskOccurrence.AllOccurrences));
                if (!res.MoreAvailable) break;
            }
            var sub = Service.FindFolders(id, new FolderView(200) { PropertySet = PropertySet.IdOnly });
            foreach (var f in sub.Folders) f.Delete(DeleteMode.HardDelete);
        }

        // ------------------------------------------------------------------
        // Nachrichten
        // ------------------------------------------------------------------

        private static readonly PropertySet ListProps = new PropertySet(BasePropertySet.IdOnly,
            ItemSchema.Subject, ItemSchema.DateTimeReceived, ItemSchema.DateTimeSent, ItemSchema.HasAttachments,
            ItemSchema.Importance, ItemSchema.Size, ItemSchema.ItemClass, ItemSchema.DisplayTo,
            EmailMessageSchema.From, EmailMessageSchema.IsRead, PrFlagStatus, PrFlagIcon, PrLastVerbExecuted);

        public List<MessageSummary> FindMessages(FolderId folder, int offset, int pageSize, string search, out bool moreAvailable)
        {
            var view = new ItemView(pageSize, offset, OffsetBasePoint.Beginning) { PropertySet = ListProps };
            view.OrderBy.Add(ItemSchema.DateTimeReceived, SortDirection.Descending);
            FindItemsResults<Item> res;
            if (string.IsNullOrWhiteSpace(search))
            {
                res = Service.FindItems(folder, view);
            }
            else
            {
                try
                {
                    // Erweiterte Suche (AQS) – nutzt den Exchange-Suchindex
                    res = Service.FindItems(folder, search, view);
                }
                catch (ServiceResponseException)
                {
                    var filter = new SearchFilter.SearchFilterCollection(LogicalOperator.Or,
                        new SearchFilter.ContainsSubstring(ItemSchema.Subject, search, ContainmentMode.Substring, ComparisonMode.IgnoreCase),
                        new SearchFilter.ContainsSubstring(ItemSchema.DisplayTo, search, ContainmentMode.Substring, ComparisonMode.IgnoreCase),
                        new SearchFilter.ContainsSubstring(ItemSchema.Body, search, ContainmentMode.Substring, ComparisonMode.IgnoreCase));
                    res = Service.FindItems(folder, filter, view);
                }
            }
            moreAvailable = res.MoreAvailable;
            var list = new List<MessageSummary>(res.Items.Count);
            foreach (var it in res.Items) list.Add(ToSummary(it));
            return list;
        }

        public static MessageSummary ToSummary(Item it)
        {
            var s = new MessageSummary { Raw = it };
            s.Subject = TryGet(() => it.Subject) ?? "";
            s.Received = TryGet(() => it.DateTimeReceived);
            s.Sent = TryGet(() => it.DateTimeSent);
            s.HasAttachments = TryGet(() => it.HasAttachments);
            s.Importance = TryGet(() => it.Importance);
            s.Size = TryGet(() => it.Size);
            s.ItemClass = TryGet(() => it.ItemClass);
            s.DisplayTo = TryGet(() => it.DisplayTo);
            s.IsRead = true;
            var msg = it as EmailMessage;
            if (msg != null)
            {
                s.IsRead = TryGet(() => msg.IsRead);
                var from = TryGet(() => msg.From);
                if (from != null)
                {
                    s.FromName = string.IsNullOrEmpty(from.Name) ? from.Address : from.Name;
                    s.FromAddress = from.Address;
                }
            }
            int flag, verb;
            if (it.TryGetProperty(PrFlagStatus, out flag)) s.FlagStatus = flag;
            if (it.TryGetProperty(PrLastVerbExecuted, out verb)) s.LastVerb = verb;
            return s;
        }

        private static T TryGet<T>(Func<T> f)
        {
            try { return f(); } catch { return default(T); }
        }

        /// <summary>Lädt eine Nachricht vollständig (HTML-Text, Empfänger, Anlagen).</summary>
        public Item LoadItem(ItemId id)
        {
            var props = new PropertySet(BasePropertySet.FirstClassProperties) { RequestedBodyType = BodyType.HTML };
            return Item.Bind(Service, id, props);
        }

        public byte[] LoadMime(ItemId id)
        {
            var item = Item.Bind(Service, id, new PropertySet(BasePropertySet.IdOnly, ItemSchema.MimeContent));
            return item.MimeContent.Content;
        }

        /// <summary>
        /// Batch-Aufrufe der EWS werfen bei Fehlern einzelner Elemente keine Ausnahme.
        /// Diese Methode prüft das Ergebnis und meldet Fehler als Ausnahme.
        /// </summary>
        private static void Check<T>(ServiceResponseCollection<T> res) where T : ServiceResponse
        {
            if (res == null || res.OverallResult != ServiceResult.Error) return;
            var errors = res.Where(r => r.Result == ServiceResult.Error).ToList();
            var first = errors.FirstOrDefault();
            var text = first != null ? first.ErrorMessage + " (" + first.ErrorCode + ")" : "Unbekannter Fehler";
            if (errors.Count > 1) text = errors.Count + " Elemente konnten nicht verarbeitet werden. Erster Fehler: " + text;
            throw new InvalidOperationException(text);
        }

        public void SetRead(IEnumerable<MessageSummary> items, bool read)
        {
            var changed = new List<MessageSummary>();
            foreach (var s in items)
            {
                var msg = s.Raw as EmailMessage;
                if (msg == null) continue;
                msg.IsRead = read;
                if (msg.IsDirty) changed.Add(s);
            }
            if (changed.Count == 0) return;
            var res = Service.UpdateItems(changed.Select(c => c.Raw), null, ConflictResolutionMode.AutoResolve, MessageDisposition.SaveOnly, null);
            for (int i = 0; i < changed.Count && i < res.Count; i++)
                if (res[i].Result != ServiceResult.Error) changed[i].IsRead = read;
            Check(res);
        }

        public void MarkAllRead(FolderId folder)
        {
            var filter = new SearchFilter.IsEqualTo(EmailMessageSchema.IsRead, false);
            while (true)
            {
                var res = Service.FindItems(folder, filter, new ItemView(200) { PropertySet = PropertySet.IdOnly });
                var msgs = res.Items.OfType<EmailMessage>().ToList();
                if (msgs.Count == 0) break;
                foreach (var m in msgs) m.IsRead = true;
                Check(Service.UpdateItems(msgs, null, ConflictResolutionMode.AutoResolve, MessageDisposition.SaveOnly, null));
                if (!res.MoreAvailable) break;
            }
        }

        /// <summary>Kennzeichnung: 0 = keine, 1 = erledigt, 2 = zur Nachverfolgung.</summary>
        public void SetFlag(IEnumerable<MessageSummary> items, int status)
        {
            var list = new List<MessageSummary>();
            foreach (var s in items)
            {
                var it = s.Raw;
                if (status == 0)
                {
                    it.RemoveExtendedProperty(PrFlagStatus);
                    it.RemoveExtendedProperty(PrFlagIcon);
                }
                else
                {
                    it.SetExtendedProperty(PrFlagStatus, status);
                    if (status == 2)
                    {
                        it.SetExtendedProperty(PrFlagIcon, 6);
                        it.SetExtendedProperty(PidLidFlagRequest, "Zur Nachverfolgung");
                    }
                    else
                    {
                        it.SetExtendedProperty(PrFlagCompleteTime, DateTime.UtcNow);
                        it.RemoveExtendedProperty(PrFlagIcon);
                    }
                }
                // Unveränderte Elemente (z. B. Kennzeichnung löschen ohne Kennzeichnung) nicht senden –
                // UpdateItems lehnt sonst den ganzen Stapel ab.
                if (it.IsDirty) list.Add(s);
                else s.FlagStatus = status;
            }
            if (list.Count == 0) return;
            var res = Service.UpdateItems(list.Select(x => x.Raw), null, ConflictResolutionMode.AutoResolve, MessageDisposition.SaveOnly, null);
            for (int i = 0; i < list.Count && i < res.Count; i++)
                if (res[i].Result != ServiceResult.Error) list[i].FlagStatus = status;
            Check(res);
        }

        public void Delete(IEnumerable<ItemId> ids, bool permanent)
        {
            var list = ids.ToList();
            if (list.Count == 0) return;
            Check(Service.DeleteItems(list, permanent ? DeleteMode.SoftDelete : DeleteMode.MoveToDeletedItems,
                SendCancellationsMode.SendToNone, AffectedTaskOccurrence.AllOccurrences));
        }

        public void Move(IEnumerable<ItemId> ids, FolderId target)
        {
            var list = ids.ToList();
            if (list.Count > 0) Check(Service.MoveItems(list, target));
        }

        public void Copy(IEnumerable<ItemId> ids, FolderId target)
        {
            var list = ids.ToList();
            if (list.Count > 0) Check(Service.CopyItems(list, target));
        }

        /// <param name="sinceServerTime">Empfangszeit (lokal) der zuletzt gemeldeten Nachricht.</param>
        public List<MessageSummary> FindNewUnread(DateTime sinceServerTime)
        {
            var filter = new SearchFilter.SearchFilterCollection(LogicalOperator.And,
                new SearchFilter.IsEqualTo(EmailMessageSchema.IsRead, false),
                new SearchFilter.IsGreaterThan(ItemSchema.DateTimeReceived, sinceServerTime));
            var view = new ItemView(20) { PropertySet = ListProps };
            view.OrderBy.Add(ItemSchema.DateTimeReceived, SortDirection.Descending);
            var res = Service.FindItems(GetFolderId(WellKnownFolderName.Inbox), filter, view);
            return res.Items.Select(ToSummary).ToList();
        }

        /// <summary>Empfangszeit der neuesten Nachricht im Posteingang (Serverzeit, lokal umgerechnet).</summary>
        public DateTime NewestInboxTime()
        {
            var view = new ItemView(1) { PropertySet = new PropertySet(BasePropertySet.IdOnly, ItemSchema.DateTimeReceived) };
            view.OrderBy.Add(ItemSchema.DateTimeReceived, SortDirection.Descending);
            var res = Service.FindItems(GetFolderId(WellKnownFolderName.Inbox), view);
            return res.Items.Count > 0 ? res.Items[0].DateTimeReceived : DateTime.Now.AddMinutes(-1);
        }

        // ------------------------------------------------------------------
        // Adressbuch
        // ------------------------------------------------------------------

        public List<EmailAddress> ResolveNames(string query, bool directory = true)
        {
            var result = new List<EmailAddress>();
            if (string.IsNullOrWhiteSpace(query)) return result;
            try
            {
                var res = Service.ResolveName(query, directory ? ResolveNameSearchLocation.DirectoryThenContacts : ResolveNameSearchLocation.ContactsOnly, false);
                foreach (var r in res)
                    if (r.Mailbox != null && !string.IsNullOrEmpty(r.Mailbox.Address))
                        result.Add(new EmailAddress(r.Mailbox.Name, r.Mailbox.Address));
            }
            catch (ServiceResponseException ex) when (ex.ErrorCode == ServiceError.ErrorNameResolutionNoResults) { }
            return result;
        }

        // ------------------------------------------------------------------
        // Kalender
        // ------------------------------------------------------------------

        private static readonly PropertySet CalendarProps = new PropertySet(BasePropertySet.IdOnly,
            ItemSchema.Subject, AppointmentSchema.Start, AppointmentSchema.End, AppointmentSchema.Location,
            AppointmentSchema.IsAllDayEvent, AppointmentSchema.LegacyFreeBusyStatus, AppointmentSchema.IsRecurring,
            AppointmentSchema.AppointmentType, AppointmentSchema.IsMeeting, AppointmentSchema.Organizer,
            AppointmentSchema.MyResponseType, ItemSchema.IsReminderSet, ItemSchema.ReminderDueBy,
            ItemSchema.ReminderMinutesBeforeStart, ItemSchema.Importance, ItemSchema.Categories);

        public List<Appointment> FindAppointments(FolderId calendar, DateTime start, DateTime end)
        {
            var result = new List<Appointment>();
            // CalendarView ist auf ca. 1000 Termine begrenzt – bei Bedarf in Abschnitte teilen
            var chunkStart = start;
            while (chunkStart < end)
            {
                var chunkEnd = chunkStart.AddDays(62);
                if (chunkEnd > end) chunkEnd = end;
                var view = new CalendarView(chunkStart, chunkEnd, 1000) { PropertySet = CalendarProps };
                var res = Service.FindAppointments(calendar, view);
                result.AddRange(res.Items);
                chunkStart = chunkEnd;
            }
            return result;
        }

        public Appointment LoadAppointment(ItemId id)
        {
            var props = new PropertySet(BasePropertySet.FirstClassProperties) { RequestedBodyType = BodyType.Text };
            return Appointment.Bind(Service, id, props);
        }

        // ------------------------------------------------------------------
        // Kontakte und Aufgaben
        // ------------------------------------------------------------------

        public List<Contact> FindContacts(FolderId folder)
        {
            var result = new List<Contact>();
            int offset = 0;
            var full = new PropertySet(BasePropertySet.IdOnly, ContactSchema.DisplayName, ContactSchema.FileAs, ContactSchema.GivenName,
                ContactSchema.Surname, ContactSchema.CompanyName, ContactSchema.JobTitle, ContactSchema.Department,
                ContactSchema.EmailAddresses, ContactSchema.PhoneNumbers, ContactSchema.PhysicalAddresses, ContactSchema.BusinessHomePage);
            while (true)
            {
                var view = new ItemView(250, offset) { PropertySet = PropertySet.IdOnly };
                view.OrderBy.Add(ContactSchema.FileAs, SortDirection.Ascending);
                var res = Service.FindItems(folder, view);
                var items = res.Items.ToList();
                if (items.Count > 0)
                {
                    Service.LoadPropertiesForItems(items, full);
                    result.AddRange(items.OfType<Contact>());
                }
                if (!res.MoreAvailable) break;
                offset = res.NextPageOffset ?? (offset + items.Count);
            }
            return result;
        }

        public List<Task> FindTasks(FolderId folder)
        {
            var result = new List<Task>();
            int offset = 0;
            var props = new PropertySet(BasePropertySet.IdOnly, ItemSchema.Subject, TaskSchema.DueDate, TaskSchema.StartDate,
                TaskSchema.Status, TaskSchema.PercentComplete, TaskSchema.IsComplete, ItemSchema.Importance, TaskSchema.CompleteDate,
                ItemSchema.Categories, TaskSchema.Owner);
            while (true)
            {
                var view = new ItemView(250, offset) { PropertySet = props };
                view.OrderBy.Add(TaskSchema.DueDate, SortDirection.Ascending);
                var res = Service.FindItems(folder, view);
                result.AddRange(res.Items.OfType<Task>());
                if (!res.MoreAvailable) break;
                offset = res.NextPageOffset ?? (offset + res.Items.Count);
            }
            return result;
        }

        // ------------------------------------------------------------------
        // Abwesenheit
        // ------------------------------------------------------------------

        public OofSettings GetOof() { return Service.GetUserOofSettings(Account.EmailAddress); }

        public void SetOof(OofSettings settings) { Service.SetUserOofSettings(Account.EmailAddress, settings); }
    }

    /// <summary>
    /// Liefert die Anmeldedaten nur für ein bestimmtes Verfahren (z. B. "NTLM"); für andere vom Server
    /// angebotene Verfahren (Negotiate/Kerberos) gibt es nichts, sodass HttpWebRequest das gewünschte nutzt.
    /// </summary>
    internal class SchemeCredentials : ICredentials
    {
        private readonly NetworkCredential _credential;
        private readonly string[] _schemes;

        public SchemeCredentials(NetworkCredential credential, params string[] schemes)
        {
            _credential = credential;
            _schemes = schemes ?? new string[0];
        }

        public NetworkCredential GetCredential(Uri uri, string authType)
        {
            foreach (var s in _schemes)
                if (string.Equals(authType, s, StringComparison.OrdinalIgnoreCase)) return _credential;
            return null;
        }
    }

    /// <summary>Schreibt das EWS-Protokoll in eine Datei (Fehlersuche).</summary>
    internal class FileTraceListener : ITraceListener
    {
        private readonly string _path;
        private static readonly object Lock = new object();

        public FileTraceListener(string path) { _path = path; }

        public void Trace(string traceType, string traceMessage)
        {
            lock (Lock)
            {
                try { File.AppendAllText(_path, DateTime.Now.ToString("s") + " [" + traceType + "]" + Environment.NewLine + traceMessage + Environment.NewLine); }
                catch { }
            }
        }
    }
}
