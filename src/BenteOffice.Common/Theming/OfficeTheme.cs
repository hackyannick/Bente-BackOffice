using System.Collections.Generic;
using System.Drawing;

namespace BenteOffice.Common.Theming
{
    /// <summary>
    /// Farbpalette eines Farbschemas im Stil von Office 2003.
    /// Die ersten drei Schemata entsprechen den klassischen 2003-Farben (Blau, Oliv, Silber),
    /// die weiteren sind zusätzliche Varianten.
    /// </summary>
    public sealed class OfficeTheme
    {
        public string Key { get; private set; }
        public string DisplayName { get; private set; }

        /// <summary>True für dunkle Schemata – Menü- und Symbolleistentext wird dann hell gezeichnet.</summary>
        public bool IsDark { get; private set; }

        // Symbolleisten (Verlauf von oben nach unten)
        public Color ToolBegin { get; private set; }
        public Color ToolMiddle { get; private set; }
        public Color ToolEnd { get; private set; }
        public Color ToolBorder { get; private set; }

        // Menüleiste / Hintergrund des Symbolleistenbereichs (horizontaler Verlauf)
        public Color MenuBarBegin { get; private set; }
        public Color MenuBarEnd { get; private set; }

        // Dropdown-Menüs
        public Color MenuBorder { get; private set; }
        public Color DropDownBack { get; private set; }

        public Color GripDark { get; private set; }
        public Color GripLight { get; private set; }
        public Color SeparatorDark { get; private set; }
        public Color SeparatorLight { get; private set; }

        /// <summary>Hintergrund von Bereichen (Navigationsbereich, Aufgabenbereich).</summary>
        public Color PanelBack { get; private set; }

        /// <summary>Verlauf der Bereichsüberschriften (z. B. "Posteingang").</summary>
        public Color HeaderBegin { get; private set; }
        public Color HeaderEnd { get; private set; }
        public Color HeaderText { get; private set; }

        /// <summary>Rahmenfarbe von Bereichen und Steuerelementen.</summary>
        public Color Border { get; private set; }

        /// <summary>Arbeitsbereich hinter Dokumentseiten.</summary>
        public Color Workspace { get; private set; }

        /// <summary>Kräftige Markierungsfarbe (ausgewählte Listeneinträge).</summary>
        public Color Accent { get; private set; }
        /// <summary>Helle Markierungsfarbe (inaktive Auswahl, Gruppenköpfe).</summary>
        public Color AccentLight { get; private set; }

        /// <summary>Textfarbe in Menüleiste und Symbolleisten.</summary>
        public Color ToolText { get; private set; }

        // --- Office-2003-Hervorhebungen (für alle Schemata gleich: orange/gold) ---
        public Color HoverBegin { get { return Color.FromArgb(255, 244, 204); } }
        public Color HoverEnd { get { return Color.FromArgb(255, 208, 145); } }
        public Color PressedBegin { get { return Color.FromArgb(254, 145, 78); } }
        public Color PressedEnd { get { return Color.FromArgb(255, 211, 142); } }
        public Color CheckedBegin { get { return Color.FromArgb(255, 223, 154); } }
        public Color CheckedEnd { get { return Color.FromArgb(255, 166, 76); } }
        public Color MenuHover { get { return Color.FromArgb(255, 238, 194); } }

        /// <summary>Rahmen um hervorgehobene Schaltflächen.</summary>
        public Color HoverBorder { get; private set; }

        public override string ToString() { return DisplayName; }

        private static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }

        public static readonly OfficeTheme Blue = new OfficeTheme
        {
            Key = "blue", DisplayName = "Blau (Standard)",
            ToolBegin = C(227, 239, 255), ToolMiddle = C(203, 225, 252), ToolEnd = C(123, 164, 224), ToolBorder = C(59, 97, 156),
            MenuBarBegin = C(158, 190, 245), MenuBarEnd = C(196, 218, 250),
            MenuBorder = C(0, 45, 150), DropDownBack = C(246, 246, 246),
            GripDark = C(39, 65, 118), GripLight = Color.White,
            SeparatorDark = C(106, 140, 203), SeparatorLight = C(241, 249, 255),
            PanelBack = C(195, 218, 249),
            HeaderBegin = C(89, 135, 214), HeaderEnd = C(3, 56, 148), HeaderText = Color.White,
            Border = C(101, 147, 207), Workspace = C(144, 153, 174),
            Accent = C(49, 106, 197), AccentLight = C(193, 210, 238),
            ToolText = Color.Black, HoverBorder = C(0, 0, 128)
        };

