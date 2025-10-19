using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

using AutoService.App.Utils;

namespace AutoService.App.Forms.Purchase
{
    public sealed class PoListControl : UserControl
    {
        private readonly SessionContext _session;

        private bool CanEdit => AccessGuard.IsAllowed(_session.Roles, new[] { "role_ap", "role_admin" });

        // ---- UI ----
        private readonly Panel _top = new() { Dock = DockStyle.Top, Height = 56, Padding = new Padding(8) };
        private readonly DateTimePicker _dtFrom = new() { Format = DateTimePickerFormat.Short, Width = 110 };
        private readonly DateTimePicker _dtTo = new() { Format = DateTimePickerFormat.Short, Width = 110 };
        private readonly ComboBox _cbStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
        private readonly TextBox _tbSupplier = new() { PlaceholderText = "Поставщик…", Width = 220 };
        private readonly Button _btnRefresh = new() { Text = "Обновить", Width = 100 };
        private readonly Button _btnExport = new() { Text = "Экспорт CSV", Width = 120 };

        private readonly Button _btnAdd = new() { Text = "Создать", Width = 100 };
        private readonly Button _btnOpen = new() { Text = "Открыть", Width = 100 };
        private readonly Button _btnDelete = new() { Text = "Удалить", Width = 100 };
        private readonly Button _btnReceive = new() { Text = "Поступление…", Width = 130 }; // SupplierInvoiceForm
        private readonly Button _btnPay = new() { Text = "Оплата…", Width = 100 };      // SupplierPaymentForm

        private readonly DataGridView _grid = new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            AutoGenerateColumns = false
        };
        private readonly BindingSource _bs = new();

        public PoListControl(SessionContext session)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            Dock = DockStyle.Fill;

            BuildUi();
            WireEvents();

