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

namespace BenteOffice.Presentation.UI
{
    /// <summary>Linker Bereich der Normalansicht mit den Registerkarten "Folien" und "Gliederung".</summary>
    public class LeftPane : Panel, IThemeable
    {
        private readonly PaneTabs _tabs;
        public SlideListView Slides { get; private set; }
        public OutlineView Outline { get; private set; }

        public event EventHandler CloseRequested;

        public LeftPane()
        {
            Slides = new SlideListView { Dock = DockStyle.Fill };
            Outline = new OutlineView { Dock = DockStyle.Fill, Visible = false };
            _tabs = new PaneTabs(new[] { "Folien", "Gliederung" }) { Dock = DockStyle.Top };
            _tabs.SelectedChanged += (s, e) =>
            {
                Slides.Visible = _tabs.Selected == 0;
                Outline.Visible = _tabs.Selected == 1;
                if (Outline.Visible) Outline.RefreshContent();
            };
            _tabs.CloseClicked += (s, e) => { var h = CloseRequested; if (h != null) h(this, EventArgs.Empty); };
            var body = new BorderPanel { Dock = DockStyle.Fill };
            body.Controls.Add(Slides);
            body.Controls.Add(Outline);
            Controls.Add(body);
            Controls.Add(_tabs);
        }

        public bool OutlineActive { get { return _tabs.Selected == 1; } }

        public void ApplyTheme(OfficeTheme theme)
        {
            BackColor = theme.PanelBack;
            Invalidate(true);
        }
    }

    /// <summary>Kleine Registerkartenleiste im Stil des Office-2003-Folienbereichs.</summary>
    public class PaneTabs : Control, IThemeable
    {
        private readonly string[] _titles;
        private int _selected;
        private int _hover = -1;

        public event EventHandler SelectedChanged;
        public event EventHandler CloseClicked;

        public PaneTabs(string[] titles)
        {
            _titles = titles;
            Height = 24;
            Font = new Font("Tahoma", 8.25f);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }

        public int Selected
        {
            get { return _selected; }
            set { if (_selected == value) return; _selected = value; Invalidate(); var h = SelectedChanged; if (h != null) h(this, EventArgs.Empty); }
        }

        private Rectangle TabRect(int i)
        {
            int w = 76;
            return new Rectangle(4 + i * (w - 2), 3, w, Height - 3);
        }

        private Rectangle CloseRect { get { return new Rectangle(Width - 20, 4, 16, 16); } }