        public static readonly OfficeTheme Olive = new OfficeTheme
        {
            Key = "olive", DisplayName = "Olivgrün",
            ToolBegin = C(255, 255, 237), ToolMiddle = C(206, 220, 167), ToolEnd = C(181, 196, 143), ToolBorder = C(96, 128, 88),
            MenuBarBegin = C(217, 217, 167), MenuBarEnd = C(242, 241, 228),
            MenuBorder = C(117, 141, 94), DropDownBack = C(244, 244, 238),
            GripDark = C(81, 94, 51), GripLight = Color.White,
            SeparatorDark = C(96, 128, 88), SeparatorLight = C(244, 247, 222),
            PanelBack = C(230, 234, 208),
            HeaderBegin = C(175, 192, 130), HeaderEnd = C(99, 122, 68), HeaderText = Color.White,
            Border = C(96, 128, 88), Workspace = C(151, 160, 123),
            Accent = C(113, 132, 72), AccentLight = C(220, 228, 190),
            ToolText = Color.Black, HoverBorder = C(63, 93, 56)
        };

        public static readonly OfficeTheme Silver = new OfficeTheme
        {
            Key = "silver", DisplayName = "Silber",
            ToolBegin = C(249, 249, 255), ToolMiddle = C(225, 226, 236), ToolEnd = C(147, 145, 176), ToolBorder = C(124, 124, 148),
            MenuBarBegin = C(215, 215, 229), MenuBarEnd = C(243, 243, 247),
            MenuBorder = C(124, 124, 148), DropDownBack = C(253, 250, 255),
            GripDark = C(84, 84, 117), GripLight = Color.White,
            SeparatorDark = C(110, 109, 143), SeparatorLight = Color.White,
            PanelBack = C(221, 220, 233),
            HeaderBegin = C(168, 167, 191), HeaderEnd = C(112, 111, 145), HeaderText = Color.White,
            Border = C(124, 124, 148), Workspace = C(155, 154, 179),
            Accent = C(110, 109, 143), AccentLight = C(220, 220, 232),
            ToolText = Color.Black, HoverBorder = C(75, 75, 111)
        };

        public static readonly OfficeTheme DarkGreen = new OfficeTheme
        {
            Key = "darkgreen", DisplayName = "Dunkelgrün",
            ToolBegin = C(236, 246, 238), ToolMiddle = C(196, 226, 204), ToolEnd = C(98, 160, 118), ToolBorder = C(30, 90, 55),
            MenuBarBegin = C(150, 196, 162), MenuBarEnd = C(206, 232, 213),
            MenuBorder = C(20, 75, 45), DropDownBack = C(246, 250, 247),
            GripDark = C(20, 70, 40), GripLight = Color.White,
            SeparatorDark = C(70, 130, 90), SeparatorLight = C(240, 250, 242),
            PanelBack = C(196, 224, 204),
            HeaderBegin = C(52, 128, 82), HeaderEnd = C(10, 66, 36), HeaderText = Color.White,
            Border = C(40, 100, 65), Workspace = C(120, 148, 128),
            Accent = C(26, 98, 58), AccentLight = C(190, 224, 200),
            ToolText = Color.Black, HoverBorder = C(10, 60, 30)
        };

        public static readonly OfficeTheme Purple = new OfficeTheme
        {
            Key = "purple", DisplayName = "Lila",
            ToolBegin = C(246, 240, 253), ToolMiddle = C(222, 208, 243), ToolEnd = C(150, 112, 200), ToolBorder = C(80, 45, 125),
            MenuBarBegin = C(186, 160, 225), MenuBarEnd = C(230, 220, 247),
            MenuBorder = C(70, 35, 115), DropDownBack = C(250, 247, 254),
            GripDark = C(60, 30, 100), GripLight = Color.White,
            SeparatorDark = C(120, 90, 170), SeparatorLight = C(250, 245, 255),
            PanelBack = C(222, 210, 242),
            HeaderBegin = C(128, 86, 186), HeaderEnd = C(64, 28, 110), HeaderText = Color.White,
            Border = C(100, 65, 150), Workspace = C(150, 135, 175),
            Accent = C(98, 56, 160), AccentLight = C(220, 206, 242),
            ToolText = Color.Black, HoverBorder = C(60, 25, 100)
        };

