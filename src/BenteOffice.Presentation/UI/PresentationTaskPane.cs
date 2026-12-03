using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common.Controls;
using BenteOffice.Common.Icons;
using BenteOffice.Common.Theming;
using BenteOffice.Presentation.Model;
using LE = BenteOffice.Presentation.Model.LayoutEngine;
using BenteOffice.Presentation.Rendering;

namespace BenteOffice.Presentation.UI
{
    public enum TaskPage { Layout, Design, Transition }

    /// <summary>
    /// Aufgabenbereich mit umschaltbaren Seiten "Folienlayout", "Foliendesign" und "Folienübergang"
    /// (Umschalten über die Überschrift wie in Office 2003).
    /// </summary>
    public class PresentationTaskPane : Panel, IThemeable
    {
        private readonly Label _title;
        private readonly Label _close;
        private readonly Panel _body;
        private readonly Dictionary<TaskPage, Panel> _pages = new Dictionary<TaskPage, Panel>();
        private TaskPage _page = TaskPage.Layout;
        private readonly ContextMenuStrip _pageMenu = new ContextMenuStrip();
        private bool _updating;

        private readonly List<ChoiceTile> _layoutTiles = new List<ChoiceTile>();
        private readonly List<ChoiceTile> _designTiles = new List<ChoiceTile>();
        private ListBox _transitionList;
        private ComboBox _speed;
        private CheckBox _onClick, _auto, _autoPreview;
        private NumericUpDown _seconds;

        public event Action<SlideLayout> LayoutChosen;
        public event Action<string, bool> DesignChosen;
        public event EventHandler BackgroundRequested;
        public event Action<TransitionKind> TransitionChosen;
        public event Action<TransitionSpeed> SpeedChosen;
        public event Action<bool, float> AdvanceChanged;
        public event EventHandler ApplyTransitionToAll;
        public event EventHandler PlayRequested;
        public event EventHandler ShowRequested;

