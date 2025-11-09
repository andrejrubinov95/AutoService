using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MaterialSkin.Controls;

using AutoService.App.Utils;
using AutoService.App.Reports; // ReportApi

namespace AutoService.App.Forms.Sales
{
    public sealed class CustomerInvoiceForm : MaterialForm
    {
        private readonly SessionContext _session;
        private readonly bool _canEdit;
        private readonly Guid _invoiceId;

        // === PrintPrefs (п.19) ===
        private readonly PrintPrefs _printPrefs = PrintPrefs.Load();
        private const string FormKey = "CustomerInvoiceForm";
        private const string TplA4 = "Invoice_A4";
        private const string Tpl80 = "Invoice_80mm";

        // ---- UI ----
        private readonly MaterialTabControl _tabs = new() { Dock = DockStyle.Fill };
        private readonly TabPage _tabHeader = new() { Text = "Счёт" };
        private readonly TabPage _tabDetails = new() { Text = "Состав (из наряда)" };

        private readonly Panel _footer = new() { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(8) };
        private readonly MaterialButton _btnSave = new() { Text = "Сохранить", Width = 120 };
        private readonly MaterialButton _btnClose = new() { Text = "Закрыть", Width = 120 };

        // ---- Печать ----
        private readonly MaterialButton _btnPrint = new() { Text = "Печать…", Width = 120 };
        private readonly ContextMenuStrip _menuPrint = new();
        private readonly ToolStripMenuItem _miPrintA4 = new("A4");
        private readonly ToolStripMenuItem _miPrint80 = new("80 мм");

        // Header
        private readonly TextBox _tbNumber = new() { Width = 160 };
        private readonly DateTimePicker _dtDate = new() { Format = DateTimePickerFormat.Short, Width = 120 };
        private readonly ComboBox _cbStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
        private readonly ComboBox _cbCustomer = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 360, Enabled = false };
        private readonly TextBox _tbNotes = new() { Width = 520, PlaceholderText = "Примечание (необязательно)" };
        private readonly Label _lblTotals = new() { AutoSize = true, ForeColor = Color.DimGray, Padding = new Padding(0, 6, 0, 0) };
        private readonly LinkLabel _lnkWO = new() { AutoSize = true, Text = "Открыть наряд…" };

        // Details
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

        // Cache
        private Guid? _woId;

        public CustomerInvoiceForm(SessionContext session, Guid customerInvoiceId)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _invoiceId = customerInvoiceId;
            _canEdit = AccessGuard.IsAllowed(_session.Roles, new[] { "role_ar", "role_admin" });

            Text = "Счёт клиенту";
            MinimumSize = new Size(1000, 650);
            StartPosition = FormStartPosition.CenterParent;

            ThemeManager.Attach(this);
            BuildUi();
            WireEvents();

