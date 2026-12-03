using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;
using BenteOffice.Common.Icons;
using BenteOffice.Presentation.Model;
using LE = BenteOffice.Presentation.Model.LayoutEngine;
using BenteOffice.Presentation.Rendering;

namespace BenteOffice.Presentation.UI
{
    /// <summary>
    /// Bildschirmpräsentation: randloses Vollbildfenster auf dem Bildschirm des Hauptfensters,
    /// schwarze Ränder, Folienübergänge mit vorab gerenderten Bildern.
    /// </summary>
    public class SlideShowForm : Form
    {
        private readonly PresentationDocument _doc;
        private readonly bool _endWithBlack;
        private int _index;            // aktuelle Folie; == Count bedeutet Endbildschirm
        private Bitmap _current;
        private readonly Dictionary<int, Bitmap> _cache = new Dictionary<int, Bitmap>();
        private TransitionRenderer _transition;
        private Bitmap _transFrom, _transTo;
        private DateTime _transStart;
        private int _transDuration;
        private readonly Timer _timer = new Timer { Interval = 15 };
        private readonly Timer _autoTimer = new Timer();
        private readonly Timer _cursorTimer = new Timer { Interval = 3000 };
        private bool _cursorHidden;
        private Color? _blank;          // Bildschirm schwarz/weiß
        private Point _lastMouse;
        private string _typedNumber = "";

        public int LastIndex { get { return Math.Min(_index, _doc.Slides.Count - 1); } }

        public SlideShowForm(PresentationDocument doc, int start, Rectangle screen, bool endWithBlack)
        {
            _doc = doc;
            _endWithBlack = endWithBlack;
            _index = Math.Max(0, Math.Min(doc.Slides.Count - 1, start));
            Text = "Bildschirmpräsentation";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = screen;
            BackColor = Color.Black;
            ShowInTaskbar = false;
            KeyPreview = true;
            TopMost = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
            _timer.Tick += (s, e) => TransitionTick();
            _autoTimer.Tick += (s, e) => { _autoTimer.Stop(); Next(); };
            _cursorTimer.Tick += (s, e) => { _cursorTimer.Stop(); if (!_cursorHidden) { Cursor.Hide(); _cursorHidden = true; } };
            ContextMenuStrip = BuildMenu();
            ContextMenuStrip.Opening += (s, e) => ShowCursor();
            ContextMenuStrip.Closed += (s, e) => _cursorTimer.Start();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            Focus();
            _current = Render(_index);
            StartTransitionTo(_index, null);
            _cursorTimer.Start();
        }

        // ------------------------------------------------------------------
        // Rendern
        // ------------------------------------------------------------------

        private Rectangle SlideArea
        {
            get
            {
                var c = ClientSize;
                float s = Math.Min(c.Width / _doc.Width, c.Height / _doc.Height);
                int w = (int)Math.Round(_doc.Width * s), h = (int)Math.Round(_doc.Height * s);
                return new Rectangle((c.Width - w) / 2, (c.Height - h) / 2, w, h);
            }
        }

