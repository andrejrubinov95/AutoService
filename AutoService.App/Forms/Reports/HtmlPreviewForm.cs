using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AutoService.App.Reports
{
    /// Простое окно предпросмотра HTML (на базе WebBrowser).
    public sealed class HtmlPreviewForm : Form
    {
        private readonly WebBrowser _browser;

        public HtmlPreviewForm(string title, string html)
        {
            Text = string.IsNullOrWhiteSpace(title) ? "Отчёт" : title;
            StartPosition = FormStartPosition.CenterParent;
            Width = 1000;
            Height = 700;

            var bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
            var btnPrint = new ToolStripButton("Печать");
            var btnSave = new ToolStripButton("Сохранить HTML…");
            bar.Items.Add(btnPrint);
            bar.Items.Add(btnSave);
            Controls.Add(bar);

            _browser = new WebBrowser
            {
                Dock = DockStyle.Fill,
                AllowWebBrowserDrop = false,
                ScriptErrorsSuppressed = true
            };
            Controls.Add(_browser);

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

        /// Показ формы **гарантированно в UI-потоке**.
        public static Task ShowAsync(IWin32Window owner, string title, string html)
        {
            if (owner is Control ctrl && ctrl.InvokeRequired)
            {
                var tcs = new TaskCompletionSource<object?>();
                ctrl.BeginInvoke(new MethodInvoker(() =>
                {
                    try
                    {
                        using var f = new HtmlPreviewForm(title, html);
                        f.ShowDialog(ctrl);
                        tcs.SetResult(null);
                    }
                    catch (Exception ex) { tcs.SetException(ex); }
                }));
                return tcs.Task;
            }

            using var form = new HtmlPreviewForm(title, html);
            form.ShowDialog(owner);
            return Task.CompletedTask;
        }
    }
}
