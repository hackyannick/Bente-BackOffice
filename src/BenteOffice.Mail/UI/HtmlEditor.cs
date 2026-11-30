using System;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common.Controls;
using BenteOffice.Common.Icons;
using BenteOffice.Mail.Util;

namespace BenteOffice.Mail.UI
{
    /// <summary>HTML-Editor für E-Mails auf Basis des WebBrowser-Steuerelements (contentEditable).</summary>
    public class HtmlEditor : UserControl
    {
        private readonly WebBrowser _browser;
        private readonly ToolStrip _format;
        private readonly ToolStripComboBox _fontName;
        private readonly ToolStripComboBox _fontSize;
        private readonly ToolStripButton _bold, _italic, _underline, _left, _center, _right, _bullets, _numbers;
        private readonly ToolStripColorButton _foreColor, _backColor;
        private string _pendingHtml = "";
        private bool _ready;
        private readonly Timer _stateTimer;
        private string _defaultFont = "Arial";
        private int _defaultSizePt = 10;
        private bool _updating;

        public event EventHandler ContentChanged;

        private static readonly int[] HtmlSizesPt = { 8, 10, 12, 14, 18, 24, 36 };

        public HtmlEditor()
        {
            _browser = new WebBrowser
            {
                Dock = DockStyle.Fill,
                ScriptErrorsSuppressed = true,
                AllowWebBrowserDrop = false,
                IsWebBrowserContextMenuEnabled = true,
                WebBrowserShortcutsEnabled = true,
                AllowNavigation = true
            };
            _browser.DocumentCompleted += OnDocumentCompleted;
            _browser.Navigating += (s, e) => { if (_ready && e.Url.ToString() != "about:blank") e.Cancel = true; };

            _fontName = new ToolStripComboBox { AutoSize = false, Width = 140, DropDownStyle = ComboBoxStyle.DropDown, FlatStyle = FlatStyle.Standard, ToolTipText = "Schriftart" };
            using (var fonts = new InstalledFontCollection())
                _fontName.Items.AddRange(fonts.Families.Select(f => (object)f.Name).ToArray());
            _fontName.SelectedIndexChanged += (s, e) => { if (!_updating) Exec("FontName", _fontName.Text); };
            _fontName.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { Exec("FontName", _fontName.Text); e.SuppressKeyPress = true; } };

            _fontSize = new ToolStripComboBox { AutoSize = false, Width = 46, DropDownStyle = ComboBoxStyle.DropDownList, ToolTipText = "Schriftgrad" };
            foreach (var s in HtmlSizesPt) _fontSize.Items.Add(s.ToString());
            _fontSize.SelectedIndexChanged += (s, e) => { if (!_updating && _fontSize.SelectedIndex >= 0) Exec("FontSize", (_fontSize.SelectedIndex + 1).ToString()); };

            _bold = OfficeForm.Button("Fett (Strg+UMSCHALT+F)", "bold", (s, e) => Exec("Bold"));
            _italic = OfficeForm.Button("Kursiv (Strg+UMSCHALT+K)", "italic", (s, e) => Exec("Italic"));
            _underline = OfficeForm.Button("Unterstrichen (Strg+U)", "underline", (s, e) => Exec("Underline"));
            _left = OfficeForm.Button("Linksbündig", "alignleft", (s, e) => Exec("JustifyLeft"));
            _center = OfficeForm.Button("Zentriert", "aligncenter", (s, e) => Exec("JustifyCenter"));
            _right = OfficeForm.Button("Rechtsbündig", "alignright", (s, e) => Exec("JustifyRight"));
            _numbers = OfficeForm.Button("Nummerierung", "numbering", (s, e) => Exec("InsertOrderedList"));
            _bullets = OfficeForm.Button("Aufzählungszeichen", "bullets", (s, e) => Exec("InsertUnorderedList"));
            _foreColor = new ToolStripColorButton("fontcolor", Color.Red) { ToolTipText = "Schriftfarbe" };
            _foreColor.ColorSelected += (s, e) => Exec("ForeColor", ColorTranslator.ToHtml(_foreColor.SelectedColor.IsEmpty ? Color.Black : _foreColor.SelectedColor));
            _backColor = new ToolStripColorButton("highlight", Color.Yellow, "Keine Farbe") { ToolTipText = "Hervorheben" };
            _backColor.ColorSelected += (s, e) => Exec("BackColor", _backColor.SelectedColor.IsEmpty ? "transparent" : ColorTranslator.ToHtml(_backColor.SelectedColor));

