using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using BenteOffice.Common.Theming;

namespace BenteOffice.Common.Controls
{
    /// <summary>
    /// Bereich für mehrere Symbolleisten nebeneinander (bricht bei Platzmangel in eine neue Zeile um),
    /// mit dem Hintergrundverlauf des Farbschemas – zuverlässiger als ToolStripPanel.Join.
    /// </summary>
    public class ToolbarHost : Panel, IThemeable
    {
        private bool _layouting;

        public ToolbarHost()
        {
            Dock = DockStyle.Top;
            Height = 26;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }

        public void SetToolStrips(params ToolStrip[] strips)
        {
            SuspendLayout();
            Controls.Clear();
            foreach (var ts in strips)
            {
                if (ts == null) continue;
                ts.Dock = DockStyle.None;
                ts.AutoSize = true;
                ts.Stretch = false;
                Controls.Add(ts);
            }
            ResumeLayout(true);
            PerformLayout();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            if (_layouting) return;
            _layouting = true;
            try
            {
                int x = 2, y = 0, rowH = 0;
                foreach (Control c in Controls)
                {
                    if (!c.Visible) continue;
                    var sz = c.PreferredSize;
                    if (x > 2 && x + sz.Width > Width) { x = 2; y += rowH; rowH = 0; }
                    c.SetBounds(x, y, sz.Width, sz.Height);
                    x += sz.Width + 2;
                    rowH = Math.Max(rowH, sz.Height);
                }
                int h = Math.Max(1, y + rowH);
                if (Height != h) Height = h;
            }
            finally { _layouting = false; }
        }

        public void ApplyTheme(OfficeTheme theme) { Invalidate(); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var t = ThemeManager.Current;
            var r = ClientRectangle;
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var br = new LinearGradientBrush(r, t.MenuBarBegin, t.MenuBarEnd, 0f))
                e.Graphics.FillRectangle(br, r);
        }
    }
}
