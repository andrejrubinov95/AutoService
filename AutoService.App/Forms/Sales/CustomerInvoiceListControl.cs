using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

using AutoService.App.Utils;          // CsvExporter
using AutoService.App.Controls;      // PrimaryButton
namespace AutoService.App.Forms.Sales
{
    public sealed class CustomerInvoiceListControl : UserControl
    {
        private readonly SessionContext _session;

        private bool CanEdit => AccessGuard.IsAllowed(_session.Roles, new[] { "role_ar", "role_admin" });

        // ---- UI ----
        private readonly Panel _top = new() { Dock = DockStyle.Top, Height = 56, Padding = new Padding(8) };
        private readonly DateTimePicker _dtFrom = new() { Format = DateTimePickerFormat.Short, Width = 110 };
        private readonly DateTimePicker _dtTo = new() { Format = DateTimePickerFormat.Short, Width = 110 };
        private readonly ComboBox _cbStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
        private readonly TextBox _tbCustomer = new() { PlaceholderText = "Клиент…", Width = 240 };
        private readonly Button _btnRefresh = new PrimaryButton { Text = "Обновить", Width = 100 };
        private readonly Button _btnExport = new PrimaryButton { Text = "Экспорт CSV", Width = 120 };

        private readonly Button _btnCreate = new PrimaryButton { Text = "Создать (из наряда…)", Width = 180 };
        private readonly Button _btnOpen = new PrimaryButton { Text = "Открыть", Width = 100 };
        private readonly Button _btnDelete = new DangerButton { Text = "Удалить", Width = 100 };
        private readonly Button _btnPay = new PrimaryButton { Text = "Оплата…", Width = 110 };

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

        public CustomerInvoiceListControl(SessionContext session)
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
            row.Controls.Add(_tbCustomer);
            row.Controls.Add(_btnRefresh);
            row.Controls.Add(_btnExport);

            row.Controls.Add(_btnCreate);
            row.Controls.Add(_btnOpen);
            row.Controls.Add(_btnDelete);
            row.Controls.Add(_btnPay);
            _top.Controls.Add(row);

            _cbStatus.Items.AddRange(new object[] { "— любой —", "Draft", "Issued", "Paid", "Closed" });
            _cbStatus.SelectedIndex = 0;

