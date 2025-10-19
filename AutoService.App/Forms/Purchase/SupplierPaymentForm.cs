using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MaterialSkin.Controls;

using AutoService.App.Utils;
namespace AutoService.App.Forms.Purchase
{
    public sealed class SupplierPaymentForm : MaterialForm
    {
        private readonly SessionContext _session;
        private readonly bool _canEdit;
        private readonly Guid? _preselectedSupplierId; // можно вызывать с PO, но платеж привязан к поставщику

        // ---- UI ----
        private readonly TableLayoutPanel _root = new() { Dock = DockStyle.Fill, ColumnCount = 1 };

        private readonly Panel _pHeader = new() { Dock = DockStyle.Top, Height = 150, Padding = new Padding(16) };
        private readonly MaterialLabel _lblTitle = new() { Text = "Оплата поставщику", AutoSize = true };
        private readonly ComboBox _cbSupplier = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 380 };
        private readonly DateTimePicker _dtPayDate = new() { Format = DateTimePickerFormat.Short, Width = 120 };
        private readonly NumericUpDown _numAmount = new() { DecimalPlaces = 2, Increment = 100m, Minimum = 0.01m, Maximum = 100000000m, Width = 160, Value = 0.01m };
        private readonly ComboBox _cbPayMethod = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        private readonly TextBox _tbNotes = new() { Width = 520, PlaceholderText = "Примечание (необязательно)" };

