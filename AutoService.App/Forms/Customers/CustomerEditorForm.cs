using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MaterialSkin.Controls;

using AutoService.App.Utils;
namespace AutoService.App.Forms.Customers
{
    public sealed class CustomerEditorForm : MaterialForm
    {
        private readonly SessionContext _session;
        private Guid? _customerId;

        // роли на изменение
        private bool CanEdit => AccessGuard.IsAllowed(_session.Roles, new[] { "role_service", "role_ar", "role_admin" });

        // --- UI ---
        private readonly MaterialTabControl _tabs = new() { Dock = DockStyle.Fill };
        private readonly TabPage _tabGeneral = new() { Text = "Клиент" };
        private readonly TabPage _tabVehicles = new() { Text = "ТС" };

        // General
        private readonly TextBox _tbName = new() { Width = 420 };
        private readonly TextBox _tbPhone = new() { Width = 200 };
        private readonly TextBox _tbEmail = new() { Width = 260 };
        private readonly TextBox _tbTax = new() { Width = 200 };
        private readonly MaterialButton _btnSave = new() { Text = "Сохранить", Width = 130 };

        // Vehicles
        private readonly DataGridView _gridVeh = new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoGenerateColumns = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false
        };
        private readonly BindingSource _bsVeh = new();

        private readonly Button _btnAddVeh = new() { Text = "Добавить ТС…", Width = 130 };
        private readonly Button _btnOpenVeh = new() { Text = "Открыть…", Width = 100 };
        private readonly Button _btnDelVeh = new() { Text = "Удалить", Width = 100 };
        private readonly TextBox _tbVehSearch = new() { PlaceholderText = "Поиск (VIN/госномер)…", Width = 240 };

        // Footer
        private readonly Panel _footer = new() { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(8) };
        private readonly MaterialButton _btnClose = new() { Text = "Закрыть", Width = 120, Dock = DockStyle.Right };

        public CustomerEditorForm(SessionContext session, Guid? customerId = null)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _customerId = customerId;

            Text = "Клиент";
            MinimumSize = new Size(900, 600);
            StartPosition = FormStartPosition.CenterParent;

            ThemeManager.Attach(this);
            BuildUi();
            WireEvents();

