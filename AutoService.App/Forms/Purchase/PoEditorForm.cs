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
    public sealed class PoEditorForm : MaterialForm
    {
        private readonly SessionContext _session;
        private readonly bool _canEdit;
        private Guid? _poId;

        // ---- UI ----
        private readonly MaterialTabControl _tabs = new() { Dock = DockStyle.Fill };
        private readonly TabPage _tabGeneral = new() { Text = "Заказ" };
        private readonly TabPage _tabItems = new() { Text = "Позиции" };

        private readonly Panel _footer = new()
        {
            Dock = DockStyle.Bottom,
            Height = 64,
            Padding = new Padding(12)
        };
        private readonly MaterialButton _btnSave = new() { Text = "Сохранить", Width = 132 };
        private readonly MaterialButton _btnClose = new() { Text = "Закрыть", Width = 120 };

        // General
        private readonly ComboBox _cbSupplier = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 380 };
        private readonly DateTimePicker _dtDate = new() { Format = DateTimePickerFormat.Short, Width = 120 };
        private readonly ComboBox _cbStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
        private readonly TextBox _tbNotes = new() { Width = 480, PlaceholderText = "Примечание…" };
        private readonly Label _lblInfo = new() { AutoSize = true, ForeColor = Color.DimGray, Padding = new Padding(0, 8, 0, 0) };

        // Items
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
        private readonly Button _btnAddItem = new() { Text = "Добавить", Width = 100 };
        private readonly Button _btnEditItem = new() { Text = "Изменить", Width = 100 };
        private readonly Button _btnDelItem = new() { Text = "Удалить", Width = 100 };

        public PoEditorForm(SessionContext session, Guid? poId)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _canEdit = AccessGuard.IsAllowed(_session.Roles, new[] { "role_ap", "role_admin" });
            _poId = poId;

            Text = "Заказ поставщику";
            MinimumSize = new Size(1000, 650);
            StartPosition = FormStartPosition.CenterParent;

            ThemeManager.Attach(this);
            BuildUi();
            WireEvents();

            Shown += async (_, __) => await InitAsync();
        }

        private void BuildUi()
        {
            Controls.Add(_tabs);
            _tabs.TabPages.AddRange(new[] { _tabGeneral, _tabItems });

            var footerBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                AutoSize = false,
                Height = 40,
                Padding = new Padding(0),
                Margin = new Padding(0)
            };
            footerBar.Width = _btnClose.Width + _btnSave.Width + 24;

            footerBar.Controls.Add(_btnClose);
            footerBar.Controls.Add(_btnSave);
            _footer.Controls.Add(footerBar);
            Controls.Add(_footer);
            Controls.SetChildIndex(_footer, 0);

            // General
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

            _cbStatus.Items.AddRange(new object[] { "Draft", "Approved", "Closed" });

            Row("Поставщик", _cbSupplier);
            Row("Дата", _dtDate);
            Row("Статус", _cbStatus);
            Row("Примечание", _tbNotes);

            var genHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 8, 16, 8) };
            genHost.Controls.Add(_lblInfo);
            genHost.Controls.Add(t);
            _tabGeneral.Controls.Add(genHost);

            // Items
            var topItems = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(8) };
            topItems.Controls.Add(_btnAddItem);
            topItems.Controls.Add(_btnEditItem);
            topItems.Controls.Add(_btnDelItem);

            _grid.DataSource = _bs;
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "LineNo", HeaderText = "#", Width = 40 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "SKU", HeaderText = "SKU", Width = 120 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "PartName", HeaderText = "Номенклатура", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Qty", HeaderText = "Кол-во", Width = 90, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Format = "N2" } });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "UnitPrice", HeaderText = "Цена", Width = 110, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Format = "N2" } });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "LineTotal", HeaderText = "Сумма", Width = 120, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Format = "N2" } });

            var hostItems = new Panel { Dock = DockStyle.Fill };
            hostItems.Controls.Add(_grid);
            hostItems.Controls.Add(topItems);
            _tabItems.Controls.Add(hostItems);

            ApplyRights();
        }

        private void ApplyRights()
        {
            _btnSave.Enabled = _canEdit;
            _btnAddItem.Enabled = _canEdit;
            _btnEditItem.Enabled = _canEdit;
            _btnDelItem.Enabled = _canEdit;
            _grid.ReadOnly = true;

            _cbSupplier.Enabled = _canEdit;
            _dtDate.Enabled = _canEdit;
            _cbStatus.Enabled = _canEdit;
            _tbNotes.ReadOnly = !_canEdit;

            if (!_canEdit)
            {
                var tip = new ToolTip();
                tip.SetToolTip(_btnSave, "Недостаточно прав (role_ap / role_admin)");
                tip.SetToolTip(_btnAddItem, "Недостаточно прав (role_ap / role_admin)");
                tip.SetToolTip(_btnEditItem, "Недостаточно прав (role_ap / role_admin)");
                tip.SetToolTip(_btnDelItem, "Недостаточно прав (role_ap / role_admin)");
            }
        }

        private void WireEvents()
        {
            _btnClose.Click += (_, __) => Close();
            _btnSave.Click += async (_, __) => await SaveAsync();

            _btnAddItem.Click += async (_, __) => await AddItemAsync();
            _btnEditItem.Click += async (_, __) => await EditItemAsync();
            _btnDelItem.Click += async (_, __) => await DeleteItemAsync();

            _grid.CellDoubleClick += async (_, __) => await EditItemAsync();
            _grid.KeyDown += async (_, e) =>
            {
                if (e.KeyCode == Keys.Delete) { e.Handled = true; await DeleteItemAsync(); }
                if (e.KeyCode == Keys.Enter) { e.Handled = true; await EditItemAsync(); }
            };
        }

        private async Task InitAsync()
        {
            await LoadSuppliersAsync();

            if (_poId.HasValue)
            {
                await LoadPoAsync(_poId.Value);
                await LoadItemsAsync();
            }
            else
            {
                _dtDate.Value = DateTime.Today;
                _cbStatus.SelectedItem = "Draft";
                _lblInfo.Text = "Новый заказ (не сохранён)";
            }
        }

        // ---------- Data: suppliers ----------
        private async Task LoadSuppliersAsync()
        {
            const string sql = @"SELECT ""SupplierID"" as SupplierId, ""Name"" FROM ref.""Supplier"" ORDER BY ""Name"";";
            var rows = await _session.Sql.QueryAsync<SupplierRow>(sql);
            _cbSupplier.DataSource = rows.ToList();
            _cbSupplier.DisplayMember = "Name";
            _cbSupplier.ValueMember = "SupplierId";
        }

        // ---------- Data: PO header ----------
        private async Task LoadPoAsync(Guid id)
        {
            // читаем из VIEW, там есть TotalAmount
            const string sql = @"
SELECT ""POID"" as POId, ""PONumber"", ""PODate"", ""Status"", ""SupplierID"" as SupplierId, ""Notes"", COALESCE(""TotalAmount"",0) as TotalAmount
FROM doc.""PurchaseOrder""
WHERE ""POID""=@id;";
            var row = await _session.Sql.QuerySingleAsync<PoHeaderDto>(sql, new { id });

            _poId = row.POId;
            _dtDate.Value = row.PODate.Date;
            _cbStatus.SelectedItem = row.Status;
            if (_cbSupplier.DataSource != null) _cbSupplier.SelectedValue = row.SupplierId;
            _tbNotes.Text = row.Notes ?? "";
            _lblInfo.Text = $"{row.PONumber} от {row.PODate:d} | Статус: {row.Status} | Сумма: {row.TotalAmount:N2}";
        }

        private async Task SaveAsync()
        {
            if (!_canEdit) return;

            if (_cbSupplier.SelectedValue is not Guid supplierId)
            {
                MessageBox.Show("Выберите поставщика.", "Закупки",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // ❶ Проверяем, что есть привязка db_user → employee
            var emp = await _session.Sql.QuerySingleOrDefaultAsync<Guid?>(
                @"SELECT employee_id FROM sec.user_employee WHERE db_user = current_user");

            if (emp is null)
            {
                MessageBox.Show(
                    "Current DB user is not mapped to an employee.\n\n" +
                    "Run in SQL:\n" +
                    "  SELECT employeeid, fullname FROM ref.employee;\n" +
                    "  INSERT INTO sec.user_employee(db_user, employee_id)\n" +
                    "  VALUES (current_user, '<EMP-GUID>')\n" +
                    "  ON CONFLICT (db_user) DO UPDATE SET employee_id = EXCLUDED.employee_id;",
                    "No user→employee mapping", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            var st = _cbStatus.SelectedItem?.ToString() ?? "Draft";
            var dt = _dtDate.Value.Date;
            var notes = string.IsNullOrWhiteSpace(_tbNotes.Text) ? null : _tbNotes.Text.Trim();

            if (_poId == null)
            {
                // ❷ Вставка — в таблицу doc.purchaseorder, передаём @emp
                const string ins = @"
INSERT INTO doc.purchaseorder
(poid, supplierid, createdby_employeeid, ponumber, podate, status, expecteddate, notes)
VALUES (
    gen_random_uuid(),
    @sup,
    @emp,
    ('PO-'||to_char(current_date, 'YYMMDD')||'-'||lpad((SELECT count(*)+1 FROM doc.purchaseorder WHERE podate=current_date)::text,3,'0')),
    @dt,
    @st,
    NULL,
    @notes
)
RETURNING poid;";
                var id = await _session.Sql.QuerySingleAsync<Guid>(ins, new { dt, st, sup = supplierId, notes, emp });
                _poId = id;
                MessageBox.Show("Заказ создан.", "Закупки", MessageBoxButtons.OK, MessageBoxIcon.Information);
                await LoadPoAsync(id);
            }
            else
            {
                const string upd = @"
UPDATE doc.purchaseorder
SET podate=@dt, status=@st, supplierid=@sup, notes=@notes
WHERE poid=@id;";
                await _session.Sql.ExecuteAsync(upd, new { id = _poId, dt, st, sup = supplierId, notes });
                MessageBox.Show("Сохранено.", "Закупки", MessageBoxButtons.OK, MessageBoxIcon.Information);
                await LoadPoAsync(_poId.Value);
            }

            await LoadItemsAsync();
        }

        // ---------- Data: Items ----------
        private async Task LoadItemsAsync()
        {
            if (_poId == null) { _bs.DataSource = Array.Empty<ItemRow>(); return; }

            const string sql = @"
SELECT
  i.poitemid  AS ""POItemId"",
  i.poid      AS ""POId"",
  i.lineno    AS ""LineNo"",
  i.partid    AS ""PartId"",
  p.""SKU""    AS ""SKU"",
  p.""Name""   AS ""PartName"",
  i.qtyordered  AS ""Qty"",
  i.unitprice   AS ""UnitPrice"",
  (i.qtyordered * i.unitprice)::numeric(18,2) AS ""LineTotal""
FROM doc.poitem i
JOIN ref.""Part"" p ON p.""PartID"" = i.partid
WHERE i.poid=@id
ORDER BY i.lineno;";
            var rows = await _session.Sql.QueryAsync<ItemRow>(sql, new { id = _poId });
            var list = rows.ToList();
            _bs.DataSource = list;

            // пересчёт суммы (без записи в БД)
            decimal total = list.Sum(x => x.LineTotal);
            // Обновим текст внизу (оставляем левую часть без изменения)
            var left = _lblInfo.Text.Split('|')[0].Trim();
            _lblInfo.Text = $"{left} | Статус: {(_cbStatus.SelectedItem ?? "Draft")} | Сумма: {total:N2}";
        }

        private ItemRow? Current => _bs.Current as ItemRow;

        private async Task AddItemAsync()
        {
            if (!_canEdit) return;
            if (_poId == null)
            {
                MessageBox.Show("Сначала сохраните шапку заказа.", "Закупки", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            using var dlg = new PartPickerDialog(_session);
            if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Selected == null) return;

            using var qtyDlg = new QtyPriceDialog();
            if (qtyDlg.ShowDialog(this) != DialogResult.OK) return;

            const string ins = @"
INSERT INTO doc.poitem (poitemid, poid, partid, qtyordered, unitprice)
VALUES (gen_random_uuid(), @po, @part, @qty, @price);";
            await _session.Sql.ExecuteAsync(ins, new
            {
                po = _poId,
                part = dlg.Selected.PartId,
                qty = qtyDlg.Qty,
                price = qtyDlg.Price
            });


            await LoadItemsAsync();
        }

        private async Task EditItemAsync()
        {
            if (!_canEdit) return;
            if (Current is not ItemRow row) return;

            using var qtyDlg = new QtyPriceDialog(row.Qty, row.UnitPrice);
            if (qtyDlg.ShowDialog(this) != DialogResult.OK) return;

            const string upd = @"
UPDATE doc.poitem
SET qtyordered=@qty, unitprice=@price
WHERE poitemid=@id;";
            await _session.Sql.ExecuteAsync(upd, new { id = row.POItemId, qty = qtyDlg.Qty, price = qtyDlg.Price });

            await LoadItemsAsync();
        }

        private async Task DeleteItemAsync()
        {
            if (!_canEdit) return;
            if (Current is not ItemRow row) return;

            if (MessageBox.Show("Удалить позицию?", "Закупки",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            const string del = @"DELETE FROM doc.poitem WHERE poitemid = @id RETURNING 1;";
            var ok = await _session.Sql.QuerySingleOrDefaultAsync<int?>(del, new { id = row.POItemId });
            if (ok == null)
            {
                MessageBox.Show("Строка не найдена (возможно уже удалена).",
                    "Закупки", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            await LoadItemsAsync();
        }

        // ---------- Dialogs ----------
        private sealed class PartPickerDialog : Form
        {
            private readonly SessionContext _session;
            private readonly TextBox _q = new() { Width = 260, PlaceholderText = "Поиск (SKU/наименование)..." };
            private readonly Button _btn = new() { Text = "Найти", Width = 90 };
            private readonly DataGridView _grid = new() { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AutoGenerateColumns = false };
            private readonly BindingSource _bs = new();
            public PartRow? Selected { get; private set; }

            public PartPickerDialog(SessionContext session)
            {
                _session = session;
                Text = "Выбор номенклатуры";
                Width = 800; Height = 520; StartPosition = FormStartPosition.CenterParent;

                var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(8) };
                top.Controls.Add(_q);
                top.Controls.Add(_btn);

                _grid.DataSource = _bs;
                _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "SKU", HeaderText = "SKU", Width = 150 });
                _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "PartName", HeaderText = "Наименование", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });

                Controls.Add(_grid);
                Controls.Add(top);

                _btn.Click += async (_, __) => await SearchAsync();
                _grid.CellDoubleClick += (_, __) => Choose();
                _q.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.Handled = true; await SearchAsync(); } };

                Shown += async (_, __) => await SearchAsync();
            }

            private async Task SearchAsync()
            {
                string? q = string.IsNullOrWhiteSpace(_q.Text) ? null : _q.Text.Trim();
                const string sql = @"
SELECT ""PartID"" AS ""PartId"", ""SKU"", ""Name"" AS ""PartName""
FROM ref.""Part""
WHERE (@q IS NULL OR ""SKU"" ILIKE '%'||@q||'%' OR ""Name"" ILIKE '%'||@q||'%')
ORDER BY ""SKU"";";
                var rows = await _session.Sql.QueryAsync<PartRow>(sql, new { q });
                _bs.DataSource = rows.ToList();
            }

            private void Choose()
            {
                if (_bs.Current is PartRow r)
                {
                    Selected = r;
                    DialogResult = DialogResult.OK;
                    Close();
                }
            }
        }

        private sealed class QtyPriceDialog : Form
        {
            private readonly NumericUpDown _numQty = new() { DecimalPlaces = 2, Increment = 1m, Minimum = 0.01m, Maximum = 1000000m, Width = 120, Value = 1m };
            private readonly NumericUpDown _numPrice = new() { DecimalPlaces = 2, Increment = 1m, Minimum = 0m, Maximum = 100000000m, Width = 120, Value = 0m };
            private readonly Button _ok = new() { Text = "OK", DialogResult = DialogResult.OK, Width = 90 };
            private readonly Button _cancel = new() { Text = "Отмена", DialogResult = DialogResult.Cancel, Width = 90 };

            public decimal Qty => _numQty.Value;
            public decimal Price => _numPrice.Value;

            public QtyPriceDialog(decimal? qty = null, decimal? price = null)
            {
                Text = "Количество и цена";
                Width = 360; Height = 180; StartPosition = FormStartPosition.CenterParent;
                FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;

                var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12) };
                row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

                void R(string label, Control ctl)
                {
                    row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    row.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 8, 8, 0) });
                    ctl.Margin = new Padding(0, 4, 0, 4);
                    row.Controls.Add(ctl);
                }

                R("Кол-во", _numQty);
                R("Цена", _numPrice);

                var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 44, Padding = new Padding(12) };
                buttons.Controls.Add(_ok);
                buttons.Controls.Add(_cancel);

                Controls.Add(buttons);
                Controls.Add(row);

                if (qty.HasValue) _numQty.Value = qty.Value;
                if (price.HasValue) _numPrice.Value = price.Value;
            }
        }

        // ---------- DTOs ----------
        private sealed class SupplierRow
        {
            public Guid SupplierId { get; set; }
            public string Name { get; set; } = "";
        }

        private sealed class PoHeaderDto
        {
            public Guid POId { get; set; }
            public string PONumber { get; set; } = "";
            public DateTime PODate { get; set; }
            public string Status { get; set; } = "";
            public Guid SupplierId { get; set; }
            public string? Notes { get; set; }
            public decimal TotalAmount { get; set; }
        }

        private sealed class ItemRow
        {
            public Guid POItemId { get; set; }
            public Guid POId { get; set; }
            public int LineNo { get; set; }
            public Guid PartId { get; set; }
            public string SKU { get; set; } = "";
            public string PartName { get; set; } = "";
            public decimal Qty { get; set; }
            public decimal UnitPrice { get; set; }
            public decimal LineTotal { get; set; }
        }

        private sealed class PartRow
        {
            public Guid PartId { get; set; }
            public string SKU { get; set; } = "";
            public string PartName { get; set; } = "";
        }
    }
}
