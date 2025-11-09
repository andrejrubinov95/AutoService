using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using AutoService.Data;
using MaterialSkin.Controls;

using AutoService.App.Utils;
using AutoService.App.Reports; // ReportApi

namespace AutoService.App.Forms.WorkOrders
{
    public sealed class WoEditorForm : MaterialForm
    {
        private readonly SessionContext _session;
        private readonly IWoRepository _woRepo;
        private readonly IRefRepository _refRepo;
        private readonly IInvRepository _invRepo;

        private Guid? _woId;                    // null => создаём новый
        private Guid? _currentCustomerId;       // для мастера счёта
        private string? _woNumber;              // для мастера счёта (заголовок)
        private DateTime? _woDate;              // для мастера счёта (заголовок)

        // === PrintPrefs ===
        private readonly PrintPrefs _printPrefs = PrintPrefs.Load();
        private const string FormKey = "WoEditorForm";
        private const string TplWOA4 = "WO_A4";
        private const string TplWOGIA4 = "WOGoodsIssue_A4";

        // -------------------- UI: Tabs --------------------
        private readonly MaterialTabControl _tabs = new() { Dock = DockStyle.Fill };
        private readonly TabPage _tabGeneral = new() { Text = "Общее" };
        private readonly TabPage _tabLabor = new() { Text = "Работы" };
        private readonly TabPage _tabParts = new() { Text = "Запчасти" };
        private readonly TabPage _tabAssgn = new() { Text = "Исполнители" };

        private readonly StatusStrip _status = new() { SizingGrip = false };
        private readonly ToolStripStatusLabel _stsInfo = new("—");

        // Footer buttons
        private readonly Panel _footer = new() { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(8) };
        private readonly MaterialButton _btnSave = new() { Text = "Сохранить", Dock = DockStyle.Right, Width = 120 };
        private readonly MaterialButton _btnPrint = new() { Text = "Печать…", Dock = DockStyle.Right, Width = 110 };
        private readonly MaterialButton _btnInvoice = new() { Text = "Счёт…", Dock = DockStyle.Right, Width = 110 };
        private readonly MaterialButton _btnConduct = new() { Text = "Провести", Dock = DockStyle.Right, Width = 120 };
        private readonly MaterialButton _btnUnconduct = new() { Text = "Отменить проведение", Dock = DockStyle.Right, Width = 200 };
        private readonly MaterialButton _btnClose = new() { Text = "Закрыть", Dock = DockStyle.Right, Width = 120 };

