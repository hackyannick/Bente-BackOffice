using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common.Icons;
using BenteOffice.Common.Theming;
using BenteOffice.Mail.Exchange;
using Microsoft.Exchange.WebServices.Data;

namespace BenteOffice.Mail.UI
{
    public enum ArrangeBy { Date, From, Subject, Importance, Flag, Attachments }

    /// <summary>
    /// Zweizeilige Nachrichtenliste mit Gruppierung nach Datum ("Heute", "Gestern", ...)
    /// im Stil von Office 2003.
    /// </summary>
    public class MessageListView : Control, IThemeable
    {
        private const int HeaderBarHeight = 22;
        private const int GroupHeight = 22;
        private const int ItemHeight = 36;
        private const int FlagWidth = 20;

        private class Row
        {
            public bool IsGroup;
            public string GroupTitle;
            public string GroupKey;
            public int Count;
            public MessageSummary Item;
            public int Top;
            public int Height;
        }

        private List<MessageSummary> _items = new List<MessageSummary>();
        private readonly List<Row> _rows = new List<Row>();
        private readonly HashSet<MessageSummary> _selected = new HashSet<MessageSummary>();
        private readonly HashSet<string> _collapsed = new HashSet<string>();
        private MessageSummary _focus;
        private MessageSummary _anchor;
        private readonly VScrollBar _scroll = new VScrollBar();
        private int _totalHeight;
        private Point _mouseDown;
        private bool _mayDrag;
        private ArrangeBy _arrange = ArrangeBy.Date;
        private bool _descending = true;

        public event EventHandler SelectionChanged;
        public event EventHandler ItemActivated;
        public event EventHandler DeleteRequested;
        public event EventHandler<MessageEventArgs> FlagClicked;
        public event EventHandler ArrangeChanged;

        public bool ShowRecipients { get; set; }
        public string EmptyText { get; set; }

