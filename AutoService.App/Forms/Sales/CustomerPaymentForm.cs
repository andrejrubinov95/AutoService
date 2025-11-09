using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MaterialSkin.Controls;
using AutoService.App.Utils;

namespace AutoService.App.Forms.Sales
{
    /// <summary>
    /// Оплата клиента: создаёт запись в doc."CustomerPayment"
    /// и вызывает doc.ar_apply_payment(p_pay uuid) для распределения по счетам.
    /// </summary>
    public sealed class CustomerPaymentForm : MaterialForm
    {
        private readonly SessionContext _session;
        private readonly bool _canEdit;
        private readonly Guid? _preselectedInvoiceId;  // можно открыть из списка счетов
        private readonly Guid? _preselectedCustomerId; // можно открыть от клиента

        // ---- UI ----
        private readonly TableLayoutPanel _root = new() { Dock = DockStyle.Fill, ColumnCount = 1 };

        private readonly Panel _pHeader = new() { Dock = DockStyle.Top, Height = 160, Padding = new Padding(16) };
        private readonly MaterialLabel _lblTitle = new() { Text = "Оплата клиента", AutoSize = true };
        private readonly ComboBox _cbCustomer = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 380 };
        private readonly DateTimePicker _dtPayDate = new() { Format = DateTimePickerFormat.Short, Width = 120 };
        private readonly NumericUpDown _numAmount = new() { DecimalPlaces = 2, Increment = 100m, Minimum = 0.01m, Maximum = 100000000m, Width = 160, Value = 0.01m };
        private readonly ComboBox _cbPayMethod = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        private readonly TextBox _tbNotes = new() { Width = 520, PlaceholderText = "Примечание (необязательно)" };