            _format = OfficeForm.CreateToolStrip(
                _fontName, _fontSize, new ToolStripSeparator(),
                _bold, _italic, _underline, new ToolStripSeparator(),
                _left, _center, _right, new ToolStripSeparator(),
                _numbers, _bullets,
                OfficeForm.Button("Einzug verkleinern", "outdent", (s, e) => Exec("Outdent")),
                OfficeForm.Button("Einzug vergrößern", "indent", (s, e) => Exec("Indent")),
                new ToolStripSeparator(),
                _backColor, _foreColor, new ToolStripSeparator(),
                OfficeForm.Button("Hyperlink einfügen", "link", (s, e) => ExecUi("CreateLink")),
                OfficeForm.Button("Horizontale Linie", null, (s, e) => Exec("InsertHorizontalRule")));
            _format.Dock = DockStyle.Top;

            var border = new BorderPanel { Dock = DockStyle.Fill };
            border.Controls.Add(_browser);
            Controls.Add(border);
            Controls.Add(_format);

            _stateTimer = new Timer { Interval = 400 };
            _stateTimer.Tick += (s, e) => UpdateState();
            _stateTimer.Start();
            Disposed += (s, e) => _stateTimer.Dispose();

            _browser.DocumentText = BuildDocument("");
        }

        public ToolStrip FormatToolStrip { get { return _format; } }

        public void SetDefaultFont(string font, int sizePt)
        {
            _defaultFont = string.IsNullOrEmpty(font) ? "Arial" : font;
            _defaultSizePt = sizePt <= 0 ? 10 : sizePt;
            if (_ready && _browser.Document != null && _browser.Document.Body != null) ApplyBodyFont();
        }

        private string BuildDocument(string bodyHtml)
        {
            return "<!DOCTYPE html><html><head><meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\"><meta charset=\"utf-8\">" +
                   "<style>body{font-family:'" + _defaultFont + "',sans-serif;font-size:" + _defaultSizePt + "pt;margin:0;padding:6px;min-height:100%;box-sizing:border-box;cursor:text;word-wrap:break-word;} html{height:100%;} p{margin:0;} blockquote{margin:0 0 0 8px;padding-left:8px;border-left:2px solid #1010FF;}</style>" +
                   "</head><body contenteditable=\"true\" spellcheck=\"true\" lang=\"de\">" + bodyHtml + "</body></html>";
        }

        private void OnDocumentCompleted(object sender, WebBrowserDocumentCompletedEventArgs e)
        {
            if (_browser.Document == null || _browser.Document.Body == null) return;
            if (!_ready)
            {
                _ready = true;
                ApplyBodyFont();
                _browser.Document.Body.InnerHtml = _pendingHtml;
                _browser.Document.Body.SetAttribute("contentEditable", "true");
                // ReturnValue = true, sonst verwirft das WebBrowser-Steuerelement den Tastendruck
                _browser.Document.Body.KeyUp += (s, a) => { a.ReturnValue = true; RaiseChanged(); };
                // Klicks unterhalb des Textes (außerhalb von <body>) setzen den Cursor ans Textende
                _browser.Document.MouseDown += (s, a) =>
                {
                    a.ReturnValue = true;
                    var target = _browser.Document.GetElementFromPoint(a.ClientMousePosition);
                    if (target == null || string.Equals(target.TagName, "HTML", StringComparison.OrdinalIgnoreCase))
                        BeginInvoke((Action)MoveCaretToEnd);
                };
            }
        }