            _grid.DataSource = _bs;
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "InvoiceNumber", HeaderText = "Счёт", Width = 140 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "InvoiceDate", HeaderText = "Дата", Width = 100, DefaultCellStyle = new DataGridViewCellStyle { Format = "d" } });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Status", HeaderText = "Статус", Width = 110 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "CustomerName", HeaderText = "Клиент", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "WONumber", HeaderText = "Наряд", Width = 120 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "TotalAmount", HeaderText = "Сумма", Width = 120, DefaultCellStyle = new DataGridViewCellStyle { Format = "N2", Alignment = DataGridViewContentAlignment.MiddleRight } });

            ApplyRights();
        }

        private void ApplyRights()
        {
            _btnCreate.Enabled = CanEdit;
            _btnDelete.Enabled = CanEdit;
            _btnPay.Enabled = CanEdit;

            if (!CanEdit)
            {
                var tip = new ToolTip();
                tip.SetToolTip(_btnCreate, "Недостаточно прав (role_ar / role_admin)");
                tip.SetToolTip(_btnDelete, "Недостаточно прав (role_ar / role_admin)");
                tip.SetToolTip(_btnPay, "Недостаточно прав (role_ar / role_admin)");
            }
        }

        private void WireEvents()
        {
            _btnRefresh.Click += async (_, __) => await LoadAsync();
            _btnExport.Click += (_, __) => CsvExporter.Export(_grid, "customer_invoices.csv", FindForm());

            _dtFrom.ValueChanged += async (_, __) => await LoadAsync();
            _dtTo.ValueChanged += async (_, __) => await LoadAsync();
            _cbStatus.SelectedIndexChanged += async (_, __) => await LoadAsync();
            _tbCustomer.TextChanged += async (_, __) => await LoadAsync();

            _btnCreate.Click += (_, __) => CreateFromWorkOrder();
            _btnOpen.Click += (_, __) => OpenSelected();
            _grid.CellDoubleClick += (_, __) => OpenSelected();
            _grid.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.Handled = true; OpenSelected(); } };

            _btnDelete.Click += async (_, __) => await DeleteSelectedAsync();
            _btnPay.Click += (_, __) => OpenCustomerPayment();
        }

        private async Task InitAsync()
        {
            var today = DateTime.Today;
            _dtTo.Value = today;
            _dtFrom.Value = today.AddMonths(-1);
            await LoadAsync();
        }

        private Row? Current => _bs.Current as Row;

        private async Task LoadAsync()
        {
            var from = _dtFrom.Value.Date;
            var to = _dtTo.Value.Date.AddDays(1).AddTicks(-1);
            string? status = _cbStatus.SelectedIndex <= 0 ? null : _cbStatus.SelectedItem?.ToString();
            string? customer = string.IsNullOrWhiteSpace(_tbCustomer.Text) ? null : _tbCustomer.Text.Trim();

            const string sql = @"
SELECT
  ci.""CustomerInvoiceID"" as ""CustomerInvoiceId"",
  ci.""InvoiceNumber""     as ""InvoiceNumber"",
  ci.""InvoiceDate""       as ""InvoiceDate"",
  ci.""Status""            as ""Status"",
  ci.""WOID""              as ""WOId"",
  w.""WONumber""           as ""WONumber"",
  c.""Name""               as ""CustomerName"",
  COALESCE(ci.""TotalAmount"",0)::numeric(18,2) as ""TotalAmount""
FROM doc.""CustomerInvoice"" ci
LEFT JOIN doc.""WorkOrder"" w ON w.""WOID"" = ci.""WOID""
LEFT JOIN ref.""Customer"" c  ON c.""CustomerID"" = ci.""CustomerID""
WHERE ci.""InvoiceDate"" >= @from AND ci.""InvoiceDate"" <= @to
  AND (@status IS NULL OR ci.""Status"" = @status)
  AND (@customer IS NULL OR c.""Name"" ILIKE '%'||@customer||'%')
ORDER BY ci.""InvoiceDate"" DESC, ci.""InvoiceNumber"" DESC;";

            var rows = await _session.Sql.QueryAsync<Row>(sql, new { from, to, status, customer });
            _bs.DataSource = rows.ToList();
        }

        private void CreateFromWorkOrder()
        {
            if (!CanEdit) return;

            var t = Type.GetType("AutoService.App.Forms.WorkOrders.WoInvoiceWizard, AutoService.App");
            if (t == null)
            {
                MessageBox.Show("Мастер выставления счёта (WoInvoiceWizard) ещё не реализован.", "Счета",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using var dlg = (Form)Activator.CreateInstance(t, _session)!;
            dlg.ShowDialog(FindForm());
            _ = LoadAsync();
        }

        private void OpenSelected()
        {
            if (Current is not Row r) return;
            using var frm = new CustomerInvoiceForm(_session, r.CustomerInvoiceId);
            frm.ShowDialog(FindForm());
            _ = LoadAsync();
        }

        private async Task DeleteSelectedAsync()
        {
            if (!CanEdit) return;
            if (Current is not Row r) return;

            if (!string.Equals(r.Status, "Draft", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show("Удалять можно только счета в статусе Draft.", "Счета",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (MessageBox.Show($"Удалить счёт {r.InvoiceNumber}?", "Счета",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            const string del = @"DELETE FROM doc.""CustomerInvoice"" WHERE ""CustomerInvoiceID""=@id;";
            await _session.Sql.ExecuteAsync(del, new { id = r.CustomerInvoiceId });
            await LoadAsync();
        }

        private void OpenCustomerPayment()
        {
            if (!CanEdit) return;
            if (Current is not Row r) return;

            var t = Type.GetType("AutoService.App.Forms.Sales.CustomerPaymentForm, AutoService.App");
            if (t == null)
            {
                MessageBox.Show("Форма оплаты клиента (CustomerPaymentForm) ещё не реализована.", "Счета",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using var dlg = (Form)Activator.CreateInstance(t, _session, r.CustomerInvoiceId)!;
            dlg.ShowDialog(FindForm());
            _ = LoadAsync();
        }

        // DTO
        private sealed class Row
        {
            public Guid CustomerInvoiceId { get; set; }
            public string InvoiceNumber { get; set; } = "";
            public DateTime InvoiceDate { get; set; }
            public string Status { get; set; } = "";
            public Guid? WOId { get; set; }
            public string WONumber { get; set; } = "";
            public string CustomerName { get; set; } = "";
            public decimal TotalAmount { get; set; }
        }
    }
}