            _ = InitAsync();
        }

        private void BuildUi()
        {
            Controls.Add(_grid);
            Controls.Add(_top);

            var row = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            row.Controls.Add(new Label { Text = "С:", AutoSize = true, Margin = new Padding(0, 10, 6, 0) });
            row.Controls.Add(_dtFrom);
            row.Controls.Add(new Label { Text = "по:", AutoSize = true, Margin = new Padding(8, 10, 6, 0) });
            row.Controls.Add(_dtTo);
            row.Controls.Add(new Label { Text = "Статус:", AutoSize = true, Margin = new Padding(12, 10, 6, 0) });
            row.Controls.Add(_cbStatus);
            row.Controls.Add(_tbSupplier);
            row.Controls.Add(_btnRefresh);
            row.Controls.Add(_btnExport);

            row.Controls.Add(_btnAdd);
            row.Controls.Add(_btnOpen);
            row.Controls.Add(_btnDelete);
            row.Controls.Add(_btnReceive);
            row.Controls.Add(_btnPay);
            _top.Controls.Add(row);

            _cbStatus.Items.AddRange(new object[] { "— любой —", "Draft", "Ordered", "Received", "Closed" });
            _cbStatus.SelectedIndex = 0;

            _grid.DataSource = _bs;
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "PONumber", HeaderText = "Заказ", Width = 120 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "PODate", HeaderText = "Дата", Width = 100, DefaultCellStyle = new DataGridViewCellStyle { Format = "d" } });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Status", HeaderText = "Статус", Width = 110 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "SupplierName", HeaderText = "Поставщик", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "TotalAmount", HeaderText = "Сумма", Width = 110, DefaultCellStyle = new DataGridViewCellStyle { Format = "N2", Alignment = DataGridViewContentAlignment.MiddleRight } });

            ApplyRights();
        }

        private void ApplyRights()
        {
            _btnAdd.Enabled = CanEdit;
            _btnDelete.Enabled = CanEdit;
            _btnReceive.Enabled = CanEdit;
            _btnPay.Enabled = CanEdit;

            if (!CanEdit)
            {
                var tip = new ToolTip();
                tip.SetToolTip(_btnAdd, "Недостаточно прав (role_ap / role_admin)");
                tip.SetToolTip(_btnDelete, "Недостаточно прав (role_ap / role_admin)");
                tip.SetToolTip(_btnReceive, "Недостаточно прав (role_ap / role_admin)");
                tip.SetToolTip(_btnPay, "Недостаточно прав (role_ap / role_admin)");
            }
        }

        private void WireEvents()
        {
            _btnRefresh.Click += async (_, __) => await LoadAsync();
            _btnExport.Click += (_, __) => CsvExporter.Export(_grid, "purchase_orders.csv", FindForm());

            _dtFrom.ValueChanged += async (_, __) => await LoadAsync();
            _dtTo.ValueChanged += async (_, __) => await LoadAsync();
            _cbStatus.SelectedIndexChanged += async (_, __) => await LoadAsync();
            _tbSupplier.TextChanged += async (_, __) => await LoadAsync();

            _btnAdd.Click += (_, __) => CreateNew();
            _btnOpen.Click += (_, __) => OpenSelected();
            _grid.CellDoubleClick += (_, __) => OpenSelected();
            _grid.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.Handled = true; OpenSelected(); } };

            _btnDelete.Click += async (_, __) => await DeleteSelectedAsync();
            _btnReceive.Click += (_, __) => OpenSupplierInvoice();
            _btnPay.Click += (_, __) => OpenSupplierPayment();
        }

        private async Task InitAsync()
        {
            var today = DateTime.Today;
            _dtTo.Value = today;
            _dtFrom.Value = today.AddMonths(-1);
            await LoadAsync();
        }

        private PoRow? Current => _bs.Current as PoRow;

        private async Task LoadAsync()
        {
            var from = _dtFrom.Value.Date;
            var to = _dtTo.Value.Date.AddDays(1).AddTicks(-1);
            string? status = _cbStatus.SelectedIndex <= 0 ? null : _cbStatus.SelectedItem?.ToString();
            string? supplier = string.IsNullOrWhiteSpace(_tbSupplier.Text) ? null : _tbSupplier.Text.Trim();

            const string sql = @"
SELECT
  p.""POID""         as ""POId"",
  p.""PONumber""     as ""PONumber"",
  p.""PODate""       as ""PODate"",
  p.""Status""       as ""Status"",
  p.""SupplierID""   as ""SupplierId"",
  s.""Name""         as ""SupplierName"",
  COALESCE(p.""TotalAmount"", 0)::numeric(18,2) as ""TotalAmount""
FROM doc.""PurchaseOrder"" p
JOIN ref.""Supplier"" s ON s.""SupplierID"" = p.""SupplierID""
WHERE p.""PODate"" >= @from AND p.""PODate"" <= @to
  AND (@status IS NULL OR p.""Status"" = @status)
  AND (@supplier IS NULL OR s.""Name"" ILIKE '%'||@supplier||'%')
ORDER BY p.""PODate"" DESC, p.""PONumber"" DESC;";

            var rows = await _session.Sql.QueryAsync<PoRow>(sql, new { from, to, status, supplier });
            _bs.DataSource = rows.ToList();
        }

        private void CreateNew()
        {
            if (!CanEdit) return;
            using var frm = new PoEditorForm(_session, poId: null);
            frm.ShowDialog(FindForm());
            _ = LoadAsync();
        }

        private void OpenSelected()
        {
            if (Current is not PoRow row) return;
            using var frm = new PoEditorForm(_session, row.POId);
            frm.ShowDialog(FindForm());
            _ = LoadAsync();
        }

        private async Task DeleteSelectedAsync()
        {
            if (!CanEdit) return;
            if (Current is not PoRow row) return;

            if (!string.Equals(row.Status, "Draft", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show("Удалять можно только заказы в статусе Draft.", "Закупки",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (MessageBox.Show($"Удалить заказ {row.PONumber}?", "Закупки",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            const string sql = @"DELETE FROM doc.""POItem"" WHERE ""POID""=@id; DELETE FROM doc.""PurchaseOrder"" WHERE ""POID""=@id;";
            await _session.Sql.ExecuteAsync(sql, new { id = row.POId });
            await LoadAsync();
        }

        private void OpenSupplierInvoice()
        {
            if (!CanEdit) return;
            if (Current is not PoRow row) return;

            using var dlg = new SupplierInvoiceForm(_session, row.POId);
            dlg.ShowDialog(FindForm());
            _ = LoadAsync();
        }

        private void OpenSupplierPayment()
        {
            if (!CanEdit) return;
            if (Current is not PoRow row) return;

            using var dlg = new SupplierPaymentForm(_session, row.SupplierId);
            dlg.ShowDialog(FindForm());
            _ = LoadAsync();
        }

        private sealed class PoRow
        {
            public Guid POId { get; set; }
            public string PONumber { get; set; } = "";
            public DateTime PODate { get; set; }
            public string Status { get; set; } = "";
            public Guid SupplierId { get; set; }
            public string SupplierName { get; set; } = "";
            public decimal TotalAmount { get; set; }
        }
    }
}
