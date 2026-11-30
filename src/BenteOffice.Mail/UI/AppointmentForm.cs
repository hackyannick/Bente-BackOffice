using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common;
using BenteOffice.Common.Controls;
using BenteOffice.Common.Icons;
using Microsoft.Exchange.WebServices.Data;

namespace BenteOffice.Mail.UI
{
    /// <summary>Termin bzw. Besprechung bearbeiten.</summary>
    public class AppointmentForm : OfficeForm
    {
        private readonly MailContext _ctx;
        private readonly FolderId _calendar;
        private Appointment _appt;
        private bool _isOrganizer = true;

        private readonly TextBox _subject = new TextBox();
        private readonly TextBox _location = new TextBox();
        private readonly RecipientBox _attendees;
        private readonly DateTimePicker _startDate = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "ddd dd.MM.yyyy", Width = 130 };
        private readonly ComboBox _startTime = TimeCombo();
        private readonly DateTimePicker _endDate = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "ddd dd.MM.yyyy", Width = 130 };
        private readonly ComboBox _endTime = TimeCombo();
        private readonly CheckBox _allDay = new CheckBox { Text = "Ganztägiges Ereignis", AutoSize = true };
        private readonly CheckBox _reminder = new CheckBox { Text = "Erinnerung:", AutoSize = true, Checked = true };
        private readonly ComboBox _reminderTime = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
        private readonly ComboBox _showAs = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        private readonly TextBox _body = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true, Dock = DockStyle.Fill, Font = new Font("Arial", 10f) };
        private readonly Label _recurrenceInfo = new Label { AutoSize = true, ForeColor = Color.DarkBlue };
        private readonly Label _info = new Label { Dock = DockStyle.Top, Height = 0, BackColor = Color.FromArgb(255, 255, 225), Padding = new Padding(6, 4, 4, 4) };
        private Recurrence _recurrence;
        private bool _recurrenceChanged;
        private TimeSpan _duration = TimeSpan.FromMinutes(30);

        private static readonly int[] ReminderMinutes = { 0, 5, 10, 15, 30, 60, 120, 240, 720, 1440, 2880, 10080 };

        /// <summary>Neuer Termin.</summary>
        public AppointmentForm(MailContext ctx, FolderId calendar, DateTime start, DateTime end, bool allDay, bool meeting = false)
            : this(ctx, calendar)
        {
            Text = meeting ? "Unbenannt - Besprechung" : "Unbenannt - Termin";
            SetTimes(start, end);
            _allDay.Checked = allDay;
            _reminderTime.SelectedIndex = 3;
            _showAs.SelectedIndex = 2;
            if (meeting) Shown += (s, e) => _attendees.Focus();
        }

        /// <summary>Vorhandenen Termin öffnen (ggf. bereits als Serie gebunden).</summary>
        public AppointmentForm(MailContext ctx, FolderId calendar, Appointment appt) : this(ctx, calendar)
        {
            _appt = appt;
            Shown += (s, e) => LoadAppointment();
        }

        private AppointmentForm(MailContext ctx, FolderId calendar)
        {
            _ctx = ctx;
            _calendar = calendar;
            Icon = IconFactory.GetIcon("appointment");
            StartPosition = FormStartPosition.WindowsDefaultLocation;
            Size = new Size(700, 560);
            _attendees = new RecipientBox(ctx.Nicknames) { Width = 520 };

            _reminderTime.Items.AddRange(new object[] { "0 Minuten", "5 Minuten", "10 Minuten", "15 Minuten", "30 Minuten", "1 Stunde", "2 Stunden", "4 Stunden", "0,5 Tage", "1 Tag", "2 Tage", "1 Woche" });
            _showAs.Items.AddRange(new object[] { "Frei", "Mit Vorbehalt", "Gebucht", "Abwesend" });

            var menu = new MenuStrip();
            menu.Items.Add(MenuOf("&Datei",
                Item("Speichern und s&chließen", "save", Keys.Alt | Keys.S, (s, e) => SaveAndClose()),
                Sep(),
                Item("&Löschen", "delete", Keys.Control | Keys.D, (s, e) => DeleteAppointment()),
                Sep(),
                Item("S&chließen", "close", Keys.None, (s, e) => Close())));
            menu.Items.Add(MenuOf("&Aktionen",
                Item("&Serientyp...", "refresh", Keys.Control | Keys.G, (s, e) => EditRecurrence()),
                Item("&Teilnehmer einladen...", "users", Keys.None, (s, e) => PickAttendees())));

            var tools = CreateToolStrip(
                Button("Speichern und schließen", "save", (s, e) => SaveAndClose(), true),
                new ToolStripSeparator(),
                Button("Serientyp...", "refresh", (s, e) => EditRecurrence(), true),
                Button("Teilnehmer einladen...", "users", (s, e) => PickAttendees(), true),
                new ToolStripSeparator(),
                Button("Löschen", "delete", (s, e) => DeleteAppointment()));

            var grid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(8, 6, 8, 4) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Func<string, Control, Control> row = (label, ctl) =>
            {
                grid.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 6, 0, 0) });
                grid.Controls.Add(ctl);
                return ctl;
            };
            var attendeeBtn = new Button { Text = "An...", Width = 60, Height = 22 };
            attendeeBtn.Click += (s, e) => PickAttendees();
            var attendeeRow = Flow(attendeeBtn, _attendees);
            row("Teilnehmer:", attendeeRow);
            _subject.Width = 520;
            row("Betreff:", _subject);
            _location.Width = 300;
            row("Ort:", Flow(_location, _showAsLabel(), _showAs));
            row("Beginn:", Flow(_startDate, _startTime, _allDay));
            row("Ende:", Flow(_endDate, _endTime));
            row("", Flow(_reminder, _reminderTime, _recurrenceInfo));

            var bodyPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 2, 8, 8) };
            bodyPanel.Controls.Add(_body);

            Controls.Add(bodyPanel);
            Controls.Add(grid);
            Controls.Add(_info);
            Controls.Add(tools);
            Controls.Add(menu);
            MainMenuStrip = menu;

            _allDay.CheckedChanged += (s, e) => { _startTime.Enabled = _endTime.Enabled = !_allDay.Checked; };
            _reminder.CheckedChanged += (s, e) => _reminderTime.Enabled = _reminder.Checked;
            _startDate.ValueChanged += (s, e) => KeepDuration();
            _startTime.TextChanged += (s, e) => KeepDuration();
            _endDate.ValueChanged += (s, e) => UpdateDuration();
            _endTime.TextChanged += (s, e) => UpdateDuration();
            _subject.TextChanged += (s, e) => Text = (_subject.Text.Length == 0 ? "Unbenannt" : _subject.Text) + (_attendees.Text.Trim().Length > 0 ? " - Besprechung" : " - Termin");
        }

        private static Label _showAsLabel() { return new Label { Text = "Zeitspanne zeigen als:", AutoSize = true, Margin = new Padding(16, 6, 0, 0) }; }

        private static FlowLayoutPanel Flow(params Control[] controls)
        {
            var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            f.Controls.AddRange(controls);
            return f;
        }

        private static ComboBox TimeCombo()
        {
            var c = new ComboBox { Width = 70, DropDownStyle = ComboBoxStyle.DropDown, MaxDropDownItems = 16 };
            for (int i = 0; i < 48; i++) c.Items.Add(TimeSpan.FromMinutes(i * 30).ToString(@"hh\:mm"));
            return c;
        }

        private bool _settingTimes;

        private void SetTimes(DateTime start, DateTime end)
        {
            _settingTimes = true;
            _startDate.Value = start.Date;
            _startTime.Text = start.ToString("HH:mm");
            _endDate.Value = end.Date;
            _endTime.Text = end.ToString("HH:mm");
            _duration = end - start;
            _settingTimes = false;
        }

        private static DateTime Combine(DateTimePicker d, ComboBox t)
        {
            return d.Value.Date + ParseTime(t.Text);
        }

        /// <summary>
        /// Liest eine Uhrzeit wie "9", "930", "0930", "9:30" oder "9.30".
        /// (TimeSpan.Parse würde "9" als 9 Tage interpretieren.)
        /// </summary>
        public static TimeSpan ParseTime(string text)
        {
            var t = (text ?? "").Trim().Replace('.', ':').Replace(',', ':');
            int h = 0, m = 0;
            var parts = t.Split(':');
            if (parts.Length >= 2)
            {
                int.TryParse(parts[0], out h);
                int.TryParse(parts[1], out m);
            }
            else
            {
                int v;
                if (int.TryParse(t, out v))
                {
                    if (t.Length <= 2) h = v;
                    else { h = v / 100; m = v % 100; }
                }
            }
            if (h < 0 || h > 23) h = 0;
            if (m < 0 || m > 59) m = 0;
            return new TimeSpan(h, m, 0);
        }

        private DateTime StartValue { get { return _allDay.Checked ? _startDate.Value.Date : Combine(_startDate, _startTime); } }
        private DateTime EndValue { get { return _allDay.Checked ? _endDate.Value.Date.AddDays(1) : Combine(_endDate, _endTime); } }

        private void KeepDuration()
        {
            if (_settingTimes) return;
            var s = Combine(_startDate, _startTime);
            _settingTimes = true;
            var e = s + _duration;
            _endDate.Value = e.Date;
            _endTime.Text = e.ToString("HH:mm");
            _settingTimes = false;
        }

        private void UpdateDuration()
        {
            if (_settingTimes) return;
            var d = Combine(_endDate, _endTime) - Combine(_startDate, _startTime);
            if (d > TimeSpan.Zero) _duration = d;
        }

        private void LoadAppointment()
        {
            var a = _appt;
            _subject.Text = a.Subject;
            _location.Text = a.Location;
            _allDay.Checked = a.IsAllDayEvent;
            if (a.IsAllDayEvent) SetTimes(a.Start, a.End.AddDays(-1));
            else SetTimes(a.Start, a.End);
            _reminder.Checked = a.IsReminderSet;
            int idx = Array.IndexOf(ReminderMinutes, a.ReminderMinutesBeforeStart);
            _reminderTime.SelectedIndex = idx >= 0 ? idx : 3;
            _showAs.SelectedIndex = (int)a.LegacyFreeBusyStatus >= 0 && (int)a.LegacyFreeBusyStatus <= 3 ? (int)a.LegacyFreeBusyStatus : 2;
            _body.Text = a.Body != null ? (a.Body.BodyType == BodyType.HTML ? Util.HtmlUtil.HtmlToText(a.Body.Text) : a.Body.Text) : "";
            var attendees = a.RequiredAttendees.Concat(a.OptionalAttendees).Select(x => new EmailAddress(x.Name, x.Address));
            _attendees.Text = Recipients.Format(attendees);
            try { _recurrence = a.Recurrence; } catch { _recurrence = null; }
            UpdateRecurrenceInfo();

            try
            {
                var org = a.Organizer;
                _isOrganizer = !a.IsMeeting || org == null || string.Equals(org.Address, _ctx.Account.EmailAddress, StringComparison.OrdinalIgnoreCase) || a.MyResponseType == MeetingResponseType.Organizer;
                if (!_isOrganizer)
                {
                    _info.Text = "Organisator: " + Util.MessageRenderer.FormatAddress(org) + "   –   Ihre Antwort: " + ResponseText(a.MyResponseType) +
                                 "   (Änderungen werden nur in Ihrem Kalender gespeichert)";
                    _info.Height = 26;
                    AddResponseButtons();
                }
            }
            catch { }
            Text = (string.IsNullOrEmpty(a.Subject) ? "Unbenannt" : a.Subject) + (a.IsMeeting ? " - Besprechung" : " - Termin");
        }

        private static string ResponseText(MeetingResponseType r)
        {
            switch (r)
            {
                case MeetingResponseType.Accept: return "Zugesagt";
                case MeetingResponseType.Tentative: return "Mit Vorbehalt";
                case MeetingResponseType.Decline: return "Abgelehnt";
                case MeetingResponseType.NoResponseReceived: return "Keine Antwort";
                default: return "Unbekannt";
            }
        }

        private void AddResponseButtons()
        {
            var bar = Controls.OfType<ToolStrip>().FirstOrDefault(t => !(t is MenuStrip));
            if (bar == null) return;
            bar.Items.Add(new ToolStripSeparator());
            bar.Items.Add(Button("Annehmen", "flagdone", (s, e) => Respond("accept"), true));
            bar.Items.Add(Button("Mit Vorbehalt", "help", (s, e) => Respond("tentative"), true));
            bar.Items.Add(Button("Ablehnen", "delete", (s, e) => Respond("decline"), true));
        }

        private async void Respond(string response)
        {
            var a = _appt;
            try
            {
                await Ui.RunAsync(this, () =>
                {
                    if (response == "accept") a.Accept(true);
                    else if (response == "tentative") a.AcceptTentatively(true);
                    else a.Decline(true);
                });
                _ctx.RaiseFolderChanged(WellKnownFolderName.Calendar);
                Close();
            }
            catch (Exception ex) { Ui.Error(this, "Die Antwort konnte nicht gesendet werden.", ex); }
        }

        private void PickAttendees()
        {
            using (var dlg = new AddressBookDialog(_ctx, _attendees.Text, "", ""))
                if (dlg.ShowDialog(this) == DialogResult.OK) _attendees.Text = dlg.ToText;
        }

        private void EditRecurrence()
        {
            if (_recurrence != null && !RecurrenceDialog.IsSupported(_recurrence))
            {
                Ui.Info(this, "Diese Serie (" + _recurrence.GetType().Name + ") wurde mit einem anderen Programm angelegt und kann hier nicht bearbeitet werden. Die übrigen Angaben des Termins können Sie ändern.");
                return;
            }
            using (var dlg = new RecurrenceDialog(_recurrence, StartValue, EndValue))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _recurrence = dlg.Result;
                _recurrenceChanged = true;
                if (dlg.Result != null)
                {
                    _settingTimes = true;
                    _startTime.Text = dlg.StartTime.ToString(@"hh\:mm");
                    _endTime.Text = dlg.EndTime.ToString(@"hh\:mm");
                    _settingTimes = false;
                    UpdateDuration();
                }
                UpdateRecurrenceInfo();
            }
        }

        private void UpdateRecurrenceInfo()
        {
            _recurrenceInfo.Text = _recurrence == null ? "" : "   Serie: " + RecurrenceDialog.Describe(_recurrence);
            _recurrenceInfo.Margin = new Padding(12, 6, 0, 0);
        }

        private async void SaveAndClose()
        {
            if (EndValue < StartValue)
            {
                Ui.Error(this, "Das eingegebene Ende liegt vor dem Beginn.");
                return;
            }
            List<EmailAddress> attendees = new List<EmailAddress>();
            if (_attendees.Text.Trim().Length > 0)
            {
                attendees = Recipients.Resolve(this, _ctx.Client, _attendees.Text);
                if (attendees == null) return;
            }
            var service = _ctx.Client.Service;
            var a = _appt ?? new Appointment(service);
            bool isNew = _appt == null;
            try
            {
                a.Subject = _subject.Text;
                a.Location = _location.Text;
                a.IsAllDayEvent = _allDay.Checked;
                a.Start = StartValue;
                a.End = EndValue;
                a.IsReminderSet = _reminder.Checked;
                if (_reminder.Checked) a.ReminderMinutesBeforeStart = ReminderMinutes[Math.Max(0, _reminderTime.SelectedIndex)];
                a.LegacyFreeBusyStatus = (LegacyFreeBusyStatus)Math.Max(0, _showAs.SelectedIndex);
                a.Body = new MessageBody(BodyType.Text, _body.Text);
                if (_recurrenceChanged)
                {
                    if (_recurrence != null) _recurrence.StartDate = StartValue.Date;
                    a.Recurrence = _recurrence;
                }
                bool hadAttendees = !isNew && (a.RequiredAttendees.Count + a.OptionalAttendees.Count) > 0;
                bool meeting = (attendees.Count > 0 || hadAttendees) && _isOrganizer;
                if (_isOrganizer)
                {
                    var existing = new HashSet<string>(a.RequiredAttendees.Select(x => x.Address).Concat(a.OptionalAttendees.Select(x => x.Address)), StringComparer.OrdinalIgnoreCase);
                    var wanted = new HashSet<string>(attendees.Select(x => x.Address), StringComparer.OrdinalIgnoreCase);
                    if (!existing.SetEquals(wanted))
                    {
                        a.RequiredAttendees.Clear();
                        a.OptionalAttendees.Clear();
                        foreach (var at in attendees) a.RequiredAttendees.Add(new Attendee(at.Name, at.Address));
                    }
                }
                await Ui.RunAsync(this, () =>
                {
                    if (isNew)
                        a.Save(_calendar, meeting ? SendInvitationsMode.SendToAllAndSaveCopy : SendInvitationsMode.SendToNone);
                    else
                        a.Update(ConflictResolutionMode.AlwaysOverwrite, meeting ? SendInvitationsOrCancellationsMode.SendToChangedAndSaveCopy : SendInvitationsOrCancellationsMode.SendToNone);
                });
                foreach (var at in attendees) _ctx.Nicknames.Add(at);
                _ctx.Nicknames.Save();
                _ctx.RaiseFolderChanged(WellKnownFolderName.Calendar);
                Close();
            }
            catch (Exception ex)
            {
                Ui.Error(this, "Der Termin konnte nicht gespeichert werden.", ex);
            }
        }

        private async void DeleteAppointment()
        {
            if (_appt == null) { Close(); return; }
            var a = _appt;
            bool organizerMeeting = _isOrganizer && a.IsMeeting;
            string question = organizerMeeting
                ? "Die Besprechung wird abgesagt und eine Absage an alle Teilnehmer gesendet. Fortsetzen?"
                : _isOrganizer ? "Diesen Termin löschen?" : "Diese Besprechung löschen und dem Organisator eine Absage senden?";
            if (!Ui.Confirm(this, question)) return;
            try
            {
                await Ui.RunAsync(this, () =>
                {
                    if (organizerMeeting) a.CancelMeeting();
                    else if (!_isOrganizer) a.Decline(true);
                    else a.Delete(DeleteMode.MoveToDeletedItems, SendCancellationsMode.SendToNone);
                });
                _ctx.RaiseFolderChanged(WellKnownFolderName.Calendar);
                Close();
            }
            catch (Exception ex) { Ui.Error(this, "Der Termin konnte nicht gelöscht werden.", ex); }
        }
    }

    /// <summary>Dialog "Terminserie".</summary>
    public class RecurrenceDialog : OfficeForm
    {
        private readonly RadioButton _daily = new RadioButton { Text = "Täglich", AutoSize = true };
        private readonly RadioButton _weekly = new RadioButton { Text = "Wöchentlich", AutoSize = true, Checked = true };
        private readonly RadioButton _monthly = new RadioButton { Text = "Monatlich", AutoSize = true };
        private readonly RadioButton _yearly = new RadioButton { Text = "Jährlich", AutoSize = true };
        private readonly NumericUpDown _interval = new NumericUpDown { Minimum = 1, Maximum = 99, Value = 1, Width = 50 };
        private readonly Label _intervalUnit = new Label { AutoSize = true };
        private readonly CheckBox[] _days = new CheckBox[7];
        private readonly RadioButton _noEnd = new RadioButton { Text = "Kein Enddatum", AutoSize = true, Checked = true };
        private readonly RadioButton _endAfter = new RadioButton { Text = "Endet nach:", AutoSize = true };
        private readonly NumericUpDown _count = new NumericUpDown { Minimum = 1, Maximum = 999, Value = 10, Width = 55 };
        private readonly RadioButton _endBy = new RadioButton { Text = "Endet am:", AutoSize = true };
        private readonly DateTimePicker _endDate = new DateTimePicker { Width = 130 };
        private readonly ComboBox _start = new ComboBox { Width = 70 };
        private readonly ComboBox _end = new ComboBox { Width = 70 };
        private readonly DateTime _startDate;
        private int _monthDay;
        private int _yearMonth;

        /// <summary>Nur diese Muster kann der Dialog verlustfrei bearbeiten.</summary>
        public static bool IsSupported(Recurrence r)
        {
            var t = r.GetType();
            return t == typeof(Recurrence.DailyPattern) || t == typeof(Recurrence.WeeklyPattern) ||
                   t == typeof(Recurrence.MonthlyPattern) || t == typeof(Recurrence.YearlyPattern);
        }

        public Recurrence Result { get; private set; }
        public TimeSpan StartTime { get; private set; }
        public TimeSpan EndTime { get; private set; }

        private static readonly DayOfTheWeek[] Weekdays = { DayOfTheWeek.Monday, DayOfTheWeek.Tuesday, DayOfTheWeek.Wednesday, DayOfTheWeek.Thursday, DayOfTheWeek.Friday, DayOfTheWeek.Saturday, DayOfTheWeek.Sunday };
        private static readonly string[] DayNames = { "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag", "Sonntag" };

        public RecurrenceDialog(Recurrence current, DateTime start, DateTime end)
        {
            _startDate = start;
            Text = "Terminserie";
            ClientSize = new Size(520, 330);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;

            for (int i = 0; i < 48; i++)
            {
                var t = TimeSpan.FromMinutes(i * 30).ToString(@"hh\:mm");
                _start.Items.Add(t); _end.Items.Add(t);
            }
            _start.Text = start.ToString("HH:mm");
            _end.Text = end.ToString("HH:mm");

            var g1 = new GroupBox { Text = "Termin", Location = new Point(8, 6), Size = new Size(504, 50) };
            g1.Controls.Add(new Label { Text = "Beginn:", Location = new Point(10, 22), AutoSize = true });
            _start.Location = new Point(60, 18); g1.Controls.Add(_start);
            g1.Controls.Add(new Label { Text = "Ende:", Location = new Point(150, 22), AutoSize = true });
            _end.Location = new Point(190, 18); g1.Controls.Add(_end);

            var g2 = new GroupBox { Text = "Serienmuster", Location = new Point(8, 62), Size = new Size(504, 130) };
            _daily.Location = new Point(12, 22); _weekly.Location = new Point(12, 46); _monthly.Location = new Point(12, 70); _yearly.Location = new Point(12, 94);
            g2.Controls.AddRange(new Control[] { _daily, _weekly, _monthly, _yearly });
            g2.Controls.Add(new Label { Text = "Jede(n)", Location = new Point(120, 24), AutoSize = true });
            _interval.Location = new Point(170, 20); g2.Controls.Add(_interval);
            _intervalUnit.Location = new Point(224, 24); g2.Controls.Add(_intervalUnit);
            for (int i = 0; i < 7; i++)
            {
                _days[i] = new CheckBox { Text = DayNames[i], AutoSize = true, Location = new Point(120 + (i % 4) * 95, 52 + (i / 4) * 24) };
                g2.Controls.Add(_days[i]);
            }
            int dow = ((int)start.DayOfWeek + 6) % 7;
            _days[dow].Checked = true;

            var g3 = new GroupBox { Text = "Seriendauer", Location = new Point(8, 198), Size = new Size(504, 90) };
            g3.Controls.Add(new Label { Text = "Beginn: " + start.ToString("ddd dd.MM.yyyy"), Location = new Point(12, 24), AutoSize = true });
            _noEnd.Location = new Point(220, 18); _endAfter.Location = new Point(220, 42); _endBy.Location = new Point(220, 66);
            _count.Location = new Point(310, 40); _endDate.Location = new Point(310, 63);
            _endDate.Value = start.AddMonths(3);
            g3.Controls.AddRange(new Control[] { _noEnd, _endAfter, _count, _endBy, _endDate });
            g3.Controls.Add(new Label { Text = "Terminen", Location = new Point(370, 44), AutoSize = true });

            var ok = new Button { Text = "OK", Location = new Point(250, 298), DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Abbrechen", Location = new Point(332, 298), DialogResult = DialogResult.Cancel };
            var remove = new Button { Text = "Serie entfernen", Location = new Point(414, 298), Width = 98, DialogResult = DialogResult.OK };
            remove.Enabled = current != null;
            Controls.AddRange(new Control[] { g1, g2, g3, ok, cancel, remove });
            AcceptButton = ok; CancelButton = cancel;

            EventHandler upd = (s, e) => UpdateUi();
            _daily.CheckedChanged += upd; _weekly.CheckedChanged += upd; _monthly.CheckedChanged += upd; _yearly.CheckedChanged += upd;

            if (current != null) LoadFrom(current);
            UpdateUi();

            ok.Click += (s, e) => Build();
            remove.Click += (s, e) => { Result = null; };
        }

        private void LoadFrom(Recurrence r)
        {
            var d = r as Recurrence.DailyPattern;
            var w = r as Recurrence.WeeklyPattern;
            var m = r as Recurrence.MonthlyPattern;
            if (d != null) { _daily.Checked = true; _interval.Value = Math.Max(1, d.Interval); }
            else if (w != null)
            {
                _weekly.Checked = true;
                _interval.Value = Math.Max(1, w.Interval);
                for (int i = 0; i < 7; i++) _days[i].Checked = w.DaysOfTheWeek.Contains(Weekdays[i]);
            }
            else if (m != null) { _monthly.Checked = true; _interval.Value = Math.Max(1, m.Interval); _monthDay = m.DayOfMonth; }
            else
            {
                _yearly.Checked = true;
                var y = r as Recurrence.YearlyPattern;
                if (y != null) { _monthDay = y.DayOfMonth; _yearMonth = (int)y.Month; }
            }
            if (r.NumberOfOccurrences.HasValue) { _endAfter.Checked = true; _count.Value = Math.Min(999, Math.Max(1, r.NumberOfOccurrences.Value)); }
            else if (r.EndDate.HasValue) { _endBy.Checked = true; _endDate.Value = r.EndDate.Value; }
            else _noEnd.Checked = true;
        }

        private void UpdateUi()
        {
            _intervalUnit.Text = _daily.Checked ? "Tag(e)" : _weekly.Checked ? "Woche(n) am:" : _monthly.Checked ? "Monat(e) am " + (_monthDay > 0 ? _monthDay : _startDate.Day) + ". Tag" : "Jahr am " + (_monthDay > 0 && _yearMonth > 0 ? new DateTime(2000, _yearMonth, Math.Min(_monthDay, DateTime.DaysInMonth(2000, _yearMonth))) : _startDate).ToString("d. MMMM");
            foreach (var c in _days) c.Visible = _weekly.Checked;
            _interval.Enabled = !_yearly.Checked;
        }

        private void Build()
        {
            StartTime = AppointmentForm.ParseTime(_start.Text);
            EndTime = AppointmentForm.ParseTime(_end.Text);
            var start = _startDate.Date;
            Recurrence r;
            if (_daily.Checked) r = new Recurrence.DailyPattern(start, (int)_interval.Value);
            else if (_weekly.Checked)
            {
                var days = Enumerable.Range(0, 7).Where(i => _days[i].Checked).Select(i => Weekdays[i]).ToArray();
                if (days.Length == 0) days = new[] { Weekdays[((int)start.DayOfWeek + 6) % 7] };
                r = new Recurrence.WeeklyPattern(start, (int)_interval.Value, days);
            }
            else if (_monthly.Checked) r = new Recurrence.MonthlyPattern(start, (int)_interval.Value, _monthDay > 0 ? _monthDay : start.Day);
            else r = new Recurrence.YearlyPattern(start, _yearMonth > 0 ? (Month)_yearMonth : (Month)start.Month, _monthDay > 0 ? _monthDay : start.Day);
            if (_endAfter.Checked) r.NumberOfOccurrences = (int)_count.Value;
            else if (_endBy.Checked) r.EndDate = _endDate.Value.Date;
            else r.NeverEnds();
            Result = r;
        }

        public static string Describe(Recurrence r)
        {
            if (r == null) return "";
            string s;
            var w = r as Recurrence.WeeklyPattern;
            if (r is Recurrence.DailyPattern) s = "täglich";
            else if (w != null) s = "wöchentlich am " + string.Join(", ", w.DaysOfTheWeek.Select(d => DayNames[Array.IndexOf(Weekdays, d) < 0 ? 0 : Array.IndexOf(Weekdays, d)]));
            else if (r is Recurrence.MonthlyPattern) s = "monatlich";
            else s = "jährlich";
            if (r.NumberOfOccurrences.HasValue) s += ", " + r.NumberOfOccurrences + " Termine";
            else if (r.EndDate.HasValue) s += ", bis " + r.EndDate.Value.ToString("dd.MM.yyyy");
            return s;
        }
    }
}
