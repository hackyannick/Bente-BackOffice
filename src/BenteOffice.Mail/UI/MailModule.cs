using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Common.Controls;
using BenteOffice.Common.Icons;
using BenteOffice.Common.Theming;
using BenteOffice.Mail.Exchange;
using BenteOffice.Mail.Util;
using Microsoft.Exchange.WebServices.Data;

namespace BenteOffice.Mail.UI
{
    public enum ReadingPanePosition { Right, Bottom, Off }

    /// <summary>Bereich "E-Mail": Ordner, Nachrichtenliste und Lesebereich.</summary>
    public class MailModule : IModuleView
    {
        private readonly MailContext _ctx;
        private readonly Panel _nav = new Panel { BackColor = SystemColors.Window };
        private readonly FolderTreeView _favorites;
        private readonly FolderTreeView _tree;
        private readonly Panel _view = new Panel();
        private readonly PaneHeader _header = new PaneHeader { Text = "Posteingang" };
        private readonly ThemedSplitContainer _split = new ThemedSplitContainer { Dock = DockStyle.Fill };
        private readonly MessageListView _list = new MessageListView { Dock = DockStyle.Fill };
        private readonly ReadingPane _reading = new ReadingPane { Dock = DockStyle.Fill };
        private readonly GradientPanel _searchBar = new GradientPanel { Dock = DockStyle.Top, Height = 32, Style = GradientPanel.GradientStyle.Toolbar, Visible = false };
        private readonly TextBox _searchText = new TextBox { Width = 220 };
        private readonly ToolStrip _tools;
        private readonly Timer _selectTimer = new Timer { Interval = 150 };
        private readonly Timer _readTimer = new Timer();
        private MailFolderInfo _root;
        private MailFolderInfo _current;
        private int _loadVersion;
        private int _readVersion;
        private string _search;
        private ReadingPanePosition _panePos;
        private bool _loading;
        private double _splitRatio = 0.45;
        private bool _applyingRatio;

        public event EventHandler StatusChanged;
        public event EventHandler FoldersChanged;

        public MailModule(MailContext ctx)
        {
            _ctx = ctx;

            // ---------- Navigation ----------
            _favorites = new FolderTreeView(f => false) { Dock = DockStyle.Top, Height = 66, ShowRootLines = false, Scrollable = false };
            _tree = new FolderTreeView(f => f.Kind == FolderKind.Mail) { Dock = DockStyle.Fill };
            _nav.Controls.Add(_tree);
            _nav.Controls.Add(SectionLabel("Alle E-Mail-Ordner"));
            _nav.Controls.Add(_favorites);
            _nav.Controls.Add(SectionLabel("Favoritenordner"));
            _tree.AfterSelect += (s, e) => { if (!_tree.IsLoading && _tree.SelectedFolder != null) OpenFolder(_tree.SelectedFolder); };
            _favorites.AfterSelect += (s, e) =>
            {
                var f = _favorites.SelectedFolder;
                if (f != null) _tree.SelectFolder(f.UniqueId);
            };
            _tree.MessagesDropped += OnMessagesDropped;
            _favorites.MessagesDropped += OnMessagesDropped;
            _tree.ContextMenuStrip = CreateFolderMenu();

            // ---------- Suchleiste ----------
            var searchLbl = new Label { Text = "Suchen nach:", AutoSize = true, Location = new Point(8, 9), BackColor = Color.Transparent };
            _searchText.Location = new Point(86, 5);
            var go = new Button { Text = "Jetzt suchen", Location = new Point(314, 4), Height = 23, Width = 90 };
            var clear = new Button { Text = "Löschen", Location = new Point(408, 4), Height = 23, Width = 70 };
            var hint = new Label { Text = "Durchsucht Betreff, Text und Empfänger des aktuellen Ordners", AutoSize = true, Location = new Point(486, 9), ForeColor = Color.DimGray, BackColor = Color.Transparent };
            _searchBar.Controls.AddRange(new Control[] { searchLbl, _searchText, go, clear, hint });
            go.Click += (s, e) => DoSearch();
            clear.Click += (s, e) => { _searchText.Text = ""; DoSearch(); };
            _searchText.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { DoSearch(); e.SuppressKeyPress = true; } };