        // -------------------- General --------------------
        private readonly ComboBox _cbCustomer = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 350 };
        private readonly ComboBox _cbVehicle = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 350 };
        private readonly TextBox _tbMileage = new() { Width = 120 };
        private readonly ComboBox _cbStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
        private readonly TextBox _tbNotes = new() { Width = 500, Multiline = true, Height = 60 };
        private readonly Label _lblWOInfo = new() { AutoSize = true, ForeColor = Color.DimGray };

        // -------------------- Labor --------------------
        private readonly DataGridView _gridLabor = new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoGenerateColumns = false
        };
        private readonly BindingSource _bsLabor = new();
        private readonly TextBox _tbLaborSearch = new() { Width = 240, PlaceholderText = "Поиск услуги..." };
        private readonly NumericUpDown _numHours = new() { DecimalPlaces = 2, Increment = 0.5m, Minimum = 0.5m, Maximum = 100, Width = 100, Value = 1 };
        private readonly MaterialButton _btnAddLabor = new() { Text = "Добавить работу", Width = 160 };

        // -------------------- Parts --------------------
        private readonly DataGridView _gridParts = new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoGenerateColumns = false
        };
        private readonly BindingSource _bsParts = new();
        private readonly ComboBox _cbWh = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        private readonly TextBox _tbPartSearch = new() { Width = 240, PlaceholderText = "Поиск (SKU/Название)..." };
        private readonly NumericUpDown _numQty = new() { DecimalPlaces = 2, Increment = 1m, Minimum = 1m, Maximum = 10000m, Width = 100, Value = 1 };
        private readonly MaterialButton _btnAddPart = new() { Text = "Добавить запчасть", Width = 170 };

        // -------------------- Assignments --------------------
        private readonly DataGridView _gridAss = new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoGenerateColumns = true
        };
        private readonly BindingSource _bsAss = new();
        private readonly TextBox _tbEmpId = new() { Width = 320, PlaceholderText = "EmployeeID (GUID)" };
        private readonly TextBox _tbAssNotes = new() { Width = 240, PlaceholderText = "Заметка/роль (опц.)" };
        private readonly MaterialButton _btnAddAss = new() { Text = "Добавить исполнителя", Width = 190 };

        // Печать: контекстное меню
        private ContextMenuStrip? _printMenu;

        // -------------------- ctor --------------------
        public WoEditorForm(SessionContext session, Guid? woId = null)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _woId = woId;

            _woRepo = new WoRepository(_session.Sql);
            _refRepo = new RefRepository(_session.Sql);
            _invRepo = new InvRepository(_session.Sql);

            Text = "Наряд";
            MinimumSize = new Size(1100, 750);
            StartPosition = FormStartPosition.CenterParent;

            ThemeManager.Attach(this);
            BuildUi();
            WireEvents();

            Shown += async (_, __) => await InitAsync();
        }

        // -------------------- UI build --------------------
        private void BuildUi()
        {
            // Tabs
            _tabs.TabPages.AddRange(new[] { _tabGeneral, _tabLabor, _tabParts, _tabAssgn });
            Controls.Add(_tabs);

            // Footer (справа: Закрыть | Отменить проведение | Провести | Счёт… | Печать… | Сохранить)
            _footer.Controls.Add(_btnClose);
            _footer.Controls.Add(_btnUnconduct);
            _footer.Controls.Add(_btnConduct);
            _footer.Controls.Add(_btnInvoice);
            _footer.Controls.Add(_btnPrint);
            _footer.Controls.Add(_btnSave);
            Controls.Add(_footer);

            // Status
            _status.Items.Add(_stsInfo);
            Controls.Add(_status);

            BuildGeneralTab();
            BuildLaborTab();
            BuildPartsTab();
            BuildAssignTab();
        }

        private static Control Labeled(string label, Control ctl)
        {
            var p = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, Margin = new Padding(8), Padding = new Padding(0) };
            p.Controls.Add(new MaterialLabel { Text = label, AutoSize = true, Margin = new Padding(8, 10, 12, 0) });
            ctl.Margin = new Padding(0, 6, 8, 6);
            p.Controls.Add(ctl);
            return p;
        }

        private void BuildGeneralTab()
        {
            var host = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            host.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            host.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var row1 = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12) };
            _cbStatus.Items.AddRange(new object[] { "Draft", "InProgress", "Done", "Closed" });
            _cbStatus.SelectedIndex = 0;

            row1.Controls.Add(Labeled("Клиент", _cbCustomer));
            row1.Controls.Add(Labeled("ТС", _cbVehicle));
            row1.Controls.Add(Labeled("Пробег", _tbMileage));
            row1.Controls.Add(Labeled("Статус", _cbStatus));
            row1.Controls.Add(Labeled("Заметки", _tbNotes));

            var row2 = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(12) };
            row2.Controls.Add(_lblWOInfo);

            host.Controls.Add(row1, 0, 0);
            host.Controls.Add(row2, 0, 1);

            _tabGeneral.Controls.Add(host);
        }

        private void BuildLaborTab()
        {
            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(8) };
            top.Controls.Add(_tbLaborSearch);
            top.Controls.Add(new MaterialLabel { Text = "Часы:", AutoSize = true, Margin = new Padding(12, 12, 8, 8) });
            top.Controls.Add(_numHours);
            top.Controls.Add(_btnAddLabor);

            _gridLabor.DataSource = _bsLabor;
            _gridLabor.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "ServiceId", HeaderText = "ServiceID", Width = 140 });
            _gridLabor.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "QtyHours", HeaderText = "Часы", Width = 70 });
            _gridLabor.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "PricePerHour", HeaderText = "Цена/час", Width = 90, DefaultCellStyle = new DataGridViewCellStyle { Format = "N2", Alignment = DataGridViewContentAlignment.MiddleRight } });
            _gridLabor.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "DiscountPct", HeaderText = "Скидка %", Width = 80 });
            _gridLabor.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "LineTotal", HeaderText = "Сумма", Width = 90, DefaultCellStyle = new DataGridViewCellStyle { Format = "N2", Alignment = DataGridViewContentAlignment.MiddleRight } });

            var host = new Panel { Dock = DockStyle.Fill };
            host.Controls.Add(_gridLabor);
            host.Controls.Add(top);
            _tabLabor.Controls.Add(host);
        }

        private void BuildPartsTab()
        {
            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(8) };
            top.Controls.Add(new MaterialLabel { Text = "Склад:", AutoSize = true, Margin = new Padding(8, 12, 8, 8) });
            top.Controls.Add(_cbWh);
            top.Controls.Add(_tbPartSearch);
            top.Controls.Add(new MaterialLabel { Text = "Кол-во:", AutoSize = true, Margin = new Padding(12, 12, 8, 8) });
            top.Controls.Add(_numQty);
            top.Controls.Add(_btnAddPart);

            _gridParts.DataSource = _bsParts;
            _gridParts.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "WarehouseCode", HeaderText = "Склад", Width = 90 });
            _gridParts.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "SKU", HeaderText = "SKU", Width = 110 });
            _gridParts.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "PartName", HeaderText = "Наименование", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            _gridParts.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "QtyOnHand", HeaderText = "Доступно", Width = 90, DefaultCellStyle = new DataGridViewCellStyle { Format = "N2", Alignment = DataGridViewContentAlignment.MiddleRight } });
            _gridParts.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "QtyReserved", HeaderText = "Резерв", Width = 80, DefaultCellStyle = new DataGridViewCellStyle { Format = "N2", Alignment = DataGridViewContentAlignment.MiddleRight } });

            var host = new Panel { Dock = DockStyle.Fill };
            host.Controls.Add(_gridParts);
            host.Controls.Add(top);
            _tabParts.Controls.Add(host);
        }

        private void BuildAssignTab()
        {
            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(8) };
            top.Controls.Add(_tbEmpId);
            top.Controls.Add(_tbAssNotes);
            top.Controls.Add(_btnAddAss);

            _gridAss.DataSource = _bsAss;

            var host = new Panel { Dock = DockStyle.Fill };
            host.Controls.Add(_gridAss);
            host.Controls.Add(top);
            _tabAssgn.Controls.Add(host);
        }

        private void WireEvents()
        {
            _btnClose.Click += (_, __) => Close();

            _btnSave.Click += async (_, __) => await SaveGeneralAsync();
            _btnConduct.Click += async (_, __) => await ConductAsync();
            _btnUnconduct.Click += async (_, __) => await UnConductAsync();
            _btnInvoice.Click += async (_, __) => await OpenInvoiceWizardAsync();

            // Кнопка "Печать…"
            _btnPrint.Click += async (_, __) => await HandlePrintClickAsync();

            // ПКМ по кнопке — всегда меню
            _btnPrint.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) ShowPrintMenu(); };

            // Alt+Down по кнопке — меню
            _btnPrint.KeyDown += (_, e) =>
            {
                if (e.Alt && e.KeyCode == Keys.Down)
                {
                    ShowPrintMenu();
                    e.Handled = true;
                }
            };

            _cbCustomer.SelectedIndexChanged += async (_, __) =>
            {
                _currentCustomerId = (_cbCustomer.SelectedItem as CustomerDto)?.CustomerId;
                await ReloadVehiclesAsync();
                UpdateButtonsState();
            };

            _btnAddLabor.Click += async (_, __) => await AddLaborAsync();
            _btnAddPart.Click += async (_, __) => await AddPartAsync();
            _btnAddAss.Click += async (_, __) => await AddAssignmentAsync();

            _tbLaborSearch.TextChanged += async (_, __) => await LoadLaborListAsync();
            _tbPartSearch.TextChanged += async (_, __) => await LoadInventoryAsync();
            _cbWh.SelectedIndexChanged += async (_, __) => await LoadInventoryAsync();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);

            // Контекстное меню печати
            _printMenu = new ContextMenuStrip();

            _printMenu.Items.Add("Заказ-наряд (A4)", null, async (_, __) =>
            {
                if (_woId == null) return;
                await ReportApi.ShowWorkOrderA4Async(this, _session, _woId.Value);
                _printPrefs.SetLast(FormKey, TplWOA4);
            });

            _printMenu.Items.Add("Списание запчастей (A4)", null, async (_, __) =>
            {
                if (_woId == null) return;
                await ReportApi.ShowWOGoodsIssueAsync(this, _session, _woId.Value);
                _printPrefs.SetLast(FormKey, TplWOGIA4);
            });

            _printMenu.Items.Add(new ToolStripSeparator());

            // переключатель "Всегда спрашивать"
            var miAsk = new ToolStripMenuItem("Всегда спрашивать при печати") { CheckOnClick = true, Tag = "ask" };
            miAsk.CheckedChanged += (_, __) =>
            {
                if (miAsk.Checked) { ClearLastPrintChoice(); }
            };
            _printMenu.Opening += (_, __) =>
            {
                miAsk.Checked = string.IsNullOrWhiteSpace(_printPrefs.GetLast(FormKey));
            };
            _printMenu.Items.Add(miAsk);

            _printMenu.Items.Add(new ToolStripSeparator());

            _printMenu.Items.Add("Тестовый шаблон", null, async (_, __) =>
            {
                var title = $"Наряд {_woNumber ?? ""} от {(_woDate ?? DateTime.Today):dd.MM.yyyy}";
                await ReportApi.ShowTemplateAsync(this, "Hello", title, new { title, brand = ReportApi.Brand });
            });

            // Свяжем с кнопкой (ПКМ по кнопке покажет меню сам)
            _btnPrint.ContextMenuStrip = _printMenu;
        }

        private void ShowPrintMenu()
        {
            if (_printMenu == null) return;
            var pt = new Point(0, _btnPrint.Height);
            _printMenu.Show(_btnPrint, pt);
        }

        private void ClearLastPrintChoice()
        {
            _printPrefs.LastTemplateByForm.Remove(FormKey);
            _printPrefs.Save();
        }

        private async Task HandlePrintClickAsync()
        {
            if (_woId == null)
            {
                MessageBox.Show("Сначала сохраните наряд.", "Печать", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Ctrl + клик — всегда показать меню
            if ((Control.ModifierKeys & Keys.Control) == Keys.Control)
            {
                ShowPrintMenu();
                return;
            }

            var last = _printPrefs.GetLast(FormKey);
            if (!string.IsNullOrWhiteSpace(last))
            {
                try
                {
                    if (string.Equals(last, TplWOA4, StringComparison.OrdinalIgnoreCase))
                    {
                        await ReportApi.ShowWorkOrderA4Async(this, _session, _woId.Value);
                        return;
                    }
                    if (string.Equals(last, TplWOGIA4, StringComparison.OrdinalIgnoreCase))
                    {
                        await ReportApi.ShowWOGoodsIssueAsync(this, _session, _woId.Value);
                        return;
                    }

                    // неизвестный ключ — падаем в меню
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Ошибка печати: {ex.Message}\nВыберите другой шаблон.", "Печать", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }

            // нет сохранённого или неизвестный/ошибка — показать меню
            ShowPrintMenu();
        }

        // -------------------- Init --------------------
        private async Task InitAsync()
        {
            await LoadCustomersAsync();
            await LoadWarehousesAsync();

            if (_woId.HasValue)
            {
                await LoadWorkOrderAsync(_woId.Value);
            }
            else
            {
                _cbStatus.SelectedItem = "Draft";
                _lblWOInfo.Text = "Новый наряд (не сохранён)";
                _currentCustomerId = (_cbCustomer.SelectedItem as CustomerDto)?.CustomerId;
            }

            await LoadLaborListAsync();
            await LoadInventoryAsync();
            await LoadAssignmentsAsync();

            UpdateButtonsState();
        }

        private void UpdateButtonsState()
        {
            bool hasWO = _woId != null;
            bool canInvoice = hasWO && AccessGuard.IsAllowed(_session.Roles, new[] { "role_ar", "role_admin" });
            _btnInvoice.Enabled = canInvoice && _currentCustomerId.HasValue;

            _btnConduct.Enabled = hasWO;
            _btnUnconduct.Enabled = hasWO;
            _btnPrint.Enabled = hasWO; // печать доступна только для сохранённого наряда
        }

        // -------------------- General tab logic --------------------
        private async Task LoadCustomersAsync()
        {
            var rows = await _refRepo.GetCustomersAsync();
            _cbCustomer.DataSource = rows;
            _cbCustomer.DisplayMember = "Name";
            _cbCustomer.ValueMember = "CustomerId";
        }

        private async Task ReloadVehiclesAsync()
        {
            _cbVehicle.DataSource = null;
            if (_cbCustomer.SelectedItem is CustomerDto c)
            {
                const string sql = @"SELECT ""VehicleID"" as VehicleId, ""VIN"", ""PlateNumber"" FROM ref.""Vehicle"" WHERE ""CustomerID""=@id ORDER BY ""VIN"";";
                var rows = await _session.Sql.QueryAsync<VehicleDto>(sql, new { id = c.CustomerId });
                _cbVehicle.DataSource = rows.ToList();
                _cbVehicle.DisplayMember = "VIN";
                _cbVehicle.ValueMember = "VehicleId";
            }
        }

        private async Task LoadWorkOrderAsync(Guid wo)
        {
            const string sql = @"
SELECT w.""WOID"" as WoId, w.""WONumber"", w.""WODate"", w.""Status"",
       w.""CustomerID"" as CustomerId, w.""VehicleID"" as VehicleId,
       w.""MileageAtIn"" as MileageAtIn, w.""WarrantyFlag"" as WarrantyFlag, w.""Notes"" as Notes
FROM doc.""WorkOrder"" w
WHERE w.""WOID"" = @wo;";
            var dto = await _session.Sql.QuerySingleAsync<WorkOrderDto>(sql, new { wo });

            _woId = dto.WoId;
            _woNumber = dto.WONumber;
            _woDate = dto.WODate;
            _currentCustomerId = dto.CustomerId;

            // выбрать клиента и ТС
            if (_cbCustomer.DataSource is IEnumerable<CustomerDto> custs)
            {
                var curC = custs.FirstOrDefault(x => x.CustomerId == dto.CustomerId);
                if (curC != null) _cbCustomer.SelectedItem = curC;
            }
            await ReloadVehiclesAsync();
            if (_cbVehicle.DataSource is IEnumerable<VehicleDto> vlist)
            {
                var v = vlist.FirstOrDefault(x => x.VehicleId == dto.VehicleId);
                if (v != null) _cbVehicle.SelectedItem = v;
            }

            _tbMileage.Text = dto.MileageAtIn?.ToString() ?? "";
            _cbStatus.SelectedItem = dto.Status;
            _tbNotes.Text = dto.Notes;

            _lblWOInfo.Text = $"{dto.WONumber} от {dto.WODate:d} | Статус: {dto.Status}";
            await ReloadLinesAsync();

            UpdateButtonsState();
        }

        private async Task SaveGeneralAsync()
        {
            try
            {
                if (!(_cbCustomer.SelectedItem is CustomerDto c) || !(_cbVehicle.SelectedItem is VehicleDto v))
                {
                    MessageBox.Show("Выберите клиента и ТС.", "Наряд", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                _currentCustomerId = c.CustomerId;

                int? mileage = null;
                if (int.TryParse(_tbMileage.Text.Trim(), out var m) && m >= 0) mileage = m;

                if (_woId == null)
                {
                    // >>> Создание нового наряда ЧЕРЕЗ VIEW с INSTEAD OF-триггером
                    const string sqlIns = @"
INSERT INTO doc.""WorkOrder"" 
    (""CustomerID"", ""VehicleID"", ""WODate"", ""Status"", ""MileageAtIn"", ""WarrantyFlag"", ""Notes"")
VALUES 
    (@c, @v, @date, @st, @mil, @wflag, @n)
RETURNING ""WOID"", ""WONumber"", ""WODate"", ""Status"";";

                    var row = await _session.Sql.QuerySingleAsync<dynamic>(sqlIns, new
                    {
                        c = c.CustomerId,
                        v = v.VehicleId,
                        date = DateTime.Today,
                        st = _cbStatus.SelectedItem?.ToString(),
                        mil = mileage,
                        wflag = false,
                        n = _tbNotes.Text
                    });

                    _woId = (Guid)row.WOID;
                    _woNumber = (string)row.WONumber;
                    _woDate = (DateTime)row.WODate;

                    _lblWOInfo.Text = $"{_woNumber} от {_woDate:d} | Статус: {row.Status}";
                    MessageBox.Show("Наряд создан.", "Наряд", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    const string sql = @"
UPDATE doc.""WorkOrder""
SET ""Status""=@st, ""MileageAtIn""=@mil, ""Notes""=@n
WHERE ""WOID""=@wo;";
                    await _session.Sql.ExecuteAsync(sql, new { wo = _woId, st = _cbStatus.SelectedItem?.ToString(), mil = mileage, n = _tbNotes.Text });
                    MessageBox.Show("Сохранено.", "Наряд", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }

                await ReloadLinesAsync();
                UpdateButtonsState();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка сохранения: {ex.Message}", "Наряд", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // -------------------- Labor tab logic --------------------
        private async Task LoadLaborListAsync()
        {
            string q = string.IsNullOrWhiteSpace(_tbLaborSearch.Text) ? null : _tbLaborSearch.Text.Trim();
            _ = await _refRepo.GetServiceOperationsAsync(q); // каталог для диалога; в гриде показываем строки наряда
            await ReloadLaborGridAsync();
        }

        private async Task ReloadLaborGridAsync()
        {
            if (_woId == null) { _bsLabor.DataSource = Array.Empty<object>(); return; }

            const string sql = @"
SELECT ""WOLaborID"" as WOLaborId, ""WOID"" as WOId, ""ServiceID"" as ServiceId,
       ""QtyHours"", ""PricePerHour"", ""DiscountPct"", ""LineTotal"", ""Notes""
FROM doc.""WOLabor"" WHERE ""WOID""=@wo
ORDER BY ""WOLaborID"";";
            var rows = await _session.Sql.QueryAsync<WOLaborDto>(sql, new { wo = _woId });
            _bsLabor.DataSource = rows.ToList();
        }

        private async Task AddLaborAsync()
        {
            if (_woId == null)
            {
                MessageBox.Show("Сначала сохраните общий раздел (создайте наряд).", "Наряд", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var dlg = new ServicePickerDialog(_refRepo, _tbLaborSearch.Text);
            if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Selected != null)
            {
                var dto = new WoLaborCreate(
                    WOLaborId: null,
                    WOId: _woId.Value,
                    ServiceId: dlg.Selected.ServiceId,
                    QtyHours: _numHours.Value,
                    PricePerHour: null,    // берём из ref.price_get(...)
                    DiscountPct: 0,
                    Notes: null
                );

                await _woRepo.AddLaborAsync(dto);
                await ReloadLaborGridAsync();
            }
        }

        // -------------------- Parts tab logic --------------------
        private async Task LoadWarehousesAsync()
        {
            var wh = await _refRepo.GetWarehousesAsync();
            _cbWh.DataSource = wh;
            _cbWh.DisplayMember = "Code";
            _cbWh.ValueMember = "WarehouseId";
        }

        private async Task LoadInventoryAsync()
        {
            var whId = _cbWh.SelectedItem is WarehouseDto w ? w.WarehouseId : (Guid?)null;
            string q = string.IsNullOrWhiteSpace(_tbPartSearch.Text) ? null : _tbPartSearch.Text.Trim();
            var rows = await _invRepo.GetInventoryAsync(whId, q);
            _bsParts.DataSource = rows.ToList();
        }

        private async Task AddPartAsync()
        {
            if (_woId == null)
            {
                MessageBox.Show("Сначала сохраните общий раздел (создайте наряд).", "Наряд", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (_bsParts.Current is not InventoryRowDto invRow)
            {
                MessageBox.Show("Выберите позицию склада.", "Наряд", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var dto = new WoPartCreate(
                WOPartId: null,
                WOId: _woId.Value,
                PartId: invRow.PartId,
                WarehouseId: invRow.WarehouseId,
                QtyUsed: _numQty.Value,
                PricePerUnit: null, // БД возьмёт ref.price_get(...)
                DiscountPct: 0,
                Notes: null
            );

            await _woRepo.AddPartAsync(dto);
            // В этой вкладке показываем склад, а не строки документа — обновлять нечего
        }

        private async Task ReloadPartsGridAsync()
        {
            // Строки документа по запчастям в этом UI не отображаем.
            await Task.CompletedTask;
        }

        private async Task ReloadLinesAsync()
        {
            await ReloadLaborGridAsync();
            await ReloadPartsGridAsync();
            await LoadAssignmentsAsync();
        }

        // -------------------- Assignments tab logic --------------------
        private async Task LoadAssignmentsAsync()
        {
            if (_woId == null) { _bsAss.DataSource = Array.Empty<object>(); return; }

            const string sql = @"SELECT * FROM doc.""WOAssignment"" WHERE ""WOID""=@wo ORDER BY 1;";
            var rows = await _session.Sql.QueryAsync<dynamic>(sql, new { wo = _woId });
            _bsAss.DataSource = rows.ToList();
        }

        private async Task AddAssignmentAsync()
        {
            if (_woId == null)
            {
                MessageBox.Show("Сначала сохраните наряд.", "Наряд", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!Guid.TryParse(_tbEmpId.Text.Trim(), out var empId))
            {
                MessageBox.Show("EmployeeID должен быть GUID.", "Наряд", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            const string sql = @"
INSERT INTO doc.""WOAssignment"" (""WOAssignID"", ""WOID"", ""EmployeeID"", ""Notes"")
VALUES (gen_random_uuid(), @wo, @emp, @n);";
            await _session.Sql.ExecuteAsync(sql, new { wo = _woId, emp = empId, n = _tbAssNotes.Text });
            await LoadAssignmentsAsync();
        }

        // -------------------- Conduct/Unconduct --------------------
        private async Task ConductAsync()
        {
            if (_woId == null) { MessageBox.Show("Сначала сохраните наряд.", "Наряд", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }

            try
            {
                await _woRepo.ConductWOAsync(_woId.Value);
                await LoadWorkOrderAsync(_woId.Value);
                MessageBox.Show("Наряд проведён.", "Наряд", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Не удалось провести наряд:\n{ex.Message}", "Наряд", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task UnConductAsync()
        {
            if (_woId == null) { MessageBox.Show("Сначала сохраните наряд.", "Наряд", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }

            try
            {
                await _session.Sql.ExecuteAsync(
                    "SELECT doc.svc_cancel_workorder(@p_wo);",
                    new { p_wo = _woId!.Value });

                await LoadWorkOrderAsync(_woId.Value);
                MessageBox.Show("Проведение отменено.", "Наряд",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось отменить проведение:\n" + ex.Message,
                    "Наряд", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // -------------------- Invoice Wizard --------------------
        private async Task OpenInvoiceWizardAsync()
        {
            if (_woId == null)
            {
                MessageBox.Show("Сначала сохраните наряд.", "Счёт", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!_currentCustomerId.HasValue)
            {
                MessageBox.Show("Не выбран клиент.", "Счёт", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!AccessGuard.IsAllowed(_session.Roles, new[] { "role_ar", "role_admin" }))
            {
                MessageBox.Show("У вас нет прав для выставления счёта (нужна роль AR).", "Счёт", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var dlg = new WoInvoiceWizard(_session, _woId.Value, _currentCustomerId.Value, _woNumber, _woDate);
            if (dlg.ShowDialog(this) == DialogResult.OK && dlg.ResultInvoice != null)
            {
                MessageBox.Show($"Создан счёт {dlg.ResultInvoice.InvNumber} от {dlg.ResultInvoice.InvDate:d}\nСумма: {dlg.ResultInvoice.TotalAmount:N2}",
                    "Счёт", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            await Task.CompletedTask;
        }

        // -------------------- Вспомогательные диалоги --------------------
        private sealed class ServicePickerDialog : Form
        {
            private readonly IRefRepository _ref;
            private readonly TextBox _tbQ = new() { Width = 260 };
            private readonly DataGridView _grid = new() { Dock = DockStyle.Fill, ReadOnly = true, AutoGenerateColumns = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
            private readonly BindingSource _bs = new();
            public ServiceOperationDto? Selected { get; private set; }

            public ServicePickerDialog(IRefRepository refRepo, string? presetQuery)
            {
                _ref = refRepo;
                Text = "Выбор услуги";
                Width = 700; Height = 500; StartPosition = FormStartPosition.CenterParent;

                var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(8) };
                var btnFind = new AutoService.App.Controls.PrimaryButton { Text = "Найти", Width = 90 };
                top.Controls.Add(_tbQ);
                top.Controls.Add(btnFind);

                _grid.DataSource = _bs;
                _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Code", HeaderText = "Код", Width = 100 });
                _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Name", HeaderText = "Наименование", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
                _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "BasePrice", HeaderText = "Баз. цена", Width = 100, DefaultCellStyle = new DataGridViewCellStyle { Format = "N2", Alignment = DataGridViewContentAlignment.MiddleRight } });

                Controls.Add(_grid);
                Controls.Add(top);

                btnFind.Click += async (_, __) => await DoFindAsync();
                _grid.CellDoubleClick += async (_, __) => await ChooseAsync();

                _tbQ.Text = presetQuery ?? "";
                Shown += async (_, __) => await DoFindAsync();
            }

            private async Task DoFindAsync()
            {
                var q = string.IsNullOrWhiteSpace(_tbQ.Text) ? null : _tbQ.Text.Trim();
                var rows = await _ref.GetServiceOperationsAsync(q);
                _bs.DataSource = rows.ToList();
            }

            private async Task ChooseAsync()
            {
                if (_bs.Current is ServiceOperationDto row)
                {
                    Selected = row;
                    DialogResult = DialogResult.OK;
                    await Task.CompletedTask;
                    Close();
                }
            }

        }
    }
}
