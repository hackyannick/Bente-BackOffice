using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Calc.UI;
using BenteOffice.Common;
using BenteOffice.Common.Theming;

namespace BenteOffice.Calc
{
    internal static class Program
    {
        private static CalcContext _context;

        public static readonly SettingsStore Settings = new SettingsStore("tabelle");
        public static readonly RecentFiles Recent = new RecentFiles(Settings);

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            ThemeManager.Initialize();
            BenteOffice.Common.Controls.SplashScreen.Start("Bente Tabelle", "app_calc");
            Application.ThreadException += (s, e) => Ui.Error(null, "Ein unerwarteter Fehler ist aufgetreten.", e.Exception);

            _context = new CalcContext();
            var files = args.Where(a => !string.IsNullOrWhiteSpace(a)).ToList();
            if (files.Count == 0) OpenWindow(null);
            foreach (var f in files) OpenWindow(f);
            if (_context.Windows.Count == 0) OpenWindow(null);
            BenteOffice.Common.Controls.SplashScreen.CloseWhenIdle();
            Application.Run(_context);
        }

        public static IList<WorkbookForm> Windows { get { return _context.Windows; } }

        /// <summary>Öffnet ein neues Arbeitsmappenfenster (optional mit Datei).</summary>
        public static WorkbookForm OpenWindow(string path)
        {
            var f = new WorkbookForm();
            if (path != null && !f.LoadFile(path))
            {
                f.Dispose();
                return null;
            }
            _context.Show(f);
            return f;
        }

        public static void ExitAll()
        {
            foreach (var w in _context.Windows.ToList())
            {
                w.Close();
                if (!w.IsDisposed && w.Visible) return; // Abbruch durch Benutzer
            }
        }

        private sealed class CalcContext : ApplicationContext
        {
            public readonly List<WorkbookForm> Windows = new List<WorkbookForm>();

            public void Show(WorkbookForm f)
            {
                Windows.Add(f);
                f.FormClosed += (s, e) =>
                {
                    Windows.Remove(f);
                    if (Windows.Count == 0) ExitThread();
                };
                f.Show();
                f.Activate();
            }
        }
    }
}
