using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common.Icons;
using BenteOffice.Common.Theming;
using Microsoft.Exchange.WebServices.Data;

namespace BenteOffice.Mail.UI
{
    public enum CalendarMode { Day, WorkWeek, Week, Month }

    public class CalItem
    {
        public Appointment Raw { get; set; }
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
        public string Subject { get; set; }
        public string Location { get; set; }
        public bool AllDay { get; set; }
        public LegacyFreeBusyStatus FreeBusy { get; set; }
        public bool IsRecurring { get; set; }
        public bool IsMeeting { get; set; }
        public bool HasReminder { get; set; }
        public int ReminderMinutes { get; set; }

        public static CalItem From(Appointment a)
        {
            var c = new CalItem { Raw = a };
            c.Subject = Safe(() => a.Subject) ?? "";
            c.Start = Safe(() => a.Start);
            c.End = Safe(() => a.End);
            c.Location = Safe(() => a.Location);
            c.AllDay = Safe(() => a.IsAllDayEvent);
            c.FreeBusy = Safe(() => a.LegacyFreeBusyStatus);
            c.IsRecurring = Safe(() => a.IsRecurring) || Safe(() => a.AppointmentType) != AppointmentType.Single;
            c.IsMeeting = Safe(() => a.IsMeeting);
            c.HasReminder = Safe(() => a.IsReminderSet);
            c.ReminderMinutes = Safe(() => a.ReminderMinutesBeforeStart);
            if (c.End <= c.Start) c.End = c.Start.AddMinutes(30);
            return c;
        }

        private static T Safe<T>(Func<T> f) { try { return f(); } catch { return default(T); } }
    }

    /// <summary>Kalenderansicht (Tag, Arbeitswoche, Woche, Monat) im Stil von Office 2003.</summary>
    public class CalendarControl : Control, IThemeable
    {
        private const int TimeRulerWidth = 52;
        private const int DayHeaderHeight = 22;
        private const int SlotHeight = 22;
        private const int SlotsPerDay = 48;

        private CalendarMode _mode = CalendarMode.Day;
        private DateTime _date = DateTime.Today;
        private List<CalItem> _items = new List<CalItem>();
        private readonly VScrollBar _scroll = new VScrollBar();
        private CalItem _selectedItem;
        private DateTime? _selStart, _selEnd;
        private bool _dragSelecting;
        private readonly Dictionary<CalItem, RectangleF> _itemRects = new Dictionary<CalItem, RectangleF>();

        public event EventHandler RangeChanged;
        public event EventHandler<CalItemEventArgs> ItemActivated;
        public event EventHandler<CalNewEventArgs> NewItemRequested;
        public event EventHandler DeleteRequested;

        public int WorkStartHour { get; set; }
        public int WorkEndHour { get; set; }

