using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common.Icons;
using BenteOffice.Common.Theming;
using BenteOffice.Mail.Exchange;
using Microsoft.Exchange.WebServices.Data;

namespace BenteOffice.Mail.UI
{
    /// <summary>Ordnerbaum mit fett gedruckten Ordnern und blauer Anzahl ungelesener Elemente.</summary>
    public class FolderTreeView : TreeView, IThemeable
    {
        private readonly Dictionary<string, TreeNode> _nodes = new Dictionary<string, TreeNode>();
        private readonly Func<MailFolderInfo, bool> _filter;

        /// <summary>Nachrichten wurden auf einen Ordner gezogen.</summary>
        public event EventHandler<FolderDropEventArgs> MessagesDropped;

        public FolderTreeView(Func<MailFolderInfo, bool> filter)
        {
            _filter = filter;
            DrawMode = TreeViewDrawMode.OwnerDrawText;
            HideSelection = false;
            ShowLines = false;
            ShowRootLines = true;
            FullRowSelect = false;
            BorderStyle = BorderStyle.None;
            ItemHeight = 20;
            Indent = 14;
            ImageList = new ImageList { ColorDepth = ColorDepth.Depth32Bit, ImageSize = new Size(16, 16) };
            foreach (var n in new[] { "mailbox", "inbox", "drafts", "sent", "outbox", "trash", "junk", "calendar", "contacts", "tasks", "note", "folder", "open", "search" })
                ImageList.Images.Add(n, IconFactory.Get(n));
            AllowDrop = true;
        }

        public void ApplyTheme(OfficeTheme theme) { Invalidate(); }

        public static string IconFor(MailFolderInfo f)
        {
            if (f.IsRoot) return "mailbox";
            if (f.WellKnown.HasValue)
            {
                switch (f.WellKnown.Value)
                {
                    case WellKnownFolderName.Inbox: return "inbox";
                    case WellKnownFolderName.Drafts: return "drafts";
                    case WellKnownFolderName.SentItems: return "sent";
                    case WellKnownFolderName.Outbox: return "outbox";
                    case WellKnownFolderName.DeletedItems: return "trash";
                    case WellKnownFolderName.JunkEmail: return "junk";
                }
            }
            switch (f.Kind)
            {
                case FolderKind.Calendar: return "calendar";
                case FolderKind.Contacts: return "contacts";
                case FolderKind.Tasks: return "tasks";
                case FolderKind.Notes: return "note";
            }
            return "folder";
        }

        public static string GermanName(MailFolderInfo f)
        {
            // Exchange liefert die Namen in der Postfachsprache; bei englischen Postfächern übersetzen.
            if (!f.WellKnown.HasValue) return f.DisplayName;
            switch (f.WellKnown.Value)
            {
                case WellKnownFolderName.Inbox: return f.DisplayName == "Inbox" ? "Posteingang" : f.DisplayName;
                case WellKnownFolderName.Drafts: return f.DisplayName == "Drafts" ? "Entwürfe" : f.DisplayName;
                case WellKnownFolderName.SentItems: return f.DisplayName == "Sent Items" ? "Gesendete Objekte" : f.DisplayName;
                case WellKnownFolderName.Outbox: return f.DisplayName == "Outbox" ? "Postausgang" : f.DisplayName;
                case WellKnownFolderName.DeletedItems: return f.DisplayName == "Deleted Items" ? "Gelöschte Objekte" : f.DisplayName;
                case WellKnownFolderName.JunkEmail: return f.DisplayName == "Junk E-Mail" ? "Junk-E-Mail" : f.DisplayName;
                case WellKnownFolderName.Calendar: return f.DisplayName == "Calendar" ? "Kalender" : f.DisplayName;
                case WellKnownFolderName.Contacts: return f.DisplayName == "Contacts" ? "Kontakte" : f.DisplayName;
                case WellKnownFolderName.Tasks: return f.DisplayName == "Tasks" ? "Aufgaben" : f.DisplayName;
                case WellKnownFolderName.Notes: return f.DisplayName == "Notes" ? "Notizen" : f.DisplayName;
            }
            return f.DisplayName;
        }