        public PresentationTaskPane()
        {
            Width = 252;
            Padding = new Padding(1);
            DoubleBuffered = true;

            var head = new GradientPanel { Dock = DockStyle.Top, Height = 26, Style = GradientPanel.GradientStyle.Toolbar };
            _title = new Label { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Tahoma", 9.5f, FontStyle.Bold), BackColor = Color.Transparent, Padding = new Padding(4, 0, 0, 0), Cursor = Cursors.Hand };
            _close = new Label { Text = "×", Dock = DockStyle.Right, Width = 22, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Arial", 12f, FontStyle.Bold), BackColor = Color.Transparent, Cursor = Cursors.Hand };
            var arrow = new Label { Text = "▼", Dock = DockStyle.Right, Width = 18, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Arial", 7f), BackColor = Color.Transparent, Cursor = Cursors.Hand };
            _close.Click += (s, e) => Visible = false;
            EventHandler showMenu = (s, e) => _pageMenu.Show(head, new Point(head.Width - 160, head.Height));
            _title.Click += showMenu;
            arrow.Click += showMenu;
            head.Controls.Add(_title);
            head.Controls.Add(arrow);
            head.Controls.Add(_close);

            foreach (TaskPage p in Enum.GetValues(typeof(TaskPage)))
            {
                var page = p;
                var mi = new ToolStripMenuItem(PageTitle(p), IconFactory.Get(PageIcon(p)));
                mi.Click += (s, e) => Page = page;
                _pageMenu.Items.Add(mi);
            }
            _pageMenu.Opening += (s, e) =>
            {
                for (int i = 0; i < _pageMenu.Items.Count; i++) ((ToolStripMenuItem)_pageMenu.Items[i]).Checked = (int)_page == i;
            };

            _body = new Panel { Dock = DockStyle.Fill };
            Controls.Add(_body);
            Controls.Add(head);

            _pages[TaskPage.Layout] = BuildLayoutPage();
            _pages[TaskPage.Design] = BuildDesignPage();
            _pages[TaskPage.Transition] = BuildTransitionPage();
            foreach (var pg in _pages.Values) { pg.Dock = DockStyle.Fill; pg.Visible = false; _body.Controls.Add(pg); }
            Page = TaskPage.Layout;
        }

        public static string PageTitle(TaskPage p)
        {
            switch (p)
            {
                case TaskPage.Design: return "Foliendesign";
                case TaskPage.Transition: return "Folienübergang";
                default: return "Folienlayout";
            }
        }

        private static string PageIcon(TaskPage p)
        {
            switch (p)
            {
                case TaskPage.Design: return "design";
                case TaskPage.Transition: return "transition";
                default: return "layout";
            }
        }

        public TaskPage Page
        {
            get { return _page; }
            set
            {
                _page = value;
                _title.Text = PageTitle(value);
                foreach (var kv in _pages) kv.Value.Visible = kv.Key == value;
            }
        }

        public bool AutoPreview { get { return _autoPreview.Checked; } }

        // ------------------------------------------------------------------
        // Seitenaufbau
        // ------------------------------------------------------------------

        private static Panel NewPage()
        {
            return new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(8, 6, 8, 6) };
        }

        private Label Section(string text)
        {
            var lbl = new Label { Text = text, AutoSize = false, Height = 22, Width = 200, TextAlign = ContentAlignment.BottomLeft, Font = new Font("Tahoma", 8.5f, FontStyle.Bold), Margin = new Padding(0, 6, 0, 4), Tag = "section" };
            lbl.Paint += (s, e) =>
            {
                using (var p = new Pen(ThemeManager.Current.SeparatorDark)) e.Graphics.DrawLine(p, 0, lbl.Height - 1, lbl.Width, lbl.Height - 1);
            };
            return lbl;
        }

        private static Label TextLabel(string text, int height = 30)
        {
            return new Label { Text = text, AutoSize = false, Width = 200, Height = height, Margin = new Padding(0, 2, 0, 2) };
        }

        /// <summary>Höhe des Kachelbereichs passend zur Anzahl der Kacheln setzen.</summary>
        private static void FitHost(FlowLayoutPanel host)
        {
            if (host.Controls.Count == 0) return;
            var c = host.Controls[0];
            int cw = c.Width + c.Margin.Horizontal, ch = c.Height + c.Margin.Vertical;
            int perRow = Math.Max(1, host.Width / cw);
            host.Height = (host.Controls.Count + perRow - 1) / perRow * ch + 2;
        }

        private static FlowLayoutPanel TileHost()
        {
            return new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = true, AutoSize = false, Width = 212, Margin = new Padding(0), Padding = new Padding(0) };
        }

        private Panel BuildLayoutPage()
        {
            var page = NewPage();
            page.Controls.Add(TextLabel("Folienlayout übernehmen:", 18));
            page.Controls.Add(Section("Textlayouts"));
            var host = TileHost();
            foreach (SlideLayout l in Enum.GetValues(typeof(SlideLayout)))
            {
                var layout = l;
                var tile = new ChoiceTile { Size = new Size(66, 56), Tag = l, ToolTipText = ModelNames.Layout(l) };
                tile.PaintContent = (g, r) => DrawLayoutPreview(g, r, layout);
                tile.Click += (s, e) => { var h = LayoutChosen; if (h != null) h(layout); };
                _layoutTiles.Add(tile);
                host.Controls.Add(tile);
            }
            FitHost(host);
            page.Controls.Add(host);
            page.Controls.Add(TextLabel("Klicken Sie auf ein Layout, um es auf die markierten Folien anzuwenden.", 44));
            return page;
        }

        private static void DrawLayoutPreview(Graphics g, Rectangle r, SlideLayout layout)
        {
            g.SmoothingMode = SmoothingMode.None;
            var slide = new Rectangle(r.X + 4, r.Y + 4, r.Width - 8, r.Height - 8);
            g.FillRectangle(Brushes.White, slide);
            g.DrawRectangle(Pens.Gray, slide);
            using (var title = new SolidBrush(Color.FromArgb(90, 90, 90)))
            using (var text = new SolidBrush(Color.FromArgb(150, 150, 150)))
            {
                int x = slide.X, y = slide.Y, w = slide.Width, h = slide.Height;
                switch (layout)
                {
                    case SlideLayout.TitleSlide:
                        g.FillRectangle(title, x + w / 6, y + h * 2 / 6, w * 4 / 6, 4);
                        g.FillRectangle(text, x + w / 4, y + h * 3 / 5, w / 2, 2);
                        g.FillRectangle(text, x + w / 3, y + h * 3 / 5 + 4, w / 3, 2);
                        break;
                    case SlideLayout.TitleOnly:
                        g.FillRectangle(title, x + w / 6, y + 5, w * 4 / 6, 4);
                        break;
                    case SlideLayout.Blank:
                        break;
                    case SlideLayout.TwoColumns:
                        g.FillRectangle(title, x + w / 6, y + 5, w * 4 / 6, 4);
                        for (int i = 0; i < 4; i++)
                        {
                            g.FillRectangle(text, x + 4, y + 15 + i * 5, w / 2 - 8, 2);
                            g.FillRectangle(text, x + w / 2 + 3, y + 15 + i * 5, w / 2 - 8, 2);
                        }
                        break;
                    default:
                        g.FillRectangle(title, x + w / 6, y + 5, w * 4 / 6, 4);
                        for (int i = 0; i < 4; i++)
                        {
                            g.FillRectangle(title, x + 5, y + 15 + i * 5, 2, 2);
                            g.FillRectangle(text, x + 9, y + 15 + i * 5, w - 16 - (i % 2) * 8, 2);
                        }
                        break;
                }
            }
        }

        private Panel BuildDesignPage()
        {
            var page = NewPage();
            page.Controls.Add(TextLabel("Klicken Sie auf ein Design, um es auf die markierten Folien anzuwenden. Über den Pfeil: für alle Folien übernehmen.", 56));
            page.Controls.Add(Section("Zur Verwendung verfügbar"));
            var host = TileHost();
            var sample = new PresentationDocument();
            foreach (var d in DesignCatalog.All)
            {
                var design = d;
                var s = new Slide { DesignKey = d.Key };
                LE.ApplyLayout(sample, s, SlideLayout.TitleAndText);
                s.TitleShape.Paragraphs[0].Runs[0].Text = "Titel";
                var body = s.FindPlaceholder(PlaceholderKind.Body);
                body.Paragraphs.Clear();
                body.Paragraphs.Add(new TextParagraph("Text"));
                body.Paragraphs.Add(new TextParagraph("Text"));
                Bitmap preview = SlideRenderer.RenderBitmap(sample, s, 92, 69);
                var tile = new ChoiceTile { Size = new Size(102, 82), Tag = d.Key, ToolTipText = d.Name, HasDropDown = true };
                tile.PaintContent = (g, r) =>
                {
                    g.DrawImage(preview, r.X + 5, r.Y + 5, 92, 69);
                    g.DrawRectangle(Pens.Gray, r.X + 4, r.Y + 4, 93, 70);
                };
                tile.Click += (s2, e) => { var h = DesignChosen; if (h != null) h(design.Key, false); };
                var menu = new ContextMenuStrip();
                menu.Items.Add(new ToolStripMenuItem("Für alle Folien übernehmen", null, (s2, e) => { var h = DesignChosen; if (h != null) h(design.Key, true); }));
                menu.Items.Add(new ToolStripMenuItem("Für ausgewählte Folien übernehmen", null, (s2, e) => { var h = DesignChosen; if (h != null) h(design.Key, false); }));
                tile.DropDownMenu = menu;
                tile.ContextMenuStrip = menu;
                _designTiles.Add(tile);
                host.Controls.Add(tile);
            }
            FitHost(host);
            page.Controls.Add(host);
            page.Controls.Add(Section("Weitere Optionen"));
            var bg = new LinkLabel { Text = "Hintergrund...", AutoSize = true, Margin = new Padding(0, 4, 0, 4) };
            bg.LinkClicked += (s, e) => { var h = BackgroundRequested; if (h != null) h(this, EventArgs.Empty); };
            page.Controls.Add(bg);
            return page;
        }

        private Panel BuildTransitionPage()
        {
            var page = NewPage();
            page.Controls.Add(TextLabel("Auf markierte Folien anwenden:", 18));
            _transitionList = new ListBox { Width = 200, Height = 190, IntegralHeight = false, Margin = new Padding(0, 2, 0, 4) };
            foreach (TransitionKind k in Enum.GetValues(typeof(TransitionKind))) _transitionList.Items.Add(new Choice<TransitionKind>(k, ModelNames.Transition(k)));
            _transitionList.SelectedIndexChanged += (s, e) =>
            {
                if (_updating || _transitionList.SelectedItem == null) return;
                var h = TransitionChosen; if (h != null) h(((Choice<TransitionKind>)_transitionList.SelectedItem).Value);
                if (_autoPreview.Checked) { var p = PlayRequested; if (p != null) p(this, EventArgs.Empty); }
            };
            page.Controls.Add(_transitionList);

            page.Controls.Add(Section("Übergang ändern"));
            var speedRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0), WrapContents = false };
            speedRow.Controls.Add(new Label { Text = "Geschwindigkeit:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
            _speed = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 96 };
            foreach (TransitionSpeed sp in new[] { TransitionSpeed.Slow, TransitionSpeed.Medium, TransitionSpeed.Fast }) _speed.Items.Add(new Choice<TransitionSpeed>(sp, ModelNames.Speed(sp)));
            _speed.SelectedIndexChanged += (s, e) =>
            {
                if (_updating || _speed.SelectedItem == null) return;
                var h = SpeedChosen; if (h != null) h(((Choice<TransitionSpeed>)_speed.SelectedItem).Value);
            };
            speedRow.Controls.Add(_speed);
            page.Controls.Add(speedRow);

            page.Controls.Add(Section("Nächste Folie"));
            _onClick = new CheckBox { Text = "Bei Mausklick", AutoSize = true, Checked = true };
            var autoRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0), WrapContents = false };
            _auto = new CheckBox { Text = "Automatisch nach", AutoSize = true, Margin = new Padding(3, 4, 2, 0) };
            _seconds = new NumericUpDown { Minimum = 0, Maximum = 3600, DecimalPlaces = 0, Width = 52, Value = 5 };
            autoRow.Controls.Add(_auto);
            autoRow.Controls.Add(_seconds);
            autoRow.Controls.Add(new Label { Text = "s", AutoSize = true, Margin = new Padding(2, 6, 0, 0) });
            EventHandler adv = (s, e) =>
            {
                if (_updating) return;
                _seconds.Enabled = _auto.Checked;
                var h = AdvanceChanged; if (h != null) h(_onClick.Checked, _auto.Checked ? (float)_seconds.Value : 0f);
            };
            _onClick.CheckedChanged += adv;
            _auto.CheckedChanged += adv;
            _seconds.ValueChanged += adv;
            page.Controls.Add(_onClick);
            page.Controls.Add(autoRow);

