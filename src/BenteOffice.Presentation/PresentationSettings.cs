using BenteOffice.Common;

namespace BenteOffice.Presentation
{
    /// <summary>Einstellungen von Bente Präsentation (%APPDATA%\BenteOffice\praesentation.xml).</summary>
    public class PresentationSettings
    {
        private static PresentationSettings _instance;
        private readonly SettingsStore _store = new SettingsStore("praesentation");

        public static PresentationSettings Instance { get { return _instance ?? (_instance = new PresentationSettings()); } }

        private PresentationSettings()
        {
            Recent = new RecentFiles(_store) { Max = RecentCount };
        }

        public RecentFiles Recent { get; private set; }

        public bool ShowTaskPane { get { return _store.GetBool("ShowTaskPane", true); } set { _store.SetBool("ShowTaskPane", value); } }
        public bool ShowStatusBar { get { return _store.GetBool("ShowStatusBar", true); } set { _store.SetBool("ShowStatusBar", value); } }
        public bool ShowStandardBar { get { return _store.GetBool("ShowStandardBar", true); } set { _store.SetBool("ShowStandardBar", value); } }
        public bool ShowFormatBar { get { return _store.GetBool("ShowFormatBar", true); } set { _store.SetBool("ShowFormatBar", value); } }
        public bool ShowDrawingBar { get { return _store.GetBool("ShowDrawingBar", true); } set { _store.SetBool("ShowDrawingBar", value); } }
        public bool SnapToGrid { get { return _store.GetBool("SnapToGrid", false); } set { _store.SetBool("SnapToGrid", value); } }
        public bool EndWithBlackSlide { get { return _store.GetBool("EndWithBlackSlide", true); } set { _store.SetBool("EndWithBlackSlide", value); } }
        public bool ShowPopupButton { get { return _store.GetBool("ShowPopupButton", true); } set { _store.SetBool("ShowPopupButton", value); } }
        public int GridSize { get { return _store.GetInt("GridSize", 6); } set { _store.SetInt("GridSize", value); } }
        public int ExportWidth { get { return _store.GetInt("ExportWidth", 1280); } set { _store.SetInt("ExportWidth", value); } }
        public int UndoLevels { get { return _store.GetInt("UndoLevels", 40); } set { _store.SetInt("UndoLevels", value); } }
        public int LeftPaneWidth { get { return _store.GetInt("LeftPaneWidth", 190); } set { _store.SetInt("LeftPaneWidth", value); } }
        public int NotesHeight { get { return _store.GetInt("NotesHeight", 90); } set { _store.SetInt("NotesHeight", value); } }
        public string DefaultDesign { get { return _store.Get("DefaultDesign", "standard"); } set { _store.Set("DefaultDesign", value); } }

        public int RecentCount
        {
            get { return _store.GetInt("RecentCount", 4); }
            set { _store.SetInt("RecentCount", value); if (Recent != null) Recent.Max = value; }
        }

        public void Save()
        {
            try { _store.Save(); } catch { }
        }
    }
}