        private bool Include(MailFolderInfo f)
        {
            if (_filter == null || f.IsRoot) return true;
            return _filter(f) || f.Descendants().Any(_filter);
        }

        /// <summary>True, während der Baum neu aufgebaut wird (AfterSelect dann ignorieren).</summary>
        public bool IsLoading { get; private set; }

        public void LoadTree(MailFolderInfo root, string selectUniqueId)
        {
            IsLoading = true;
            try { LoadTreeCore(root, selectUniqueId); }
            finally { IsLoading = false; }
        }

        private void LoadTreeCore(MailFolderInfo root, string selectUniqueId)
        {
            BeginUpdate();
            Nodes.Clear();
            _nodes.Clear();
            var rootNode = CreateNode(root);
            Nodes.Add(rootNode);
            AddChildren(rootNode, root);
            rootNode.Expand();
            TreeNode sel;
            if (selectUniqueId != null && _nodes.TryGetValue(selectUniqueId, out sel)) SelectedNode = sel;
            EndUpdate();
        }

        private TreeNode CreateNode(MailFolderInfo f)
        {
            var icon = IconFor(f);
            var n = new TreeNode(GermanName(f)) { Tag = f, ImageKey = icon, SelectedImageKey = icon };
            if (f.UniqueId != null) _nodes[f.UniqueId] = n;
            return n;
        }

        private void AddChildren(TreeNode node, MailFolderInfo f)
        {
            foreach (var c in f.Children)
            {
                if (!Include(c)) continue;
                var child = CreateNode(c);
                node.Nodes.Add(child);
                AddChildren(child, c);
                if (c.WellKnown == WellKnownFolderName.Inbox) child.Expand();
            }
        }

        public MailFolderInfo SelectedFolder
        {
            get { return SelectedNode != null ? SelectedNode.Tag as MailFolderInfo : null; }
        }

        public void SelectFolder(string uniqueId)
        {
            TreeNode n;
            if (uniqueId != null && _nodes.TryGetValue(uniqueId, out n)) SelectedNode = n;
        }

        public void UpdateCounts(Dictionary<string, int> unread)
        {
            foreach (var kv in _nodes)
            {
                int c;
                var f = (MailFolderInfo)kv.Value.Tag;
                if (unread.TryGetValue(kv.Key, out c) && c != f.UnreadCount) f.UnreadCount = c;
            }
            Invalidate();
        }

        private static bool ShowCount(MailFolderInfo f)
        {
            if (f.Kind != FolderKind.Mail || f.IsRoot) return false;
            // Wie in Outlook: Entwürfe zeigen die Gesamtzahl, Gesendete Objekte nichts
            return f.WellKnown != WellKnownFolderName.SentItems && f.WellKnown != WellKnownFolderName.Outbox;
        }