            // ---------- Liste und Lesebereich ----------
            var listHost = new Panel { Dock = DockStyle.Fill };
            listHost.Controls.Add(_list);
            listHost.Controls.Add(_searchBar);
            listHost.Controls.Add(_header);
            _split.Panel1.Controls.Add(listHost);
            _split.Panel2.Controls.Add(_reading);
            _view.Controls.Add(_split);
            _split.SizeChanged += (s, e) => ApplySplitRatio();
            _split.SplitterMoved += (s, e) =>
            {
                if (_applyingRatio) return;
                int total = _split.Orientation == Orientation.Vertical ? _split.Width : _split.Height;
                if (total > 50) _splitRatio = _split.SplitterDistance / (double)total;
            };

            _list.SelectionChanged += (s, e) => { _selectTimer.Stop(); _selectTimer.Start(); RaiseStatus(); };
            _list.ItemActivated += (s, e) => OpenSelected();
            _list.DeleteRequested += (s, e) => DeleteSelected();
            _list.FlagClicked += (s, e) => ToggleFlag(new List<MessageSummary> { e.Message });
            _list.ContextMenuStrip = CreateMessageMenu();
            _selectTimer.Tick += (s, e) => { _selectTimer.Stop(); ShowSelected(); };
            _readTimer.Tick += OnReadTimer;

            _reading.MailtoClicked += (s, e) => NewMailFromMailto(e.Value);
            _reading.MeetingResponse += (s, e) => RespondToMeeting(e.Value);
            _reading.OpenItemAttachment += (s, e) => OpenItemAttachment(e.Attachment);

            _tools = OfficeForm.CreateToolStrip(
                OfficeForm.Button("Antworten", "reply", (s, e) => Respond(ComposeMode.Reply), true),
                OfficeForm.Button("Allen antworten", "replyall", (s, e) => Respond(ComposeMode.ReplyAll), true),
                OfficeForm.Button("Weiterleiten", "forward", (s, e) => Respond(ComposeMode.Forward), true),
                new ToolStripSeparator(),
                OfficeForm.Button("In Ordner verschieben", "move", (s, e) => MoveSelected(false)),
                OfficeForm.Button("Zur Nachverfolgung", "flag", (s, e) => ToggleFlag(_list.SelectedItems)),
                OfficeForm.Button("Als gelesen markieren", "markread", (s, e) => MarkRead(true)),
                OfficeForm.Button("Als ungelesen markieren", "markunread", (s, e) => MarkRead(false)),
                new ToolStripSeparator(),
                OfficeForm.Button("Suchen", "find", (s, e) => ToggleSearch(), true));

            SetReadingPane((ReadingPanePosition)ctx.Store.GetInt("View.ReadingPane", ctx.Options.ReadingPaneBottom ? 1 : 0));
            _list.Arrange = (ArrangeBy)ctx.Store.GetInt("View.ArrangeBy", 0);
            _list.ArrangeChanged += (s, e) => { _ctx.Store.SetInt("View.ArrangeBy", (int)_list.Arrange); };
        }

        private static Label SectionLabel(string text)
        {
            var l = new Label { Text = text, Dock = DockStyle.Top, Height = 22, Font = new Font("Tahoma", 8.25f, FontStyle.Bold), TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(4, 0, 0, 2) };
            l.Paint += (s, e) =>
            {
                var t = ThemeManager.Current;
                l.ForeColor = t.IsDark ? Color.Black : t.HeaderEnd;
                using (var p = new Pen(t.Border)) e.Graphics.DrawLine(p, 4, l.Height - 1, l.Width - 4, l.Height - 1);
            };
            return l;
        }

        // ------------------------------------------------------------------
        // IModuleView
        // ------------------------------------------------------------------

        public string Title { get { return "E-Mail"; } }
        public string IconName { get { return "mail"; } }
        public Control NavigationContent { get { return _nav; } }
        public ToolStrip ModuleToolStrip { get { return _tools; } }
        public Control View { get { return _view; } }
        public MailFolderInfo CurrentFolder { get { return _current; } }
        public MessageListView List { get { return _list; } }
        public ReadingPane Reading { get { return _reading; } }

