using System;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace BenteOffice.Common
{
    public static class Ui
    {
        public static void Error(IWin32Window owner, string message, Exception ex = null)
        {
            Controls.SplashScreen.Close();
            var text = message;
            if (ex != null)
            {
                var inner = ex;
                while (inner is AggregateException && inner.InnerException != null) inner = inner.InnerException;
                text += Environment.NewLine + Environment.NewLine + inner.Message;
                if (inner.InnerException != null) text += Environment.NewLine + inner.InnerException.Message;
            }
            MessageBox.Show(owner, text, Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        public static void Info(IWin32Window owner, string message)
        {
            Controls.SplashScreen.Close();
            MessageBox.Show(owner, message, Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        public static bool Confirm(IWin32Window owner, string message)
        {
            Controls.SplashScreen.Close();
            return MessageBox.Show(owner, message, Application.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }

        public static DialogResult YesNoCancel(IWin32Window owner, string message)
        {
            Controls.SplashScreen.Close();
            return MessageBox.Show(owner, message, Application.ProductName, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
        }

        /// <summary>Führt eine (blockierende) Operation im Hintergrund aus und zeigt eine Sanduhr.</summary>
        public static async Task<T> RunAsync<T>(Control owner, Func<T> work)
        {
            var old = owner.Cursor;
            owner.Cursor = Cursors.AppStarting;
            try { return await Task.Run(work); }
            finally { owner.Cursor = old; }
        }

        public static async Task RunAsync(Control owner, Action work)
        {
            var old = owner.Cursor;
            owner.Cursor = Cursors.AppStarting;
            try { await Task.Run(work); }
            finally { owner.Cursor = old; }
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return Math.Ceiling(bytes / 1024.0) + " KB";
            return (bytes / 1024.0 / 1024.0).ToString("0.0") + " MB";
        }
    }
}
