using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AutoService.App.Reports
{
    /// Простое окно предпросмотра HTML (WebBrowser без сторонних зависимостей).
    public sealed class HtmlPreviewForm : Form
    {
        private readonly WebBrowser _browser = new() { Dock = DockStyle.Fill };

        public HtmlPreviewForm(string title, string html)
        {
            Text = string.IsNullOrWhiteSpace(title) ? "Отчёт" : title;
            StartPosition = FormStartPosition.CenterParent;
            Width = 900;
            Height = 700;

            var bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
            var btnPrint = new ToolStripButton("Печать");
            var btnSave = new ToolStripButton("Сохранить HTML…");
            bar.Items.Add(btnPrint);
            bar.Items.Add(btnSave);

            Controls.Add(_browser);
            Controls.Add(bar);

            _browser.DocumentText = string.IsNullOrWhiteSpace(html)
                ? "<html><body><i>Нет данных</i></body></html>"
                : html;

            btnPrint.Click += (_, __) => _browser.Print();

            btnSave.Click += (_, __) =>
            {
                using var sfd = new SaveFileDialog
                {
                    Filter = "HTML (*.html)|*.html",
                    FileName = MakeSafeFileName(Text) + ".html"
                };
                if (sfd.ShowDialog(this) == DialogResult.OK)
                    File.WriteAllText(sfd.FileName, html ?? "");
            };
        }

        private static string MakeSafeFileName(string s)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return string.IsNullOrWhiteSpace(s) ? "report" : s;
        }

        public static Task ShowAsync(IWin32Window owner, string title, string html)
        {
            using var f = new HtmlPreviewForm(title, html);
            f.ShowDialog(owner);
            return Task.CompletedTask;
        }
    }
}