        public string StatusText
        {
            get
            {
                if (_loading) return "Elemente werden geladen ...";
                if (_current == null) return "";
                var sel = _list.SelectedItems.Count;
                var text = _list.Items.Count + " Elemente";
                if (_current.UnreadCount > 0) text += ", " + _current.UnreadCount + " ungelesen";
                if (sel > 1) text += " (" + sel + " markiert)";
                if (!string.IsNullOrEmpty(_search)) text = "Suchergebnisse: " + text;
                return text;
            }
        }

        public void Activate()
        {
            if (_current == null && _root != null)
                _tree.SelectFolder(_ctx.Client.WellKnownIds.ContainsKey(WellKnownFolderName.Inbox) ? _ctx.Client.WellKnownIds[WellKnownFolderName.Inbox] : null);
            _list.Focus();
        }

        public void SetFolderTree(MailFolderInfo root)
        {
            _root = root;
            var selected = _current != null ? _current.UniqueId : null;
            _tree.LoadTree(root, selected);
            if (selected != null)
            {
                var updated = root.Descendants().FirstOrDefault(f => f.UniqueId == selected);
                if (updated != null) _current = updated;
            }
            // Favoriten: Posteingang, Ungelesen ist nicht möglich -> Posteingang + Gesendete Objekte + Entwürfe
            var favRoot = new MailFolderInfo { IsRoot = false, DisplayName = "" };
            foreach (var wk in new[] { WellKnownFolderName.Inbox, WellKnownFolderName.SentItems, WellKnownFolderName.Drafts })
            {
                var f = root.Descendants().FirstOrDefault(x => x.WellKnown == wk);
                if (f != null) favRoot.Children.Add(f);
            }
            _favorites.BeginUpdate();
            _favorites.Nodes.Clear();
            foreach (var f in favRoot.Children)
            {
                var icon = FolderTreeView.IconFor(f);
                _favorites.Nodes.Add(new TreeNode(FolderTreeView.GermanName(f)) { Tag = f, ImageKey = icon, SelectedImageKey = icon });
            }
            _favorites.Height = favRoot.Children.Count * _favorites.ItemHeight + 6;
            _favorites.EndUpdate();
        }

        public void UpdateCounts(Dictionary<string, int> unread)
        {
            _tree.UpdateCounts(unread);
            _favorites.Invalidate();
            RaiseStatus();
        }

        public void RefreshData()
        {
            if (_current != null) LoadMessages(true);
        }

        public void NewItem()
        {
            new ComposeForm(_ctx, ComposeMode.New, null).Show();
        }

        public void Print() { _reading.Print(); }
        public void PrintPreview() { _reading.PrintPreview(); }

