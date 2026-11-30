using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BenteOffice.Text
{
    /// <summary>Zeilenabstand eines Absatzes.</summary>
    public enum LineSpacingRule
    {
        Single = 0,
        OneAndHalf = 1,
        Double = 2,
        AtLeast = 3,
        Exactly = 4,
        Multiple = 5
    }

    public enum ListNumbering
    {
        None = 0,
        Bullet = 1,
        Arabic = 2,
        LowerLetter = 3,
        UpperLetter = 4,
        LowerRoman = 5,
        UpperRoman = 6
    }

    /// <summary>
    /// RichTextBox mit Zugriff auf die erweiterten Absatzformate (PARAFORMAT2),
    /// Nummerierung, Blocksatz, Druckunterstützung (EM_FORMATRANGE) und
    /// – falls verfügbar – dem neueren RichEdit-5.0-Steuerelement (Tabellen, Seitenumbrüche).
    /// </summary>
    public partial class RichTextBoxEx : RichTextBox
    {
        private static bool? _msftEditAvailable;

        public event MouseEventHandler WheelScrolled;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                if (IsWindows && MsftEditAvailable)
                    cp.ClassName = "RICHEDIT50W";
                return cp;
            }
        }

        private static bool IsWindows
        {
            get { return Environment.OSVersion.Platform == PlatformID.Win32NT && Type.GetType("Mono.Runtime") == null; }
        }

        private static bool MsftEditAvailable
        {
            get
            {
                if (_msftEditAvailable == null)
                {
                    try { _msftEditAvailable = LoadLibrary("msftedit.dll") != IntPtr.Zero; }
                    catch { _msftEditAvailable = false; }
                }
                return _msftEditAvailable.Value;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (IsWindows)
            {
                try { SendMessage(Handle, EM_SETTYPOGRAPHYOPTIONS, (IntPtr)TO_ADVANCEDTYPOGRAPHY, (IntPtr)TO_ADVANCEDTYPOGRAPHY); }
                catch { }
            }
        }

        /// <summary>
        /// Wird nach jedem Neuzeichnen ausgelöst, um darüber zu zeichnen (z. B. rote Wellenlinien
        /// der Rechtschreibprüfung). ClipRectangle ist der neu gezeichnete Bereich.
        /// </summary>
        public event PaintEventHandler PaintOverlay;

        [StructLayout(LayoutKind.Sequential)]
        private struct UPDATERECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        private static extern bool GetUpdateRect(IntPtr hWnd, out UPDATERECT rect, bool erase);

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x000F && PaintOverlay != null) // WM_PAINT
            {
                Rectangle clip = ClientRectangle;
                if (IsWindows)
                {
                    UPDATERECT r;
                    if (GetUpdateRect(Handle, out r, false) && r.Right > r.Left && r.Bottom > r.Top)
                        clip = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                }
                base.WndProc(ref m);
                try
                {
                    using (var g = CreateGraphics())
                    {
                        g.SetClip(clip);
                        PaintOverlay(this, new PaintEventArgs(g, clip));
                    }
                }
                catch { }
                return;
            }
            if (m.Msg == WM_MOUSEWHEEL && WheelScrolled != null)
            {
                int delta = (short)((long)m.WParam >> 16 & 0xFFFF);
                WheelScrolled(this, new MouseEventArgs(MouseButtons.None, 0, 0, 0, delta));
                return;
            }
            base.WndProc(ref m);
        }

        // ---------------------- Absatzformat ----------------------

        private bool TryGetPara(out PARAFORMAT2 pf)
        {
            pf = new PARAFORMAT2();
            pf.cbSize = Marshal.SizeOf(typeof(PARAFORMAT2));
            pf.rgxTabs = new int[32];
            if (!IsWindows || !IsHandleCreated) return false;
            try
            {
                SendMessage(Handle, EM_GETPARAFORMAT, IntPtr.Zero, ref pf);
                return true;
            }
            catch { return false; }
        }

        private void SetPara(PARAFORMAT2 pf)
        {
            if (!IsWindows || !IsHandleCreated) return;
            pf.cbSize = Marshal.SizeOf(typeof(PARAFORMAT2));
            if (pf.rgxTabs == null) pf.rgxTabs = new int[32];
            try { SendMessage(Handle, EM_SETPARAFORMAT, IntPtr.Zero, ref pf); } catch { }
        }

        /// <summary>Blocksatz (ergänzt HorizontalAlignment).</summary>
        public bool SelectionJustified
        {
            get
            {
                PARAFORMAT2 pf;
                return TryGetPara(out pf) && pf.wAlignment == PFA_JUSTIFY;
            }
            set
            {
                if (!IsWindows)
                {
                    SelectionAlignment = HorizontalAlignment.Left;
                    return;
                }
                var pf = new PARAFORMAT2 { dwMask = PFM_ALIGNMENT, wAlignment = value ? PFA_JUSTIFY : PFA_LEFT };
                SetPara(pf);
            }
        }

        public ListNumbering SelectionNumbering
        {
            get
            {
                PARAFORMAT2 pf;
                if (!TryGetPara(out pf)) return SelectionBullet ? ListNumbering.Bullet : ListNumbering.None;
                return (ListNumbering)pf.wNumbering;
            }
            set
            {
                if (!IsWindows)
                {
                    SelectionBullet = value != ListNumbering.None;
                    return;
                }
                var pf = new PARAFORMAT2
                {
                    dwMask = PFM_NUMBERING | PFM_NUMBERINGSTART | PFM_NUMBERINGSTYLE | PFM_NUMBERINGTAB | PFM_STARTINDENT | PFM_OFFSET,
                    wNumbering = (short)value,
                    wNumberingStart = 1,
                    wNumberingStyle = value == ListNumbering.Bullet ? (short)0 : PFNS_PERIOD,
                    wNumberingTab = 360,
                    dxStartIndent = value == ListNumbering.None ? 0 : 360,
                    dxOffset = value == ListNumbering.None ? 0 : 360
                };
                SetPara(pf);
            }
        }

        /// <summary>Abstand vor dem Absatz in Punkt.</summary>
        public float SelectionSpaceBefore
        {
            get { PARAFORMAT2 pf; return TryGetPara(out pf) ? pf.dySpaceBefore / 20f : 0; }
            set { SetPara(new PARAFORMAT2 { dwMask = PFM_SPACEBEFORE, dySpaceBefore = (int)(value * 20) }); }
        }

        /// <summary>Abstand nach dem Absatz in Punkt.</summary>
        public float SelectionSpaceAfter
        {
            get { PARAFORMAT2 pf; return TryGetPara(out pf) ? pf.dySpaceAfter / 20f : 0; }
            set { SetPara(new PARAFORMAT2 { dwMask = PFM_SPACEAFTER, dySpaceAfter = (int)(value * 20) }); }
        }

        public LineSpacingRule SelectionLineSpacingRule
        {
            get { PARAFORMAT2 pf; return TryGetPara(out pf) ? (LineSpacingRule)pf.bLineSpacingRule : LineSpacingRule.Single; }
        }

        /// <summary>Wert zum Zeilenabstand: bei Exactly/AtLeast in Punkt, bei Multiple in Zeilen.</summary>
        public float SelectionLineSpacingValue
        {
            get
            {
                PARAFORMAT2 pf;
                if (!TryGetPara(out pf)) return 1;
                if (pf.bLineSpacingRule == (byte)LineSpacingRule.Multiple) return pf.dyLineSpacing / 20f;
                return pf.dyLineSpacing / 20f;
            }
        }

        public void SetLineSpacing(LineSpacingRule rule, float value)
        {
            int dy;
            switch (rule)
            {
                case LineSpacingRule.Multiple: dy = (int)(value * 20); break;
                case LineSpacingRule.Exactly:
                case LineSpacingRule.AtLeast: dy = (int)(value * 20); break;
                default: dy = 0; break;
            }
            SetPara(new PARAFORMAT2 { dwMask = PFM_LINESPACING, bLineSpacingRule = (byte)rule, dyLineSpacing = dy });
        }

        // ---------------------- Drucken ----------------------

        /// <summary>
        /// Druckt Text ab <paramref name="charFrom"/> in das angegebene Rechteck (Hundertstel Zoll).
        /// Gibt den Index des ersten nicht gedruckten Zeichens zurück.
        /// </summary>
        public int FormatRange(bool measureOnly, System.Drawing.Printing.PrintPageEventArgs e, int charFrom, int charTo)
        {
            if (!IsWindows) return FallbackPrint(measureOnly, e, charFrom, charTo);

            RECT rectToPrint;
            rectToPrint.Top = (int)(e.MarginBounds.Top * AnInch);
            rectToPrint.Bottom = (int)(e.MarginBounds.Bottom * AnInch);
            rectToPrint.Left = (int)(e.MarginBounds.Left * AnInch);
            rectToPrint.Right = (int)(e.MarginBounds.Right * AnInch);

            RECT rectPage;
            rectPage.Top = (int)(e.PageBounds.Top * AnInch);
            rectPage.Bottom = (int)(e.PageBounds.Bottom * AnInch);
            rectPage.Left = (int)(e.PageBounds.Left * AnInch);
            rectPage.Right = (int)(e.PageBounds.Right * AnInch);

            IntPtr hdc = e.Graphics.GetHdc();
            try
            {
                FORMATRANGE fmtRange;
                fmtRange.chrg.cpMax = charTo;
                fmtRange.chrg.cpMin = charFrom;
                fmtRange.hdc = hdc;
                fmtRange.hdcTarget = hdc;
                fmtRange.rc = rectToPrint;
                fmtRange.rcPage = rectPage;

                IntPtr wparam = new IntPtr(measureOnly ? 0 : 1);
                IntPtr lparam = Marshal.AllocCoTaskMem(Marshal.SizeOf(fmtRange));
                try
                {
                    Marshal.StructureToPtr(fmtRange, lparam, false);
                    IntPtr res = SendMessage(Handle, EM_FORMATRANGE, wparam, lparam);
                    return res.ToInt32();
                }
                finally
                {
                    Marshal.FreeCoTaskMem(lparam);
                }
            }
            finally
            {
                e.Graphics.ReleaseHdc(hdc);
            }
        }

        public void FormatRangeDone()
        {
            if (!IsWindows || !IsHandleCreated) return;
            try { SendMessage(Handle, EM_FORMATRANGE, IntPtr.Zero, IntPtr.Zero); } catch { }
        }

        /// <summary>Einfacher Textdruck für Nicht-Windows-Laufzeitumgebungen (z. B. Mono).</summary>
        private int FallbackPrint(bool measureOnly, System.Drawing.Printing.PrintPageEventArgs e, int charFrom, int charTo)
        {
            var text = Text.Substring(charFrom, Math.Max(0, Math.Min(charTo, Text.Length) - charFrom));
            int chars, lines;
            e.Graphics.MeasureString(text, Font, e.MarginBounds.Size, StringFormat.GenericTypographic, out chars, out lines);
            if (!measureOnly)
                e.Graphics.DrawString(text.Substring(0, chars), Font, Brushes.Black, e.MarginBounds, StringFormat.GenericTypographic);
            return charFrom + Math.Max(1, chars);
        }

        private const double AnInch = 14.4; // 1/100 Zoll -> Twips

        // ---------------------- Native ----------------------

        private const int WM_USER = 0x0400;
        private const int WM_MOUSEWHEEL = 0x020A;
        private const int EM_FORMATRANGE = WM_USER + 57;
        private const int EM_GETPARAFORMAT = WM_USER + 61;
        private const int EM_SETPARAFORMAT = WM_USER + 71;
        private const int EM_SETTYPOGRAPHYOPTIONS = WM_USER + 202;
        private const int TO_ADVANCEDTYPOGRAPHY = 1;

        private const uint PFM_STARTINDENT = 0x1;
        private const uint PFM_OFFSET = 0x4;
        private const uint PFM_ALIGNMENT = 0x8;
        private const uint PFM_NUMBERING = 0x20;
        private const uint PFM_SPACEBEFORE = 0x40;
        private const uint PFM_SPACEAFTER = 0x80;
        private const uint PFM_LINESPACING = 0x100;
        private const uint PFM_NUMBERINGSTYLE = 0x2000;
        private const uint PFM_NUMBERINGTAB = 0x4000;
        private const uint PFM_NUMBERINGSTART = 0x8000;

        private const short PFA_LEFT = 1;
        private const short PFA_JUSTIFY = 4;
        private const short PFNS_PERIOD = 0x200;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct CHARRANGE { public int cpMin, cpMax; }

        [StructLayout(LayoutKind.Sequential)]
        private struct FORMATRANGE
        {
            public IntPtr hdc;
            public IntPtr hdcTarget;
            public RECT rc;
            public RECT rcPage;
            public CHARRANGE chrg;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PARAFORMAT2
        {
            public int cbSize;
            public uint dwMask;
            public short wNumbering;
            public short wEffects;
            public int dxStartIndent;
            public int dxRightIndent;
            public int dxOffset;
            public short wAlignment;
            public short cTabCount;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public int[] rgxTabs;
            public int dySpaceBefore;
            public int dySpaceAfter;
            public int dyLineSpacing;
            public short sStyle;
            public byte bLineSpacingRule;
            public byte bOutlineLevel;
            public short wShadingWeight;
            public short wShadingStyle;
            public short wNumberingStart;
            public short wNumberingStyle;
            public short wNumberingTab;
            public short wBorderSpace;
            public short wBorderWidth;
            public short wBorders;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref PARAFORMAT2 lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string lpFileName);
    }
}