            Shown += async (_, __) => await InitAsync();
        }

        private void BuildUi()
        {
            // Tabs
            _tabs.TabPages.AddRange(new[] { _tabGeneral, _tabVehicles });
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

            Row("Имя/Компания", _tbName);
            Row("Телефон", _tbPhone);
            Row("E-mail", _tbEmail);
            Row("ИНН/Tax#", _tbTax);

            var pSave = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(16) };
            pSave.Controls.Add(_btnSave);

            var genHost = new Panel { Dock = DockStyle.Fill };
            genHost.Controls.Add(pSave);
            genHost.Controls.Add(t);
            _tabGeneral.Controls.Add(genHost);

            // ---- Vehicles tab ----
            var vTop = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(8) };
            vTop.Controls.Add(_tbVehSearch);
            vTop.Controls.Add(_btnAddVeh);
            vTop.Controls.Add(_btnOpenVeh);
            vTop.Controls.Add(_btnDelVeh);

            _gridVeh.DataSource = _bsVeh;
            _gridVeh.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "VIN", HeaderText = "VIN", Width = 200 });
            _gridVeh.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "PlateNumber", HeaderText = "Госномер", Width = 140 });

            var vHost = new Panel { Dock = DockStyle.Fill };
            vHost.Controls.Add(_gridVeh);
            vHost.Controls.Add(vTop);
            _tabVehicles.Controls.Add(vHost);
        }

        private void WireEvents()
        {
            _btnClose.Click += (_, __) => Close();
            _btnSave.Click += async (_, __) => await SaveCustomerAsync();

            _btnAddVeh.Click += async (_, __) => await AddVehicleAsync();
            _btnOpenVeh.Click += async (_, __) => await OpenVehicleAsync();
            _btnDelVeh.Click += async (_, __) => await DeleteVehicleAsync();

            _tbVehSearch.TextChanged += async (_, __) => await LoadVehiclesAsync();

            _gridVeh.CellDoubleClick += async (_, __) => await OpenVehicleAsync();
            _gridVeh.KeyDown += async (_, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.Handled = true; await OpenVehicleAsync(); }
                if (e.Control && e.KeyCode == Keys.F) { _tbVehSearch.Focus(); _tbVehSearch.SelectAll(); }
            };
        }

        private async Task InitAsync()
        {
            ApplyEditRights();

            if (_customerId.HasValue)
            {
                await LoadCustomerAsync(_customerId.Value);
                await LoadVehiclesAsync();
            }
            else
            {
                // новый клиент
                _tbName.Focus();
            }
        }

        private void ApplyEditRights()
        {
            // если нет прав на изменение — делаем поля readonly
            var ro = !CanEdit;
            _tbName.ReadOnly = ro;
            _tbPhone.ReadOnly = ro;
            _tbEmail.ReadOnly = ro;
            _tbTax.ReadOnly = ro;
            _btnSave.Enabled = !ro;

            _btnAddVeh.Enabled = !ro;
            _btnDelVeh.Enabled = !ro;
            _btnOpenVeh.Enabled = true; // просмотр ТС разрешаем всегда
            _gridVeh.ReadOnly = true;   // грид только чтение
        }

        // ------------------- Customer data -------------------

        private async Task LoadCustomerAsync(Guid id)
        {
            const string sql = @"
SELECT ""CustomerID"" as CustomerId, ""Name"", ""Phone"", ""Email"", ""TaxNumber""
FROM ref.""Customer"" WHERE ""CustomerID""=@id;";
            var row = await _session.Sql.QuerySingleAsync<CustomerDto>(sql, new { id });

            _customerId = row.CustomerId;
            _tbName.Text = row.Name ?? "";
            _tbPhone.Text = row.Phone ?? "";
            _tbEmail.Text = row.Email ?? "";
            _tbTax.Text = row.TaxNumber ?? "";
        }

        private async Task SaveCustomerAsync()
        {
            if (!CanEdit) return;

            var name = _tbName.Text.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                MessageBox.Show("Введите имя клиента.", "Клиент", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var dto = new
            {
                Name = name,
                Phone = string.IsNullOrWhiteSpace(_tbPhone.Text) ? null : _tbPhone.Text.Trim(),
                Email = string.IsNullOrWhiteSpace(_tbEmail.Text) ? null : _tbEmail.Text.Trim(),
                TaxNumber = string.IsNullOrWhiteSpace(_tbTax.Text) ? null : _tbTax.Text.Trim()
            };

            if (_customerId == null)
            {
                const string ins = @"
INSERT INTO ref.""Customer"" (""CustomerID"", ""Name"", ""Phone"", ""Email"", ""TaxNumber"")
VALUES (gen_random_uuid(), @Name, @Phone, @Email, @TaxNumber)
RETURNING ""CustomerID"";";
                var id = await _session.Sql.QuerySingleAsync<Guid>(ins, dto);
                _customerId = id;
                MessageBox.Show("Клиент создан.", "Клиент", MessageBoxButtons.OK, MessageBoxIcon.Information);
                await LoadVehiclesAsync(); // на всякий
            }
            else
            {
                const string upd = @"
UPDATE ref.""Customer""
SET ""Name""=@Name, ""Phone""=@Phone, ""Email""=@Email, ""TaxNumber""=@TaxNumber
WHERE ""CustomerID""=@Id;";
                await _session.Sql.ExecuteAsync(upd, new { Id = _customerId, dto.Name, dto.Phone, dto.Email, dto.TaxNumber });
                MessageBox.Show("Изменения сохранены.", "Клиент", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        // ------------------- Vehicles -------------------

        private sealed class VehicleRow
        {
            public Guid VehicleId { get; set; }
            public string VIN { get; set; } = "";
            public string PlateNumber { get; set; } = "";
        }

        private VehicleRow? CurrentVehicle => _bsVeh.Current as VehicleRow;

        private async Task LoadVehiclesAsync()
        {
            if (_customerId == null)
            {
                _bsVeh.DataSource = Array.Empty<VehicleRow>();
                return;
            }

            string? q = string.IsNullOrWhiteSpace(_tbVehSearch.Text) ? null : _tbVehSearch.Text.Trim();

            const string sql = @"
SELECT ""VehicleID"" as VehicleId, ""VIN"", ""PlateNumber""
FROM ref.""Vehicle""
WHERE ""CustomerID""=@id
  AND (@q IS NULL OR ""VIN"" ILIKE '%'||@q||'%' OR ""PlateNumber"" ILIKE '%'||@q||'%')
ORDER BY ""VIN"";";
            var rows = await _session.Sql.QueryAsync<VehicleRow>(sql, new { id = _customerId, q });
            _bsVeh.DataSource = rows.ToList();
        }

        private async Task AddVehicleAsync()
        {
            if (!CanEdit) return;
            if (_customerId == null)
            {
                MessageBox.Show("Сначала сохраните клиента.", "ТС", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            using (var dlg = new AutoService.App.Forms.Vehicles.VehicleEditorForm(_session, vehicleId: null, preselectedCustomerId: _customerId))
            {
                dlg.ShowDialog(this);
            }
            await LoadVehiclesAsync();
        }

        private async Task OpenVehicleAsync()
        {
            if (CurrentVehicle is not VehicleRow row) return;

            using (var dlg = new AutoService.App.Forms.Vehicles.VehicleEditorForm(_session, row.VehicleId))
            {
                dlg.ShowDialog(this);
            }
            await LoadVehiclesAsync();
        }

        private async Task DeleteVehicleAsync()
        {
            if (!CanEdit) return;
            if (CurrentVehicle is not VehicleRow row) return;

            if (MessageBox.Show("Удалить выбранное ТС?", "ТС", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            try
            {
                const string del = @"DELETE FROM ref.""Vehicle"" WHERE ""VehicleID""=@Id;";
                await _session.Sql.ExecuteAsync(del, new { Id = row.VehicleId });
                await LoadVehiclesAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Удаление невозможно. Возможно, с ТС связаны документы.\n\n" + ex.Message,
                    "ТС", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ------------------- DTO для клиента -------------------
        private sealed class CustomerDto
        {
            public Guid CustomerId { get; set; }
            public string? Name { get; set; }
            public string? Phone { get; set; }
            public string? Email { get; set; }
            public string? TaxNumber { get; set; }
        }
    }
}