        private readonly Panel _pGrid = new() { Dock = DockStyle.Fill, Padding = new Padding(16, 0, 16, 8) };
        private readonly DataGridView _gridInvoices = new()
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
            AutoGenerateColumns = false
        };
        private readonly BindingSource _bsInv = new();

        private readonly Panel _pFooter = new() { Dock = DockStyle.Bottom, Height = 60, Padding = new Padding(12) };
        private readonly MaterialButton _btnPost = new() { Text = "Провести оплату", Width = 170 };
        private readonly MaterialButton _btnClose = new() { Text = "Закрыть", Width = 120 };

        // ctor: можно вызывать без параметров, либо передать заранее известного поставщика
        public SupplierPaymentForm(SessionContext session, Guid? supplierId = null)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _preselectedSupplierId = supplierId;
            _canEdit = AccessGuard.IsAllowed(_session.Roles, new[] { "role_ap", "role_admin" });

            Text = "Оплата поставщику";
            MinimumSize = new Size(960, 640);
            StartPosition = FormStartPosition.CenterParent;

            ThemeManager.Attach(this);
            BuildUi();
            WireEvents();

            Shown += async (_, __) => await InitAsync();
        }

        private void BuildUi()
        {
            Controls.Add(_root);
            _root.Controls.Add(_pHeader);
            _root.Controls.Add(_pGrid);
            _root.Controls.Add(_pFooter);

            // Header layout
            var box = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false
            };
            box.Controls.Add(_lblTitle);

            var row1 = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(0, 8, 0, 0) };
            row1.Controls.Add(new MaterialLabel { Text = "Поставщик:", AutoSize = true, Margin = new Padding(0, 6, 8, 0) });
            row1.Controls.Add(_cbSupplier);
            row1.Controls.Add(new MaterialLabel { Text = "Дата:", AutoSize = true, Margin = new Padding(16, 6, 8, 0) });
            row1.Controls.Add(_dtPayDate);
            box.Controls.Add(row1);

            var row2 = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36 };
            row2.Controls.Add(new MaterialLabel { Text = "Сумма:", AutoSize = true, Margin = new Padding(0, 6, 8, 0) });
            row2.Controls.Add(_numAmount);
            row2.Controls.Add(new MaterialLabel { Text = "Способ оплаты:", AutoSize = true, Margin = new Padding(16, 6, 8, 0) });
            row2.Controls.Add(_cbPayMethod);
            box.Controls.Add(row2);

            var row3 = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36 };
            row3.Controls.Add(new MaterialLabel { Text = "Примечание:", AutoSize = true, Margin = new Padding(0, 6, 8, 0) });
            row3.Controls.Add(_tbNotes);
            box.Controls.Add(row3);

            _pHeader.Controls.Add(box);

            // Grid
            _gridInvoices.DataSource = _bsInv;
            _gridInvoices.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "InvoiceNumber", HeaderText = "Счёт", Width = 140 });
            _gridInvoices.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "InvoiceDate", HeaderText = "Дата", Width = 100, DefaultCellStyle = new DataGridViewCellStyle { Format = "d" } });
            _gridInvoices.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "TotalAmount", HeaderText = "Сумма", Width = 120, DefaultCellStyle = NumRight() });
            _gridInvoices.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Status", HeaderText = "Статус", Width = 120 });
            _pGrid.Controls.Add(_gridInvoices);

            // Footer
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, Width = 320 };
            buttons.Controls.Add(_btnClose);
            buttons.Controls.Add(_btnPost);
            _pFooter.Controls.Add(buttons);

            ApplyRights();
        }

        private static DataGridViewCellStyle NumRight() =>
            new() { Alignment = DataGridViewContentAlignment.MiddleRight, Format = "N2" };

        private void ApplyRights()
        {
            _btnPost.Enabled = _canEdit;
            _cbSupplier.Enabled = _canEdit;
            _dtPayDate.Enabled = _canEdit;
            _numAmount.Enabled = _canEdit;
            _cbPayMethod.Enabled = _canEdit;
            _tbNotes.ReadOnly = !_canEdit;

            if (!_canEdit)
            {
                var tip = new ToolTip();
                tip.SetToolTip(_btnPost, "Недостаточно прав (role_ap / role_admin)");
            }
        }

        private void WireEvents()
        {
            _btnClose.Click += (_, __) => Close();
            _btnPost.Click += async (_, __) => await PostAsync();

            _cbSupplier.SelectedIndexChanged += async (_, __) => await LoadSupplierInvoicesAsync();
        }

        // ------------- Init/Data -------------
        private async Task InitAsync()
        {
            _dtPayDate.Value = DateTime.Today;
            await LoadSuppliersAsync();
            await LoadPaymentMethodsAsync();

            if (_preselectedSupplierId.HasValue)
            {
                _cbSupplier.SelectedValue = _preselectedSupplierId.Value;
            }

            await LoadSupplierInvoicesAsync();
        }

        private async Task LoadSuppliersAsync()
        {
            const string sql = @"SELECT ""SupplierID"" as SupplierId, ""Name"" FROM ref.""Supplier"" ORDER BY ""Name"";";
            var rows = await _session.Sql.QueryAsync<SupplierRow>(sql);
            _cbSupplier.DataSource = rows.ToList();
            _cbSupplier.DisplayMember = "Name";
            _cbSupplier.ValueMember = "SupplierId";
        }

        private async Task LoadPaymentMethodsAsync()
        {
            // Берём все способы оплаты. При желании можно фильтровать по типу (AP).
            const string sql = @"SELECT ""PaymentMethodID"" as PaymentMethodId, ""Name"" FROM ref.""PaymentMethod"" ORDER BY ""Name"";";
            var rows = await _session.Sql.QueryAsync<PayMethodRow>(sql);
            _cbPayMethod.DataSource = rows.ToList();
            _cbPayMethod.DisplayMember = "Name";
            _cbPayMethod.ValueMember = "PaymentMethodId";
        }

        private async Task LoadSupplierInvoicesAsync()
        {
            _bsInv.DataSource = Array.Empty<InvoiceRow>();
            if (_cbSupplier.SelectedValue is not Guid sup) return;

            // Справочно показываем последние счета этого поставщика (распределение делает БД при оплате)
            const string sql = @"
SELECT
  si.""SupplierInvoiceID"" as SupplierInvoiceId,
  si.""InvoiceNumber""     as InvoiceNumber,
  si.""InvoiceDate""       as InvoiceDate,
  COALESCE(si.""TotalAmount"",0)::numeric(18,2) as TotalAmount,
  COALESCE(p.""PONumber"",'') as PONumber,
  COALESCE(po.""Status"", '—') as Status
FROM doc.""SupplierInvoice"" si
LEFT JOIN doc.""PurchaseOrder"" po ON po.""POID"" = si.""POID""
LEFT JOIN doc.""PurchaseOrder"" p  ON p.""POID"" = si.""POID""
WHERE po.""SupplierID"" = @sup
ORDER BY si.""InvoiceDate"" DESC, si.""InvoiceNumber"" DESC
LIMIT 200;";
            var rows = await _session.Sql.QueryAsync<InvoiceRow>(sql, new { sup });
            _bsInv.DataSource = rows.ToList();
        }

        // ------------- Post payment -------------
        private async Task PostAsync()
        {
            if (!_canEdit) return;

            if (_cbSupplier.SelectedValue is not Guid supplierId)
            {
                MessageBox.Show("Выберите поставщика.", "Оплата", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var dt = _dtPayDate.Value.Date;
            var amt = _numAmount.Value;
            if (amt <= 0)
            {
                MessageBox.Show("Сумма должна быть больше 0.", "Оплата", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Guid? payMethodId = _cbPayMethod.SelectedValue as Guid?;
            string? notes = string.IsNullOrWhiteSpace(_tbNotes.Text) ? null : _tbNotes.Text.Trim();

            if (MessageBox.Show($"Провести оплату поставщику на сумму {amt:N2}?", "Оплата поставщику",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            try
            {
                // 1) Вставляем платёж
                const string ins = @"
INSERT INTO doc.""SupplierPayment""
(""SupplierPaymentID"", ""SupplierID"", ""PaymentDate"", ""Amount"", ""PaymentMethodID"", ""Notes"")
VALUES (gen_random_uuid(), @sup, @dt, @amt, @pm, @notes)
RETURNING ""SupplierPaymentID"";";
                var payId = await _session.Sql.QuerySingleAsync<Guid>(ins, new { sup = supplierId, dt, amt, pm = payMethodId, notes });

                // 2) Делаем зачёт через БД-функцию (распределение по открытым счетам)
                await _session.Sql.ExecuteProcAsync("doc.ap_apply_payment", new { p_pay = payId });

                MessageBox.Show("Оплата проведена и распределена по счетам.", "Оплата поставщику",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);

                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка проведения оплаты:\n" + ex.Message, "Оплата поставщику",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---- DTOs ----
        private sealed class SupplierRow
        {
            public Guid SupplierId { get; set; }
            public string Name { get; set; } = "";
        }

        private sealed class PayMethodRow
        {
            public Guid PaymentMethodId { get; set; }
            public string Name { get; set; } = "";
        }

        private sealed class InvoiceRow
        {
            public Guid SupplierInvoiceId { get; set; }
            public string InvoiceNumber { get; set; } = "";
            public DateTime InvoiceDate { get; set; }
            public decimal TotalAmount { get; set; }
            public string PONumber { get; set; } = "";
            public string Status { get; set; } = "";
        }
    }
}