        private void MoveCaretToEnd()
        {
            try
            {
                dynamic doc = _browser.Document.DomDocument;
                dynamic range = doc.body.createTextRange();
                range.collapse(false);
                range.select();
            }
            catch { }
            FocusEditor();
        }

        private void ApplyBodyFont()
        {
            _browser.Document.Body.Style = "font-family:'" + _defaultFont + "',sans-serif;font-size:" + _defaultSizePt + "pt;";
        }

        private void RaiseChanged()
        {
            var h = ContentChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        /// <summary>HTML-Inhalt von &lt;body&gt;.</summary>
        public string BodyHtml
        {
            get
            {
                if (!_ready || _browser.Document == null || _browser.Document.Body == null) return _pendingHtml;
                return _browser.Document.Body.InnerHtml ?? "";
            }
            set
            {
                _pendingHtml = value ?? "";
                if (_ready && _browser.Document != null && _browser.Document.Body != null)
                    _browser.Document.Body.InnerHtml = _pendingHtml;
            }
        }

        /// <summary>Vollständiges HTML-Dokument zum Versenden.</summary>
        public string DocumentHtml
        {
            get
            {
                return "<html><head><meta http-equiv=\"Content-Type\" content=\"text/html; charset=utf-8\">" +
                       "<style>body{font-family:'" + _defaultFont + "',sans-serif;font-size:" + _defaultSizePt + "pt;} p{margin:0;}</style></head><body>" +
                       BodyHtml + "</body></html>";
            }
        }

        public string PlainText { get { return HtmlUtil.HtmlToText(BodyHtml); } }

        public void FocusEditor()
        {
            if (_browser.Document != null && _browser.Document.Body != null) _browser.Document.Body.Focus();
            else _browser.Focus();
        }

        public void InsertHtml(string html)
        {
            if (!_ready) { _pendingHtml += html; return; }
            try
            {
                dynamic doc = _browser.Document.DomDocument;
                dynamic range = doc.selection.createRange();
                range.pasteHTML(html);
            }
            catch
            {
                _browser.Document.Body.InnerHtml += html;
            }
            RaiseChanged();
        }

        public void Exec(string command, string value = null)
        {
            if (!_ready || _browser.Document == null) return;
            try { _browser.Document.ExecCommand(command, false, value); } catch { }
            FocusEditor();
            RaiseChanged();
        }

        private void ExecUi(string command)
        {
            if (!_ready || _browser.Document == null) return;
            try { _browser.Document.ExecCommand(command, true, null); } catch { }
            RaiseChanged();
        }

        public void ExecSimple(string command) { Exec(command); }

        private bool QueryState(dynamic doc, string cmd)
        {
            try { return (bool)doc.queryCommandState(cmd); } catch { return false; }
        }

        private void UpdateState()
        {
            if (!_ready || _browser.Document == null || !ContainsFocus) return;
            _updating = true;
            try
            {
                dynamic doc = _browser.Document.DomDocument;
                _bold.Checked = QueryState(doc, "Bold");
                _italic.Checked = QueryState(doc, "Italic");
                _underline.Checked = QueryState(doc, "Underline");
                _left.Checked = QueryState(doc, "JustifyLeft");
                _center.Checked = QueryState(doc, "JustifyCenter");
                _right.Checked = QueryState(doc, "JustifyRight");
                _bullets.Checked = QueryState(doc, "InsertUnorderedList");
                _numbers.Checked = QueryState(doc, "InsertOrderedList");
                if (!_fontName.Focused)
                {
                    object fn = doc.queryCommandValue("FontName");
                    if (fn is string) _fontName.Text = ((string)fn).Trim('\'', '"');
                }
                if (!_fontSize.Focused)
                {
                    object fs = doc.queryCommandValue("FontSize");
                    int idx;
                    if (fs != null && int.TryParse(fs.ToString(), out idx) && idx >= 1 && idx <= 7) _fontSize.SelectedIndex = idx - 1;
                }
            }
            catch
            {
                // Statusabfrage ist nicht kritisch
            }
            finally { _updating = false; }
        }
    }
}
