using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Common.Controls;
using BenteOffice.Common.Icons;
using BenteOffice.Common.Theming;
using BenteOffice.Mail.Exchange;
using BenteOffice.Mail.Util;

namespace BenteOffice.Mail.UI
{
    /// <summary>Eigenes Fenster für eine geöffnete Nachricht.</summary>
    public class MessageForm : OfficeForm
    {
        private readonly MailContext _ctx;
        private readonly MailModule _module;
        private MessageSummary _summary;
        private readonly ReadingPane _pane = new ReadingPane { Dock = DockStyle.Fill };

        public MessageForm(MailContext ctx, MailModule module, MessageSummary summary, RenderedMessage rendered = null)
        {
            _ctx = ctx;
            _module = module;
            _summary = summary;
            Icon = IconFactory.GetIcon("mailread");
            StartPosition = FormStartPosition.WindowsDefaultLocation;
            Size = new Size(800, 640);
            Text = "Nachricht";
            bool canRespond = summary != null;

            var menu = new MenuStrip();
            menu.Items.Add(MenuOf("&Datei",
                Item("&Drucken...", "print", Keys.Control | Keys.P, (s, e) => _pane.Print()),
                Item("&Seitenansicht", "printpreview", Keys.None, (s, e) => _pane.PrintPreview()),
                Sep(),
                Item("S&chließen", "close", Keys.Escape, (s, e) => Close())));
            if (canRespond)
            {
                menu.Items.Add(MenuOf("&Aktionen",
                    Item("&Antworten", "reply", Keys.Control | Keys.R, (s, e) => Respond(ComposeMode.Reply)),
                    Item("Allen a&ntworten", "replyall", Keys.Control | Keys.Shift | Keys.R, (s, e) => Respond(ComposeMode.ReplyAll)),
                    Item("&Weiterleiten", "forward", Keys.Control | Keys.F, (s, e) => Respond(ComposeMode.Forward))));
            }
            menu.Items.Add(MenuOf("E&xtras", ThemeManager.CreateThemeMenu()));

            var tools = CreateToolStrip();
            if (canRespond)
            {
                tools.Items.Add(Button("Antworten", "reply", (s, e) => Respond(ComposeMode.Reply), true));
                tools.Items.Add(Button("Allen antworten", "replyall", (s, e) => Respond(ComposeMode.ReplyAll), true));
                tools.Items.Add(Button("Weiterleiten", "forward", (s, e) => Respond(ComposeMode.Forward), true));
                tools.Items.Add(new ToolStripSeparator());
            }
            tools.Items.Add(Button("Drucken", "print", (s, e) => _pane.Print()));
            if (canRespond && module != null)
            {
                tools.Items.Add(Button("Löschen", "delete", (s, e) => DeleteMessage()));
                tools.Items.Add(new ToolStripSeparator());
                tools.Items.Add(Button("Vorheriges Element", null, (s, e) => Navigate(-1)));
                tools.Items.Add(Button("Nächstes Element", null, (s, e) => Navigate(1)));
                tools.Items[tools.Items.Count - 2].Text = "▲";
                tools.Items[tools.Items.Count - 1].Text = "▼";
            }

            Controls.Add(_pane);
            Controls.Add(tools);
            Controls.Add(menu);
            MainMenuStrip = menu;

            _pane.MeetingResponse += async (s, e) =>
            {
                var req = _pane.Current != null ? _pane.Current.Item as Microsoft.Exchange.WebServices.Data.MeetingRequest : null;
                if (req == null) return;
                if (!await MeetingResponder.Respond(this, req, e.Value)) return;
                if (_module != null && _summary != null) _module.RemoveFromList(_summary);
                _ctx.RaiseFolderChanged(Microsoft.Exchange.WebServices.Data.WellKnownFolderName.Calendar);
                Close();
            };
            _pane.MailtoClicked += (s, e) =>
            {
                var p = MailtoParser.Parse(e.Value);
                new ComposeForm(_ctx, ComposeMode.New, null, p.To, p.Subject, p.Body).Show();
            };

            if (rendered != null) Shown += (s, e) => Display(rendered);
            else Shown += (s, e) => LoadMessage(summary);
        }

        private void Display(RenderedMessage r)
        {
            _pane.ShowMessage(r);
            var subj = r.Item.Subject;
            Text = (string.IsNullOrEmpty(subj) ? "(Kein Betreff)" : subj) + " - Nachricht";
        }

        private async void LoadMessage(MessageSummary m)
        {
            if (m == null) return;
            var client = _ctx.Client;
            var block = _ctx.Options.BlockExternalImages;
            try
            {
                var r = await Ui.RunAsync(this, () => MessageRenderer.Render(client.LoadItem(m.Id), block));
                Display(r);
                if (!m.IsRead)
                {
                    await Ui.RunAsync(this, () => client.SetRead(new[] { m }, true));
                    if (_module != null) _module.List.Invalidate();
                }
            }
            catch (Exception ex)
            {
                Ui.Error(this, "Die Nachricht konnte nicht geöffnet werden.", ex);
                Close();
            }
        }

        private void Respond(ComposeMode mode)
        {
            if (_summary == null) return;
            new ComposeForm(_ctx, mode, _summary.Id).Show();
            Close();
        }

        private async void DeleteMessage()
        {
            if (_summary == null) return;
            var m = _summary;
            var next = Neighbor(1) ?? Neighbor(-1);
            var client = _ctx.Client;
            try
            {
                await Ui.RunAsync(this, () => client.Delete(new[] { m.Id }, false));
                if (_module != null) _module.RemoveFromList(m);
                if (next != null) { _summary = next; LoadMessage(next); }
                else Close();
            }
            catch (Exception ex) { Ui.Error(this, "Die Nachricht konnte nicht gelöscht werden.", ex); }
        }

        private MessageSummary Neighbor(int dir)
        {
            if (_module == null || _summary == null) return null;
            var items = _module.List.Items.OrderByDescending(i => i.Received).ToList();
            var idx = items.IndexOf(_summary);
            var n = idx + dir;
            return idx >= 0 && n >= 0 && n < items.Count ? items[n] : null;
        }

        private void Navigate(int dir)
        {
            var n = Neighbor(dir);
            if (n == null) return;
            _summary = n;
            LoadMessage(n);
        }
    }
}
