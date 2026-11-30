using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using BenteOffice.Common.Theming;

namespace BenteOffice.Text
{
    /// <summary>
    /// Leiste für Symbolleisten im Office-2003-Stil: jede Symbolleiste in einer eigenen Zeile,
    /// nicht gestreckt, auf dem Farbverlauf der Menüleiste.
    /// </summary>
    public class ToolbarHost : Panel
    {
        public ToolbarHost()
        {
            Dock = DockStyle.Top;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }

        public void AddToolStrip(ToolStrip ts)
        {
            ts.Dock = DockStyle.None;
            ts.AutoSize = false;
            ts.Stretch = false;
            ts.VisibleChanged += (s, e) => PerformLayout();
            ts.ItemAdded += (s, e) => PerformLayout();
            Controls.Add(ts);
            PerformLayout();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            int y = 1;
            foreach (Control c in Controls)
            {
                if (!c.Visible) continue;
                var ts = c as ToolStrip;
                if (ts != null)
                {
                    int pref = 6;
                    foreach (ToolStripItem item in ts.Items)
                        if (item.Available) pref += item.Width + item.Margin.Horizontal;
                    pref += ts.Padding.Horizontal + (ts.GripStyle == ToolStripGripStyle.Visible ? ts.GripRectangle.Width + ts.GripMargin.Horizontal : 0);
                    int w = Math.Max(30, Math.Min(pref, Width - 4));
                    if (ts.Width != w) ts.Width = w;
                    int th = Math.Max(25, ts.GetPreferredSize(Size.Empty).Height);
                    if (ts.Height != th) ts.Height = th;
                }
                c.Location = new Point(2, y);
                y += c.Height + 1;
            }
            int h = y == 1 ? 0 : y;
            if (Height != h) Height = h;
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            PerformLayout();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var t = ThemeManager.Current;
            if (Width <= 0 || Height <= 0) return;
            using (var br = new LinearGradientBrush(ClientRectangle, t.MenuBarBegin, t.MenuBarEnd, 0f))
                e.Graphics.FillRectangle(br, ClientRectangle);
        }
    }
}
