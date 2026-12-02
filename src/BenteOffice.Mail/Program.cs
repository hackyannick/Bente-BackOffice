using System;
using System.Threading;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Common.Controls;
using BenteOffice.Common.Theming;
using BenteOffice.Mail.Exchange;
using BenteOffice.Mail.UI;
using BenteOffice.Mail.Util;

namespace BenteOffice.Mail
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) => Ui.Error(null, "Unerwarteter Fehler.", e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                MessageBox.Show("Schwerer Fehler: " + e.ExceptionObject, "Bente Mail", MessageBoxButtons.OK, MessageBoxIcon.Error);

            bool createdNew;
            using (var mutex = new Mutex(true, "BenteOffice.Mail.SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("Bente Mail ist bereits geöffnet.", "Bente Mail", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                ThemeManager.Initialize();
                SplashScreen.Start("Bente Mail", "app_mail");
                BrowserEmulation.Enable();

                var store = new SettingsStore("mail");
                var account = AccountSettings.Load(store);
                PreAuth.Load(store);
                if (!account.IsConfigured)
                {
                    SplashScreen.Close();
                    using (var dlg = new AccountDialog(account, true, store))
                    {
                        if (dlg.ShowDialog() != DialogResult.OK) return;
                        account = dlg.Account;
                        account.Save(store);
                    }
                }

                string mailto = null;
                if (args.Length > 0 && args[0].StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) mailto = args[0];

                var form = new MainForm(store, account, mailto);
                SplashScreen.CloseWhenIdle();
                Application.Run(form);
            }
        }
    }
}
