using System;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MaterialSkin.Controls;

namespace AutoService.App.Forms.Admin
{
    /// <summary>
    /// Редактор НСИ (только для role_admin).
    /// Чтение: SELECT * FROM ref.vw_*
    /// Запись: ref.upsert_* / ref.delete_*  (StoredProcedure)
    /// Импорт: ref.io_import_pricelist(bytea)
    /// </summary>
    public sealed class NsiEditorForm : MaterialForm
    {
        private readonly SessionContext _session;

        private readonly MaterialTabControl _tabs = new() { Dock = DockStyle.Fill };
        private readonly TabPage _tabSrv = new() { Text = "Услуги" };
        private readonly TabPage _tabTax = new() { Text = "Ставки налога" };
        private readonly TabPage _tabPay = new() { Text = "Способы оплаты" };
        private readonly TabPage _tabPrice = new() { Text = "Прайс-лист" };
        private readonly TabPage _tabWh = new() { Text = "Склады" };
        private readonly TabPage _tabPart = new() { Text = "Номенклатура" };

        private GridBlock _srv, _tax, _pay, _price, _wh, _part;

        public NsiEditorForm(SessionContext session)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));

            if (!AccessGuard.IsAllowed(_session.Roles, new[] { "role_admin" }))
            {
                MessageBox.Show("Доступ только для администратора (role_admin).", "НСИ",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                throw new UnauthorizedAccessException("role_admin required");
            }

            Text = "Администрирование — НСИ";
            MinimumSize = new Size(1200, 760);
            StartPosition = FormStartPosition.CenterParent;

            ThemeManager.Attach(this);
            BuildUi();
            WireEvents();

            Shown += async (_, __) => await InitAsync();
        }

        private void BuildUi()
        {
            Controls.Add(_tabs);
            _tabs.TabPages.AddRange(new[] { _tabSrv, _tabTax, _tabPay, _tabPrice, _tabWh, _tabPart });

            _srv = new GridBlock("Добавить", "Изменить", "Удалить", null);
            _tax = new GridBlock("Добавить", "Изменить", "Удалить", null);
            _pay = new GridBlock("Добавить", "Изменить", "Удалить", null);
            _price = new GridBlock("Добавить", "Изменить", "Удалить", "Импорт CSV…");
            _wh = new GridBlock("Добавить", "Изменить", "Удалить", null);
            _part = new GridBlock("Добавить", "Изменить", "Удалить", null);

            _tabSrv.Controls.Add(_srv.Host);
            _tabTax.Controls.Add(_tax.Host);
            _tabPay.Controls.Add(_pay.Host);
            _tabPrice.Controls.Add(_price.Host);
            _tabWh.Controls.Add(_wh.Host);
            _tabPart.Controls.Add(_part.Host);

            _srv.Grid.AutoGenerateColumns = true;
            _tax.Grid.AutoGenerateColumns = true;
            _pay.Grid.AutoGenerateColumns = true;
            _price.Grid.AutoGenerateColumns = true;
            _wh.Grid.AutoGenerateColumns = true;
            _part.Grid.AutoGenerateColumns = true;
        }

        private void WireEvents()
        {
            _srv.BtnRefresh.Click += async (_, __) => await LoadServiceAsync();
            _tax.BtnRefresh.Click += async (_, __) => await LoadTaxAsync();
            _pay.BtnRefresh.Click += async (_, __) => await LoadPayAsync();
            _price.BtnRefresh.Click += async (_, __) => await LoadPriceAsync();
            _wh.BtnRefresh.Click += async (_, __) => await LoadWarehouseAsync();
            _part.BtnRefresh.Click += async (_, __) => await LoadPartAsync();

            _srv.BtnAdd.Click += async (_, __) => await AddOrEditServiceAsync(null);
            _srv.BtnEdit.Click += async (_, __) => await AddOrEditServiceAsync(CurrentId(_srv.Grid));
            _srv.BtnDelete.Click += async (_, __) => await DeleteAsync("ref.delete_serviceoperation", CurrentId(_srv.Grid));

            _tax.BtnAdd.Click += async (_, __) => await AddOrEditTaxAsync(null);
            _tax.BtnEdit.Click += async (_, __) => await AddOrEditTaxAsync(CurrentId(_tax.Grid));
            _tax.BtnDelete.Click += async (_, __) => await DeleteAsync("ref.delete_taxrate", CurrentId(_tax.Grid));

            _pay.BtnAdd.Click += async (_, __) => await AddOrEditPayAsync(null);
            _pay.BtnEdit.Click += async (_, __) => await AddOrEditPayAsync(CurrentId(_pay.Grid));
            _pay.BtnDelete.Click += async (_, __) => await DeleteAsync("ref.delete_paymentmethod", CurrentId(_pay.Grid));

            _price.BtnAdd.Click += async (_, __) => await AddOrEditPriceAsync(null);
            _price.BtnEdit.Click += async (_, __) => await AddOrEditPriceAsync(CurrentId(_price.Grid));
            _price.BtnDelete.Click += async (_, __) => await DeleteAsync("ref.delete_pricelist", CurrentId(_price.Grid));
            if (_price.BtnExtra != null) _price.BtnExtra.Click += async (_, __) => await ImportPriceCsvAsync();

            _wh.BtnAdd.Click += async (_, __) => await AddOrEditWhAsync(null);
            _wh.BtnEdit.Click += async (_, __) => await AddOrEditWhAsync(CurrentId(_wh.Grid));
            _wh.BtnDelete.Click += async (_, __) => await DeleteAsync("ref.delete_warehouse", CurrentId(_wh.Grid));

            _part.BtnAdd.Click += async (_, __) => await AddOrEditPartAsync(null);
            _part.BtnEdit.Click += async (_, __) => await AddOrEditPartAsync(CurrentId(_part.Grid));
            _part.BtnDelete.Click += async (_, __) => await DeleteAsync("ref.delete_part", CurrentId(_part.Grid));
        }

        private async Task InitAsync()
        {
            await LoadServiceAsync();
            await LoadTaxAsync();
            await LoadPayAsync();
            await LoadPriceAsync();
            await LoadWarehouseAsync();
            await LoadPartAsync();
        }

        // ------------ Loaders ------------
        private async Task LoadServiceAsync()
        {
            try
            {
                const string sql = @"SELECT * FROM ref.""vw_ServiceOperation"" ORDER BY ""Code"", ""Name"";";
                var rows = await _session.Sql.QueryAsync<dynamic>(sql);
                _srv.Grid.DataSource = rows.ToList();
            }
            catch (Exception ex) { ShowLoadError("Услуги", ex); }
        }

        private async Task LoadTaxAsync()
        {
            try
            {
                const string sql = @"SELECT * FROM ref.""vw_TaxRate"" ORDER BY ""Name"";";
                var rows = await _session.Sql.QueryAsync<dynamic>(sql);
                _tax.Grid.DataSource = rows.ToList();
            }
            catch (Exception ex) { ShowLoadError("Ставки налога", ex); }
        }

        private async Task LoadPayAsync()
        {
            try
            {
                const string sql = @"SELECT * FROM ref.""vw_PaymentMethod"" ORDER BY ""Name"";";
                var rows = await _session.Sql.QueryAsync<dynamic>(sql);
                _pay.Grid.DataSource = rows.ToList();
            }
            catch (Exception ex) { ShowLoadError("Способы оплаты", ex); }
        }

        private async Task LoadPriceAsync()
        {
            try
            {
                const string sql = @"SELECT * FROM ref.""vw_PriceList"" ORDER BY ""ItemType"", ""ValidFrom"" DESC;";
                var rows = await _session.Sql.QueryAsync<dynamic>(sql);
                _price.Grid.DataSource = rows.ToList();
            }
            catch (Exception ex) { ShowLoadError("Прайс-лист", ex); }
        }

        private async Task LoadWarehouseAsync()
        {
            try
            {
                const string sql = @"SELECT * FROM ref.""vw_Warehouse"" ORDER BY ""Code"";";
                var rows = await _session.Sql.QueryAsync<dynamic>(sql);
                _wh.Grid.DataSource = rows.ToList();
            }
            catch (Exception ex) { ShowLoadError("Склады", ex); }
        }

        private async Task LoadPartAsync()
        {
            try
            {
                const string sql = @"SELECT * FROM ref.""vw_Part"" ORDER BY ""SKU"";";
                var rows = await _session.Sql.QueryAsync<dynamic>(sql);
                _part.Grid.DataSource = rows.ToList();
            }
            catch (Exception ex) { ShowLoadError("Номенклатура", ex); }
        }

        // ------------ Add/Edit via procs ------------
        private async Task AddOrEditServiceAsync(Guid? id)
        {
            var dlg = new ServiceDialog();
            if (id != null)
            {
                var row = CurrentDynamic(_srv.Grid);
                dlg.SetInitial(
                    code: row?.Code,
                    name: row?.Name,
                    basePrice: TryDec(row?.BasePrice),
                    defaultTaxRateId: TryGuid(row?.DefaultTaxRateID));
            }

            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                var p = new
                {
                    p_serviceid = id,
                    p_code = dlg.Code,
                    p_name = dlg.ServiceName,
                    p_baseprice = dlg.BasePrice,
                    p_taxrate = dlg.DefaultTaxRateId
                };
                var newId = await _session.Sql.QuerySingleAsync<Guid>(
                    "ref.upsert_serviceoperation", p, commandType: CommandType.StoredProcedure);
                await LoadServiceAsync();
                SelectById(_srv.Grid, newId);
            }
            catch (Exception ex) { ShowProcError("Сохранение услуги", ex); }
        }

        private async Task AddOrEditTaxAsync(Guid? id)
        {
            var dlg = new SimpleTwoFieldsDialog("Наименование", "Ставка, %");
            if (id != null)
            {
                var row = CurrentDynamic(_tax.Grid);
                dlg.SetInitial(row?.Name, FormatDec(row?.RatePct));
            }
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                var p = new { p_taxrateid = id, p_name = dlg.Field1, p_ratepct = TryDec(dlg.Field2) };
                var newId = await _session.Sql.QuerySingleAsync<Guid>(
                    "ref.upsert_taxrate", p, commandType: CommandType.StoredProcedure);
                await LoadTaxAsync();
                SelectById(_tax.Grid, newId);
            }
            catch (Exception ex) { ShowProcError("Сохранение ставки налога", ex); }
        }

        private async Task AddOrEditPayAsync(Guid? id)
        {
            var dlg = new SimpleOneFieldDialog("Наименование способа оплаты");
            if (id != null)
            {
                var row = CurrentDynamic(_pay.Grid);
                dlg.SetInitial(row?.Name);
            }
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                var p = new { p_paymentmethodid = id, p_name = dlg.ValueText };
                var newId = await _session.Sql.QuerySingleAsync<Guid>(
                    "ref.upsert_paymentmethod", p, commandType: CommandType.StoredProcedure);
                await LoadPayAsync();
                SelectById(_pay.Grid, newId);
            }
            catch (Exception ex) { ShowProcError("Сохранение способа оплаты", ex); }
        }

        private async Task AddOrEditPriceAsync(Guid? id)
        {
            var dlg = new PriceDialog();
            if (id != null)
            {
                var r = CurrentDynamic(_price.Grid);
                dlg.SetInitial(
                    itemType: r?.ItemType,
                    serviceId: TryGuid(r?.ServiceID),
                    partId: TryGuid(r?.PartID),
                    price: TryDec(r?.Price),
                    validFrom: TryDate(r?.ValidFrom) ?? DateTime.Today,
                    validTo: TryDate(r?.ValidTo));
            }
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                var p = new
                {
                    p_pricelistid = id,
                    p_itemtype = dlg.ItemType,
                    p_serviceid = dlg.ServiceId,
                    p_partid = dlg.PartId,
                    p_price = dlg.Price,
                    p_validfrom = dlg.ValidFrom,
                    p_validto = dlg.ValidTo
                };
                var newId = await _session.Sql.QuerySingleAsync<Guid>(
                    "ref.upsert_pricelist", p, commandType: CommandType.StoredProcedure);
                await LoadPriceAsync();
                SelectById(_price.Grid, newId);
            }
            catch (Exception ex) { ShowProcError("Сохранение записи прайс-листа", ex); }
        }

        private async Task AddOrEditWhAsync(Guid? id)
        {
            var dlg = new WarehouseDialog();
            if (id != null)
            {
                var r = CurrentDynamic(_wh.Grid);
                dlg.SetInitial(code: r?.Code, name: r?.Name);
            }
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                var p = new { p_warehouseid = id, p_code = dlg.Code, p_name = dlg.Name };
                var newId = await _session.Sql.QuerySingleAsync<Guid>(
                    "ref.upsert_warehouse", p, commandType: CommandType.StoredProcedure);
                await LoadWarehouseAsync();
                SelectById(_wh.Grid, newId);
            }
            catch (Exception ex) { ShowProcError("Сохранение склада", ex); }
        }

        private async Task AddOrEditPartAsync(Guid? id)
        {
            var dlg = new PartDialog();
            if (id != null)
            {
                var r = CurrentDynamic(_part.Grid);
                dlg.SetInitial(sku: r?.SKU, name: r?.PartName, unit: r?.UOM, minStock: TryDec(r?.MinStock));
            }
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                var p = new
                {
                    p_partid = id,
                    p_sku = dlg.SKU,
                    p_name = dlg.PartName,
                    p_uom = dlg.UOM,
                    p_minstock = dlg.MinStock
                };
                var newId = await _session.Sql.QuerySingleAsync<Guid>(
                    "ref.upsert_part", p, commandType: CommandType.StoredProcedure);
                await LoadPartAsync();
                SelectById(_part.Grid, newId);
            }
            catch (Exception ex) { ShowProcError("Сохранение номенклатуры", ex); }
        }

        // ------------ Delete via procs ------------
        private async Task DeleteAsync(string procName, Guid? id)
        {
            if (id == null) return;
            if (MessageBox.Show("Удалить запись?", "Удаление", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            try
            {
                await _session.Sql.ExecuteProcAsync(procName, new { p_id = id });
                if (_tabs.SelectedTab == _tabSrv) await LoadServiceAsync();
                else if (_tabs.SelectedTab == _tabTax) await LoadTaxAsync();
                else if (_tabs.SelectedTab == _tabPay) await LoadPayAsync();
                else if (_tabs.SelectedTab == _tabPrice) await LoadPriceAsync();
                else if (_tabs.SelectedTab == _tabWh) await LoadWarehouseAsync();
                else if (_tabs.SelectedTab == _tabPart) await LoadPartAsync();
            }
            catch (Exception ex) { ShowProcError("Удаление", ex); }
        }

        // ------------ Import Price CSV ------------
        private async Task ImportPriceCsvAsync()
        {
            using var ofd = new OpenFileDialog
            {
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                Title = "Импорт прайс-листа (CSV)"
            };
            if (ofd.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                var bytes = await File.ReadAllBytesAsync(ofd.FileName);
                var rows = await _session.Sql.QuerySingleAsync<int>(
                    "ref.io_import_pricelist", new { p_csv = bytes }, commandType: CommandType.StoredProcedure);
                MessageBox.Show($"Импорт выполнен. Загружено строк: {rows}.", "Импорт прайса",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                await LoadPriceAsync();
            }
            catch (Exception ex) { ShowProcError("Импорт прайса", ex); }
        }

        // ------------ Helpers ------------
        private static Guid? CurrentId(DataGridView grid)
        {
            if (grid.CurrentRow?.DataBoundItem == null) return null;
            var obj = grid.CurrentRow.DataBoundItem;
            var t = obj.GetType();

            string[] candidates = { "ServiceID", "TaxRateID", "PaymentMethodID", "PriceListID", "WarehouseID", "PartID", "Id", "ID" };
            foreach (var name in candidates)
            {
                var p = t.GetProperty(name);
                if (p != null)
                {
                    var v = p.GetValue(obj);
                    if (v is Guid g) return g;
                    if (Guid.TryParse(v?.ToString(), out var g2)) return g2;
                }
            }
            return null;
        }

        private static dynamic? CurrentDynamic(DataGridView grid) => grid.CurrentRow?.DataBoundItem;

        private static decimal? TryDec(object? v)
        {
            if (v == null) return null;
            if (v is decimal d) return d;
            if (decimal.TryParse(v.ToString(), out var x)) return x;
            return null;
        }

        private static Guid? TryGuid(object? v)
        {
            if (v == null) return null;
            if (v is Guid g) return g;
            if (Guid.TryParse(v.ToString(), out var x)) return x;
            return null;
        }

        private static DateTime? TryDate(object? v)
        {
            if (v == null) return null;
            if (v is DateTime dt) return dt;
            if (DateTime.TryParse(v.ToString(), out var x)) return x;
            return null;
        }

        private static string FormatDec(object? v) => TryDec(v)?.ToString() ?? "";

        private static void SelectById(DataGridView grid, Guid id)
        {
            foreach (DataGridViewRow r in grid.Rows)
            {
                if (r.DataBoundItem == null) continue;
                var obj = r.DataBoundItem;
                var t = obj.GetType();

                string[] candidates = { "ServiceID", "TaxRateID", "PaymentMethodID", "PriceListID", "WarehouseID", "PartID", "Id", "ID" };
                foreach (var name in candidates)
                {
                    var p = t.GetProperty(name);
                    if (p != null)
                    {
                        var v = p.GetValue(obj);
                        if (v is Guid g && g == id) { r.Selected = true; grid.CurrentCell = r.Cells[0]; return; }
                        if (Guid.TryParse(v?.ToString(), out var g2) && g2 == id) { r.Selected = true; grid.CurrentCell = r.Cells[0]; return; }
                    }
                }
            }
        }

        private static void ShowLoadError(string block, Exception ex) =>
            MessageBox.Show($"Ошибка загрузки [{block}]:\n{ex.Message}", "НСИ", MessageBoxButtons.OK, MessageBoxIcon.Error);

        private static void ShowProcError(string action, Exception ex) =>
            MessageBox.Show($"{action} не выполнено:\n{ex.Message}", "НСИ", MessageBoxButtons.OK, MessageBoxIcon.Error);

        // ------------ Inner UI block ------------
        private sealed class GridBlock
        {
            public Panel Host { get; }
            public Panel Top { get; }
            public Button BtnRefresh { get; }
            public Button BtnAdd { get; }
            public Button BtnEdit { get; }
            public Button BtnDelete { get; }
            public Button? BtnExtra { get; }
            public DataGridView Grid { get; }

            public GridBlock(string addText, string editText, string delText, string? extraText)
            {
                Host = new Panel { Dock = DockStyle.Fill };
                Top = new Panel { Dock = DockStyle.Top, Height = 52, Padding = new Padding(8) };

                BtnRefresh = new AutoService.App.Controls.PrimaryButton { Text = "Обновить", Width = 110 };
                BtnAdd = new AutoService.App.Controls.PrimaryButton { Text = addText, Width = 110 };
                BtnEdit = new AutoService.App.Controls.PrimaryButton { Text = editText, Width = 110 };
                BtnDelete = new AutoService.App.Controls.DangerButton { Text = delText, Width = 110 };
                BtnExtra = extraText == null ? null : new AutoService.App.Controls.PrimaryButton { Text = extraText, Width = 140 };

                var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
                bar.Controls.Add(BtnRefresh);
                bar.Controls.Add(BtnAdd);
                bar.Controls.Add(BtnEdit);
                bar.Controls.Add(BtnDelete);
                if (BtnExtra != null) bar.Controls.Add(BtnExtra);
                Top.Controls.Add(bar);

                Grid = new DataGridView
                {
                    Dock = DockStyle.Fill,
                    ReadOnly = true,
                    AllowUserToAddRows = false,
                    AutoGenerateColumns = true,
                    SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                    MultiSelect = false
                };

                Host.Controls.Add(Grid);
                Host.Controls.Add(Top);
            }
        }

        // ------------ Simple dialogs ------------
        private sealed class ServiceDialog : Form
        {
            private readonly TextBox _tbCode = new() { Width = 160 };
            private readonly TextBox _tbName = new() { Width = 420 };
            private readonly NumericUpDown _numPrice = new() { DecimalPlaces = 2, Increment = 50, Maximum = 100000000m, Width = 160 };
            private readonly TextBox _tbTaxRate = new() { Width = 360, PlaceholderText = "TaxRateID (UUID, опционально)" };

            public string Code => _tbCode.Text.Trim();
            public string ServiceName => _tbName.Text.Trim();
            public decimal? BasePrice => _numPrice.Value;
            public Guid? DefaultTaxRateId => Guid.TryParse(_tbTaxRate.Text.Trim(), out var g) ? g : null;

            public ServiceDialog()
            {
                Text = "Услуга";
                StartPosition = FormStartPosition.CenterParent;
                Width = 720; Height = 240; FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false; MinimizeBox = false;

                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12) };
                t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

                void Row(string label, Control ctl)
                {
                    t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    t.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 8, 8, 0) });
                    ctl.Margin = new Padding(0, 4, 0, 4);
                    t.Controls.Add(ctl);
                }

                Row("Код", _tbCode);
                Row("Наименование", _tbName);
                Row("Базовая цена", _numPrice);
                Row("TaxRateID", _tbTaxRate);

                var ok = new AutoService.App.Controls.PrimaryButton { Text = "OK", DialogResult = DialogResult.OK, Width = 100 };
                var cancel = new AutoService.App.Controls.DangerButton { Text = "Отмена", DialogResult = DialogResult.Cancel, Width = 100 };
                var panel = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 44, Padding = new Padding(12) };
                panel.Controls.Add(ok); panel.Controls.Add(cancel);

                Controls.Add(panel);
                Controls.Add(t);
            }

            public void SetInitial(string? code, string? name, decimal? basePrice, Guid? defaultTaxRateId)
            {
                _tbCode.Text = code ?? "";
                _tbName.Text = name ?? "";
                if (basePrice != null) _numPrice.Value = basePrice.Value;
                _tbTaxRate.Text = defaultTaxRateId?.ToString() ?? "";
            }
        }

        private sealed class SimpleTwoFieldsDialog : Form
        {
            private readonly TextBox _tb1 = new() { Width = 420 };
            private readonly TextBox _tb2 = new() { Width = 160 };

            public string Field1 => _tb1.Text.Trim();
            public string Field2 => _tb2.Text.Trim();

            public SimpleTwoFieldsDialog(string label1, string label2)
            {
                Text = "Редактирование";
                StartPosition = FormStartPosition.CenterParent;
                Width = 640; Height = 220; FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false; MinimizeBox = false;

                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12) };
                t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

                void Row(string label, Control ctl)
                {
                    t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    t.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 8, 8, 0) });
                    ctl.Margin = new Padding(0, 4, 0, 4);
                    t.Controls.Add(ctl);
                }

                Row(label1, _tb1);
                Row(label2, _tb2);

                var ok = new AutoService.App.Controls.PrimaryButton { Text = "OK", DialogResult = DialogResult.OK, Width = 100 };
                var cancel = new AutoService.App.Controls.DangerButton { Text = "Отмена", DialogResult = DialogResult.Cancel, Width = 100 };
                var panel = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 44, Padding = new Padding(12) };
                panel.Controls.Add(ok); panel.Controls.Add(cancel);

                Controls.Add(panel);
                Controls.Add(t);
            }

            public void SetInitial(string? v1, string? v2)
            {
                _tb1.Text = v1 ?? "";
                _tb2.Text = v2 ?? "";
            }
        }

        private sealed class SimpleOneFieldDialog : Form
        {
            private readonly TextBox _tb = new() { Width = 420 };
            public string ValueText => _tb.Text.Trim();

            public SimpleOneFieldDialog(string label)
            {
                Text = "Редактирование";
                StartPosition = FormStartPosition.CenterParent;
                Width = 640; Height = 180; FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false; MinimizeBox = false;

                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12) };
                t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

                t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                t.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 8, 8, 0) });
                _tb.Margin = new Padding(0, 4, 0, 4);
                t.Controls.Add(_tb);

                var ok = new AutoService.App.Controls.PrimaryButton { Text = "OK", DialogResult = DialogResult.OK, Width = 100 };
                var cancel = new AutoService.App.Controls.DangerButton { Text = "Отмена", DialogResult = DialogResult.Cancel, Width = 100 };
                var panel = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 44, Padding = new Padding(12) };
                panel.Controls.Add(ok); panel.Controls.Add(cancel);

                Controls.Add(panel);
                Controls.Add(t);
            }

            public void SetInitial(string? v) => _tb.Text = v ?? "";
        }

        private sealed class PriceDialog : Form
        {
            private readonly ComboBox _cbType = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
            private readonly TextBox _tbServId = new() { Width = 320, PlaceholderText = "ServiceID (UUID, если тип Service)" };
            private readonly TextBox _tbPartId = new() { Width = 320, PlaceholderText = "PartID (UUID, если тип Part)" };
            private readonly NumericUpDown _numPrice = new() { DecimalPlaces = 2, Increment = 10, Maximum = 100000000m, Width = 160 };
            private readonly DateTimePicker _dtFrom = new() { Format = DateTimePickerFormat.Short, Width = 120 };
            private readonly DateTimePicker _dtTo = new() { Format = DateTimePickerFormat.Short, Width = 120, ShowCheckBox = true };

            public string ItemType => _cbType.SelectedItem?.ToString() ?? "Service";
            public Guid? ServiceId => ItemType == "Service" && Guid.TryParse(_tbServId.Text.Trim(), out var g) ? g : (Guid?)null;
            public Guid? PartId => ItemType == "Part" && Guid.TryParse(_tbPartId.Text.Trim(), out var g) ? g : (Guid?)null;
            public decimal Price => _numPrice.Value;
            public DateTime ValidFrom => _dtFrom.Value.Date;
            public DateTime? ValidTo => _dtTo.Checked ? _dtTo.Value.Date : null;

            public PriceDialog()
            {
                Text = "Прайс-лист: запись";
                StartPosition = FormStartPosition.CenterParent;
                Width = 760; Height = 280; FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false; MinimizeBox = false;

                _cbType.Items.AddRange(new object[] { "Service", "Part" });
                _cbType.SelectedIndex = 0;

                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12) };
                t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

                void Row(string label, Control ctl)
                {
                    t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    t.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 8, 8, 0) });
                    ctl.Margin = new Padding(0, 4, 0, 4);
                    t.Controls.Add(ctl);
                }

                Row("Тип позиции", _cbType);
                Row("ServiceID", _tbServId);
                Row("PartID", _tbPartId);
                Row("Цена", _numPrice);
                Row("Действует с", _dtFrom);
                Row("Действует по", _dtTo);

                var ok = new AutoService.App.Controls.PrimaryButton { Text = "OK", DialogResult = DialogResult.OK, Width = 100 };
                var cancel = new AutoService.App.Controls.DangerButton { Text = "Отмена", DialogResult = DialogResult.Cancel, Width = 100 };
                var panel = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 44, Padding = new Padding(12) };
                panel.Controls.Add(ok); panel.Controls.Add(cancel);

                Controls.Add(panel);
                Controls.Add(t);
            }

            public void SetInitial(string? itemType, Guid? serviceId, Guid? partId, decimal? price, DateTime validFrom, DateTime? validTo)
            {
                _cbType.SelectedItem = string.IsNullOrEmpty(itemType) ? "Service" : itemType;
                _tbServId.Text = serviceId?.ToString() ?? "";
                _tbPartId.Text = partId?.ToString() ?? "";
                if (price != null) _numPrice.Value = price.Value;
                _dtFrom.Value = validFrom;
                if (validTo != null) { _dtTo.Checked = true; _dtTo.Value = validTo.Value; } else { _dtTo.Checked = false; }
            }
        }

        private sealed class WarehouseDialog : Form
        {
            private readonly TextBox _tbCode = new() { Width = 140 };
            private readonly TextBox _tbName = new() { Width = 360 };

            public string Code => _tbCode.Text.Trim();
            public string Name => _tbName.Text.Trim();

            public WarehouseDialog()
            {
                Text = "Склад";
                StartPosition = FormStartPosition.CenterParent;
                Width = 560; Height = 200; FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false; MinimizeBox = false;

                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12) };
                t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

                void Row(string label, Control ctl)
                {
                    t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    t.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 8, 8, 0) });
                    ctl.Margin = new Padding(0, 4, 0, 4);
                    t.Controls.Add(ctl);
                }

                Row("Код", _tbCode);
                Row("Наименование", _tbName);

                var ok = new AutoService.App.Controls.PrimaryButton { Text = "OK", DialogResult = DialogResult.OK, Width = 100 };
                var cancel = new AutoService.App.Controls.DangerButton { Text = "Отмена", DialogResult = DialogResult.Cancel, Width = 100 };
                var panel = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 44, Padding = new Padding(12) };
                panel.Controls.Add(ok); panel.Controls.Add(cancel);

                Controls.Add(panel);
                Controls.Add(t);
            }

            public void SetInitial(string? code, string? name)
            {
                _tbCode.Text = code ?? "";
                _tbName.Text = name ?? "";
            }
        }

        private sealed class PartDialog : Form
        {
            private readonly TextBox _tbSku = new() { Width = 180 };
            private readonly TextBox _tbName = new() { Width = 420 };
            private readonly TextBox _tbUom = new() { Width = 120, Text = "pcs" };
            private readonly NumericUpDown _numMin = new() { DecimalPlaces = 2, Increment = 1, Maximum = 1000000m, Width = 140 };

            public string SKU => _tbSku.Text.Trim();
            public string PartName => _tbName.Text.Trim();
            public string UOM => _tbUom.Text.Trim();
            public decimal? MinStock => _numMin.Value;

            public PartDialog()
            {
                Text = "Номенклатура";
                StartPosition = FormStartPosition.CenterParent;
                Width = 720; Height = 240; FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false; MinimizeBox = false;

                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12) };
                t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

                void Row(string label, Control ctl)
                {
                    t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    t.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 8, 8, 0) });
                    ctl.Margin = new Padding(0, 4, 0, 4);
                    t.Controls.Add(ctl);
                }

                Row("SKU", _tbSku);
                Row("Наименование", _tbName);
                Row("Ед. изм.", _tbUom);
                Row("Мин. запас", _numMin);

                var ok = new AutoService.App.Controls.PrimaryButton { Text = "OK", DialogResult = DialogResult.OK, Width = 100 };
                var cancel = new AutoService.App.Controls.DangerButton { Text = "Отмена", DialogResult = DialogResult.Cancel, Width = 100 };
                var panel = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 44, Padding = new Padding(12) };
                panel.Controls.Add(ok); panel.Controls.Add(cancel);

                Controls.Add(panel);
                Controls.Add(t);
            }

            public void SetInitial(string? sku, string? name, string? unit, decimal? minStock)
            {
                _tbSku.Text = sku ?? "";
                _tbName.Text = name ?? "";
                _tbUom.Text = unit ?? "pcs";
                if (minStock != null) _numMin.Value = minStock.Value;
            }
        }
    }
}