        public static readonly OfficeTheme Bordeaux = new OfficeTheme
        {
            Key = "bordeaux", DisplayName = "Bordeaux",
            ToolBegin = C(253, 240, 240), ToolMiddle = C(240, 206, 206), ToolEnd = C(178, 98, 104), ToolBorder = C(110, 30, 40),
            MenuBarBegin = C(214, 160, 165), MenuBarEnd = C(245, 225, 226),
            MenuBorder = C(100, 20, 30), DropDownBack = C(253, 248, 248),
            GripDark = C(90, 20, 30), GripLight = Color.White,
            SeparatorDark = C(160, 90, 95), SeparatorLight = C(255, 246, 246),
            PanelBack = C(240, 214, 216),
            HeaderBegin = C(160, 52, 64), HeaderEnd = C(90, 14, 26), HeaderText = Color.White,
            Border = C(130, 50, 60), Workspace = C(160, 128, 132),
            Accent = C(140, 30, 45), AccentLight = C(240, 206, 210),
            ToolText = Color.Black, HoverBorder = C(90, 15, 25)
        };

        public static readonly OfficeTheme Teal = new OfficeTheme
        {
            Key = "teal", DisplayName = "Petrol",
            ToolBegin = C(236, 250, 251), ToolMiddle = C(196, 233, 236), ToolEnd = C(88, 166, 176), ToolBorder = C(20, 95, 105),
            MenuBarBegin = C(140, 200, 207), MenuBarEnd = C(210, 238, 241),
            MenuBorder = C(10, 80, 90), DropDownBack = C(246, 252, 252),
            GripDark = C(10, 70, 80), GripLight = Color.White,
            SeparatorDark = C(60, 140, 150), SeparatorLight = C(240, 252, 253),
            PanelBack = C(196, 230, 234),
            HeaderBegin = C(36, 140, 152), HeaderEnd = C(8, 76, 88), HeaderText = Color.White,
            Border = C(30, 110, 120), Workspace = C(120, 150, 155),
            Accent = C(12, 110, 124), AccentLight = C(190, 230, 235),
            ToolText = Color.Black, HoverBorder = C(5, 60, 70)
        };

        public static readonly OfficeTheme Graphite = new OfficeTheme
        {
            Key = "graphite", DisplayName = "Graphit (dunkel)", IsDark = true,
            ToolBegin = C(124, 128, 136), ToolMiddle = C(96, 100, 108), ToolEnd = C(66, 68, 74), ToolBorder = C(30, 30, 34),
            MenuBarBegin = C(70, 72, 78), MenuBarEnd = C(98, 101, 108),
            MenuBorder = C(30, 30, 34), DropDownBack = C(62, 64, 70),
            GripDark = C(20, 20, 24), GripLight = C(150, 154, 160),
            SeparatorDark = C(40, 40, 44), SeparatorLight = C(120, 124, 130),
            PanelBack = C(84, 87, 94),
            HeaderBegin = C(112, 116, 124), HeaderEnd = C(44, 46, 51), HeaderText = Color.White,
            Border = C(40, 40, 44), Workspace = C(70, 72, 78),
            Accent = C(214, 124, 22), AccentLight = C(110, 114, 122),
            ToolText = Color.White, HoverBorder = C(20, 20, 24)
        };

        public static IList<OfficeTheme> All
        {
            get { return new[] { Blue, Olive, Silver, DarkGreen, Purple, Bordeaux, Teal, Graphite }; }
        }

        public static OfficeTheme FromKey(string key)
        {
            foreach (var t in All)
                if (string.Equals(t.Key, key, System.StringComparison.OrdinalIgnoreCase))
                    return t;
            return Blue;
        }
    }
}