        private void RaiseStatus()
        {
            var h = StatusChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void RaiseFoldersChanged()
        {
            var h = FoldersChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        public void SelectWellKnown(WellKnownFolderName wk)
        {
            string id;
            if (_ctx.Client.WellKnownIds.TryGetValue(wk, out id)) _tree.SelectFolder(id);
        }

        // ------------------------------------------------------------------
        // Laden
        // ------------------------------------------------------------------

        private void OpenFolder(MailFolderInfo folder)
        {
            if (folder.IsRoot) { _current = null; _list.SetItems(new List<MessageSummary>(), false); _header.Text = folder.DisplayName; _reading.Clear(); return; }
            _current = folder;
            _search = null;
            _searchText.Text = "";
            _header.Text = FolderTreeView.GermanName(folder);
            _list.ShowRecipients = folder.WellKnown == WellKnownFolderName.SentItems || folder.WellKnown == WellKnownFolderName.Drafts || folder.WellKnown == WellKnownFolderName.Outbox;
            _reading.Clear();
            LoadMessages(false);
        }

        private async void LoadMessages(bool keepSelection)
        {
            var folder = _current;
            if (folder == null || _ctx.Client == null) return;
            int version = ++_loadVersion;
            _loading = true;
            RaiseStatus();
            var client = _ctx.Client;
            var search = _search;
            try
            {
                bool more = false;
                var first = await System.Threading.Tasks.Task.Run(() => client.FindMessages(folder.Id, 0, 150, search, out more));
                if (version != _loadVersion) return;
                _list.EmptyText = string.IsNullOrEmpty(search) ? "Es gibt keine anzuzeigenden Elemente in dieser Ansicht." : "Die Suche ergab keine Treffer.";
                _list.SetItems(first, keepSelection);
                int offset = first.Count;
                // weitere Seiten im Hintergrund nachladen (max. 5000 Elemente)
                while (more && offset < 5000)
                {
                    var off = offset;
                    var page = await System.Threading.Tasks.Task.Run(() => client.FindMessages(folder.Id, off, 500, search, out more));
                    if (version != _loadVersion) return;
                    _list.AppendItems(page);
                    offset += page.Count;
                    if (page.Count == 0) break;
                }
            }
            catch (Exception ex)
            {
                if (version == _loadVersion) Ui.Error(_view.FindForm(), "Der Ordner konnte nicht geladen werden.", ex);
            }
            finally
            {
                if (version == _loadVersion) { _loading = false; RaiseStatus(); }
            }
        }

        private async void ShowSelected()
        {
            var sel = _list.SelectedItems;
            int version = ++_readVersion;
            _readTimer.Stop();
            if (sel.Count != 1 || _panePos == ReadingPanePosition.Off)
            {
                _reading.Clear(sel.Count > 1 ? sel.Count + " Elemente sind markiert." : null);
                return;
            }
            var m = sel[0];
            var client = _ctx.Client;
            var block = _ctx.Options.BlockExternalImages;
            try
            {
                var rendered = await System.Threading.Tasks.Task.Run(() => MessageRenderer.Render(client.LoadItem(m.Id), block));
                if (version != _readVersion) return;
                _reading.ShowMessage(rendered);
                if (!m.IsRead)
                {
                    if (_ctx.Options.MarkReadSeconds <= 0) MarkSummariesRead(new List<MessageSummary> { m }, true);
                    else
                    {
                        _readTimer.Interval = _ctx.Options.MarkReadSeconds * 1000;
                        _readTimer.Tag = m;
                        _readTimer.Start();
                    }
                }
            }
            catch (Exception ex)
            {
                if (version == _readVersion) _reading.Clear("Die Nachricht konnte nicht geladen werden:\n" + ex.Message);
            }
        }

        private void OnReadTimer(object sender, EventArgs e)
        {
            _readTimer.Stop();
            var m = _readTimer.Tag as MessageSummary;
            if (m != null && _list.SelectedItems.Count == 1 && _list.SelectedItems[0] == m && !m.IsRead)
                MarkSummariesRead(new List<MessageSummary> { m }, true);
        }

        private async void MarkSummariesRead(List<MessageSummary> items, bool read)
        {
            var changed = items.Where(i => i.IsRead != read).ToList();
            if (changed.Count == 0) return;
            var client = _ctx.Client;
            try
            {
                await System.Threading.Tasks.Task.Run(() => client.SetRead(changed, read));
                if (_current != null) _current.UnreadCount = Math.Max(0, _current.UnreadCount + (read ? -changed.Count : changed.Count));
                _list.Invalidate();
                _tree.Invalidate();
                _favorites.Invalidate();
                RaiseStatus();
            }
            catch (Exception ex)
            {
                Ui.Error(_view.FindForm(), "Der Lesestatus konnte nicht geändert werden.", ex);
            }
        }

        // ------------------------------------------------------------------
        // Befehle
        // ------------------------------------------------------------------

        public void MarkRead(bool read) { MarkSummariesRead(_list.SelectedItems, read); }

        public async void MarkAllRead()
        {
            var folder = _current;
            if (folder == null) return;
            var client = _ctx.Client;
            try
            {
                await Ui.RunAsync(_view, () => client.MarkAllRead(folder.Id));
                foreach (var m in _list.Items) m.IsRead = true;
                folder.UnreadCount = 0;
                _list.Invalidate(); _tree.Invalidate(); _favorites.Invalidate();
                RaiseStatus();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Fehler beim Markieren.", ex); }
        }

        public void Respond(ComposeMode mode)
        {
            var sel = _list.SelectedItems;
            if (sel.Count != 1) return;
            if (!(sel[0].Raw is EmailMessage))
            {
                Ui.Info(_view.FindForm(), "Auf dieses Element kann nicht geantwortet werden.");
                return;
            }
            new ComposeForm(_ctx, mode, sel[0].Id).Show();
        }

        public void OpenSelected()
        {
            var sel = _list.SelectedItems;
            if (sel.Count == 0) return;
            if (sel.Count > 5 && !Ui.Confirm(_view.FindForm(), sel.Count + " Elemente öffnen?")) return;
            foreach (var m in sel)
            {
                if (_current != null && _current.WellKnown == WellKnownFolderName.Drafts)
                    new ComposeForm(_ctx, ComposeMode.OpenDraft, m.Id).Show();
                else
                    new MessageForm(_ctx, this, m).Show();
            }
        }

        public async void DeleteSelected()
        {
            var sel = _list.SelectedItems;
            if (sel.Count == 0) return;
            bool permanent = _current != null && _current.WellKnown == WellKnownFolderName.DeletedItems || (Control.ModifierKeys & Keys.Shift) != 0;
            if (permanent && !Ui.Confirm(_view.FindForm(), "Die markierten Elemente werden endgültig gelöscht. Fortsetzen?")) return;
            if (!permanent && _ctx.Options.ConfirmDelete && !Ui.Confirm(_view.FindForm(), sel.Count + " Element(e) löschen?")) return;
            var client = _ctx.Client;
            try
            {
                await Ui.RunAsync(_view, () => client.Delete(sel.Select(m => m.Id), permanent));
                int unread = sel.Count(m => !m.IsRead);
                if (_current != null) _current.UnreadCount = Math.Max(0, _current.UnreadCount - unread);
                _list.RemoveItems(sel);
                RaiseFoldersChanged();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Die Elemente konnten nicht gelöscht werden.", ex); }
        }

        /// <summary>Löscht eine einzelne Nachricht (aus dem Nachrichtenfenster).</summary>
        public void RemoveFromList(MessageSummary m)
        {
            if (_list.Items.Contains(m)) _list.RemoveItems(new[] { m });
        }

        public async void MoveSelected(bool copy)
        {
            var sel = _list.SelectedItems;
            if (sel.Count == 0 || _root == null) return;
            using (var dlg = new FolderPickerDialog(copy ? "In Ordner kopieren" : "Elemente verschieben", _root, FolderKind.Mail))
            {
                if (dlg.ShowDialog(_view.FindForm()) != DialogResult.OK) return;
                await MoveItems(sel, dlg.SelectedFolder, copy);
            }
        }

        private async System.Threading.Tasks.Task MoveItems(List<MessageSummary> items, MailFolderInfo target, bool copy)
        {
            if (target == null || (_current != null && target.UniqueId == _current.UniqueId)) return;
            var client = _ctx.Client;
            try
            {
                await Ui.RunAsync(_view, () =>
                {
                    if (copy) client.Copy(items.Select(m => m.Id), target.Id);
                    else client.Move(items.Select(m => m.Id), target.Id);
                });
                if (!copy) _list.RemoveItems(items);
                RaiseFoldersChanged();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Die Elemente konnten nicht verschoben werden.", ex); }
        }

        private async void OnMessagesDropped(object sender, FolderDropEventArgs e)
        {
            await MoveItems(e.Items, e.Target, e.Copy);
        }

        public async void ToggleFlag(List<MessageSummary> items)
        {
            if (items.Count == 0) return;
            int status = items[0].FlagStatus == 2 ? 1 : items[0].FlagStatus == 1 ? 0 : 2;
            await SetFlag(items, status);
        }

        public async System.Threading.Tasks.Task SetFlag(List<MessageSummary> items, int status)
        {
            var client = _ctx.Client;
            try
            {
                await Ui.RunAsync(_view, () => client.SetFlag(items, status));
                _list.Invalidate();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Die Kennzeichnung konnte nicht gesetzt werden.", ex); }
        }

        public void ToggleSearch()
        {
            _searchBar.Visible = !_searchBar.Visible;
            if (_searchBar.Visible) _searchText.Focus();
            else if (!string.IsNullOrEmpty(_search)) { _searchText.Text = ""; DoSearch(); }
        }

        private void DoSearch()
        {
            _search = _searchText.Text.Trim();
            if (_search.Length == 0) _search = null;
            LoadMessages(false);
        }

        public async void SaveSelectedAs()
        {
            var sel = _list.SelectedItems;
            if (sel.Count != 1) return;
            var m = sel[0];
            using (var dlg = new SaveFileDialog { Filter = "E-Mail-Nachricht (*.eml)|*.eml", FileName = MessageRenderer.SafeFileName(string.IsNullOrEmpty(m.Subject) ? "Nachricht" : m.Subject) + ".eml" })
            {
                if (dlg.ShowDialog(_view.FindForm()) != DialogResult.OK) return;
                var client = _ctx.Client;
                try
                {
                    var data = await Ui.RunAsync(_view, () => client.LoadMime(m.Id));
                    File.WriteAllBytes(dlg.FileName, data);
                }
                catch (Exception ex) { Ui.Error(_view.FindForm(), "Die Nachricht konnte nicht gespeichert werden.", ex); }
            }
        }

        public void SetReadingPane(ReadingPanePosition pos)
        {
            _panePos = pos;
            _ctx.Store.SetInt("View.ReadingPane", (int)pos);
            _split.Panel2Collapsed = pos == ReadingPanePosition.Off;
            _split.Orientation = pos == ReadingPanePosition.Bottom ? Orientation.Horizontal : Orientation.Vertical;
            _splitRatio = pos == ReadingPanePosition.Bottom ? 0.4 : 0.45;
            ApplySplitRatio();
            if (pos != ReadingPanePosition.Off) ShowSelected();
        }

        public ReadingPanePosition ReadingPanePosition { get { return _panePos; } }

        private void ApplySplitRatio()
        {
            int total = _split.Orientation == Orientation.Vertical ? _split.Width : _split.Height;
            if (total < 100 || _split.Panel2Collapsed) return;
            _applyingRatio = true;
            try { _split.SplitterDistance = Math.Max(120, Math.Min(total - 120, (int)(total * _splitRatio))); }
            catch { }
            finally { _applyingRatio = false; }
        }

        private void NewMailFromMailto(string mailto)
        {
            var parsed = MailtoParser.Parse(mailto);
            new ComposeForm(_ctx, ComposeMode.New, null, parsed.To, parsed.Subject, parsed.Body).Show();
        }

        private async void RespondToMeeting(string response)
        {
            var current = _reading.Current;
            var req = current != null ? current.Item as MeetingRequest : null;
            var summary = _list.SelectedItems.FirstOrDefault();
            if (req == null) return;
            if (!await MeetingResponder.Respond(_view.FindForm(), req, response)) return;
            // Exchange verschiebt die beantwortete Anfrage nach "Gelöschte Objekte"
            if (summary != null) _list.RemoveItems(new[] { summary });
            _ctx.RaiseFolderChanged(WellKnownFolderName.Calendar);
        }

        private async void OpenItemAttachment(Attachment a)
        {
            var ia = a as ItemAttachment;
            if (ia == null) return;
            try
            {
                await Ui.RunAsync(_view, () => ia.Load(BodyType.HTML));
                var block = _ctx.Options.BlockExternalImages;
                var rendered = await Ui.RunAsync(_view, () => MessageRenderer.Render(ia.Item, block));
                new MessageForm(_ctx, null, null, rendered).Show();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Die angehängte Nachricht konnte nicht geöffnet werden.", ex); }
        }

        // ------------------------------------------------------------------
        // Kontextmenüs
        // ------------------------------------------------------------------

        private ContextMenuStrip CreateMessageMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add(OfficeForm.Item("Ö&ffnen", "open", Keys.None, (s, e) => OpenSelected()));
            menu.Items.Add(OfficeForm.Item("&Drucken", "print", Keys.None, (s, e) => Print()));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(OfficeForm.Item("&Antworten", "reply", Keys.None, (s, e) => Respond(ComposeMode.Reply)));
            menu.Items.Add(OfficeForm.Item("Allen a&ntworten", "replyall", Keys.None, (s, e) => Respond(ComposeMode.ReplyAll)));
            menu.Items.Add(OfficeForm.Item("&Weiterleiten", "forward", Keys.None, (s, e) => Respond(ComposeMode.Forward)));
            menu.Items.Add(new ToolStripSeparator());
            var flag = OfficeForm.Item("Zur &Nachverfolgung", "flag", Keys.None, null);
            flag.DropDownItems.Add(OfficeForm.Item("Kennzeichnen", "flag", Keys.None, async (s, e) => await SetFlag(_list.SelectedItems, 2)));
            flag.DropDownItems.Add(OfficeForm.Item("Als erledigt kennzeichnen", "flagdone", Keys.None, async (s, e) => await SetFlag(_list.SelectedItems, 1)));
            flag.DropDownItems.Add(OfficeForm.Item("Kennzeichnung löschen", null, Keys.None, async (s, e) => await SetFlag(_list.SelectedItems, 0)));
            menu.Items.Add(flag);
            menu.Items.Add(OfficeForm.Item("Als &gelesen markieren", "markread", Keys.None, (s, e) => MarkRead(true)));
            menu.Items.Add(OfficeForm.Item("Als &ungelesen markieren", "markunread", Keys.None, (s, e) => MarkRead(false)));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(OfficeForm.Item("In Ordner &verschieben...", "move", Keys.None, (s, e) => MoveSelected(false)));
            menu.Items.Add(OfficeForm.Item("In Ordner &kopieren...", "copy", Keys.None, (s, e) => MoveSelected(true)));
            menu.Items.Add(OfficeForm.Item("&Löschen", "delete", Keys.None, (s, e) => DeleteSelected()));
            return menu;
        }

        private ContextMenuStrip CreateFolderMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add(OfficeForm.Item("&Neuer Ordner...", "folder", Keys.None, (s, e) => NewFolder()));
            menu.Items.Add(OfficeForm.Item("&Umbenennen...", null, Keys.None, (s, e) => RenameFolder()));
            menu.Items.Add(OfficeForm.Item("Ordner &löschen", "delete", Keys.None, (s, e) => DeleteFolder()));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(OfficeForm.Item("Alle als &gelesen markieren", "markread", Keys.None, (s, e) => MarkAllRead()));
            var empty = OfficeForm.Item("Ordner &leeren", "trash", Keys.None, (s, e) => EmptyFolder(_tree.SelectedFolder));
            menu.Items.Add(empty);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(OfficeForm.Item("&Aktualisieren", "refresh", Keys.None, (s, e) => RefreshData()));
            menu.Opening += (s, e) =>
            {
                var f = _tree.SelectedFolder;
                bool isSystem = f == null || f.IsRoot || f.WellKnown.HasValue;
                menu.Items[1].Enabled = !isSystem;
                menu.Items[2].Enabled = !isSystem;
                empty.Visible = f != null && (f.WellKnown == WellKnownFolderName.DeletedItems || f.WellKnown == WellKnownFolderName.JunkEmail);
            };
            return menu;
        }

        public async void NewFolder()
        {
            var parent = _tree.SelectedFolder ?? _root;
            if (parent == null) return;
            var name = InputDialog.Show(_view.FindForm(), "Neuen Ordner erstellen", "Name:", "", "Ordner wird erstellt in: " + FolderTreeView.GermanName(parent));
            if (string.IsNullOrWhiteSpace(name)) return;
            var client = _ctx.Client;
            try
            {
                await Ui.RunAsync(_view, () => client.CreateFolder(parent.Id, name.Trim(), "IPF.Note"));
                RaiseFoldersChanged();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Der Ordner konnte nicht erstellt werden.", ex); }
        }

        public async void RenameFolder()
        {
            var f = _tree.SelectedFolder;
            if (f == null || f.IsRoot || f.WellKnown.HasValue) return;
            var name = InputDialog.Show(_view.FindForm(), "Ordner umbenennen", "Neuer Name:", f.DisplayName, null);
            if (string.IsNullOrWhiteSpace(name) || name == f.DisplayName) return;
            var client = _ctx.Client;
            try
            {
                await Ui.RunAsync(_view, () => client.RenameFolder(f.Id, name.Trim()));
                RaiseFoldersChanged();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Der Ordner konnte nicht umbenannt werden.", ex); }
        }

        public async void DeleteFolder()
        {
            var f = _tree.SelectedFolder;
            if (f == null || f.IsRoot || f.WellKnown.HasValue) return;
            if (!Ui.Confirm(_view.FindForm(), "Möchten Sie den Ordner \"" + f.DisplayName + "\" und alle darin enthaltenen Elemente wirklich löschen?\n\nDer Ordner wird in \"Gelöschte Objekte\" verschoben.")) return;
            var client = _ctx.Client;
            try
            {
                await Ui.RunAsync(_view, () => client.DeleteFolder(f.Id));
                if (_current == f)
                {
                    _current = null;
                    _list.SetItems(new List<MessageSummary>(), false);
                    _reading.Clear();
                }
                RaiseFoldersChanged();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Der Ordner konnte nicht gelöscht werden.", ex); }
        }

        public async void EmptyFolder(MailFolderInfo f)
        {
            if (f == null) return;
            if (!Ui.Confirm(_view.FindForm(), "Alle Elemente im Ordner \"" + FolderTreeView.GermanName(f) + "\" werden endgültig gelöscht. Fortsetzen?")) return;
            var client = _ctx.Client;
            try
            {
                await Ui.RunAsync(_view, () => client.EmptyFolder(f.Id));
                if (_current == f) _list.SetItems(new List<MessageSummary>(), false);
                RaiseFoldersChanged();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Der Ordner konnte nicht geleert werden.", ex); }
        }

        public MailFolderInfo FindFolder(WellKnownFolderName wk)
        {
            return _root == null ? null : _root.Descendants().FirstOrDefault(f => f.WellKnown == wk);
        }
    }

    /// <summary>Beantwortet Besprechungsanfragen (Annehmen / Mit Vorbehalt / Ablehnen) und sendet die Antwort.</summary>
    public static class MeetingResponder
    {
        public static async System.Threading.Tasks.Task<bool> Respond(Form owner, MeetingRequest req, string response)
        {
            var verb = response == "accept" ? "Zusage" : response == "tentative" ? "Zusage mit Vorbehalt" : "Absage";
            if (!Ui.Confirm(owner, "Die " + verb + " wird jetzt an den Organisator gesendet. Fortsetzen?")) return false;
            try
            {
                await Ui.RunAsync(owner, () =>
                {
                    switch (response)
                    {
                        case "accept": req.Accept(true); break;
                        case "tentative": req.AcceptTentatively(true); break;
                        default: req.Decline(true); break;
                    }
                });
                return true;
            }
            catch (Exception ex)
            {
                Ui.Error(owner, "Die Antwort konnte nicht gesendet werden.", ex);
                return false;
            }
        }
    }

    /// <summary>Einfacher Eingabedialog.</summary>
    public static class InputDialog
    {
        public static string Show(IWin32Window owner, string title, string label, string value, string hint)
        {
            using (var f = new OfficeForm { Text = title, ClientSize = new Size(360, hint == null ? 110 : 130), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false })
            {
                var lbl = new Label { Text = label, Location = new Point(12, 14), AutoSize = true };
                var box = new TextBox { Text = value, Location = new Point(12, 34), Width = 334 };
                f.Controls.Add(lbl); f.Controls.Add(box);
                int y = 66;
                if (hint != null) { f.Controls.Add(new Label { Text = hint, Location = new Point(12, 60), AutoSize = true, ForeColor = Color.DimGray }); y = 86; }
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(190, y) };
                var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, Location = new Point(272, y) };
                f.Controls.Add(ok); f.Controls.Add(cancel);
                f.AcceptButton = ok; f.CancelButton = cancel;
                return f.ShowDialog(owner) == DialogResult.OK ? box.Text : null;
            }
        }
    }

    /// <summary>Zerlegt mailto:-Links.</summary>
    public static class MailtoParser
    {
        public class Result { public string To, Subject, Body; }

        public static Result Parse(string mailto)
        {
            var r = new Result { To = "", Subject = "", Body = "" };
            if (string.IsNullOrEmpty(mailto)) return r;
            var s = mailto.Substring(mailto.IndexOf(':') + 1);
            var q = s.IndexOf('?');
            r.To = Uri.UnescapeDataString(q >= 0 ? s.Substring(0, q) : s).Replace(",", ";");
            if (q >= 0)
            {
                foreach (var part in s.Substring(q + 1).Split('&'))
                {
                    var kv = part.Split(new[] { '=' }, 2);
                    if (kv.Length != 2) continue;
                    var val = Uri.UnescapeDataString(kv[1].Replace("+", " "));
                    switch (kv[0].ToLowerInvariant())
                    {
                        case "subject": r.Subject = val; break;
                        case "body": r.Body = val; break;
                        case "cc": r.To += (r.To.Length > 0 ? "; " : "") + val; break;
                    }
                }
            }
            return r;
        }
    }
}