            var all = new Button { Text = "Für alle Folien übernehmen", Width = 200, Height = 24, Margin = new Padding(0, 10, 0, 6) };
            all.Click += (s, e) => { var h = ApplyTransitionToAll; if (h != null) h(this, EventArgs.Empty); };
            page.Controls.Add(all);
            var play = new Button { Text = "Wiedergabe", Width = 200, Height = 24, Margin = new Padding(0, 2, 0, 2), Image = IconFactory.Get("play"), ImageAlign = ContentAlignment.MiddleLeft, TextImageRelation = TextImageRelation.ImageBeforeText };
            play.Click += (s, e) => { var h = PlayRequested; if (h != null) h(this, EventArgs.Empty); };
            var show = new Button { Text = "Bildschirmpräsentation", Width = 200, Height = 24, Margin = new Padding(0, 2, 0, 2), Image = IconFactory.Get("slideshow"), ImageAlign = ContentAlignment.MiddleLeft, TextImageRelation = TextImageRelation.ImageBeforeText };
            show.Click += (s, e) => { var h = ShowRequested; if (h != null) h(this, EventArgs.Empty); };
            page.Controls.Add(play);
            page.Controls.Add(show);
            _autoPreview = new CheckBox { Text = "Automatische Vorschau", AutoSize = true, Checked = true, Margin = new Padding(3, 8, 0, 0) };
            page.Controls.Add(_autoPreview);
            return page;
        }

        // ------------------------------------------------------------------
        // Zustand
        // ------------------------------------------------------------------

        public void UpdateState(Slide slide)
        {
            if (slide == null) return;
            _updating = true;
            try
            {
                foreach (var t in _layoutTiles) t.Checked = (SlideLayout)t.Tag == slide.Layout;
                foreach (var t in _designTiles) t.Checked = string.Equals((string)t.Tag, slide.DesignKey, StringComparison.OrdinalIgnoreCase);
                for (int i = 0; i < _transitionList.Items.Count; i++)
                    if (((Choice<TransitionKind>)_transitionList.Items[i]).Value == slide.Transition) _transitionList.SelectedIndex = i;
                for (int i = 0; i < _speed.Items.Count; i++)
                    if (((Choice<TransitionSpeed>)_speed.Items[i]).Value == slide.TransitionSpeed) _speed.SelectedIndex = i;
                _onClick.Checked = slide.AdvanceOnClick;
                _auto.Checked = slide.AdvanceAfter > 0;
                _seconds.Enabled = _auto.Checked;
                if (slide.AdvanceAfter > 0) _seconds.Value = (decimal)Math.Max(0, Math.Min(3600, Math.Round(slide.AdvanceAfter)));
            }
            finally { _updating = false; }
        }

        public void ApplyTheme(OfficeTheme theme)
        {
            BackColor = theme.Border;
            var back = theme.IsDark ? Color.FromArgb(240, 240, 242) : TaskPane.Lighten(theme.PanelBack, 0.55f);
            _body.BackColor = back;
            foreach (var p in _pages.Values)
            {
                p.BackColor = back;
                foreach (Control c in p.Controls)
                    if ("section".Equals(c.Tag)) c.ForeColor = theme.HeaderEnd;
            }
            _title.ForeColor = theme.ToolText;
            _close.ForeColor = theme.ToolText;
            foreach (Control c in _title.Parent.Controls) c.ForeColor = theme.ToolText;
        }

        private sealed class Choice<T>
        {
            public readonly T Value;
            private readonly string _text;
            public Choice(T value, string text) { Value = value; _text = text; }
            public override string ToString() { return _text; }
        }
    }

    /// <summary>Auswahlkachel mit Hervorhebung im Office-2003-Stil (Layout- und Designvorschau).</summary>
    public class ChoiceTile : Control
    {
        private bool _hover, _checked, _hoverArrow;
        private readonly ToolTip _tip = new ToolTip();

        public Action<Graphics, Rectangle> PaintContent;
        public bool HasDropDown;
        public ContextMenuStrip DropDownMenu;

        public ChoiceTile()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Margin = new Padding(1);
            Cursor = Cursors.Hand;
        }

        public string ToolTipText { set { _tip.SetToolTip(this, value); } }

        public bool Checked { get { return _checked; } set { if (_checked != value) { _checked = value; Invalidate(); } } }

        private Rectangle ArrowRect { get { return new Rectangle(Width - 14, Height / 2 - 10, 12, 20); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var t = ThemeManager.Current;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            if (_checked || _hover)
            {
                using (var b = new LinearGradientBrush(new Rectangle(0, 0, Width, Height), _checked ? t.CheckedBegin : t.HoverBegin, _checked ? t.CheckedEnd : t.HoverEnd, 90f))
                    g.FillRectangle(b, r);
                using (var p = new Pen(t.HoverBorder)) g.DrawRectangle(p, r);
            }
            if (PaintContent != null) PaintContent(g, new Rectangle(0, 0, HasDropDown ? Width - 2 : Width, Height));
            if (HasDropDown && _hover)
            {
                var ar = ArrowRect;
                using (var b = new SolidBrush(_hoverArrow ? t.PressedBegin : t.HoverEnd)) g.FillRectangle(b, ar);
                using (var p = new Pen(t.HoverBorder)) g.DrawRectangle(p, ar);
                g.FillPolygon(Brushes.Black, new[] { new Point(ar.X + 3, ar.Y + 8), new Point(ar.Right - 2, ar.Y + 8), new Point(ar.X + ar.Width / 2, ar.Y + 12) });
            }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _hoverArrow = false; Invalidate(); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool a = HasDropDown && ArrowRect.Contains(e.Location);
            if (a != _hoverArrow) { _hoverArrow = a; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && HasDropDown && DropDownMenu != null && ArrowRect.Contains(e.Location))
            {
                DropDownMenu.Show(this, new Point(ArrowRect.Right, ArrowRect.Bottom));
                return;
            }
            base.OnMouseDown(e);
        }

        protected override void OnClick(EventArgs e)
        {
            var me = e as MouseEventArgs;
            if (me != null && (me.Button != MouseButtons.Left || HasDropDown && ArrowRect.Contains(me.Location))) return;
            base.OnClick(e);
        }
    }
}