        public void ApplyTheme(OfficeTheme theme) { Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var t = ThemeManager.Current;
            using (var br = new LinearGradientBrush(ClientRectangle, t.ToolBegin, t.PanelBack, 90f)) g.FillRectangle(br, ClientRectangle);
            using (var p = new Pen(t.Border)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
            for (int i = _titles.Length - 1; i >= 0; i--)
            {
                if (i == _selected) continue;
                DrawTab(g, i, false, t);
            }
            DrawTab(g, _selected, true, t);
            var cr = CloseRect;
            if (_hover == 99)
                using (var b = new SolidBrush(t.MenuHover)) g.FillRectangle(b, cr);
            using (var p = new Pen(t.ToolText, 1.6f))
            {
                g.DrawLine(p, cr.X + 4, cr.Y + 4, cr.Right - 5, cr.Bottom - 5);
                g.DrawLine(p, cr.Right - 5, cr.Y + 4, cr.X + 4, cr.Bottom - 5);
            }
        }

        private void DrawTab(Graphics g, int i, bool active, OfficeTheme t)
        {
            var r = TabRect(i);
            if (!active) r = new Rectangle(r.X, r.Y + 2, r.Width, r.Height - 2);
            var back = active ? Color.White : (_hover == i ? t.MenuHover : t.ToolMiddle);
            using (var path = new GraphicsPath())
            {
                path.AddLine(r.Left, r.Bottom, r.Left, r.Top + 3);
                path.AddLine(r.Left + 3, r.Top, r.Right - 3, r.Top);
                path.AddLine(r.Right, r.Top + 3, r.Right, r.Bottom);
                using (var b = new SolidBrush(back)) g.FillPath(b, path);
                using (var p = new Pen(t.Border)) g.DrawPath(p, path);
            }
            if (active) using (var p = new Pen(Color.White)) g.DrawLine(p, r.Left + 1, r.Bottom - 1, r.Right - 1, r.Bottom - 1);
            TextRenderer.DrawText(g, _titles[i], active ? new Font(Font, FontStyle.Bold) : Font, r, active ? Color.Black : (t.IsDark ? Color.White : Color.Black),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = CloseRect.Contains(e.Location) ? 99 : -1;
            for (int i = 0; i < _titles.Length && h < 0; i++) if (TabRect(i).Contains(e.Location)) h = i;
            if (h != _hover) { _hover = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = -1; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (CloseRect.Contains(e.Location)) { var h = CloseClicked; if (h != null) h(this, EventArgs.Empty); return; }
            for (int i = 0; i < _titles.Length; i++) if (TabRect(i).Contains(e.Location)) Selected = i;
        }
    }

    /// <summary>Gliederungsansicht: Titel und Aufzählungstexte aller Folien (Klick wählt die Folie).</summary>
    public class OutlineView : ScrollableControl
    {
        private sealed class Line
        {
            public int Slide;
            public int Level;   // -1 = Titelzeile
            public string Text;
            public int Y, Height;
        }

        private readonly List<Line> _lines = new List<Line>();
        private PresentationDocument _doc;
        private int _current;
        private readonly Font _titleFont = new Font("Arial", 10f, FontStyle.Bold);
        private readonly Font _textFont = new Font("Arial", 9f);

        public event EventHandler<int> SlideClicked;

        public OutlineView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            AutoScroll = true;
            BackColor = Color.White;
        }

        public PresentationDocument Document { get { return _doc; } set { _doc = value; RefreshContent(); } }

        public int CurrentSlide
        {
            get { return _current; }
            set { _current = value; if (Visible) { EnsureVisible(); Invalidate(); } }
        }

        public void RefreshContent()
        {
            _lines.Clear();
            if (_doc == null || !Visible) { Invalidate(); return; }
            int y = 6;
            int width = Math.Max(60, ClientSize.Width - 50);
            using (var g = CreateGraphics())
            {
                for (int i = 0; i < _doc.Slides.Count; i++)
                {
                    var s = _doc.Slides[i];
                    var title = s.TitleText;
                    int h = Measure(g, string.IsNullOrEmpty(title) ? " " : title, _titleFont, width);
                    _lines.Add(new Line { Slide = i, Level = -1, Text = title, Y = y, Height = Math.Max(20, h + 4) });
                    y += Math.Max(20, h + 4);
                    var bodies = s.Elements.OfType<ShapeElement>().Where(e => LayoutEngine.IsBodyLike(e) || e.Placeholder == PlaceholderKind.Subtitle);
                    foreach (var b in bodies)
                    {
                        foreach (var p in b.Paragraphs)
                        {
                            if (p.IsEmpty) continue;
                            int w = width - 16 * (p.Level + 1);
                            int lh = Measure(g, p.Text, _textFont, Math.Max(30, w));
                            _lines.Add(new Line { Slide = i, Level = p.Level, Text = p.Text.Replace("\v", " "), Y = y, Height = lh + 2 });
                            y += lh + 2;
                        }
                    }
                    y += 6;
                }
            }
            AutoScrollMinSize = new Size(0, y + 10);
            Invalidate();
        }

        private static int Measure(Graphics g, string text, Font f, int width)
        {
            return TextRenderer.MeasureText(g, text, f, new Size(width, 10000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) RefreshContent();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Visible) RefreshContent();
        }

        private void EnsureVisible()
        {
            var line = _lines.FirstOrDefault(l => l.Slide == _current && l.Level < 0);
            if (line == null) return;
            int top = -AutoScrollPosition.Y;
            if (line.Y < top || line.Y + line.Height > top + ClientSize.Height) AutoScrollPosition = new Point(0, Math.Max(0, line.Y - 10));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
            int width = Math.Max(60, ClientSize.Width - 50);
            var t = ThemeManager.Current;
            foreach (var l in _lines)
            {
                if (l.Level < 0)
                {
                    if (l.Slide == _current)
                        using (var b = new SolidBrush(t.AccentLight)) g.FillRectangle(b, 0, l.Y - 2, ClientSize.Width, l.Height);
                    TextRenderer.DrawText(g, (l.Slide + 1).ToString(), _textFont, new Rectangle(0, l.Y, 18, 16), Color.Black, TextFormatFlags.Right);
                    g.DrawImage(IconFactory.Get("slide"), 21, l.Y, 16, 16);
                    TextRenderer.DrawText(g, l.Text, _titleFont, new Rectangle(42, l.Y, width, l.Height), Color.Black, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                }
                else
                {
                    int x = 50 + l.Level * 16;
                    TextRenderer.DrawText(g, "•", _textFont, new Point(x - 10, l.Y), Color.Black);
                    TextRenderer.DrawText(g, l.Text, _textFont, new Rectangle(x, l.Y, Math.Max(30, width - 16 * (l.Level + 1)), l.Height), Color.Black, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            int y = e.Y - AutoScrollPosition.Y;
            var line = _lines.LastOrDefault(l => l.Y - 2 <= y);
            if (line != null) { var h = SlideClicked; if (h != null) h(this, line.Slide); }
        }

        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }
    }

    /// <summary>Notizenbereich unter der Folie mit Aufforderungstext.</summary>
    public class NotesPane : Panel, IThemeable
    {
        private readonly TextBox _box;
        private readonly Label _prompt;
        private bool _loading;

        public event EventHandler NotesEditStarted;
        public event EventHandler NotesChanged;
        public event EventHandler NotesEditEnded;

        public NotesPane()
        {
            Padding = new Padding(1);
            BackColor = Color.White;
            _box = new TextBox
            {
                Multiline = true,
                BorderStyle = BorderStyle.None,
                Dock = DockStyle.Fill,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Arial", 10f),
                AcceptsReturn = true
            };
            _prompt = new Label
            {
                Text = "Klicken Sie, um Notizen hinzuzufügen",
                AutoSize = true,
                ForeColor = Color.FromArgb(110, 110, 110),
                BackColor = Color.White,
                Font = new Font("Arial", 10f),
                Location = new Point(10, 8),
                Cursor = Cursors.IBeam
            };
            _prompt.Click += (s, e) => _box.Focus();
            var inner = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 6, 4, 4), BackColor = Color.White };
            inner.Controls.Add(_box);
            inner.Controls.Add(_prompt);
            _prompt.BringToFront();
            Controls.Add(inner);
            _box.GotFocus += (s, e) => { UpdatePrompt(); var h = NotesEditStarted; if (h != null) h(this, EventArgs.Empty); };
            _box.LostFocus += (s, e) => { UpdatePrompt(); var h = NotesEditEnded; if (h != null) h(this, EventArgs.Empty); };
            _box.TextChanged += (s, e) => { if (_loading) return; UpdatePrompt(); var h = NotesChanged; if (h != null) h(this, EventArgs.Empty); };
        }

        public TextBox Box { get { return _box; } }

        public string NotesText
        {
            get { return _box.Text.Replace("\r\n", "\n"); }
            set
            {
                _loading = true;
                try { _box.Text = (value ?? "").Replace("\r\n", "\n").Replace("\n", Environment.NewLine); }
                finally { _loading = false; }
                UpdatePrompt();
            }
        }

        private void UpdatePrompt()
        {
            _prompt.Visible = _box.TextLength == 0 && !_box.Focused;
        }

        public void ApplyTheme(OfficeTheme theme)
        {
            BackColor = theme.Border;
        }
    }
}
