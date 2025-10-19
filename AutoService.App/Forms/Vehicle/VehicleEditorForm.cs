using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MaterialSkin.Controls;

using AutoService.App.Utils;
namespace AutoService.App.Forms.Vehicles
{
    public sealed class VehicleEditorForm : MaterialForm
    {
        private readonly SessionContext _session;
        private Guid? _vehicleId;
        private Guid? _customerId;

        private bool CanEdit => AccessGuard.IsAllowed(_session.Roles, new[] { "role_service", "role_ar", "role_admin" });
        private bool CanCreateWO => AccessGuard.IsAllowed(_session.Roles, new[] { "role_service", "role_admin" });

        // --- UI ---
        private readonly MaterialTabControl _tabs = new() { Dock = DockStyle.Fill };
        private readonly TabPage _tabGeneral = new() { Text = "ТС" };
        private readonly TabPage _tabOrders  = new() { Text = "Наряды" };

        // General
        private readonly ComboBox _cbCustomer = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 380 };
        private readonly TextBox _tbVIN = new() { Width = 320 };
        private readonly TextBox _tbPlate = new() { Width = 180 };
        private readonly MaterialButton _btnSave = new() { Text = "Сохранить", Width = 130 };

        // Orders
        private readonly DataGridView _gridWO = new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoGenerateColumns = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false
        };
        private readonly BindingSource _bsWO = new();
        private readonly Button _btnNewWO = new() { Text = "Новый наряд…", Width = 130 };

        // Footer
        private readonly Panel _footer = new() { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(8) };
        private readonly MaterialButton _btnClose = new() { Text = "Закрыть", Width = 120, Dock = DockStyle.Right };

        public VehicleEditorForm(SessionContext session, Guid? vehicleId = null, Guid? preselectedCustomerId = null)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _vehicleId = vehicleId;
            _customerId = preselectedCustomerId;

            Text = "Транспортное средство";
            MinimumSize = new Size(900, 580);
            StartPosition = FormStartPosition.CenterParent;

            ThemeManager.Attach(this);
            BuildUi();
            WireEvents();

            Shown += async (_, __) => await InitAsync();
        }

        private void BuildUi()
        {
            // Tabs
            _tabs.TabPages.AddRange(new[] { _tabGeneral, _tabOrders });
            Controls.Add(_tabs);

            // Footer
            _footer.Controls.Add(_btnClose);
            Controls.Add(_footer);

            // ---- General tab ----
            var t = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true, Padding = new Padding(16) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            void Row(string label, Control ctl)
            {
                t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                t.Controls.Add(new MaterialLabel { Text = label, AutoSize = true, Margin = new Padding(0, 10, 12, 0) });
                ctl.Margin = new Padding(0, 6, 0, 6);
                t.Controls.Add(ctl);
            }

            Row("Клиент", _cbCustomer);
            Row("VIN", _tbVIN);
            Row("Госномер", _tbPlate);

            var pSave = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(16) };
            pSave.Controls.Add(_btnSave);

            var genHost = new Panel { Dock = DockStyle.Fill };
            genHost.Controls.Add(pSave);
            genHost.Controls.Add(t);
            _tabGeneral.Controls.Add(genHost);

            // ---- Orders tab ----
            var vTop = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(8) };
            vTop.Controls.Add(_btnNewWO);

            _gridWO.DataSource = _bsWO;
            _gridWO.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "WONumber", HeaderText = "Наряд", Width = 120 });
            _gridWO.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "WODate", HeaderText = "Дата", Width = 100, DefaultCellStyle = new DataGridViewCellStyle { Format = "d" } });
            _gridWO.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Status", HeaderText = "Статус", Width = 110 });
            _gridWO.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "CustomerName", HeaderText = "Клиент", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });

            var vHost = new Panel { Dock = DockStyle.Fill };
            vHost.Controls.Add(_gridWO);
            vHost.Controls.Add(vTop);
            _tabOrders.Controls.Add(vHost);
        }

        private void WireEvents()
        {
            _btnClose.Click += (_, __) => Close();
            _btnSave.Click += async (_, __) => await SaveVehicleAsync();
            _btnNewWO.Click += async (_, __) => await CreateNewWOAsync();

            _gridWO.CellDoubleClick += async (_, __) => await OpenSelectedWOAsync();
            _gridWO.KeyDown += async (_, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.Handled = true; await OpenSelectedWOAsync(); }
            };
        }

        private async Task InitAsync()
        {
            ApplyRights();

            await LoadCustomersAsync();

            if (_vehicleId.HasValue)
            {
                await LoadVehicleAsync(_vehicleId.Value);
                await LoadWorkOrdersAsync();
            }
            else
            {
                // предустановить клиента, если пришел извне
                if (_customerId.HasValue && _cbCustomer.DataSource is System.Collections.IEnumerable list)
                {
                    var found = list.Cast<dynamic>().FirstOrDefault(x => (Guid)x.CustomerId == _customerId.Value);
                    if (found != null) _cbCustomer.SelectedValue = _customerId.Value;
                }
                _tbVIN.Focus();
            }

            ApplyRights();
        }

        private void ApplyRights()
        {
            var ro = !CanEdit;
            _cbCustomer.Enabled = !ro;
            _tbVIN.ReadOnly = ro;
            _tbPlate.ReadOnly = ro;
            _btnSave.Enabled = !ro;

            _btnNewWO.Enabled = CanCreateWO && _vehicleId.HasValue && _customerId.HasValue;
        }

        // ------------------- Data: Customers -------------------

        private async Task LoadCustomersAsync()
        {
            const string sql = @"SELECT ""CustomerID"" as CustomerId, ""Name"" FROM ref.""Customer"" ORDER BY ""Name"";";
            var rows = await _session.Sql.QueryAsync<CustomerLite>(sql);
            _cbCustomer.DataSource = rows.ToList();
            _cbCustomer.ValueMember = "CustomerId";
            _cbCustomer.DisplayMember = "Name";
        }

        // ------------------- Data: Vehicle -------------------

        private async Task LoadVehicleAsync(Guid id)
        {
            const string sql = @"
SELECT ""VehicleID"" as VehicleId, ""CustomerID"" as CustomerId, ""VIN"", ""PlateNumber""
FROM ref.""Vehicle"" WHERE ""VehicleID""=@id;";
            var row = await _session.Sql.QuerySingleAsync<VehicleDto>(sql, new { id });

            _vehicleId = row.VehicleId;
            _customerId = row.CustomerId;
            _tbVIN.Text = row.VIN ?? "";
            _tbPlate.Text = row.PlateNumber ?? "";

            if (_cbCustomer.DataSource != null)
                _cbCustomer.SelectedValue = _customerId.Value;
        }

        private async Task SaveVehicleAsync()
        {
            if (!CanEdit) return;

            if (_cbCustomer.SelectedValue is not Guid cust)
            {
                MessageBox.Show("Выберите клиента.", "ТС", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var vin = _tbVIN.Text.Trim();
            if (string.IsNullOrWhiteSpace(vin))
            {
                MessageBox.Show("Введите VIN.", "ТС", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var plate = string.IsNullOrWhiteSpace(_tbPlate.Text) ? null : _tbPlate.Text.Trim();

            if (_vehicleId == null)
            {
                const string ins = @"
INSERT INTO ref.""Vehicle"" (""VehicleID"", ""CustomerID"", ""VIN"", ""PlateNumber"")
VALUES (gen_random_uuid(), @CustomerID, @VIN, @PlateNumber)
RETURNING ""VehicleID"";";
                var id = await _session.Sql.QuerySingleAsync<Guid>(ins, new { CustomerID = cust, VIN = vin, PlateNumber = plate });
                _vehicleId = id;
                _customerId = cust;
                MessageBox.Show("ТС создано.", "ТС", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                const string upd = @"
UPDATE ref.""Vehicle""
SET ""CustomerID""=@CustomerID, ""VIN""=@VIN, ""PlateNumber""=@PlateNumber
WHERE ""VehicleID""=@Id;";
                await _session.Sql.ExecuteAsync(upd, new { Id = _vehicleId, CustomerID = cust, VIN = vin, PlateNumber = plate });
                _customerId = cust;
                MessageBox.Show("Изменения сохранены.", "ТС", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            ApplyRights();
            await LoadWorkOrdersAsync();
        }

        // ------------------- Data: Work Orders list -------------------

        private async Task LoadWorkOrdersAsync()
        {
            if (!_vehicleId.HasValue) { _bsWO.DataSource = Array.Empty<WOListRow>(); return; }

            const string sql = @"
SELECT w.""WOID"" as WOId, w.""WONumber"", w.""WODate"", w.""Status"",
       c.""Name"" as CustomerName
FROM doc.""WorkOrder"" w
JOIN ref.""Customer"" c ON c.""CustomerID"" = w.""CustomerID""
WHERE w.""VehicleID""=@id
ORDER BY w.""WODate"" DESC, w.""WONumber"" DESC;";
            var rows = await _session.Sql.QueryAsync<WOListRow>(sql, new { id = _vehicleId });
            _bsWO.DataSource = rows.ToList();
        }

        private WOListRow? CurrentWO => _bsWO.Current as WOListRow;

        private async Task OpenSelectedWOAsync()
        {
            if (CurrentWO is not WOListRow row) return;
            using var frm = new AutoService.App.Forms.WorkOrders.WoEditorForm(_session, row.WOId);
            frm.ShowDialog(this);
            await LoadWorkOrdersAsync();
        }

        private async Task CreateNewWOAsync()
        {
            if (!CanCreateWO) return;
            if (!_customerId.HasValue || !_vehicleId.HasValue)
            {
                MessageBox.Show("Сохраните клиента и ТС перед созданием наряда.", "ТС", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Откроем редактор наряда: внутри формы выберете работы/запчасти
            using var frm = new AutoService.App.Forms.WorkOrders.WoEditorForm(_session, null);
            // Предзаполнить клиента/ТС можно, если у тебя в WoEditorForm появится соответствующий конструктор/метод.
            // На текущем этапе просто создаём пустой наряд – пользователь выберет клиента/ТС вручную.

            frm.ShowDialog(this);
            await LoadWorkOrdersAsync();
        }

        // ------------------- DTOs -------------------

        private sealed class CustomerLite
        {
            public Guid CustomerId { get; set; }
            public string Name { get; set; } = "";
        }

        private sealed class VehicleDto
        {
            public Guid VehicleId { get; set; }
            public Guid CustomerId { get; set; }
            public string? VIN { get; set; }
            public string? PlateNumber { get; set; }
        }

        private sealed class WOListRow
        {
            public Guid WOId { get; set; }
            public string WONumber { get; set; } = "";
            public DateTime WODate { get; set; }
            public string Status { get; set; } = "";
            public string CustomerName { get; set; } = "";
        }
    }
}

