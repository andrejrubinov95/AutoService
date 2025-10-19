using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

using AutoService.App.Utils;
namespace AutoService.App.Forms.Inventory
{
    public sealed class StockViewControl : UserControl
    {
        private readonly SessionContext _session;

        // ---- права ----
        private bool CanSnapshot   => AccessGuard.IsAllowed(_session.Roles, new[] { "role_store", "role_admin" });
        private bool CanAdjust     => AccessGuard.IsAllowed(_session.Roles, new[] { "role_store", "role_admin" });

        // -------- UI --------
        private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };

        // Остатки
        private readonly TabPage _tabStock = new() { Text = "Остатки" };
        private readonly Panel _stockTop = new() { Dock = DockStyle.Top, Height = 48, Padding = new Padding(8) };
        private readonly ComboBox _cbWh = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        private readonly TextBox _tbSearch = new() { PlaceholderText = "Поиск (SKU/наименование)…", Width = 280 };
        private readonly Button _btnRefresh = new() { Text = "Обновить", Width = 110 };
        private readonly Button _btnSnapshot = new() { Text = "Инвентаризация…", Width = 150 };
        private readonly Button _btnAdjust  = new() { Text = "Корректировка…", Width = 140 };
        private readonly DataGridView _gridStock = new()
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
            AutoGenerateColumns = false
        };
        private readonly BindingSource _bsStock = new();

        // Алерты
        private readonly TabPage _tabAlerts = new() { Text = "Алерты (минимальные запасы)" };
        private readonly Panel _alertTop = new() { Dock = DockStyle.Top, Height = 48, Padding = new Padding(8) };
        private readonly ComboBox _cbWhA = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        private readonly Button _btnRefreshA = new() { Text = "Обновить", Width = 110 };
        private readonly Button _btnSnapshotA = new() { Text = "Инвентаризация…", Width = 150 };
        private readonly DataGridView _gridAlerts = new()
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
            AutoGenerateColumns = false
        };
        private readonly BindingSource _bsAlerts = new();

        public StockViewControl(SessionContext session)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            Dock = DockStyle.Fill;

            BuildUi();
            WireEvents();

            _ = InitAsync();
        }

        private void BuildUi()
        {
            Controls.Add(_tabs);
            _tabs.TabPages.AddRange(new[] { _tabStock, _tabAlerts });

            // ----- Остатки -----
            var fl = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false
            };
            fl.Controls.Add(new Label { Text = "Склад:", AutoSize = true, Margin = new Padding(0, 12, 8, 0) });
            fl.Controls.Add(_cbWh);
            fl.Controls.Add(_tbSearch);
            fl.Controls.Add(_btnRefresh);
            fl.Controls.Add(_btnSnapshot);
            fl.Controls.Add(_btnAdjust);
            _stockTop.Controls.Add(fl);

            _gridStock.DataSource = _bsStock;
            _gridStock.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "WarehouseCode", HeaderText = "Склад", Width = 110 });
            _gridStock.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "SKU", HeaderText = "SKU", Width = 120 });
            _gridStock.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "PartName", HeaderText = "Наименование", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            _gridStock.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "QtyOnHand", HeaderText = "На складе", Width = 100, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Format = "N2" } });
            _gridStock.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "QtyReserved", HeaderText = "Резерв", Width = 80, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Format = "N2" } });
            _gridStock.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "QtyAvailable", HeaderText = "Доступно", Width = 100, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Format = "N2" } });

            var stockHost = new Panel { Dock = DockStyle.Fill };
            stockHost.Controls.Add(_gridStock);
            stockHost.Controls.Add(_stockTop);
            _tabStock.Controls.Add(stockHost);

            // ----- Алерты -----
            var fla = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false
            };
            fla.Controls.Add(new Label { Text = "Склад:", AutoSize = true, Margin = new Padding(0, 12, 8, 0) });
            fla.Controls.Add(_cbWhA);
            fla.Controls.Add(_btnRefreshA);
            fla.Controls.Add(_btnSnapshotA);
            _alertTop.Controls.Add(fla);

            _gridAlerts.DataSource = _bsAlerts;
            _gridAlerts.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "WarehouseCode", HeaderText = "Склад", Width = 110 });
            _gridAlerts.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "SKU", HeaderText = "SKU", Width = 120 });
            _gridAlerts.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "PartName", HeaderText = "Наименование", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            _gridAlerts.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "QtyAvailable", HeaderText = "Доступно", Width = 100, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Format = "N2" } });
            _gridAlerts.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "MinStock", HeaderText = "Мин. запас", Width = 110, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Format = "N2" } });

            var alertHost = new Panel { Dock = DockStyle.Fill };
            alertHost.Controls.Add(_gridAlerts);
            alertHost.Controls.Add(_alertTop);
            _tabAlerts.Controls.Add(alertHost);

            // права на кнопки
            _btnSnapshot.Enabled = CanSnapshot;
            _btnSnapshotA.Enabled = CanSnapshot;
            _btnAdjust.Enabled = CanAdjust;

            var tip = new ToolTip();
            if (!CanSnapshot)
            {
                tip.SetToolTip(_btnSnapshot, "Недостаточно прав (нужна роль role_store или role_admin)");
                tip.SetToolTip(_btnSnapshotA, "Недостаточно прав (нужна роль role_store или role_admin)");
            }
            if (!CanAdjust)
            {
                tip.SetToolTip(_btnAdjust, "Недостаточно прав (нужна роль role_store или role_admin)");
            }
        }

        private void WireEvents()
        {
            _btnRefresh.Click += async (_, __) => await LoadStockAsync();
            _tbSearch.TextChanged += async (_, __) => await LoadStockAsync();
            _cbWh.SelectedIndexChanged += async (_, __) => await LoadStockAsync();

            _btnRefreshA.Click += async (_, __) => await LoadAlertsAsync();
            _cbWhA.SelectedIndexChanged += async (_, __) => await LoadAlertsAsync();

            _btnSnapshot.Click += (_, __) => OpenSnapshotDialog();
            _btnSnapshotA.Click += (_, __) => OpenSnapshotDialog();
            _btnAdjust.Click   += async (_, __) => await OpenAdjustDialogAsync();

            _tabs.SelectedIndexChanged += async (_, __) =>
            {
                if (_tabs.SelectedTab == _tabStock) await LoadStockAsync();
                else await LoadAlertsAsync();
            };
        }

        private void OpenSnapshotDialog()
        {
            if (!CanSnapshot)
            {
                MessageBox.Show("Недостаточно прав. Требуется роль склада (role_store) или администратор.",
                    "Инвентаризация", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            using var dlg = new InventorySnapshotForm(_session);
            dlg.ShowDialog(FindForm());
        }

        private async Task OpenAdjustDialogAsync()
        {
            if (!CanAdjust)
            {
                MessageBox.Show("Недостаточно прав. Требуется роль склада (role_store) или администратор.",
                    "Корректировка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            using (var dlg = new StockAdjustmentForm(_session))
            {
                dlg.ShowDialog(FindForm());
            }
            // после корректировки обновим данные
            await LoadStockAsync();
            await LoadAlertsAsync();
        }

        private async Task InitAsync()
        {
            await LoadWarehousesAsync();
            await LoadStockAsync();
            await LoadAlertsAsync();
        }

        // -------- Data: warehouses --------
        private async Task LoadWarehousesAsync()
        {
            const string sql = @"SELECT ""WarehouseID"" as WarehouseId, ""Code"" as Code FROM ref.""Warehouse"" ORDER BY ""Code"";";
            var wh = await _session.Sql.QueryAsync<WhRow>(sql);
            var list = wh.ToList();

            // Добавим «Все склады»
            list.Insert(0, new WhRow { WarehouseId = null, Code = "— Все склады —" });

            _cbWh.DataSource = list.ToList();
            _cbWh.DisplayMember = "Code";
            _cbWh.ValueMember = "WarehouseId";

            _cbWhA.DataSource = list.ToList();
            _cbWhA.DisplayMember = "Code";
            _cbWhA.ValueMember = "WarehouseId";
        }

        // -------- Data: stock view --------
        private async Task LoadStockAsync()
        {
            try
            {
                Guid? wh = _cbWh.SelectedValue as Guid?;
                string? q = string.IsNullOrWhiteSpace(_tbSearch.Text) ? null : _tbSearch.Text.Trim();

                const string sql = @"
SELECT
  s.""WarehouseID""   as ""WarehouseId"",
  s.""WarehouseCode"" as ""WarehouseCode"",
  s.""PartID""        as ""PartId"",
  s.""SKU""           as ""SKU"",
  s.""PartName""      as ""PartName"",
  s.""QtyOnHand""     as ""QtyOnHand"",
  s.""QtyReserved""   as ""QtyReserved"",
  (s.""QtyOnHand"" - s.""QtyReserved"")::numeric(18,2) as ""QtyAvailable""
FROM rpt.""vw_InventoryOnDate"" s
WHERE (@wh IS NULL OR s.""WarehouseID"" = @wh)
  AND (@q IS NULL OR s.""SKU"" ILIKE '%'||@q||'%' OR s.""PartName"" ILIKE '%'||@q||'%')
ORDER BY s.""WarehouseCode"", s.""SKU"";";

                var rows = await _session.Sql.QueryAsync<StockRow>(sql, new { wh, q });
                _bsStock.DataSource = rows.ToList();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки остатков:\n" + ex.Message, "Склад", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // -------- Data: min stock alerts --------
        private async Task LoadAlertsAsync()
        {
            try
            {
                Guid? wh = _cbWhA.SelectedValue as Guid?;

                const string sql = @"
SELECT
  a.""WarehouseID""   as ""WarehouseId"",
  a.""WarehouseCode"" as ""WarehouseCode"",
  a.""PartID""        as ""PartId"",
  a.""SKU""           as ""SKU"",
  a.""PartName""      as ""PartName"",
  a.""QtyAvailable""  as ""QtyAvailable"",
  a.""MinStock""      as ""MinStock""
FROM rpt.""vw_MinStockAlerts"" a
WHERE (@wh IS NULL OR a.""WarehouseID"" = @wh)
ORDER BY a.""WarehouseCode"", a.""SKU"";";

                var rows = await _session.Sql.QueryAsync<AlertRow>(sql, new { wh });
                _bsAlerts.DataSource = rows.ToList();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки алертов:\n" + ex.Message, "Склад", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // -------- DTOs --------
        private sealed class WhRow
        {
            public Guid? WarehouseId { get; set; }
            public string Code { get; set; } = "";
        }

        private sealed class StockRow
        {
            public Guid WarehouseId { get; set; }
            public string WarehouseCode { get; set; } = "";
            public Guid PartId { get; set; }
            public string SKU { get; set; } = "";
            public string PartName { get; set; } = "";
            public decimal QtyOnHand { get; set; }
            public decimal QtyReserved { get; set; }
            public decimal QtyAvailable { get; set; }
        }

        private sealed class AlertRow
        {
            public Guid WarehouseId { get; set; }
            public string WarehouseCode { get; set; } = "";
            public Guid PartId { get; set; }
            public string SKU { get; set; } = "";
            public string PartName { get; set; } = "";
            public decimal QtyAvailable { get; set; }
            public decimal MinStock { get; set; }
        }
    }
}

