using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace BenteOffice.Common.Theming
{
    /// <summary>Steuerelemente und Formulare, die auf Farbschema-Wechsel reagieren.</summary>
    public interface IThemeable
    {
        void ApplyTheme(OfficeTheme theme);
    }

    /// <summary>
    /// Verwaltet das aktive Farbschema. Das Schema wird unter %APPDATA%\BenteOffice gespeichert
    /// und zwischen allen gleichzeitig laufenden Bente-Office-Programmen synchronisiert.
    /// </summary>
    public static class ThemeManager
    {
        private static OfficeTheme _current = OfficeTheme.Blue;
        private static FileSystemWatcher _watcher;
        private static SynchronizationContext _ui;
        private static bool _initialized;

        public static event EventHandler ThemeChanged;

        public static OfficeTheme Current { get { return _current; } }

        private static string ThemeFile { get { return Path.Combine(AppPaths.DataDirectory, "theme.txt"); } }

        /// <summary>Einmal beim Programmstart aufrufen (nach Application.EnableVisualStyles).</summary>
        public static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            _current = OfficeTheme.FromKey(ReadKey());
            ToolStripManager.VisualStylesEnabled = false;
            ToolStripManager.Renderer = new OfficeRenderer(_current);

            try
            {
                _watcher = new FileSystemWatcher(AppPaths.DataDirectory, "theme.txt");
                _watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size;
                _watcher.Changed += OnFileChanged;
                _watcher.Created += OnFileChanged;
                _watcher.EnableRaisingEvents = true;
            }
            catch
            {
                // Synchronisierung ist optional
            }
        }

        private static string ReadKey()
        {
            for (int i = 0; i < 3; i++)
            {
                try
                {
                    if (File.Exists(ThemeFile)) return File.ReadAllText(ThemeFile).Trim();
                    return null;
                }
                catch (IOException) { Thread.Sleep(50); }
                catch { return null; }
            }
            return null;
        }

        private static void OnFileChanged(object sender, FileSystemEventArgs e)
        {
            _ui.Post(_ =>
            {
                var t = OfficeTheme.FromKey(ReadKey());
                if (t != _current) SetTheme(t, false);
            }, null);
        }

        public static void SetTheme(OfficeTheme theme)
        {
            SetTheme(theme, true);
        }

        private static void SetTheme(OfficeTheme theme, bool persist)
        {
            if (theme == null) return;
            _current = theme;
            if (persist)
            {
                try { File.WriteAllText(ThemeFile, theme.Key); } catch { }
            }
            ToolStripManager.Renderer = new OfficeRenderer(theme);
            foreach (Form f in Application.OpenForms)
            {
                Apply(f);
                f.Invalidate(true);
            }
            var h = ThemeChanged;
            if (h != null) h(null, EventArgs.Empty);
        }

        /// <summary>Wendet das aktuelle Schema rekursiv auf ein Steuerelement an.</summary>
        public static void Apply(Control root)
        {
            if (root == null) return;
            var themeable = root as IThemeable;
            if (themeable != null) themeable.ApplyTheme(_current);

            var ts = root as ToolStrip;
            if (ts != null)
            {
                ts.RenderMode = ToolStripRenderMode.ManagerRenderMode;
                ts.Invalidate();
            }
            var tsc = root as ToolStripContainer;
            if (tsc != null)
            {
                tsc.TopToolStripPanel.BackColor = _current.MenuBarEnd;
            }
            var tsp = root as ToolStripPanel;
            if (tsp != null) tsp.RenderMode = ToolStripRenderMode.ManagerRenderMode;

            foreach (Control c in root.Controls) Apply(c);
        }

        /// <summary>Registriert ein Formular: Schema wird jetzt und bei jedem Wechsel angewendet.</summary>
        public static void Register(Form form)
        {
            Initialize();
            Apply(form);
            EventHandler h = (s, e) => Apply(form);
            form.Load += h;
        }

        /// <summary>Erzeugt einen Menüeintrag "Farbschema" mit allen verfügbaren Schemata.</summary>
        public static ToolStripMenuItem CreateThemeMenu()
        {
            var root = new ToolStripMenuItem("&Farbschema");
            root.Image = Icons.IconFactory.Get("theme");
            foreach (var t in OfficeTheme.All)
            {
                var theme = t;
                var item = new ToolStripMenuItem(theme.DisplayName);
                item.Image = CreateSwatch(theme);
                item.Click += (s, e) => SetTheme(theme);
                root.DropDownItems.Add(item);
            }
            root.DropDownOpening += (s, e) =>
            {
                for (int i = 0; i < root.DropDownItems.Count; i++)
                    ((ToolStripMenuItem)root.DropDownItems[i]).Checked = OfficeTheme.All[i] == _current;
            };
            return root;
        }

        private static System.Drawing.Image CreateSwatch(OfficeTheme t)
        {
            var bmp = new System.Drawing.Bitmap(16, 16);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            using (var br = new System.Drawing.Drawing2D.LinearGradientBrush(new System.Drawing.Rectangle(1, 1, 14, 14), t.ToolBegin, t.HeaderEnd, 90f))
            using (var p = new System.Drawing.Pen(t.MenuBorder))
            {
                g.FillRectangle(br, 1, 1, 14, 14);
                g.DrawRectangle(p, 1, 1, 13, 13);
            }
            return bmp;
        }
    }
}
