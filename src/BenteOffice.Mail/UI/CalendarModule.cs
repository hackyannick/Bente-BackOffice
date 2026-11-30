using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Common.Controls;
using BenteOffice.Mail.Exchange;
using Microsoft.Exchange.WebServices.Data;

namespace BenteOffice.Mail.UI
{
    /// <summary>Bereich "Kalender".</summary>
    public class CalendarModule : IModuleView
    {
        private readonly MailContext _ctx;
        private readonly Panel _nav = new Panel { BackColor = SystemColors.Window };
        private readonly MonthCalendar _navigator = new MonthCalendar { MaxSelectionCount = 42, ShowWeekNumbers = true, Dock = DockStyle.Top, FirstDayOfWeek = Day.Monday };
        private readonly FolderTreeView _calendars;
        private readonly Panel _view = new Panel();
        private readonly PaneHeader _header = new PaneHeader { Text = "Kalender" };
        private readonly CalendarControl _cal = new CalendarControl { Dock = DockStyle.Fill };
        private readonly ToolStrip _tools;
        private readonly ToolStripButton _dayBtn, _workWeekBtn, _weekBtn, _monthBtn;
        private MailFolderInfo _folder;
        private FolderId _folderId;
        private int _loadVersion;
        private bool _loading;

        public event EventHandler StatusChanged;

        public CalendarModule(MailContext ctx)
        {
            _ctx = ctx;
            _calendars = new FolderTreeView(f => f.Kind == FolderKind.Calendar) { Dock = DockStyle.Fill };
            _nav.Controls.Add(_calendars);
            _nav.Controls.Add(new Label { Text = "Meine Kalender", Dock = DockStyle.Top, Height = 22, Font = new Font("Tahoma", 8.25f, FontStyle.Bold), TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(4, 0, 0, 2) });
            _nav.Controls.Add(_navigator);
            _navigator.DateSelected += (s, e) =>
            {
                var days = (e.End - e.Start).Days + 1;
                if (days == 1) { if (_cal.Mode == CalendarMode.Month) _cal.Mode = CalendarMode.Day; }
                else if (days <= 5) _cal.Mode = CalendarMode.WorkWeek;
                else if (days <= 7) _cal.Mode = CalendarMode.Week;
                else _cal.Mode = CalendarMode.Month;
                _cal.Date = e.Start;
                UpdateButtons();
            };
            _calendars.AfterSelect += (s, e) =>
            {
                if (_calendars.IsLoading) return;
                var f = _calendars.SelectedFolder;
                if (f != null && !f.IsRoot && f.Kind == FolderKind.Calendar) { _folder = f; _folderId = f.Id; _header.Text = FolderTreeView.GermanName(f); Load(); }
            };

            _view.Controls.Add(_cal);
            _view.Controls.Add(_header);
            _cal.RangeChanged += (s, e) => { UpdateHeader(); Load(); };
            _cal.ItemActivated += (s, e) => OpenItem(e.Item);
            _cal.NewItemRequested += (s, e) => new AppointmentForm(_ctx, FolderId(), e.Start, e.End, e.AllDay).Show();
            _cal.DeleteRequested += (s, e) => DeleteSelected();
            var menu = new ContextMenuStrip();
            menu.Items.Add(OfficeForm.Item("Neuer &Termin", "appointment", Keys.None, (s, e) => _cal.RequestNew()));
            menu.Items.Add(OfficeForm.Item("Neue &Besprechungsanfrage", "meeting", Keys.None, (s, e) => NewMeeting()));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(OfficeForm.Item("Ö&ffnen", "open", Keys.None, (s, e) => { if (_cal.SelectedItem != null) OpenItem(_cal.SelectedItem); }));
            menu.Items.Add(OfficeForm.Item("&Löschen", "delete", Keys.None, (s, e) => DeleteSelected()));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(OfficeForm.Item("&Aktualisieren", "refresh", Keys.None, (s, e) => Load()));
            _cal.ContextMenuStrip = menu;

            _dayBtn = OfficeForm.Button("Tag", "dayview", (s, e) => SetMode(CalendarMode.Day), true);
            _workWeekBtn = OfficeForm.Button("Arbeitswoche", "workweek", (s, e) => SetMode(CalendarMode.WorkWeek), true);
            _weekBtn = OfficeForm.Button("Woche", "weekview", (s, e) => SetMode(CalendarMode.Week), true);
            _monthBtn = OfficeForm.Button("Monat", "monthview", (s, e) => SetMode(CalendarMode.Month), true);
            var back = OfficeForm.Button("Zurück", null, (s, e) => _cal.Next(-1));
            back.Text = "◄";
            var fwd = OfficeForm.Button("Weiter", null, (s, e) => _cal.Next(1));
            fwd.Text = "►";
            _tools = OfficeForm.CreateToolStrip(
                OfficeForm.Button("Heute", "today", (s, e) => { _cal.Date = DateTime.Today; _cal.ScrollToHour(Math.Max(0, DateTime.Now.Hour - 1)); }, true),
                new ToolStripSeparator(),
                _dayBtn, _workWeekBtn, _weekBtn, _monthBtn,
                new ToolStripSeparator(), back, fwd, new ToolStripSeparator(),
                OfficeForm.Button("Neue Besprechungsanfrage", "meeting", (s, e) => NewMeeting(), true));

            _cal.Mode = (CalendarMode)ctx.Store.GetInt("View.CalendarMode", (int)CalendarMode.WorkWeek);
            UpdateButtons();
            UpdateHeader();
        }

