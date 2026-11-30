using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common.Theming;

namespace BenteOffice.Text
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            ThemeManager.Initialize();
            BenteOffice.Common.Controls.SplashScreen.Start("Bente Text", "app_text");
            var context = new TextAppContext(args);
            BenteOffice.Common.Controls.SplashScreen.CloseWhenIdle();
            Application.Run(context);
        }
    }

    /// <summary>
    /// Jedes Dokument erhält wie in Word 2003 ein eigenes Fenster;
    /// das Programm endet, wenn das letzte Fenster geschlossen wird.
    /// </summary>
    public class TextAppContext : ApplicationContext
    {
        private readonly List<DocumentForm> _forms = new List<DocumentForm>();

        public static TextAppContext Current { get; private set; }

        public TextAppContext(string[] args)
        {
            Current = this;
            var files = (args ?? new string[0]).Where(a => !string.IsNullOrWhiteSpace(a) && File.Exists(a)).ToList();
            if (files.Count == 0) NewDocument(null, true);
            else foreach (var f in files) NewDocument(Path.GetFullPath(f), false);
        }

        public IList<DocumentForm> Forms { get { return _forms.AsReadOnly(); } }

        public DocumentForm NewDocument(string path, bool showTaskPane)
        {
            var form = new DocumentForm(showTaskPane && TextSettings.Instance.ShowTaskPane);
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
        public void Open(string path, DocumentForm requester)
        {
            path = Path.GetFullPath(path);
            var existing = _forms.FirstOrDefault(f => string.Equals(f.FilePath, path, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                existing.Activate();
                return;
            }
            if (requester != null && requester.IsPristine)
                requester.LoadDocument(path);
            else
                NewDocument(path, false);
        }

        public void ExitAll()
        {
            foreach (var f in _forms.ToList())
            {
                f.Close();
                if (!f.IsDisposed && f.Visible) return; // Benutzer hat abgebrochen
            }
        }
    }
}