            Shown += async (_, __) => await InitAsync();
        }

        private static DataGridViewCellStyle NumRight() =>
            new() { Alignment = DataGridViewContentAlignment.MiddleRight, Format = "N2" };

        private void BuildUi()
        {
            // --- вкладки ---
            Controls.Add(_tabs);
            _tabs.TabPages.AddRange(new[] { _tabHeader, _tabDetails });

            // --- футер с кнопками (правый стэк) ---
            _footer.Padding = new Padding(8, 8, 12, 8);
            var btnBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            _btnClose.Margin = new Padding(8, 8, 0, 8);
            _btnSave.Margin = new Padding(8, 8, 0, 8);
            _btnPrint.Margin = new Padding(8, 8, 0, 8);

            btnBar.Controls.AddRange(new Control[] { _btnClose, _btnSave, _btnPrint });
            _footer.Controls.Add(btnBar);
            Controls.Add(_footer); // добавляем после _tabs, чтобы Dock=Bottom отработал корректно

            // --- контекстное меню печати ---
            _menuPrint.Items.AddRange(new ToolStripItem[] { _miPrintA4, _miPrint80 });

            // --- шапка счёта ---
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

            _cbStatus.Items.AddRange(new object[] { "Draft", "Issued", "Paid", "Closed" });
            Row("Номер", _tbNumber);
            Row("Дата", _dtDate);
            Row("Статус", _cbStatus);
            Row("Клиент", _cbCustomer);
            Row("Примечание", _tbNotes);

            var info = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 30, Padding = new Padding(16, 0, 16, 8) };
            info.Controls.Add(_lblTotals);
            info.Controls.Add(new Label { Text = "   " });
            info.Controls.Add(_lnkWO);

            var host = new Panel { Dock = DockStyle.Fill };
            host.Controls.Add(info);
            host.Controls.Add(t);
            _tabHeader.Controls.Add(host);

            // --- детали (строки из наряда) ---
            _grid.DataSource = _bs;
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "LineType", HeaderText = "Тип", Width = 110 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Descr", HeaderText = "Описание", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Qty", HeaderText = "Кол-во/часы", Width = 120, DefaultCellStyle = NumRight() });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Price", HeaderText = "Цена", Width = 110, DefaultCellStyle = NumRight() });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "LineTotal", HeaderText = "Сумма", Width = 120, DefaultCellStyle = NumRight() });
            _tabDetails.Controls.Add(_grid);

            ApplyRights();
        }

        private void ApplyRights()
        {
            _btnSave.Enabled = _canEdit;
            _tbNumber.ReadOnly = !_canEdit;
            _dtDate.Enabled = _canEdit;
            _cbStatus.Enabled = _canEdit;
            _tbNotes.ReadOnly = !_canEdit;
        }

        private void WireEvents()
        {
            _btnClose.Click += (_, __) => Close();
            _btnSave.Click += async (_, __) => await SaveAsync();

            // Кнопка "Печать…": ЛКМ — печатаем последний, ПКМ/CTRL/SHIFT — меню выбора
            _btnPrint.MouseUp += async (_, e) =>
            {
                if (e.Button == MouseButtons.Right || ModifierKeys.HasFlag(Keys.Control) || ModifierKeys.HasFlag(Keys.Shift))
                {
                    ShowPrintMenu();
                    return;
                }

                var last = _printPrefs.GetLast(FormKey);
                if (string.IsNullOrWhiteSpace(last))
                {
                    ShowPrintMenu();
                    return;
                }

                await PrintByTemplateAsync(last);
            };

            // Пункты меню печати
            _miPrintA4.Click += async (_, __) => await PrintByTemplateAsync(TplA4);
            _miPrint80.Click += async (_, __) => await PrintByTemplateAsync(Tpl80);

            _lnkWO.LinkClicked += (_, __) =>
            {
                if (_woId == null) return;
                var t = Type.GetType("AutoService.App.Forms.WorkOrders.WoEditorForm, AutoService.App");
                if (t == null) return;
                using var frm = (Form)Activator.CreateInstance(t, _session, _woId)!;
                frm.ShowDialog(this);
            };
        }

        private void ShowPrintMenu()
        {
            var pt = new Point(0, _btnPrint.Height);
            _menuPrint.Show(_btnPrint, pt);
        }

        private async Task PrintByTemplateAsync(string template)
        {
            try
            {
                switch (template)
                {
                    case Tpl80:
                        await ReportApi.ShowInvoice80mmAsync(this, _session, _invoiceId);
                        _printPrefs.SetLast(FormKey, Tpl80);
                        break;
                    case TplA4:
                    default:
                        await ReportApi.ShowInvoiceA4Async(this, _session, _invoiceId);
                        _printPrefs.SetLast(FormKey, TplA4);
                        break;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Не удалось сформировать печатную форму:\n{ex.Message}",
                    "Печать счёта", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task InitAsync()
        {
            await LoadCustomersAsync();
            await LoadInvoiceAsync();
            await LoadDetailsAsync();
        }

        // ---------- Data: header ----------
        private async Task LoadCustomersAsync()
        {
            const string sql = @"SELECT ""CustomerID"" as CustomerId, ""Name""
                                 FROM ref.""Customer"" ORDER BY ""Name"";";
            var rows = await _session.Sql.QueryAsync<CustRow>(sql);
            _cbCustomer.DataSource = rows.ToList();
            _cbCustomer.DisplayMember = "Name";
            _cbCustomer.ValueMember = "CustomerId";
        }

        private async Task LoadInvoiceAsync()
        {
            const string sql = @"
SELECT
  ""CustomerInvoiceID""                      AS ""CustomerInvoiceId"",
  ""InvoiceNumber""                          AS ""InvoiceNumber"",
  ""InvoiceDate""                            AS ""InvoiceDate"",
  ""Status""                                 AS ""Status"",
  ""CustomerID""                             AS ""CustomerId"",
  ""WOID""                                   AS ""WOId"",
  COALESCE(""TotalAmount"",0)::numeric(18,2) AS ""TotalAmount"",
  COALESCE(""TaxAmount"",0)::numeric(18,2)   AS ""TaxAmount"",
  ""Notes""                                  AS ""Notes""
FROM doc.""CustomerInvoice""
WHERE ""CustomerInvoiceID""=@id;";
            var row = await _session.Sql.QuerySingleAsync<Hdr>(sql, new { id = _invoiceId });

            _tbNumber.Text = row.InvoiceNumber ?? "";
            _dtDate.Value = row.InvoiceDate.Date;
            _cbStatus.SelectedItem = string.IsNullOrEmpty(row.Status) ? "Draft" : row.Status;
            if (_cbCustomer.DataSource != null) _cbCustomer.SelectedValue = row.CustomerId;
            _tbNotes.Text = row.Notes ?? "";

            _woId = row.WOId;
            _lblTotals.Text = $"Сумма: {row.TotalAmount:N2}   Налог: {row.TaxAmount:N2}";

            _lnkWO.Enabled = _woId.HasValue;
            _lnkWO.Text = _woId.HasValue ? "Открыть связанный наряд…" : "Наряд не указан";
        }

        private async Task SaveAsync()
        {
            if (!_canEdit) return;

            var num = string.IsNullOrWhiteSpace(_tbNumber.Text) ? null : _tbNumber.Text.Trim();
            var dt = _dtDate.Value.Date;
            var st = _cbStatus.SelectedItem?.ToString() ?? "Draft";
            var notes = string.IsNullOrWhiteSpace(_tbNotes.Text) ? null : _tbNotes.Text.Trim();

            const string upd = @"
UPDATE doc.""CustomerInvoice""
SET ""InvoiceNumber""=@num,
    ""InvoiceDate""  =@dt,
    ""Status""       =@st,
    ""Notes""        =@notes
WHERE ""CustomerInvoiceID""=@id;";
            await _session.Sql.ExecuteAsync(upd, new { id = _invoiceId, num, dt, st, notes });

            MessageBox.Show("Сохранено.", "Счёт", MessageBoxButtons.OK, MessageBoxIcon.Information);
            await LoadInvoiceAsync();
        }

        // ---------- Data: details (from WorkOrder) ----------
        private async Task LoadDetailsAsync()
        {
            try
            {
                _bs.DataSource = Array.Empty<Row>();
                if (_woId == null) return;

                // ЛИНИИ РАБОТ
                const string qLabor = @"
SELECT
  'Работа'::text                                       AS ""LineType"",
  so.""Name""||' ('||wl.""QtyHours""||' ч)'             AS ""Descr"",
  wl.""QtyHours""::numeric(18,2)                        AS ""Qty"",
  wl.""PricePerHour""::numeric(18,2)                    AS ""Price"",
  wl.""LineTotal""::numeric(18,2)                       AS ""LineTotal""
FROM doc.""WOLabor"" wl
JOIN ref.""ServiceOperation"" so ON so.""ServiceID"" = wl.""ServiceID""
WHERE wl.""WOID""=@wo;";

                // ЛИНИИ ЗАПЧАСТЕЙ
                const string qParts = @"
SELECT
  'Запчасть'::text                                     AS ""LineType"",
  COALESCE(p.""Name"",'')||' ['||p.""SKU""||']'         AS ""Descr"",
  wp.""QtyUsed""::numeric(18,2)                         AS ""Qty"",
  wp.""PricePerUnit""::numeric(18,2)                    AS ""Price"",
  wp.""LineTotal""::numeric(18,2)                       AS ""LineTotal""
FROM doc.""WOPart"" wp
JOIN ref.""Part"" p ON p.""PartID"" = wp.""PartID""
WHERE wp.""WOID""=@wo;";

                var rowsLabor = await _session.Sql.QueryAsync<Row>(qLabor, new { wo = _woId });
                var rowsParts = await _session.Sql.QueryAsync<Row>(qParts, new { wo = _woId });

                _bs.DataSource = rowsLabor.Concat(rowsParts).ToList();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка загрузки состава счёта:\n{ex.Message}",
                    "Счёт", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---------- DTO ----------
        private sealed class CustRow
        {
            public Guid CustomerId { get; set; }
            public string Name { get; set; } = "";
        }

        private sealed class Hdr
        {
            public Guid CustomerInvoiceId { get; set; }
            public string? InvoiceNumber { get; set; }
            public DateTime InvoiceDate { get; set; }
            public string Status { get; set; } = "";
            public Guid CustomerId { get; set; }
            public Guid? WOId { get; set; }
            public decimal TotalAmount { get; set; }
            public decimal TaxAmount { get; set; }
            public string? Notes { get; set; }
        }

        private sealed class Row
        {
            public string LineType { get; set; } = "";
            public string Descr { get; set; } = "";
            public decimal Qty { get; set; }
            public decimal Price { get; set; }
            public decimal LineTotal { get; set; }
        }
    }
}
