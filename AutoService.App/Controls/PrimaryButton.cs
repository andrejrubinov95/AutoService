using System;
using System.Drawing;
using System.Windows.Forms;

namespace AutoService.App.Controls
{
    public class PrimaryButton : Button
    {
        public PrimaryButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;

            Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold);
            Padding = new Padding(12, 6, 12, 6);
            MinimumSize = new Size(96, 36);
            Cursor = Cursors.Hand;

            // Material-ish синий
            BackColor = Color.FromArgb(33, 150, 243);
            ForeColor = Color.White;

            // Hover/press
            MouseEnter += (_, __) => BackColor = Color.FromArgb(30, 136, 229);
            MouseLeave += (_, __) => BackColor = Color.FromArgb(33, 150, 243);
            MouseDown  += (_, __) => BackColor = Color.FromArgb(25, 118, 210);
            MouseUp    += (_, __) => BackColor = Color.FromArgb(30, 136, 229);
        }
    }
}