        public string Title { get { return "Kalender"; } }
        public string IconName { get { return "calendar"; } }
        public Control NavigationContent { get { return _nav; } }
        public ToolStrip ModuleToolStrip { get { return _tools; } }
        public Control View { get { return _view; } }
        public CalendarControl Calendar { get { return _cal; } }

        public string StatusText
        {
            get { return _loading ? "Termine werden geladen ..." : _cal.RangeTitle; }
        }

        private FolderId FolderId()
        {
            return _folderId ?? _ctx.Client.GetFolderId(WellKnownFolderName.Calendar);
        }

        public void SetFolderTree(MailFolderInfo root)
        {
            _calendars.LoadTree(root, _folder != null ? _folder.UniqueId : null);
            _calendars.ExpandAll();
        }

        public void Activate()
        {
            Load();
            _cal.Focus();
        }

        public void RefreshData() { Load(); }

        public void NewItem() { _cal.RequestNew(); }

        public void NewMeeting()
        {
            var s = DateTime.Now.Date.AddHours(DateTime.Now.Hour + 1);
            new AppointmentForm(_ctx, FolderId(), s, s.AddMinutes(30), false, true).Show();
        }

        public void Print()
        {
            CalendarPrinter.Print(_view.FindForm(), _cal);
        }

        private void SetMode(CalendarMode mode)
        {
            _cal.Mode = mode;
            _ctx.Store.SetInt("View.CalendarMode", (int)mode);
            UpdateButtons();
            UpdateHeader();
        }

        private void UpdateButtons()
        {
            _dayBtn.Checked = _cal.Mode == CalendarMode.Day;
            _workWeekBtn.Checked = _cal.Mode == CalendarMode.WorkWeek;
            _weekBtn.Checked = _cal.Mode == CalendarMode.Week;
            _monthBtn.Checked = _cal.Mode == CalendarMode.Month;
        }

