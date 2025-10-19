using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace AutoService.App.Extensions
{
    public static class DataGridViewExtensions
    {
        /// <summary>Видимые колонки в порядке DisplayIndex.</summary>
        public static IEnumerable<DataGridViewColumn> GetVisibleColumns(this DataGridView grid) =>
            grid.Columns
                .Cast<DataGridViewColumn>()
                .Where(c => c.Visible)
                .OrderBy(c => c.DisplayIndex);

        /// <summary>Видимые строки (без строки "новой записи").</summary>
        public static IEnumerable<DataGridViewRow> GetVisibleRows(this DataGridView grid) =>
            grid.Rows
                .Cast<DataGridViewRow>()
                .Where(r => !r.IsNewRow && r.Visible);
    }
}
