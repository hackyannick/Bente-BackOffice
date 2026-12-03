using System;
using System.Drawing;
using System.Windows.Forms;

namespace BenteOffice.Presentation.UI
{
    /// <summary>
    /// Selbst gezeichnetes Steuerelement mit eigener senkrechter Bildlaufleiste
    /// (verhält sich auf allen Plattformen gleich, anders als ScrollableControl.AutoScroll).
    /// </summary>
    public class VScrollPanel : Control
    {
        private readonly VScrollBar _bar = new VScrollBar { Visible = false };
        private int _scrollY, _content;

        public VScrollPanel()
        {
            Controls.Add(_bar);
            _bar.Scroll += (s, e) => { _scrollY = _bar.Value; Invalidate(); };
        }

        /// <summary>Breite des sichtbaren Bereichs ohne Bildlaufleiste.</summary>
        protected int ViewWidth { get { return ClientSize.Width - (_bar.Visible ? _bar.Width : 0); } }

        /// <summary>Wie ScrollableControl: Lesen liefert (0, -Y), Setzen erwartet die positive Position.</summary>
        public Point AutoScrollPosition
        {
            get { return new Point(0, -_scrollY); }
            set { SetScroll(value.Y); }
        }

        public Size AutoScrollMinSize
        {
            get { return new Size(0, _content); }
            set { _content = Math.Max(0, value.Height); UpdateBar(); }
        }

        private int MaxScroll { get { return Math.Max(0, _content - ClientSize.Height); } }

        private void SetScroll(int y)
        {
            y = Math.Max(0, Math.Min(MaxScroll, y));
            if (y == _scrollY) return;
            _scrollY = y;
            if (_bar.Visible) _bar.Value = Math.Min(_scrollY, Math.Max(0, _bar.Maximum - _bar.LargeChange + 1));
            Invalidate();
        }

        private void UpdateBar()
        {
            bool need = _content > ClientSize.Height && ClientSize.Height > 0;
            _bar.Visible = need;
            _bar.SetBounds(ClientSize.Width - _bar.Width, 0, _bar.Width, ClientSize.Height);
            if (need)
            {
                _bar.Minimum = 0;
                _bar.Maximum = _content;
                _bar.LargeChange = Math.Max(1, ClientSize.Height);
                _bar.SmallChange = 24;
            }
            _scrollY = Math.Max(0, Math.Min(MaxScroll, _scrollY));
            if (need) _bar.Value = Math.Min(_scrollY, Math.Max(0, _bar.Maximum - _bar.LargeChange + 1));
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateBar();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            SetScroll(_scrollY - e.Delta / 2);
        }
    }
}
