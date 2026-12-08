using BenteOffice.Common;

namespace BenteOffice.Mail.Exchange
{
    public enum ServerVersionChoice
    {
        /// <summary>Automatisch erkennen (SP2 → SP1 → RTM).</summary>
        Auto = 0,
        Exchange2010 = 1,
        Exchange2010SP1 = 2,
        Exchange2010SP2 = 3,
        Exchange2013 = 4
    }

    /// <summary>Anmeldeverfahren gegenüber Exchange (IIS).</summary>
    public enum AuthChoice
    {
        /// <summary>Negotiate (Kerberos/NTLM); ist kein Domänencontroller erreichbar, automatisch NTLM.</summary>
        Auto = 0,
        Ntlm = 1,
        /// <summary>Standardauthentifizierung – nur über HTTPS verwenden.</summary>
        Basic = 2
    }

    /// <summary>Kontoeinstellungen für die Exchange-Verbindung (gespeichert in %APPDATA%\BenteOffice\mail.xml).</summary>
    public class AccountSettings
    {
        public string EmailAddress { get; set; }
        public string DisplayName { get; set; }
        public string UserName { get; set; }
        public string Domain { get; set; }
        public string Password { get; set; }
        public bool UseWindowsCredentials { get; set; }
        public bool UseAutodiscover { get; set; }
        public string EwsUrl { get; set; }
        public bool IgnoreCertificateErrors { get; set; }
        public ServerVersionChoice Version { get; set; }
        public bool EnableTrace { get; set; }

        public AuthChoice AuthMethod { get; set; }
        /// <summary>Wurde bei "Automatisch" bereits auf NTLM ausgewichen (kein Domänencontroller erreichbar)?</summary>
        public bool NtlmFallback { get; set; }

        /// <summary>Vor dem Zugriff auf Exchange am Webportal anmelden (z. B. Ory vor NGINX).</summary>
        public bool PreAuthEnabled { get; set; }
        /// <summary>Startadresse der Portal-Anmeldung (leer = https://&lt;Server&gt;/owa/).</summary>
        public string PreAuthUrl { get; set; }
        /// <summary>Optional: Cookie-Namen, die eine erfolgreiche Anmeldung kennzeichnen (kommagetrennt).</summary>
        public string PreAuthCookieNames { get; set; }

        /// <summary>Die tatsächlich ermittelte Version (für schnelleren Start).</summary>
        public ServerVersionChoice DetectedVersion { get; set; }

        public bool IsConfigured
        {
            get { return !string.IsNullOrEmpty(EmailAddress) && (UseAutodiscover || !string.IsNullOrEmpty(EwsUrl)); }
        }

        public static AccountSettings Load(SettingsStore s)
        {
            return new AccountSettings
            {
                EmailAddress = s.Get("Account.Email"),
                DisplayName = s.Get("Account.DisplayName"),
                UserName = s.Get("Account.User"),
                Domain = s.Get("Account.Domain"),
                Password = s.GetSecret("Account.Password"),
                UseWindowsCredentials = s.GetBool("Account.UseWindowsCredentials"),
                UseAutodiscover = s.GetBool("Account.Autodiscover", true),
                EwsUrl = s.Get("Account.EwsUrl"),
                IgnoreCertificateErrors = s.GetBool("Account.IgnoreCertErrors"),
                Version = (ServerVersionChoice)s.GetInt("Account.Version", 0),
                DetectedVersion = (ServerVersionChoice)s.GetInt("Account.DetectedVersion", 0),
                EnableTrace = s.GetBool("Account.Trace"),
                AuthMethod = (AuthChoice)s.GetInt("Account.AuthMethod", 0),
                NtlmFallback = s.GetBool("Account.NtlmFallback"),
                PreAuthEnabled = s.GetBool("Account.PreAuth"),
                PreAuthUrl = s.Get("Account.PreAuthUrl"),
                PreAuthCookieNames = s.Get("Account.PreAuthCookies")
            };
        }

