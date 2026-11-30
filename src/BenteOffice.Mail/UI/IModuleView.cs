using System.Windows.Forms;

namespace BenteOffice.Mail.UI
{
    /// <summary>Ein Bereich des Hauptfensters (E-Mail, Kalender, Kontakte, Aufgaben).</summary>
    public interface IModuleView
    {
        string Title { get; }
        string IconName { get; }

        /// <summary>Inhalt für den Navigationsbereich links.</summary>
        Control NavigationContent { get; }

        /// <summary>Bereichsspezifische Symbolleiste.</summary>
        ToolStrip ModuleToolStrip { get; }

        Control View { get; }

        void Activate();
        void RefreshData();
        void NewItem();
        void DeleteSelected();
        void Print();
        string StatusText { get; }
    }
}
