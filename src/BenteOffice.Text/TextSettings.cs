using System.Globalization;
using BenteOffice.Common;

namespace BenteOffice.Text
{
    /// <summary>Einstellungen von Bente Text (%APPDATA%\BenteOffice\text.xml).</summary>
    public class TextSettings
    {
        private static TextSettings _instance;
        private readonly SettingsStore _store = new SettingsStore("text");

        public static TextSettings Instance { get { return _instance ?? (_instance = new TextSettings()); } }

        private TextSettings()
        {
            Recent = new RecentFiles(_store) { Max = RecentCount };
        }

        public RecentFiles Recent { get; private set; }

        public string DefaultFont { get { return _store.Get("DefaultFont", "Times New Roman"); } set { _store.Set("DefaultFont", value); } }

        public float DefaultSize
        {
            get
            {
                float f;
                return float.TryParse(_store.Get("DefaultSize", "12"), NumberStyles.Float, CultureInfo.InvariantCulture, out f) && f > 0 ? f : 12f;
            }
            set { _store.Set("DefaultSize", value.ToString(CultureInfo.InvariantCulture)); }
        }

        public bool ShowTaskPane { get { return _store.GetBool("ShowTaskPane", true); } set { _store.SetBool("ShowTaskPane", value); } }
        public bool ShowRuler { get { return _store.GetBool("ShowRuler", true); } set { _store.SetBool("ShowRuler", value); } }
        public bool ShowStatusBar { get { return _store.GetBool("ShowStatusBar", true); } set { _store.SetBool("ShowStatusBar", value); } }
        public bool ShowStandardBar { get { return _store.GetBool("ShowStandardBar", true); } set { _store.SetBool("ShowStandardBar", value); } }
        public bool ShowFormatBar { get { return _store.GetBool("ShowFormatBar", true); } set { _store.SetBool("ShowFormatBar", value); } }
        public bool DetectUrls { get { return _store.GetBool("DetectUrls", true); } set { _store.SetBool("DetectUrls", value); } }
        public bool SpellAsYouType { get { return _store.GetBool("SpellAsYouType", true); } set { _store.SetBool("SpellAsYouType", value); } }
        public bool SpellIgnoreUppercase { get { return _store.GetBool("SpellIgnoreUppercase", true); } set { _store.SetBool("SpellIgnoreUppercase", value); } }
        public bool SpellIgnoreDigits { get { return _store.GetBool("SpellIgnoreDigits", true); } set { _store.SetBool("SpellIgnoreDigits", value); } }
        public string SpellLanguage { get { return _store.Get("SpellLanguage", "de-DE"); } set { _store.Set("SpellLanguage", value); } }
        public int Zoom { get { return _store.GetInt("Zoom", 100); } set { _store.SetInt("Zoom", value); } }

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
