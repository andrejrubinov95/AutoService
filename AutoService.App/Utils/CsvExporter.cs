using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using AutoService.App.Extensions;

namespace AutoService.App.Utils
{
    public static class CsvExporter
    {
        /// <summary>
        /// Экспорт видимых колонок/строк DataGridView в CSV с разделителем ';'.
        /// Учитывает FormattedValue, экранирует кавычки, пишет UTF-8 с BOM.
        /// </summary>
        public static void Export(DataGridView grid, string defaultName, IWin32Window? owner = null)
        {
            if (grid == null) throw new ArgumentNullException(nameof(grid));

            // Если вызвали не с UI-потока, вернёмся на него
            if (grid.InvokeRequired)
            {
                grid.Invoke(new Action(() => Export(grid, defaultName, owner)));
                return;
            }

            owner ??= grid.FindForm(); // лучше указать владельца окна

            using var sfd = new SaveFileDialog
            {
                FileName = string.IsNullOrWhiteSpace(defaultName) ? "export.csv" : defaultName,
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                OverwritePrompt = true,
                AddExtension = true,
                DefaultExt = "csv"
            };

            if (sfd.ShowDialog(owner) != DialogResult.OK) return;

            var cols = grid.GetVisibleColumns().ToList();
            var rows = grid.GetVisibleRows().ToList();

            var sep = ';';
            // UTF-8 BOM — чтобы Excel корректно открыл русские буквы
            using var sw = new StreamWriter(sfd.FileName, false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            // Заголовок
            sw.WriteLine(string.Join(sep, cols.Select(c => Escape(c.HeaderText ?? string.Empty, sep))));

            // Данные
            foreach (var row in rows)
            {
                var line = cols.Select(c =>
                {
                    var cell = row.Cells[c.Index];
                    var text = cell?.FormattedValue?.ToString() ?? string.Empty;
                    return Escape(text, sep);
                });
                sw.WriteLine(string.Join(sep, line));
            }
        }

        private static string Escape(string value, char sep)
        {
            if (value == null) return "";
            var mustQuote = value.Contains(sep) || value.Contains('"') || value.Contains('\n') || value.Contains('\r');
            var v = value.Replace("\"", "\"\"");
            return mustQuote ? $"\"{v}\"" : v;
        }
    }
}
