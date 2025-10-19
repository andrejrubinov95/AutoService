using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace AutoService.App.Controls
{
    public class FormHeader : Panel
    {
        private readonly Label _title = new()  { AutoSize = true };
        private readonly Label _subtitle = new(){ AutoSize = true };

        public FormHeader()
        {
            DoubleBuffered = true;
            Dock = DockStyle.Top;
            Height = 72;
            Padding = new Padding(16, 12, 16, 12);
            BackColor = Color.White;

            _title.Font = new Font("Segoe UI Semibold", 16f, FontStyle.Bold);
            _title.ForeColor = Color.Black;

            _subtitle.Font = new Font("Segoe UI", 10f, FontStyle.Regular);
            _subtitle.ForeColor = Color.DimGray;
            _subtitle.Margin = new Padding(0, 6, 0, 0);

            Controls.Add(_title);
            Controls.Add(_subtitle);

            Layout += (_, __) => DoLayout();
        }

        private void DoLayout()
        {
            _title.Location = new Point(Padding.Left, Padding.Top);
            _subtitle.Location = new Point(Padding.Left, Padding.Top + _title.Height + 2);
        }

        [Browsable(true), Category("Appearance")]
        public string TitleText
        {
            get => _title.Text;
            set { _title.Text = value ?? string.Empty; Invalidate(); }
        }

        [Browsable(true), Category("Appearance")]
        public string SubtitleText
        {
            get => _subtitle.Text;
            set { _subtitle.Text = value ?? string.Empty; _subtitle.Visible = !string.IsNullOrWhiteSpace(value); Invalidate(); }
        }
    }
}