        protected override void OnDrawNode(DrawTreeNodeEventArgs e)
        {
            var f = e.Node.Tag as MailFolderInfo;
            if (f == null || e.Bounds.IsEmpty) { e.DrawDefault = true; return; }
            var t = ThemeManager.Current;
            bool selected = (e.State & TreeNodeStates.Selected) != 0 || e.Node == _dropHighlight;
            bool focused = Focused;
            int count = f.WellKnown == WellKnownFolderName.Drafts ? f.TotalCount : f.UnreadCount;
            bool bold = ShowCount(f) && count > 0;
            using (var boldFont = new Font(Font, FontStyle.Bold))
            {
                var font = bold ? boldFont : Font;
                var textSize = TextRenderer.MeasureText(e.Graphics, e.Node.Text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                var countText = bold ? (f.WellKnown == WellKnownFolderName.Drafts ? " [" + count + "]" : " (" + count + ")") : "";
                var countSize = countText.Length > 0 ? TextRenderer.MeasureText(e.Graphics, countText, font, Size.Empty, TextFormatFlags.NoPadding) : Size.Empty;
                var rect = new Rectangle(e.Bounds.X, e.Bounds.Y + 1, textSize.Width + countSize.Width + 4, e.Bounds.Height - 2);
                if (selected)
                {
                    using (var b = new SolidBrush(focused ? t.Accent : t.AccentLight)) e.Graphics.FillRectangle(b, rect);
                }
                var fore = selected && focused ? Color.White : ForeColor;
                TextRenderer.DrawText(e.Graphics, e.Node.Text, font, new Point(rect.X + 2, rect.Y + (rect.Height - textSize.Height) / 2), fore, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                if (countText.Length > 0)
                    TextRenderer.DrawText(e.Graphics, countText, font, new Point(rect.X + 2 + textSize.Width, rect.Y + (rect.Height - textSize.Height) / 2), selected && focused ? Color.White : Color.FromArgb(0, 0, 220), TextFormatFlags.NoPadding);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right)
            {
                var n = GetNodeAt(e.Location);
                if (n != null) SelectedNode = n;
            }
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            if (!e.Data.GetDataPresent(typeof(MessageDragData))) { e.Effect = DragDropEffects.None; return; }
            var n = GetNodeAt(PointToClient(new Point(e.X, e.Y)));
            var f = n != null ? n.Tag as MailFolderInfo : null;
            if (f == null || f.IsRoot) { e.Effect = DragDropEffects.None; return; }
            e.Effect = (e.KeyState & 8) != 0 ? DragDropEffects.Copy : DragDropEffects.Move;
            if (SelectedNode != n) { _dropHighlight = n; Invalidate(); }
        }

        private TreeNode _dropHighlight;

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            _dropHighlight = null;
            Invalidate();
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            _dropHighlight = null;
            Invalidate();
            var data = e.Data.GetData(typeof(MessageDragData)) as MessageDragData;
            var n = GetNodeAt(PointToClient(new Point(e.X, e.Y)));
            var f = n != null ? n.Tag as MailFolderInfo : null;
            if (data == null || f == null || f.IsRoot) return;
            var h = MessagesDropped;
            if (h != null) h(this, new FolderDropEventArgs(f, data.Items, e.Effect == DragDropEffects.Copy));
        }
    }

    public class FolderDropEventArgs : EventArgs
    {
        public FolderDropEventArgs(MailFolderInfo target, List<MessageSummary> items, bool copy)
        {
            Target = target; Items = items; Copy = copy;
        }

        public MailFolderInfo Target { get; private set; }
        public List<MessageSummary> Items { get; private set; }
        public bool Copy { get; private set; }
    }

    /// <summary>Dialog "Elemente verschieben" / "In Ordner kopieren".</summary>
    public class FolderPickerDialog : Common.Controls.OfficeForm
    {
        private readonly FolderTreeView _tree;

        public MailFolderInfo SelectedFolder { get { return _tree.SelectedFolder; } }

        public FolderPickerDialog(string title, MailFolderInfo root, FolderKind kind)
        {
            Text = title;
            ClientSize = new Size(340, 400);
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            _tree = new FolderTreeView(f => f.Kind == kind) { Dock = DockStyle.Fill, BorderStyle = BorderStyle.Fixed3D };
            _tree.LoadTree(root, null);
            _tree.ExpandAll();
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(4) };
            var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel };
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK };
            buttons.Controls.Add(cancel); buttons.Controls.Add(ok);
            AcceptButton = ok; CancelButton = cancel;
            var lbl = new Label { Text = "Ausgewählte Elemente in folgenden Ordner:", Dock = DockStyle.Top, Height = 24, Padding = new Padding(6, 6, 0, 0) };
            var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6, 0, 6, 0) };
            body.Controls.Add(_tree);
            Controls.Add(body); Controls.Add(buttons); Controls.Add(lbl);
            ok.Click += (s, e) => { if (SelectedFolder == null || SelectedFolder.IsRoot) DialogResult = DialogResult.None; };
        }
    }
}