        private Bitmap Render(int index)
        {
            Bitmap b;
            if (_cache.TryGetValue(index, out b)) return b;
            var area = SlideArea;
            if (index >= _doc.Slides.Count)
            {
                b = new Bitmap(Math.Max(1, area.Width), Math.Max(1, area.Height), PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(b)) g.Clear(Color.Black);
            }
            else b = SlideRenderer.RenderBitmap(_doc, _doc.Slides[index], Math.Max(1, area.Width), Math.Max(1, area.Height));
            _cache[index] = b;
            // Zwischenspeicher klein halten
            foreach (var k in _cache.Keys.Where(k => Math.Abs(k - index) > 2).ToList()) { _cache[k].Dispose(); _cache.Remove(k); }
            return b;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var area = SlideArea;
            if (_blank.HasValue)
            {
                using (var b = new SolidBrush(_blank.Value)) g.FillRectangle(b, ClientRectangle);
                return;
            }
            using (var black = new SolidBrush(Color.Black))
            {
                g.FillRectangle(black, 0, 0, ClientSize.Width, area.Top);
                g.FillRectangle(black, 0, area.Bottom, ClientSize.Width, ClientSize.Height - area.Bottom);
                g.FillRectangle(black, 0, area.Top, area.Left, area.Height);
                g.FillRectangle(black, area.Right, area.Top, ClientSize.Width - area.Right, area.Height);
            }
            if (_transition != null)
            {
                float t = (float)((DateTime.Now - _transStart).TotalMilliseconds / _transDuration);
                var state = g.Save();
                g.SetClip(area);
                _transition.Draw(g, area, t);
                g.Restore(state);
            }
            else if (_current != null)
            {
                g.DrawImageUnscaled(_current, area.X, area.Y);
            }
            if (_index >= _doc.Slides.Count && _transition == null)
            {
                using (var f = new Font("Arial", Math.Max(10f, area.Height / 40f)))
                    TextRenderer.DrawText(g, "Ende der Bildschirmpräsentation. Klicken Sie, um den Vorgang zu beenden.", f,
                        new Point(area.X + area.Width / 60, area.Y + area.Height / 60), Color.White);
            }
        }

        // ------------------------------------------------------------------
        // Navigation
        // ------------------------------------------------------------------

        private void StartTransitionTo(int index, Bitmap from)
        {
            StopTransition();
            _autoTimer.Stop();
            if (from != null) from = (Bitmap)from.Clone();
            var to = Render(index);
            var kind = index < _doc.Slides.Count ? _doc.Slides[index].Transition : TransitionKind.None;
            if (from == null)
            {
                from = new Bitmap(to.Width, to.Height, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(from)) g.Clear(Color.Black);
            }
            _current = to;
            if (kind == TransitionKind.None || index >= _doc.Slides.Count)
            {
                from.Dispose();
                Invalidate();
                AfterArrive();
                return;
            }
            _transFrom = from;
            _transTo = (Bitmap)to.Clone();
            _transition = new TransitionRenderer(_transFrom, _transTo, kind);
            _transDuration = TransitionRenderer.DurationMs(_doc.Slides[index].TransitionSpeed);
            _transStart = DateTime.Now;
            _timer.Start();
            Invalidate();
        }

        private void TransitionTick()
        {
            if (_transition == null) { _timer.Stop(); return; }
            if ((DateTime.Now - _transStart).TotalMilliseconds >= _transDuration)
            {
                StopTransition();
                Invalidate();
                AfterArrive();
                return;
            }
            Invalidate();
            Update();
        }

        private void StopTransition()
        {
            _timer.Stop();
            if (_transition != null) _transition.Dispose();
            if (_transFrom != null) _transFrom.Dispose();
            if (_transTo != null) _transTo.Dispose();
            _transition = null;
            _transFrom = _transTo = null;
        }

        private void AfterArrive()
        {
            if (_index < _doc.Slides.Count)
            {
                var s = _doc.Slides[_index];
                if (s.AdvanceAfter > 0)
                {
                    _autoTimer.Interval = Math.Max(100, (int)(s.AdvanceAfter * 1000));
                    _autoTimer.Start();
                }
                // nächste Folie vorbereiten
                if (_index + 1 <= _doc.Slides.Count) BeginInvoke((Action)(() => { if (!IsDisposed) Render(_index + 1); }));
            }
        }

        public void Next()
        {
            if (_blank.HasValue) { _blank = null; Invalidate(); return; }
            if (_transition != null) { StopTransition(); Invalidate(); AfterArrive(); return; }
            if (_index >= _doc.Slides.Count || (_index == _doc.Slides.Count - 1 && !_endWithBlack)) { Close(); return; }
            var from = _current;
            _index++;
            StartTransitionTo(_index, from);
        }

        public void Previous()
        {
            if (_blank.HasValue) { _blank = null; Invalidate(); return; }
            StopTransition();
            if (_index <= 0) { Invalidate(); return; }
            _index--;
            _current = Render(_index);
            _autoTimer.Stop();
            Invalidate();
        }

