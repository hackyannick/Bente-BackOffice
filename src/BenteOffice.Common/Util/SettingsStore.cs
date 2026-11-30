using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace BenteOffice.Common
{
    /// <summary>
    /// Einfacher Schlüssel/Wert-Speicher als XML-Datei unter %APPDATA%\BenteOffice.
    /// Geheimnisse (Kennwörter) werden mit der Windows-DPAPI für den aktuellen Benutzer verschlüsselt.
    /// </summary>
    public class SettingsStore
    {
        private readonly string _file;
        private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public SettingsStore(string name)
        {
            _file = Path.Combine(AppPaths.DataDirectory, name + ".xml");
            Load();
        }

        public string FilePath { get { return _file; } }

        private void Load()
        {
            _values.Clear();
            try
            {
                if (!File.Exists(_file)) return;
                var doc = XDocument.Load(_file);
                foreach (var e in doc.Root.Elements("value"))
                {
                    var key = (string)e.Attribute("key");
                    if (key != null) _values[key] = e.Value;
                }
            }
            catch
            {
                // beschädigte Datei ignorieren
            }
        }

        public void Save()
        {
            var root = new XElement("settings");
            foreach (var kv in _values)
                root.Add(new XElement("value", new XAttribute("key", kv.Key), kv.Value));
            var tmp = _file + ".tmp";
            new XDocument(root).Save(tmp);
            if (File.Exists(_file)) File.Delete(_file);
            File.Move(tmp, _file);
        }

        public string Get(string key, string def = null)
        {
            string v;
            return _values.TryGetValue(key, out v) ? v : def;
        }

        public void Set(string key, string value)
        {
            if (value == null) _values.Remove(key);
            else _values[key] = value;
        }

        public bool GetBool(string key, bool def = false)
        {
            var v = Get(key);
            bool b;
            return v != null && bool.TryParse(v, out b) ? b : def;
        }

        public void SetBool(string key, bool value) { Set(key, value.ToString()); }

        public int GetInt(string key, int def = 0)
        {
            var v = Get(key);
            int i;
            return v != null && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out i) ? i : def;
        }

        public void SetInt(string key, int value) { Set(key, value.ToString(CultureInfo.InvariantCulture)); }

        public string GetSecret(string key)
        {
            var v = Get(key);
            if (string.IsNullOrEmpty(v)) return null;
            try
            {
                var data = ProtectedData.Unprotect(Convert.FromBase64String(v), Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(data);
            }
            catch
            {
                return null;
            }
        }

        public void SetSecret(string key, string secret)
        {
            if (string.IsNullOrEmpty(secret)) { Set(key, null); return; }
            var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), Entropy, DataProtectionScope.CurrentUser);
            Set(key, Convert.ToBase64String(data));
        }

        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("BenteOffice.Settings.v1");

        public IList<string> GetList(string key)
        {
            var v = Get(key);
            if (string.IsNullOrEmpty(v)) return new List<string>();
            return new List<string>(v.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
        }

        public void SetList(string key, IEnumerable<string> values)
        {
            Set(key, string.Join("\n", values));
        }
    }

    /// <summary>Liste zuletzt verwendeter Dateien (Datei-Menü).</summary>
    public class RecentFiles
    {
        private readonly SettingsStore _store;
        private readonly string _key;
        public int Max { get; set; }

        public RecentFiles(SettingsStore store, string key = "RecentFiles")
        {
            _store = store; _key = key; Max = 4;
        }

        public IList<string> Items { get { return _store.GetList(_key); } }

        public void Add(string path)
        {
            var list = _store.GetList(_key);
            list.Remove(path);
            list.Insert(0, path);
            while (list.Count > Max) list.RemoveAt(list.Count - 1);
            _store.SetList(_key, list);
            try { _store.Save(); } catch { }
        }
    }
}
