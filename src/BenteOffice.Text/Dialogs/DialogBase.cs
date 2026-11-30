using System.Drawing;
using System.Windows.Forms;
using BenteOffice.Common.Controls;

namespace BenteOffice.Text.Dialogs
{
    /// <summary>Basis für einfache Dialoge mit OK/Abbrechen.</summary>
    public class DialogBase : OfficeForm
    {
        protected readonly Button OkButton;
        protected readonly Button CancelButtonControl;

        public DialogBase(string title, int width, int height, bool withCancel = true)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(width, height);

            OkButton = new Button { Text = "OK", DialogResult = DialogResult.OK, Size = new Size(75, 23), Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            CancelButtonControl = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, Size = new Size(75, 23), Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            if (withCancel)
            {
                OkButton.Location = new Point(width - 166, height - 33);
                CancelButtonControl.Location = new Point(width - 85, height - 33);
                Controls.Add(CancelButtonControl);
                CancelButton = CancelButtonControl;
            }
            else
            {
                OkButton.Text = "Schließen";
                OkButton.Location = new Point(width - 85, height - 33);
                CancelButton = OkButton;
            }
            Controls.Add(OkButton);
            AcceptButton = OkButton;
        }

        protected Label AddLabel(string text, int x, int y, int w = 0)
        {
            var l = new Label { Text = text, Location = new Point(x, y + 3), AutoSize = w == 0 };
            if (w > 0) l.Size = new Size(w, 18);
            Controls.Add(l);
            return l;
        }

        protected GroupBox AddGroup(string text, int x, int y, int w, int h)
        {
            var g = new GroupBox { Text = text, Location = new Point(x, y), Size = new Size(w, h) };
            Controls.Add(g);
            return g;
        }

        protected static NumericUpDown Num(decimal min, decimal max, decimal value, int decimals, decimal inc)
        {
            var n = new NumericUpDown { Minimum = min, Maximum = max, DecimalPlaces = decimals, Increment = inc, Width = 70 };
            n.Value = System.Math.Max(min, System.Math.Min(max, value));
            return n;
        }
    }
}
