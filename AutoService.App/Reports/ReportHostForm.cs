using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using MaterialSkin.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using AutoService.App.Utils; // если используете ThemeManager.Attach

namespace AutoService.App.Reports
{
    public sealed class ReportHostForm : MaterialForm
    {
        private readonly string _title;
        private readonly string _html;

        private readonly Panel _top = new() { Dock = DockStyle.Top, Height = 52, Padding = new Padding(8) };
        private readonly MaterialButton _btnPrint = new() { Text = "Печать", Width = 110, Dock = DockStyle.Right, Margin = new Padding(8) };
        private readonly MaterialButton _btnPdf   = new() { Text = "PDF", Width = 110, Dock = DockStyle.Right, Margin = new Padding(8) };
        private readonly MaterialButton _btnSave  = new() { Text = "Сохранить HTML", Width = 150, Dock = DockStyle.Right, Margin = new Padding(8) };
        private readonly MaterialButton _btnCopy  = new() { Text = "Копировать HTML", Width = 160, Dock = DockStyle.Right, Margin = new Padding(8) };

        private readonly WebView2 _web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.White };

        public ReportHostForm(string title, string html)
        {
            _title = title;
            _html = html;

            Text = title;
            MinimumSize = new Size(900, 650);
            StartPosition = FormStartPosition.CenterParent;

            ThemeManager.Attach(this);

            BuildUi();
            WireEvents();

            Shown += async (_, __) => await InitAsync();
        }

        private void BuildUi()
        {
            _top.Controls.Add(_btnPrint);
            _top.Controls.Add(_btnPdf);
            _top.Controls.Add(_btnSave);
            _top.Controls.Add(_btnCopy);

            Controls.Add(_web);
            Controls.Add(_top);
        }

        private void WireEvents()
        {
            _btnCopy.Click += (_, __) =>
            {
                Clipboard.SetText(_html ?? "");
                MaterialMessageBox.Show("HTML скопирован в буфер.", "Отчёт");
            };

            _btnSave.Click += (_, __) =>
            {
                using var sfd = new SaveFileDialog
                {
                    Filter = "HTML (*.html)|*.html",
                    FileName = MakeSafeFileName(_title) + ".html"
                };
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    File.WriteAllText(sfd.FileName, _html ?? "");
                    MaterialMessageBox.Show("HTML сохранён.", "Отчёт");
                }
            };

            _btnPrint.Click += async (_, __) =>
            {
                try
                {
                    if (_web.CoreWebView2 is null)
                    {
                        MaterialMessageBox.Show("WebView2 не инициализирован.", "Печать", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    // Встроенный диалог печати
                    _web.CoreWebView2.ShowPrintUI(CoreWebView2PrintDialogKind.Browser);
                }
                catch (Exception ex)
                {
                    MaterialMessageBox.Show("Не удалось открыть печать:\n" + ex.Message, "Печать", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };

            _btnPdf.Click += async (_, __) =>
            {
                try
                {
                    if (_web.CoreWebView2 is null)
                    {
                        MaterialMessageBox.Show("WebView2 не инициализирован.", "PDF", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    using var sfd = new SaveFileDialog
                    {
                        Filter = "PDF (*.pdf)|*.pdf",
                        FileName = MakeSafeFileName(_title) + ".pdf"
                    };
                    if (sfd.ShowDialog(this) != DialogResult.OK) return;

                    await _web.CoreWebView2.PrintToPdfAsync(sfd.FileName);
                    MaterialMessageBox.Show("PDF сохранён.", "Отчёт");
                }
                catch (Exception ex)
                {
                    MaterialMessageBox.Show("Не удалось сохранить PDF:\n" + ex.Message, "PDF", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
        }

        private static string MakeSafeFileName(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return name.Trim();
        }

        private async Task InitAsync()
        {
            try
            {
                // Инициализация WebView2
                await _web.EnsureCoreWebView2Async();
                _web.CoreWebView2.NavigateToString(_html ?? "<html><body>Empty</body></html>");
            }
            catch (Exception ex)
            {
                MaterialMessageBox.Show("Не удалось инициализировать просмотр отчёта:\n" + ex.Message,
                    "Отчёт", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public static async Task ShowAsync(IWin32Window owner, string title, string html)
        {
            using var f = new ReportHostForm(title, html);
            f.Show(owner); // не блокируем UI — окно самостоятельное
            // Если нужно модально: f.ShowDialog(owner);
            await Task.CompletedTask;
        }
    }
}