        public MessageListView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.UserPaint | ControlStyles.Selectable, true);
            BackColor = SystemColors.Window;
            _scroll.Dock = DockStyle.Right;
            _scroll.SmallChange = ItemHeight;
            _scroll.ValueChanged += (s, e) => Invalidate();
            Controls.Add(_scroll);
            EmptyText = "Es gibt keine anzuzeigenden Elemente in dieser Ansicht.";
            TabStop = true;
        }

        public ArrangeBy Arrange
        {
            get { return _arrange; }
            set { _arrange = value; Rebuild(); var h = ArrangeChanged; if (h != null) h(this, EventArgs.Empty); }
        }

        public bool Descending
        {
            get { return _descending; }
            set { _descending = value; Rebuild(); }
        }

        public IList<MessageSummary> Items { get { return _items.AsReadOnly(); } }

        public List<MessageSummary> SelectedItems
        {
            get { return _items.Where(i => _selected.Contains(i)).ToList(); }
        }

        public MessageSummary FocusedItem { get { return _focus; } }

        public void ApplyTheme(OfficeTheme theme) { Invalidate(); }

        // ------------------------------------------------------------------
        // Daten
        // ------------------------------------------------------------------

        public void SetItems(List<MessageSummary> items, bool keepSelection)
        {
            var oldSel = keepSelection ? new HashSet<string>(_selected.Select(s => s.Id.UniqueId)) : new HashSet<string>();
            var oldFocus = keepSelection && _focus != null ? _focus.Id.UniqueId : null;
            _items = items ?? new List<MessageSummary>();
            _selected.Clear();
            _focus = null;
            if (keepSelection)
            {
                foreach (var i in _items)
                {
                    var key = i.Raw != null && i.Raw.Id != null ? i.Raw.Id.UniqueId : null;
                    if (key == null) continue;
                    if (oldSel.Contains(key)) _selected.Add(i);
                    if (oldFocus != null && key == oldFocus) _focus = i;
                }
            }
            _anchor = _focus;
            if (!keepSelection) _scroll.Value = 0;
            Rebuild();
            RaiseSelection();
        }

        public void AppendItems(IEnumerable<MessageSummary> items)
        {
            _items.AddRange(items);
            Rebuild();
        }

        public void RemoveItems(IEnumerable<MessageSummary> items)
        {
            var set = new HashSet<MessageSummary>(items);
            if (set.Count == 0) return;
            // Nach dem Löschen die nächste Nachricht markieren (wie Outlook)
            var ordered = _rows.Where(r => !r.IsGroup).Select(r => r.Item).ToList();
            int idx = _focus != null ? ordered.IndexOf(_focus) : -1;
            MessageSummary next = null;
            for (int i = idx + 1; i < ordered.Count && next == null; i++) if (!set.Contains(ordered[i])) next = ordered[i];
            for (int i = idx - 1; i >= 0 && next == null; i--) if (!set.Contains(ordered[i])) next = ordered[i];

            _items.RemoveAll(set.Contains);
            _selected.Clear();
            _focus = next;
            _anchor = next;
            if (next != null) _selected.Add(next);
            Rebuild();
            RaiseSelection();
        }

        public void RefreshItem(MessageSummary item) { Invalidate(); }

        public void SelectItem(MessageSummary item)
        {
            _selected.Clear();
            if (item != null) _selected.Add(item);
            _focus = _anchor = item;
            EnsureVisible(item);
            Invalidate();
            RaiseSelection();
        }

        public void SelectAll()
        {
            foreach (var i in _items) _selected.Add(i);
            Invalidate();
            RaiseSelection();
        }

        private void RaiseSelection()
        {
            var h = SelectionChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private string GroupKeyFor(MessageSummary m, out string title)
        {
            switch (_arrange)
            {
                case ArrangeBy.From:
                    title = (ShowRecipients ? "An: " : "Von: ") + (ShowRecipients ? m.DisplayTo : m.FromName);
                    return title;
                case ArrangeBy.Subject:
                    var subj = NormalizeSubject(m.Subject);
                    title = "Betreff: " + (subj.Length == 0 ? "(Kein Betreff)" : subj);
                    return title.ToLowerInvariant();
                case ArrangeBy.Importance:
                    title = "Wichtigkeit: " + (m.Importance == Importance.High ? "Hoch" : m.Importance == Importance.Low ? "Niedrig" : "Normal");
                    return title;
                case ArrangeBy.Flag:
                    title = m.FlagStatus == 2 ? "Kennzeichnung: Zur Nachverfolgung" : m.FlagStatus == 1 ? "Kennzeichnung: Erledigt" : "Kennzeichnung: Keine";
                    return title;
                case ArrangeBy.Attachments:
                    title = m.HasAttachments ? "Anlagen: Mit Anlagen" : "Anlagen: Ohne Anlagen";
                    return title;
                default:
                    title = "Datum: " + DateGroup(ShowRecipients ? (m.Sent == DateTime.MinValue ? m.Received : m.Sent) : m.Received);
                    return title;
            }
        }

        public static string NormalizeSubject(string s)
        {
            s = (s ?? "").Trim();
            string[] prefixes = { "AW:", "WG:", "RE:", "FW:", "FWD:", "Antwort:", "WG :", "AW :" };
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (var p in prefixes)
                    if (s.StartsWith(p, StringComparison.OrdinalIgnoreCase)) { s = s.Substring(p.Length).Trim(); changed = true; }
            }
            return s;
        }

        private static string DateGroup(DateTime d)
        {
            var today = DateTime.Today;
            if (d >= today) return d > today.AddDays(1) ? "Zukünftig" : "Heute";
            if (d >= today.AddDays(-1)) return "Gestern";
            int dow = ((int)today.DayOfWeek + 6) % 7; // Montag = 0
            var weekStart = today.AddDays(-dow);
            if (d >= weekStart) return CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(d.DayOfWeek);
            if (d >= weekStart.AddDays(-7)) return "Letzte Woche";
            if (d >= weekStart.AddDays(-14)) return "Vor zwei Wochen";
            if (d >= weekStart.AddDays(-21)) return "Vor drei Wochen";
            var monthStart = new DateTime(today.Year, today.Month, 1);
            if (d >= monthStart) return "Früher in diesem Monat";
            if (d >= monthStart.AddMonths(-1)) return "Letzten Monat";
            return "Älter";
        }

        private void Rebuild()
        {
            IEnumerable<MessageSummary> sorted;
            Func<MessageSummary, DateTime> date = m => ShowRecipients && m.Sent != DateTime.MinValue ? m.Sent : m.Received;
            switch (_arrange)
            {
                case ArrangeBy.From:
                    sorted = _items.OrderBy(m => ShowRecipients ? m.DisplayTo : m.FromName, StringComparer.CurrentCultureIgnoreCase).ThenByDescending(date);
                    break;
                case ArrangeBy.Subject:
                    sorted = _items.OrderBy(m => NormalizeSubject(m.Subject), StringComparer.CurrentCultureIgnoreCase).ThenByDescending(date);
                    break;
                case ArrangeBy.Importance:
                    sorted = _items.OrderByDescending(m => (int)m.Importance).ThenByDescending(date);
                    break;
                case ArrangeBy.Flag:
                    sorted = _items.OrderByDescending(m => m.FlagStatus).ThenByDescending(date);
                    break;
                case ArrangeBy.Attachments:
                    sorted = _items.OrderByDescending(m => m.HasAttachments).ThenByDescending(date);
                    break;
                default:
                    sorted = _descending ? _items.OrderByDescending(date) : _items.OrderBy(date);
                    break;
            }
            if (_arrange != ArrangeBy.Date && !_descending) sorted = sorted.Reverse();

            _rows.Clear();
            Row group = null;
            int y = 0;
            foreach (var m in sorted)
            {
                string title;
                var key = GroupKeyFor(m, out title);
                if (group == null || group.GroupKey != key)
                {
                    group = new Row { IsGroup = true, GroupKey = key, GroupTitle = title, Top = y, Height = GroupHeight };
                    _rows.Add(group);
                    y += GroupHeight;
                }
                group.Count++;
                if (_collapsed.Contains(key)) continue;
                _rows.Add(new Row { Item = m, Top = y, Height = ItemHeight });
                y += ItemHeight;
            }
            _totalHeight = y;
            UpdateScroll();
            Invalidate();
        }

        private int ViewHeight { get { return Math.Max(0, Height - HeaderBarHeight); } }

        private void UpdateScroll()
        {
            int max = Math.Max(0, _totalHeight - ViewHeight);
            _scroll.Visible = max > 0;
            _scroll.Maximum = Math.Max(0, _totalHeight);
            _scroll.LargeChange = Math.Max(1, ViewHeight);
            if (_scroll.Value > max) _scroll.Value = max;
            _scroll.Top = HeaderBarHeight;
            _scroll.Height = ViewHeight;
            _scroll.Dock = DockStyle.None;
            _scroll.Left = Width - _scroll.Width;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateScroll();
        }

        private int ContentWidth { get { return Width - (_scroll.Visible ? _scroll.Width : 0); } }

        private void EnsureVisible(MessageSummary item)
        {
            var row = _rows.FirstOrDefault(r => r.Item == item);
            if (row == null) return;
            int max = Math.Max(0, _totalHeight - ViewHeight);
            if (row.Top < _scroll.Value) _scroll.Value = Math.Min(max, row.Top);
            else if (row.Top + row.Height > _scroll.Value + ViewHeight) _scroll.Value = Math.Min(max, row.Top + row.Height - ViewHeight);
        }

        // ------------------------------------------------------------------
        // Zeichnen
        // ------------------------------------------------------------------

        protected override void OnPaint(PaintEventArgs e)
        {
            var t = ThemeManager.Current;
            var g = e.Graphics;
            g.Clear(BackColor);

            // Kopfzeile "Angeordnet nach: Datum"
            var hdr = new Rectangle(0, 0, Width, HeaderBarHeight);
            using (var br = new System.Drawing.Drawing2D.LinearGradientBrush(hdr, t.ToolBegin, t.ToolMiddle, 90f)) g.FillRectangle(br, hdr);
            using (var p = new Pen(t.ToolBorder)) g.DrawLine(p, 0, HeaderBarHeight - 1, Width, HeaderBarHeight - 1);
            var arrangeText = "Angeordnet nach: " + ArrangeName(_arrange);
            var orderText = _arrange == ArrangeBy.Date ? (_descending ? "Neueste oben" : "Älteste oben") : (_descending ? "Z bis A" : "A bis Z");
            TextRenderer.DrawText(g, arrangeText, Font, new Rectangle(6, 0, Width / 2 + 40, HeaderBarHeight), t.IsDark ? Color.White : Color.Black, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            var orderRect = new Rectangle(Width / 2, 0, Width / 2 - 6, HeaderBarHeight);
            TextRenderer.DrawText(g, orderText + " ▾", Font, orderRect, t.IsDark ? Color.White : Color.Black, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);

            g.SetClip(new Rectangle(0, HeaderBarHeight, ContentWidth, ViewHeight));
            if (_rows.Count == 0)
            {
                TextRenderer.DrawText(g, EmptyText, Font, new Rectangle(0, HeaderBarHeight + 10, ContentWidth, 40), Color.Gray, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
                return;
            }

            int offset = _scroll.Visible ? _scroll.Value : 0;
            bool focused = ContainsFocus;
            using (var bold = new Font(Font, FontStyle.Bold))
            using (var groupFont = new Font(Font.FontFamily, Font.Size, FontStyle.Bold))
            {
                foreach (var row in _rows)
                {
                    int y = row.Top - offset + HeaderBarHeight;
                    if (y + row.Height < HeaderBarHeight) continue;
                    if (y > Height) break;
                    var r = new Rectangle(0, y, ContentWidth, row.Height);
                    if (row.IsGroup) DrawGroup(g, row, r, groupFont, t);
                    else DrawItem(g, row.Item, r, bold, focused, t);
                }
            }
        }

        private static string ArrangeName(ArrangeBy a)
        {
            switch (a)
            {
                case ArrangeBy.From: return "Von";
                case ArrangeBy.Subject: return "Betreff";
                case ArrangeBy.Importance: return "Wichtigkeit";
                case ArrangeBy.Flag: return "Kennzeichnung";
                case ArrangeBy.Attachments: return "Anlagen";
                default: return "Datum";
            }
        }

        private void DrawGroup(Graphics g, Row row, Rectangle r, Font font, OfficeTheme t)
        {
            bool collapsed = _collapsed.Contains(row.GroupKey);
            var col = t.IsDark ? Color.FromArgb(60, 60, 60) : t.HeaderEnd;
            // +/- Kästchen
            var box = new Rectangle(4, r.Y + 6, 9, 9);
            g.FillRectangle(Brushes.White, box);
            using (var p = new Pen(Color.Gray)) g.DrawRectangle(p, box);
            g.DrawLine(Pens.Black, box.X + 2, box.Y + 4, box.X + 6, box.Y + 4);
            if (collapsed) g.DrawLine(Pens.Black, box.X + 4, box.Y + 2, box.X + 4, box.Y + 6);
            TextRenderer.DrawText(g, row.GroupTitle + (collapsed ? "  (" + row.Count + " Elemente)" : ""), font, new Rectangle(18, r.Y, r.Width - 20, r.Height), col, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            using (var p = new Pen(t.Border)) g.DrawLine(p, 2, r.Bottom - 2, r.Right - 2, r.Bottom - 2);
        }

        private void DrawItem(Graphics g, MessageSummary m, Rectangle r, Font bold, bool focused, OfficeTheme t)
        {
            bool sel = _selected.Contains(m);
            Color fore = SystemColors.WindowText, sub = Color.FromArgb(80, 80, 80);
            if (sel)
            {
                using (var b = new SolidBrush(focused ? t.Accent : t.AccentLight)) g.FillRectangle(b, r);
                if (focused) { fore = Color.White; sub = Color.White; }
            }
            if (m == _focus && focused)
                ControlPaint.DrawFocusRectangle(g, new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2));

            // Symbol
            string icon = m.IsMeeting ? "meeting" : !m.IsRead ? "mail" : m.LastVerb == 102 || m.LastVerb == 103 ? "reply" : m.LastVerb == 104 ? "forward" : "mailread";
            g.DrawImage(IconFactory.Get(icon), 6, r.Y + 3, 16, 16);
            if (m.Importance == Importance.High) g.DrawImage(IconFactory.Get("priorityhigh"), 6, r.Y + 18, 16, 16);
            else if (m.Importance == Importance.Low) g.DrawImage(IconFactory.Get("prioritylow"), 6, r.Y + 18, 16, 16);

            int right = r.Right - FlagWidth - 4;
            // Kennzeichnung
            var flagRect = new Rectangle(r.Right - FlagWidth, r.Y + 3, 16, 16);
            if (m.FlagStatus == 2) g.DrawImage(IconFactory.Get("flag"), flagRect);
            else if (m.FlagStatus == 1) g.DrawImage(IconFactory.Get("flagdone"), flagRect);
            else using (var p = new Pen(sel && focused ? Color.White : Color.FromArgb(190, 190, 190)))
                {
                    g.DrawLine(p, flagRect.X + 3, flagRect.Y + 2, flagRect.X + 3, flagRect.Bottom - 1);
                    g.DrawRectangle(p, flagRect.X + 4, flagRect.Y + 2, 8, 6);
                }
            if (m.HasAttachments)
            {
                g.DrawImage(IconFactory.Get("attachment"), right - 16, r.Y + 3, 16, 16);
                right -= 18;
            }

            var dateText = FormatDate(ShowRecipients && m.Sent != DateTime.MinValue ? m.Sent : m.Received);
            var dateSize = TextRenderer.MeasureText(g, dateText, Font);
            TextRenderer.DrawText(g, dateText, Font, new Rectangle(right - dateSize.Width, r.Y + 3, dateSize.Width + 2, 16), fore, TextFormatFlags.Right | TextFormatFlags.NoPrefix);

            var who = ShowRecipients ? (string.IsNullOrEmpty(m.DisplayTo) ? "(Kein Empfänger)" : m.DisplayTo) : (m.FromName ?? "");
            TextRenderer.DrawText(g, who, m.IsRead ? Font : bold, new Rectangle(26, r.Y + 3, Math.Max(10, right - dateSize.Width - 30), 16), fore, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            var subj = string.IsNullOrEmpty(m.Subject) ? "(Kein Betreff)" : m.Subject;
            TextRenderer.DrawText(g, subj, m.IsRead ? Font : bold, new Rectangle(26, r.Y + 18, Math.Max(10, r.Width - 30 - FlagWidth), 16), sel && focused ? sub : (m.IsRead ? sub : Color.FromArgb(0, 0, 128)), TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            using (var p = new Pen(Color.FromArgb(225, 225, 225))) g.DrawLine(p, 0, r.Bottom - 1, r.Right, r.Bottom - 1);
        }

        public static string FormatDate(DateTime d)
        {
            var today = DateTime.Today;
            if (d.Date == today) return d.ToString("HH:mm");
            if (d > today.AddDays(-6)) return d.ToString("ddd HH:mm");
            return d.ToString("dd.MM.yyyy");
        }

        // ------------------------------------------------------------------
        // Eingabe
        // ------------------------------------------------------------------

        private Row HitRow(int y)
        {
            if (y < HeaderBarHeight) return null;
            int vy = y - HeaderBarHeight + (_scroll.Visible ? _scroll.Value : 0);
            foreach (var r in _rows)
                if (vy >= r.Top && vy < r.Top + r.Height) return r;
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Y < HeaderBarHeight)
            {
                ShowArrangeMenu(e.Location);
                return;
            }
            var row = HitRow(e.Y);
            if (row == null) return;
            if (row.IsGroup)
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (_collapsed.Contains(row.GroupKey)) _collapsed.Remove(row.GroupKey); else _collapsed.Add(row.GroupKey);
                    Rebuild();
                }
                return;
            }
            var m = row.Item;
            if (e.Button == MouseButtons.Left && e.X >= ContentWidth - FlagWidth - 2 && e.Y - (row.Top - (_scroll.Visible ? _scroll.Value : 0) + HeaderBarHeight) < 20)
            {
                var h = FlagClicked;
                if (h != null) h(this, new MessageEventArgs(m));
                return;
            }
            if (e.Button == MouseButtons.Right)
            {
                if (!_selected.Contains(m)) { _selected.Clear(); _selected.Add(m); _focus = _anchor = m; Invalidate(); RaiseSelection(); }
                return;
            }
            if ((ModifierKeys & Keys.Control) != 0)
            {
                if (_selected.Contains(m)) _selected.Remove(m); else _selected.Add(m);
                _focus = _anchor = m;
            }
            else if ((ModifierKeys & Keys.Shift) != 0 && _anchor != null)
            {
                SelectRange(_anchor, m);
                _focus = m;
            }
            else
            {
                if (_selected.Contains(m) && _selected.Count > 1)
                {
                    // Auswahl für Drag & Drop behalten
                    _focus = m;
                }
                else
                {
                    _selected.Clear();
                    _selected.Add(m);
                    _focus = _anchor = m;
                }
            }
            _mouseDown = e.Location;
            _mayDrag = e.Button == MouseButtons.Left;
            Invalidate();
            RaiseSelection();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_mayDrag && (ModifierKeys & (Keys.Control | Keys.Shift)) == 0)
            {
                var row = HitRow(e.Y);
                if (row != null && !row.IsGroup && _selected.Count > 1 && Math.Abs(e.Y - _mouseDown.Y) < 4)
                {
                    _selected.Clear(); _selected.Add(row.Item); _focus = _anchor = row.Item;
                    Invalidate(); RaiseSelection();
                }
            }
            _mayDrag = false;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_mayDrag && e.Button == MouseButtons.Left &&
                (Math.Abs(e.X - _mouseDown.X) > SystemInformation.DragSize.Width || Math.Abs(e.Y - _mouseDown.Y) > SystemInformation.DragSize.Height))
            {
                _mayDrag = false;
                var data = new DataObject();
                data.SetData(typeof(MessageDragData), new MessageDragData(SelectedItems));
                DoDragDrop(data, DragDropEffects.Move | DragDropEffects.Copy);
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            var row = HitRow(e.Y);
            if (row != null && !row.IsGroup)
            {
                var h = ItemActivated;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!_scroll.Visible) return;
            int max = Math.Max(0, _totalHeight - ViewHeight);
            _scroll.Value = Math.Max(0, Math.Min(max, _scroll.Value - e.Delta / 120 * ItemHeight * 3));
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up: case Keys.Down: case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown: case Keys.Enter:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            var list = _rows.Where(r => !r.IsGroup).Select(r => r.Item).ToList();
            if (list.Count == 0) return;
            int idx = _focus != null ? list.IndexOf(_focus) : -1;
            int page = Math.Max(1, ViewHeight / ItemHeight - 1);
            int target = idx;
            switch (e.KeyCode)
            {
                case Keys.Up: target = Math.Max(0, idx - 1); break;
                case Keys.Down: target = Math.Min(list.Count - 1, idx + 1); break;
                case Keys.PageUp: target = Math.Max(0, idx - page); break;
                case Keys.PageDown: target = Math.Min(list.Count - 1, idx + page); break;
                case Keys.Home: target = 0; break;
                case Keys.End: target = list.Count - 1; break;
                case Keys.Enter:
                    { var h = ItemActivated; if (h != null) h(this, EventArgs.Empty); }
                    return;
                case Keys.Delete:
                    { var h = DeleteRequested; if (h != null) h(this, EventArgs.Empty); }
                    return;
                case Keys.A:
                    if (e.Control) { SelectAll(); e.Handled = true; }
                    return;
                default:
                    return;
            }
            if (target < 0) target = 0;
            var m = list[target];
            if (e.Shift && _anchor != null) SelectRange(_anchor, m);
            else { _selected.Clear(); _selected.Add(m); _anchor = m; }
            _focus = m;
            EnsureVisible(m);
            Invalidate();
            RaiseSelection();
            e.Handled = true;
        }

        private void SelectRange(MessageSummary a, MessageSummary b)
        {
            var list = _rows.Where(r => !r.IsGroup).Select(r => r.Item).ToList();
            int i1 = list.IndexOf(a), i2 = list.IndexOf(b);
            if (i1 < 0 || i2 < 0) return;
            _selected.Clear();
            for (int i = Math.Min(i1, i2); i <= Math.Max(i1, i2); i++) _selected.Add(list[i]);
        }

        private void ShowArrangeMenu(Point pt)
        {
            var menu = new ContextMenuStrip();
            foreach (ArrangeBy a in Enum.GetValues(typeof(ArrangeBy)))
            {
                var arr = a;
                var item = new ToolStripMenuItem(ArrangeName(a)) { Checked = a == _arrange };
                item.Click += (s, e) => Arrange = arr;
                menu.Items.Add(item);
            }
            menu.Items.Add(new ToolStripSeparator());
            var order = new ToolStripMenuItem(_arrange == ArrangeBy.Date ? "Neueste oben" : "Absteigend") { Checked = _descending };
            order.Click += (s, e) => Descending = !_descending;
            menu.Items.Add(order);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Alle Gruppen erweitern", null, (s, e) => { _collapsed.Clear(); Rebuild(); });
            menu.Items.Add("Alle Gruppen reduzieren", null, (s, e) => { foreach (var r in _rows.Where(x => x.IsGroup)) _collapsed.Add(r.GroupKey); Rebuild(); });
            menu.Show(this, pt);
        }
    }

    public class MessageEventArgs : EventArgs
    {
        public MessageEventArgs(MessageSummary m) { Message = m; }
        public MessageSummary Message { get; private set; }
    }

    /// <summary>Daten beim Ziehen von Nachrichten auf einen Ordner.</summary>
    public class MessageDragData
    {
        public MessageDragData(List<MessageSummary> items) { Items = items; }
        public List<MessageSummary> Items { get; private set; }
    }
}