        public void GoTo(int index)
        {
            _blank = null;
            index = Math.Max(0, Math.Min(_doc.Slides.Count - 1, index));
            var from = _current;
            _index = index;
            StartTransitionTo(index, from);
        }

        private ContextMenuStrip BuildMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add(new ToolStripMenuItem("&Weiter", IconFactory.Get("next"), (s, e) => Next()));
            menu.Items.Add(new ToolStripMenuItem("&Zurück", IconFactory.Get("previous"), (s, e) => Previous()));
            var go = new ToolStripMenuItem("&Gehe zu Folie");
            go.DropDownItems.Add("(leer)");
            go.DropDownOpening += (s, e) =>
            {
                go.DropDownItems.Clear();
                for (int i = 0; i < _doc.Slides.Count; i++)
                {
                    int idx = i;
                    var title = _doc.Slides[i].TitleText;
                    var mi = new ToolStripMenuItem((i + 1) + " " + (string.IsNullOrEmpty(title) ? "Folie " + (i + 1) : title)) { Checked = i == _index };
                    mi.Click += (s2, e2) => GoTo(idx);
                    go.DropDownItems.Add(mi);
                }
            };
            menu.Items.Add(go);
            menu.Items.Add(new ToolStripSeparator());
            var screen = new ToolStripMenuItem("&Bildschirm");
            screen.DropDownItems.Add(new ToolStripMenuItem("Bildschirm &schwarz", null, (s, e) => { _blank = Color.Black; Invalidate(); }));
            screen.DropDownItems.Add(new ToolStripMenuItem("Bildschirm &weiß", null, (s, e) => { _blank = Color.White; Invalidate(); }));
            menu.Items.Add(screen);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Präsentation &beenden", IconFactory.Get("close"), (s, e) => Close()));
            return menu;
        }

        private void ShowCursor()
        {
            if (_cursorHidden) { Cursor.Show(); _cursorHidden = false; }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Math.Abs(e.X - _lastMouse.X) + Math.Abs(e.Y - _lastMouse.Y) < 3) return;
            _lastMouse = e.Location;
            ShowCursor();
            _cursorTimer.Stop();
            _cursorTimer.Start();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left)
            {
                if (_index < _doc.Slides.Count && !_doc.Slides[_index].AdvanceOnClick && _transition == null && !_blank.HasValue) return;
                Next();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (e.Delta < 0) Next(); else Previous();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Escape:
                case Keys.Control | Keys.Pause:
                case Keys.OemMinus:
                    Close(); return true;
                case Keys.Space:
                case Keys.Enter:
                    if (_typedNumber.Length > 0 && keyData == Keys.Enter)
                    {
                        int n;
                        if (int.TryParse(_typedNumber, out n)) GoTo(n - 1);
                        _typedNumber = "";
                        return true;
                    }
                    Next(); return true;
                case Keys.Right:
                case Keys.Down:
                case Keys.PageDown:
                case Keys.N:
                    Next(); return true;
                case Keys.Left:
                case Keys.Up:
                case Keys.PageUp:
                case Keys.Back:
                case Keys.P:
                    Previous(); return true;
                case Keys.Home: GoTo(0); return true;
                case Keys.End: GoTo(_doc.Slides.Count - 1); return true;
                case Keys.B:
                case Keys.OemPeriod:
                    _blank = _blank.HasValue ? (Color?)null : Color.Black; Invalidate(); return true;
                case Keys.W:
                case Keys.Oemcomma:
                    _blank = _blank.HasValue ? (Color?)null : Color.White; Invalidate(); return true;
            }
            var code = keyData & Keys.KeyCode;
            if (code >= Keys.D0 && code <= Keys.D9) { _typedNumber += (char)('0' + (code - Keys.D0)); return true; }
            if (code >= Keys.NumPad0 && code <= Keys.NumPad9) { _typedNumber += (char)('0' + (code - Keys.NumPad0)); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            ShowCursor();
            StopTransition();
            _autoTimer.Stop();
            _cursorTimer.Stop();
            foreach (var b in _cache.Values) b.Dispose();
            _cache.Clear();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _autoTimer.Dispose();
                _cursorTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
