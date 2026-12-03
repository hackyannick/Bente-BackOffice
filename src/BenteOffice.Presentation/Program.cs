using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common.Theming;
using BenteOffice.Presentation.UI;

namespace BenteOffice.Presentation
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
            {
                try { BenteOffice.Common.Ui.Error(null, "Es ist ein unerwarteter Fehler aufgetreten.", e.Exception); } catch { }
            };
            ThemeManager.Initialize();
            BenteOffice.Common.Controls.SplashScreen.Start("Bente Präsentation", "app_present");
            var context = new PresentationAppContext(args);
            BenteOffice.Common.Controls.SplashScreen.CloseWhenIdle();
            Application.Run(context);
        }
    }

    /// <summary>
    /// Jede Präsentation erhält wie in Office 2003 ein eigenes Fenster;
    /// das Programm endet, wenn das letzte Fenster geschlossen wird.
    /// </summary>
    public class PresentationAppContext : ApplicationContext
    {
        private readonly List<PresentationForm> _forms = new List<PresentationForm>();

        public static PresentationAppContext Current { get; private set; }

        public PresentationAppContext(string[] args)
        {
            Current = this;
            var files = (args ?? new string[0]).Where(a => !string.IsNullOrWhiteSpace(a) && File.Exists(a)).ToList();
            if (files.Count == 0) NewDocument(null, true);
            else foreach (var f in files) NewDocument(Path.GetFullPath(f), false);
        }

        public IList<PresentationForm> Forms { get { return _forms.AsReadOnly(); } }

        public PresentationForm NewDocument(string path, bool first)
        {
            var form = new PresentationForm();
            _forms.Add(form);
            form.FormClosed += (s, e) =>
            {
                _forms.Remove(form);
                if (_forms.Count == 0) ExitThread();
            };
            form.Show();
            if (path != null && !form.LoadDocument(path) && _forms.Count > 1)
                form.Close();
            return form;
        }

        /// <summary>Öffnet eine Datei – in einem leeren, unveränderten Fenster oder in einem neuen.</summary>
        public void Open(string path, PresentationForm requester)
        {
            path = Path.GetFullPath(path);
            var existing = _forms.FirstOrDefault(f => string.Equals(f.FilePath, path, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                existing.Activate();
                return;
            }
            if (requester != null && requester.IsPristine) requester.LoadDocument(path);
            else NewDocument(path, false);
        }

        public void ExitAll()
        {
            foreach (var f in _forms.ToList())
            {
                f.Close();
                if (!f.IsDisposed && f.Visible) return;
            }
        }
    }
}
