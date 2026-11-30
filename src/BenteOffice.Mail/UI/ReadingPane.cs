using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Common.Icons;
using BenteOffice.Common.Theming;
using BenteOffice.Mail.Util;
using Microsoft.Exchange.WebServices.Data;

namespace BenteOffice.Mail.UI
{
    /// <summary>Lesebereich: Kopfzeilen, Anlagen, Besprechungsantworten und HTML-Text.</summary>
    public class ReadingPane : UserControl, IThemeable
    {
        private readonly HeaderPanel _header;
        private readonly InfoBar _infoBar;
        private readonly FlowLayoutPanel _attachments;
        private readonly FlowLayoutPanel _meetingBar;
        private readonly WebBrowser _browser;
        private readonly Label _empty;
        private RenderedMessage _current;
        private bool _allowNavigation;

        /// <summary>Wird ausgelöst, wenn im Text auf einen mailto:-Link geklickt wird.</summary>
        public event EventHandler<LinkEventArgs> MailtoClicked;
        /// <summary>Wird ausgelöst, wenn eine Besprechungsanfrage beantwortet werden soll ("accept", "tentative", "decline").</summary>
        public event EventHandler<LinkEventArgs> MeetingResponse;
        /// <summary>Wird ausgelöst, wenn eine angehängte Nachricht geöffnet werden soll.</summary>
        public event EventHandler<AttachmentEventArgs> OpenItemAttachment;

        public ReadingPane()
        {
            _browser = new WebBrowser
            {
                Dock = DockStyle.Fill,
                ScriptErrorsSuppressed = true,
                AllowWebBrowserDrop = false,
                IsWebBrowserContextMenuEnabled = true,
                WebBrowserShortcutsEnabled = true
            };
            _browser.Navigating += OnNavigating;
            _browser.NewWindow += (s, e) => e.Cancel = true;

            _infoBar = new InfoBar { Dock = DockStyle.Top, Visible = false, IconName = "image" };
            _infoBar.Click += (s, e) => ShowImages();

            _meetingBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 32, Visible = false, Padding = new Padding(4, 3, 4, 3), BackColor = Color.FromArgb(250, 250, 250) };
            AddMeetingButton("Annehmen", "accept", "flagdone");
            AddMeetingButton("Mit Vorbehalt", "tentative", "help");
            AddMeetingButton("Ablehnen", "decline", "delete");

            _attachments = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, MaximumSize = new Size(10000, 66), AutoScroll = true, Visible = false, Padding = new Padding(70, 0, 4, 2), BackColor = Color.White };
            _header = new HeaderPanel { Dock = DockStyle.Top };

            _empty = new Label { Dock = DockStyle.Fill, Text = "Klicken Sie auf ein Element, um es hier anzuzeigen.", TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.Gray, BackColor = Color.White };