        private void UpdateHeader()
        {
            _header.SubText = _cal.RangeTitle;
            try { _navigator.SelectionRange = new SelectionRange(_cal.VisibleStart, _cal.VisibleEnd.AddDays(-1)); } catch { }
            var h = StatusChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private async void Load()
        {
            if (_ctx.Client == null) return;
            int version = ++_loadVersion;
            var start = _cal.VisibleStart;
            var end = _cal.VisibleEnd;
            var client = _ctx.Client;
            var folder = FolderId();
            _loading = true;
            UpdateHeader();
            try
            {
                var items = await System.Threading.Tasks.Task.Run(() => client.FindAppointments(folder, start, end));
                if (version != _loadVersion) return;
                _cal.SetItems(items.Select(CalItem.From).ToList());
            }
            catch (Exception ex)
            {
                if (version == _loadVersion) Ui.Error(_view.FindForm(), "Der Kalender konnte nicht geladen werden.", ex);
            }
            finally
            {
                if (version == _loadVersion) { _loading = false; UpdateHeader(); }
            }
        }

        private async void OpenItem(CalItem item)
        {
            var client = _ctx.Client;
            bool series = false;
            if (item.IsRecurring)
            {
                var r = MessageBox.Show(_view.FindForm(), "\"" + item.Subject + "\" ist ein Serientermin.\n\nJa = Die ganze Serie öffnen\nNein = Nur dieses Vorkommen öffnen",
                    "Serienelement öffnen", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) return;
                series = r == DialogResult.Yes;
            }
            try
            {
                var appt = await Ui.RunAsync(_view, () =>
                {
                    var props = new PropertySet(BasePropertySet.FirstClassProperties) { RequestedBodyType = BodyType.Text };
                    return series ? Appointment.BindToRecurringMaster(client.Service, item.Raw.Id, props) : Appointment.Bind(client.Service, item.Raw.Id, props);
                });
                new AppointmentForm(_ctx, FolderId(), appt).Show();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Der Termin konnte nicht geöffnet werden.", ex); }
        }

        public async void DeleteSelected()
        {
            var item = _cal.SelectedItem;
            if (item == null) return;
            var client = _ctx.Client;
            try
            {
                var appt = await Ui.RunAsync(_view, () => Appointment.Bind(client.Service, item.Raw.Id, new PropertySet(BasePropertySet.FirstClassProperties)));
                bool organizer = !appt.IsMeeting || appt.MyResponseType == MeetingResponseType.Organizer;
                string q = appt.IsMeeting && organizer ? "Die Besprechung \"" + item.Subject + "\" absagen und die Teilnehmer benachrichtigen?"
                    : appt.IsMeeting ? "Die Besprechung \"" + item.Subject + "\" ablehnen und löschen?"
                    : "Den Termin \"" + item.Subject + "\" löschen?";
                if (item.IsRecurring) q += "\n\n(Es wird nur dieses Vorkommen gelöscht.)";
                if (!Ui.Confirm(_view.FindForm(), q)) return;
                await Ui.RunAsync(_view, () =>
                {
                    if (appt.IsMeeting && organizer) appt.CancelMeeting();
                    else if (appt.IsMeeting) appt.Decline(true);
                    else appt.Delete(DeleteMode.MoveToDeletedItems, SendCancellationsMode.SendToNone);
                });
                Load();
            }
            catch (Exception ex) { Ui.Error(_view.FindForm(), "Der Termin konnte nicht gelöscht werden.", ex); }
        }
    }

    /// <summary>Druckt die aktuelle Kalenderansicht als Liste (Tagesplaner).</summary>
    internal static class CalendarPrinter
    {
        public static void Print(IWin32Window owner, CalendarControl cal)
        {
            var doc = new System.Drawing.Printing.PrintDocument { DocumentName = "Kalender" };
            doc.PrintPage += (s, e) =>
            {
                var g = e.Graphics;
                var r = e.MarginBounds;
                using (var title = new Font("Arial", 16f, FontStyle.Bold))
                {
                    g.DrawString(cal.RangeTitle, title, Brushes.Black, r.X, r.Y);
                    float y = r.Y + 40;
                    using (var bmp = new Bitmap(cal.Width, cal.Height))
                    {
                        cal.DrawToBitmap(bmp, new Rectangle(0, 0, cal.Width, cal.Height));
                        float scale = Math.Min(r.Width / (float)bmp.Width, (r.Bottom - y) / bmp.Height);
                        g.DrawImage(bmp, r.X, y, bmp.Width * scale, bmp.Height * scale);
                    }
                }
            };
            using (var dlg = new PrintDialog { Document = doc, UseEXDialog = true })
                if (dlg.ShowDialog(owner) == DialogResult.OK) doc.Print();
        }
    }
}