        public CalendarControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.UserPaint | ControlStyles.Selectable, true);
            BackColor = Color.White;
            WorkStartHour = 8;
            WorkEndHour = 17;
            _scroll.Maximum = SlotsPerDay * SlotHeight;
            _scroll.SmallChange = SlotHeight;
            _scroll.ValueChanged += (s, e) => Invalidate();
            Controls.Add(_scroll);
            TabStop = true;
        }

        public void ApplyTheme(OfficeTheme theme) { Invalidate(); }

        public CalendarMode Mode
        {
            get { return _mode; }
            set { _mode = value; LayoutScroll(); Invalidate(); RaiseRange(); }
        }

        public DateTime Date
        {
            get { return _date; }
            set
            {
                var old = VisibleStart;
                _date = value.Date;
                Invalidate();
                if (VisibleStart != old) RaiseRange();
            }
        }

        public CalItem SelectedItem { get { return _selectedItem; } }

        public void SetItems(List<CalItem> items)
        {
            var oldSel = _selectedItem;
            _items = items ?? new List<CalItem>();
            _selectedItem = oldSel == null ? null : _items.FirstOrDefault(i => i.Raw.Id.UniqueId == oldSel.Raw.Id.UniqueId);
            Invalidate();
        }

        private void RaiseRange()
        {
            var h = RangeChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        public DateTime VisibleStart
        {
            get
            {
                switch (_mode)
                {
                    case CalendarMode.Day: return _date;
                    case CalendarMode.Month:
                        var first = new DateTime(_date.Year, _date.Month, 1);
                        return StartOfWeek(first);
                    default: return StartOfWeek(_date);
                }
            }
        }

        public DateTime VisibleEnd
        {
            get
            {
                switch (_mode)
                {
                    case CalendarMode.Day: return _date.AddDays(1);
                    case CalendarMode.WorkWeek: return VisibleStart.AddDays(5);
                    case CalendarMode.Week: return VisibleStart.AddDays(7);
                    default: return VisibleStart.AddDays(42);
                }
            }
        }

        public static DateTime StartOfWeek(DateTime d)
        {
            int diff = ((int)d.DayOfWeek + 6) % 7;
            return d.Date.AddDays(-diff);
        }

        public string RangeTitle
        {
            get
            {
                var ci = CultureInfo.CurrentCulture;
                switch (_mode)
                {
                    case CalendarMode.Day: return _date.ToString("dddd, d. MMMM yyyy", ci);
                    case CalendarMode.Month: return _date.ToString("MMMM yyyy", ci);
                    default:
                        var s = VisibleStart; var e = VisibleEnd.AddDays(-1);
                        return s.Month == e.Month ? s.Day + ". - " + e.ToString("d. MMMM yyyy", ci) : s.ToString("d. MMMM", ci) + " - " + e.ToString("d. MMMM yyyy", ci);
                }
            }
        }

        public void Next(int dir)
        {
            switch (_mode)
            {
                case CalendarMode.Day: Date = _date.AddDays(dir); break;
                case CalendarMode.Month: Date = _date.AddMonths(dir); break;
                default: Date = _date.AddDays(7 * dir); break;
            }
        }

        private int DayCount
        {
            get { return _mode == CalendarMode.Day ? 1 : _mode == CalendarMode.WorkWeek ? 5 : 7; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            LayoutScroll();
            ScrollToHour(WorkStartHour);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutScroll();
        }

        public void ScrollToHour(int hour)
        {
            int max = Math.Max(0, _scroll.Maximum - _scroll.LargeChange + 1);
            _scroll.Value = Math.Max(0, Math.Min(max, hour * 2 * SlotHeight));
        }

        private int AllDayHeight
        {
            get
            {
                if (_mode == CalendarMode.Month) return 0;
                int max = 0;
                for (int d = 0; d < DayCount; d++)
                {
                    var day = VisibleStart.AddDays(d);
                    int n = _items.Count(i => IsAllDayLike(i) && i.Start.Date <= day && i.End > day);
                    max = Math.Max(max, n);
                }
                return Math.Max(1, max) * 20 + 4;
            }
        }

        private static bool IsAllDayLike(CalItem i)
        {
            return i.AllDay || (i.End - i.Start).TotalHours >= 24;
        }

        private int GridTop { get { return DayHeaderHeight + AllDayHeight; } }

        private void LayoutScroll()
        {
            _scroll.Visible = _mode != CalendarMode.Month;
            _scroll.SetBounds(Width - _scroll.Width, GridTop, _scroll.Width, Math.Max(0, Height - GridTop));
            _scroll.LargeChange = Math.Max(1, Height - GridTop);
        }

        private float ColumnWidth { get { return (Width - TimeRulerWidth - (_scroll.Visible ? _scroll.Width : 0)) / (float)DayCount; } }

        // ------------------------------------------------------------------
        // Zeichnen
        // ------------------------------------------------------------------

        protected override void OnPaint(PaintEventArgs e)
        {
            LayoutScroll();
            _itemRects.Clear();
            if (_mode == CalendarMode.Month) PaintMonth(e.Graphics);
            else PaintDays(e.Graphics);
        }

        private static readonly Color WorkColor = Color.FromArgb(255, 255, 213);
        private static readonly Color OffColor = Color.FromArgb(255, 244, 188);
        private static readonly Color HourLine = Color.FromArgb(234, 208, 152);
        private static readonly Color HalfLine = Color.FromArgb(243, 228, 177);

        private void PaintDays(Graphics g)
        {
            var t = ThemeManager.Current;
            g.Clear(Color.White);
            float colW = ColumnWidth;
            int gridTop = GridTop;
            int offset = _scroll.Value;
            var start = VisibleStart;

            // Tageszeilen-Köpfe
            for (int d = 0; d < DayCount; d++)
            {
                var day = start.AddDays(d);
                var r = new RectangleF(TimeRulerWidth + d * colW, 0, colW, DayHeaderHeight);
                bool today = day == DateTime.Today;
                using (var br = new LinearGradientBrush(Rectangle.Round(r), today ? t.HoverBegin : t.ToolBegin, today ? t.HoverEnd : t.ToolEnd, 90f))
                    g.FillRectangle(br, r);
                using (var p = new Pen(t.ToolBorder)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height - 1);
                var text = colW > 140 ? day.ToString("dddd, d. MMMM") : colW > 70 ? day.ToString("ddd, d.M.") : day.ToString("dd");
                TextRenderer.DrawText(g, text, Font, Rectangle.Round(r), today || !t.IsDark ? Color.Black : Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
            // Ecke oben links
            using (var br = new LinearGradientBrush(new Rectangle(0, 0, TimeRulerWidth, gridTop), t.ToolBegin, t.ToolEnd, 90f))
                g.FillRectangle(br, 0, 0, TimeRulerWidth, gridTop);

            // Ganztägige Ereignisse
            using (var b = new SolidBrush(t.AccentLight)) g.FillRectangle(b, TimeRulerWidth, DayHeaderHeight, Width - TimeRulerWidth, AllDayHeight);
            var allDay = _items.Where(IsAllDayLike).OrderBy(i => i.Start).ToList();
            var rowsUsed = new Dictionary<int, List<CalItem>>();
            foreach (var item in allDay)
            {
                int first = Math.Max(0, (int)(item.Start.Date - start).TotalDays);
                int last = Math.Min(DayCount - 1, (int)Math.Ceiling((item.End - start).TotalDays) - 1);
                if (last < 0 || first > DayCount - 1 || last < first) continue;
                int row = 0;
                while (rowsUsed.ContainsKey(row) && rowsUsed[row].Any(o => Overlaps(o, item))) row++;
                if (!rowsUsed.ContainsKey(row)) rowsUsed[row] = new List<CalItem>();
                rowsUsed[row].Add(item);
                var r = new RectangleF(TimeRulerWidth + first * colW + 2, DayHeaderHeight + 2 + row * 20, (last - first + 1) * colW - 4, 18);
                DrawAppointment(g, item, r, true);
            }

            g.SetClip(new Rectangle(0, gridTop, Width, Height - gridTop));
            // Raster
            for (int d = 0; d < DayCount; d++)
            {
                var day = start.AddDays(d);
                bool workday = day.DayOfWeek != DayOfWeek.Saturday && day.DayOfWeek != DayOfWeek.Sunday;
                for (int s = 0; s < SlotsPerDay; s++)
                {
                    float y = gridTop + s * SlotHeight - offset;
                    if (y + SlotHeight < gridTop || y > Height) continue;
                    int hour = s / 2;
                    bool work = workday && hour >= WorkStartHour && hour < WorkEndHour;
                    var rect = new RectangleF(TimeRulerWidth + d * colW, y, colW, SlotHeight);
                    var slotStart = day.AddMinutes(s * 30);
                    bool sel = _selStart.HasValue && slotStart >= Min(_selStart.Value, _selEnd.Value) && slotStart <= Max(_selStart.Value, _selEnd.Value) && _selectedItem == null;
                    using (var b = new SolidBrush(sel ? t.AccentLight : work ? WorkColor : OffColor)) g.FillRectangle(b, rect);
                    using (var p = new Pen(s % 2 == 0 ? HourLine : HalfLine)) g.DrawLine(p, rect.X, rect.Y, rect.Right, rect.Y);
                }
                using (var p = new Pen(t.Border)) g.DrawLine(p, TimeRulerWidth + d * colW, gridTop, TimeRulerWidth + d * colW, Height);
            }

            // Zeitleiste
            using (var br = new LinearGradientBrush(new Rectangle(0, gridTop, TimeRulerWidth, Math.Max(1, Height - gridTop)), t.ToolBegin, t.ToolMiddle, 0f))
                g.FillRectangle(br, 0, gridTop, TimeRulerWidth, Height - gridTop);
            using (var big = new Font("Tahoma", 12f))
            using (var small = new Font("Tahoma", 7f))
            using (var p = new Pen(t.ToolBorder))
            {
                for (int h = 0; h < 24; h++)
                {
                    float y = gridTop + h * 2 * SlotHeight - offset;
                    if (y + 2 * SlotHeight < gridTop || y > Height) continue;
                    g.DrawLine(p, 4, y, TimeRulerWidth - 2, y);
                    var col = t.IsDark ? Color.White : Color.Black;
                    TextRenderer.DrawText(g, h.ToString("00"), big, new Rectangle(2, (int)y + 1, 30, 22), col, TextFormatFlags.Right);
                    TextRenderer.DrawText(g, "00", small, new Rectangle(31, (int)y + 3, 20, 12), col, TextFormatFlags.Left);
                }
            }

            // Termine
            for (int d = 0; d < DayCount; d++)
            {
                var day = start.AddDays(d);
                var dayItems = _items.Where(i => !IsAllDayLike(i) && i.Start < day.AddDays(1) && i.End > day).OrderBy(i => i.Start).ThenByDescending(i => i.End).ToList();
                foreach (var cluster in Clusters(dayItems))
                {
                    var columns = new List<List<CalItem>>();
                    var colOf = new Dictionary<CalItem, int>();
                    foreach (var it in cluster)
                    {
                        int c = 0;
                        while (c < columns.Count && columns[c].Any(o => Overlaps(o, it))) c++;
                        if (c == columns.Count) columns.Add(new List<CalItem>());
                        columns[c].Add(it);
                        colOf[it] = c;
                    }
                    foreach (var it in cluster)
                    {
                        var s = it.Start < day ? day : it.Start;
                        var en = it.End > day.AddDays(1) ? day.AddDays(1) : it.End;
                        float y1 = gridTop + (float)(s - day).TotalMinutes / 30f * SlotHeight - offset;
                        float y2 = gridTop + (float)(en - day).TotalMinutes / 30f * SlotHeight - offset;
                        float w = (colW - 10) / columns.Count;
                        var r = new RectangleF(TimeRulerWidth + d * colW + 2 + colOf[it] * w, y1 + 1, w - 1, Math.Max(SlotHeight - 2, y2 - y1 - 2));
                        DrawAppointment(g, it, r, false);
                    }
                }
            }

            // Aktuelle Uhrzeit
            var now = DateTime.Now;
            int todayIdx = (int)(now.Date - start).TotalDays;
            if (todayIdx >= 0 && todayIdx < DayCount)
            {
                float y = gridTop + (float)now.TimeOfDay.TotalMinutes / 30f * SlotHeight - offset;
                using (var p = new Pen(Color.FromArgb(230, 120, 0), 2f)) g.DrawLine(p, TimeRulerWidth + todayIdx * colW, y, TimeRulerWidth + (todayIdx + 1) * colW, y);
            }
            g.ResetClip();
            using (var p = new Pen(t.Border)) g.DrawLine(p, TimeRulerWidth, gridTop, Width, gridTop);
        }

        private static IEnumerable<List<CalItem>> Clusters(List<CalItem> sorted)
        {
            var cluster = new List<CalItem>();
            DateTime clusterEnd = DateTime.MinValue;
            foreach (var it in sorted)
            {
                if (cluster.Count > 0 && it.Start >= clusterEnd)
                {
                    yield return cluster;
                    cluster = new List<CalItem>();
                }
                cluster.Add(it);
                if (it.End > clusterEnd || cluster.Count == 1) clusterEnd = cluster.Count == 1 ? it.End : (it.End > clusterEnd ? it.End : clusterEnd);
            }
            if (cluster.Count > 0) yield return cluster;
        }

        private static bool Overlaps(CalItem a, CalItem b) { return a.Start < b.End && b.Start < a.End; }
        private static DateTime Min(DateTime a, DateTime b) { return a < b ? a : b; }
        private static DateTime Max(DateTime a, DateTime b) { return a > b ? a : b; }

        private void DrawAppointment(Graphics g, CalItem it, RectangleF r, bool compact)
        {
            if (r.Width < 4 || r.Height < 4) return;
            var t = ThemeManager.Current;
            bool sel = it == _selectedItem;
            using (var b = new SolidBrush(sel ? t.AccentLight : Color.White)) g.FillRectangle(b, r);
            // Frei/Gebucht-Balken
            var bar = new RectangleF(r.X, r.Y, 5, r.Height);
            switch (it.FreeBusy)
            {
                case LegacyFreeBusyStatus.Free: g.FillRectangle(Brushes.White, bar); break;
                case LegacyFreeBusyStatus.Tentative:
                    using (var hb = new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.FromArgb(49, 106, 197), Color.White)) g.FillRectangle(hb, bar);
                    break;
                case LegacyFreeBusyStatus.OOF: using (var b = new SolidBrush(Color.FromArgb(128, 0, 128))) g.FillRectangle(b, bar); break;
                default: using (var b = new SolidBrush(Color.FromArgb(49, 106, 197))) g.FillRectangle(b, bar); break;
            }
            using (var p = new Pen(sel ? Color.Black : Color.FromArgb(90, 90, 90), sel ? 2f : 1f)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
            g.DrawLine(Pens.Gray, bar.Right, r.Y, bar.Right, r.Bottom);

            float x = r.X + 8;
            if (it.IsRecurring && r.Width > 40) { g.DrawImage(IconFactory.Get("refresh"), x, r.Y + 2, 12, 12); x += 13; }
            if (it.IsMeeting && r.Width > 60) { g.DrawImage(IconFactory.Get("users"), x, r.Y + 2, 12, 12); x += 13; }
            if (it.HasReminder && r.Width > 80) { g.DrawImage(IconFactory.Get("outofoffice"), x, r.Y + 2, 12, 12); x += 13; }
            var text = it.Subject + (string.IsNullOrEmpty(it.Location) ? "" : " (" + it.Location + ")");
            if (compact && !it.AllDay) text = it.Start.ToString("HH:mm") + " " + text;
            var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | (r.Height > 30 ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine);
            TextRenderer.DrawText(g, text, Font, Rectangle.Round(new RectangleF(x, r.Y + 1, r.Right - x - 2, r.Height - 2)), Color.Black, flags);
            _itemRects[it] = r;
        }

        private void PaintMonth(Graphics g)
        {
            var t = ThemeManager.Current;
            g.Clear(Color.White);
            var start = VisibleStart;
            float colW = Width / 7f;
            float rowH = (Height - DayHeaderHeight) / 6f;
            var ci = CultureInfo.CurrentCulture;
            for (int d = 0; d < 7; d++)
            {
                var r = new RectangleF(d * colW, 0, colW, DayHeaderHeight);
                using (var br = new LinearGradientBrush(Rectangle.Round(r), t.ToolBegin, t.ToolEnd, 90f)) g.FillRectangle(br, r);
                using (var p = new Pen(t.ToolBorder)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height - 1);
                TextRenderer.DrawText(g, ci.DateTimeFormat.GetDayName(start.AddDays(d).DayOfWeek), Font, Rectangle.Round(r), t.IsDark ? Color.White : Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            using (var bold = new Font(Font, FontStyle.Bold))
            {
                for (int w = 0; w < 6; w++)
                {
                    for (int d = 0; d < 7; d++)
                    {
                        var day = start.AddDays(w * 7 + d);
                        var r = new RectangleF(d * colW, DayHeaderHeight + w * rowH, colW, rowH);
                        bool inMonth = day.Month == _date.Month;
                        bool sel = _selStart.HasValue && _selStart.Value.Date == day && _selectedItem == null;
                        using (var b = new SolidBrush(sel ? t.AccentLight : inMonth ? WorkColor : OffColor)) g.FillRectangle(b, r);
                        using (var p = new Pen(HourLine)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
                        var head = new RectangleF(r.X, r.Y, r.Width, 16);
                        if (day == DateTime.Today)
                            using (var b = new SolidBrush(t.CheckedEnd)) g.FillRectangle(b, head);
                        var label = day.Day == 1 ? day.ToString("d. MMMM") : day.Day.ToString();
                        TextRenderer.DrawText(g, label, day == DateTime.Today ? bold : Font, Rectangle.Round(new RectangleF(r.X, r.Y, r.Width - 4, 16)), Color.Black, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

                        var items = _items.Where(i => i.Start.Date <= day && (i.End > day || i.Start.Date == day)).OrderByDescending(IsAllDayLike).ThenBy(i => i.Start).ToList();
                        float y = r.Y + 18;
                        int shown = 0;
                        foreach (var it in items)
                        {
                            if (y + 16 > r.Bottom - 2)
                            {
                                TextRenderer.DrawText(g, "+" + (items.Count - shown) + " weitere", Font, Rectangle.Round(new RectangleF(r.X + 2, r.Bottom - 15, r.Width - 4, 14)), Color.DimGray, TextFormatFlags.Right);
                                break;
                            }
                            DrawAppointment(g, it, new RectangleF(r.X + 2, y, r.Width - 4, 16), true);
                            y += 17;
                            shown++;
                        }
                    }
                }
            }
        }

        // ------------------------------------------------------------------
        // Eingabe
        // ------------------------------------------------------------------

        private CalItem HitItem(Point p)
        {
            foreach (var kv in _itemRects.Reverse())
                if (kv.Value.Contains(p)) return kv.Key;
            return null;
        }

        private DateTime? HitSlot(Point p)
        {
            if (_mode == CalendarMode.Month)
            {
                if (p.Y < DayHeaderHeight) return null;
                float colW = Width / 7f, rowH = (Height - DayHeaderHeight) / 6f;
                int d = Math.Min(6, (int)(p.X / colW)), w = Math.Min(5, (int)((p.Y - DayHeaderHeight) / rowH));
                return VisibleStart.AddDays(w * 7 + d);
            }
            if (p.X < TimeRulerWidth || p.Y < GridTop) return null;
            int day = Math.Min(DayCount - 1, (int)((p.X - TimeRulerWidth) / ColumnWidth));
            int slot = (p.Y - GridTop + _scroll.Value) / SlotHeight;
            slot = Math.Max(0, Math.Min(SlotsPerDay - 1, slot));
            return VisibleStart.AddDays(day).AddMinutes(slot * 30);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            var item = HitItem(e.Location);
            if (item != null)
            {
                _selectedItem = item;
                _selStart = _selEnd = null;
                Invalidate();
                return;
            }
            _selectedItem = null;
            var slot = HitSlot(e.Location);
            if (slot.HasValue)
            {
                _selStart = _selEnd = slot;
                _dragSelecting = e.Button == MouseButtons.Left;
            }
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragSelecting || _mode == CalendarMode.Month) return;
            var slot = HitSlot(e.Location);
            if (slot.HasValue && _selStart.HasValue && slot.Value.Date == _selStart.Value.Date && slot != _selEnd)
            {
                _selEnd = slot;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragSelecting = false;
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            var item = HitItem(e.Location);
            if (item != null)
            {
                var h = ItemActivated;
                if (h != null) h(this, new CalItemEventArgs(item));
                return;
            }
            RequestNew();
        }

        public void RequestNew()
        {
            var h = NewItemRequested;
            if (h == null) return;
            DateTime s, en;
            bool allDay = false;
            if (_selStart.HasValue)
            {
                s = Min(_selStart.Value, _selEnd.Value);
                en = Max(_selStart.Value, _selEnd.Value).AddMinutes(30);
                if (_mode == CalendarMode.Month) { s = s.Date.AddHours(WorkStartHour); en = s.AddMinutes(30); }
            }
            else
            {
                var baseDate = _date == DateTime.Today ? DateTime.Now : _date.AddHours(WorkStartHour);
                s = new DateTime(baseDate.Year, baseDate.Month, baseDate.Day, baseDate.Hour, baseDate.Minute >= 30 ? 30 : 0, 0).AddMinutes(30);
                en = s.AddMinutes(30);
            }
            h(this, new CalNewEventArgs(s, en, allDay));
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_mode == CalendarMode.Month) { Next(e.Delta > 0 ? -1 : 1); return; }
            int max = Math.Max(0, _scroll.Maximum - _scroll.LargeChange + 1);
            _scroll.Value = Math.Max(0, Math.Min(max, _scroll.Value - e.Delta / 120 * SlotHeight * 2));
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up: case Keys.Down: case Keys.Left: case Keys.Right: case Keys.Enter: return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Delete && _selectedItem != null)
            {
                var h = DeleteRequested;
                if (h != null) h(this, EventArgs.Empty);
                return;
            }
            if (e.KeyCode == Keys.Enter)
            {
                if (_selectedItem != null) { var h = ItemActivated; if (h != null) h(this, new CalItemEventArgs(_selectedItem)); }
                else RequestNew();
                return;
            }
            if (!_selStart.HasValue) _selStart = _selEnd = _date.AddHours(WorkStartHour);
            var step = _mode == CalendarMode.Month ? TimeSpan.FromDays(7) : TimeSpan.FromMinutes(30);
            var side = TimeSpan.FromDays(1);
            DateTime cur = _selEnd.Value;
            switch (e.KeyCode)
            {
                case Keys.Up: cur -= step; break;
                case Keys.Down: cur += step; break;
                case Keys.Left: cur -= side; break;
                case Keys.Right: cur += side; break;
                default: return;
            }
            _selectedItem = null;
            if (e.Shift && cur.Date == _selStart.Value.Date) _selEnd = cur;
            else _selStart = _selEnd = cur;
            if (cur < VisibleStart || cur >= VisibleEnd) Date = cur.Date;
            Invalidate();
        }
    }

    public class CalItemEventArgs : EventArgs
    {
        public CalItemEventArgs(CalItem i) { Item = i; }
        public CalItem Item { get; private set; }
    }

    public class CalNewEventArgs : EventArgs
    {
        public CalNewEventArgs(DateTime s, DateTime e, bool allDay) { Start = s; End = e; AllDay = allDay; }
        public DateTime Start { get; private set; }
        public DateTime End { get; private set; }
        public bool AllDay { get; private set; }
    }
}