            Controls.Add(_browser);
            Controls.Add(_meetingBar);
            Controls.Add(_attachments);
            Controls.Add(_infoBar);
            Controls.Add(_header);
            Controls.Add(_empty);
            Clear();
        }

        private void AddMeetingButton(string text, string tag, string icon)
        {
            var b = new Button { Text = text, Image = IconFactory.Get(icon), ImageAlign = ContentAlignment.MiddleLeft, TextAlign = ContentAlignment.MiddleRight, AutoSize = true, Height = 24, FlatStyle = FlatStyle.System, Tag = tag };
            b.FlatStyle = FlatStyle.Standard;
            b.Click += (s, e) =>
            {
                var h = MeetingResponse;
                if (h != null) h(this, new LinkEventArgs((string)b.Tag));
            };
            _meetingBar.Controls.Add(b);
        }

        public RenderedMessage Current { get { return _current; } }

        public void ApplyTheme(OfficeTheme theme)
        {
            _header.Invalidate();
        }

        public void Clear(string text = null)
        {
            _current = null;
            _empty.Text = text ?? "Klicken Sie auf ein Element, um es hier anzuzeigen.";
            _header.Visible = false;
            _infoBar.Visible = false;
            _attachments.Visible = false;
            _meetingBar.Visible = false;
            _empty.Visible = true;
            _empty.BringToFront();
        }

        public void ShowMessage(RenderedMessage msg)
        {
            _current = msg;
            var item = msg.Item;
            _header.SetItem(item);
            _header.Visible = true;

            _infoBar.Visible = msg.BlockedImages > 0;
            _infoBar.Text = "Klicken Sie hier, um Bilder herunterzuladen. Zum Schutz Ihrer Privatsphäre wurde der automatische Download von Bildern in dieser Nachricht verhindert.";

            var req = item as MeetingRequest;
            _meetingBar.Visible = req != null && !(item is MeetingCancellation);

            _attachments.SuspendLayout();
            _attachments.Controls.Clear();
            foreach (var a in msg.VisibleAttachments)
            {
                var att = a;
                var link = new LinkLabel
                {
                    Text = MessageRenderer.AttachmentLabel(a),
                    AutoSize = true,
                    Image = IconFactory.Get(a is ItemAttachment ? "mail" : "attachment"),
                    ImageAlign = ContentAlignment.MiddleLeft,
                    Padding = new Padding(16, 2, 4, 2),
                    LinkBehavior = LinkBehavior.HoverUnderline,
                    LinkColor = Color.Black
                };
                link.LinkClicked += (s, e) => OpenAttachment(att);
                var menu = new ContextMenuStrip();
                menu.Items.Add("Öffnen", IconFactory.Get("open"), (s, e) => OpenAttachment(att));
                menu.Items.Add("Speichern unter...", IconFactory.Get("save"), (s, e) => SaveAttachment(att));
                menu.Items.Add("Alle Anlagen speichern...", null, (s, e) => SaveAll());
                link.ContextMenuStrip = menu;
                _attachments.Controls.Add(link);
            }
            _attachments.Visible = msg.VisibleAttachments.Count > 0;
            _attachments.ResumeLayout();

            _empty.Visible = false;
            _allowNavigation = true;
            _browser.Navigate(new Uri(msg.HtmlPath));
        }

        private void ShowImages()
        {
            if (_current == null) return;
            _infoBar.Visible = false;
            _allowNavigation = true;
            _browser.Navigate(new Uri(_current.HtmlPathWithImages));
        }

        private void OnNavigating(object sender, WebBrowserNavigatingEventArgs e)
        {
            if (_allowNavigation && e.Url.IsFile)
            {
                _allowNavigation = false;
                return;
            }
            if (e.Url.ToString() == "about:blank") return;
            e.Cancel = true;
            if (e.Url.Scheme == "mailto")
            {
                var h = MailtoClicked;
                if (h != null) h(this, new LinkEventArgs(e.Url.ToString()));
            }
            else if (e.Url.Scheme == Uri.UriSchemeHttp || e.Url.Scheme == Uri.UriSchemeHttps)
            {
                try { MessageRenderer.OpenFile(e.Url.ToString()); } catch { }
            }
        }

        private async void OpenAttachment(Attachment a)
        {
            if (a is ItemAttachment)
            {
                var h = OpenItemAttachment;
                if (h != null) { h(this, new AttachmentEventArgs(a)); return; }
            }
            var name = a.Name ?? "";
            var ext = Path.GetExtension(name).ToLowerInvariant();
            string[] risky = { ".exe", ".bat", ".cmd", ".com", ".js", ".vbs", ".scr", ".pif", ".msi", ".ps1", ".hta", ".jar", ".lnk", ".reg", ".wsf" };
            if (risky.Contains(ext))
            {
                if (!Ui.Confirm(FindForm(), "Die Anlage \"" + name + "\" kann ausführbaren Code enthalten und Ihren Computer beschädigen.\n\nNur öffnen, wenn Sie dem Absender vertrauen. Trotzdem öffnen?"))
                    return;
            }
            try
            {
                var path = await Ui.RunAsync(this, () => MessageRenderer.SaveAttachmentToTemp(a));
                MessageRenderer.OpenFile(path);
            }
            catch (Exception ex)
            {
                Ui.Error(FindForm(), "Die Anlage konnte nicht geöffnet werden.", ex);
            }
        }

        private async void SaveAttachment(Attachment a)
        {
            using (var dlg = new SaveFileDialog { FileName = MessageRenderer.SafeFileName(a.Name ?? "Anlage") + (a is ItemAttachment ? ".eml" : ""), Title = "Anlage speichern" })
            {
                if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
                try { await Ui.RunAsync(this, () => MessageRenderer.SaveAttachment(a, dlg.FileName)); }
                catch (Exception ex) { Ui.Error(FindForm(), "Die Anlage konnte nicht gespeichert werden.", ex); }
            }
        }

        private async void SaveAll()
        {
            if (_current == null) return;
            using (var dlg = new FolderBrowserDialog { Description = "Ordner für die Anlagen auswählen" })
            {
                if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
                var list = _current.VisibleAttachments.ToList();
                try
                {
                    await Ui.RunAsync(this, () =>
                    {
                        foreach (var a in list)
                        {
                            var name = MessageRenderer.SafeFileName(a.Name ?? "Anlage") + (a is ItemAttachment ? ".eml" : "");
                            MessageRenderer.SaveAttachment(a, Path.Combine(dlg.SelectedPath, name));
                        }
                    });
                }
                catch (Exception ex) { Ui.Error(FindForm(), "Nicht alle Anlagen konnten gespeichert werden.", ex); }
            }
        }

        public void Print()
        {
            if (_current != null) _browser.ShowPrintDialog();
        }

        public void PrintPreview()
        {
            if (_current != null) _browser.ShowPrintPreviewDialog();
        }

        /// <summary>Kopfbereich mit Betreff, Absender und Empfängern.</summary>
        private class HeaderPanel : Control
        {
            private string _subject = "", _from = "", _date = "", _to = "", _cc = "", _extra = "";
            private Importance _importance;

            public HeaderPanel()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
                Height = 70;
            }

            public void SetItem(Item item)
            {
                _subject = SafeGet(() => item.Subject) ?? "";
                _importance = SafeGet(() => item.Importance);
                _extra = "";
                var msg = item as EmailMessage;
                if (msg != null)
                {
                    _from = MessageRenderer.FormatAddress(SafeGet(() => msg.From));
                    _to = MessageRenderer.FormatRecipients(SafeGet(() => msg.ToRecipients));
                    _cc = MessageRenderer.FormatRecipients(SafeGet(() => msg.CcRecipients));
                }
                else { _from = ""; _to = ""; _cc = ""; }
                var sent = SafeGet(() => item.DateTimeSent);
                _date = sent == DateTime.MinValue ? "" : sent.ToString("dddd, d. MMMM yyyy HH:mm");
                var req = item as MeetingRequest;
                if (req != null)
                {
                    var start = SafeGet(() => req.Start);
                    var end = SafeGet(() => req.End);
                    _extra = "Wann: " + start.ToString("dddd, d. MMMM yyyy HH:mm") + " – " + (end.Date == start.Date ? end.ToString("HH:mm") : end.ToString("g")) +
                             "    Ort: " + (SafeGet(() => req.Location) ?? "");
                }
                int lines = 2 + (string.IsNullOrEmpty(_to) ? 0 : 1) + (string.IsNullOrEmpty(_cc) ? 0 : 1) + (string.IsNullOrEmpty(_extra) ? 0 : 1);
                Height = 34 + lines * 16;
                Invalidate();
            }

            private static T SafeGet<T>(Func<T> f) { try { return f(); } catch { return default(T); } }

            protected override void OnPaint(PaintEventArgs e)
            {
                var t = ThemeManager.Current;
                var g = e.Graphics;
                var r = ClientRectangle;
                using (var br = new LinearGradientBrush(r, Color.White, t.IsDark ? Color.FromArgb(225, 225, 230) : TaskPaneLighten(t.PanelBack), 90f)) g.FillRectangle(br, r);
                using (var p = new Pen(t.Border)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);

                int y = 6;
                using (var subjFont = new Font("Tahoma", 12f, FontStyle.Bold))
                {
                    int x = 8;
                    if (_importance == Importance.High) { g.DrawImage(IconFactory.Get("priorityhigh"), x, y + 2, 16, 16); x += 16; }
                    TextRenderer.DrawText(g, _subject.Length == 0 ? "(Kein Betreff)" : _subject, subjFont, new Rectangle(x, y, Width - x - 8, 22), Color.Black, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
                y += 26;
                using (var bold = new Font(Font, FontStyle.Bold))
                {
                    TextRenderer.DrawText(g, _from, bold, new Rectangle(8, y, Width - 16, 16), Color.Black, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    y += 16;
                    if (!string.IsNullOrEmpty(_date)) { DrawLine(g, "Gesendet:", _date, ref y); }
                    if (!string.IsNullOrEmpty(_to)) DrawLine(g, "An:", _to, ref y);
                    if (!string.IsNullOrEmpty(_cc)) DrawLine(g, "Cc:", _cc, ref y);
                    if (!string.IsNullOrEmpty(_extra)) TextRenderer.DrawText(g, _extra, bold, new Rectangle(8, y, Width - 16, 16), Color.FromArgb(0, 0, 128), TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }

            private void DrawLine(Graphics g, string label, string value, ref int y)
            {
                TextRenderer.DrawText(g, label, Font, new Rectangle(8, y, 64, 16), Color.Gray, TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, value, Font, new Rectangle(70, y, Width - 78, 16), Color.Black, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                y += 16;
            }

            private static Color TaskPaneLighten(Color c) { return Common.Controls.TaskPane.Lighten(c, 0.5f); }
        }
    }

    /// <summary>Gelbe Hinweisleiste wie in Office 2003 (Symbol links, umbrochener Text, anklickbar).</summary>
    public class InfoBar : Control
    {
        private bool _hover;

        public InfoBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Cursor = Cursors.Hand;
            Height = 34;
        }

        public string IconName { get; set; }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); UpdateHeight(); Invalidate(); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); UpdateHeight(); }

        private const int IconArea = 28;

        private void UpdateHeight()
        {
            if (Width <= IconArea + 10) return;
            var size = TextRenderer.MeasureText(Text ?? "", Font, new Size(Width - IconArea - 8, 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            var h = Math.Max(26, size.Height + 10);
            if (Height != h) Height = h;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var t = ThemeManager.Current;
            using (var b = new SolidBrush(_hover ? t.MenuHover : Color.FromArgb(255, 255, 225))) g.FillRectangle(b, ClientRectangle);
            using (var p = new Pen(_hover ? t.HoverBorder : Color.FromArgb(200, 190, 140))) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            if (IconName != null) g.DrawImage(IconFactory.Get(IconName), 7, (Height - 16) / 2, 16, 16);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(IconArea, 5, Width - IconArea - 6, Height - 8), Color.Black,
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);
        }
    }

    public class LinkEventArgs : EventArgs
    {
        public LinkEventArgs(string value) { Value = value; }
        public string Value { get; private set; }
    }

    public class AttachmentEventArgs : EventArgs
    {
        public AttachmentEventArgs(Attachment a) { Attachment = a; }
        public Attachment Attachment { get; private set; }
    }
}
