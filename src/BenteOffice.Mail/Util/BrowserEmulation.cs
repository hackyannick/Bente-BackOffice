using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace BenteOffice.Mail.Util
{
    /// <summary>
    /// Das WebBrowser-Steuerelement läuft standardmäßig im IE7-Modus. Für eine korrekte Darstellung
    /// moderner HTML-Mails wird für dieses Programm der IE11-Modus aktiviert (nur HKCU, keine Adminrechte nötig).
    /// </summary>
    internal static class BrowserEmulation
    {
        public static void Enable()
        {
            try
            {
                var exe = Path.GetFileName(Process.GetCurrentProcess().MainModule.FileName);
                using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION"))
                    if (key != null) key.SetValue(exe, 11001, RegistryValueKind.DWord);
            }
            catch (Exception)
            {
                // nicht kritisch
            }
        }
    }
}
