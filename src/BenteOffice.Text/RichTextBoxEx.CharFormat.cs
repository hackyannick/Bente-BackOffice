using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BenteOffice.Text
{
    /// <summary>
    /// Zeichenformatierung über EM_SETCHARFORMAT: einzelne Attribute (fett, Schriftart, Größe …)
    /// werden geändert, ohne die übrigen Formate einer gemischten Markierung zu verlieren.
    /// </summary>
    public partial class RichTextBoxEx
    {
        private const int EM_GETCHARFORMAT = WM_USER + 58;
        private const int EM_SETCHARFORMAT = WM_USER + 68;
        private const int SCF_SELECTION = 1;

        private const uint CFM_BOLD = 0x1, CFM_ITALIC = 0x2, CFM_UNDERLINE = 0x4, CFM_STRIKEOUT = 0x8;
        private const uint CFM_SIZE = 0x80000000, CFM_FACE = 0x20000000;
        private const uint CFE_BOLD = 0x1, CFE_ITALIC = 0x2, CFE_UNDERLINE = 0x4, CFE_STRIKEOUT = 0x8;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct CHARFORMAT2
        {
            public int cbSize;
            public uint dwMask;
            public uint dwEffects;
            public int yHeight;
            public int yOffset;
            public int crTextColor;
            public byte bCharSet;
            public byte bPitchAndFamily;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szFaceName;
            public short wWeight;
            public short sSpacing;
            public int crBackColor;
            public int lcid;
            public int dwReserved;
            public short sStyle;
            public short wKerning;
            public byte bUnderlineType;
            public byte bAnimation;
            public byte bRevAuthor;
            public byte bReserved1;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessageCF(IntPtr hWnd, int msg, IntPtr wParam, ref CHARFORMAT2 lParam);

        private bool NativeOk { get { return IsWindows && IsHandleCreated; } }

        private CHARFORMAT2 NewCF()
        {
            var cf = new CHARFORMAT2();
            cf.cbSize = Marshal.SizeOf(typeof(CHARFORMAT2));
            cf.szFaceName = "";
            return cf;
        }

        private bool SetCF(CHARFORMAT2 cf)
        {
            if (!NativeOk) return false;
            try
            {
                SendMessageCF(Handle, EM_SETCHARFORMAT, (IntPtr)SCF_SELECTION, ref cf);
                return true;
            }
            catch { return false; }
        }

        private bool GetCF(out CHARFORMAT2 cf)
        {
            cf = NewCF();
            if (!NativeOk) return false;
            try
            {
                SendMessageCF(Handle, EM_GETCHARFORMAT, (IntPtr)SCF_SELECTION, ref cf);
                return true;
            }
            catch { return false; }
        }

        private static uint StyleMask(FontStyle style)
        {
            switch (style)
            {
                case FontStyle.Bold: return CFM_BOLD;
                case FontStyle.Italic: return CFM_ITALIC;
                case FontStyle.Underline: return CFM_UNDERLINE;
                case FontStyle.Strikeout: return CFM_STRIKEOUT;
                default: return 0;
            }
        }

        /// <summary>True, wenn die gesamte Markierung den Stil besitzt.</summary>
        public bool SelectionHasStyle(FontStyle style)
        {
            CHARFORMAT2 cf;
            uint m = StyleMask(style);
            if (GetCF(out cf)) return (cf.dwMask & m) != 0 && (cf.dwEffects & m) != 0;
            var f = SelectionFont;
            return f != null && (f.Style & style) != 0;
        }

        /// <summary>Schaltet einen Stil für die gesamte Markierung ein oder aus.</summary>
        public void SetSelectionStyle(FontStyle style, bool on)
        {
            uint m = StyleMask(style);
            var cf = NewCF();
            cf.dwMask = m;
            cf.dwEffects = on ? m : 0;
            if (SetCF(cf)) return;
            var f = SelectionFont ?? Font;
            SelectionFont = new Font(f, on ? f.Style | style : f.Style & ~style);
        }

        public void ToggleSelectionStyle(FontStyle style)
        {
            SetSelectionStyle(style, !SelectionHasStyle(style));
        }

        /// <summary>Schriftart der Markierung (null bei gemischten Schriften).</summary>
        public string SelectionFontName
        {
            get
            {
                CHARFORMAT2 cf;
                if (GetCF(out cf)) return (cf.dwMask & CFM_FACE) != 0 ? cf.szFaceName : null;
                var f = SelectionFont;
                return f != null ? f.Name : null;
            }
            set
            {
                if (string.IsNullOrEmpty(value)) return;
                var cf = NewCF();
                cf.dwMask = CFM_FACE;
                cf.szFaceName = value;
                if (SetCF(cf)) return;
                var f = SelectionFont ?? Font;
                try { SelectionFont = new Font(value, f.Size, f.Style); } catch { }
            }
        }

        /// <summary>Schriftgrad in Punkt (0 bei gemischten Größen).</summary>
        public float SelectionFontSize
        {
            get
            {
                CHARFORMAT2 cf;
                if (GetCF(out cf)) return (cf.dwMask & CFM_SIZE) != 0 ? cf.yHeight / 20f : 0f;
                var f = SelectionFont;
                return f != null ? f.SizeInPoints : 0f;
            }
            set
            {
                if (value <= 0) return;
                var cf = NewCF();
                cf.dwMask = CFM_SIZE;
                cf.yHeight = (int)Math.Round(value * 20);
                if (SetCF(cf)) return;
                var f = SelectionFont ?? Font;
                SelectionFont = new Font(f.FontFamily, value, f.Style);
            }
        }

        /// <summary>Vergrößert/verkleinert alle Schriftgrade der Markierung um einen Schritt.</summary>
        public void GrowFont(bool grow)
        {
            float s = SelectionFontSize;
            if (s <= 0) s = 12;
            float[] sizes = { 8, 9, 10, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72 };
            float next = s;
            if (grow) { foreach (var x in sizes) if (x > s) { next = x; break; } if (next == s) next = s + 10; }
            else { for (int i = sizes.Length - 1; i >= 0; i--) if (sizes[i] < s) { next = sizes[i]; break; } if (next == s) next = Math.Max(1, s - 1); }
            SelectionFontSize = next;
        }
    }
}
