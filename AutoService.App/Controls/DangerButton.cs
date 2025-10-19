using System.Drawing;
using System.Windows.Forms;

namespace AutoService.App.Controls
{
    public class DangerButton : PrimaryButton
    {
        public DangerButton()
        {
            // Material красный
            BackColor = Color.FromArgb(244, 67, 54);
            ForeColor = Color.White;

            MouseEnter += (_, __) => BackColor = Color.FromArgb(229, 57, 53);
            MouseLeave += (_, __) => BackColor = Color.FromArgb(244, 67, 54);
            MouseDown  += (_, __) => BackColor = Color.FromArgb(211, 47, 47);
            MouseUp    += (_, __) => BackColor = Color.FromArgb(229, 57, 53);
        }
    }
}