        public void Save(SettingsStore s)
        {
            s.Set("Account.Email", EmailAddress);
            s.Set("Account.DisplayName", DisplayName);
            s.Set("Account.User", UserName);
            s.Set("Account.Domain", Domain);
            s.SetSecret("Account.Password", Password);
            s.SetBool("Account.UseWindowsCredentials", UseWindowsCredentials);
            s.SetBool("Account.Autodiscover", UseAutodiscover);
            s.Set("Account.EwsUrl", EwsUrl);
            s.SetBool("Account.IgnoreCertErrors", IgnoreCertificateErrors);
            s.SetInt("Account.Version", (int)Version);
            s.SetInt("Account.DetectedVersion", (int)DetectedVersion);
            s.SetBool("Account.Trace", EnableTrace);
            s.SetInt("Account.AuthMethod", (int)AuthMethod);
            s.SetBool("Account.NtlmFallback", NtlmFallback);
            s.SetBool("Account.PreAuth", PreAuthEnabled);
            s.Set("Account.PreAuthUrl", PreAuthUrl);
            s.Set("Account.PreAuthCookies", PreAuthCookieNames);
            s.Save();
        }

        public AccountSettings Clone()
        {
            return (AccountSettings)MemberwiseClone();
        }
    }

    /// <summary>Allgemeine Programmeinstellungen des Mail-Programms.</summary>
    public class MailOptions
    {
        public int PollMinutes { get; set; }
        public int MarkReadSeconds { get; set; }
        public bool BlockExternalImages { get; set; }
        public bool ShowDesktopAlert { get; set; }
        public string SignatureHtml { get; set; }
        public bool SignatureOnReplies { get; set; }
        public string ComposeFont { get; set; }
        public int ComposeFontSizePt { get; set; }
        public bool ReadingPaneBottom { get; set; }
        public bool ConfirmDelete { get; set; }
        public bool EmptyDeletedOnExit { get; set; }

        public static MailOptions Load(SettingsStore s)
        {
            return new MailOptions
            {
                PollMinutes = s.GetInt("Options.PollMinutes", 5),
                MarkReadSeconds = s.GetInt("Options.MarkReadSeconds", 2),
                BlockExternalImages = s.GetBool("Options.BlockExternalImages", true),
                ShowDesktopAlert = s.GetBool("Options.DesktopAlert", true),
                SignatureHtml = s.Get("Options.Signature", ""),
                SignatureOnReplies = s.GetBool("Options.SignatureOnReplies", true),
                ComposeFont = s.Get("Options.ComposeFont", "Arial"),
                ComposeFontSizePt = s.GetInt("Options.ComposeFontSize", 10),
                ReadingPaneBottom = s.GetBool("Options.ReadingPaneBottom", false),
                ConfirmDelete = s.GetBool("Options.ConfirmDelete", false),
                EmptyDeletedOnExit = s.GetBool("Options.EmptyDeletedOnExit", false)
            };
        }

        public void Save(SettingsStore s)
        {
            s.SetInt("Options.PollMinutes", PollMinutes);
            s.SetInt("Options.MarkReadSeconds", MarkReadSeconds);
            s.SetBool("Options.BlockExternalImages", BlockExternalImages);
            s.SetBool("Options.DesktopAlert", ShowDesktopAlert);
            s.Set("Options.Signature", SignatureHtml);
            s.SetBool("Options.SignatureOnReplies", SignatureOnReplies);
            s.Set("Options.ComposeFont", ComposeFont);
            s.SetInt("Options.ComposeFontSize", ComposeFontSizePt);
            s.SetBool("Options.ReadingPaneBottom", ReadingPaneBottom);
            s.SetBool("Options.ConfirmDelete", ConfirmDelete);
            s.SetBool("Options.EmptyDeletedOnExit", EmptyDeletedOnExit);
            s.Save();
        }
    }
}