        private readonly Panel _pGrid = new() { Dock = DockStyle.Fill, Padding = new Padding(16, 0, 16, 8) };
        private readonly DataGridView _gridInvoices = new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            AutoGenerateColumns = false
        };
        private readonly BindingSource _bsInv = new();

        private readonly Panel _pFooter = new() { Dock = DockStyle.Bottom, Height = 60, Padding = new Padding(12) };
        private readonly MaterialButton _btnPost = new() { Text = "Провести оплату", Width = 170 };
        private readonly MaterialButton _btnClose = new() { Text = "Закрыть", Width = 120 };

        // === Конструкторы ===

        /// <summary>Конструктор, который ожидает код отражения (SessionContext, Guid).</summary>
        public CustomerPaymentForm(SessionContext session, Guid customerInvoiceId)
            : this(session, (Guid?)customerInvoiceId, null) { }

        /// <summary>Основной конструктор: можно передать счёт и/или клиента.</summary>
        public CustomerPaymentForm(SessionContext session, Guid? customerInvoiceId = null, Guid? customerId = null)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _preselectedInvoiceId = customerInvoiceId;
            _preselectedCustomerId = customerId;
            _canEdit = AccessGuard.IsAllowed(_session.Roles, new[] { "role_ar", "role_admin" });

            Text = "Оплата клиента";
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
            row1.Controls.Add(new MaterialLabel { Text = "Клиент:", AutoSize = true, Margin = new Padding(0, 6, 8, 0) });
            row1.Controls.Add(_cbCustomer);
            row1.Controls.Add(new MaterialLabel { Text = "Дата:", AutoSize = true, Margin = new Padding(16, 6, 8, 0) });
            row1.Controls.Add(_dtPayDate);

            var row2 = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36 };
            row2.Controls.Add(new MaterialLabel { Text = "Сумма:", AutoSize = true, Margin = new Padding(0, 6, 8, 0) });
            row2.Controls.Add(_numAmount);
            row2.Controls.Add(new MaterialLabel { Text = "Способ оплаты:", AutoSize = true, Margin = new Padding(16, 6, 8, 0) });
            row2.Controls.Add(_cbPayMethod);

            var row3 = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36 };
            row3.Controls.Add(new MaterialLabel { Text = "Примечание:", AutoSize = true, Margin = new Padding(0, 6, 8, 0) });
            row3.Controls.Add(_tbNotes);

            box.Controls.Add(row1);
            box.Controls.Add(row2);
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
            _cbCustomer.Enabled = _canEdit;
            _dtPayDate.Enabled = _canEdit;
            _numAmount.Enabled = _canEdit;
            _cbPayMethod.Enabled = _canEdit;
            _tbNotes.ReadOnly = !_canEdit;

            if (!_canEdit)
            {
                var tip = new ToolTip();
                tip.SetToolTip(_btnPost, "Недостаточно прав (role_ar / role_admin)");
            }
        }

        private void WireEvents()
        {
            _btnClose.Click += (_, __) => Close();
            _btnPost.Click += async (_, __) => await PostAsync();

            _cbCustomer.SelectedIndexChanged += async (_, __) => await LoadCustomerInvoicesAsync();
        }

        // ------------- Init/Data -------------
        private async Task InitAsync()
        {
            _dtPayDate.Value = DateTime.Today;
            await LoadCustomersAsync();
            await LoadPaymentMethodsAsync();

            if (_preselectedInvoiceId.HasValue)
            {
                var cid = await TryResolveCustomerByInvoiceAsync(_preselectedInvoiceId.Value);
                if (cid.HasValue) _cbCustomer.SelectedValue = cid.Value;
            }
            else if (_preselectedCustomerId.HasValue)
            {
                _cbCustomer.SelectedValue = _preselectedCustomerId.Value;
            }

            await LoadCustomerInvoicesAsync();

            if (_preselectedInvoiceId.HasValue)
            {
                var amt = await TryGetInvoiceAmountAsync(_preselectedInvoiceId.Value);
                if (amt > 0) _numAmount.Value = amt;
            }
        }

        private async Task LoadCustomersAsync()
        {
            const string sql = @"SELECT ""CustomerID"" as CustomerId, ""Name"" FROM ref.""Customer"" ORDER BY ""Name"";";
            var rows = await _session.Sql.QueryAsync<CustRow>(sql);
            _cbCustomer.DataSource = rows.ToList();
            _cbCustomer.DisplayMember = "Name";
            _cbCustomer.ValueMember = "CustomerId";
        }

        private async Task LoadPaymentMethodsAsync()
        {
            const string sql = @"SELECT ""PaymentMethodID"" as PaymentMethodId, ""Name"" FROM ref.""PaymentMethod"" ORDER BY ""Name"";";
            var rows = await _session.Sql.QueryAsync<PayMethodRow>(sql);
            _cbPayMethod.DataSource = rows.ToList();
            _cbPayMethod.DisplayMember = "Name";
            _cbPayMethod.ValueMember = "PaymentMethodId";
        }

        private async Task LoadCustomerInvoicesAsync()
        {
            _bsInv.DataSource = Array.Empty<InvoiceRow>();
            if (_cbCustomer.SelectedValue is not Guid cust) return;

            const string sql = @"
SELECT
  ci.""CustomerInvoiceID"" as CustomerInvoiceId,
  ci.""InvoiceNumber""     as InvoiceNumber,
  ci.""InvoiceDate""       as InvoiceDate,
  COALESCE(ci.""TotalAmount"",0)::numeric(18,2) as TotalAmount,
  COALESCE(ci.""Status"", '—') as Status
FROM doc.""CustomerInvoice"" ci
WHERE ci.""CustomerID"" = @cust
ORDER BY ci.""InvoiceDate"" DESC, ci.""InvoiceNumber"" DESC
LIMIT 200;";
            var rows = await _session.Sql.QueryAsync<InvoiceRow>(sql, new { cust });
            _bsInv.DataSource = rows.ToList();
        }

        private async Task<Guid?> TryResolveCustomerByInvoiceAsync(Guid invoiceId)
        {
            const string sql = @"SELECT ""CustomerID"" FROM doc.""CustomerInvoice"" WHERE ""CustomerInvoiceID""=@id;";
            return await _session.Sql.QuerySingleAsync<Guid?>(sql, new { id = invoiceId });
        }

        private async Task<decimal> TryGetInvoiceAmountAsync(Guid invoiceId)
        {
            const string sql = @"SELECT COALESCE(""TotalAmount"",0)::numeric(18,2) FROM doc.""CustomerInvoice"" WHERE ""CustomerInvoiceID""=@id;";
            return await _session.Sql.QuerySingleAsync<decimal>(sql, new { id = invoiceId });
        }

        // ------------- Post payment -------------
        private async Task PostAsync()
        {
            if (!_canEdit) return;

            if (_cbCustomer.SelectedValue is not Guid customerId)
            {
                MessageBox.Show("Выберите клиента.", "Оплата", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var dt = _dtPayDate.Value.Date;
            var amt = _numAmount.Value;
            if (amt <= 0)
            {
                MessageBox.Show("Сумма должна быть больше 0.", "Оплата", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var payMethodId = _cbPayMethod.SelectedValue is Guid g ? g : (Guid?)null;
            string? notes = string.IsNullOrWhiteSpace(_tbNotes.Text) ? null : _tbNotes.Text.Trim();

            if (MessageBox.Show($"Провести оплату клиента на сумму {amt:N2}?", "Оплата клиента",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            try
            {
                // 1) Вставляем платёж и сразу получаем его ID.
                //    Внимание на имена колонок: CustPayID, PayDate.
                const string ins = @"
INSERT INTO doc.""CustomerPayment""
(""CustPayID"", ""CustomerID"", ""PayDate"", ""Amount"", ""PaymentMethodID"", ""Notes"")
VALUES (gen_random_uuid(), @cust, @dt, @amt, @pm, @notes)
RETURNING ""CustPayID"";";

                var payId = await _session.Sql.QuerySingleAsync<Guid>(ins, new
                {
                    cust = customerId,
                    dt,
                    amt,
                    pm = payMethodId,
                    notes
                });

                // 2) Это именно ФУНКЦИЯ, вызываем через SELECT, а не как процедуру.
                await _session.Sql.ExecuteAsync(@"SELECT doc.ar_apply_payment(@p_pay)", new { p_pay = payId });

                MessageBox.Show("Оплата проведена и распределена по счетам.", "Оплата клиента",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);

                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка проведения оплаты:\n" + ex.Message, "Оплата клиента",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---- DTOs ----
        private sealed class CustRow
        {
            public Guid CustomerId { get; set; }
            public string Name { get; set; } = "";
        }

        private sealed class PayMethodRow
        {
            public Guid PaymentMethodId { get; set; }
            public string Name { get; set; } = "";
        }

        private sealed class InvoiceRow
        {
            public Guid CustomerInvoiceId { get; set; }
            public string InvoiceNumber { get; set; } = "";
            public DateTime InvoiceDate { get; set; }
            public decimal TotalAmount { get; set; }
            public string Status { get; set; } = "";
        }
    }
}
