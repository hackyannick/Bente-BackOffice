using System;
using System.IO;

namespace BenteOffice.Common
{
    public static class AppPaths
    {
        /// <summary>%APPDATA%\BenteOffice – wird bei Bedarf angelegt.</summary>
        public static string DataDirectory
        {
            get
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BenteOffice");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string TempDirectory
        {
            get
            {
                var dir = Path.Combine(Path.GetTempPath(), "BenteOffice");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }
    }
}
